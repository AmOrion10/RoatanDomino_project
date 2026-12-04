using System;
using System.Collections;

using DominoCommon.com.domino.common.Scripts;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;

using Newtonsoft.Json;

using UnityEngine;
using UnityEngine.Networking;

public enum AppUpdateStatus
{
    Unknown = 0,
    Checking = 1,
    UpToDate = 2,
    OptionalUpdate = 3,
    MandatoryUpdate = 4,
    Unreachable = 5
}

public sealed class AppUpdateCheckResult
{
    public AppUpdateStatus Status;
    public AppVersionInfo VersionInfo;
    public string ErrorMessage;
    public bool IsManual;
}

/// <summary>
/// Cross-platform, store-compliant app version checker that queries GET /api/app-version
/// using the configured DominoServer endpoint (converting ws:// -> http:// and wss:// -> https://).
/// Uses integer RoatanBuildConstants.ClientVersionCode comparisons and directs users to
/// the platform-appropriate store URL via Application.OpenURL.
/// </summary>
public class RoatanAppUpdateService : MonoBehaviour
{
    private const int RequestTimeoutSeconds = 7;
    private const string AppVersionPath = "/api/app-version";

    public static RoatanAppUpdateService Instance { get; private set; }

    public AppUpdateStatus CurrentStatus { get; private set; } = AppUpdateStatus.Unknown;
    public AppVersionInfo LatestVersionInfo { get; private set; }
    public bool IsChecking { get; private set; }

    public bool IsMandatoryUpdateRequired => CurrentStatus == AppUpdateStatus.MandatoryUpdate;
    public bool HasOptionalUpdate => CurrentStatus == AppUpdateStatus.OptionalUpdate;
    public bool HasAnyUpdateAvailable => CurrentStatus == AppUpdateStatus.OptionalUpdate || CurrentStatus == AppUpdateStatus.MandatoryUpdate;

    public event Action<AppUpdateCheckResult> UpdateCheckCompleted;

    private Coroutine activeCheckCoroutine;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public static string GetInstalledVersionDisplay()
    {
        string ver = !string.IsNullOrWhiteSpace(Application.version)
            ? Application.version.Trim()
            : RoatanBuildConstants.ClientVersion;
        return $"v{ver}";
    }

    public static string DeriveHttpBaseUrlFromServerEndpoint(string rawEndpoint)
    {
        string normalized = RoatanOnlineController.NormalizeDisplayUrl(rawEndpoint);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        if (Uri.TryCreate(normalized, UriKind.Absolute, out Uri parsed))
        {
            string lowerScheme = parsed.Scheme.ToLowerInvariant();
            if (lowerScheme == "ws" || lowerScheme == "wss" || lowerScheme == "http" || lowerScheme == "https")
            {
                string httpScheme = (lowerScheme == "wss" || lowerScheme == "https") ? "https" : "http";
                UriBuilder ub = new UriBuilder(parsed)
                {
                    Scheme = httpScheme,
                    Query = string.Empty,
                    Fragment = string.Empty
                };

                if ((httpScheme == "https" && ub.Port == 443) || (httpScheme == "http" && ub.Port == 80))
                {
                    ub.Port = -1;
                }

                string cleanPath = (ub.Path ?? string.Empty).TrimEnd('/');
                if (cleanPath.EndsWith("/ws", StringComparison.OrdinalIgnoreCase))
                {
                    cleanPath = cleanPath.Substring(0, cleanPath.Length - 3).TrimEnd('/');
                }
                ub.Path = cleanPath;

                return ub.Uri.ToString().TrimEnd('/');
            }
        }

        if (normalized.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "https://" + normalized.Substring(6);
        }
        else if (normalized.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "http://" + normalized.Substring(5);
        }

        if (normalized.EndsWith("/ws", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized.Substring(0, normalized.Length - 3);
        }

        return normalized.TrimEnd('/');
    }

    public static AppUpdateStatus EvaluateVersionStatus(AppVersionInfo info, int installedVersionCode = RoatanBuildConstants.ClientVersionCode)
    {
        if (info == null) return AppUpdateStatus.Unreachable;
        if (installedVersionCode < info.MinSupportedVersionCode)
        {
            return AppUpdateStatus.MandatoryUpdate;
        }
        if (installedVersionCode < info.LatestVersionCode)
        {
            return AppUpdateStatus.OptionalUpdate;
        }
        return AppUpdateStatus.UpToDate;
    }

    public static string ResolveStoreUrl(AppVersionInfo info)
    {
        bool isIos = Application.platform == RuntimePlatform.IPhonePlayer;
        if (isIos)
        {
            return !string.IsNullOrWhiteSpace(info?.IosStoreUrl)
                ? info.IosStoreUrl.Trim()
                : RoatanBuildConstants.DefaultIosStoreUrl;
        }

        return !string.IsNullOrWhiteSpace(info?.AndroidStoreUrl)
            ? info.AndroidStoreUrl.Trim()
            : RoatanBuildConstants.DefaultAndroidStoreUrl;
    }

    public void OpenStoreUpdatePage(AppVersionInfo overrideInfo = null)
    {
        string targetUrl = ResolveStoreUrl(overrideInfo ?? LatestVersionInfo);
        if (!string.IsNullOrWhiteSpace(targetUrl))
        {
            Application.OpenURL(targetUrl);
        }
    }

    public void CheckForUpdates(bool isManual, Action<AppUpdateCheckResult> onCompleted = null)
    {
        if (activeCheckCoroutine != null)
        {
            StopCoroutine(activeCheckCoroutine);
            activeCheckCoroutine = null;
        }
        activeCheckCoroutine = StartCoroutine(CheckForUpdatesCoroutine(isManual, onCompleted));
    }

    private IEnumerator CheckForUpdatesCoroutine(bool isManual, Action<AppUpdateCheckResult> onCompleted)
    {
        IsChecking = true;
        if (CurrentStatus == AppUpdateStatus.Unknown)
        {
            CurrentStatus = AppUpdateStatus.Checking;
        }

        string rawEndpoint = RoatanOnlineController.GetActiveOrSavedServerEndpoint();
        string httpBase = DeriveHttpBaseUrlFromServerEndpoint(rawEndpoint);
        string requestUrl = $"{httpBase}{AppVersionPath}";

        AppUpdateCheckResult result;

        if (string.IsNullOrWhiteSpace(httpBase) ||
            (!httpBase.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
             !httpBase.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            result = new AppUpdateCheckResult
            {
                Status = AppUpdateStatus.Unreachable,
                VersionInfo = LatestVersionInfo,
                ErrorMessage = "Server URL does not support HTTP version checks.",
                IsManual = isManual
            };
            CompleteCheck(result, onCompleted);
            yield break;
        }

        using (UnityWebRequest req = UnityWebRequest.Get(requestUrl))
        {
            req.timeout = RequestTimeoutSeconds;
            req.SetRequestHeader("Accept", "application/json");
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                result = new AppUpdateCheckResult
                {
                    Status = AppUpdateStatus.Unreachable,
                    VersionInfo = LatestVersionInfo,
                    ErrorMessage = "Could not reach update server. Check your internet connection.",
                    IsManual = isManual
                };
                CompleteCheck(result, onCompleted);
                yield break;
            }

            string json = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            AppVersionInfo parsed = null;
            try
            {
                parsed = JsonConvert.DeserializeObject<AppVersionInfo>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoatanAppUpdateService] Failed to parse {AppVersionPath} response: {ex.Message}");
            }

            if (parsed == null || parsed.LatestVersionCode <= 0)
            {
                result = new AppUpdateCheckResult
                {
                    Status = AppUpdateStatus.Unreachable,
                    VersionInfo = LatestVersionInfo,
                    ErrorMessage = "Update server returned an invalid version manifest.",
                    IsManual = isManual
                };
                CompleteCheck(result, onCompleted);
                yield break;
            }

            LatestVersionInfo = parsed;
            AppUpdateStatus status = EvaluateVersionStatus(parsed, RoatanBuildConstants.ClientVersionCode);
            result = new AppUpdateCheckResult
            {
                Status = status,
                VersionInfo = parsed,
                ErrorMessage = string.Empty,
                IsManual = isManual
            };
            CompleteCheck(result, onCompleted);
        }
    }

    private void CompleteCheck(AppUpdateCheckResult result, Action<AppUpdateCheckResult> onCompleted)
    {
        IsChecking = false;
        activeCheckCoroutine = null;

        // Preserve any previously detected Mandatory/Optional status if a later check is unreachable
        if (result.Status != AppUpdateStatus.Unreachable || CurrentStatus == AppUpdateStatus.Unknown || CurrentStatus == AppUpdateStatus.Checking)
        {
            CurrentStatus = result.Status;
        }

        try
        {
            onCompleted?.Invoke(result);
            UpdateCheckCompleted?.Invoke(result);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanAppUpdateService] Exception in update callback: {ex.Message}");
        }
    }
}
