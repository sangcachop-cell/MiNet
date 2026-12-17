using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiNet.Tests.Infrastructure;

internal static class ContractAssertions
{
    public static async Task StatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var detail = response.Content.Headers.ContentType?.MediaType == "application/problem+json"
            ? await response.Content.ReadAsStringAsync() : "Response body omitted to avoid logging credentials.";
        Assert.True(response.StatusCode == expected,
            $"Expected {(int)expected} {expected}, got {(int)response.StatusCode} {response.StatusCode}. {detail}");
    }

    public static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        await StatusAsync(response, expected);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Headers.Location);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)expected, json.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("title").GetString()));
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        await StatusAsync(response, expected);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    public static void Page(JsonElement page, int total, int skip, int take, params int[] ids)
    {
        Assert.Equal(new[] { "hasMore", "items", "skip", "take", "totalCount" },
            page.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(total, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(skip, page.GetProperty("skip").GetInt32());
        Assert.Equal(take, page.GetProperty("take").GetInt32());
        Assert.Equal((long)skip + ids.Length < total, page.GetProperty("hasMore").GetBoolean());
        Assert.Equal(ids, page.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToArray());
    }

    public static void NoPrivateIdentityFields(JsonElement value)
    {
        var forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "email", "normalizedEmail", "emailConfirmed", "phoneNumber", "phoneNumberConfirmed", "roles",
            "passwordHash", "securityStamp", "concurrencyStamp", "twoFactorEnabled", "accessFailedCount",
            "lockoutEnd", "lockoutEnabled", "normalizedUserName", "tokenHash", "refreshToken", "accessToken",
            "userClaims", "userLogins", "userTokens"
        };
        Walk(value);
        void Walk(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.Object)
                foreach (var property in node.EnumerateObject())
                {
                    Assert.DoesNotContain(property.Name, forbidden);
                    Walk(property.Value);
                }
            else if (node.ValueKind == JsonValueKind.Array)
                foreach (var item in node.EnumerateArray()) Walk(item);
        }
    }

    public static async Task<string> AntiForgeryAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/Authentication/Login");
        await StatusAsync(response, HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        var input = Regex.Match(html, "<input[^>]*name=\"__RequestVerificationToken\"[^>]*>", RegexOptions.IgnoreCase);
        Assert.True(input.Success, "The login page must render a native antiforgery input.");
        var token = Regex.Match(input.Value, "value=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        Assert.True(token.Success);
        return WebUtility.HtmlDecode(token.Groups[1].Value);
    }

    public static void RedirectPath(HttpResponseMessage response, string expectedPath)
    {
        var source = response.RequestMessage?.RequestUri;
        Assert.NotNull(source);
        Assert.NotNull(response.Headers.Location);
        var target = new Uri(source, response.Headers.Location);
        Assert.Equal(source.Scheme, target.Scheme);
        Assert.Equal(source.Authority, target.Authority);
        Assert.Equal(expectedPath, target.AbsolutePath);
    }

    public static async Task<HttpResponseMessage> MvcLoginAsync(HttpClient client, TestAccount account)
    {
        var token = await AntiForgeryAsync(client);
        return await client.PostAsync("/Authentication/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = account.Email,
            ["Password"] = account.Password,
            ["__RequestVerificationToken"] = token
        }));
    }
}
