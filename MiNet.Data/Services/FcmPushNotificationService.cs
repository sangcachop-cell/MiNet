using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiNet.Data.Helpers.Options;

namespace MiNet.Data.Services
{
    /// <summary>
    /// Sends push notifications via Firebase Cloud Messaging (FCM) HTTP v1 using a Google service account
    /// RS256 JWT assertion. Safe no-op when disabled or unconfigured, and prunes invalid/unregistered tokens.
    /// </summary>
    public class FcmPushNotificationService : IPushNotificationService
    {
        private const string GoogleOAuthTokenUrl = "https://oauth2.googleapis.com/token";
        private const string FcmScope = "https://www.googleapis.com/auth/firebase.messaging";
        private const string JwtBearerGrantType = "urn:ietf:params:oauth:grant-type:jwt-bearer";

        private static readonly TimeSpan AccessTokenCacheDuration = TimeSpan.FromMinutes(50);
        private static readonly SemaphoreSlim TokenLock = new(1, 1);
        private static int _disabledLogged;

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private static readonly JsonSerializerOptions DeserializerOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;
        private readonly IDeviceTokensService _deviceTokensService;
        private readonly IMemoryCache _cache;
        private readonly FcmOptions _options;
        private readonly ILogger<FcmPushNotificationService> _logger;

        public FcmPushNotificationService(
            HttpClient httpClient,
            IDeviceTokensService deviceTokensService,
            IMemoryCache cache,
            IOptions<FcmOptions> options,
            ILogger<FcmPushNotificationService> logger)
        {
            _httpClient = httpClient;
            _deviceTokensService = deviceTokensService;
            _cache = cache;
            _options = options.Value;
            _logger = logger;
        }

        public async Task SendToUserAsync(
            int userId,
            string title,
            string body,
            Dictionary<string, string>? data = null,
            CancellationToken cancellationToken = default)
        {
            if (!_options.Enabled ||
                string.IsNullOrWhiteSpace(_options.ProjectId) ||
                string.IsNullOrWhiteSpace(_options.ClientEmail) ||
                string.IsNullOrWhiteSpace(_options.PrivateKey))
            {
                if (Interlocked.Exchange(ref _disabledLogged, 1) == 0)
                {
                    _logger.LogDebug("FCM push notifications are disabled or not fully configured; skipping push delivery.");
                }
                return;
            }

            try
            {
                var devices = await _deviceTokensService.GetUserTokensAsync(userId);
                if (devices.Count == 0)
                    return;

                var accessToken = await GetAccessTokenAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(accessToken))
                    return;

                var endpoint = $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(_options.ProjectId.Trim())}/messages:send";
                var sanitizedData = SanitizeData(data);
                var invalidTokens = new List<string>();
                var hasRefreshedAccessToken = false;

                foreach (var device in devices)
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    try
                    {
                        var payload = new FcmSendRequest
                        {
                            Message = new FcmMessagePayload
                            {
                                Token = device.Token,
                                Notification = new FcmNotificationPayload
                                {
                                    Title = title ?? string.Empty,
                                    Body = body ?? string.Empty
                                },
                                Data = sanitizedData,
                                Android = new FcmAndroidConfig
                                {
                                    Priority = "high"
                                }
                            }
                        };

                        using var response = await SendFcmMessageAsync(endpoint, accessToken, payload, cancellationToken);
                        if (response.IsSuccessStatusCode)
                            continue;

                        if (response.StatusCode == HttpStatusCode.Unauthorized)
                        {
                            // Drop cached OAuth2 bearer token if Google rejects it early
                            _cache.Remove(GetTokenCacheKey());

                            if (!hasRefreshedAccessToken)
                            {
                                hasRefreshedAccessToken = true;
                                var refreshedToken = await GetAccessTokenAsync(cancellationToken);
                                if (!string.IsNullOrWhiteSpace(refreshedToken))
                                {
                                    accessToken = refreshedToken;
                                    using var retryResponse = await SendFcmMessageAsync(endpoint, accessToken, payload, cancellationToken);
                                    if (retryResponse.IsSuccessStatusCode)
                                        continue;

                                    if (retryResponse.StatusCode == HttpStatusCode.Unauthorized)
                                    {
                                        _cache.Remove(GetTokenCacheKey());
                                        _logger.LogWarning(
                                            "FCM push delivery remained unauthorized after OAuth2 token refresh for user {UserId}; aborting remaining devices.",
                                            userId);
                                        break;
                                    }

                                    var retryBody = await retryResponse.Content.ReadAsStringAsync(cancellationToken);
                                    HandleNonSuccessResponse(userId, device.Id, device.Token, retryResponse.StatusCode, retryBody, invalidTokens);
                                    continue;
                                }
                            }

                            _logger.LogWarning(
                                "FCM push delivery unauthorized for user {UserId} (device {DeviceId}); aborting remaining devices.",
                                userId,
                                device.Id);
                            break;
                        }

                        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                        HandleNonSuccessResponse(userId, device.Id, device.Token, response.StatusCode, responseBody, invalidTokens);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogWarning(
                            "FCM push delivery was cancelled or timed out for user {UserId}; aborting remaining devices.",
                            userId);
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(
                            ex,
                            "Error sending FCM push notification to user {UserId} (device {DeviceId}).",
                            userId,
                            device.Id);
                    }
                }

                if (invalidTokens.Count > 0)
                {
                    await _deviceTokensService.RemoveTokensAsync(invalidTokens);
                    _logger.LogInformation(
                        "Removed {Count} invalid/unregistered FCM device token(s) for user {UserId}.",
                        invalidTokens.Count,
                        userId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unexpected error while delivering FCM push notifications to user {UserId}.", userId);
            }
        }

        private async Task<HttpResponseMessage> SendFcmMessageAsync(
            string endpoint,
            string accessToken,
            FcmSendRequest payload,
            CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Content = JsonContent.Create(payload, options: SerializerOptions);
            return await _httpClient.SendAsync(request, cancellationToken);
        }

        private void HandleNonSuccessResponse(
            int userId,
            int deviceId,
            string deviceToken,
            HttpStatusCode statusCode,
            string responseBody,
            List<string> invalidTokens)
        {
            if (ShouldPruneToken(statusCode, responseBody))
            {
                invalidTokens.Add(deviceToken);
                _logger.LogInformation(
                    "FCM token for user {UserId} (device {DeviceId}) is invalid or unregistered (HTTP {StatusCode}); scheduling removal.",
                    userId,
                    deviceId,
                    (int)statusCode);
            }
            else
            {
                _logger.LogWarning(
                    "FCM push delivery failed for user {UserId} (device {DeviceId}) with HTTP {StatusCode}.",
                    userId,
                    deviceId,
                    (int)statusCode);
            }
        }

        private async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken)
        {
            var cacheKey = GetTokenCacheKey();
            if (_cache.TryGetValue(cacheKey, out string? cachedToken) && !string.IsNullOrWhiteSpace(cachedToken))
                return cachedToken;

            await TokenLock.WaitAsync(cancellationToken);
            try
            {
                if (_cache.TryGetValue(cacheKey, out cachedToken) && !string.IsNullOrWhiteSpace(cachedToken))
                    return cachedToken;

                var assertion = CreateSignedJwtAssertion();

                using var request = new HttpRequestMessage(HttpMethod.Post, GoogleOAuthTokenUrl)
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["grant_type"] = JwtBearerGrantType,
                        ["assertion"] = assertion
                    })
                };

                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "Failed to obtain Google OAuth2 access token for FCM (HTTP {StatusCode}).",
                        (int)response.StatusCode);
                    return null;
                }

                var tokenResponse = await response.Content.ReadFromJsonAsync<GoogleOAuthTokenResponse>(
                    DeserializerOptions,
                    cancellationToken);

                if (tokenResponse == null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
                {
                    _logger.LogWarning("Google OAuth2 token endpoint returned an empty access token.");
                    return null;
                }

                if (tokenResponse.ExpiresIn > 60)
                {
                    var ttlSeconds = Math.Min(
                        tokenResponse.ExpiresIn - 30,
                        Math.Max(30, tokenResponse.ExpiresIn - 300));
                    var ttl = TimeSpan.FromSeconds(ttlSeconds);
                    if (ttl > AccessTokenCacheDuration)
                        ttl = AccessTokenCacheDuration;

                    _cache.Set(cacheKey, tokenResponse.AccessToken, ttl);
                }

                return tokenResponse.AccessToken;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Google OAuth2 token acquisition for FCM was cancelled or timed out.");
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to acquire Google OAuth2 bearer token for FCM.");
                return null;
            }
            finally
            {
                TokenLock.Release();
            }
        }

        private string CreateSignedJwtAssertion()
        {
            // RFC 7519 numeric date claims require Unix epoch seconds in UTC
            var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            var headerBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                alg = "RS256",
                typ = "JWT"
            });

            var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss = _options.ClientEmail.Trim(),
                scope = FcmScope,
                aud = GoogleOAuthTokenUrl,
                iat = nowUnix,
                exp = nowUnix + 3600
            });

            var signingInput = $"{Base64UrlEncode(headerBytes)}.{Base64UrlEncode(payloadBytes)}";

            var normalizedPem = _options.PrivateKey
                .Replace("\\r\\n", "\n", StringComparison.Ordinal)
                .Replace("\\n", "\n", StringComparison.Ordinal)
                .Trim();

            using var rsa = RSA.Create();
            rsa.ImportFromPem(normalizedPem);

            var signatureBytes = rsa.SignData(
                Encoding.UTF8.GetBytes(signingInput),
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            return $"{signingInput}.{Base64UrlEncode(signatureBytes)}";
        }

        private string GetTokenCacheKey()
        {
            return $"fcm:oauth2-token:{_options.ProjectId.Trim()}:{_options.ClientEmail.Trim()}";
        }

        private static Dictionary<string, string>? SanitizeData(Dictionary<string, string>? data)
        {
            if (data == null || data.Count == 0)
                return null;

            var sanitized = new Dictionary<string, string>(data.Count, StringComparer.Ordinal);
            foreach (var kvp in data)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    sanitized[kvp.Key] = kvp.Value ?? string.Empty;
                }
            }

            return sanitized.Count > 0 ? sanitized : null;
        }

        private static bool ShouldPruneToken(HttpStatusCode statusCode, string? responseBody)
        {
            if (statusCode == HttpStatusCode.NotFound)
                return true;

            if (string.IsNullOrWhiteSpace(responseBody))
                return false;

            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (!doc.RootElement.TryGetProperty("error", out var errorElement) ||
                    errorElement.ValueKind != JsonValueKind.Object)
                {
                    return false;
                }

                var isInvalidArgument = false;
                var hasTokenFieldViolation = false;

                if (errorElement.TryGetProperty("status", out var statusElement) &&
                    statusElement.ValueKind == JsonValueKind.String)
                {
                    var errorStatus = statusElement.GetString();
                    if (IsDefinitiveInvalidTokenErrorCode(errorStatus))
                        return true;

                    if (string.Equals(errorStatus, "INVALID_ARGUMENT", StringComparison.OrdinalIgnoreCase))
                        isInvalidArgument = true;
                }

                if (errorElement.TryGetProperty("details", out var detailsElement) &&
                    detailsElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var detail in detailsElement.EnumerateArray())
                    {
                        if (detail.ValueKind != JsonValueKind.Object)
                            continue;

                        if (detail.TryGetProperty("errorCode", out var errorCodeElement) &&
                            errorCodeElement.ValueKind == JsonValueKind.String)
                        {
                            var errorCode = errorCodeElement.GetString();
                            if (IsDefinitiveInvalidTokenErrorCode(errorCode))
                                return true;

                            if (string.Equals(errorCode, "INVALID_ARGUMENT", StringComparison.OrdinalIgnoreCase))
                                isInvalidArgument = true;
                        }

                        if (detail.TryGetProperty("fieldViolations", out var violationsElement) &&
                            violationsElement.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var violation in violationsElement.EnumerateArray())
                            {
                                if (violation.ValueKind == JsonValueKind.Object &&
                                    violation.TryGetProperty("field", out var fieldElement) &&
                                    fieldElement.ValueKind == JsonValueKind.String &&
                                    string.Equals(fieldElement.GetString(), "message.token", StringComparison.OrdinalIgnoreCase))
                                {
                                    hasTokenFieldViolation = true;
                                }
                            }
                        }
                    }
                }

                if (statusCode == HttpStatusCode.BadRequest && isInvalidArgument)
                {
                    if (hasTokenFieldViolation)
                        return true;

                    if (errorElement.TryGetProperty("message", out var messageElement) &&
                        messageElement.ValueKind == JsonValueKind.String)
                    {
                        var message = messageElement.GetString();
                        if (!string.IsNullOrEmpty(message) &&
                            message.Contains("registration token", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }
            catch (JsonException)
            {
                return false;
            }

            return false;
        }

        private static bool IsDefinitiveInvalidTokenErrorCode(string? errorCode)
        {
            return string.Equals(errorCode, "UNREGISTERED", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(errorCode, "SENDER_ID_MISMATCH", StringComparison.OrdinalIgnoreCase);
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private sealed class GoogleOAuthTokenResponse
        {
            [JsonPropertyName("access_token")]
            public string? AccessToken { get; set; }

            [JsonPropertyName("expires_in")]
            public int ExpiresIn { get; set; }
        }

        private sealed class FcmSendRequest
        {
            public FcmMessagePayload Message { get; set; } = new();
        }

        private sealed class FcmMessagePayload
        {
            public string Token { get; set; } = string.Empty;
            public FcmNotificationPayload Notification { get; set; } = new();
            public Dictionary<string, string>? Data { get; set; }
            public FcmAndroidConfig Android { get; set; } = new();
        }

        private sealed class FcmNotificationPayload
        {
            public string Title { get; set; } = string.Empty;
            public string Body { get; set; } = string.Empty;
        }

        private sealed class FcmAndroidConfig
        {
            public string Priority { get; set; } = "high";
        }
    }
}
