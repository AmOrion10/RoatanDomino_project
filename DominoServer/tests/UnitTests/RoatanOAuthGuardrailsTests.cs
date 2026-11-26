using System.Net;
using System.Text;

using CommonTests.Fixtures;

using Domain;

using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;

using Infrastructure.Database;
using Infrastructure.Services;
using Infrastructure.Services.Managers;
using Infrastructure.Services.Repositories;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using Web;

namespace UnitTests;

[CollectionDefinition("OAuthEnvironment", DisableParallelization = true)]
public sealed class OAuthEnvironmentCollectionDefinition
{
}

[Collection("OAuthEnvironment")]
public class RoatanOAuthGuardrailsTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return responder(request);
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private static ApplicationDbContext CreateInMemoryDb(string name)
    {
        DbContextOptions<ApplicationDbContext> opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .Options;
        return new ApplicationDbContext(opts);
    }

    [Theory]
    [InlineData("  https://domino.roatandomino.com   ", "https://domino.roatandomino.com")]
    [InlineData("https://domino.roatandomino.com///   ", "https://domino.roatandomino.com")]
    [InlineData("\thttps://domino.roatandomino.com/ \r\n", "https://domino.roatandomino.com")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void NormalizePublicBaseUrl_TrimsWhitespaceAndTrailingSlashes(string? raw, string expected)
    {
        Assert.Equal(expected, Program.NormalizePublicBaseUrl(raw));
    }

    [Fact]
    public void NormalizeOAuthConfiguration_TrimsPublicBaseUrlAndProviderCredentials_WithoutLoggingSecrets()
    {
        string? prevBase = Environment.GetEnvironmentVariable("PUBLIC_BASE_URL");
        string? prevGoogleId = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_ID");
        string? prevGoogleSecret = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_SECRET");
        string? prevFbId = Environment.GetEnvironmentVariable("FACEBOOK_APP_ID");
        string? prevFbSecret = Environment.GetEnvironmentVariable("FACEBOOK_APP_SECRET");

        try
        {
            Environment.SetEnvironmentVariable("PUBLIC_BASE_URL", "  https://domino.roatandomino.com//  ");
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_ID", "  google-client-id-123.apps.googleusercontent.com \r\n");
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_SECRET", "  super-secret-google-value  ");
            Environment.SetEnvironmentVariable("FACEBOOK_APP_ID", "  9876543210  ");
            Environment.SetEnvironmentVariable("FACEBOOK_APP_SECRET", "\tsuper-secret-fb-value\n");

            CapturingLogger<Program> logger = new();
            Program.NormalizeOAuthConfiguration(logger);

            Assert.Equal("https://domino.roatandomino.com", Environment.GetEnvironmentVariable("PUBLIC_BASE_URL"));
            Assert.Equal("google-client-id-123.apps.googleusercontent.com", Environment.GetEnvironmentVariable("GOOGLE_CLIENT_ID"));
            Assert.Equal("super-secret-google-value", Environment.GetEnvironmentVariable("GOOGLE_CLIENT_SECRET"));
            Assert.Equal("9876543210", Environment.GetEnvironmentVariable("FACEBOOK_APP_ID"));
            Assert.Equal("super-secret-fb-value", Environment.GetEnvironmentVariable("FACEBOOK_APP_SECRET"));

            Assert.Equal(
                "https://domino.roatandomino.com",
                Program.ResolvePublicBaseUrl(Environment.GetEnvironmentVariable("PUBLIC_BASE_URL"), "http", "localhost:5000"));

            // Fallback to request scheme/host when PUBLIC_BASE_URL is empty
            Assert.Equal(
                "https://fallback.example.com",
                Program.ResolvePublicBaseUrl("   ", "https", "fallback.example.com/ "));

            // Ensure secrets are NEVER emitted in startup logs
            foreach (var (_, message) in logger.Entries)
            {
                Assert.DoesNotContain("super-secret-google-value", message);
                Assert.DoesNotContain("super-secret-fb-value", message);
            }
            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("PUBLIC_BASE_URL"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PUBLIC_BASE_URL", prevBase);
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_ID", prevGoogleId);
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_SECRET", prevGoogleSecret);
            Environment.SetEnvironmentVariable("FACEBOOK_APP_ID", prevFbId);
            Environment.SetEnvironmentVariable("FACEBOOK_APP_SECRET", prevFbSecret);
        }
    }

    [Fact]
    public async Task OAuthFlow_SanitizesRedirectUriAndCredentials_AndSupportsPollingCompletionAndRedemption()
    {
        await using ApplicationDbContext db = CreateInMemoryDb(nameof(OAuthFlow_SanitizesRedirectUriAndCredentials_AndSupportsPollingCompletionAndRedemption));
        UserRepository userRepo = new(db, new NationalityRepository(db));
        ClientManagerMock clientManager = new();
        TokenManager tokenManager = new();
        ChatManager chatManager = new();
        OAuthStateStore oauthStore = new();
        CapturingLogger<SocialAuthService> logger = new();

        string? prevGoogleId = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_ID");
        string? prevGoogleSecret = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_SECRET");

        try
        {
            // Intentionally include trailing whitespace in env vars to verify defensive trimming inside SocialAuthService too
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_ID", "  google-trim-client.apps.googleusercontent.com  ");
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_SECRET", "  google-trim-secret  ");

            string? capturedTokenBody = null;
            using HttpClient mockHttp = new(new StubHttpMessageHandler(async req =>
            {
                string url = req.RequestUri!.ToString();
                if (url == "https://oauth2.googleapis.com/token")
                {
                    capturedTokenBody = await req.Content!.ReadAsStringAsync();
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""{"access_token":"mock-access-token"}""", Encoding.UTF8, "application/json")
                    };
                }

                if (url == "https://www.googleapis.com/oauth2/v3/userinfo")
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""
                        {
                          "sub": "google-sub-poll-1",
                          "email": "poll.tester@gmail.com",
                          "name": "PollTester"
                        }
                        """, Encoding.UTF8, "application/json")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }));

            SocialAuthService socialAuth = new(userRepo, clientManager, tokenManager, chatManager, oauthStore, logger, mockHttp);

            // Start OAuth with untrimmed publicBaseUrl containing trailing slash and spaces
            OAuthStartResult start = socialAuth.StartOAuthFlow("Google", "  https://domino.roatandomino.com///   ");
            Assert.True(start.Configured);
            Assert.False(string.IsNullOrWhiteSpace(start.State));
            Uri authorizeUri = new(start.AuthorizeUrl!);
            Dictionary<string, string> queryParams = authorizeUri.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split('=', 2))
                .ToDictionary(kv => Uri.UnescapeDataString(kv[0]), kv => kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : string.Empty);
            Assert.Equal("https://domino.roatandomino.com/auth/oauth/google/callback", queryParams["redirect_uri"]);
            Assert.Equal("google-trim-client.apps.googleusercontent.com", queryParams["client_id"]);

            // Initial poll returns pending
            OAuthPendingSession? pendingSession = socialAuth.PollOAuthSession(start.State);
            Assert.NotNull(pendingSession);
            Assert.Equal("pending", pendingSession!.Status);
            Assert.Null(pendingSession.OneTimeCode);

            // Complete callback with untrimmed baseUrl -> token exchange receives exact trimmed redirect_uri & secret
            var (ok, oneTimeCode, normalizedProvider, errorMsg) = await socialAuth.CompleteOAuthCallbackAsync(
                "Google",
                "auth-code-xyz",
                start.State,
                "https://domino.roatandomino.com/  ");
            Assert.True(ok, errorMsg);
            Assert.Equal("Google", normalizedProvider);
            Assert.False(string.IsNullOrWhiteSpace(oneTimeCode));
            Assert.NotNull(capturedTokenBody);
            Assert.Contains("client_id=google-trim-client.apps.googleusercontent.com", capturedTokenBody);
            Assert.Contains("client_secret=google-trim-secret", capturedTokenBody);
            Assert.Contains(
                "redirect_uri=" + Uri.EscapeDataString("https://domino.roatandomino.com/auth/oauth/google/callback"),
                capturedTokenBody);

            // Poll now returns completed with oneTimeCode and profile fields
            OAuthPendingSession? completedSession = socialAuth.PollOAuthSession(start.State);
            Assert.NotNull(completedSession);
            Assert.Equal("completed", completedSession!.Status);
            Assert.Equal(oneTimeCode, completedSession.OneTimeCode);
            Assert.Equal("poll.tester@gmail.com", completedSession.Email);
            Assert.Equal("PollTester", completedSession.DisplayName);

            // Redeeming the one-time code authenticates the user and clears the polled state
            User user = await socialAuth.AuthenticateProfileAsync(new SocialAuthDto
            {
                Provider = "Google",
                OneTimeCode = oneTimeCode
            });
            Assert.Equal("poll.tester@gmail.com", user.Email);
            Assert.Equal("PollTester", user.Login);
            Assert.Null(socialAuth.PollOAuthSession(start.State));
        }
        finally
        {
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_ID", prevGoogleId);
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_SECRET", prevGoogleSecret);
        }
    }

    [Fact]
    public async Task OAuthCallback_FailureAndCancellation_UpdatePolledStateToError_AndLogWithoutSecrets()
    {
        await using ApplicationDbContext db = CreateInMemoryDb(nameof(OAuthCallback_FailureAndCancellation_UpdatePolledStateToError_AndLogWithoutSecrets));
        UserRepository userRepo = new(db, new NationalityRepository(db));
        ClientManagerMock clientManager = new();
        TokenManager tokenManager = new();
        ChatManager chatManager = new();
        OAuthStateStore oauthStore = new();
        CapturingLogger<SocialAuthService> logger = new();

        string? prevGoogleId = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_ID");
        string? prevGoogleSecret = Environment.GetEnvironmentVariable("GOOGLE_CLIENT_SECRET");

        try
        {
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_ID", "google-fail-client");
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_SECRET", "top-secret-never-log-me");

            using HttpClient mockHttp = new(new StubHttpMessageHandler(_ =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("""{"error":"redirect_uri_mismatch","error_description":"Redirect URI does not match"}""", Encoding.UTF8, "application/json")
                })));

            SocialAuthService socialAuth = new(userRepo, clientManager, tokenManager, chatManager, oauthStore, logger, mockHttp);

            // 1. Token exchange failure -> state becomes error & logs structured failure without leaking secret
            OAuthStartResult startFail = socialAuth.StartOAuthFlow("Google", "https://domino.roatandomino.com");
            var (okFail, _, _, errFail) = await socialAuth.CompleteOAuthCallbackAsync("Google", "bad-code", startFail.State, "https://domino.roatandomino.com");
            Assert.False(okFail);
            Assert.False(string.IsNullOrWhiteSpace(errFail));

            OAuthPendingSession? erroredSession = socialAuth.PollOAuthSession(startFail.State);
            Assert.NotNull(erroredSession);
            Assert.Equal("error", erroredSession!.Status);
            Assert.Equal(errFail, erroredSession.ErrorMessage);

            Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("redirect_uri_mismatch"));
            foreach (var (_, msg) in logger.Entries)
            {
                Assert.DoesNotContain("top-secret-never-log-me", msg);
            }

            // 2. User cancellation (null code) -> state becomes error immediately for focus pollers
            OAuthStartResult startCancel = socialAuth.StartOAuthFlow("Google", "https://domino.roatandomino.com");
            var (okCancel, _, _, errCancel) = await socialAuth.CompleteOAuthCallbackAsync("Google", null, startCancel.State, "https://domino.roatandomino.com");
            Assert.False(okCancel);
            Assert.Contains("cancelled", errCancel!, StringComparison.OrdinalIgnoreCase);

            OAuthPendingSession? canceledSession = socialAuth.PollOAuthSession(startCancel.State);
            Assert.NotNull(canceledSession);
            Assert.Equal("error", canceledSession!.Status);
            Assert.Equal(errCancel, canceledSession.ErrorMessage);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_ID", prevGoogleId);
            Environment.SetEnvironmentVariable("GOOGLE_CLIENT_SECRET", prevGoogleSecret);
        }
    }
}
