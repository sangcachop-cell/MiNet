using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IAdminService
    {
        // Dashboard Statistics
        Task<AdminDashboardViewModel> GetDashboardStatsAsync(int topPostsCount = 5);

        // Reported Posts Management
        Task<List<Post>> GetReportedPostsAsync();
        Task<AdminReportedPostsPage> GetReportedPostsPageAsync(string? query, int skip = 0, int take = 10);
        Task<List<Report>> GetReportsForPostAsync(int postId);
        Task ApproveReportAsync(int postId);
        Task RejectReportAsync(int postId);

        // User Management
        Task<List<User>> GetAllUsersAsync();
        Task<User?> GetUserByIdAsync(int userId);
        Task<AdminUsersPage> GetUsersPageAsync(string? query, string? status, int skip = 0, int take = 20);
        Task<bool> IsAdministratorAsync(int userId);
        Task<Post?> GetPostByIdAsync(int postId);
        Task LockUserAsync(int userId);
        Task UnlockUserAsync(int userId);
        Task DeleteUserAsync(int userId);

        // Analytics
        Task<int> GetTotalUsersCountAsync();
        Task<int> GetTotalPostsCountAsync();
        Task<int> GetTotalReportsCountAsync();
        Task<int> GetOnlineUsersCountAsync();
        Task<List<Post>> GetTopPostsAsync(int count = 10);
    }

    public class AdminUsersPage
    {
        public List<User> Items { get; set; } = new();
        public int TotalCount { get; set; }
    }

    public class AdminReportedPostsPage
    {
        public List<Post> Items { get; set; } = new();
        public int TotalCount { get; set; }
    }

    public class AdminMonthlyGrowth
    {
        public DateTime Month { get; set; }
        public int NewUsers { get; set; }
        public int NewPosts { get; set; }
    }

    // Dashboard and analytics data
    public class AdminDashboardViewModel
    {
        public int TotalUsers { get; set; }
        public int TotalPosts { get; set; }
        public int TotalReports { get; set; }
        public int OnlineUsers { get; set; }
        public int ReportedPostsCount { get; set; }
        public List<Post> ReportedPosts { get; set; } = new List<Post>();
        public List<Post> TopPosts { get; set; } = new List<Post>();
        public int NewUsersThisMonth { get; set; }
        public int NewPostsThisMonth { get; set; }
        public int UnknownRegistrationDates { get; set; }
        public List<AdminMonthlyGrowth> MonthlyGrowth { get; set; } = new();
    }
}