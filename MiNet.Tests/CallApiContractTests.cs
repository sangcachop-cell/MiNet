using System.Net;
using System.Net.Http.Headers;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Controllers.Api;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Hubs;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Tests;

// This host verifies the MVC/JWT HTTP contract; it deliberately does not start Program or SQL.
public sealed class CallApiContractTests : IDisposable
{
    private readonly byte[] _key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(64);
    private readonly StubCalls _calls = new();
    private readonly TestServer _server;

    public CallApiContractTests()
    {
#pragma warning disable ASPDEPR004, ASPDEPR008 // TestServer(IWebHostBuilder) is used solely to isolate MVC/JWT contract tests.
        _server = new TestServer(new WebHostBuilder().ConfigureServices(services =>
#pragma warning restore ASPDEPR004, ASPDEPR008
        {
            services.AddLogging();
            services.AddCors(options => options.AddPolicy("MobileApi", policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true, ValidIssuer = "call-contract-tests", ValidateAudience = true, ValidAudience = "call-contract-tests",
                    ValidateLifetime = true, ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(_key), ClockSkew = TimeSpan.Zero
                });
            services.AddAuthorization();
            services.AddControllers().AddApplicationPart(typeof(CallsApiController).Assembly);
            services.AddSingleton<ICallService>(_calls);
            services.AddSingleton<IIceServerService>(new IceServerService(Options.Create(new IceServerOptions
            {
                StunUrls = ["stun:stun.example.invalid:3478"]
            })));
        }).Configure(app =>
        {
            app.UseRouting();
            app.UseCors();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(endpoints => endpoints.MapControllers());
        }));
    }

    [Fact]
    public void HubHeartbeatRpcNameMatchesTheWebClientContract()
    {
        var heartbeat = typeof(CallHub).GetMethod("HeartbeatCall");
        Assert.NotNull(heartbeat);
        Assert.Equal(typeof(Task), heartbeat.ReturnType);
        Assert.Equal(new[] { typeof(int) }, heartbeat.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.Null(typeof(CallHub).GetMethod("HeartbeatCallMedia"));
    }

    [Theory]
    [InlineData("/api/calls/ice-servers")]
    [InlineData("/api/calls/history?conversationId=10")]
    [InlineData("/api/calls/42")]
    public async Task AnonymousCannotReadCallEndpoints(string path)
    {
        using var client = _server.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task IceResponseIsNoStoreAndContainsOnlyDedicatedDtoFields()
    {
        using var client = Authenticated();
        using var response = await client.GetAsync("/api/calls/ice-servers?userId=999");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var entry = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal("stun:stun.example.invalid:3478", entry.GetProperty("urls")[0].GetString());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("credential").ValueKind);
        Assert.False(entry.TryGetProperty("turnSharedSecret", out _));
    }

    [Fact]
    public async Task HistoryUsesAuthenticatedIdentityAndBoundQueryContract()
    {
        using var client = Authenticated();
        using var response = await client.GetAsync("/api/calls/history?conversationId=10&skip=2&take=3&userId=999");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((10, 7, 2, 3), _calls.LastHistory);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.TryGetProperty("items", out _));
        Assert.False(json.RootElement.TryGetProperty("conversation", out _));
    }

    [Theory]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    public async Task ServiceErrorsRemainProblemJson(int status)
    {
        _calls.ErrorStatus = status;
        using var client = Authenticated();
        using var response = await client.GetAsync("/api/calls/history?conversationId=10");
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(status, json.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task MissingConversationAndUnknownCallHaveExplicitClientErrors()
    {
        using var client = Authenticated();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/calls/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/calls/99")).StatusCode);
    }

    private HttpClient Authenticated()
    {
        var client = _server.CreateClient();
        var token = new JwtSecurityToken("call-contract-tests", "call-contract-tests",
            [new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Name, "Call Tester")],
            expires: DateTime.Now.AddMinutes(5), signingCredentials: new SigningCredentials(new SymmetricSecurityKey(_key), SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    public void Dispose() => _server.Dispose();

    private sealed class StubCalls : ICallService
    {
        public (int, int, int, int) LastHistory { get; private set; }
        public int? ErrorStatus { get; set; }
        public Task<CallHistoryPageApiDto> GetHistoryAsync(int conversationId, int userId, int skip, int take)
        {
            LastHistory = (conversationId, userId, skip, take);
            if (ErrorStatus.HasValue) throw new CallOperationException(ErrorStatus.Value, "Access denied by test service.");
            return Task.FromResult(new CallHistoryPageApiDto { Skip = skip, Take = take });
        }
        public Task<CallSessionApiDto?> GetAsync(int callId, int userId) => Task.FromResult<CallSessionApiDto?>(null);
        public Task<CallSessionApiDto> StartAsync(int conversationId, int callerId, CallKind kind, string connectionId) => throw new NotSupportedException();
        public Task<CallSessionApiDto> AcceptAsync(int callId, int userId, string connectionId) => throw new NotSupportedException();
        public Task<CallSessionApiDto> DeclineAsync(int callId, int userId) => throw new NotSupportedException();
        public Task<CallSessionApiDto> CancelAsync(int callId, int userId) => throw new NotSupportedException();
        public Task<CallSessionApiDto> EndAsync(int callId, int userId) => throw new NotSupportedException();
        public Task<CallSessionApiDto> MarkConnectedAsync(int callId, int userId, string connectionId) => throw new NotSupportedException();
        public Task<CallSessionApiDto> ResumeAsync(int callId, int userId, string connectionId) => throw new NotSupportedException();
        public Task RelaySignalAsync(int callId, int userId, string signalType, string payload, string connectionId) => throw new NotSupportedException();
        public Task HeartbeatAsync(int callId, int userId, string connectionId) => throw new NotSupportedException();
        public Task SweepExpiredAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
