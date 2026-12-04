using System.Security.Cryptography;
using System.Text;

using Application.Interfaces;
using Application.Interfaces.Managers;

using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

namespace Web;

public static class LiveOpsEndpoints
{
    public const string PublicConfigRoute = "/api/config";
    public const string AdminPanelRoute = "/admin";
    public const string AdminGroupPrefix = "/api/admin";
    public const string AdminKeyHeaderName = "X-Admin-Key";
    public const string AdminKeyEnvVar = "LIVEOPS_ADMIN_KEY";
    public const string AdminKeyConfigPath = "LiveOps:AdminKey";

    public static void UseAdminControlPanelStaticFiles(WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles();
    }

    public static void MapLiveOpsEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(AdminPanelRoute, (IWebHostEnvironment env) =>
        {
            Microsoft.Extensions.FileProviders.IFileInfo file = env.WebRootFileProvider.GetFileInfo("admin/index.html");
            if (!file.Exists || string.IsNullOrWhiteSpace(file.PhysicalPath))
            {
                return Results.NotFound(new { ok = false, error = "Admin control panel assets not found." });
            }

            return Results.File(file.PhysicalPath, "text/html; charset=utf-8");
        });

        endpoints.MapGet(PublicConfigRoute, async (
            HttpContext context,
            ILiveOpsConfigService liveOpsService,
            IClientManager clientManager,
            ITokenManager tokenManager,
            CancellationToken ct) =>
        {
            LiveOpsConfigDto config = await liveOpsService.GetConfigAsync(ct);

            string? authHeader = context.Request.Headers.Authorization.FirstOrDefault();
            string? tokenParam = !string.IsNullOrWhiteSpace(authHeader) &&
                                 authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? authHeader["Bearer ".Length..].Trim()
                : context.Request.Query["token"].FirstOrDefault();

            long resolvedUserId = 0;

            if (!string.IsNullOrWhiteSpace(tokenParam))
            {
                if (Guid.TryParse(tokenParam, out Guid parsedToken) && parsedToken != Guid.Empty)
                {
                    IClient? matchedClient = clientManager
                        .GetAllLoggedInClients()
                        .FirstOrDefault(c => c.User is not null && tokenManager.GetTokenForClient(c) == parsedToken);

                    if (matchedClient?.User is not null &&
                        !matchedClient.User.IsGuest &&
                        !Domain.User.IsGuestId(matchedClient.User.Id))
                    {
                        resolvedUserId = matchedClient.User.Id;
                    }
                }
            }
            else if (long.TryParse(context.Request.Query["userId"].FirstOrDefault(), out long queryUserId) &&
                     queryUserId > 0 &&
                     !Domain.User.IsGuestId(queryUserId))
            {
                resolvedUserId = queryUserId;
            }

            PlayerEntitlementsDto entitlements = resolvedUserId > 0
                ? await liveOpsService.GetPlayerEntitlementsAsync(resolvedUserId, ct)
                : new PlayerEntitlementsDto
                {
                    UserId = 0,
                    IsPremium = false,
                    UnlockedThemes = new List<string>(),
                    IsBanned = false
                };

            return Results.Ok(new PlayerConfigResponseDto
            {
                Config = config,
                Entitlements = entitlements
            });
        });

        RouteGroupBuilder adminGroup = endpoints
            .MapGroup(AdminGroupPrefix)
            .AddEndpointFilter(AdminKeyAuthorizationFilter);

        adminGroup.MapGet("/config", async (ILiveOpsConfigService liveOpsService, CancellationToken ct) =>
        {
            LiveOpsConfigDto config = await liveOpsService.GetConfigAsync(ct);
            return Results.Ok(config);
        });

        adminGroup.MapPut("/config", async (
            HttpContext context,
            ILiveOpsConfigService liveOpsService,
            CancellationToken ct) =>
        {
            LiveOpsConfigDto? payload;
            try
            {
                payload = await context.Request.ReadFromJsonAsync<LiveOpsConfigDto>(cancellationToken: ct);
            }
            catch (System.Text.Json.JsonException)
            {
                return Results.BadRequest(new { ok = false, error = "Invalid JSON payload for LiveOpsConfigDto." });
            }

            if (payload is null)
            {
                return Results.BadRequest(new { ok = false, error = "Request body is required." });
            }

            string updatedBy = context.Request.Headers["X-Admin-Actor"].FirstOrDefault() ?? "admin";
            try
            {
                LiveOpsConfigDto updated = await liveOpsService.UpdateConfigAsync(payload, updatedBy, ct);
                return Results.Ok(updated);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }
        });

        adminGroup.MapGet("/players", async (
            HttpContext context,
            ILiveOpsConfigService liveOpsService,
            CancellationToken ct) =>
        {
            string? query = context.Request.Query["query"].FirstOrDefault();
            int limit = int.TryParse(context.Request.Query["limit"].FirstOrDefault(), out int parsedLimit) && parsedLimit > 0
                ? parsedLimit
                : 50;

            List<AdminPlayerSummaryDto> players = await liveOpsService.SearchPlayersAsync(query, limit, ct);
            return Results.Ok(players);
        });

        adminGroup.MapPut("/players/{userId:long}/entitlements", async (
            long userId,
            HttpContext context,
            ILiveOpsConfigService liveOpsService,
            IClientManager clientManager,
            CancellationToken ct) =>
        {
            UpdatePlayerEntitlementsDto? payload;
            try
            {
                payload = await context.Request.ReadFromJsonAsync<UpdatePlayerEntitlementsDto>(cancellationToken: ct);
            }
            catch (System.Text.Json.JsonException)
            {
                return Results.BadRequest(new { ok = false, error = "Invalid JSON payload for UpdatePlayerEntitlementsDto." });
            }

            if (payload is null)
            {
                return Results.BadRequest(new { ok = false, error = "Request body is required." });
            }

            PlayerEntitlementsDto? updated = await liveOpsService.UpdatePlayerEntitlementsAsync(userId, payload, ct);
            if (updated is null)
            {
                return Results.NotFound(new { ok = false, error = "Player not found." });
            }

            // Keep active online session in sync if the player is currently connected
            IClient? onlineClient = clientManager
                .GetAllLoggedInClients()
                .FirstOrDefault(c => c.User is not null && c.User.Id == userId);
            if (onlineClient?.User is not null)
            {
                onlineClient.User.IsPremium = updated.IsPremium;
            }

            return Results.Ok(updated);
        });

        adminGroup.MapPost("/players/{userId:long}/ban", async (
            long userId,
            HttpContext context,
            ILiveOpsConfigService liveOpsService,
            IClientManager clientManager,
            ILobbyManager lobbyManager,
            ITokenManager tokenManager,
            CancellationToken ct) =>
        {
            AdminBanPlayerDto? payload = null;
            if (context.Request.ContentLength is null or > 0)
            {
                try
                {
                    payload = await context.Request.ReadFromJsonAsync<AdminBanPlayerDto>(cancellationToken: ct);
                }
                catch (System.Text.Json.JsonException)
                {
                    return Results.BadRequest(new { ok = false, error = "Invalid JSON payload for AdminBanPlayerDto." });
                }
            }
            payload ??= new AdminBanPlayerDto();

            bool banned;
            try
            {
                banned = await liveOpsService.BanPlayerAsync(userId, payload, ct);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { ok = false, error = ex.Message });
            }

            if (!banned)
            {
                return Results.NotFound(new { ok = false, error = "Player not found." });
            }

            // Revoke active online session if the banned player is currently connected
            IClient? onlineClient = clientManager
                .GetAllLoggedInClients()
                .FirstOrDefault(c => c.User is not null && c.User.Id == userId);
            if (onlineClient is not null)
            {
                Domain.Lobby? activeLobby = lobbyManager.GetLobbyForClient(onlineClient);
                if (activeLobby is not null)
                {
                    lobbyManager.RemovePlayerFromLobby(onlineClient, activeLobby.Id);
                }
                tokenManager.RemoveTokenForClientIfPresent(onlineClient);
                onlineClient.IsLoggedIn = false;
                onlineClient.User = null;
            }

            return Results.Ok(new
            {
                ok = true,
                userId,
                isBanned = true,
                reason = string.IsNullOrWhiteSpace(payload.Reason) ? "Account suspended by administrator." : payload.Reason.Trim(),
                durationHours = payload.DurationHours
            });
        });

        adminGroup.MapDelete("/players/{userId:long}/ban", async (
            long userId,
            ILiveOpsConfigService liveOpsService,
            CancellationToken ct) =>
        {
            bool unbanned = await liveOpsService.UnbanPlayerAsync(userId, ct);
            if (!unbanned)
            {
                return Results.NotFound(new { ok = false, error = "Player not found." });
            }

            return Results.Ok(new
            {
                ok = true,
                userId,
                isBanned = false
            });
        });
    }

    public static string? ResolveConfiguredAdminKey(IConfiguration? configuration)
    {
        string? envKey = Environment.GetEnvironmentVariable(AdminKeyEnvVar);
        if (!string.IsNullOrWhiteSpace(envKey))
        {
            return envKey.Trim();
        }

        string? flatConfigKey = configuration?[AdminKeyEnvVar];
        if (!string.IsNullOrWhiteSpace(flatConfigKey))
        {
            return flatConfigKey.Trim();
        }

        string? sectionKey = configuration?[AdminKeyConfigPath];
        if (!string.IsNullOrWhiteSpace(sectionKey))
        {
            return sectionKey.Trim();
        }

        return null;
    }

    private static async ValueTask<object?> AdminKeyAuthorizationFilter(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        HttpContext httpContext = context.HttpContext;
        IConfiguration configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        IHostEnvironment hostEnvironment = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();

        string? expectedKey = ResolveConfiguredAdminKey(configuration);
        if (string.IsNullOrWhiteSpace(expectedKey))
        {
            if (hostEnvironment.IsProduction())
            {
                return Results.Json(
                    new { ok = false, error = "LiveOps admin key is not configured." },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            return Results.Unauthorized();
        }

        string? providedKey = httpContext.Request.Headers[AdminKeyHeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(providedKey))
        {
            return Results.Unauthorized();
        }

        byte[] expectedBytes = Encoding.UTF8.GetBytes(expectedKey);
        byte[] providedBytes = Encoding.UTF8.GetBytes(providedKey.Trim());
        if (expectedBytes.Length != providedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            return Results.Unauthorized();
        }

        return await next(context);
    }
}
