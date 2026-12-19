using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data;
using MiNet.Data.Models;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Services;
using MiNet.Data.Hubs;
using MiNet.Middleware;
using MiNet.Security;
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.AddApplicationSecurity(builder.Configuration, builder.Environment);

// Add services to the container.
builder.Services.AddControllersWithViews();

// Database Configuration
var dbConnectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<AppDbContext>(Options => Options.UseOracle(dbConnectionString));

// Services Configuration
builder.Services.AddScoped<INotificationsService, NotificationsService>();
builder.Services.AddScoped<IPostsService, PostsService>();
builder.Services.AddScoped<IHashtagsService, HashtagsService>();
builder.Services.AddScoped<IStoriesService, StoriesService>();
builder.Services.AddScoped<IFilesService>(_ => new FilesService(builder.Environment.WebRootPath));
builder.Services.AddScoped<IUsersService, UsersService>();
builder.Services.AddScoped<IProfileService, ProfileService>();
builder.Services.AddScoped<ISearchService, SearchService>();
builder.Services.AddScoped<IFriendsService, FriendsService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<ICallService, CallService>();
builder.Services.AddScoped<IIceServerService, IceServerService>();
builder.Services.AddSingleton<ICallSessionTracker, CallSessionTracker>();
builder.Services.Configure<CallOptions>(builder.Configuration.GetSection(CallOptions.SectionName));
builder.Services.Configure<IceServerOptions>(builder.Configuration.GetSection(IceServerOptions.SectionName));
builder.Services.AddHostedService<MiNet.Services.CallTimeoutWorker>();
builder.Services.AddSingleton<IChatConnectionTracker, ChatConnectionTracker>();
builder.Services.AddSingleton<IChatPushQueue, ChatPushQueue>();
builder.Services.AddHostedService<MiNet.Services.ChatPushWorker>();
builder.Services.AddScoped<IRepoBookmarksService, RepoBookmarksService>();
builder.Services.AddScoped<IDigestService, DigestService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IDeviceTokensService, DeviceTokensService>();
builder.Services.AddSingleton<IMobileOAuthCodeStore, MobileOAuthCodeStore>();
builder.Services.AddSingleton<IAccountOAuthIntentStore, AccountOAuthIntentStore>();
builder.Services.AddSingleton<IAccountConnectionRegistry, AccountConnectionRegistry>();
builder.Services.AddScoped<IUsableExternalSchemesProvider, UsableExternalSchemesProvider>();
builder.Services.AddScoped<IAccountEmailSender, SmtpAccountEmailSender>();
builder.Services.AddScoped<IAccountSecurityService, AccountSecurityService>();
builder.Services.AddScoped<IAccountOAuthService, AccountOAuthService>();
builder.Services.AddHostedService<MiNet.Services.AccountSessionRevalidationWorker>();

// JWT configuration (signing key comes from dotnet user-secrets / environment)
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<AccountEmailOptions>(builder.Configuration.GetSection(AccountEmailOptions.SectionName));
builder.Services.Configure<AccountRecoveryOptions>(builder.Configuration.GetSection(AccountRecoveryOptions.SectionName));

// Push notifications (FCM) & mobile OAuth deep-link configuration
builder.Services.Configure<FcmOptions>(builder.Configuration.GetSection(FcmOptions.SectionName));
builder.Services.Configure<MobileAuthOptions>(builder.Configuration.GetSection(MobileAuthOptions.SectionName));

// Background workers
builder.Services.Configure<MiNet.Services.WeeklyDigestOptions>(
    builder.Configuration.GetSection(MiNet.Services.WeeklyDigestOptions.SectionName));
builder.Services.AddHostedService<MiNet.Services.WeeklyDigestWorker>();
builder.Services.Configure<RetentionOptions>(
    builder.Configuration.GetSection(RetentionOptions.SectionName));
builder.Services.AddScoped<IRetentionCleanupService, RetentionCleanupService>();
builder.Services.AddHostedService<MiNet.Services.RetentionCleanupWorker>();


//Identity configuration
builder.Services.AddIdentity<User, IdentityRole<int>>(options =>
{
    // Production and staging require strong passwords; local/test fixtures stay compatible.
    ApplicationSecurity.ConfigurePassword(options.Password, builder.Environment);

    //Lockout settings
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Lockout.AllowedForNewUsers = true;

    options.Tokens.PasswordResetTokenProvider = AccountTokenProviderNames.PasswordReset;
    options.Tokens.EmailConfirmationTokenProvider = AccountTokenProviderNames.EmailConfirmation;
})
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddTokenProvider<AccountPasswordResetTokenProvider<User>>(AccountTokenProviderNames.PasswordReset)
    .AddTokenProvider<AccountEmailConfirmationTokenProvider<User>>(AccountTokenProviderNames.EmailConfirmation)
    .AddTokenProvider<AccountSetPasswordTokenProvider<User>>(AccountTokenProviderNames.SetPassword);

builder.Services.Configure<AccountPasswordResetTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromMinutes(30));
builder.Services.Configure<AccountEmailConfirmationTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24));
builder.Services.Configure<AccountSetPasswordTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromMinutes(15));

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Authentication/Login";
    options.AccessDeniedPath = "/Authentication/AccessDenied";
    options.Events.OnValidatePrincipal = async context =>
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal?.Identity?.IsAuthenticated != true) return;

        var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<User>>();
        var user = await userManager.GetUserAsync(context.Principal);
        var identityOptions = context.HttpContext.RequestServices
            .GetRequiredService<IOptions<IdentityOptions>>().Value;
        var cookieStampType = identityOptions.ClaimsIdentity.SecurityStampClaimType;
        var cookieStamp = context.Principal?.FindFirstValue(cookieStampType);
        if (user == null || user.IsDeleted || await userManager.IsLockedOutAsync(user) ||
            string.IsNullOrEmpty(cookieStamp) ||
            !string.Equals(cookieStamp, user.SecurityStamp, StringComparison.Ordinal))
        {
            context.RejectPrincipal();
            await context.HttpContext.RequestServices.GetRequiredService<SignInManager<User>>().SignOutAsync();
        }
    };
});

var authBuilder = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme);

// Select strictly one scheme per SignalR hub request so same-host browser cookies never collide with JWT Bearer tokens.
authBuilder.AddPolicyScheme("HubCookieOrBearer", "Cookie or JWT Bearer for SignalR hubs", options =>
{
    options.ForwardDefaultSelector = context =>
    {
        var authHeader = context.Request.Headers.Authorization.ToString();
        if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(context.Request.Query["access_token"]))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        return IdentityConstants.ApplicationScheme;
    };
});

if (UsableExternalSchemesProvider.IsProviderConfigured(builder.Configuration, "Google"))
{
    authBuilder.AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["Auth:Google:ClientId"]!.Trim();
        options.ClientSecret = builder.Configuration["Auth:Google:ClientSecret"]!.Trim();
        options.CallbackPath = "/signin-google";
    });
}

if (UsableExternalSchemesProvider.IsProviderConfigured(builder.Configuration, "GitHub"))
{
    authBuilder.AddGitHub(options =>
    {
        options.ClientId = builder.Configuration["Auth:GitHub:ClientId"]!.Trim();
        options.ClientSecret = builder.Configuration["Auth:GitHub:ClientSecret"]!.Trim();
        options.CallbackPath = "/signin-github";
        options.Scope.Add("user:email");

        options.Events.OnCreatingTicket = async context =>
        {
            if (string.IsNullOrWhiteSpace(context.AccessToken) || context.Identity == null)
                return;

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/user/emails");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
                request.Headers.UserAgent.ParseAdd("MiNet-OAuth/1.0");
                request.Headers.Accept.ParseAdd("application/vnd.github+json");

                using var response = await context.Backchannel.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    context.HttpContext.RequestAborted);

                if (!response.IsSuccessStatusCode)
                    return;

                await using var stream = await response.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: context.HttpContext.RequestAborted);

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    return;

                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;

                    var isPrimary = item.TryGetProperty("primary", out var primaryEl) &&
                                    primaryEl.ValueKind == JsonValueKind.True;
                    var isVerified = item.TryGetProperty("verified", out var verifiedEl) &&
                                     verifiedEl.ValueKind == JsonValueKind.True;

                    if (!isPrimary || !isVerified)
                        continue;

                    if (item.TryGetProperty("email", out var emailEl) &&
                        emailEl.ValueKind == JsonValueKind.String)
                    {
                        var verifiedEmail = emailEl.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(verifiedEmail))
                        {
                            context.Identity.AddClaim(new Claim("urn:github:verified_email", verifiedEmail));
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Fail-safe so Web Settings GitHub OAuth never crashes if GitHub /user/emails fails
            }
        };

        options.Events.OnRemoteFailure = context =>
        {
            if (context.Properties?.Items != null &&
                context.Properties.Items.TryGetValue("mobile_redirect_uri", out var rawRedirect) &&
                !string.IsNullOrWhiteSpace(rawRedirect) &&
                rawRedirect.IndexOfAny(new[] { '\r', '\n' }) < 0)
            {
                var mobileOpts = context.HttpContext.RequestServices
                    .GetRequiredService<IOptions<MobileAuthOptions>>().Value;

                var configuredUris = mobileOpts.AllowedRedirectUris;
                var sourceUris = configuredUris == null || configuredUris.Count == 0
                    ? new List<string> { "minet://auth/callback" }
                    : configuredUris;

                var allowedUris = sourceUris
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Select(u => u.Trim())
                    .Where(u =>
                        u.IndexOfAny(new[] { '\r', '\n', '?', '#' }) < 0 &&
                        Uri.TryCreate(u, UriKind.Absolute, out var parsed) &&
                        !string.Equals(parsed.Scheme, "javascript", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(parsed.Scheme, "data", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(parsed.Scheme, "vbscript", StringComparison.OrdinalIgnoreCase) &&
                        string.IsNullOrEmpty(parsed.Query) &&
                        string.IsNullOrEmpty(parsed.Fragment))
                    .ToList();

                var candidate = rawRedirect.Trim();
                var matched = allowedUris.FirstOrDefault(
                    allowed => string.Equals(allowed, candidate, StringComparison.Ordinal));

                if (matched != null)
                {
                    var target = $"{matched}?error=access_denied";
                    if (context.Properties.Items.TryGetValue("mobile_state", out var rawState) &&
                        !string.IsNullOrEmpty(rawState) &&
                        rawState.Length <= 256 &&
                        Regex.IsMatch(rawState, @"\A[A-Za-z0-9._\-~]+\z"))
                    {
                        target += $"&state={Uri.EscapeDataString(rawState)}";
                    }

                    context.Response.Redirect(target);
                    context.HandleResponse();
                }
            }

            return Task.CompletedTask;
        };
    });
}

authBuilder.AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>, IHostEnvironment>((options, configuredJwt, environment) =>
    {
        var jwtOptions = configuredJwt.Value;
        var hasValidKey = !string.IsNullOrWhiteSpace(jwtOptions.Key) && jwtOptions.Key.Length >= 32;
        if (!hasValidKey && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Jwt:Key must be configured with at least 32 characters in non-Development environments.");
        }

        if (jwtOptions.AccessTokenMinutes <= 0 || jwtOptions.RefreshTokenDays <= 0)
        {
            throw new InvalidOperationException(
                "Jwt:AccessTokenMinutes and Jwt:RefreshTokenDays must be greater than zero.");
        }

        var keyBytes = hasValidKey
            ? Encoding.UTF8.GetBytes(jwtOptions.Key)
            : System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                // SignalR WebSockets and private media/download URLs can pass JWT via query string
                var accessToken = ctx.Request.Query["access_token"];
                var path = ctx.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) &&
                    (path.StartsWithSegments("/chatHub") ||
                     path.StartsWithSegments("/notificationHub") ||
                     path.StartsWithSegments("/callHub") ||
                     path.StartsWithSegments("/attachments/chat", StringComparison.OrdinalIgnoreCase) ||
                     path.StartsWithSegments("/images/posts", StringComparison.OrdinalIgnoreCase)))
                {
                    ctx.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnTokenValidated = async ctx =>
            {
                var rawId = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!int.TryParse(rawId, out var userId) || userId <= 0)
                {
                    ctx.Fail("Invalid user token.");
                    return;
                }

                var userManager = ctx.HttpContext.RequestServices.GetRequiredService<UserManager<User>>();
                var user = await userManager.FindByIdAsync(userId.ToString());
                if (user == null || user.IsDeleted)
                {
                    ctx.Fail("This account is no longer active.");
                    return;
                }

                if (await userManager.IsLockedOutAsync(user))
                {
                    ctx.Fail("This account is locked.");
                    return;
                }

                var stampClaims = ctx.Principal?.FindAll(CustomClaim.SecurityStampHash).Select(c => c.Value).ToList() ?? [];
                if (stampClaims.Count != 1 ||
                    !SecurityStampFingerprint.Matches(userId, user.SecurityStamp, stampClaims[0]))
                {
                    ctx.Fail("Your session has expired or been revoked. Please sign in again.");
                    return;
                }

                if (ctx.Principal?.Identity is ClaimsIdentity identity)
                {
                    foreach (var claim in identity.FindAll(ClaimTypes.Name).ToList())
                        identity.RemoveClaim(claim);
                    identity.AddClaim(new Claim(ClaimTypes.Name, user.Name ?? user.UserName ?? "User"));
                }
            },
            OnChallenge = async ctx =>
            {
                if (ctx.Response.HasStarted)
                    return;

                var path = ctx.Request.Path;
                if (!path.StartsWithSegments("/api"))
                {
                    // On SignalR hubs with dual Cookie+Bearer schemes, avoid mixed 401 + Location headers:
                    // if the client did not send a Bearer token or access_token, keep the clean Cookie 302 redirect.
                    var hasBearerAttempt =
                        ctx.Request.Headers.Authorization.Any(h => h != null && h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) ||
                        !string.IsNullOrEmpty(ctx.Request.Query["access_token"]);

                    if (!hasBearerAttempt && ctx.Response.StatusCode == StatusCodes.Status302Found)
                    {
                        ctx.HandleResponse();
                    }
                    else if (hasBearerAttempt)
                    {
                        ctx.Response.Headers.Remove("Location");
                    }
                    return;
                }

                ctx.HandleResponse();
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await ctx.Response.WriteAsJsonAsync(
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status401Unauthorized,
                        Title = "Unauthorized",
                        Detail = string.IsNullOrWhiteSpace(ctx.ErrorDescription)
                            ? "A valid Bearer access token is required."
                            : ctx.ErrorDescription,
                        Instance = path
                    },
                    options: null,
                    contentType: "application/problem+json");
            },
            OnForbidden = async ctx =>
            {
                if (!ctx.Request.Path.StartsWithSegments("/api") || ctx.Response.HasStarted)
                    return;

                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                await ctx.Response.WriteAsJsonAsync(
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status403Forbidden,
                        Title = "Forbidden",
                        Detail = "You do not have permission to access this resource.",
                        Instance = ctx.Request.Path
                    },
                    options: null,
                    contentType: "application/problem+json");
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddSignalR(options => options.AddFilter<AccountSecurityHubFilter>()); // Register SignalR services

// GitHub Search API for the Explore page (typed HttpClient + 15-minute cache inside GitHubService)
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IGitHubService, GitHubService>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("MiNet-Explore/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");

    // Optional token: set it in a personal appsettings file or via the GitHubApi__Token env var
    var gitHubToken = builder.Configuration["GitHubApi:Token"];
    if (!string.IsNullOrWhiteSpace(gitHubToken))
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", gitHubToken);
});

// FCM push notification delivery (typed HttpClient; no-op when Fcm:Enabled is false)
builder.Services.AddHttpClient<IPushNotificationService, FcmPushNotificationService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Configurable CORS for mobile/web API & SignalR clients (only emits headers for explicitly configured origins)
var allowedCorsOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
    .Select(o => o?.Trim() ?? string.Empty)
    .Where(o =>
        !string.IsNullOrWhiteSpace(o) &&
        !o.Contains('*') &&
        !string.Equals(o, "null", StringComparison.OrdinalIgnoreCase))
    .Select(o =>
    {
        if (!Uri.TryCreate(o, UriKind.Absolute, out var uri))
            return null;
        if (uri.Scheme is not ("http" or "https"))
            return null;
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
            return null;
        return uri.GetLeftPart(UriPartial.Authority);
    })
    .Where(o => !string.IsNullOrEmpty(o))
    .Select(o => o!)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
builder.Services.AddCors(options =>
    options.AddPolicy("MobileApi", policy =>
    {
        if (allowedCorsOrigins.Length > 0)
        {
            policy.WithOrigins(allowedCorsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        }
    }));

var app = builder.Build();

//Seed the Database with initial data
using(var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var effectiveConn = dbContext.Database.GetConnectionString();
    if (string.IsNullOrWhiteSpace(effectiveConn) ||
        effectiveConn.Contains("(localdb)", StringComparison.OrdinalIgnoreCase) ||
        effectiveConn.Contains("mssqllocaldb", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException(
            "MiNet uses Oracle Database (Oracle.EntityFrameworkCore). Configure an Oracle connection string via " +
            "dotnet user-secrets (ConnectionStrings:DefaultConnection), appsettings.Development.json, or environment variable.");
    }
    await dbContext.Database.MigrateAsync();
    await DbInitializer.SeedAsync(dbContext);

    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
    await DbInitializer.SeedUsersAndRolesAsync(userManager, roleManager,
        includeDemoUsers: app.Environment.IsDevelopment());

    if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("SeedDemoDataset"))
    {
        await DbInitializer.SeedDemoDatasetAsync(dbContext, userManager, roleManager);
    }

    if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("SeedBulkUsers"))
    {
        await BulkDatasetSeeder.SeedBulkUsersDatasetAsync(dbContext, userManager, roleManager);
    }
}
// Configure the HTTP request pipeline.
app.UseApplicationSecurity();
app.UseMiddleware<ApiExceptionMiddleware>();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}
var safeInlineImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    ".jpg", ".jpeg", ".png", ".gif", ".webp"
};

void ApplyStaticMediaCorsHeaders(HttpContext httpContext)
{
    if (allowedCorsOrigins.Length == 0)
        return;

    // Always vary by Origin so same-origin requests never poison browser CORS caches.
    httpContext.Response.Headers.Append("Vary", "Origin");
    var origin = httpContext.Request.Headers.Origin.ToString();
    var matchedOrigin = allowedCorsOrigins.FirstOrDefault(
        o => string.Equals(o, origin, StringComparison.OrdinalIgnoreCase));
    if (matchedOrigin != null)
    {
        httpContext.Response.Headers["Access-Control-Allow-Origin"] = matchedOrigin;
    }
}

app.UseMiddleware<PrivateMediaAccessMiddleware>((object)allowedCorsOrigins);

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        var path = ctx.Context.Request.Path;

        if (path.StartsWithSegments("/attachments", StringComparison.OrdinalIgnoreCase))
        {
            var extension = Path.GetExtension(ctx.File.Name);
            var isInlineChatImage =
                path.StartsWithSegments("/attachments/chat", StringComparison.OrdinalIgnoreCase) &&
                safeInlineImageExtensions.Contains(extension);

            if (isInlineChatImage)
            {
                ApplyStaticMediaCorsHeaders(ctx.Context);
            }
            else
            {
                ctx.Context.Response.Headers["Content-Disposition"] = "attachment";
            }
        }
        else if (path.StartsWithSegments("/images", StringComparison.OrdinalIgnoreCase))
        {
            ApplyStaticMediaCorsHeaders(ctx.Context);
        }
    }
});

// Serve a graceful placeholder image when a legacy uploaded post/story/avatar file is missing on disk.
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
    {
        var reqPath = context.Request.Path;
        string? fallbackRel = null;
        string fallbackContentType = "image/jpeg";

        if (reqPath.StartsWithSegments("/images/posts", StringComparison.OrdinalIgnoreCase) ||
            reqPath.StartsWithSegments("/images/stories", StringComparison.OrdinalIgnoreCase))
        {
            fallbackRel = Path.Combine("images", "placeholders", "post-placeholder.jpg");
            fallbackContentType = "image/jpeg";
        }
        else if (reqPath.StartsWithSegments("/images/profilePictures", StringComparison.OrdinalIgnoreCase))
        {
            fallbackRel = Path.Combine("images", "avatar", "user.png");
            fallbackContentType = "image/png";
        }

        if (fallbackRel != null && safeInlineImageExtensions.Contains(Path.GetExtension(reqPath.Value ?? string.Empty)))
        {
            var fallbackPath = Path.Combine(app.Environment.WebRootPath, fallbackRel);
            if (File.Exists(fallbackPath))
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["Cache-Control"] = "no-cache";
                ApplyStaticMediaCorsHeaders(context);
                context.Response.ContentType = fallbackContentType;
                if (HttpMethods.IsGet(context.Request.Method))
                {
                    await context.Response.SendFileAsync(fallbackPath);
                }
                return;
            }
        }
    }

    await next();
});

app.UseRouting();
app.UseCors();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapApplicationHealth();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

var hubAuthPolicy = new AuthorizeAttribute
{
    AuthenticationSchemes = "HubCookieOrBearer"
};
app.MapHub<NotificationHub>("/notificationHub", options => options.CloseOnAuthenticationExpiration = true)
    .RequireCors("MobileApi")
    .RequireAuthorization(hubAuthPolicy);
app.MapHub<ChatHub>("/chatHub", options => options.CloseOnAuthenticationExpiration = true)
    .RequireCors("MobileApi")
    .RequireAuthorization(hubAuthPolicy);
app.MapHub<CallHub>("/callHub", options => options.CloseOnAuthenticationExpiration = true)
    .RequireCors("MobileApi")
    .RequireAuthorization(hubAuthPolicy);

app.Run();

public partial class Program { }
