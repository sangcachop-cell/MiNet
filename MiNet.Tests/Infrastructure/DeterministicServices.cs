using System.Collections.Concurrent;
using MiNet.Data.Dtos;
using MiNet.Data.Services;

namespace MiNet.Tests.Infrastructure;

internal sealed class DeterministicGitHubService : IGitHubService
{
    public Task<GitHubRepoSearchResult> SearchTopReposAsync(DateTime from, DateTime to, string? language, int perPage = 25) =>
        Task.FromResult(new GitHubRepoSearchResult());

    public Task<GitHubUserLanguagesResult> GetUserLanguagesAsync(string login) =>
        Task.FromResult(new GitHubUserLanguagesResult
        {
            Login = login.Trim(),
            PublicRepoCount = 3,
            Languages = [new() { Language = "C#", RepoCount = 3, Stars = 42 }]
        });

    public Task<GitHubRepoDto?> GetRepoOfTheDayAsync(DateTime today) => Task.FromResult<GitHubRepoDto?>(null);
    public Task<List<LanguageMomentumDto>> GetLanguageMomentumAsync(DateTime today, int windowDays = 30) =>
        Task.FromResult(new List<LanguageMomentumDto>());
}

internal sealed record RecordedPush(int UserId, string Title, string Body, Dictionary<string, string> Data);

internal sealed class RecordingPushService : IPushNotificationService
{
    public ConcurrentQueue<RecordedPush> Calls { get; } = new();

    public Task SendToUserAsync(int userId, string title, string body,
        Dictionary<string, string>? data = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls.Enqueue(new RecordedPush(userId, title, body,
            data == null ? new() : new Dictionary<string, string>(data)));
        return Task.CompletedTask;
    }
}

internal sealed class RecordingAccountEmailSender : IAccountEmailSender
{
    public bool IsConfigured { get; set; } = true;
    public ConcurrentQueue<AccountEmailMessage> Messages { get; } = new();

    public Task SendAsync(AccountEmailMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsConfigured)
            throw new InvalidOperationException("Account email delivery is not configured.");
        Messages.Enqueue(message);
        return Task.CompletedTask;
    }
}
