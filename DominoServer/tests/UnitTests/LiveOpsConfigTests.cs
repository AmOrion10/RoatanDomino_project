using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using Application;
using Application.Common;
using Application.Exceptions.Connection;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Interfaces.Repositories;

using CommonTests.Fixtures;

using Domain;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

using Infrastructure;
using Infrastructure.Database;
using Infrastructure.Database.Entities;
using Infrastructure.ExtensionMethods;
using Infrastructure.Services;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using NFluent;

using Web;

namespace UnitTests;

public class LiveOpsConfigTests
{
    private const string TestAdminKey = "roatan-liveops-test-secret-key-2026";

    [Fact]
    public async Task SeedAndGetPublicConfig_SeedsDefaultConfigAndReturnsAnonymousEntitlements()
    {
        string dbName = $"LiveOpsSeed_{Guid.NewGuid():N}";
        await using WebApplication app = BuildTestHost(dbName, TestAdminKey);
        await app.StartAsync();

        await Program.SeedReferenceDataIfNeededAsync(app.Services, NullLogger.Instance);

        using (IServiceScope scope = app.Services.CreateScope())
        {
            ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            List<LiveOpsConfigEntity> rows = await db.LiveOpsConfigs.ToListAsync();
            Check.That(rows.Count).IsEqualTo(1);
            Check.That(rows[0].ConfigVersion).IsEqualTo(1);
        }

        using HttpClient client = CreateHttpClient(app);
        using HttpResponseMessage response = await client.GetAsync(LiveOpsEndpoints.PublicConfigRoute);
        Check.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

        PlayerConfigResponseDto? payload = await response.Content.ReadFromJsonAsync<PlayerConfigResponseDto>();
        Check.That(payload).IsNotNull();
        Check.That(payload!.Config.ConfigVersion).IsEqualTo(1);
        Check.That(payload.Config.Maintenance.IsEnabled).IsFalse();
        Check.That(payload.Config.Maintenance.AllowAdmins).IsTrue();

        Check.That(payload.Config.Features.Keys).Contains(
            "sandbox_studio",
            "pro_bot_difficulty",
            "vertical_table_style",
            "teams_crews",
            "spectate_live",
            "custom_private_tables");

        Check.That(payload.Config.Themes.Select(t => t.ThemeId)).ContainsExactly(
            "classic_roatan",
            "mahogany_gold",
            "caribbean_night",
            "obsidian_bones");
        Check.That(payload.Config.Themes.First(t => t.ThemeId == "classic_roatan").UnlockedByDefault).IsTrue();
        Check.That(payload.Config.Themes.First(t => t.ThemeId == "obsidian_bones").RequiresPremium).IsTrue();
        Check.That(payload.Config.Themes.First(t => t.ThemeId == "obsidian_bones").UnlockedByDefault).IsFalse();

        Check.That(payload.Config.MenuVisibility.Keys).Contains(
            "show_sandbox_menu",
            "show_themes_settings",
            "show_table_style_setting",
            "show_social_privacy_settings");

        Check.That(payload.Config.GameplayTuning.DefaultTurnTimerSeconds).IsEqualTo(10);
        Check.That(payload.Config.GameplayTuning.DefaultAutoSkipSeconds).IsEqualTo(5);
        Check.That(payload.Config.GameplayTuning.PadnaPoseTimerSeconds).IsEqualTo(25);
        Check.That(payload.Config.GameplayTuning.AbandonmentEloPenalty).IsEqualTo(15);

        Check.That(payload.Entitlements.UserId).IsEqualTo(0);
        Check.That(payload.Entitlements.IsPremium).IsFalse();
        Check.That(payload.Entitlements.UnlockedThemes).IsEmpty();
        Check.That(payload.Entitlements.IsBanned).IsFalse();
    }

    [Fact]
    public async Task AdminEndpoints_EnforceAdminKeyAndPersistConfigVersionIncrements()
    {
        string dbName = $"LiveOpsAdmin_{Guid.NewGuid():N}";
        await using WebApplication app = BuildTestHost(dbName, TestAdminKey);
        await app.StartAsync();

        using HttpClient client = CreateHttpClient(app);

        // Missing key -> 401
        using (HttpResponseMessage noKeyResp = await client.GetAsync("/api/admin/config"))
        {
            Check.That(noKeyResp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // Wrong key -> 401
        using (HttpRequestMessage wrongKeyReq = new(HttpMethod.Get, "/api/admin/config"))
        {
            wrongKeyReq.Headers.Add(LiveOpsEndpoints.AdminKeyHeaderName, "wrong-key");
            using HttpResponseMessage wrongKeyResp = await client.SendAsync(wrongKeyReq);
            Check.That(wrongKeyResp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // Valid key -> 200
        LiveOpsConfigDto? initialConfig;
        using (HttpRequestMessage getReq = CreateAdminRequest(HttpMethod.Get, "/api/admin/config", TestAdminKey))
        {
            using HttpResponseMessage getResp = await client.SendAsync(getReq);
            Check.That(getResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            initialConfig = await getResp.Content.ReadFromJsonAsync<LiveOpsConfigDto>();
        }

        Check.That(initialConfig).IsNotNull();
        Check.That(initialConfig!.ConfigVersion).IsEqualTo(1);

        // Update config via PUT /api/admin/config
        initialConfig.Maintenance.IsEnabled = true;
        initialConfig.Maintenance.Message = "Island server upgrade in progress.";
        initialConfig.Features["sandbox_studio"].RequiresPremium = true;
        initialConfig.GameplayTuning.DefaultTurnTimerSeconds = 12;
        initialConfig.AppVersion.LatestVersion = "1.2.1-hotfix";
        initialConfig.AppVersion.ForceUpdateMessage = "Critical hotfix available.";

        LiveOpsConfigDto? updatedConfig;
        using (HttpRequestMessage putReq = CreateAdminRequest(HttpMethod.Put, "/api/admin/config", TestAdminKey))
        {
            putReq.Content = JsonContent.Create(initialConfig);
            using HttpResponseMessage putResp = await client.SendAsync(putReq);
            Check.That(putResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            updatedConfig = await putResp.Content.ReadFromJsonAsync<LiveOpsConfigDto>();
        }

        Check.That(updatedConfig).IsNotNull();
        Check.That(updatedConfig!.ConfigVersion).IsEqualTo(2);
        Check.That(updatedConfig.Maintenance.IsEnabled).IsTrue();
        Check.That(updatedConfig.Features["sandbox_studio"].RequiresPremium).IsTrue();
        Check.That(updatedConfig.GameplayTuning.DefaultTurnTimerSeconds).IsEqualTo(12);

        // Verify persistence in DB even after clearing in-memory cache
        ILiveOpsConfigService service = app.Services.GetRequiredService<ILiveOpsConfigService>();
        service.InvalidateCache();

        using (HttpResponseMessage publicResp = await client.GetAsync(LiveOpsEndpoints.PublicConfigRoute))
        {
            Check.That(publicResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            PlayerConfigResponseDto? publicConfig = await publicResp.Content.ReadFromJsonAsync<PlayerConfigResponseDto>();
            Check.That(publicConfig).IsNotNull();
            Check.That(publicConfig!.Config.ConfigVersion).IsEqualTo(2);
            Check.That(publicConfig.Config.Maintenance.IsEnabled).IsTrue();
            Check.That(publicConfig.Config.GameplayTuning.DefaultTurnTimerSeconds).IsEqualTo(12);
        }

        // Verify AppVersionEndpoint optional override layer picks up LiveOps AppVersion fields
        using (HttpResponseMessage appVersionResp = await client.GetAsync(AppVersionEndpoint.Route))
        {
            Check.That(appVersionResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            AppVersionInfo? versionInfo = await appVersionResp.Content.ReadFromJsonAsync<AppVersionInfo>();
            Check.That(versionInfo).IsNotNull();
            Check.That(versionInfo!.LatestVersion).IsEqualTo("1.2.1-hotfix");
            Check.That(versionInfo.ReleaseNotes).IsEqualTo("Critical hotfix available.");
        }
    }

    [Fact]
    public async Task AdminEndpoints_Return503InProductionWhenAdminKeyIsNotConfigured()
    {
        string? previousEnvKey = Environment.GetEnvironmentVariable(LiveOpsEndpoints.AdminKeyEnvVar);
        try
        {
            Environment.SetEnvironmentVariable(LiveOpsEndpoints.AdminKeyEnvVar, null);

            string dbName = $"LiveOpsProdNoKey_{Guid.NewGuid():N}";
            await using WebApplication app = BuildTestHost(dbName, adminKey: null, environmentName: "Production");
            await app.StartAsync();

            using HttpClient client = CreateHttpClient(app);
            using HttpRequestMessage req = new(HttpMethod.Get, "/api/admin/config");
            req.Headers.Add(LiveOpsEndpoints.AdminKeyHeaderName, "anything");

            using HttpResponseMessage resp = await client.SendAsync(req);
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            Environment.SetEnvironmentVariable(LiveOpsEndpoints.AdminKeyEnvVar, previousEnvKey);
        }
    }

    [Fact]
    public async Task AdminPlayerManagement_UpdatesEntitlementsAndEnforcesBanAndUnbanOnLogin()
    {
        string dbName = $"LiveOpsPlayers_{Guid.NewGuid():N}";
        await using WebApplication app = BuildTestHost(dbName, TestAdminKey);
        await app.StartAsync();

        User createdUser = await SeedUserAsync(app.Services, "RoatanVip", "vip@roatan.test", "StrongPass1!");

        using HttpClient client = CreateHttpClient(app);

        // Search player by login
        using (HttpRequestMessage searchReq = CreateAdminRequest(HttpMethod.Get, "/api/admin/players?query=roatanvip&limit=50", TestAdminKey))
        {
            using HttpResponseMessage searchResp = await client.SendAsync(searchReq);
            Check.That(searchResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            List<AdminPlayerSummaryDto>? results = await searchResp.Content.ReadFromJsonAsync<List<AdminPlayerSummaryDto>>();
            Check.That(results).IsNotNull();
            Check.That(results!.Count).IsEqualTo(1);
            Check.That(results[0].Id).IsEqualTo(createdUser.Id);
            Check.That(results[0].Email).IsEqualTo("vip@roatan.test");
            Check.That(results[0].IsPremium).IsFalse();
            Check.That(results[0].IsBanned).IsFalse();
        }

        // Update entitlements: grant premium + unlocked themes
        UpdatePlayerEntitlementsDto entUpdate = new()
        {
            IsPremium = true,
            UnlockedThemes = new List<string> { "mahogany_gold", "obsidian_bones" }
        };
        using (HttpRequestMessage entReq = CreateAdminRequest(HttpMethod.Put, $"/api/admin/players/{createdUser.Id}/entitlements", TestAdminKey))
        {
            entReq.Content = JsonContent.Create(entUpdate);
            using HttpResponseMessage entResp = await client.SendAsync(entReq);
            Check.That(entResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            PlayerEntitlementsDto? updated = await entResp.Content.ReadFromJsonAsync<PlayerEntitlementsDto>();
            Check.That(updated).IsNotNull();
            Check.That(updated!.IsPremium).IsTrue();
            Check.That(updated.UnlockedThemes).ContainsExactly("mahogany_gold", "obsidian_bones");
        }

        // Verify GET /api/config?userId={id} returns updated entitlements
        using (HttpResponseMessage cfgResp = await client.GetAsync($"/api/config?userId={createdUser.Id}"))
        {
            Check.That(cfgResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            PlayerConfigResponseDto? cfg = await cfgResp.Content.ReadFromJsonAsync<PlayerConfigResponseDto>();
            Check.That(cfg).IsNotNull();
            Check.That(cfg!.Entitlements.UserId).IsEqualTo(createdUser.Id);
            Check.That(cfg.Entitlements.IsPremium).IsTrue();
            Check.That(cfg.Entitlements.UnlockedThemes).ContainsExactly("mahogany_gold", "obsidian_bones");
            Check.That(cfg.Entitlements.IsBanned).IsFalse();
        }

        // Also verify GET /api/config with valid Bearer token returns entitlements
        using ClientMock onlineClient = RegisterOnlineClient(app.Services, createdUser, out Guid sessionToken);
        using (HttpRequestMessage tokenCfgReq = new(HttpMethod.Get, LiveOpsEndpoints.PublicConfigRoute))
        {
            tokenCfgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sessionToken.ToString());
            using HttpResponseMessage tokenCfgResp = await client.SendAsync(tokenCfgReq);
            Check.That(tokenCfgResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            PlayerConfigResponseDto? cfg = await tokenCfgResp.Content.ReadFromJsonAsync<PlayerConfigResponseDto>();
            Check.That(cfg!.Entitlements.UserId).IsEqualTo(createdUser.Id);
            Check.That(cfg.Entitlements.IsPremium).IsTrue();
        }

        // Ban player (timed 24h ban)
        using (HttpRequestMessage banReq = CreateAdminRequest(HttpMethod.Post, $"/api/admin/players/{createdUser.Id}/ban", TestAdminKey))
        {
            banReq.Content = JsonContent.Create(new AdminBanPlayerDto
            {
                Reason = "Collusion detected",
                DurationHours = 24
            });
            using HttpResponseMessage banResp = await client.SendAsync(banReq);
            Check.That(banResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        // Active online session was revoked upon ban
        Check.That(onlineClient.IsLoggedIn).IsFalse();

        // Login via UserRepository rejects banned account cleanly
        using (IServiceScope scope = app.Services.CreateScope())
        {
            IUserRepository userRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            AccountBannedException ex = await Assert.ThrowsAsync<AccountBannedException>(() =>
                userRepo.Login("RoatanVip", "StrongPass1!"));
            Check.That(ex.Message).Contains("Collusion detected");
            Check.That(ex.ToErrorType()).IsEqualTo(ErrorTypes.AccountBanned);
        }

        // GET /api/config reflects IsBanned = true
        using (HttpResponseMessage bannedCfgResp = await client.GetAsync($"/api/config?userId={createdUser.Id}"))
        {
            PlayerConfigResponseDto? cfg = await bannedCfgResp.Content.ReadFromJsonAsync<PlayerConfigResponseDto>();
            Check.That(cfg!.Entitlements.IsBanned).IsTrue();
        }

        // Unban player
        using (HttpRequestMessage unbanReq = CreateAdminRequest(HttpMethod.Delete, $"/api/admin/players/{createdUser.Id}/ban", TestAdminKey))
        {
            using HttpResponseMessage unbanResp = await client.SendAsync(unbanReq);
            Check.That(unbanResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        // Login succeeds again after unban
        using (IServiceScope scope = app.Services.CreateScope())
        {
            IUserRepository userRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            User? loggedIn = await userRepo.Login("RoatanVip", "StrongPass1!");
            Check.That(loggedIn).IsNotNull();
            Check.That(loggedIn!.Id).IsEqualTo(createdUser.Id);
            Check.That(loggedIn.IsPremium).IsTrue();
        }
    }

    [Fact]
    public async Task DeleteAccountEndpoint_AlwaysRequiresValidAuthenticatedSessionToken()
    {
        string dbName = $"LiveOpsDeleteAuth_{Guid.NewGuid():N}";
        await using WebApplication app = BuildTestHost(dbName, TestAdminKey);
        await app.StartAsync();

        User victim = await SeedUserAsync(app.Services, "VictimUser", "victim@roatan.test", "StrongPass1!");
        User attacker = await SeedUserAsync(app.Services, "AttackerUser", "attacker@roatan.test", "StrongPass1!");

        using HttpClient client = CreateHttpClient(app);

        // 1. Offline user with userId & no token -> 401 Unauthorized
        using (HttpResponseMessage resp = await client.DeleteAsync($"/auth/account?userId={victim.Id}"))
        {
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // 2. Offline user with email & no token -> 401 Unauthorized
        using (HttpResponseMessage resp = await client.DeleteAsync($"/auth/account?email={Uri.EscapeDataString(victim.Email)}"))
        {
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // 3. Offline user with random GUID token -> 401 Unauthorized
        using (HttpRequestMessage req = new(HttpMethod.Delete, $"/auth/account?userId={victim.Id}"))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Guid.NewGuid().ToString());
            using HttpResponseMessage resp = await client.SendAsync(req);
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // Register both users as logged in
        using ClientMock victimClient = RegisterOnlineClient(app.Services, victim, out Guid victimToken);
        using ClientMock attackerClient = RegisterOnlineClient(app.Services, attacker, out Guid attackerToken);

        // 4. Online user with NO token -> 401 Unauthorized
        using (HttpResponseMessage resp = await client.DeleteAsync($"/auth/account?userId={victim.Id}"))
        {
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // 5. Attacker tries to delete Victim using Attacker's valid token -> 401 Unauthorized
        using (HttpRequestMessage req = new(HttpMethod.Delete, $"/auth/account?userId={victim.Id}"))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", attackerToken.ToString());
            using HttpResponseMessage resp = await client.SendAsync(req);
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
        }

        // Verify victim still exists in DB
        using (IServiceScope scope = app.Services.CreateScope())
        {
            ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Check.That(await db.Users.AnyAsync(u => u.Id == victim.Id)).IsTrue();
        }

        // 6. Victim deletes own account with valid Bearer token -> 200 OK
        using (HttpRequestMessage req = new(HttpMethod.Delete, $"/auth/account?userId={victim.Id}"))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", victimToken.ToString());
            using HttpResponseMessage resp = await client.SendAsync(req);
            Check.That(resp.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        Check.That(victimClient.IsLoggedIn).IsFalse();
        using (IServiceScope scope = app.Services.CreateScope())
        {
            ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Check.That(await db.Users.AnyAsync(u => u.Id == victim.Id)).IsFalse();
            Check.That(await db.Users.AnyAsync(u => u.Id == attacker.Id)).IsTrue();
        }
    }

    [Fact]
    public async Task AdminControlPanelStaticAssets_ExistAndAreServedAtAdminRouteWithoutBreakingRoot()
    {
        string adminRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot", "admin");
        Check.That(File.Exists(Path.Combine(adminRoot, "index.html"))).IsTrue();
        Check.That(File.Exists(Path.Combine(adminRoot, "styles.css"))).IsTrue();
        Check.That(File.Exists(Path.Combine(adminRoot, "app.js"))).IsTrue();

        string dbName = $"LiveOpsAdminStatic_{Guid.NewGuid():N}";
        await using WebApplication app = BuildTestHost(dbName, TestAdminKey);
        await app.StartAsync();

        using HttpClient client = CreateHttpClient(app);

        // GET /admin redirects cleanly to /admin/ and returns index.html
        using (HttpResponseMessage adminResp = await client.GetAsync("/admin"))
        {
            Check.That(adminResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            Check.That(adminResp.Content.Headers.ContentType?.MediaType).IsEqualTo("text/html");
            string html = await adminResp.Content.ReadAsStringAsync();
            Check.That(html).Contains("LiveOps Control Panel");
            Check.That(html).Contains("/admin/styles.css");
            Check.That(html).Contains("/admin/app.js");
        }

        // GET /admin/ serves index.html directly via UseDefaultFiles + UseStaticFiles
        using (HttpResponseMessage adminSlashResp = await client.GetAsync("/admin/"))
        {
            Check.That(adminSlashResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            Check.That(adminSlashResp.Content.Headers.ContentType?.MediaType).IsEqualTo("text/html");
        }

        // CSS & JS static assets are served with 200 OK
        using (HttpResponseMessage cssResp = await client.GetAsync("/admin/styles.css"))
        {
            Check.That(cssResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            string css = await cssResp.Content.ReadAsStringAsync();
            Check.That(css).Contains("#0D2238");
            Check.That(css).Contains("#E8B931");
        }

        using (HttpResponseMessage jsResp = await client.GetAsync("/admin/app.js"))
        {
            Check.That(jsResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            string js = await jsResp.Content.ReadAsStringAsync();
            Check.That(js).Contains("/api/admin/config");
            Check.That(js).Contains("X-Admin-Key");
        }

        // GET / still resolves to the root status JSON endpoint
        using (HttpResponseMessage rootResp = await client.GetAsync("/"))
        {
            Check.That(rootResp.StatusCode).IsEqualTo(HttpStatusCode.OK);
            string rootBody = await rootResp.Content.ReadAsStringAsync();
            Check.That(rootBody).Contains("DominoServer");
        }
    }

    private static WebApplication BuildTestHost(string dbName, string? adminKey, string environmentName = "Development")
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName,
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        Dictionary<string, string?> configValues = new()
        {
            ["UseInMemoryDatabase"] = "true",
            [LiveOpsEndpoints.AdminKeyConfigPath] = adminKey ?? string.Empty
        };
        builder.Configuration.AddInMemoryCollection(configValues);

        builder.Services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddApplication();

        // Replace shared InMemory DB with a per-test isolated InMemory DB
        ServiceDescriptor? existingDbDescriptor = builder.Services.FirstOrDefault(
            d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
        if (existingDbDescriptor is not null)
        {
            builder.Services.Remove(existingDbDescriptor);
        }
        builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(dbName));

        WebApplication app = builder.Build();
        LiveOpsEndpoints.UseAdminControlPanelStaticFiles(app);
        Program.MapDeleteAccountEndpoint(app);
        AppVersionEndpoint.MapAppVersionEndpoint(app);
        LiveOpsEndpoints.MapLiveOpsEndpoints(app);
        app.Map("/", () => Results.Ok(new { service = "DominoServer", status = "running" }));
        return app;
    }

    private static HttpClient CreateHttpClient(WebApplication app)
    {
        IServer server = app.Services.GetRequiredService<IServer>();
        IServerAddressesFeature? addresses = server.Features.Get<IServerAddressesFeature>();
        string baseAddress = addresses?.Addresses.FirstOrDefault()
            ?? throw new InvalidOperationException("Test server failed to bind an ephemeral address.");
        return new HttpClient { BaseAddress = new Uri(baseAddress) };
    }

    private static HttpRequestMessage CreateAdminRequest(HttpMethod method, string uri, string adminKey)
    {
        HttpRequestMessage req = new(method, uri);
        req.Headers.Add(LiveOpsEndpoints.AdminKeyHeaderName, adminKey);
        return req;
    }

    private static async Task<User> SeedUserAsync(IServiceProvider services, string login, string email, string password)
    {
        using IServiceScope scope = services.CreateScope();
        IUserRepository userRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        return await userRepo.Create(new User(email, login), password, new DateOnly(1995, 6, 15));
    }

    private static ClientMock RegisterOnlineClient(IServiceProvider services, User user, out Guid token)
    {
        IClientManager clientManager = services.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = services.GetRequiredService<ITokenManager>();

        ClientMock mock = new()
        {
            User = user,
            IsLoggedIn = true
        };
        clientManager.ConfigureMaxClients(200);
        clientManager.HandleNewClient(mock);
        token = tokenManager.GenerateTokenForClient(mock);
        return mock;
    }
}
