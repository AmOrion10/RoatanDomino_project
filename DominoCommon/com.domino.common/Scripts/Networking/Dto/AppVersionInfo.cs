using System;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto
{
    /// <summary>
    /// Store-compliant app version manifest served by GET /api/app-version.
    /// Comparisons use integer version codes (LatestVersionCode / MinSupportedVersionCode)
    /// rather than fragile semver string parsing.
    /// </summary>
    [Serializable]
    public class AppVersionInfo
    {
        public string LatestVersion { get; set; } = RoatanBuildConstants.ClientVersion;
        public int LatestVersionCode { get; set; } = RoatanBuildConstants.ClientVersionCode;
        public int MinSupportedVersionCode { get; set; } = RoatanBuildConstants.DefaultMinSupportedVersionCode;
        public string AndroidStoreUrl { get; set; } = RoatanBuildConstants.DefaultAndroidStoreUrl;
        public string IosStoreUrl { get; set; } = RoatanBuildConstants.DefaultIosStoreUrl;
        public string ReleaseNotes { get; set; } = RoatanBuildConstants.DefaultReleaseNotes;
    }
}
