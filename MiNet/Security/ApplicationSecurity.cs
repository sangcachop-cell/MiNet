using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MiNet.Services;

namespace MiNet.Security;

public static class ApplicationSecurity
{
    public static bool IsProductionLike(IHostEnvironment environment) =>
        !environment.IsDevelopment() && !environment.IsEnvironment("Testing");

    public static void ConfigurePassword(PasswordOptions options, IHostEnvironment environment)
    {
        var hardened = IsProductionLike(environment);
        options.RequiredLength = hardened ? 12 : 4;
        options.RequireDigit = hardened;
        options.RequireLowercase = hardened;
        options.RequireUppercase = hardened;
        options.RequireNonAlphanumeric = hardened;
        options.RequiredUniqueChars = hardened ? 4 : 1;
    }

    public static IServiceCollection AddApplicationSecurity(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddHttpsRedirection(options =>
        {
            options.HttpsPort = 443;
            options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
        });
        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(180);
            // Subdomains and preload require a separate deployment decision.
            options.IncludeSubDomains = false;
            options.Preload = false;
        });
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var address in configuration.GetSection("Security:KnownProxies").Get<string[]>() ?? [])
            {
                if (!IPAddress.TryParse(address, out var proxy))
                    throw new InvalidOperationException("Security:KnownProxies must contain IP addresses.");
                options.KnownProxies.Add(proxy);
            }
        });
        var permitLimit = Math.Clamp(configuration.GetValue("Security:AuthPermitLimit", 10), 1, 100);
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!IsProductionLike(environment) || !IsCredentialRequest(context.Request))
                    return RateLimitPartition.GetNoLimiter("not-credential-request");
                // ForwardedHeaders runs first and only accepts a configured trusted proxy.
                var key = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
            });
            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                await response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests",
                    Detail = "Please wait before trying to sign in again.",
                    Instance = context.HttpContext.Request.Path
                }, options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);
            };
        });
        services.AddHealthChecks().AddCheck<DatabaseReadinessHealthCheck>("database", tags: ["ready"]);
        return services;
    }

    private static bool IsCredentialRequest(HttpRequest request)
    {
        var path = request.Path.Value?.TrimEnd('/');
        if (!HttpMethods.IsPost(request.Method) &&
            !(HttpMethods.IsPut(request.Method) && string.Equals(path, "/api/me/password", StringComparison.OrdinalIgnoreCase)))
            return false;
        // Use the selected MVC action so conventional route values keep the same policy.
        var action = request.HttpContext.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (HttpMethods.IsPost(request.Method) &&
            string.Equals(action?.ControllerName, "Authentication", StringComparison.OrdinalIgnoreCase) &&
            CredentialActions.Contains(action!.ActionName))
            return true;
        return path != null && CredentialPaths.Contains(path);
    }

    private static readonly HashSet<string> CredentialActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Login", "Register", "UpdatePassword"
    };

    private static readonly HashSet<string> CredentialPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/api/auth/login", "/api/auth/register", "/api/auth/refresh", "/api/auth/github/exchange",
        "/Authentication/Login", "/Authentication/Register", "/Authentication/UpdatePassword",
        "/api/me/password"
    };

    public static void UseApplicationSecurity(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
                context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                context.Response.Headers["Permissions-Policy"] = "camera=(self), microphone=(self), geolocation=()";
                return Task.CompletedTask;
            });
            await next();
        });
        if (IsProductionLike(app.Environment))
        {
            app.UseHsts();
            app.UseHttpsRedirection();
        }
    }

    public static void MapApplicationHealth(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready")
        }).AllowAnonymous();
    }
}
