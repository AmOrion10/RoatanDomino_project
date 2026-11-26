using System.Net;
using System.Net.Http.Json;

using DominoCommon.com.domino.common.Scripts;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NFluent;

using Web;

namespace UnitTests;

public class RoatanAppVersionTests
{
    [Fact]
    public async Task GetAppVersionEndpoint_ReturnsHttp200AndValidDefaultManifest()
    {
        await using WebApplication app = BuildTestHost(overrides: null);
        await app.StartAsync();

        using HttpClient client = CreateHttpClient(app);
        using HttpResponseMessage response = await client.GetAsync(AppVersionEndpoint.Route);

        Check.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

        AppVersionInfo? payload = await response.Content.ReadFromJsonAsync<AppVersionInfo>();
        Check.That(payload).IsNotNull();
        Check.That(payload!.LatestVersion).IsEqualTo("1.1.0");
        Check.That(payload.LatestVersionCode).IsEqualTo(RoatanBuildConstants.ClientVersionCode);
        Check.That(payload.LatestVersionCode).IsEqualTo(2);
        Check.That(payload.MinSupportedVersionCode).IsEqualTo(1);
        Check.That(payload.AndroidStoreUrl).IsEqualTo("https://apkpure.com/p/com.roatandomino.game");
        Check.That(payload.IosStoreUrl).IsEqualTo("https://apps.apple.com/app/com.roatandomino.game");
        Check.That(payload.ReleaseNotes).Not.IsNullOrEmpty();
    }

    [Fact]
    public async Task GetAppVersionEndpoint_RespectsAppVersionConfigurationOverrides()
    {
        Dictionary<string, string?> overrides = new()
        {
            ["AppVersion:LatestVersion"] = "1.3.0",
            ["AppVersion:LatestVersionCode"] = "5",
            ["AppVersion:MinSupportedVersionCode"] = "3",
            ["AppVersion:AndroidStoreUrl"] = "https://play.google.com/store/apps/details?id=com.roatandomino.game",
            ["AppVersion:IosStoreUrl"] = "https://apps.apple.com/us/app/roatan-domino/id123456789",
            ["AppVersion:ReleaseNotes"] = "Tournament ladders and custom Caribbean tables."
        };

        await using WebApplication app = BuildTestHost(overrides);
        await app.StartAsync();

        using HttpClient client = CreateHttpClient(app);
        using HttpResponseMessage response = await client.GetAsync(AppVersionEndpoint.Route);

        Check.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

        AppVersionInfo? payload = await response.Content.ReadFromJsonAsync<AppVersionInfo>();
        Check.That(payload).IsNotNull();
        Check.That(payload!.LatestVersion).IsEqualTo("1.3.0");
        Check.That(payload.LatestVersionCode).IsEqualTo(5);
        Check.That(payload.MinSupportedVersionCode).IsEqualTo(3);
        Check.That(payload.AndroidStoreUrl).IsEqualTo("https://play.google.com/store/apps/details?id=com.roatandomino.game");
        Check.That(payload.IosStoreUrl).IsEqualTo("https://apps.apple.com/us/app/roatan-domino/id123456789");
        Check.That(payload.ReleaseNotes).IsEqualTo("Tournament ladders and custom Caribbean tables.");
    }

    [Fact]
    public void Resolve_RespectsFlatEnvironmentOverrideKeys()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AppVersion:LatestVersion"] = "1.1.0",
                ["AppVersion:LatestVersionCode"] = "2",
                ["APP_LATEST_VERSION"] = "2.0.0",
                ["APP_LATEST_VERSION_CODE"] = "10",
                ["APP_MIN_SUPPORTED_VERSION_CODE"] = "4",
                ["APP_ANDROID_STORE_URL"] = "https://apkpure.com/p/com.roatandomino.game?v=2",
                ["APP_IOS_STORE_URL"] = "https://apps.apple.com/app/com.roatandomino.game?v=2",
                ["APP_RELEASE_NOTES"] = "Major 2.0 release."
            })
            .Build();

        AppVersionInfo info = AppVersionEndpoint.Resolve(config);
        Check.That(info.LatestVersion).IsEqualTo("2.0.0");
        Check.That(info.LatestVersionCode).IsEqualTo(10);
        Check.That(info.MinSupportedVersionCode).IsEqualTo(4);
        Check.That(info.AndroidStoreUrl).IsEqualTo("https://apkpure.com/p/com.roatandomino.game?v=2");
        Check.That(info.IosStoreUrl).IsEqualTo("https://apps.apple.com/app/com.roatandomino.game?v=2");
        Check.That(info.ReleaseNotes).IsEqualTo("Major 2.0 release.");
    }

    private static WebApplication BuildTestHost(IDictionary<string, string?>? overrides)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        if (overrides is not null)
        {
            builder.Configuration.AddInMemoryCollection(overrides);
        }

        WebApplication app = builder.Build();
        AppVersionEndpoint.MapAppVersionEndpoint(app);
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
}
