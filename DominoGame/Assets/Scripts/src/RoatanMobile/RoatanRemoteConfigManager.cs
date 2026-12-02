using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

using Newtonsoft.Json;

using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Singleton LiveOps Remote Config & Entitlements client for Roatan Domino.
/// Fetches GET /api/config from the active DominoServer HTTP base URL, caches the last valid
/// PlayerConfigResponseDto in PlayerPrefs for offline launches, and raises OnConfigUpdated
/// whenever live flags, menu visibility, maintenance status, themes, or player entitlements change.
/// </summary>
public class RoatanRemoteConfigManager : MonoBehaviour
{
    public const string PrefCacheKey = "RoatanDomino_LiveOpsConfigCache";
    public const string ConfigEndpointPath = "/api/config";

    public const string FeatureSandboxStudio = "sandbox_studio";
    public const string FeatureProBotDifficulty = "pro_bot_difficulty";
    public const string FeatureVerticalTableStyle = "vertical_table_style";
    public const string FeatureTeamsCrews = "teams_crews";
    public const string FeatureSpectateLive = "spectate_live";
    public const string FeatureCustomPrivateTables = "custom_private_tables";

    public const string MenuShowSandbox = "show_sandbox_menu";
    public const string MenuShowThemesSettings = "show_themes_settings";
    public const string MenuShowTableStyleSetting = "show_table_style_setting";
    public const string MenuShowSocialPrivacySettings = "show_social_privacy_settings";

    private const int RequestTimeoutSeconds = 7;
    private const float AutoRefreshCooldownSeconds = 3.0f;

    public static RoatanRemoteConfigManager Instance { get; private set; }

    private static PlayerConfigResponseDto cachedStaticResponse;

    public PlayerConfigResponseDto CurrentResponse { get; private set; }
    public LiveOpsConfigDto CurrentConfig => CurrentResponse != null ? CurrentResponse.Config : EnsureStaticCache().Config;
    public PlayerEntitlementsDto CurrentEntitlements => CurrentResponse != null ? CurrentResponse.Entitlements : EnsureStaticCache().Entitlements;

    public bool IsRefreshing { get; private set; }
    public bool HasLoadedFromServer { get; private set; }
    public bool IsPremium => CurrentEntitlements != null && CurrentEntitlements.IsPremium;
    public bool IsBanned => CurrentEntitlements != null && CurrentEntitlements.IsBanned;

    public event Action<PlayerConfigResponseDto> OnConfigUpdated;

    private long authenticatedUserId;
    private string authenticatedSessionToken = string.Empty;
    private float lastRefreshRequestedRealtime = -999f;
    private Coroutine activeRefreshCoroutine;
    private readonly List<Action<bool>> pendingCallbacks = new List<Action<bool>>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        CurrentResponse = EnsureStaticCache();
        RoatanOnlineController.ServerEndpointChanged += HandleServerEndpointChanged;
    }

    private void OnDestroy()
    {
        RoatanOnlineController.ServerEndpointChanged -= HandleServerEndpointChanged;
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void HandleServerEndpointChanged()
    {
        RefreshConfig(force: true);
    }

    public static PlayerConfigResponseDto EnsureStaticCache()
    {
        if (cachedStaticResponse != null)
        {
            return cachedStaticResponse;
        }

        PlayerConfigResponseDto loaded = null;
        try
        {
            string rawJson = PlayerPrefs.GetString(PrefCacheKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(rawJson))
            {
                loaded = JsonConvert.DeserializeObject<PlayerConfigResponseDto>(rawJson);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanRemoteConfigManager] Failed to read cached LiveOps config: {ex.Message}");
        }

        cachedStaticResponse = NormalizeResponse(loaded);
        return cachedStaticResponse;
    }

    public void SetAuthenticatedSession(long userId, string sessionToken, bool refreshNow = true)
    {
        authenticatedUserId = userId > 0 ? userId : 0;
        authenticatedSessionToken = !string.IsNullOrWhiteSpace(sessionToken) ? sessionToken.Trim() : string.Empty;

        if (refreshNow)
        {
            RefreshConfig(force: true);
        }
    }

    public void ClearAuthenticatedSession(bool refreshNow = true)
    {
        authenticatedUserId = 0;
        authenticatedSessionToken = string.Empty;

        if (CurrentResponse != null)
        {
            CurrentResponse.Entitlements = new PlayerEntitlementsDto
            {
                UserId = 0,
                IsPremium = false,
                UnlockedThemes = new List<string>(),
                IsBanned = false,
                BanReason = null
            };
            cachedStaticResponse = CurrentResponse;
            PersistCache(CurrentResponse);
            RoatanGameSettings.RevalidateSelectedTheme();
            NotifyConfigUpdated();
        }

        if (refreshNow)
        {
            RefreshConfig(force: true);
        }
    }

    public void RefreshConfigIfStale()
    {
        if (Time.realtimeSinceStartup - lastRefreshRequestedRealtime < AutoRefreshCooldownSeconds)
        {
            return;
        }

        RefreshConfig(force: false);
    }

    public void RefreshConfig(bool force = true, Action<bool> onCompleted = null)
    {
        if (onCompleted != null)
        {
            pendingCallbacks.Add(onCompleted);
        }

        if (!force && IsRefreshing)
        {
            return;
        }

        if (activeRefreshCoroutine != null)
        {
            StopCoroutine(activeRefreshCoroutine);
            activeRefreshCoroutine = null;
        }

        lastRefreshRequestedRealtime = Time.realtimeSinceStartup;
        activeRefreshCoroutine = StartCoroutine(RefreshConfigCoroutine());
    }

    private IEnumerator RefreshConfigCoroutine()
    {
        IsRefreshing = true;

        string rawEndpoint = RoatanOnlineController.GetActiveOrSavedServerEndpoint();
        string httpBase = RoatanAppUpdateService.DeriveHttpBaseUrlFromServerEndpoint(rawEndpoint);

        if (string.IsNullOrWhiteSpace(httpBase) ||
            (!httpBase.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
             !httpBase.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            CompleteRefresh(success: false);
            yield break;
        }

        ResolveActiveSession(out long userId, out string sessionToken);
        string requestUrl = userId > 0
            ? $"{httpBase}{ConfigEndpointPath}?userId={userId}"
            : $"{httpBase}{ConfigEndpointPath}";

        using (UnityWebRequest req = UnityWebRequest.Get(requestUrl))
        {
            req.timeout = RequestTimeoutSeconds;
            req.SetRequestHeader("Accept", "application/json");
            if (!string.IsNullOrWhiteSpace(sessionToken))
            {
                req.SetRequestHeader("Authorization", $"Bearer {sessionToken}");
            }

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[RoatanRemoteConfigManager] GET {ConfigEndpointPath} failed ({req.responseCode}): {req.error}");
                CompleteRefresh(success: false);
                yield break;
            }

            string json = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            PlayerConfigResponseDto parsed = null;
            try
            {
                parsed = JsonConvert.DeserializeObject<PlayerConfigResponseDto>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoatanRemoteConfigManager] Failed to parse {ConfigEndpointPath} JSON: {ex.Message}");
            }

            if (parsed == null || parsed.Config == null)
            {
                CompleteRefresh(success: false);
                yield break;
            }

            PlayerConfigResponseDto normalized = NormalizeResponse(parsed);
            CurrentResponse = normalized;
            cachedStaticResponse = normalized;
            HasLoadedFromServer = true;
            PersistCache(normalized);

            RoatanGameSettings.RevalidateSelectedTheme();
            NotifyConfigUpdated();
            CompleteRefresh(success: true);
        }
    }

    private void ResolveActiveSession(out long userId, out string sessionToken)
    {
        userId = authenticatedUserId;
        sessionToken = authenticatedSessionToken;

        if (userId > 0 && !string.IsNullOrWhiteSpace(sessionToken))
        {
            return;
        }

        Networking net = Networking.Instance;
        if (net == null || net.IsOfflineMode)
        {
            return;
        }

        IClient activeClient = net.GetClient();
        if (activeClient != null && activeClient.User != null && activeClient.User.Id > 0 && !activeClient.User.IsGuest)
        {
            if (userId <= 0)
            {
                userId = activeClient.User.Id;
            }

            if (string.IsNullOrWhiteSpace(sessionToken) && activeClient is Client concreteClient && concreteClient.SessionToken != Guid.Empty)
            {
                sessionToken = concreteClient.SessionToken.ToString();
            }
        }
    }

    private void CompleteRefresh(bool success)
    {
        IsRefreshing = false;
        activeRefreshCoroutine = null;

        if (pendingCallbacks.Count == 0) return;

        List<Action<bool>> callbacks = new List<Action<bool>>(pendingCallbacks);
        pendingCallbacks.Clear();
        for (int i = 0; i < callbacks.Count; i++)
        {
            try
            {
                callbacks[i]?.Invoke(success);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RoatanRemoteConfigManager] Exception in RefreshConfig callback: {ex.Message}");
            }
        }
    }

    private void NotifyConfigUpdated()
    {
        try
        {
            OnConfigUpdated?.Invoke(CurrentResponse);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanRemoteConfigManager] Exception in OnConfigUpdated listener: {ex.Message}");
        }
    }

    private static void PersistCache(PlayerConfigResponseDto response)
    {
        try
        {
            string serialized = JsonConvert.SerializeObject(response);
            PlayerPrefs.SetString(PrefCacheKey, serialized);
            PlayerPrefs.Save();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanRemoteConfigManager] Failed to persist LiveOps cache: {ex.Message}");
        }
    }

    // ==================== QUERY HELPERS ====================

    public bool IsFeatureEnabled(string key)
    {
        FeatureFlagDto flag = FindFeature(CurrentConfig, key);
        return flag == null || flag.Enabled;
    }

    public bool CanAccessFeature(string key, out bool requiresPremium)
    {
        FeatureFlagDto flag = FindFeature(CurrentConfig, key);
        if (flag == null)
        {
            requiresPremium = false;
            return true;
        }

        if (!flag.Enabled)
        {
            requiresPremium = false;
            return false;
        }

        requiresPremium = flag.RequiresPremium;
        if (flag.RequiresPremium && !IsPremium)
        {
            return false;
        }

        return true;
    }

    public string GetFeatureLabel(string key, string fallback)
    {
        FeatureFlagDto flag = FindFeature(CurrentConfig, key);
        if (flag != null && !string.IsNullOrWhiteSpace(flag.Label))
        {
            return flag.Label.Trim();
        }
        return fallback;
    }

    public bool IsMenuVisible(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return true;
        LiveOpsConfigDto cfg = CurrentConfig;
        if (cfg == null || cfg.MenuVisibility == null) return true;

        if (cfg.MenuVisibility.TryGetValue(key, out bool exact))
        {
            return exact;
        }

        foreach (KeyValuePair<string, bool> kv in cfg.MenuVisibility)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }
        }

        return true;
    }

    public bool IsThemeUnlocked(string themeId, out ThemeCatalogItemDto item)
    {
        return EvaluateThemeUnlocked(CurrentResponse ?? EnsureStaticCache(), themeId, out item);
    }

    public bool IsThemeEnabled(string themeId)
    {
        ThemeCatalogItemDto item = FindThemeItem(CurrentConfig, themeId);
        return item == null || item.Enabled;
    }

    public ThemeCatalogItemDto GetThemeCatalogItem(string themeId)
    {
        return FindThemeItem(CurrentConfig, themeId);
    }

    public bool IsMaintenanceActive(out string message)
    {
        LiveOpsConfigDto cfg = CurrentConfig;
        if (cfg != null && cfg.Maintenance != null && cfg.Maintenance.IsEnabled)
        {
            message = !string.IsNullOrWhiteSpace(cfg.Maintenance.Message)
                ? cfg.Maintenance.Message.Trim()
                : "Roatan Domino is undergoing scheduled maintenance. Please check back shortly.";
            return true;
        }

        message = string.Empty;
        return false;
    }

    // ==================== STATIC HELPERS (SAFE BEFORE AWAKE) ====================

    public static bool IsThemeEnabledStatic(string themeId)
    {
        if (Instance != null)
        {
            return Instance.IsThemeEnabled(themeId);
        }

        PlayerConfigResponseDto cached = EnsureStaticCache();
        ThemeCatalogItemDto item = FindThemeItem(cached.Config, themeId);
        return item == null || item.Enabled;
    }

    public static bool IsThemeUnlockedStatic(string themeId, out ThemeCatalogItemDto item)
    {
        if (Instance != null)
        {
            return Instance.IsThemeUnlocked(themeId, out item);
        }

        return EvaluateThemeUnlocked(EnsureStaticCache(), themeId, out item);
    }

    public static ThemeCatalogItemDto GetThemeCatalogItemStatic(string themeId)
    {
        if (Instance != null)
        {
            return Instance.GetThemeCatalogItem(themeId);
        }

        return FindThemeItem(EnsureStaticCache().Config, themeId);
    }

    public static string FormatThemePriceSummary(ThemeCatalogItemDto item)
    {
        if (item == null) return "Roatan Domino Premium";

        bool hasUsd = item.PriceUsd > 0m;
        bool hasCoins = item.PriceCoins > 0;
        if (hasUsd && hasCoins)
        {
            return string.Format(CultureInfo.InvariantCulture, "${0:0.00}  •  {1:N0} Coins", item.PriceUsd, item.PriceCoins);
        }
        if (hasUsd)
        {
            return string.Format(CultureInfo.InvariantCulture, "${0:0.00}", item.PriceUsd);
        }
        if (hasCoins)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:N0} Coins", item.PriceCoins);
        }

        return item.RequiresPremium ? "Roatan Domino Premium" : "Free";
    }

    public static string FormatThemeCompactBadgePrice(ThemeCatalogItemDto item)
    {
        if (item == null) return "PRO";
        if (item.PriceUsd > 0m)
        {
            return string.Format(CultureInfo.InvariantCulture, "PRO • ${0:0.00}", item.PriceUsd);
        }
        if (item.PriceCoins > 0)
        {
            return string.Format(CultureInfo.InvariantCulture, "PRO • {0:N0}", item.PriceCoins);
        }
        return "PRO";
    }

    private static bool EvaluateThemeUnlocked(PlayerConfigResponseDto response, string themeId, out ThemeCatalogItemDto item)
    {
        item = null;
        if (string.IsNullOrWhiteSpace(themeId))
        {
            return false;
        }

        LiveOpsConfigDto cfg = response != null ? response.Config : null;
        PlayerEntitlementsDto entitlements = response != null ? response.Entitlements : null;
        item = FindThemeItem(cfg, themeId);

        if (item == null)
        {
            return string.Equals(themeId.Trim(), RoatanThemeCatalog.ClassicRoatanId, StringComparison.OrdinalIgnoreCase);
        }

        if (!item.Enabled)
        {
            return false;
        }

        if (item.UnlockedByDefault)
        {
            return true;
        }

        if (entitlements != null && entitlements.IsPremium)
        {
            return true;
        }

        if (entitlements != null && entitlements.UnlockedThemes != null)
        {
            for (int i = 0; i < entitlements.UnlockedThemes.Count; i++)
            {
                if (string.Equals(entitlements.UnlockedThemes[i], themeId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        if (!item.RequiresPremium && item.PriceCoins <= 0 && item.PriceUsd <= 0m)
        {
            return true;
        }

        return false;
    }

    private static FeatureFlagDto FindFeature(LiveOpsConfigDto cfg, string key)
    {
        if (cfg == null || cfg.Features == null || string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        if (cfg.Features.TryGetValue(key, out FeatureFlagDto exact))
        {
            return exact;
        }

        foreach (KeyValuePair<string, FeatureFlagDto> kv in cfg.Features)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }
        }

        return null;
    }

    private static ThemeCatalogItemDto FindThemeItem(LiveOpsConfigDto cfg, string themeId)
    {
        if (cfg == null || cfg.Themes == null || string.IsNullOrWhiteSpace(themeId))
        {
            return null;
        }

        string trimmed = themeId.Trim();
        for (int i = 0; i < cfg.Themes.Count; i++)
        {
            ThemeCatalogItemDto candidate = cfg.Themes[i];
            if (candidate != null && string.Equals(candidate.ThemeId, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    private static PlayerConfigResponseDto NormalizeResponse(PlayerConfigResponseDto source)
    {
        LiveOpsConfigDto defaults = LiveOpsConfigDto.CreateDefault();
        PlayerConfigResponseDto result = source ?? new PlayerConfigResponseDto();

        if (result.Config == null)
        {
            result.Config = defaults;
        }
        else
        {
            result.Config.Maintenance = result.Config.Maintenance ?? defaults.Maintenance;
            result.Config.AppVersion = result.Config.AppVersion ?? defaults.AppVersion;
            result.Config.Features = result.Config.Features ?? defaults.Features;
            result.Config.Themes = result.Config.Themes ?? defaults.Themes;
            result.Config.MenuVisibility = result.Config.MenuVisibility ?? defaults.MenuVisibility;
            result.Config.GameplayTuning = result.Config.GameplayTuning ?? defaults.GameplayTuning;
        }

        if (result.Entitlements == null)
        {
            result.Entitlements = new PlayerEntitlementsDto();
        }

        if (result.Entitlements.UnlockedThemes == null)
        {
            result.Entitlements.UnlockedThemes = new List<string>();
        }

        return result;
    }
}
