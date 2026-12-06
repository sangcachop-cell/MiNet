using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace MiNet.Middleware
{
    /// <summary>
    /// Catches unhandled exceptions on /api/* requests and returns RFC 7807 ProblemDetails JSON
    /// instead of Razor HTML error pages. Leaves Web MVC requests untouched.
    /// </summary>
    public class ApiExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ApiExceptionMiddleware> _logger;
        private readonly IHostEnvironment _env;

        public ApiExceptionMiddleware(
            RequestDelegate next,
            ILogger<ApiExceptionMiddleware> logger,
            IHostEnvironment env)
        {
            _next = next;
            _logger = logger;
            _env = env;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                await _next(context);
                return;
            }

            try
            {
                await _next(context);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                // Client disconnected; do not log as a 500 server failure
            }
            catch (BadHttpRequestException ex)
            {
                if (context.Response.HasStarted)
                    throw;

                var statusCode = ex.StatusCode;
                var title = statusCode switch
                {
                    StatusCodes.Status413PayloadTooLarge => "Payload Too Large",
                    StatusCodes.Status408RequestTimeout => "Request Timeout",
                    _ => "Bad Request"
                };

                var problem = new ProblemDetails
                {
                    Status = statusCode,
                    Title = title,
                    Detail = statusCode == StatusCodes.Status413PayloadTooLarge
                        ? "The request payload exceeds the maximum allowed size."
                        : (_env.IsDevelopment() ? ex.Message : "The request was malformed or invalid."),
                    Instance = context.Request.Path
                };

                await WriteProblemResponseAsync(context, statusCode, problem);
            }
            catch (InvalidDataException ex)
            {
                if (context.Response.HasStarted)
                    throw;

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Bad Request",
                    Detail = _env.IsDevelopment()
                        ? ex.Message
                        : "The request payload was malformed or invalid.",
                    Instance = context.Request.Path
                };

                await WriteProblemResponseAsync(context, StatusCodes.Status400BadRequest, problem);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled API exception on {Method} {Path}", context.Request.Method, context.Request.Path);

                if (context.Response.HasStarted)
                    throw;

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Internal Server Error",
                    Detail = _env.IsDevelopment()
                        ? ex.Message
                        : "An unexpected error occurred.",
                    Instance = context.Request.Path
                };

                await WriteProblemResponseAsync(context, StatusCodes.Status500InternalServerError, problem);
            }
        }

        private static async Task WriteProblemResponseAsync(HttpContext context, int statusCode, ProblemDetails problem)
        {
            var preservedHeaders = new List<KeyValuePair<string, StringValues>>();
            foreach (var header in context.Response.Headers)
            {
                if (header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(header.Key, "Vary", StringComparison.OrdinalIgnoreCase))
                {
                    preservedHeaders.Add(new KeyValuePair<string, StringValues>(header.Key, header.Value));
                }
            }

            context.Response.Clear();

            foreach (var header in preservedHeaders)
            {
                context.Response.Headers[header.Key] = header.Value;
            }

            context.Response.StatusCode = statusCode;
            await context.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json");
        }
    }
}
