namespace DominoCommon.com.domino.common.Scripts
{
    /// <summary>
    /// Shared client release metadata synced between DominoCommon, DominoServer defaults,
    /// Unity runtime update checks, and RoatanAndroidBuilder.
    /// </summary>
    public static class RoatanBuildConstants
    {
        public const string ClientVersion = "1.2.0";
        public const int ClientVersionCode = 3;
        public const int DefaultMinSupportedVersionCode = 1;
        public const string DefaultAndroidStoreUrl = "https://apkpure.com/p/com.roatandomino.game";
        public const string DefaultIosStoreUrl = "https://apps.apple.com/app/com.roatandomino.game";
        public const string DefaultReleaseNotes = "High-fidelity large mobile UI redesign, unread chat alerts, and improved online stability.";
    }
}
