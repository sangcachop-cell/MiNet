using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Tests.Infrastructure;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SqlIntegrationCollection : ICollectionFixture<SqlAppFixture>
{
    public const string Name = "SQL Server integration";
}

public sealed record TestAccount(int Id, string Email, string Password, string UserName);

public sealed class SqlAppFixture : IAsyncLifetime
{
    private readonly OwnedLocalDb _database = new();
    private AuditApplicationFactory? _factory;
    internal RecordingPushService Push { get; } = new();
    internal RecordingAccountEmailSender EmailSender { get; } = new();
    public string DatabaseName => _database.Name;
    public IServiceProvider Services => (_factory ?? throw new InvalidOperationException("Fixture has not started.")).Services;

    public async Task InitializeAsync()
    {
        try
        {
            await _database.CreateAsync();
            _factory = new AuditApplicationFactory(_database, Push, EmailSender);
            using var startupClient = CreateClient();
            await WithDbAsync(async db =>
            {
                _database.AssertConnection(db.Database.GetConnectionString());
                Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", db.Database.ProviderName);
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
            });
        }
        catch
        {
            if (_factory != null)
                await _factory.DisposeAsync();
            await _database.DisposeAsync();
            throw;
        }
    }

    public HttpClient CreateClient() => (_factory ?? throw new InvalidOperationException("Fixture has not started."))
        .CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

    public Task<System.Net.WebSockets.WebSocket> ConnectWebSocketAsync(
        string hubPath, string accessToken, CancellationToken cancellationToken, string? cookieHeader = null)
    {
        var wsClient = (_factory ?? throw new InvalidOperationException("Fixture has not started."))
            .Server.CreateWebSocketClient();
        if (!string.IsNullOrEmpty(cookieHeader))
        {
            wsClient.ConfigureRequest = req => req.Headers.Cookie = cookieHeader;
        }
        return wsClient.ConnectAsync(
            new Uri("wss://localhost" + hubPath + "?access_token=" + Uri.EscapeDataString(accessToken)),
            cancellationToken);
    }

    public async Task<TestAccount> CreateUserAsync(string role = AppRoles.User, string? name = null)
    {
        using var scope = Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var suffix = Guid.NewGuid().ToString("N");
        var account = new User
        {
            Name = name ?? "Audit Test User",
            Email = $"audit-{suffix}@example.invalid",
            UserName = $"audit-{suffix}",
            EmailConfirmed = true,
            LockoutEnabled = true,
            Bio = "SQL integration test account"
        };
        const string password = "AuditTest@1234!";
        var created = await manager.CreateAsync(account, password);
        Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        var added = await manager.AddToRoleAsync(account, role);
        Assert.True(added.Succeeded, string.Join("; ", added.Errors.Select(e => e.Description)));
        return new(account.Id, account.Email!, password, account.UserName!);
    }

    public async Task<AuthResponseDto> LoginAsync(TestAccount account)
    {
        using var client = CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { account.Email, account.Password });
        await ContractAssertions.StatusAsync(response, HttpStatusCode.OK);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        return auth;
    }

    public async Task<HttpClient> AuthenticatedClientAsync(TestAccount account)
    {
        var auth = await LoginAsync(account);
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _database.AssertConnection(db.Database.GetConnectionString());
        await action(db);
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _database.AssertConnection(db.Database.GetConnectionString());
        return await action(db);
    }

    public async Task WithUserManagerAsync(Func<UserManager<User>, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<UserManager<User>>());
    }

    public async Task<int> SeedPostAsync(int userId, string content, bool isPrivate = false, bool isDeleted = false)
    {
        return await WithDbAsync(async db =>
        {
            var now = DateTime.Now;
            var post = new Post { UserId = userId, Content = content, IsPrivate = isPrivate, IsDeleted = isDeleted,
                DateCreated = now, DateUpdate = now };
            db.Posts.Add(post);
            await db.SaveChangesAsync();
            return post.Id;
        });
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (_factory != null)
                await _factory.DisposeAsync();
        }
        finally
        {
            await _database.DisposeAsync();
        }
    }

    private sealed class AuditApplicationFactory(OwnedLocalDb database, RecordingPushService push, RecordingAccountEmailSender emailSender)
        : WebApplicationFactory<Program>
    {
        private readonly string _signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
                ["Jwt:Key"] = _signingKey,
                ["Jwt:Issuer"] = "MiNetAuditTests",
                ["Jwt:Audience"] = "MiNetAuditTests",
                ["Fcm:Enabled"] = "false",
                ["Auth:Google:ClientId"] = "audit-test-client",
                ["Auth:Google:ClientSecret"] = "audit-test-secret",
                ["Auth:GitHub:ClientId"] = "audit-test-client",
                ["Auth:GitHub:ClientSecret"] = "audit-test-secret"
            }));
            builder.ConfigureServices(services =>
            {
                // Replace both registrations: EF 9 retains provider configuration in a separate descriptor.
                services.RemoveAll<AppDbContext>();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                database.AssertConnection(database.ConnectionString);
                services.AddDbContext<AppDbContext>(options => options.UseSqlServer(database.ConnectionString));
                services.RemoveAll<IGitHubService>();
                services.AddSingleton<IGitHubService, DeterministicGitHubService>();
                services.RemoveAll<IPushNotificationService>();
                services.AddSingleton<IPushNotificationService>(push);
                services.RemoveAll<IAccountEmailSender>();
                services.AddSingleton<IAccountEmailSender>(emailSender);
                foreach (var worker in services.Where(s => s.ServiceType == typeof(IHostedService) &&
                             s.ImplementationType?.FullName is "MiNet.Services.WeeklyDigestWorker" or "MiNet.Services.CallTimeoutWorker").ToArray())
                    services.Remove(worker);
                services.PostConfigure<JwtOptions>(options =>
                {
                    options.Key = _signingKey;
                    options.Issuer = "MiNetAuditTests";
                    options.Audience = "MiNetAuditTests";
                });
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.ValidIssuer = "MiNetAuditTests";
                    options.TokenValidationParameters.ValidAudience = "MiNetAuditTests";
                    options.TokenValidationParameters.IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_signingKey));
                });
            });
        }
    }
}
