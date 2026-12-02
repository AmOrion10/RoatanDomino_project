using System.Net.WebSockets;

using Application;
using Application.Common;
using Application.Exceptions;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Interfaces.Repositories;

using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;

using Infrastructure;
using Infrastructure.Database;
using Infrastructure.Database.Entities;
using Infrastructure.Services;
using Infrastructure.Services.ServerUpdate;

using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

namespace Web;

public class Program
{
    public static async Task Main(string[] args)
    {
        if (args.Length >= 2 && (args[0] == "server" || args[0] == "client"))
        {
            int port = int.Parse(args[1]);
            switch (args[0])
            {
                case "server":
                {
                    int maxClients = args.Length >= 3 ? int.Parse(args[2]) : 200;
                    await StartServerAsync(ConfigureServices(new ConfigurationManager()).BuildServiceProvider(), port, maxClients, CancellationToken.None);
                    return;
                }
                case "client":
                {
                    ClientTest clientTest = new();
                    bool useSsl = args is [_, _, _, "true"];
                    await clientTest.ConnectAsync(args[2], port, useSsl);
                    return;
                }
            }
        }

        await RunWebHostAsync(args);
    }

    public static async Task RunWebHostAsync(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        string listenUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(listenUrls))
        {
            string portEnv = Environment.GetEnvironmentVariable("PORT") ?? "5000";
            listenUrls = $"http://0.0.0.0:{portEnv}";
            builder.WebHost.UseUrls(listenUrls);
        }

        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

        builder.Services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddApplication();
        builder.Services.AddHostedService<GameLoopHostedService>();

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });

        WebApplication app = builder.Build();

        NormalizeOAuthConfiguration(app.Logger);

        int maxClients = 200;
        if (int.TryParse(Environment.GetEnvironmentVariable("DOMINO_MAX_CLIENTS"), out int parsedMax) && parsedMax > 0)
        {
            maxClients = parsedMax;
        }

        IClientManager clientManager = app.Services.GetRequiredService<IClientManager>();
        clientManager.ConfigureMaxClients(maxClients);

        ILobbyManager lobbyManager = app.Services.GetRequiredService<ILobbyManager>();
        lobbyManager.MaintainHouseTable = true;
        lobbyManager.EnsureHouseTable();

        await SeedReferenceDataIfNeededAsync(app.Services, app.Logger);

        app.UseForwardedHeaders();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(20)
        });

        app.MapGet("/health", (IClientManager cm, ILobbyManager lm) => Results.Ok(new
        {
            status = "ok",
            service = "DominoServer",
            clients = cm.GetAllClients().Count,
            maxClients,
            openTables = lm.GetAllPublicLobbies().Count,
            googleOAuthConfigured = SocialAuthService.IsProviderConfigured("Google"),
            googleIdTokenConfigured = SocialAuthService.IsGoogleIdTokenConfigured(),
            facebookOAuthConfigured = SocialAuthService.IsProviderConfigured("Facebook"),
            utc = DateTime.UtcNow
        }));

        app.MapGet("/auth/oauth/{provider}/start", (HttpContext context, string provider, SocialAuthService socialAuth) =>
        {
            string baseUrl = ResolvePublicBaseUrl(context);
            string? requestedState = context.Request.Query["state"].FirstOrDefault();
            string? loginHint = context.Request.Query["login_hint"].FirstOrDefault();
            string? reauthParam = context.Request.Query["reauth"].FirstOrDefault();
            bool forceReauth = !string.Equals(reauthParam, "false", StringComparison.OrdinalIgnoreCase) &&
                               !string.Equals(reauthParam, "0", StringComparison.OrdinalIgnoreCase);
            bool jsonMode = string.Equals(context.Request.Query["mode"].FirstOrDefault(), "json", StringComparison.OrdinalIgnoreCase);

            OAuthStartResult result = socialAuth.StartOAuthFlow(provider, baseUrl, requestedState, loginHint, forceReauth);
            if (!result.Configured || string.IsNullOrWhiteSpace(result.AuthorizeUrl))
            {
                app.Logger.LogWarning(
                    "OAuth start unavailable: provider={Provider}, mode={Mode}, publicBaseUrl={PublicBaseUrl}, reason={Reason}",
                    result.Provider,
                    jsonMode ? "json" : "redirect",
                    baseUrl,
                    result.Message ?? "Not configured");

                return Results.Ok(new
                {
                    configured = false,
                    idTokenConfigured = result.IdTokenConfigured,
                    provider = result.Provider,
                    clientId = result.ClientId,
                    message = result.Message ?? SocialAuthService.GetMissingConfigurationMessage(provider)
                });
            }

            app.Logger.LogInformation(
                "OAuth start issued: provider={Provider}, mode={Mode}, state={State}, publicBaseUrl={PublicBaseUrl}",
                result.Provider,
                jsonMode ? "json" : "redirect",
                result.State,
                baseUrl);

            if (jsonMode)
            {
                return Results.Ok(new
                {
                    configured = true,
                    idTokenConfigured = result.IdTokenConfigured,
                    provider = result.Provider,
                    clientId = result.ClientId,
                    state = result.State,
                    authorizeUrl = result.AuthorizeUrl
                });
            }

            return Results.Redirect(result.AuthorizeUrl);
        });

        app.MapPost("/auth/oauth/google/id-token", async (HttpContext context, SocialAuthService socialAuth, CancellationToken ct) =>
        {
            try
            {
                string? idToken = null;
                using System.Text.Json.JsonDocument body = await System.Text.Json.JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
                if (body.RootElement.TryGetProperty("idToken", out System.Text.Json.JsonElement tkEl))
                {
                    idToken = tkEl.GetString();
                }
                else if (body.RootElement.TryGetProperty("id_token", out System.Text.Json.JsonElement snakeEl))
                {
                    idToken = snakeEl.GetString();
                }

                (Domain.User user, string oneTimeCode) = await socialAuth.VerifyGoogleIdTokenAndCreateSessionAsync(idToken, ct);
                app.Logger.LogInformation("OAuth Google ID token verified: userId={UserId}", user.Id);
                return Results.Ok(new
                {
                    ok = true,
                    provider = "Google",
                    oneTimeCode,
                    user = DtoBuilder.GetUserDto(user)
                });
            }
            catch (BaseApplicationException ex)
            {
                app.Logger.LogWarning("OAuth Google ID token verification failed: reason={Reason}", ex.Message);
                return Results.BadRequest(new
                {
                    ok = false,
                    error = ex.Message
                });
            }
            catch (System.Text.Json.JsonException)
            {
                app.Logger.LogWarning("OAuth Google ID token request rejected: invalid JSON payload.");
                return Results.BadRequest(new
                {
                    ok = false,
                    error = "Invalid JSON payload. Expected { \"idToken\": \"...\" }."
                });
            }
        });

        app.MapGet("/auth/oauth/{provider}/callback", async (HttpContext context, string provider, SocialAuthService socialAuth, CancellationToken ct) =>
        {
            string baseUrl = ResolvePublicBaseUrl(context);
            string? code = context.Request.Query["code"].FirstOrDefault();
            string? state = context.Request.Query["state"].FirstOrDefault();
            string? providerError = context.Request.Query["error"].FirstOrDefault();

            app.Logger.LogInformation(
                "OAuth callback received: provider={Provider}, state={State}, hasCode={HasCode}, providerError={ProviderError}, publicBaseUrl={PublicBaseUrl}",
                provider,
                string.IsNullOrWhiteSpace(state) ? "<missing>" : state,
                !string.IsNullOrWhiteSpace(code),
                string.IsNullOrWhiteSpace(providerError) ? "<none>" : providerError,
                baseUrl);

            if (!string.IsNullOrWhiteSpace(providerError))
            {
                app.Logger.LogWarning(
                    "OAuth callback returned provider error: provider={Provider}, state={State}, providerError={ProviderError}",
                    provider,
                    string.IsNullOrWhiteSpace(state) ? "<missing>" : state,
                    providerError);

                if (!string.IsNullOrWhiteSpace(state))
                {
                    await socialAuth.CompleteOAuthCallbackAsync(provider, null, state, baseUrl, ct);
                }
                return Results.Content(BuildOAuthResultHtml(false, provider, string.Empty, "Sign-in was cancelled."), "text/html");
            }

            var (ok, oneTimeCode, normalizedProvider, errorMsg) = await socialAuth.CompleteOAuthCallbackAsync(provider, code, state, baseUrl, ct);
            if (ok)
            {
                app.Logger.LogInformation(
                    "OAuth callback completed: provider={Provider}, state={State}",
                    normalizedProvider,
                    string.IsNullOrWhiteSpace(state) ? "<missing>" : state);
            }
            else
            {
                app.Logger.LogWarning(
                    "OAuth callback failed: provider={Provider}, state={State}, reason={Reason}",
                    string.IsNullOrWhiteSpace(normalizedProvider) ? provider : normalizedProvider,
                    string.IsNullOrWhiteSpace(state) ? "<missing>" : state,
                    errorMsg ?? "Unknown error");
            }

            string deepLink = ok
                ? $"roatandomino://auth?code={Uri.EscapeDataString(oneTimeCode)}&provider={Uri.EscapeDataString(normalizedProvider)}&state={Uri.EscapeDataString(state ?? string.Empty)}"
                : string.Empty;

            return Results.Content(BuildOAuthResultHtml(ok, normalizedProvider, deepLink, errorMsg ?? "Signed in! Returning to Roatan Domino..."), "text/html");
        });

        app.MapGet("/auth/oauth/poll/{state}", (string state, SocialAuthService socialAuth) =>
        {
            OAuthPendingSession? session = socialAuth.PollOAuthSession(state);
            if (session is null)
            {
                return Results.NotFound(new { status = "expired", error = "OAuth session expired." });
            }

            return Results.Ok(new
            {
                status = session.Status,
                provider = session.Provider,
                oneTimeCode = session.OneTimeCode,
                email = session.Email,
                displayName = session.DisplayName,
                avatarUrl = session.AvatarUrl,
                error = session.ErrorMessage
            });
        });

        app.MapPost("/auth/social", async (SocialAuthDto request, SocialAuthService socialAuth, CancellationToken ct) =>
        {
            try
            {
                Domain.User user = await socialAuth.AuthenticateProfileAsync(request, ct);
                return Results.Ok(new
                {
                    ok = true,
                    user = DtoBuilder.GetUserDto(user)
                });
            }
            catch (BaseApplicationException ex)
            {
                return Results.BadRequest(new
                {
                    ok = false,
                    error = ex.Message
                });
            }
        });

        MapDeleteAccountEndpoint(app);

        AppVersionEndpoint.MapAppVersionEndpoint(app);
        LiveOpsEndpoints.MapLiveOpsEndpoints(app);

        app.MapGet("/api/leaderboard", async (HttpContext context, LeaderboardService leaderboardService) =>
        {
            long? userId = long.TryParse(context.Request.Query["userId"].FirstOrDefault(), out long parsedId) && parsedId > 0 ? parsedId : null;
            int limit = int.TryParse(context.Request.Query["limit"].FirstOrDefault(), out int parsedLimit) && parsedLimit > 0 ? parsedLimit : 100;
            LeaderboardDto board = await leaderboardService.BuildLeaderboardAsync(userId, limit);
            return Results.Ok(board);
        });

        app.MapGet("/api/leaderboard/teams", async (HttpContext context, TeamService teamService) =>
        {
            long? userId = long.TryParse(context.Request.Query["userId"].FirstOrDefault(), out long parsedId) && parsedId > 0 ? parsedId : null;
            int limit = int.TryParse(context.Request.Query["limit"].FirstOrDefault(), out int parsedLimit) && parsedLimit > 0 ? parsedLimit : 100;
            DominoCommon.com.domino.common.Scripts.Networking.Dto.Teams.TeamLeaderboardDto board = await teamService.GetTeamLeaderboardAsync(userId, limit);
            return Results.Ok(board);
        });

        app.Map("/ws", async (HttpContext context, IClientManager cm, ILogger<WebSocketClient> wsLogger) =>
        {
            await HandleWebSocketUpgradeAsync(context, cm, wsLogger);
        });

        app.Map("/", async (HttpContext context, IClientManager cm, ILogger<WebSocketClient> wsLogger) =>
        {
            if (context.WebSockets.IsWebSocketRequest)
            {
                await HandleWebSocketUpgradeAsync(context, cm, wsLogger);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status200OK;
            await context.Response.WriteAsJsonAsync(new
            {
                service = "DominoServer",
                status = "running",
                ws = "/ws",
                health = "/health",
                config = LiveOpsEndpoints.PublicConfigRoute,
                appVersion = AppVersionEndpoint.Route
            });
        });

        app.Logger.LogInformation("DominoServer WebSocket + HTTP host listening on {urls} (maxClients={maxClients})", listenUrls, maxClients);
        await app.RunAsync();
    }

    public static void MapDeleteAccountEndpoint(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapDelete("/auth/account", async (
            HttpContext context,
            IUserRepository userRepo,
            IClientManager cm,
            ILobbyManager lm,
            ITokenManager tm,
            PresenceService presence) =>
        {
            string? authHeader = context.Request.Headers.Authorization.FirstOrDefault();
            string? tokenParam = !string.IsNullOrWhiteSpace(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? authHeader["Bearer ".Length..].Trim()
                : context.Request.Query["token"].FirstOrDefault();

            if (string.IsNullOrWhiteSpace(tokenParam) ||
                !Guid.TryParse(tokenParam, out Guid providedToken) ||
                providedToken == Guid.Empty)
            {
                return Results.Unauthorized();
            }

            IClient? activeClient = cm.GetAllLoggedInClients()
                .FirstOrDefault(c => c.User is not null && tm.GetTokenForClient(c) == providedToken);

            if (activeClient?.User is null)
            {
                return Results.Unauthorized();
            }

            string? userIdParam = context.Request.Query["userId"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(userIdParam))
            {
                if (!long.TryParse(userIdParam, out long requestedUserId) || requestedUserId != activeClient.User.Id)
                {
                    return Results.Unauthorized();
                }
            }

            string? emailParam = context.Request.Query["email"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(emailParam) &&
                !string.Equals(emailParam.Trim(), activeClient.User.Email, StringComparison.OrdinalIgnoreCase))
            {
                return Results.Unauthorized();
            }

            long userId = activeClient.User.Id;
            if (activeClient.User.IsGuest || Domain.User.IsGuestId(userId))
            {
                return Results.BadRequest(new { ok = false, error = "Guest sessions do not have a saved account to delete." });
            }

            Domain.Lobby? activeTable = lm.GetLobbyForClient(activeClient);
            if (activeTable is not null)
            {
                lm.RemovePlayerFromLobby(activeClient, activeTable.Id);
            }

            tm.RemoveTokenForClientIfPresent(activeClient);
            activeClient.IsLoggedIn = false;
            activeClient.User = null;

            bool deleted = await userRepo.DeleteUser(userId);
            if (!deleted)
            {
                return Results.NotFound(new { ok = false, error = "Account not found." });
            }

            await presence.BroadcastRosterAsync();
            return Results.Ok(new { ok = true, deletedUserId = userId });
        });
    }

    private static readonly string[] OAuthTrimEnvKeys =
    [
        "GOOGLE_CLIENT_ID",
        "GOOGLE_OAUTH_CLIENT_ID",
        "GOOGLE_ANDROID_CLIENT_ID",
        "GOOGLE_CLIENT_SECRET",
        "FACEBOOK_APP_ID",
        "FACEBOOK_APP_SECRET",
        "FACEBOOK_SCOPES"
    ];

    public static string NormalizePublicBaseUrl(string? rawBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(rawBaseUrl))
        {
            return string.Empty;
        }

        string normalized = rawBaseUrl.Trim();
        while (normalized.Length > 0 && (normalized[^1] == '/' || char.IsWhiteSpace(normalized[^1])))
        {
            normalized = normalized[..^1];
        }

        return normalized;
    }

    public static void NormalizeOAuthConfiguration(ILogger? logger = null)
    {
        List<string> sanitizedKeys = [];

        string? rawBaseUrl = Environment.GetEnvironmentVariable("PUBLIC_BASE_URL");
        if (rawBaseUrl is not null)
        {
            string normalizedBase = NormalizePublicBaseUrl(rawBaseUrl);
            if (!string.Equals(rawBaseUrl, normalizedBase, StringComparison.Ordinal))
            {
                Environment.SetEnvironmentVariable("PUBLIC_BASE_URL", string.IsNullOrEmpty(normalizedBase) ? null : normalizedBase);
                sanitizedKeys.Add("PUBLIC_BASE_URL");
            }
        }

        foreach (string key in OAuthTrimEnvKeys)
        {
            string? raw = Environment.GetEnvironmentVariable(key);
            if (raw is null)
            {
                continue;
            }

            string trimmed = raw.Trim();
            if (!string.Equals(raw, trimmed, StringComparison.Ordinal))
            {
                Environment.SetEnvironmentVariable(key, string.IsNullOrEmpty(trimmed) ? null : trimmed);
                sanitizedKeys.Add(key);
            }
        }

        if (sanitizedKeys.Count > 0)
        {
            logger?.LogWarning(
                "Sanitized leading/trailing whitespace or trailing slashes in OAuth config keys: {Keys}",
                string.Join(", ", sanitizedKeys));
        }

        string effectiveBase = NormalizePublicBaseUrl(Environment.GetEnvironmentVariable("PUBLIC_BASE_URL"));
        logger?.LogInformation(
            "OAuth config ready: publicBaseUrl={PublicBaseUrl}, googleOAuthConfigured={GoogleConfigured}, googleIdTokenConfigured={GoogleIdTokenConfigured}, facebookOAuthConfigured={FacebookConfigured}",
            string.IsNullOrEmpty(effectiveBase) ? "<request-host>" : effectiveBase,
            SocialAuthService.IsProviderConfigured("Google"),
            SocialAuthService.IsGoogleIdTokenConfigured(),
            SocialAuthService.IsProviderConfigured("Facebook"));
    }

    public static string ResolvePublicBaseUrl(string? configuredPublicBaseUrl, string? requestScheme, string? requestHost)
    {
        string normalizedConfigured = NormalizePublicBaseUrl(configuredPublicBaseUrl);
        if (!string.IsNullOrEmpty(normalizedConfigured))
        {
            return normalizedConfigured;
        }

        string scheme = (requestScheme ?? "https").Trim();
        string host = (requestHost ?? string.Empty).Trim();
        return NormalizePublicBaseUrl($"{scheme}://{host}");
    }

    private static string ResolvePublicBaseUrl(HttpContext context)
    {
        return ResolvePublicBaseUrl(
            Environment.GetEnvironmentVariable("PUBLIC_BASE_URL"),
            context.Request.Scheme,
            context.Request.Host.ToString());
    }

    private static string BuildOAuthResultHtml(bool success, string provider, string deepLink, string message)
    {
        string safeProvider = System.Net.WebUtility.HtmlEncode(provider);
        string safeMessage = System.Net.WebUtility.HtmlEncode(message);
        string redirectScript = success && !string.IsNullOrWhiteSpace(deepLink)
            ? $"<script>setTimeout(function(){{ window.location.href = {System.Text.Json.JsonSerializer.Serialize(deepLink)}; }}, 150);</script>"
            : string.Empty;
        string buttonHtml = success && !string.IsNullOrWhiteSpace(deepLink)
            ? $"<a href=\"{System.Net.WebUtility.HtmlEncode(deepLink)}\" style=\"display:inline-block;margin-top:20px;padding:14px 28px;background:#26A65B;color:#fff;text-decoration:none;border-radius:999px;font-weight:bold;font-size:16px;\">Return to Roatan Domino</a>"
            : string.Empty;

        return $@"<!doctype html>
<html><head><meta charset=""utf-8""/><meta name=""viewport"" content=""width=device-width,initial-scale=1""/>
<title>Roatan Domino — {safeProvider} Sign-In</title></head>
<body style=""margin:0;background:#08202A;color:#F2FAFC;font-family:system-ui,-apple-system,sans-serif;display:flex;align-items:center;justify-content:center;min-height:100vh;padding:24px;"">
<div style=""background:#0D2E3B;border:1px solid #F7C948;border-radius:20px;padding:32px;max-width:420px;text-align:center;"">
<h2 style=""color:#F7C948;margin-top:0;"">Roatan Domino</h2>
<p style=""font-size:17px;line-height:1.5;"">{safeMessage}</p>
{buttonHtml}
<p style=""font-size:13px;color:#9DC4D0;margin-top:20px;"">You can close this browser tab and return to the game.</p>
</div>{redirectScript}</body></html>";
    }

    private static async Task HandleWebSocketUpgradeAsync(HttpContext context, IClientManager clientManager, ILogger<WebSocketClient> wsLogger)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Expected a WebSocket connection.");
            return;
        }

        if (!clientManager.HasEnoughSpaceForAnotherClient())
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsync("Server is full.");
            return;
        }

        using WebSocket webSocket = await context.WebSockets.AcceptWebSocketAsync();
        WebSocketClient wsClient = new(webSocket, wsLogger);
        wsLogger.LogInformation("New WebSocket client {id} connected from {remoteIp}", wsClient.Id, context.Connection.RemoteIpAddress);
        clientManager.HandleNewClient(wsClient);

        using CancellationTokenRegistration abortReg = context.RequestAborted.Register(() => wsClient.CloseConnection());
        await wsClient.ClosedTask;
    }

    public static async Task SeedReferenceDataIfNeededAsync(IServiceProvider services, ILogger logger)
    {
        const int maxAttempts = 5;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using IServiceScope scope = services.CreateScope();
                ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                bool isRelational = db.Database.IsRelational();
                await db.Database.EnsureCreatedAsync();

                if (isRelational)
                {
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS Avatars (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                image LONGBLOB NOT NULL
                            )");
                    }
                    catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users MODIFY COLUMN date_signup DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6)"); }
                    catch
                    {
                        try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users MODIFY COLUMN date_signup DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP"); } catch { }
                    }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN avatar_url TEXT NULL"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN auth_provider VARCHAR(32) NULL"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN elo INT NOT NULL DEFAULT 1000"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN wins INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN losses INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN win_assists INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN total_moves INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN optimal_moves INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN average_turn_seconds DOUBLE NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN online_matches_last_7_days INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN last_online_match_utc DATETIME NULL"); } catch { }

                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS Teams (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                name VARCHAR(64) NOT NULL,
                                tag VARCHAR(8) NOT NULL,
                                team_elo INT NOT NULL DEFAULT 1000,
                                team_wins INT NOT NULL DEFAULT 0,
                                team_losses INT NOT NULL DEFAULT 0,
                                max_members INT NOT NULL DEFAULT 12,
                                join_policy INT NOT NULL DEFAULT 0,
                                min_elo INT NOT NULL DEFAULT 100,
                                activity_requirement INT NOT NULL DEFAULT 0,
                                created_at_utc DATETIME NOT NULL
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS TeamMembers (
                                team_id BIGINT NOT NULL,
                                user_id BIGINT NOT NULL,
                                role INT NOT NULL DEFAULT 0,
                                joined_at_utc DATETIME NOT NULL,
                                PRIMARY KEY (team_id, user_id),
                                UNIQUE KEY UX_TeamMembers_UserId (user_id)
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS TeamJoinRequests (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                team_id BIGINT NOT NULL,
                                user_id BIGINT NOT NULL,
                                created_at_utc DATETIME NOT NULL,
                                UNIQUE KEY UX_TeamJoinRequests_TeamUser (team_id, user_id)
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS TeamInvites (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                team_id BIGINT NOT NULL,
                                invited_user_id BIGINT NOT NULL,
                                invited_by_user_id BIGINT NOT NULL,
                                created_at_utc DATETIME NOT NULL,
                                UNIQUE KEY UX_TeamInvites_TeamInvited (team_id, invited_user_id)
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS TeamChallenges (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                challenger_team_id BIGINT NOT NULL,
                                target_team_id BIGINT NOT NULL,
                                game_mode INT NOT NULL DEFAULT 0,
                                variant INT NOT NULL DEFAULT 0,
                                table_id INT NOT NULL DEFAULT 0,
                                table_code VARCHAR(32) NOT NULL DEFAULT '',
                                status INT NOT NULL DEFAULT 0,
                                created_utc DATETIME NOT NULL
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync("UPDATE Teams SET max_members = 6 WHERE max_members > 6");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS SocialChatMessages (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                channel_type INT NOT NULL DEFAULT 0,
                                team_id BIGINT NULL,
                                sender_user_id BIGINT NOT NULL,
                                recipient_user_id BIGINT NULL,
                                body VARCHAR(1000) NOT NULL,
                                sent_utc DATETIME NOT NULL
                            )");
                    }
                    catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN abandoned_matches INT NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges MODIFY COLUMN target_team_id BIGINT NULL"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN is_open_board TINYINT(1) NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN min_opponent_team_elo INT NOT NULL DEFAULT 100"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN require_full_human_squad TINYINT(1) NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN expires_utc DATETIME NULL"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN play_deadline_utc DATETIME NULL"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN team_a_checked_in TINYINT(1) NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TeamChallenges ADD COLUMN team_b_checked_in TINYINT(1) NOT NULL DEFAULT 0"); } catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS TeamChallengeEndorsements (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                challenge_id BIGINT NOT NULL,
                                team_id BIGINT NOT NULL,
                                user_id BIGINT NOT NULL,
                                username VARCHAR(64) NOT NULL,
                                created_utc DATETIME NOT NULL,
                                UNIQUE KEY UX_TeamChallengeEndorsements_ChUser (challenge_id, user_id)
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS Bans (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                user_id BIGINT NOT NULL,
                                start_time DATETIME NOT NULL,
                                end_time DATETIME NOT NULL,
                                reason VARCHAR(512) NULL
                            )");
                    }
                    catch { }
                    try
                    {
                        await db.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS LiveOpsConfigs (
                                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                                config_version INT NOT NULL DEFAULT 1,
                                config_json LONGTEXT NOT NULL,
                                updated_at_utc DATETIME NOT NULL,
                                updated_by VARCHAR(128) NOT NULL DEFAULT 'system'
                            )");
                    }
                    catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN is_premium TINYINT(1) NOT NULL DEFAULT 0"); } catch { }
                    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Users ADD COLUMN unlocked_items_json VARCHAR(4096) NOT NULL DEFAULT '[]'"); } catch { }
                }

                if (!await db.Dominos.AnyAsync())
                {
                    List<DominoEntity> tiles = [];
                    for (short i = 0; i < 7; i++)
                    {
                        for (short j = i; j < 7; j++)
                        {
                            tiles.Add(new DominoEntity { Side1 = i, Side2 = j });
                        }
                    }
                    await db.Dominos.AddRangeAsync(tiles);
                    await db.SaveChangesAsync();
                    logger.LogInformation("Seeded {count} standard domino tiles into database.", tiles.Count);
                }

                if (!await db.LiveOpsConfigs.AnyAsync())
                {
                    LiveOpsConfigDto defaultConfig = LiveOpsConfigDto.CreateDefault();
                    LiveOpsConfigEntity configEntity = new()
                    {
                        ConfigVersion = defaultConfig.ConfigVersion,
                        ConfigJson = LiveOpsConfigService.SerializeConfig(defaultConfig),
                        UpdatedAtUtc = DateTime.UtcNow,
                        UpdatedBy = "system"
                    };
                    await db.LiveOpsConfigs.AddAsync(configEntity);
                    await db.SaveChangesAsync();
                    logger.LogInformation("Seeded default LiveOpsConfig (version={Version}) into database.", configEntity.ConfigVersion);
                }

                logger.LogInformation("Database schema ready (relational={IsRelational}).", isRelational);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning(
                    "Database initialization attempt {Attempt}/{MaxAttempts} failed ({Message}); retrying in 2s...",
                    attempt,
                    maxAttempts,
                    ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Database initialization failed after {MaxAttempts} attempts.", maxAttempts);
            }
        }
    }

    public static async Task StartServerAsync(IServiceProvider provider, int port, int maxClients, CancellationToken token)
    {
        Server server = new(provider, port, maxClients);
        await server.StartAsync(token);
    }

    public static IServiceCollection ConfigureServices(IConfiguration configuration)
    {
        ServiceCollection services = [];

        services.AddLogging(builder =>
        {
            builder.AddConsole();
            builder.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
        });
        services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        services.AddInfrastructure(configuration);
        services.AddApplication();

        return services;
    }
}

internal sealed class GameLoopHostedService(
    ServerUpdater serverUpdater,
    IChronometer chronometer,
    IServiceProvider serviceProvider,
    ILogger<GameLoopHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("DominoServer game loop started.");
        DateTime lastChallengeSweepUtc = DateTime.UtcNow;

        chronometer.StartFrame();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(16, stoppingToken);
                chronometer.EndFrame();
                TimeSpan deltaTime = chronometer.GetTimedElapsed();
                chronometer.StartFrame();

                await serverUpdater.UpdateAsync(deltaTime);

                if ((DateTime.UtcNow - lastChallengeSweepUtc).TotalSeconds >= 60)
                {
                    lastChallengeSweepUtc = DateTime.UtcNow;
                    try
                    {
                        using IServiceScope sweepScope = serviceProvider.CreateScope();
                        TeamService teamService = sweepScope.ServiceProvider.GetRequiredService<TeamService>();
                        int resolved = await teamService.ResolveExpiredChallengesAsync(DateTime.UtcNow);
                        if (resolved > 0)
                        {
                            logger.LogInformation("Resolved {count} expired team challenge(s).", resolved);
                        }
                    }
                    catch (Exception sweepEx)
                    {
                        logger.LogWarning("Error during expired team challenge sweep: {message}", sweepEx.Message);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in DominoServer game loop tick.");
                await Task.Delay(100, stoppingToken);
                chronometer.StartFrame();
            }
        }
    }
}
