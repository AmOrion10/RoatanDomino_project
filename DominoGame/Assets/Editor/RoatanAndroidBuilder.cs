using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using DominoCommon.com.domino.common.Scripts;
using UnityEditor;
#if UNITY_ANDROID
using UnityEditor.Android;
#endif
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

public static class RoatanAndroidBuilder
{
    public const string DefaultApkOutputPath = "Builds/Android/RoatanDomino.apk";
    public const string FallbackScenePath = "Assets/Scenes/TutorialScene.unity";
    public const string SecondaryFallbackScenePath = "Assets/Scenes/MenuScene.unity";
    public const string AppIconAssetPath = "Assets/Resources/Images/RoatanAppIcon.png";
    public const string DefaultKeystoreFileName = "roatan-domino-release.keystore";
    public const int PreferredMaxTargetApiLevel = 35;
    public const int PreferredMinTargetApiLevel = 34;

    [MenuItem("Roatan Domino/Verify Release Keystore Setup")]
    public static void VerifyReleaseKeystoreSetup()
    {
        bool releaseSigned = ConfigureReleaseSigning(out bool clearSecretsAfterBuild);
        string signingLabel = releaseSigned ? "RELEASE-SIGNED" : "DEBUG-SIGNED";
        string keystorePath = PlayerSettings.Android.keystoreName;
        string keyAlias = PlayerSettings.Android.keyaliasName;

        if (clearSecretsAfterBuild)
        {
            ClearTransientSigningSettings();
        }

        if (releaseSigned)
        {
            Debug.Log($"[RoatanAndroidBuilder] Keystore verification PASSED ({signingLabel}): keystore='{keystorePath}', alias='{keyAlias}' (ProjectSettings kept clean).");
        }
        else
        {
            Debug.LogError($"[RoatanAndroidBuilder] Keystore verification FAILED ({signingLabel}): Release keystore credentials could not be resolved.");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
        }
    }

    [MenuItem("Roatan Domino/Build Android APK")]
    public static void BuildAndroidApk()
    {
        ConfigureMobilePlayerSettings();
        ConfigureAppIcon();
        bool releaseSigned = ConfigureReleaseSigning(out bool clearSecretsAfterBuild);

        string fullOutputPath = Path.GetFullPath(DefaultApkOutputPath);
        string outputDir = Path.GetDirectoryName(fullOutputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        bool existedBeforeBuild = File.Exists(fullOutputPath);
        string[] scenes = ResolveBuildScenes();
        if (scenes.Length == 0)
        {
            if (clearSecretsAfterBuild)
            {
                ClearTransientSigningSettings();
            }

            Debug.LogError($"[RoatanAndroidBuilder] Build aborted: no valid build scenes found (checked active scene, EditorBuildSettings, and fallback '{FallbackScenePath}').");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
            return;
        }

        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.development = false;

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = DefaultApkOutputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        string signingLabel = releaseSigned ? "RELEASE-SIGNED" : "DEBUG-SIGNED";
        int targetSdkApi = (int)PlayerSettings.Android.targetSdkVersion;
        string targetSdkLabel = targetSdkApi > 0 ? $"API {targetSdkApi}" : "Auto (Highest Installed)";
        Debug.Log($"[RoatanAndroidBuilder] Starting Android ARM64/IL2CPP APK build ({signingLabel} | targetSdk={targetSdkLabel}) -> {fullOutputPath} ({scenes.Length} scenes: {string.Join(", ", scenes)})...");

        BuildReport report;
        try
        {
            report = BuildPipeline.BuildPlayer(options);
        }
        finally
        {
            // Clear auto-loaded keystore path/secrets so ProjectSettings.asset never stores machine-specific paths or credentials
            if (clearSecretsAfterBuild)
            {
                ClearTransientSigningSettings();
            }
        }

        BuildSummary summary = report.summary;
        string commitHash = GetGitShortCommitHash();

        if (summary.result == BuildResult.Succeeded)
        {
            long fileBytes = File.Exists(fullOutputPath) ? new FileInfo(fullOutputPath).Length : (long)summary.totalSize;
            double sizeMb = fileBytes / (1024d * 1024d);
            string actionWord = existedBeforeBuild ? "Overwrote" : "Created";
            Debug.Log($"[RoatanAndroidBuilder] Build SUCCEEDED ({signingLabel} | commit {commitHash})! {actionWord} APK: {fullOutputPath} ({sizeMb:F2} MB / {fileBytes:N0} bytes)");
        }
        else
        {
            Debug.LogError($"[RoatanAndroidBuilder] Build FAILED ({signingLabel} | commit {commitHash}): {summary.result} (Errors: {summary.totalErrors})");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
        }
    }

    public static string[] ResolveBuildScenes()
    {
        List<string> resolved = EditorBuildSettings.scenes
            .Where(s => s != null && s.enabled && !string.IsNullOrEmpty(s.path) && File.Exists(s.path))
            .Select(s => s.path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Scene activeScene = EditorSceneManager.GetActiveScene();
        bool activeSceneIsSaved = activeScene.IsValid()
            && !string.IsNullOrEmpty(activeScene.path)
            && File.Exists(activeScene.path);

        if (resolved.Count == 0)
        {
            if (activeSceneIsSaved)
            {
                resolved.Add(activeScene.path);
            }
            else
            {
                Debug.LogWarning($"[RoatanAndroidBuilder] Active scene is unsaved/Untitled and EditorBuildSettings has no enabled scenes; defaulting to '{FallbackScenePath}'.");
                if (File.Exists(FallbackScenePath))
                {
                    resolved.Add(FallbackScenePath);
                }
                else if (File.Exists(SecondaryFallbackScenePath))
                {
                    resolved.Add(SecondaryFallbackScenePath);
                }
            }
        }
        else if (!activeSceneIsSaved)
        {
            // Never allow an unsaved/Untitled scene to sneak into the build; ensure fallback exists if needed
            Debug.Log($"[RoatanAndroidBuilder] Active scene is unsaved/Untitled; using {resolved.Count} saved scene(s) from EditorBuildSettings.");
        }

        return resolved.ToArray();
    }

    public static void ConfigureMobilePlayerSettings()
    {
        PlayerSettings.companyName = "RoatanDomino";
        PlayerSettings.productName = "Roatan Domino";
        PlayerSettings.bundleVersion = RoatanBuildConstants.ClientVersion;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.roatandomino.game");
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.roatandomino.game");

        // Portrait lock (Jogatina-style one-handed phone play)
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = false;
        PlayerSettings.allowedAutorotateToLandscapeRight = false;

        // Android settings compatible with modern 64-bit Android phones, APKPure, and Play Store
        // Always synced with RoatanBuildConstants.ClientVersionCode for reliable integer update checks
        PlayerSettings.Android.bundleVersionCode = RoatanBuildConstants.ClientVersionCode;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        ConfigureHighestInstalledTargetSdkVersion();
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
    }

    public static void BuildAndroidApkFromCommandLine()
    {
        BuildAndroidApk();
    }

#if UNITY_ANDROID
    [InitializeOnLoadMethod]
    private static void InitializeAndroidSdkCompatibility()
    {
        try
        {
            string configuredSdkRoot = NormalizeSdkPath(GetConfiguredUnityAndroidSdkRoot());
            if (!string.IsNullOrWhiteSpace(configuredSdkRoot) && IsUnityCompatibleAndroidSdk(configuredSdkRoot))
            {
                SyncUnityAndroidSdkManagerCache(configuredSdkRoot, logDetails: false);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Failed initializing Android SDK component cache: {ex.Message}");
        }
    }
#endif

    public static void ConfigureHighestInstalledTargetSdkVersion()
    {
        string configuredSdkRoot = NormalizeSdkPath(GetConfiguredUnityAndroidSdkRoot());
        string embeddedSdkRoot = NormalizeSdkPath(GetUnityEmbeddedAndroidSdkRoot());

        // 1. Check Unity's active/embedded SDK platforms first
        string activeSdkRoot = !string.IsNullOrWhiteSpace(configuredSdkRoot) && Directory.Exists(configuredSdkRoot)
            ? configuredSdkRoot
            : embeddedSdkRoot;
        int activeBestApi = ResolveBestApiLevelInSdk(activeSdkRoot, PreferredMaxTargetApiLevel);

        if (activeBestApi >= PreferredMinTargetApiLevel && IsUnityCompatibleAndroidSdk(activeSdkRoot))
        {
            ApplyUnityAndroidSdkRoot(activeSdkRoot, embeddedSdkRoot);
            SyncUnityAndroidSdkManagerCache(activeSdkRoot, logDetails: true);
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)activeBestApi;
            Debug.Log($"[RoatanAndroidBuilder] Configured Android targetSdkVersion=API {activeBestApi} from active Android SDK '{activeSdkRoot}'.");
            return;
        }

        // 2. Fall back to external installed Android SDKs (ANDROID_SDK_ROOT, ANDROID_HOME, %LOCALAPPDATA%\Android\Sdk)
        //    if the active/embedded SDK does not yet contain API 34/35.
        foreach (string candidateSdkRoot in GetFallbackAndroidSdkRoots(activeSdkRoot, embeddedSdkRoot))
        {
            if (!IsUnityCompatibleAndroidSdk(candidateSdkRoot))
            {
                continue;
            }

            int candidateBestApi = ResolveBestApiLevelInSdk(candidateSdkRoot, PreferredMaxTargetApiLevel);
            if (candidateBestApi >= PreferredMinTargetApiLevel)
            {
                ApplyUnityAndroidSdkRoot(candidateSdkRoot, embeddedSdkRoot);
                SyncUnityAndroidSdkManagerCache(candidateSdkRoot, logDetails: true);
                PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)candidateBestApi;
                Debug.Log($"[RoatanAndroidBuilder] Active/embedded Android SDK '{activeSdkRoot}' only had API {activeBestApi}; switched Android SDK to '{candidateSdkRoot}' and configured targetSdkVersion=API {candidateBestApi}.");
                return;
            }
        }

        // 3. Fall back to the highest API level installed in the active/embedded SDK (or AndroidApiLevelAuto if none detected)
        if (!string.IsNullOrWhiteSpace(activeSdkRoot) && Directory.Exists(activeSdkRoot))
        {
            SyncUnityAndroidSdkManagerCache(activeSdkRoot, logDetails: true);
        }

        if (activeBestApi > 0)
        {
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)activeBestApi;
            Debug.LogWarning($"[RoatanAndroidBuilder] Android SDK '{activeSdkRoot}' highest installed platform is API {activeBestApi} (below preferred API {PreferredMinTargetApiLevel}-{PreferredMaxTargetApiLevel}). Install platforms;android-34 or platforms;android-35 via sdkmanager to clear Google Play Protect warnings.");
        }
        else
        {
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            Debug.LogWarning("[RoatanAndroidBuilder] Could not enumerate installed Android SDK platforms; falling back to AndroidSdkVersions.AndroidApiLevelAuto.");
        }
    }

    private static string NormalizeSdkPath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFullPath(rawPath.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return rawPath.Trim().TrimEnd('\\', '/');
        }
    }

    private static void ApplyUnityAndroidSdkRoot(string sdkRoot, string embeddedSdkRoot)
    {
        string normalizedSdkRoot = NormalizeSdkPath(sdkRoot);
        if (string.IsNullOrWhiteSpace(normalizedSdkRoot) || !Directory.Exists(normalizedSdkRoot))
        {
            return;
        }

        bool isEmbedded = !string.IsNullOrWhiteSpace(embeddedSdkRoot)
            && string.Equals(normalizedSdkRoot, NormalizeSdkPath(embeddedSdkRoot), StringComparison.OrdinalIgnoreCase);

#if UNITY_ANDROID
        if (isEmbedded)
        {
            EditorPrefs.SetBool("SdkUseEmbedded", true);
            AndroidExternalToolsSettings.sdkRootPath = string.Empty;
        }
        else
        {
            EditorPrefs.SetBool("SdkUseEmbedded", false);
            EditorPrefs.SetString("AndroidSdkRoot", normalizedSdkRoot);
            AndroidExternalToolsSettings.sdkRootPath = normalizedSdkRoot;
        }
#endif
    }

    /// <summary>
    /// Android SDK Command-line Tools 23.0+ delegates sdkmanager --list to the new Android CLI,
    /// which prints space-delimited columns instead of the legacy pipe-delimited ('|') format
    /// parsed by Unity 2022.3's internal UnityEditor.Android.SDKManager. That causes Unity to read
    /// Platform Tools / Build Tools / Platform versions as 0.0.
    ///
    /// This method reads the real installed component versions directly from each SDK directory's
    /// source.properties and primes Unity's SDKManager cache for the active SDKRootDir so builds
    /// succeed cleanly with zero SDK popups.
    /// </summary>
    private static void SyncUnityAndroidSdkManagerCache(string expectedSdkRoot, bool logDetails)
    {
#if UNITY_ANDROID
        try
        {
            Assembly androidExtAsm = typeof(AndroidExternalToolsSettings).Assembly;
            Type sdkRootType = androidExtAsm.GetType("UnityEditor.Android.AndroidSDKRoot");
            Type sdkToolsType = androidExtAsm.GetType("UnityEditor.Android.AndroidSDKTools");
            Type sdkManagerType = androidExtAsm.GetType("UnityEditor.Android.SDKManager");

            if (sdkRootType == null || sdkToolsType == null || sdkManagerType == null)
            {
                return;
            }

            // Ensure Unity's AndroidSDKRoot has synced EditorPrefs before instantiating AndroidSDKTools
            MethodInfo sdkRootGetInstance = sdkRootType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
            object sdkRootInstance = sdkRootGetInstance?.Invoke(null, null);
            MethodInfo syncPrefsMethod = sdkRootInstance?.GetType().GetMethod("SyncPreferences", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            syncPrefsMethod?.Invoke(sdkRootInstance, null);

            MethodInfo sdkToolsGetInstance = sdkToolsType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
            object sdkToolsInstance = sdkToolsGetInstance?.Invoke(null, null);
            if (sdkToolsInstance == null)
            {
                return;
            }

            string unitySdkRootDir = sdkToolsType.GetField("SDKRootDir", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(sdkToolsInstance) as string;
            string scanRoot = !string.IsNullOrWhiteSpace(unitySdkRootDir) && Directory.Exists(unitySdkRootDir)
                ? unitySdkRootDir
                : NormalizeSdkPath(expectedSdkRoot);

            if (string.IsNullOrWhiteSpace(scanRoot) || !Directory.Exists(scanRoot))
            {
                return;
            }

            Version platformToolsVersion = ReadPlatformToolsVersion(scanRoot);
            List<Version> cmdlineToolsVersions = ReadCmdlineToolsVersions(scanRoot);
            List<Version> buildToolsVersions = ReadBuildToolsVersions(scanRoot);
            List<int> platformApiLevels = GetInstalledSdkApiLevels(scanRoot);

            if (platformToolsVersion == null && cmdlineToolsVersions.Count == 0 && buildToolsVersions.Count == 0 && platformApiLevels.Count == 0)
            {
                return;
            }

            MethodInfo sdkManagerGetInstance = sdkManagerType.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
            object sdkManagerInstance = sdkManagerGetInstance?.Invoke(null, null);
            if (sdkManagerInstance == null)
            {
                return;
            }

            Type searchTypeEnum = sdkManagerType.GetNestedType("SearchType", BindingFlags.Public | BindingFlags.NonPublic);
            Type componentEnum = sdkManagerType.GetNestedType("Component", BindingFlags.Public | BindingFlags.NonPublic);
            if (searchTypeEnum == null || componentEnum == null)
            {
                return;
            }

            MethodInfo addVersionMethod = sdkManagerType.GetMethod(
                "AddVersionToList",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { searchTypeEnum, componentEnum, typeof(Version) },
                null);
            MethodInfo invalidateCacheMethod = sdkManagerType.GetMethod(
                "InvalidateCache",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { typeof(string) },
                null);

            if (addVersionMethod == null)
            {
                return;
            }

            object searchInstalled = Enum.Parse(searchTypeEnum, "Installed");
            object searchAvailable = Enum.Parse(searchTypeEnum, "Available");
            object compPlatform = Enum.Parse(componentEnum, "Platform");
            object compBuildTools = Enum.Parse(componentEnum, "BuildTools");
            object compPlatformTools = Enum.Parse(componentEnum, "PlatformTools");
            object compCmdLineTools = Enum.Parse(componentEnum, "CmdLineTools");

            // Reset lists and pin m_SDKRootDir to the exact string AndroidSDKTools uses
            // (SDKManager.UpdatePackagesList compares m_SDKRootDir with AndroidSDKTools.SDKRootDir via ordinal String.Equals)
            string exactRootKey = !string.IsNullOrWhiteSpace(unitySdkRootDir) ? unitySdkRootDir : scanRoot;
            if (invalidateCacheMethod != null)
            {
                invalidateCacheMethod.Invoke(sdkManagerInstance, new object[] { exactRootKey });
            }
            else
            {
                FieldInfo rootField = sdkManagerType.GetField("m_SDKRootDir", BindingFlags.NonPublic | BindingFlags.Instance);
                rootField?.SetValue(sdkManagerInstance, exactRootKey);
            }

            void AddBoth(object component, Version ver)
            {
                if (ver == null) return;
                addVersionMethod.Invoke(sdkManagerInstance, new object[] { searchInstalled, component, ver });
                addVersionMethod.Invoke(sdkManagerInstance, new object[] { searchAvailable, component, ver });
            }

            if (platformToolsVersion != null)
            {
                AddBoth(compPlatformTools, platformToolsVersion);
            }

            foreach (Version ver in cmdlineToolsVersions)
            {
                AddBoth(compCmdLineTools, ver);
            }

            foreach (Version ver in buildToolsVersions)
            {
                AddBoth(compBuildTools, ver);
            }

            foreach (int apiLevel in platformApiLevels)
            {
                AddBoth(compPlatform, new Version(apiLevel, 0));
            }

            if (logDetails)
            {
                string ptLabel = platformToolsVersion != null ? platformToolsVersion.ToString() : "none";
                string ctLabel = cmdlineToolsVersions.Count > 0 ? cmdlineToolsVersions.Max().ToString() : "none";
                string btLabel = buildToolsVersions.Count > 0 ? buildToolsVersions.Max().ToString() : "none";
                string plLabel = platformApiLevels.Count > 0 ? string.Join(", ", platformApiLevels) : "none";
                Debug.Log($"[RoatanAndroidBuilder] Primed Unity SDKManager cache for '{exactRootKey}' (platform-tools={ptLabel}, cmdline-tools={ctLabel}, build-tools={btLabel}, platforms=[{plLabel}]).");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Could not prime Unity SDKManager cache via reflection: {ex.Message}");
        }
#endif
    }

    private static Version ReadPlatformToolsVersion(string sdkRoot)
    {
        string[] candidateDirs =
        {
            Path.Combine(sdkRoot, "platform-tools"),
            Path.Combine(sdkRoot, "platform-tools", "platform-tools")
        };

        string adbName = Application.platform == RuntimePlatform.WindowsEditor ? "adb.exe" : "adb";

        foreach (string dir in candidateDirs)
        {
            if (!Directory.Exists(dir) || !File.Exists(Path.Combine(dir, adbName)))
            {
                continue;
            }

            if (TryReadPackageRevision(Path.Combine(dir, "source.properties"), out Version ver))
            {
                return ver;
            }
        }

        return null;
    }

    private static List<Version> ReadCmdlineToolsVersions(string sdkRoot)
    {
        List<Version> versions = new List<Version>();
        string cmdlineDir = Path.Combine(sdkRoot, "cmdline-tools");

        if (Directory.Exists(cmdlineDir))
        {
            foreach (string subDir in Directory.GetDirectories(cmdlineDir))
            {
                if (TryReadPackageRevision(Path.Combine(subDir, "source.properties"), out Version ver))
                {
                    versions.Add(ver);
                }
                else if (TryParseSdkVersion(Path.GetFileName(subDir), out Version dirVer))
                {
                    versions.Add(dirVer);
                }
            }
        }

        if (versions.Count == 0)
        {
            string legacyToolsProps = Path.Combine(sdkRoot, "tools", "source.properties");
            if (TryReadPackageRevision(legacyToolsProps, out Version legacyVer))
            {
                versions.Add(legacyVer);
            }
        }

        return versions;
    }

    private static List<Version> ReadBuildToolsVersions(string sdkRoot)
    {
        List<Version> versions = new List<Version>();
        string buildToolsDir = Path.Combine(sdkRoot, "build-tools");
        if (!Directory.Exists(buildToolsDir))
        {
            return versions;
        }

        foreach (string subDir in Directory.GetDirectories(buildToolsDir))
        {
            string folderName = Path.GetFileName(subDir);
            if (TryReadPackageRevision(Path.Combine(subDir, "source.properties"), out Version propVer))
            {
                versions.Add(propVer);
            }
            else if (TryParseSdkVersion(folderName, out Version dirVer))
            {
                versions.Add(dirVer);
            }
        }

        return versions;
    }

    private static bool TryReadPackageRevision(string sourcePropertiesPath, out Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(sourcePropertiesPath) || !File.Exists(sourcePropertiesPath))
        {
            return false;
        }

        try
        {
            foreach (string rawLine in File.ReadAllLines(sourcePropertiesPath))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                {
                    continue;
                }

                int eqIdx = line.IndexOf('=');
                if (eqIdx <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eqIdx).Trim();
                if (!key.Equals("Pkg.Revision", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string val = line.Substring(eqIdx + 1).Trim();
                return TryParseSdkVersion(val, out version);
            }
        }
        catch (Exception)
        {
            return false;
        }

        return false;
    }

    private static bool TryParseSdkVersion(string raw, out Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string cleaned = raw.Trim();
        int splitIdx = cleaned.IndexOfAny(new[] { ' ', '-', '_' });
        if (splitIdx > 0)
        {
            cleaned = cleaned.Substring(0, splitIdx);
        }

        if (int.TryParse(cleaned, out int singleMajor) && singleMajor > 0)
        {
            version = new Version(singleMajor, 0);
            return true;
        }

        return Version.TryParse(cleaned, out version);
    }

    private static string GetConfiguredUnityAndroidSdkRoot()
    {
#if UNITY_ANDROID
        try
        {
            return AndroidExternalToolsSettings.sdkRootPath;
        }
        catch (Exception)
        {
            return string.Empty;
        }
#else
        return string.Empty;
#endif
    }

    private static string GetUnityEmbeddedAndroidSdkRoot()
    {
        if (string.IsNullOrWhiteSpace(EditorApplication.applicationContentsPath))
        {
            return string.Empty;
        }

        return Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer", "SDK");
    }

    private static IEnumerable<string> GetFallbackAndroidSdkRoots(string activeSdkRoot, string embeddedSdkRoot)
    {
        List<string> candidates = new List<string>();

        if (!string.IsNullOrWhiteSpace(embeddedSdkRoot))
        {
            candidates.Add(embeddedSdkRoot);
        }

        string envSdkRoot = GetEnvVar("ANDROID_SDK_ROOT");
        if (!string.IsNullOrWhiteSpace(envSdkRoot))
        {
            candidates.Add(envSdkRoot);
        }

        string envAndroidHome = GetEnvVar("ANDROID_HOME");
        if (!string.IsNullOrWhiteSpace(envAndroidHome))
        {
            candidates.Add(envAndroidHome);
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            candidates.Add(Path.Combine(localAppData, "Android", "Sdk"));
        }

        string normalizedActive = NormalizeSdkPath(activeSdkRoot);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(normalizedActive))
        {
            seen.Add(normalizedActive);
        }

        foreach (string rawPath in candidates)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !Directory.Exists(rawPath))
            {
                continue;
            }

            string normalized = NormalizeSdkPath(rawPath);
            if (seen.Add(normalized))
            {
                yield return normalized;
            }
        }
    }

    private static bool IsUnityCompatibleAndroidSdk(string sdkRoot)
    {
        if (string.IsNullOrWhiteSpace(sdkRoot) || !Directory.Exists(sdkRoot))
        {
            return false;
        }

        bool hasPlatforms = Directory.Exists(Path.Combine(sdkRoot, "platforms"));
        bool hasPlatformTools = ReadPlatformToolsVersion(sdkRoot) != null
            || Directory.Exists(Path.Combine(sdkRoot, "platform-tools"));
        bool hasBuildTools = ReadBuildToolsVersions(sdkRoot).Count > 0;
        bool hasCmdlineTools = Directory.Exists(Path.Combine(sdkRoot, "cmdline-tools"))
            || Directory.Exists(Path.Combine(sdkRoot, "tools"));

        return hasPlatforms && hasPlatformTools && hasBuildTools && hasCmdlineTools;
    }

    private static int ResolveBestApiLevelInSdk(string sdkRoot, int preferredMaxApiLevel)
    {
        List<int> installed = GetInstalledSdkApiLevels(sdkRoot);
        if (installed.Count == 0)
        {
            return 0;
        }

        // Prefer the highest installed API level up to preferredMaxApiLevel (e.g. API 35 or API 34)
        foreach (int apiLevel in installed)
        {
            if (apiLevel <= preferredMaxApiLevel)
            {
                return apiLevel;
            }
        }

        // If only newer platforms (e.g. API 36+) are installed, use the lowest compatible one above the preferred cap
        return installed[installed.Count - 1];
    }

    private static List<int> GetInstalledSdkApiLevels(string sdkRoot)
    {
        List<int> apiLevels = new List<int>();
        if (string.IsNullOrWhiteSpace(sdkRoot))
        {
            return apiLevels;
        }

        string platformsDir = Path.Combine(sdkRoot, "platforms");
        if (!Directory.Exists(platformsDir))
        {
            return apiLevels;
        }

        try
        {
            foreach (string dir in Directory.GetDirectories(platformsDir))
            {
                string folderName = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(folderName) || !folderName.StartsWith("android-", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string suffix = folderName.Substring("android-".Length);
                if (int.TryParse(suffix, out int apiLevel) && apiLevel > 0 && File.Exists(Path.Combine(dir, "android.jar")))
                {
                    apiLevels.Add(apiLevel);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Failed scanning Android SDK platforms in '{platformsDir}': {ex.Message}");
        }

        apiLevels.Sort((a, b) => b.CompareTo(a));
        return apiLevels;
    }

    private static void ConfigureAppIcon()
    {
        if (!File.Exists(AppIconAssetPath))
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] App icon not found at {AppIconAssetPath}");
            return;
        }

        AssetDatabase.ImportAsset(AppIconAssetPath, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(AppIconAssetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.isReadable = true;
            importer.maxTextureSize = 512;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        Texture2D iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconAssetPath);
        if (iconTex == null)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Failed to load Texture2D from {AppIconAssetPath}");
            return;
        }

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { iconTex }, IconKind.Any);

        int[] androidSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Android, IconKind.Application);
        if (androidSizes != null && androidSizes.Length > 0)
        {
            Texture2D[] androidIcons = new Texture2D[androidSizes.Length];
            for (int i = 0; i < androidSizes.Length; i++)
            {
                androidIcons[i] = iconTex;
            }
            PlayerSettings.SetIcons(NamedBuildTarget.Android, androidIcons, IconKind.Application);
        }

        Debug.Log($"[RoatanAndroidBuilder] Configured Android app icon from {AppIconAssetPath} ({iconTex.width}x{iconTex.height})");
    }

    private static void ClearTransientSigningSettings()
    {
        PlayerSettings.Android.keystorePass = string.Empty;
        PlayerSettings.Android.keyaliasPass = string.Empty;
        PlayerSettings.Android.keystoreName = string.Empty;
        PlayerSettings.Android.keyaliasName = string.Empty;
        PlayerSettings.Android.useCustomKeystore = false;
    }

    private static string GetEnvVar(string name)
    {
        string value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process);
        if (!string.IsNullOrWhiteSpace(value)) return value.Trim();

        value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
        if (!string.IsNullOrWhiteSpace(value)) return value.Trim();

        return string.Empty;
    }

    private static bool TryLoadLocalKeystoreConfig(
        out string keystorePath,
        out string keystorePass,
        out string keyAlias,
        out string keyPass,
        out string sourcePath)
    {
        keystorePath = string.Empty;
        keystorePass = string.Empty;
        keyAlias = string.Empty;
        keyPass = string.Empty;
        sourcePath = string.Empty;

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string projectRoot = Directory.GetCurrentDirectory();
        string repoRoot = Directory.GetParent(projectRoot)?.FullName ?? projectRoot;

        List<string> candidateConfigFiles = new List<string>();
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            string userKeystoreDir = Path.Combine(userProfile, "RoatanDomino_Keystore");
            candidateConfigFiles.Add(Path.Combine(userKeystoreDir, ".roatan-keystore.env"));
            candidateConfigFiles.Add(Path.Combine(userKeystoreDir, "KEYSTORE_BACKUP_KEEP_SAFE.txt"));
        }

        candidateConfigFiles.Add(Path.Combine(projectRoot, ".roatan-keystore.env"));
        candidateConfigFiles.Add(Path.Combine(repoRoot, ".roatan-keystore.env"));
        candidateConfigFiles.Add(Path.Combine(repoRoot, "RoatanDomino_Keystore", ".roatan-keystore.env"));
        candidateConfigFiles.Add(Path.Combine(repoRoot, "RoatanDomino_Keystore", "KEYSTORE_BACKUP_KEEP_SAFE.txt"));

        foreach (string configPath in candidateConfigFiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
            {
                continue;
            }

            if (TryParseKeystoreConfigFile(configPath, out string parsedPath, out string parsedStorePass, out string parsedAlias, out string parsedKeyPass))
            {
                if (string.IsNullOrWhiteSpace(parsedPath))
                {
                    string dir = Path.GetDirectoryName(configPath) ?? string.Empty;
                    string siblingKeystore = Path.Combine(dir, DefaultKeystoreFileName);
                    if (File.Exists(siblingKeystore))
                    {
                        parsedPath = siblingKeystore;
                    }
                }

                if (!string.IsNullOrWhiteSpace(parsedPath)
                    && File.Exists(parsedPath)
                    && !string.IsNullOrWhiteSpace(parsedStorePass)
                    && !string.IsNullOrWhiteSpace(parsedAlias)
                    && !string.IsNullOrWhiteSpace(parsedKeyPass))
                {
                    keystorePath = parsedPath;
                    keystorePass = parsedStorePass;
                    keyAlias = parsedAlias;
                    keyPass = parsedKeyPass;
                    sourcePath = configPath;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryParseKeystoreConfigFile(
        string filePath,
        out string keystorePath,
        out string keystorePass,
        out string keyAlias,
        out string keyPass)
    {
        keystorePath = string.Empty;
        keystorePass = string.Empty;
        keyAlias = string.Empty;
        keyPass = string.Empty;

        try
        {
            string[] lines = File.ReadAllLines(filePath);
            foreach (string rawLine in lines)
            {
                if (string.IsNullOrWhiteSpace(rawLine)) continue;
                string line = rawLine.Trim();
                if (line.StartsWith("#")) continue;

                // Support both KEY=VALUE (.env) and "Label: Value" (KEYSTORE_BACKUP_KEEP_SAFE.txt) formats
                int eqIdx = line.IndexOf('=');
                int colonIdx = line.IndexOf(':');

                string key;
                string val;

                if (eqIdx > 0 && (colonIdx < 0 || eqIdx < colonIdx))
                {
                    key = line.Substring(0, eqIdx).Trim();
                    val = line.Substring(eqIdx + 1).Trim().Trim('"', '\'');
                }
                else if (colonIdx > 0)
                {
                    key = line.Substring(0, colonIdx).Trim();
                    val = line.Substring(colonIdx + 1).Trim().Trim('"', '\'');
                }
                else
                {
                    continue;
                }

                if (key.Equals("ROATAN_KEYSTORE_PATH", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Keystore Path", StringComparison.OrdinalIgnoreCase))
                {
                    keystorePath = val;
                }
                else if (key.Equals("ROATAN_KEYSTORE_PASS", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Store Pass", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Keystore Pass", StringComparison.OrdinalIgnoreCase))
                {
                    keystorePass = val;
                }
                else if (key.Equals("ROATAN_KEY_ALIAS", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Key Alias", StringComparison.OrdinalIgnoreCase))
                {
                    keyAlias = val;
                }
                else if (key.Equals("ROATAN_KEY_PASS", StringComparison.OrdinalIgnoreCase)
                    || key.Equals("Key Pass", StringComparison.OrdinalIgnoreCase))
                {
                    keyPass = val;
                }
            }

            return !string.IsNullOrWhiteSpace(keystorePass)
                && !string.IsNullOrWhiteSpace(keyAlias)
                && !string.IsNullOrWhiteSpace(keyPass);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Failed reading local keystore config '{filePath}': {ex.Message}");
            return false;
        }
    }

    private static bool ConfigureReleaseSigning(out bool clearSecretsAfterBuild)
    {
        clearSecretsAfterBuild = false;

        // 1. Check Process / User environment variables first
        string keystorePath = GetEnvVar("ROATAN_KEYSTORE_PATH");
        string keystorePass = GetEnvVar("ROATAN_KEYSTORE_PASS");
        string keyAlias = GetEnvVar("ROATAN_KEY_ALIAS");
        string keyPass = GetEnvVar("ROATAN_KEY_PASS");

        bool anyEnvVarSet = !string.IsNullOrWhiteSpace(keystorePath)
            || !string.IsNullOrWhiteSpace(keystorePass)
            || !string.IsNullOrWhiteSpace(keyAlias)
            || !string.IsNullOrWhiteSpace(keyPass);

        if (!string.IsNullOrWhiteSpace(keystorePath) &&
            File.Exists(keystorePath) &&
            !string.IsNullOrWhiteSpace(keystorePass) &&
            !string.IsNullOrWhiteSpace(keyAlias) &&
            !string.IsNullOrWhiteSpace(keyPass))
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = keystorePath;
            PlayerSettings.Android.keystorePass = keystorePass;
            PlayerSettings.Android.keyaliasName = keyAlias;
            PlayerSettings.Android.keyaliasPass = keyPass;
            clearSecretsAfterBuild = true;
            Debug.Log($"[RoatanAndroidBuilder] Using Release Keystore from environment: {keystorePath} (alias: {keyAlias})");
            return true;
        }

        if (anyEnvVarSet)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] WARNING: Incomplete Release Keystore environment configuration (path exists: {!string.IsNullOrWhiteSpace(keystorePath) && File.Exists(keystorePath)}, alias set: {!string.IsNullOrWhiteSpace(keyAlias)}, passwords set: {!string.IsNullOrWhiteSpace(keystorePass) && !string.IsNullOrWhiteSpace(keyPass)}). Checking local keystore config next...");
        }

        // 2. Auto-load from untracked local keystore config (e.g. %USERPROFILE%\RoatanDomino_Keystore\KEYSTORE_BACKUP_KEEP_SAFE.txt or .roatan-keystore.env)
        if (TryLoadLocalKeystoreConfig(
            out string localKeystorePath,
            out string localKeystorePass,
            out string localKeyAlias,
            out string localKeyPass,
            out string localSourcePath))
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = localKeystorePath;
            PlayerSettings.Android.keystorePass = localKeystorePass;
            PlayerSettings.Android.keyaliasName = localKeyAlias;
            PlayerSettings.Android.keyaliasPass = localKeyPass;
            clearSecretsAfterBuild = true;
            Debug.Log($"[RoatanAndroidBuilder] Auto-loaded Release Keystore from local config '{localSourcePath}': {localKeystorePath} (alias: {localKeyAlias})");
            return true;
        }

        // 3. Preserve and validate any Release Keystore already configured in Unity Publishing Settings
        if (PlayerSettings.Android.useCustomKeystore)
        {
            string configuredKeystore = PlayerSettings.Android.keystoreName;
            bool keystoreFileExists = !string.IsNullOrWhiteSpace(configuredKeystore) && File.Exists(configuredKeystore);
            bool hasCredentials = keystoreFileExists
                && !string.IsNullOrWhiteSpace(PlayerSettings.Android.keystorePass)
                && !string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasName)
                && !string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasPass);

            if (hasCredentials)
            {
                Debug.Log($"[RoatanAndroidBuilder] Using ProjectSettings Release Keystore: {configuredKeystore} (alias: {PlayerSettings.Android.keyaliasName})");
                return true;
            }

            Debug.LogWarning($"[RoatanAndroidBuilder] WARNING: Custom Release Keystore is enabled in Project Settings, but keystore file or passwords are missing (keystore='{configuredKeystore}', alias='{PlayerSettings.Android.keyaliasName}'). Enter credentials in Project Settings -> Player -> Publishing Settings, set ROATAN_KEYSTORE_* env vars, or keep your local keystore config in %USERPROFILE%\\RoatanDomino_Keystore; refusing to silently switch to debug signing.");
            return false;
        }

        Debug.LogWarning("[RoatanAndroidBuilder] WARNING: Release Keystore credentials are missing! Configure %USERPROFILE%\\RoatanDomino_Keystore\\KEYSTORE_BACKUP_KEEP_SAFE.txt (or .roatan-keystore.env), set ROATAN_KEYSTORE_PATH / ROATAN_KEYSTORE_PASS / ROATAN_KEY_ALIAS / ROATAN_KEY_PASS, or unlock Custom Keystore in Publishing Settings. Building without release signing will produce a debug-signed APK whose signature will mismatch existing release installs.");
        return false;
    }

    private static string GetGitShortCommitHash()
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = "rev-parse --short HEAD",
                WorkingDirectory = Directory.GetCurrentDirectory(),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using (Process proc = Process.Start(psi))
            {
                if (proc == null) return "unknown";
                string output = proc.StandardOutput.ReadToEnd().Trim();
                proc.WaitForExit(3000);
                if (proc.ExitCode == 0 && !string.IsNullOrEmpty(output))
                {
                    return output;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Could not resolve Git commit hash: {ex.Message}");
        }

        return "unknown";
    }

    internal static string ResolveAapt2ExecutableForTargetApi(string sdkRoot, int targetApiLevel)
    {
        string normalizedRoot = NormalizeSdkPath(sdkRoot);
        if (string.IsNullOrWhiteSpace(normalizedRoot) || !Directory.Exists(normalizedRoot))
        {
            return string.Empty;
        }

        string buildToolsDir = Path.Combine(normalizedRoot, "build-tools");
        if (!Directory.Exists(buildToolsDir))
        {
            return string.Empty;
        }

        string aapt2Name = Application.platform == RuntimePlatform.WindowsEditor ? "aapt2.exe" : "aapt2";
        List<(Version version, string exePath)> candidates = new List<(Version, string)>();

        foreach (string subDir in Directory.GetDirectories(buildToolsDir))
        {
            string exePath = Path.Combine(subDir, aapt2Name);
            if (!File.Exists(exePath))
            {
                continue;
            }

            Version ver = null;
            if (!TryReadPackageRevision(Path.Combine(subDir, "source.properties"), out ver))
            {
                TryParseSdkVersion(Path.GetFileName(subDir), out ver);
            }

            if (ver != null)
            {
                candidates.Add((ver, exePath));
            }
        }

        if (candidates.Count == 0)
        {
            return string.Empty;
        }

        candidates.Sort((a, b) => b.version.CompareTo(a.version));

        // 1. Prefer a build-tools version whose major matches targetApiLevel (e.g. 35.0.0 for API 35)
        if (targetApiLevel > 0)
        {
            foreach (var candidate in candidates)
            {
                if (candidate.version.Major == targetApiLevel)
                {
                    return candidate.exePath;
                }
            }

            // 2. Otherwise prefer the lowest build-tools >= targetApiLevel
            var newer = candidates
                .Where(c => c.version.Major > targetApiLevel)
                .OrderBy(c => c.version)
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(newer.exePath))
            {
                return newer.exePath;
            }
        }

        // 3. Fallback to highest installed build-tools >= 34
        var modern = candidates.FirstOrDefault(c => c.version.Major >= 34);
        return modern.exePath ?? string.Empty;
    }
}

#if UNITY_ANDROID
/// <summary>
/// Unity 2022.3 ships with Android Gradle Plugin 7.1.2 whose bundled aapt2 cannot parse
/// Android 15 (API 35) sparse resource tables in platforms/android-35/android.jar
/// ("RES_TABLE_TYPE_TYPE entry offsets overlap actual entry data").
/// Pointing android.aapt2FromMavenOverride in the exported gradle.properties to the active
/// Android SDK's modern build-tools aapt2 binary fixes API 35 linking cleanly with zero
/// machine-specific paths committed to git.
/// </summary>
public class RoatanApi35GradleAapt2Postprocessor : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 20;

    public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
    {
        try
        {
            int targetApi = (int)PlayerSettings.Android.targetSdkVersion;
            if (targetApi > 0 && targetApi < 34)
            {
                return;
            }

            string gradleRoot = Path.GetFullPath(Path.Combine(unityLibraryPath, ".."));
            string gradlePropertiesPath = Path.Combine(gradleRoot, "gradle.properties");
            if (!File.Exists(gradlePropertiesPath))
            {
                return;
            }

            string sdkRoot = AndroidExternalToolsSettings.sdkRootPath;
            if (string.IsNullOrWhiteSpace(sdkRoot) || !Directory.Exists(sdkRoot))
            {
                sdkRoot = EditorPrefs.GetString("AndroidSdkRoot", string.Empty);
            }

            int desiredApi = targetApi > 0 ? targetApi : RoatanAndroidBuilder.PreferredMaxTargetApiLevel;
            string aapt2Path = RoatanAndroidBuilder.ResolveAapt2ExecutableForTargetApi(sdkRoot, desiredApi);
            if (string.IsNullOrWhiteSpace(aapt2Path) || !File.Exists(aapt2Path))
            {
                Debug.LogWarning($"[RoatanAndroidBuilder] Could not find modern build-tools aapt2 for API {desiredApi} under SDK '{sdkRoot}'.");
                return;
            }

            string escapedAapt2Path = aapt2Path.Replace("\\", "\\\\").Replace(":", "\\:");
            List<string> lines = File.ReadAllLines(gradlePropertiesPath).ToList();

            UpsertProperty(lines, "android.aapt2FromMavenOverride", escapedAapt2Path);
            UpsertProperty(lines, "android.suppressUnsupportedCompileSdk", desiredApi.ToString());

            File.WriteAllLines(gradlePropertiesPath, lines);
            Debug.Log($"[RoatanAndroidBuilder] Configured Gradle aapt2 override for API {desiredApi}: '{aapt2Path}'.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAndroidBuilder] Failed configuring Gradle aapt2 override: {ex.Message}");
        }
    }

    private static void UpsertProperty(List<string> lines, string key, string value)
    {
        string prefix = key + "=";
        string entry = prefix + value;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith(prefix, StringComparison.Ordinal))
            {
                lines[i] = entry;
                return;
            }
        }

        lines.Add(entry);
    }
}
#endif
