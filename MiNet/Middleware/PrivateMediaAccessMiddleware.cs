using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiNet.Data;
using MiNet.Data.Helpers.Constants;

namespace MiNet.Middleware
{
    /// <summary>
    /// Enforces access control before UseStaticFiles for private chat attachments,
    /// private/deleted post images, and deleted/expired story images.
    /// </summary>
    public sealed class PrivateMediaAccessMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly string[] _allowedCorsOrigins;

        public PrivateMediaAccessMiddleware(RequestDelegate next, string[] allowedCorsOrigins)
        {
            _next = next;
            _allowedCorsOrigins = allowedCorsOrigins;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var path = context.Request.Path;
            var isChatAttachment = path.StartsWithSegments("/attachments/chat", StringComparison.OrdinalIgnoreCase);
            var isPostImage = path.StartsWithSegments("/images/posts", StringComparison.OrdinalIgnoreCase);
            var isStoryImage = path.StartsWithSegments("/images/stories", StringComparison.OrdinalIgnoreCase);

            if (!isChatAttachment && !isPostImage && !isStoryImage)
            {
                await _next(context);
                return;
            }

            if (HttpMethods.IsOptions(context.Request.Method))
            {
                if (TryApplyCorsOrigin(context))
                {
                    context.Response.Headers["Access-Control-Allow-Methods"] = "GET, HEAD, OPTIONS";
                    context.Response.Headers["Access-Control-Allow-Headers"] = "Authorization";
                    context.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }

                await _next(context);
                return;
            }

            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                await _next(context);
                return;
            }

            var rawPath = (path.Value ?? string.Empty).Replace('\\', '/');
            var withoutLeadingSlash = rawPath.TrimStart('/');
            var withLeadingSlash = "/" + withoutLeadingSlash;
            var withBackslash = withoutLeadingSlash.Replace('/', '\\');
            var withLeadingBackslash = "\\" + withBackslash;

            var db = context.RequestServices.GetRequiredService<AppDbContext>();

            if (isChatAttachment)
            {
                var caller = await AuthenticateCallerAsync(context);
                if (caller == null)
                {
                    TryApplyCorsOrigin(context);
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }

                var conversationIds = await db.Messages.AsNoTracking()
                    .Where(m => !m.IsDeleted && m.FileUrl != null &&
                                (m.FileUrl == withLeadingSlash || m.FileUrl == withoutLeadingSlash ||
                                 m.FileUrl == withBackslash || m.FileUrl == withLeadingBackslash))
                    .Select(m => m.ConversationId)
                    .Distinct()
                    .ToListAsync(context.RequestAborted);

                if (conversationIds.Count == 0)
                {
                    TryApplyCorsOrigin(context);
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                if (!caller.Value.IsAdmin)
                {
                    var isMember = await db.ConversationMembers.AsNoTracking()
                        .AnyAsync(cm => conversationIds.Contains(cm.ConversationId) && cm.UserId == caller.Value.UserId,
                            context.RequestAborted);
                    if (!isMember)
                    {
                        TryApplyCorsOrigin(context);
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return;
                    }
                }

                context.Response.Headers["Cache-Control"] = "private, no-store";
                await _next(context);
                return;
            }

            if (isPostImage)
            {
                var matchingPosts = await db.Posts.AsNoTracking()
                    .Where(p => p.ImageUrl != null &&
                                (p.ImageUrl == withLeadingSlash || p.ImageUrl == withoutLeadingSlash ||
                                 p.ImageUrl == withBackslash || p.ImageUrl == withLeadingBackslash))
                    .Select(p => new { p.UserId, p.IsPrivate, p.IsDeleted, p.NrOfReports })
                    .ToListAsync(context.RequestAborted);

                if (matchingPosts.Count > 0)
                {
                    var hasPublicPost = matchingPosts.Any(p => !p.IsDeleted && !p.IsPrivate && p.NrOfReports < 5);
                    if (!hasPublicPost)
                    {
                        var caller = await AuthenticateCallerAsync(context);
                        var hasPrivatePost = matchingPosts.Any(p => !p.IsDeleted && p.IsPrivate);

                        if (hasPrivatePost)
                        {
                            if (caller == null)
                            {
                                TryApplyCorsOrigin(context);
                                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                                return;
                            }

                            var isOwnerOrAdmin = caller.Value.IsAdmin ||
                                                 matchingPosts.Any(p => !p.IsDeleted && p.UserId == caller.Value.UserId);
                            if (!isOwnerOrAdmin)
                            {
                                TryApplyCorsOrigin(context);
                                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                                return;
                            }

                            context.Response.Headers["Cache-Control"] = "private, no-store";
                        }
                        else if (caller?.IsAdmin != true)
                        {
                            TryApplyCorsOrigin(context);
                            context.Response.StatusCode = StatusCodes.Status404NotFound;
                            return;
                        }
                        else
                        {
                            context.Response.Headers["Cache-Control"] = "private, no-store";
                        }
                    }
                }

                await _next(context);
                return;
            }

            if (isStoryImage)
            {
                var matchingStories = await db.Stories.AsNoTracking()
                    .Where(s => s.ImageUrl != null &&
                                (s.ImageUrl == withLeadingSlash || s.ImageUrl == withoutLeadingSlash ||
                                 s.ImageUrl == withBackslash || s.ImageUrl == withLeadingBackslash))
                    .Select(s => new { s.IsDeleted, s.DateCreated })
                    .ToListAsync(context.RequestAborted);

                if (matchingStories.Count > 0)
                {
                    var cutoff = DateTime.Now.AddHours(-24);
                    var hasActiveStory = matchingStories.Any(s => !s.IsDeleted && s.DateCreated >= cutoff);
                    if (!hasActiveStory)
                    {
                        TryApplyCorsOrigin(context);
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }
                }
            }

            await _next(context);
        }

        private static async Task<(int UserId, bool IsAdmin)?> AuthenticateCallerAsync(HttpContext context)
        {
            var hasBearer =
                context.Request.Headers.Authorization.Any(h => h != null && h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) ||
                !string.IsNullOrEmpty(context.Request.Query["access_token"]);

            var scheme = hasBearer
                ? JwtBearerDefaults.AuthenticationScheme
                : IdentityConstants.ApplicationScheme;

            var result = await context.AuthenticateAsync(scheme);
            if (!result.Succeeded || result.Principal?.Identity?.IsAuthenticated != true)
                return null;

            var rawId = result.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(rawId, out var userId) || userId <= 0)
                return null;

            var isAdmin = result.Principal.IsInRole(AppRoles.Admin);
            return (userId, isAdmin);
        }

        private bool TryApplyCorsOrigin(HttpContext httpContext)
        {
            if (_allowedCorsOrigins.Length == 0)
                return false;

            httpContext.Response.Headers.Append("Vary", "Origin");
            var origin = httpContext.Request.Headers.Origin.ToString();
            var matchedOrigin = _allowedCorsOrigins.FirstOrDefault(
                o => string.Equals(o, origin, StringComparison.OrdinalIgnoreCase));
            if (matchedOrigin != null)
            {
                httpContext.Response.Headers["Access-Control-Allow-Origin"] = matchedOrigin;
                return true;
            }

            return false;
        }
    }
}
