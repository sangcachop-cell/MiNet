using Microsoft.EntityFrameworkCore;
using MiNet.Data.Dtos;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class FriendsService : IFriendsService
    {
        private readonly AppDbContext _context;

        public FriendsService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<FriendTargetStatus> GetTargetStatusAsync(int userId)
        {
            if (!await ParityQueries.ActiveUsers(_context).AnyAsync(u => u.Id == userId))
                return FriendTargetStatus.Unavailable;
            return await ParityQueries.PublicUsers(_context).AnyAsync(u => u.Id == userId)
                ? FriendTargetStatus.Available : FriendTargetStatus.Administrator;
        }

        public async Task<List<UserWithFriendsCountDto>> GetSuggestedFriendsAsync(int userId)
        {
            var publicIds = ParityQueries.PublicUsers(_context).Select(u => u.Id);
            var excludedIds = _context.Friendships.Where(f => f.SenderId == userId || f.ReceiverId == userId)
                .Select(f => f.SenderId == userId ? f.ReceiverId : f.SenderId);
            var pendingIds = _context.FriendRequests.Where(r => r.Status == FriendshipStatus.Pending &&
                    (r.SenderId == userId || r.ReceiverId == userId))
                .Select(r => r.SenderId == userId ? r.ReceiverId : r.SenderId);
            var myLanguages = _context.UserLanguages.Where(l => l.UserId == userId).Select(l => l.Language);
            return await ParityQueries.PublicUsers(_context).AsNoTracking()
                .Where(u => u.Id != userId && !excludedIds.Contains(u.Id) && !pendingIds.Contains(u.Id))
                .Select(u => new UserWithFriendsCountDto
                {
                    User = u,
                    FriendsCount = _context.Friendships
                        .Where(f => f.SenderId == u.Id || f.ReceiverId == u.Id)
                        .Select(f => f.SenderId == u.Id ? f.ReceiverId : f.SenderId)
                        .Where(id => publicIds.Contains(id)).Distinct().Count(),
                    SharedLanguages = _context.UserLanguages.Count(l => l.UserId == u.Id && myLanguages.Contains(l.Language))
                })
                .OrderByDescending(u => u.SharedLanguages).ThenByDescending(u => u.FriendsCount)
                .ThenBy(u => u.User.Id).Take(5).ToListAsync();
        }

        public async Task<FriendRequest> UpdateRequestAsync(int requestId, string newStatus)
        {
            await TryTransitionPendingRequestAsync(requestId, newStatus);
            return (await GetFriendRequestByIdAsync(requestId))!;
        }

        public async Task SendRequestAsync(int senderId, int receiverId)
        {
            await TrySendRequestAsync(senderId, receiverId);
        }

        public async Task<bool> TrySendRequestAsync(int senderId, int receiverId)
        {
            if (senderId == receiverId || senderId <= 0 || receiverId <= 0)
                return false;
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockPairAsync(senderId, receiverId);
            var validIds = ParityQueries.PublicUsers(_context).Select(u => u.Id);
            if (!await validIds.ContainsAsync(senderId) || !await validIds.ContainsAsync(receiverId) ||
                await AreFriendsOrPendingAsync(senderId, receiverId))
                return false;
            var now = DateTime.Now;
            _context.FriendRequests.Add(new FriendRequest
            {
                SenderId = senderId, ReceiverId = receiverId, Status = FriendshipStatus.Pending,
                DateCreated = now, DateUpdated = now
            });
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        }

        public async Task RemoveFriendAsync(int frienshipId)
        {
            var friendship = await _context.Friendships.AsNoTracking().FirstOrDefaultAsync(f => f.Id == frienshipId);
            if (friendship == null)
                return;
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockPairAsync(friendship.SenderId, friendship.ReceiverId);
            await _context.Friendships.Where(f => f.Id == frienshipId).ExecuteDeleteAsync();
            await _context.FriendRequests.Where(r =>
                (r.SenderId == friendship.SenderId && r.ReceiverId == friendship.ReceiverId) ||
                (r.SenderId == friendship.ReceiverId && r.ReceiverId == friendship.SenderId)).ExecuteDeleteAsync();
            await tx.CommitAsync();
        }

        public async Task<List<FriendRequest>> GetSentFriendRequestAsync(int userId) =>
            await VisibleRequests().Where(r => r.SenderId == userId && r.Status == FriendshipStatus.Pending)
                .OrderByDescending(r => r.DateCreated).ThenByDescending(r => r.Id).ToListAsync();

        public async Task<List<FriendRequest>> GetReceivedFriendRequestAsync(int userId) =>
            await VisibleRequests().Where(r => r.ReceiverId == userId && r.Status == FriendshipStatus.Pending)
                .OrderByDescending(r => r.DateCreated).ThenByDescending(r => r.Id).ToListAsync();

        public async Task<List<Friendship>> GetFriendsAsync(int userId)
        {
            var publicIds = ParityQueries.PublicUsers(_context).Select(u => u.Id);
            return await _context.Friendships.AsNoTracking().Include(f => f.Sender).Include(f => f.Receiver)
                .Where(f => (f.SenderId == userId || f.ReceiverId == userId) &&
                    publicIds.Contains(f.SenderId) && publicIds.Contains(f.ReceiverId))
                .OrderByDescending(f => f.DateCreated).ThenByDescending(f => f.Id).ToListAsync();
        }

        private IQueryable<FriendRequest> VisibleRequests()
        {
            var publicIds = ParityQueries.PublicUsers(_context).Select(u => u.Id);
            return _context.FriendRequests.AsNoTracking().Include(r => r.Sender).Include(r => r.Receiver)
                .Where(r => publicIds.Contains(r.SenderId) && publicIds.Contains(r.ReceiverId));
        }

        public async Task<FriendRequest?> GetFriendRequestByIdAsync(int requestId) =>
            await VisibleRequests().FirstOrDefaultAsync(r => r.Id == requestId);

        public async Task<Friendship?> GetFriendshipByIdAsync(int friendshipId)
        {
            // Membership authorization may still remove an old relationship with an inactive account.
            return await _context.Friendships.AsNoTracking().FirstOrDefaultAsync(f => f.Id == friendshipId);
        }

        public async Task<bool> AreFriendsOrPendingAsync(int userIdA, int userIdB)
        {
            return await _context.Friendships.AnyAsync(f =>
                (f.SenderId == userIdA && f.ReceiverId == userIdB) ||
                (f.SenderId == userIdB && f.ReceiverId == userIdA)) ||
                await _context.FriendRequests.AnyAsync(r => r.Status == FriendshipStatus.Pending &&
                    ((r.SenderId == userIdA && r.ReceiverId == userIdB) ||
                     (r.SenderId == userIdB && r.ReceiverId == userIdA)));
        }

        public async Task<bool> TryTransitionPendingRequestAsync(int requestId, string newStatus)
        {
            if (newStatus is not (FriendshipStatus.Accepted or FriendshipStatus.Rejected or FriendshipStatus.Canceled))
                return false;
            var request = await _context.FriendRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId);
            if (request == null)
                return false;
            await using var tx = await _context.Database.BeginTransactionAsync();
            await LockPairAsync(request.SenderId, request.ReceiverId);
            if (newStatus == FriendshipStatus.Accepted)
            {
                var publicIds = ParityQueries.PublicUsers(_context).Select(u => u.Id);
                if (!await publicIds.ContainsAsync(request.SenderId) || !await publicIds.ContainsAsync(request.ReceiverId))
                    return false;
            }
            var now = DateTime.Now;
            var affected = await _context.FriendRequests.Where(r => r.Id == requestId && r.Status == FriendshipStatus.Pending)
                .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Status, newStatus).SetProperty(r => r.DateUpdated, now));
            if (affected != 1)
                return false;
            if (newStatus == FriendshipStatus.Accepted && !await _context.Friendships.AnyAsync(f =>
                (f.SenderId == request.SenderId && f.ReceiverId == request.ReceiverId) ||
                (f.SenderId == request.ReceiverId && f.ReceiverId == request.SenderId)))
            {
                _context.Friendships.Add(new Friendship
                {
                    SenderId = request.SenderId, ReceiverId = request.ReceiverId, DateCreated = now
                });
                await _context.SaveChangesAsync();
            }
            await tx.CommitAsync();
            return true;
        }

        private Task LockPairAsync(int userIdA, int userIdB) => ParityQueries.LockAsync(_context,
            $"minet:friends:{Math.Min(userIdA, userIdB)}:{Math.Max(userIdA, userIdB)}");
    }
}
