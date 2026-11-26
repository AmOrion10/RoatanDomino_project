using DominoCommon.com.domino.common.Scripts;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;

namespace Web;

public static class AppVersionEndpoint
{
    public const string Route = "/api/app-version";

    public static void MapAppVersionEndpoint(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Route, (IConfiguration configuration) => Results.Ok(Resolve(configuration)));
    }

    public static AppVersionInfo Resolve(IConfiguration? configuration)
    {
        IConfigurationSection? section = configuration?.GetSection("AppVersion");

        string latestVersion = ResolveString(
            configuration,
            section?["LatestVersion"],
            "APP_LATEST_VERSION",
            RoatanBuildConstants.ClientVersion);

        int latestVersionCode = ResolveInt(
            configuration,
            section?["LatestVersionCode"],
            "APP_LATEST_VERSION_CODE",
            RoatanBuildConstants.ClientVersionCode);

        int minSupportedVersionCode = ResolveInt(
            configuration,
            section?["MinSupportedVersionCode"],
            "APP_MIN_SUPPORTED_VERSION_CODE",
            RoatanBuildConstants.DefaultMinSupportedVersionCode);

        string androidStoreUrl = ResolveString(
            configuration,
            section?["AndroidStoreUrl"],
            "APP_ANDROID_STORE_URL",
            RoatanBuildConstants.DefaultAndroidStoreUrl);

        string iosStoreUrl = ResolveString(
            configuration,
            section?["IosStoreUrl"],
            "APP_IOS_STORE_URL",
            RoatanBuildConstants.DefaultIosStoreUrl);

        string releaseNotes = ResolveString(
            configuration,
            section?["ReleaseNotes"],
            "APP_RELEASE_NOTES",
            RoatanBuildConstants.DefaultReleaseNotes);

        return new AppVersionInfo
        {
            LatestVersion = latestVersion,
            LatestVersionCode = latestVersionCode,
            MinSupportedVersionCode = minSupportedVersionCode,
            AndroidStoreUrl = androidStoreUrl,
            IosStoreUrl = iosStoreUrl,
            ReleaseNotes = releaseNotes
        };
    }

    private static string ResolveString(IConfiguration? configuration, string? sectionValue, string flatKey, string fallback)
    {
        // Flat environment variable / flat config override takes precedence if explicitly set,
        // followed by standard AppVersion:* section (appsettings.json or AppVersion__* env vars).
        string? flatValue = configuration?[flatKey];
        if (!string.IsNullOrWhiteSpace(flatValue))
        {
            return flatValue.Trim();
        }

        if (!string.IsNullOrWhiteSpace(sectionValue))
        {
            return sectionValue.Trim();
        }

        return fallback;
    }

    private static int ResolveInt(IConfiguration? configuration, string? sectionValue, string flatKey, int fallback)
    {
        string? flatValue = configuration?[flatKey];
        if (!string.IsNullOrWhiteSpace(flatValue) && int.TryParse(flatValue.Trim(), out int flatParsed) && flatParsed > 0)
        {
            return flatParsed;
        }

        if (!string.IsNullOrWhiteSpace(sectionValue) && int.TryParse(sectionValue.Trim(), out int sectionParsed) && sectionParsed > 0)
        {
            return sectionParsed;
        }

        return fallback;
    }
}
