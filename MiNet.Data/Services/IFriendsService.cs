using MiNet.Data.Dtos;
using MiNet.Data.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Services
{
    public enum FriendTargetStatus { Available, Unavailable, Administrator }

    public interface IFriendsService
    {
        Task SendRequestAsync(int senderId, int receiverId);
        Task<bool> TrySendRequestAsync(int senderId, int receiverId);
        Task<FriendTargetStatus> GetTargetStatusAsync(int userId);
        Task<FriendRequest> UpdateRequestAsync(int requestId, string status);
        Task RemoveFriendAsync(int frienshipId);
        Task<List<UserWithFriendsCountDto>> GetSuggestedFriendsAsync(int userId);
        Task<List<FriendRequest>> GetSentFriendRequestAsync(int userId);
        Task<List<FriendRequest>> GetReceivedFriendRequestAsync(int userId);
        Task<List<Friendship>> GetFriendsAsync(int userId);
        Task<FriendRequest?> GetFriendRequestByIdAsync(int requestId);
        Task<Friendship?> GetFriendshipByIdAsync(int friendshipId);
        Task<bool> AreFriendsOrPendingAsync(int userIdA, int userIdB);
        Task<bool> TryTransitionPendingRequestAsync(int requestId, string newStatus);
    }
}
