using MiNet.Data.Dtos;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Services
{
    public class FriendsService : IFriendsService
    {
        private readonly AppDbContext _context;
        public FriendsService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<UserWithFriendsCountDto>> GetSuggestedFriendsAsync(int userId)
        {
            var existingFriendIds = await _context.Friendships
                .Where(n => n.SenderId == userId || n.ReceiverId == userId)
                .Select(n => n.SenderId == userId ? n.ReceiverId : n.SenderId)
                .ToListAsync();

            //pending requests
            var pendingRequestIds = await _context.FriendRequests
                .Where(n => (n.SenderId == userId || n.ReceiverId == userId) && n.Status == FriendshipStatus.Pending)
                .Select(n => n.SenderId == userId ? n.ReceiverId : n.SenderId)
                .ToListAsync();

            //get suggeted friends
            // Users sharing a GitHub language with the viewer are ranked first
            var myLanguages = await _context.UserLanguages
                .Where(l => l.UserId == userId)
                .Select(l => l.Language)
                .ToListAsync();

            var suggestedFriends = await _context.Users
                .Where(n => n.Id != userId &&
                !n.IsDeleted &&
                !existingFriendIds.Contains(n.Id) &&
                !pendingRequestIds.Contains(n.Id))
                .Select(u => new UserWithFriendsCountDto()
                {
                    User = u,
                    FriendsCount = _context.Friendships
                        .Count(f => f.SenderId == u.Id || f.ReceiverId == u.Id),
                    SharedLanguages = _context.UserLanguages
                        .Count(l => l.UserId == u.Id && myLanguages.Contains(l.Language))
                })
                .OrderByDescending(n => n.SharedLanguages)
                .ThenByDescending(n => n.FriendsCount)
                .Take(5)
                .ToListAsync();

            return suggestedFriends;
        }

        public async Task<FriendRequest> UpdateRequestAsync(int requestId, string newStatus)
        {
            var requestDb = await _context.FriendRequests.FirstOrDefaultAsync(n => n.Id == requestId);
            if (requestDb != null)
            {
                requestDb.Status = newStatus;
                requestDb.DateUpdated = DateTime.Now;
                _context.Update(requestDb);
                await _context.SaveChangesAsync();
            }

            if (newStatus == FriendshipStatus.Accepted)
            {
                var friendship = new Friendship
                {
                    SenderId = requestDb.SenderId,
                    ReceiverId = requestDb.ReceiverId,
                    DateCreated = DateTime.Now
                };
                await _context.Friendships.AddAsync(friendship);
                await _context.SaveChangesAsync();
            }
            return requestDb;
        }

        public async Task SendRequestAsync(int senderId, int receiverId)
        {
            var request = new FriendRequest
            {
                SenderId = senderId,
                ReceiverId = receiverId,
                Status = FriendshipStatus.Pending,
                DateCreated = DateTime.Now,
                DateUpdated = DateTime.Now
            };
            _context.FriendRequests.Add(request);
            await _context.SaveChangesAsync();
        }

        public async Task RemoveFriendAsync(int frienshipId)
        {
            var friendship = await _context.Friendships.FirstOrDefaultAsync(n => n.Id == frienshipId);
            if (friendship != null)
            {
                _context.Friendships.Remove(friendship);
                await _context.SaveChangesAsync();
                //find requests
                var requests = await _context.FriendRequests
                    .Where(r => (r.SenderId == friendship.SenderId && r.ReceiverId == friendship.ReceiverId) ||
                    (r.SenderId == friendship.ReceiverId && r.ReceiverId == friendship.SenderId))
                    .ToListAsync();

                if (requests.Any())
                {
                    _context.FriendRequests.RemoveRange(requests);
                    await _context.SaveChangesAsync();
                }
            }
        }
        public async Task<List<FriendRequest>> GetSentFriendRequestAsync(int userId)
        {
            var friendRequestsSent = await _context.FriendRequests
                .Include(n => n.Sender)
                .Include(n => n.Receiver)
                .Where(f => f.SenderId == userId && f.Status == FriendshipStatus.Pending)
                .ToListAsync();

            return friendRequestsSent;
        }

        public async Task<List<FriendRequest>> GetReceivedFriendRequestAsync(int userId)
        {
            var friendRequestsSent = await _context.FriendRequests
                .Include(n => n.Sender)
                .Include(n => n.Receiver)
                .Where(f => f.ReceiverId == userId && f.Status == FriendshipStatus.Pending)
                .ToListAsync();

            return friendRequestsSent;
        }

        public async Task<List<Friendship>> GetFriendsAsync(int userId)
        {
            var friends = await _context.Friendships
                .Include(n => n.Sender)
                .Include(n => n.Receiver)
                .Where(n => n.SenderId == userId || n.ReceiverId == userId)
                .ToListAsync();

            return friends;
        }

        public async Task<FriendRequest?> GetFriendRequestByIdAsync(int requestId)
        {
            return await _context.FriendRequests
                .Include(r => r.Sender)
                .Include(r => r.Receiver)
                .FirstOrDefaultAsync(r => r.Id == requestId);
        }

        public async Task<Friendship?> GetFriendshipByIdAsync(int friendshipId)
        {
            return await _context.Friendships
                .Include(f => f.Sender)
                .Include(f => f.Receiver)
                .FirstOrDefaultAsync(f => f.Id == friendshipId);
        }

        public async Task<bool> AreFriendsOrPendingAsync(int userIdA, int userIdB)
        {
            var isFriend = await _context.Friendships.AnyAsync(f =>
                (f.SenderId == userIdA && f.ReceiverId == userIdB) ||
                (f.SenderId == userIdB && f.ReceiverId == userIdA));

            if (isFriend) return true;

            return await _context.FriendRequests.AnyAsync(r =>
                r.Status == FriendshipStatus.Pending &&
                ((r.SenderId == userIdA && r.ReceiverId == userIdB) ||
                 (r.SenderId == userIdB && r.ReceiverId == userIdA)));
        }

        public async Task<bool> TryTransitionPendingRequestAsync(int requestId, string newStatus)
        {
            var now = DateTime.Now;
            await using var tx = await _context.Database.BeginTransactionAsync();

            var affected = await _context.FriendRequests
                .Where(r => r.Id == requestId && r.Status == FriendshipStatus.Pending)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Status, newStatus)
                    .SetProperty(r => r.DateUpdated, now));

            if (affected != 1)
            {
                await tx.RollbackAsync();
                return false;
            }

            if (newStatus == FriendshipStatus.Accepted)
            {
                var req = await _context.FriendRequests
                    .AsNoTracking()
                    .FirstAsync(r => r.Id == requestId);

                var alreadyFriends = await _context.Friendships.AnyAsync(f =>
                    (f.SenderId == req.SenderId && f.ReceiverId == req.ReceiverId) ||
                    (f.SenderId == req.ReceiverId && f.ReceiverId == req.SenderId));

                if (!alreadyFriends)
                {
                    await _context.Friendships.AddAsync(new Friendship
                    {
                        SenderId = req.SenderId,
                        ReceiverId = req.ReceiverId,
                        DateCreated = now
                    });
                    await _context.SaveChangesAsync();
                }
            }

            await tx.CommitAsync();
            return true;
        }
    }
}
