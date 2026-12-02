using System;

using DominoCommon.com.domino.common.Scripts.Enums;

using UnityEngine;

/// <summary>
/// Persisted, PlayerPrefs-backed client settings manager for Roatan Domino.
/// Fires SettingsChanged whenever any setting updates so HUDs, audio, haptics,
/// match rules, and theme hooks remain synchronized across offline and online screens.
/// </summary>
public static class RoatanGameSettings
{
    private const string PrefTurnTimerKey = "RoatanDomino_TurnTimerSeconds";
    private const string PrefAutoSkipKey = "RoatanDomino_AutoSkipSeconds";
    private const string PrefBotSpeedKey = "RoatanDomino_BotSpeedMode";
    private const string PrefSfxEnabledKey = "RoatanDomino_SfxEnabled";
    private const string PrefLegacyMuteKey = "RoatanDomino_Muted";
    private const string PrefSfxVolumeKey = "RoatanDomino_SfxVolumePercent";
    private const string PrefHapticsKey = "RoatanDomino_HapticsEnabled";
    private const string PrefPlayableGlowKey = "RoatanDomino_PlayableGlowEnabled";
    private const string PrefOneTapAutoPlayKey = "RoatanDomino_OneTapAutoPlaySingleEnd";
    private const string PrefMuteOpponentTalkKey = "RoatanDomino_MuteOpponentTableTalk";
    private const string PrefDmTeammatesOnlyKey = "RoatanDomino_DmTeammatesOnly";
    private const string PrefSelectedThemeKey = "RoatanDomino_SelectedThemeId";
    private const string PrefTableStyleKey = "RoatanDomino_TableStyle";

    public const int DefaultTurnTimerSeconds = MatchTimingConfig.DefaultClientTurnTimerSeconds; // 15s
    public const int DefaultAutoSkipSeconds = MatchTimingConfig.DefaultAutoSkipSeconds;         // 5s
    public const int SfxVolumeStepPercent = 25;

    public static event Action SettingsChanged;

    private static bool initialized;

    private static int turnTimerSeconds = DefaultTurnTimerSeconds;
    private static int autoSkipSeconds = DefaultAutoSkipSeconds;
    private static BotSpeedMode botSpeedMode = BotSpeedMode.Natural;
    private static RoatanTableStyle tableStyle = RoatanTableStyle.Horizontal;
    private static bool sfxEnabled = true;
    private static int sfxVolumePercent = 100;
    private static bool hapticsEnabled = true;
    private static bool playableGlowEnabled = true;
    private static bool oneTapAutoPlaySingleEnd = false;
    private static bool muteOpponentTableTalk = false;
    private static bool directMessagesTeammatesOnly = false;
    private static string selectedThemeId = RoatanThemeCatalog.ClassicRoatanId;

    public static int TurnTimerSeconds
    {
        get { EnsureInitialized(); return turnTimerSeconds; }
    }

    public static int AutoSkipSeconds
    {
        get { EnsureInitialized(); return autoSkipSeconds; }
    }

    public static BotSpeedMode BotSpeedMode
    {
        get { EnsureInitialized(); return botSpeedMode; }
    }

    public static RoatanTableStyle TableStyle
    {
        get { EnsureInitialized(); return tableStyle; }
    }

    public static bool SfxEnabled
    {
        get { EnsureInitialized(); return sfxEnabled; }
    }

    public static int SfxVolumePercent
    {
        get { EnsureInitialized(); return sfxVolumePercent; }
    }

    public static float SfxVolumeScalar
    {
        get
        {
            EnsureInitialized();
            return sfxEnabled ? Mathf.Clamp01(sfxVolumePercent / 100f) : 0f;
        }
    }

    public static bool HapticsEnabled
    {
        get { EnsureInitialized(); return hapticsEnabled; }
    }

    public static bool PlayableGlowEnabled
    {
        get { EnsureInitialized(); return playableGlowEnabled; }
    }

    public static bool OneTapAutoPlaySingleEnd
    {
        get { EnsureInitialized(); return oneTapAutoPlaySingleEnd; }
    }

    public static bool MuteOpponentTableTalk
    {
        get { EnsureInitialized(); return muteOpponentTableTalk; }
    }

    public static bool DirectMessagesTeammatesOnly
    {
        get { EnsureInitialized(); return directMessagesTeammatesOnly; }
    }

    public static string SelectedThemeId
    {
        get { EnsureInitialized(); return selectedThemeId; }
    }

    public static void Initialize()
    {
        EnsureInitialized();
    }

    private static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        turnTimerSeconds = MatchTimingConfig.NormalizeOfflineTurnTimer(
            PlayerPrefs.GetInt(PrefTurnTimerKey, DefaultTurnTimerSeconds),
            DefaultTurnTimerSeconds);

        autoSkipSeconds = MatchTimingConfig.NormalizeAutoSkipSeconds(
            PlayerPrefs.GetInt(PrefAutoSkipKey, DefaultAutoSkipSeconds),
            DefaultAutoSkipSeconds);

        int rawBotSpeed = PlayerPrefs.GetInt(PrefBotSpeedKey, (int)BotSpeedMode.Natural);
        botSpeedMode = MatchTimingConfig.NormalizeBotSpeed((BotSpeedMode)rawBotSpeed, BotSpeedMode.Natural);

        int rawTableStyle = PlayerPrefs.GetInt(PrefTableStyleKey, (int)RoatanTableStyle.Horizontal);
        tableStyle = rawTableStyle == (int)RoatanTableStyle.Vertical
            ? RoatanTableStyle.Vertical
            : RoatanTableStyle.Horizontal;

        if (PlayerPrefs.HasKey(PrefSfxEnabledKey))
        {
            sfxEnabled = PlayerPrefs.GetInt(PrefSfxEnabledKey, 1) == 1;
        }
        else
        {
            sfxEnabled = PlayerPrefs.GetInt(PrefLegacyMuteKey, 0) == 0;
        }

        int rawVol = PlayerPrefs.GetInt(PrefSfxVolumeKey, 100);
        sfxVolumePercent = MatchTimingConfig.SnapToStep(rawVol, 0, 100, SfxVolumeStepPercent);

        hapticsEnabled = PlayerPrefs.GetInt(PrefHapticsKey, 1) == 1;
        playableGlowEnabled = PlayerPrefs.GetInt(PrefPlayableGlowKey, 1) == 1;
        oneTapAutoPlaySingleEnd = PlayerPrefs.GetInt(PrefOneTapAutoPlayKey, 0) == 1;
        muteOpponentTableTalk = PlayerPrefs.GetInt(PrefMuteOpponentTalkKey, 0) == 1;
        directMessagesTeammatesOnly = PlayerPrefs.GetInt(PrefDmTeammatesOnlyKey, 0) == 1;

        string savedTheme = PlayerPrefs.GetString(PrefSelectedThemeKey, RoatanThemeCatalog.ClassicRoatanId);
        RoatanThemeDefinition resolved = RoatanThemeCatalog.GetUnlockedOrDefault(savedTheme);
        selectedThemeId = resolved.Id;
    }

    public static int GetOnlineTurnTimerSeconds()
    {
        EnsureInitialized();
        int preferred = turnTimerSeconds > 0 ? turnTimerSeconds : DefaultTurnTimerSeconds;
        return MatchTimingConfig.NormalizeOnlineTurnTimer(preferred, DefaultTurnTimerSeconds);
    }

    public static float GetBotThinkDelaySeconds(int playableCount)
    {
        EnsureInitialized();
        return GetBotThinkDelaySeconds(botSpeedMode, playableCount);
    }

    public static float GetBotThinkDelaySeconds(BotSpeedMode mode, int playableCount)
    {
        double unitRandom = UnityEngine.Random.value;
        return (float)MatchTimingConfig.ComputeBotThinkDelaySeconds(mode, playableCount, unitRandom);
    }

    public static void SetTurnTimerSeconds(int seconds)
    {
        EnsureInitialized();
        int normalized = MatchTimingConfig.NormalizeOfflineTurnTimer(seconds, DefaultTurnTimerSeconds);
        if (turnTimerSeconds == normalized) return;
        turnTimerSeconds = normalized;
        PlayerPrefs.SetInt(PrefTurnTimerKey, turnTimerSeconds);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void StepTurnTimer(int deltaSteps)
    {
        EnsureInitialized();
        SetTurnTimerSeconds(turnTimerSeconds + deltaSteps * MatchTimingConfig.TimerStepSeconds);
    }

    public static void SetAutoSkipSeconds(int seconds)
    {
        EnsureInitialized();
        int normalized = MatchTimingConfig.NormalizeAutoSkipSeconds(seconds, DefaultAutoSkipSeconds);
        if (autoSkipSeconds == normalized) return;
        autoSkipSeconds = normalized;
        PlayerPrefs.SetInt(PrefAutoSkipKey, autoSkipSeconds);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void StepAutoSkipTimer(int deltaSteps)
    {
        EnsureInitialized();
        SetAutoSkipSeconds(autoSkipSeconds + deltaSteps * MatchTimingConfig.TimerStepSeconds);
    }

    public static void SetBotSpeedMode(BotSpeedMode mode)
    {
        EnsureInitialized();
        BotSpeedMode normalized = MatchTimingConfig.NormalizeBotSpeed(mode, BotSpeedMode.Natural);
        if (botSpeedMode == normalized) return;
        botSpeedMode = normalized;
        PlayerPrefs.SetInt(PrefBotSpeedKey, (int)botSpeedMode);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void SetTableStyle(RoatanTableStyle style)
    {
        EnsureInitialized();
        RoatanTableStyle normalized = style == RoatanTableStyle.Vertical
            ? RoatanTableStyle.Vertical
            : RoatanTableStyle.Horizontal;
        if (tableStyle == normalized) return;
        tableStyle = normalized;
        PlayerPrefs.SetInt(PrefTableStyleKey, (int)tableStyle);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void SetSfxEnabled(bool enabled)
    {
        EnsureInitialized();
        if (sfxEnabled == enabled) return;
        sfxEnabled = enabled;
        PlayerPrefs.SetInt(PrefSfxEnabledKey, sfxEnabled ? 1 : 0);
        PlayerPrefs.SetInt(PrefLegacyMuteKey, sfxEnabled ? 0 : 1);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void SetSfxVolumePercent(int percent)
    {
        EnsureInitialized();
        int normalized = MatchTimingConfig.SnapToStep(percent, 0, 100, SfxVolumeStepPercent);
        if (sfxVolumePercent == normalized) return;
        sfxVolumePercent = normalized;
        PlayerPrefs.SetInt(PrefSfxVolumeKey, sfxVolumePercent);
        if (sfxVolumePercent > 0 && !sfxEnabled)
        {
            sfxEnabled = true;
            PlayerPrefs.SetInt(PrefSfxEnabledKey, 1);
            PlayerPrefs.SetInt(PrefLegacyMuteKey, 0);
        }
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void StepSfxVolume(int deltaSteps)
    {
        EnsureInitialized();
        SetSfxVolumePercent(sfxVolumePercent + deltaSteps * SfxVolumeStepPercent);
    }

    public static void SetHapticsEnabled(bool enabled)
    {
        EnsureInitialized();
        if (hapticsEnabled == enabled) return;
        hapticsEnabled = enabled;
        PlayerPrefs.SetInt(PrefHapticsKey, hapticsEnabled ? 1 : 0);
        PlayerPrefs.Save();
        if (hapticsEnabled)
        {
            TriggerHapticFeedback(heavy: false);
        }
        NotifyChanged();
    }

    public static void SetPlayableGlowEnabled(bool enabled)
    {
        EnsureInitialized();
        if (playableGlowEnabled == enabled) return;
        playableGlowEnabled = enabled;
        PlayerPrefs.SetInt(PrefPlayableGlowKey, playableGlowEnabled ? 1 : 0);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void SetOneTapAutoPlaySingleEnd(bool enabled)
    {
        EnsureInitialized();
        if (oneTapAutoPlaySingleEnd == enabled) return;
        oneTapAutoPlaySingleEnd = enabled;
        PlayerPrefs.SetInt(PrefOneTapAutoPlayKey, oneTapAutoPlaySingleEnd ? 1 : 0);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void SetMuteOpponentTableTalk(bool muted)
    {
        EnsureInitialized();
        if (muteOpponentTableTalk == muted) return;
        muteOpponentTableTalk = muted;
        PlayerPrefs.SetInt(PrefMuteOpponentTalkKey, muteOpponentTableTalk ? 1 : 0);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static void SetDirectMessagesTeammatesOnly(bool teammatesOnly)
    {
        EnsureInitialized();
        if (directMessagesTeammatesOnly == teammatesOnly) return;
        directMessagesTeammatesOnly = teammatesOnly;
        PlayerPrefs.SetInt(PrefDmTeammatesOnlyKey, directMessagesTeammatesOnly ? 1 : 0);
        PlayerPrefs.Save();
        NotifyChanged();
    }

    public static bool TrySelectTheme(string themeId)
    {
        EnsureInitialized();
        RoatanThemeDefinition def = RoatanThemeCatalog.FindById(themeId);
        if (def == null || !RoatanThemeCatalog.IsThemeUnlocked(def.Id))
        {
            return false;
        }

        bool changed = !string.Equals(selectedThemeId, def.Id, StringComparison.OrdinalIgnoreCase);
        selectedThemeId = def.Id;
        if (changed)
        {
            PlayerPrefs.SetString(PrefSelectedThemeKey, selectedThemeId);
            PlayerPrefs.Save();
        }

        RoatanVisualAssets.ApplyTheme(selectedThemeId);
        if (changed)
        {
            NotifyChanged();
        }
        return true;
    }

    public static void RevalidateSelectedTheme()
    {
        EnsureInitialized();
        string desired = PlayerPrefs.GetString(PrefSelectedThemeKey, selectedThemeId);
        RoatanThemeDefinition resolved = RoatanThemeCatalog.GetUnlockedOrDefault(desired);
        bool changed = !string.Equals(selectedThemeId, resolved.Id, StringComparison.OrdinalIgnoreCase);
        selectedThemeId = resolved.Id;
        if (RoatanVisualAssets.ActiveTheme == null ||
            !string.Equals(RoatanVisualAssets.ActiveTheme.Id, selectedThemeId, StringComparison.OrdinalIgnoreCase))
        {
            RoatanVisualAssets.ApplyTheme(selectedThemeId);
        }
        if (changed)
        {
            NotifyChanged();
        }
    }

    /// <summary>
    /// Triggers lightweight native haptic vibration on Android/iOS when HapticsEnabled is ON.
    /// Used on your turn start (light pulse) and tile slam (stronger tactile thump).
    /// </summary>
    public static void TriggerHapticFeedback(bool heavy = false)
    {
        EnsureInitialized();
        if (!hapticsEnabled) return;

#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaObject vibrator = activity?.Call<AndroidJavaObject>("getSystemService", "vibrator"))
            {
                if (vibrator != null && vibrator.Call<bool>("hasVibrator"))
                {
                    long durationMs = heavy ? 55L : 24L;
                    int amplitude = heavy ? 190 : 95;
                    using (AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION"))
                    {
                        int sdkInt = version.GetStatic<int>("SDK_INT");
                        if (sdkInt >= 26)
                        {
                            using (AndroidJavaClass effectClass = new AndroidJavaClass("android.os.VibrationEffect"))
                            using (AndroidJavaObject effect = effectClass.CallStatic<AndroidJavaObject>("createOneShot", durationMs, amplitude))
                            {
                                vibrator.Call("vibrate", effect);
                                return;
                            }
                        }
                    }
                    vibrator.Call("vibrate", durationMs);
                    return;
                }
            }
        }
        catch
        {
            // Fall back safely if Android Vibrator service is unavailable
        }
        Handheld.Vibrate();
#elif UNITY_IOS && !UNITY_EDITOR
        Handheld.Vibrate();
#endif
    }

    public static string FormatTurnTimer(int seconds)
    {
        return seconds <= 0 ? "OFF" : $"{seconds}s";
    }

    public static string FormatAutoSkip(int seconds)
    {
        return seconds <= 0 ? "0s (Instant)" : $"{seconds}s";
    }

    public static string FormatAutoSkipCompact(int seconds)
    {
        return seconds <= 0 ? "Instant" : $"{seconds}s";
    }

    public static string FormatBotSpeedLabel(BotSpeedMode mode)
    {
        switch (mode)
        {
            case BotSpeedMode.Fast: return "Fast";
            case BotSpeedMode.Relaxed: return "Relaxed";
            default: return "Natural";
        }
    }

    public static string FormatBotSpeedDetail(BotSpeedMode mode)
    {
        switch (mode)
        {
            case BotSpeedMode.Fast: return "Fast (0.5s – 0.9s per move)";
            case BotSpeedMode.Relaxed: return "Relaxed (2.2s – 3.5s per move)";
            default: return "Natural (1.1s – 2.2s per move)";
        }
    }

    public static string FormatTableStyleLabel(RoatanTableStyle style)
    {
        return style == RoatanTableStyle.Vertical ? "Vertical" : "Horizontal";
    }

    private static void NotifyChanged()
    {
        SettingsChanged?.Invoke();
    }
}
