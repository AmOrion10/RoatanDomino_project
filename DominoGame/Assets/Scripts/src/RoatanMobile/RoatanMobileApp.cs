using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

using DominoCommon.com.domino.common.Scripts;
using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

using TMPro;

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class RoatanMobileApp : MonoBehaviour
{
    private const string PrefWinsKey = "RoatanDomino_Wins";
    private const string PrefGamesKey = "RoatanDomino_Games";
    private const string PrefPresetModeKey = "RoatanDomino_PresetMode";
    private const string PrefPresetFormatKey = "RoatanDomino_PresetFormat";
    private const string PrefPresetOneOneKey = "RoatanDomino_PresetOneOne";
    private const string PrefPresetDiffKey = "RoatanDomino_PresetDiff";
    private const string PrefPresetBotsKey = "RoatanDomino_PresetBots";

    public static RoatanMobileApp Instance { get; private set; }

    private TMP_FontAsset uiFont;
    private Canvas rootCanvas;
    private RectTransform safeAreaRoot;

    // Screens & Modals
    private GameObject homeScreen;
    private GameObject matchSetupSheet;
    private GameObject utilityDrawerOverlay;
    private GameObject matchScreen;
    private GameObject howToPlayModal;
    private GameObject roundSummaryOverlay;
    private GameObject appUpdateModal;
    private GameObject settingsModal;
    private GameObject settingsTimersCard;
    private GameObject offlineMatchMenuOverlay;
    private GameObject offlineMatchMenuMainPanel;
    private GameObject offlineMatchAbandonConfirmPanel;
    private GameObject offlineMatchPausedBadgeObj;
    private TMP_Text offlineMatchContinueBtnLabel;
    private TMP_Text offlineMatchPauseBtnLabel;
    private Image offlineMatchPauseBtnImg;
    private Image offlineMatchSfxSwitchImg;
    private TMP_Text offlineMatchSfxStatusLabel;
    private Image offlineMatchHapticsSwitchImg;
    private TMP_Text offlineMatchHapticsStatusLabel;
    private Image offlineMatchGlowSwitchImg;
    private TMP_Text offlineMatchGlowStatusLabel;
    private GameObject offlinePausedBannerOverlay;
    private bool offlineMatchPaused;
    private int lastAppliedTurnTimerSeconds;
    private int lastAppliedAutoSkipSeconds;
    private RoatanOnlineController onlineController;
    private RoatanSandboxController sandboxController;
    private RoatanAppUpdateService appUpdateService;
    private RoatanRemoteConfigManager remoteConfigManager;

    // LiveOps Modals, Gates & Theme Surface Refs
    private Image rootTableBgImg;
    private Image offlineHandDockImg;
    private Image homeLogoDomLeftImg;
    private Image homeLogoDomRightImg;
    private Image homeHeaderOutlineImg;
    private GameObject homePlayOnlineMaintBadgeObj;
    private GameObject homeSandboxBtnObj;
    private GameObject homeSandboxProBadgeObj;
    private GameObject drawerSandboxBtnObj;
    private GameObject drawerSandboxProBadgeObj;
    private GameObject diffProBtnObj;
    private GameObject diffProBadgeObj;
    private GameObject settingsGameplayAidsCard;
    private LayoutElement settingsGameplayAidsLayout;
    private GameObject settingsTableStyleHeaderObj;
    private GameObject settingsTableStyleVerticalProBadgeObj;
    private GameObject settingsSocialPrivacyCard;
    private GameObject settingsThemesCard;
    private readonly Dictionary<string, GameObject> settingsThemeCardObjs = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, Image> settingsThemeBadgeBgs = new Dictionary<string, Image>();
    private readonly Dictionary<string, GameObject> settingsThemeLockIcons = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, TMP_Text> settingsThemeNameLabels = new Dictionary<string, TMP_Text>();

    private GameObject maintenanceModal;
    private TMP_Text maintenanceMessageLabel;
    private TMP_Text maintenanceStatusLabel;
    private Button maintenanceRefreshBtn;

    private GameObject goPremiumModal;
    private TMP_Text goPremiumFeatureTitleLabel;
    private TMP_Text goPremiumBodyLabel;
    private TMP_Text goPremiumStatusLabel;
    private Button goPremiumRefreshBtn;

    // Settings Modal UI refs
    private TMP_Text settingsTurnTimerValueLabel;
    private TMP_Text settingsTurnTimerNoteLabel;
    private TMP_Text settingsAutoSkipValueLabel;
    private TMP_Text settingsBotSpeedDetailLabel;
    private readonly Dictionary<BotSpeedMode, Image> settingsBotSpeedBtns = new Dictionary<BotSpeedMode, Image>();
    private Image settingsSfxSwitchImg;
    private TMP_Text settingsSfxStatusLabel;
    private TMP_Text settingsSfxVolLabel;
    private Image settingsSfxVolFillImg;
    private Image settingsHapticsSwitchImg;
    private TMP_Text settingsHapticsStatusLabel;
    private Image settingsGlowSwitchImg;
    private TMP_Text settingsGlowStatusLabel;
    private Image settingsOneTapSwitchImg;
    private TMP_Text settingsOneTapStatusLabel;
    private TMP_Text settingsTableStyleStatusLabel;
    private readonly Dictionary<RoatanTableStyle, Button> settingsTableStyleBtnRefs = new Dictionary<RoatanTableStyle, Button>();
    private readonly Dictionary<RoatanTableStyle, Image> settingsTableStyleBtns = new Dictionary<RoatanTableStyle, Image>();
    private RoatanTableStyle lockedOfflineMatchTableStyle = RoatanTableStyle.Horizontal;
    private Image settingsMuteTalkSwitchImg;
    private TMP_Text settingsMuteTalkStatusLabel;
    private Image settingsDmTeamSwitchImg;
    private TMP_Text settingsDmTeamStatusLabel;
    private TMP_Text settingsThemeFeedbackLabel;
    private readonly Dictionary<string, Image> settingsThemeCardOutlines = new Dictionary<string, Image>();
    private readonly Dictionary<string, TMP_Text> settingsThemeBadgeLabels = new Dictionary<string, TMP_Text>();
    private Button settingsRecenterBoardBtn;
    private Button settingsDoneBtn;

    // App Version Update UI refs
    private Image appUpdateModalOutline;
    private Image appUpdateBadgeDiscImg;
    private TMP_Text appUpdateTitleLabel;
    private TMP_Text appUpdateVersionLabel;
    private TMP_Text appUpdateNotesLabel;
    private Button appUpdateLaterBtn;
    private GameObject homeMenuUpdateBadgeObj;
    private GameObject drawerUpdateBadgeObj;
    private TMP_Text drawerUpdateVersionLabel;
    private GameObject drawerUpdateStatusBannerObj;
    private Image drawerUpdateStatusBannerBg;
    private TMP_Text drawerUpdateStatusLabel;

    // Home UI refs (Decluttered 2-step lobby + compact top bar + utility drawer)
    private TMP_Text subtitleLabel;
    private TMP_Text subtitleShadowLabel;
    private TMP_Text activePresetPillLabel;
    private TMP_Text topLangPillLabel;
    private TMP_Text drawerStatsLabel;
    private TMP_InputField drawerServerUrlInput;
    private TMP_Text drawerServerPreviewLabel;
    private readonly Dictionary<RoatanServerPreset, Image> drawerServerPresetBtns = new Dictionary<RoatanServerPreset, Image>();
    private RoatanServerPreset drawerServerPreset = RoatanServerPreset.Localhost;
    private bool suppressDrawerServerEvents;
    private TMP_Text statsLabel;
    private TMP_Text modeHeadingLabel;
    private TMP_Text cerradoTitleLabel;
    private TMP_Text cerradoDescLabel;
    private TMP_Text drawTitleLabel;
    private TMP_Text drawDescLabel;
    private TMP_Text diffHeadingLabel;
    private TMP_Text diffDescLabel;
    private TMP_Text formatDescLabel;
    private GameObject setupRuleTooltipCard;
    private TMP_Text setupRuleTooltipText;
    private Button oneOnePlayoffBtn;
    private Image oneOnePlayoffBtnImg;
    private Image oneOnePlayoffSwitchImg;
    private TMP_Text oneOnePlayoffBtnLabel;
    private TMP_Text opponentsHeaderLabel;
    private GameObject opponentsRowObj;
    private TMP_Text fixed2v2NoteLabel;
    private TMP_Text playNowBtnLabel;
    private TMP_Text homeSoundBtnLabel;
    private TMP_Text howToPlayBtnLabel;
    private TMP_Text onlineModeBtnLabel;

    // Tabbed How-To-Play refs (Six-Lov, Two-Best, Cut-Throat, Game Bruk)
    private TMP_Text rulesBodyLabel;
    private readonly Dictionary<string, Image> rulesTabImages = new Dictionary<string, Image>();
    private string activeRulesTab = "Six-Lov";

    private readonly Dictionary<RoatanGameMode, Image> modeCardImages = new Dictionary<RoatanGameMode, Image>();
    private readonly Dictionary<RoatanGameMode, Image> modeCardOutlines = new Dictionary<RoatanGameMode, Image>();
    private readonly Dictionary<MatchFormat, Image> formatBtnImages = new Dictionary<MatchFormat, Image>();
    private readonly Dictionary<BotDifficulty, Image> diffBtnImages = new Dictionary<BotDifficulty, Image>();
    private readonly Dictionary<BotDifficulty, Image> diffBtnOutlines = new Dictionary<BotDifficulty, Image>();
    private readonly Dictionary<BotDifficulty, TMP_Text> diffBtnLabels = new Dictionary<BotDifficulty, TMP_Text>();
    private readonly Dictionary<int, Image> botCountBtnImages = new Dictionary<int, Image>();
    private readonly Dictionary<int, GameObject> botCountBtnObjs = new Dictionary<int, GameObject>();

    // Match UI refs
    private RoatanBoardView boardView;
    private TMP_Text matchBackBtnLabel;
    private TMP_Text matchFitBtnLabel;
    private TMP_Text matchHeaderPill;
    private TMP_Text matchStatusBanner;
    private TMP_Text matchSoundBtnLabel;
    private RectTransform handContainer;
    private RectTransform handScrollViewport;
    private ScrollRect handScrollRect;
    private HorizontalLayoutGroup handLayoutGroup;
    private Button actionButton;
    private TMP_Text actionButtonLabel;
    private Button slamButton;
    private Button emoteWheelBtn;
    private RoatanTableTalkUI tableTalkUI;
    private RoatanBlockedPipRevealOverlay pipRevealOverlay;
    private bool slamArmed;

    // Match Resilience HUD refs (10s turn timer, 5s auto-pass, Bot Auto-Playing + Resume Control)
    private GameObject humanTimerBadgeObj;
    private Image humanTimerBadgeBg;
    private Image humanTimerBadgeOutline;
    private TMP_Text humanTimerLabel;
    private GameObject humanBotIndicatorObj;
    private TMP_Text humanBotIndicatorLabel;
    private Button resumeControlBtn;
    private Coroutine humanTimerRoutine;
    private bool humanTurnIsAutoPass;

    // Opponent seat badges (Top = index 0, Upper-Left = index 1, Upper-Right = index 2)
    private readonly List<OpponentSeatUI> opponentSeats = new List<OpponentSeatUI>();
    private readonly Dictionary<int, HashSet<int>> playerPassedPips = new Dictionary<int, HashSet<int>>();
    private RectTransform humanPassedPipsRow;
    private readonly List<GameObject> humanPassedPipObjs = new List<GameObject>();

    // Summary overlay refs
    private RectTransform summaryCardRect;
    private Image summaryCardOutline;
    private Image summaryTrophyDiscBg;
    private Image summaryTrophyRing;
    private Image summaryTrophyIcon;
    private TMP_Text summaryTitleLabel;
    private Image summaryReasonPillBg;
    private Image summaryReasonPillOutline;
    private LayoutElement summaryReasonPillLayout;
    private TMP_Text summaryReasonLabel;
    private TMP_Text summaryStandingsHeaderLabel;
    private Transform summaryStandingsContainer;
    private readonly List<GameObject> spawnedSummaryRows = new List<GameObject>();
    private Button summaryNextBtn;
    private Image summaryNextBtnOutline;
    private TMP_Text summaryNextBtnLabel;
    private Button summaryNewMatchBtn;
    private TMP_Text summaryNewMatchBtnLabel;
    private TMP_Text summaryMenuBtnLabel;
    private TMP_Text rulesGotItLabel;

    // Selection & Match State
    private RoatanGameMode selectedMode = RoatanGameMode.BlockedCerrado;
    private MatchFormat selectedFormat = MatchFormat.SIX_LOV;
    private bool selectedOneOnePlayoff = false;
    private BotDifficulty selectedDifficulty = BotDifficulty.Novice;
    private int selectedBotCount = 3; // 1 (1v1), 2 (3P), or 3 (4P / 2v2)

    private RoatanMatchEngine engine;
    private RoatanBotBrain botBrain;
    private Coroutine turnRoutine;
    private DominoDto selectedHandDomino;
    private List<RoatanMatchEngine.LegalMove> currentHumanMoves = new List<RoatanMatchEngine.LegalMove>();
    private readonly List<GameObject> spawnedHandTiles = new List<GameObject>();
    private bool waitingForHumanInput;

    private class OpponentSeatUI
    {
        public GameObject Root;
        public Image Background;
        public Image TurnRing;
        public TMP_Text NameText;
        public TMP_Text CountText;
        public TMP_Text ScoreText;
        public RectTransform PassedPipsRow;
        public List<GameObject> PassedPipObjs = new List<GameObject>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoLaunch()
    {
        if (Instance != null) return;
        GameObject appObj = new GameObject("RoatanMobileApp");
        DontDestroyOnLoad(appObj);
        appObj.AddComponent<RoatanMobileApp>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (Application.isMobilePlatform)
        {
            Screen.orientation = ScreenOrientation.Portrait;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
        }

        RoatanLocalization.Initialize();
        remoteConfigManager = gameObject.AddComponent<RoatanRemoteConfigManager>();
        RoatanGameSettings.Initialize();
        LoadSavedMatchPreset();
        RoatanVisualAssets.EnsureInitialized();
        RoatanVisualAssets.ApplyTheme(RoatanGameSettings.SelectedThemeId);
        gameObject.AddComponent<RoatanSoundFX>();
        appUpdateService = gameObject.AddComponent<RoatanAppUpdateService>();
        uiFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

        EnsureEventSystem();
        BuildRootCanvas();
        BuildHomeScreen();
        BuildMatchSetupSheet();
        BuildUtilityDrawer();
        BuildMatchScreen();
        BuildHowToPlayModal();
        BuildRoundSummaryOverlay();
        BuildAppUpdateModal();
        BuildSettingsModal();
        BuildOfflineMatchMenuOverlay();
        BuildLiveOpsModals();

        lastAppliedTurnTimerSeconds = RoatanGameSettings.TurnTimerSeconds;
        lastAppliedAutoSkipSeconds = RoatanGameSettings.AutoSkipSeconds;

        onlineController = gameObject.AddComponent<RoatanOnlineController>();
        onlineController.Initialize(safeAreaRoot, uiFont, ShowHomeScreen, OnOnlineMatchRejoined);

        sandboxController = gameObject.AddComponent<RoatanSandboxController>();
        sandboxController.Initialize(safeAreaRoot, uiFont, OnSandboxStudioExited);

        RoatanLocalization.LanguageChanged += OnLanguageChanged;
        RoatanGameSettings.SettingsChanged += OnGameSettingsChanged;
        RoatanVisualAssets.ThemeApplied += OnThemeApplied;
        if (remoteConfigManager != null)
        {
            remoteConfigManager.OnConfigUpdated += OnRemoteConfigUpdated;
        }
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    private void Start()
    {
        RefreshLiveOpsUI();
        ShowHomeScreen();
        onlineController?.CheckPendingRejoinOnStartup();
        appUpdateService?.CheckForUpdates(isManual: false, OnAppUpdateCheckCompleted);
        remoteConfigManager?.RefreshConfig(force: true);
    }

    public bool EnsureMultiplayerAllowedOrShowMandatoryUpdate()
    {
        if (appUpdateService != null && appUpdateService.IsMandatoryUpdateRequired)
        {
            ShowAppUpdateModal(appUpdateService.LatestVersionInfo, isMandatory: true);
            return false;
        }
        return true;
    }

    private void OnOnlineMatchRejoined()
    {
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopMatchRoutine();
        homeScreen.SetActive(false);
        sandboxController?.HideSandbox();
        if (matchSetupSheet != null) matchSetupSheet.SetActive(false);
        if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
        matchScreen.SetActive(false);
        howToPlayModal.SetActive(false);
        roundSummaryOverlay.SetActive(false);
    }

    private void LoadSavedMatchPreset()
    {
        selectedMode = (RoatanGameMode)PlayerPrefs.GetInt(PrefPresetModeKey, (int)RoatanGameMode.BlockedCerrado);
        selectedFormat = (MatchFormat)PlayerPrefs.GetInt(PrefPresetFormatKey, (int)MatchFormat.SIX_LOV);
        selectedOneOnePlayoff = PlayerPrefs.GetInt(PrefPresetOneOneKey, 0) == 1;
        selectedDifficulty = (BotDifficulty)PlayerPrefs.GetInt(PrefPresetDiffKey, (int)BotDifficulty.Novice);
        selectedBotCount = Mathf.Clamp(PlayerPrefs.GetInt(PrefPresetBotsKey, 3), 1, 3);
    }

    private void SaveMatchPreset()
    {
        PlayerPrefs.SetInt(PrefPresetModeKey, (int)selectedMode);
        PlayerPrefs.SetInt(PrefPresetFormatKey, (int)selectedFormat);
        PlayerPrefs.SetInt(PrefPresetOneOneKey, selectedOneOnePlayoff ? 1 : 0);
        PlayerPrefs.SetInt(PrefPresetDiffKey, (int)selectedDifficulty);
        PlayerPrefs.SetInt(PrefPresetBotsKey, selectedBotCount);
        PlayerPrefs.Save();
    }

    private void CycleLanguage()
    {
        RoatanLanguage[] langs = { RoatanLanguage.English, RoatanLanguage.Spanish, RoatanLanguage.French, RoatanLanguage.German };
        int idx = System.Array.IndexOf(langs, RoatanLocalization.CurrentLanguage);
        RoatanLanguage next = langs[(idx + 1) % langs.Length];
        RoatanSoundFX.Instance?.PlayTap();
        RoatanLocalization.SetLanguage(next);
    }

    private void OnDestroy()
    {
        RoatanLocalization.LanguageChanged -= OnLanguageChanged;
        RoatanGameSettings.SettingsChanged -= OnGameSettingsChanged;
        RoatanVisualAssets.ThemeApplied -= OnThemeApplied;
        if (remoteConfigManager != null)
        {
            remoteConfigManager.OnConfigUpdated -= OnRemoteConfigUpdated;
        }
        RoatanOnlineController.ServerEndpointChanged -= SyncDrawerServerEndpointFromPrefs;
        SceneManager.activeSceneChanged -= OnSceneChanged;
    }

    private bool IsOfflineMatchInProgress()
    {
        return matchScreen != null && matchScreen.activeSelf && engine != null && !engine.IsMatchOver;
    }

    private bool IsTableStyleLockedForActiveMatch()
    {
        if (IsOfflineMatchInProgress()) return true;
        return onlineController != null && onlineController.IsInAnyOnlineMatchView;
    }

    public void OpenSettingsModal()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
        if (settingsModal == null) return;
        if (settingsThemeFeedbackLabel != null)
        {
            RoatanThemeDefinition activeDef = RoatanThemeCatalog.GetUnlockedOrDefault(RoatanGameSettings.SelectedThemeId);
            string activeName = RoatanThemeCatalog.GetLiveDisplayName(activeDef);
            settingsThemeFeedbackLabel.text = $"{activeName} is active. Tap any unlocked theme to apply immediately.";
            settingsThemeFeedbackLabel.color = new Color(0.76f, 0.90f, 0.94f);
        }
        bool inOfflineMatch = matchScreen != null && matchScreen.activeSelf;
        bool inLiveOnlineMatch = onlineController != null && onlineController.IsInLiveOnlineMatch;
        bool inAnyOnlineMatch = onlineController != null && onlineController.IsInAnyOnlineMatchView;
        bool showRecenter = inOfflineMatch || inAnyOnlineMatch;
        if (settingsTimersCard != null)
        {
            settingsTimersCard.SetActive(!inLiveOnlineMatch);
        }
        if (settingsRecenterBoardBtn != null)
        {
            settingsRecenterBoardBtn.gameObject.SetActive(showRecenter);
        }
        if (settingsDoneBtn != null)
        {
            RectTransform dr = settingsDoneBtn.GetComponent<RectTransform>();
            dr.anchoredPosition = showRecenter ? new Vector2(180f, -748f) : new Vector2(0f, -748f);
            dr.sizeDelta = showRecenter ? new Vector2(520f, 88f) : new Vector2(880f, 88f);
        }
        RefreshLiveOpsUI();
        settingsModal.transform.SetAsLastSibling();
        settingsModal.SetActive(true);
        remoteConfigManager?.RefreshConfigIfStale();
    }

    public void CloseSettingsModal()
    {
        if (settingsModal != null)
        {
            settingsModal.SetActive(false);
        }
    }

    private void OnGameSettingsChanged()
    {
        RefreshSettingsModalUI();
        RefreshOfflineMatchMenuUI();
        RefreshSoundLabels();

        int currentTurnTimer = RoatanGameSettings.TurnTimerSeconds;
        int currentAutoSkip = RoatanGameSettings.AutoSkipSeconds;
        bool timerSettingsChanged = currentTurnTimer != lastAppliedTurnTimerSeconds ||
                                    currentAutoSkip != lastAppliedAutoSkipSeconds;
        lastAppliedTurnTimerSeconds = currentTurnTimer;
        lastAppliedAutoSkipSeconds = currentAutoSkip;

        if (engine != null)
        {
            engine.ConfiguredTurnTimeoutSeconds = currentTurnTimer;
            engine.ConfiguredAutoPassTimeoutSeconds = currentAutoSkip;
            engine.ConfiguredBotSpeedMode = RoatanGameSettings.BotSpeedMode;

            if (matchScreen != null && matchScreen.activeSelf)
            {
                RebuildHumanHand();
                if (timerSettingsChanged && waitingForHumanInput && !engine.CurrentPlayer.IsBot && !engine.CurrentPlayer.IsBotControlled)
                {
                    if (!humanTurnIsAutoPass)
                    {
                        if (currentTurnTimer <= 0)
                        {
                            StopHumanTurnTimer();
                        }
                        else
                        {
                            StartHumanTurnTimer(isAutoPass: false);
                        }
                    }
                    else
                    {
                        StartHumanTurnTimer(isAutoPass: true);
                    }
                }
            }
        }
    }

    private void OnSceneChanged(Scene oldScene, Scene newScene)
    {
        EnsureEventSystem();
        if (rootCanvas != null)
        {
            rootCanvas.gameObject.SetActive(true);
        }
    }

    private void OnLanguageChanged()
    {
        RefreshHomeSelections();
        RefreshSoundLabels();
        RefreshStaticLabels();
    }

    private static void EnsureEventSystem()
    {
        if (FindObjectOfType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
    }

    // ==================== NAVIGATION ====================

    private void ShowHomeScreen()
    {
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopMatchRoutine();
        ChatManager.Instance?.SetActiveRoundChatLocked(false);
        tableTalkUI?.ClearAllBubbles();
        tableTalkUI?.HideAllOverlays();
        pipRevealOverlay?.HideImmediate();
        rootCanvas.gameObject.SetActive(true);
        onlineController?.HideOnline();
        sandboxController?.HideSandbox();
        homeScreen.SetActive(true);
        if (matchSetupSheet != null) matchSetupSheet.SetActive(false);
        if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
        matchScreen.SetActive(false);
        howToPlayModal.SetActive(false);
        roundSummaryOverlay.SetActive(false);
        RefreshStaticLabels();
        RefreshLiveOpsUI();
        RefreshHomeSelections();
        RefreshSoundLabels();
        remoteConfigManager?.RefreshConfigIfStale();
    }

    private void StartNewMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (selectedDifficulty == BotDifficulty.Pro &&
            remoteConfigManager != null &&
            !remoteConfigManager.CanAccessFeature(RoatanRemoteConfigManager.FeatureProBotDifficulty, out _))
        {
            selectedDifficulty = BotDifficulty.Novice;
        }
        if (RoatanGameSettings.TableStyle == RoatanTableStyle.Vertical &&
            remoteConfigManager != null &&
            !remoteConfigManager.CanAccessFeature(RoatanRemoteConfigManager.FeatureVerticalTableStyle, out _))
        {
            RoatanGameSettings.SetTableStyle(RoatanTableStyle.Horizontal);
        }
        SaveMatchPreset();
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopMatchRoutine();
        ChatManager.Instance?.SetActiveRoundChatLocked(true);
        tableTalkUI?.ClearAllBubbles();
        tableTalkUI?.HideAllOverlays();
        pipRevealOverlay?.HideImmediate();

        TableStyle tableStyle = selectedMode == RoatanGameMode.BlockedCerrado ? TableStyle.BLOCK : TableStyle.DRAW;
        int bots = selectedFormat == MatchFormat.SIX_LOV ? 3 : selectedBotCount;
        if (selectedFormat == MatchFormat.TWO_BEST && bots == 2) bots = 1; // Two-Best supports 1v1 or 2v2
        bool isTeam2v2 = selectedFormat == MatchFormat.SIX_LOV || (selectedFormat == MatchFormat.TWO_BEST && bots == 3);
        lockedOfflineMatchTableStyle = RoatanGameSettings.TableStyle;
        engine = new RoatanMatchEngine(
            tableStyle,
            selectedFormat,
            selectedDifficulty,
            bots,
            isTeam2v2: isTeam2v2,
            oneOnePlayoff: selectedFormat == MatchFormat.SIX_LOV && selectedOneOnePlayoff,
            lockedMatchTableStyle: lockedOfflineMatchTableStyle);
        engine.ConfiguredTurnTimeoutSeconds = RoatanGameSettings.TurnTimerSeconds;
        engine.ConfiguredAutoPassTimeoutSeconds = RoatanGameSettings.AutoSkipSeconds;
        engine.ConfiguredBotSpeedMode = RoatanGameSettings.BotSpeedMode;
        botBrain = new RoatanBotBrain();

        onlineController?.HideOnline();
        homeScreen.SetActive(false);
        sandboxController?.HideSandbox();
        if (matchSetupSheet != null) matchSetupSheet.SetActive(false);
        if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
        howToPlayModal.SetActive(false);
        roundSummaryOverlay.SetActive(false);
        matchScreen.SetActive(true);

        BeginRound();
    }

    private void BeginRound()
    {
        BeginRoundInternal(rematchAfterBreak: false);
    }

    private void BeginRematchAfterBreak()
    {
        BeginRoundInternal(rematchAfterBreak: true);
    }

    private void BeginRoundInternal(bool rematchAfterBreak)
    {
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopMatchRoutine();
        StopHumanTurnTimer();
        roundSummaryOverlay.SetActive(false);
        tableTalkUI?.ClearAllBubbles();
        tableTalkUI?.HideAllOverlays();
        pipRevealOverlay?.HideImmediate();
        selectedHandDomino = null;
        slamArmed = false;
        if (slamButton != null) slamButton.gameObject.SetActive(false);
        if (actionButton != null) actionButton.gameObject.SetActive(false);
        waitingForHumanInput = false;
        currentHumanMoves.Clear();
        playerPassedPips.Clear();
        botBrain.ResetForRound();

        // Hide player hands and clear board while the 28-tile table shuffle plays
        foreach (GameObject go in spawnedHandTiles) Destroy(go);
        spawnedHandTiles.Clear();
        boardView.ClearBoard();
        RefreshMatchHeader();
        RefreshOpponentSeats();
        RefreshHumanPassedPips();
        RefreshHumanTakeoverIndicators();

        turnRoutine = StartCoroutine(BeginRoundWithShuffleCoroutine(rematchAfterBreak));
    }

    private IEnumerator BeginRoundWithShuffleCoroutine(bool rematchAfterBreak)
    {
        tableTalkUI?.ClearAllBubbles();
        UpdateStatusBanner("Shuffling & Mixing Tiles...");
        RoatanSoundFX.Instance?.PlayShuffleAndMix();
        float shuffleDuration = RoatanSoundFX.Instance != null
            ? RoatanSoundFX.Instance.GetShuffleClipDuration()
            : 5.0f;

        yield return StartCoroutine(boardView.PlayTableShuffleAndDealCoroutine(
            shuffleDuration,
            engine.Players.Count,
            UpdateStatusBanner));

        while (offlineMatchPaused)
        {
            yield return null;
        }

        // Post-deal "Call Your Padna!" (CHOOSE_POSER) flow:
        // Deal the new round's tiles first, display the player's newly dealt hand (locked),
        // let the round winner choose Pose Myself vs Pass Pose to Padna (25s timer + View Hand peek),
        // then unlock Turn 1 for the chosen poser (winner or partner).
        if (!rematchAfterBreak &&
            engine.Phase == MatchPhase.CHOOSE_POSER &&
            engine.PoserChooserIndex >= 0 &&
            engine.PartnerCandidateIndex >= 0 &&
            engine.PoserChooserIndex < engine.Players.Count &&
            engine.PartnerCandidateIndex < engine.Players.Count)
        {
            engine.DealRoundWithoutOpeningPose(preserveChoosePoser: true);
            waitingForHumanInput = false;
            currentHumanMoves.Clear();
            selectedHandDomino = null;
            boardView.ClearSlots();
            RefreshMatchHeader();
            RefreshOpponentSeats();
            RefreshHumanPassedPips();
            RefreshHumanTakeoverIndicators();
            RebuildHumanHand();

            if (engine.PoserChooserIndex == 0 && tableTalkUI != null)
            {
                bool choiceDone = false;
                PoserChoice chosenPose = PoserChoice.POSE_MYSELF;
                string partnerName = engine.Players[engine.PartnerCandidateIndex].Name;
                UpdateStatusBanner("Call Your Padna! Inspect your hand and choose who poses first.");

                tableTalkUI.ShowChoosePoserPrompt(
                    partnerName,
                    RoatanMatchEngine.ChoosePoserTimeoutSeconds,
                    choice =>
                    {
                        chosenPose = choice;
                        engine.ConfirmPoserChoice(0, choice);
                        choiceDone = true;
                    },
                    shouldPauseTimer: () => offlineMatchPaused);

                while (!choiceDone)
                {
                    yield return null;
                }

                UpdateStatusBanner(chosenPose == PoserChoice.PASS_TO_PADNA
                    ? $"Passed pose to {partnerName}! {partnerName} opens Round {engine.RoundNumber}..."
                    : $"You're posing! Tap any domino to open Round {engine.RoundNumber}.");
            }
            else
            {
                engine.ConfirmPoserChoice(engine.Players[engine.PoserChooserIndex].Id, PoserChoice.POSE_MYSELF);
                UpdateStatusBanner($"{engine.CurrentPlayer.Name} is posing to open Round {engine.RoundNumber}...");
            }

            RefreshMatchHeader();
            RefreshOpponentSeats();
            RebuildHumanHand();
            turnRoutine = StartCoroutine(DriveTurnsCoroutine());
            yield break;
        }

        RoatanMatchEngine.PlacedTile opener = rematchAfterBreak
            ? engine.StartRematchAfterBreak()
            : engine.StartNewRound();
        RoatanMatchEngine.MatchPlayer starter = engine.Players.First(p => p.Id == opener.PlayerId);

        boardView.RebuildFromEngine(engine, animateLastTile: true);
        RoatanSoundFX.Instance?.PlayTilePlace();

        RefreshMatchHeader();
        RefreshOpponentSeats();
        RefreshHumanPassedPips();
        RefreshHumanTakeoverIndicators();
        RebuildHumanHand();
        UpdateStatusBanner(rematchAfterBreak
            ? $"REMATCH! Scores reset to 0 • {starter.Name} opened with [{opener.Domino.Side1}|{opener.Domino.Side2}]"
            : $"{starter.Name} opened with [{opener.Domino.Side1}|{opener.Domino.Side2}]");

        turnRoutine = StartCoroutine(DriveTurnsCoroutine());
    }

    private void OpenOnlineScreen()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (remoteConfigManager != null && remoteConfigManager.IsMaintenanceActive(out string maintenanceMessage))
        {
            ShowMaintenanceModal(maintenanceMessage);
            return;
        }
        if (!EnsureMultiplayerAllowedOrShowMandatoryUpdate())
        {
            return;
        }
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopMatchRoutine();
        tableTalkUI?.ClearAllBubbles();
        tableTalkUI?.HideAllOverlays();
        homeScreen.SetActive(false);
        sandboxController?.HideSandbox();
        if (matchSetupSheet != null) matchSetupSheet.SetActive(false);
        if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
        matchScreen.SetActive(false);
        howToPlayModal.SetActive(false);
        roundSummaryOverlay.SetActive(false);
        onlineController.ShowOnline();
    }

    private void OpenSandboxStudio()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (remoteConfigManager != null &&
            !remoteConfigManager.CanAccessFeature(RoatanRemoteConfigManager.FeatureSandboxStudio, out bool requiresPremium))
        {
            if (requiresPremium)
            {
                string label = remoteConfigManager.GetFeatureLabel(RoatanRemoteConfigManager.FeatureSandboxStudio, "Domino Sandbox Studio");
                ShowGoPremiumModal(label, $"{label} requires Roatán Domino Premium to unlock unlimited custom domino layouts and experiments.");
            }
            return;
        }
        if (sandboxController == null) return;
        // Isolated navigation: never touches RoatanMatchEngine, offline save slots, or online WebSocket sessions.
        if (matchSetupSheet != null) matchSetupSheet.SetActive(false);
        if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
        if (howToPlayModal != null) howToPlayModal.SetActive(false);
        if (homeScreen != null) homeScreen.SetActive(false);
        sandboxController.ShowSandbox();
    }

    private void OnSandboxStudioExited()
    {
        sandboxController?.HideSandbox();
        if (homeScreen != null)
        {
            homeScreen.SetActive(true);
        }
        RefreshStaticLabels();
        RefreshHomeSelections();
        RefreshSoundLabels();
    }

    // ==================== GAMEPLAY LOOP ====================

    private IEnumerator WaitMatchSeconds(float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (!offlineMatchPaused)
            {
                elapsed += Time.deltaTime;
            }
            yield return null;
        }
        while (offlineMatchPaused)
        {
            yield return null;
        }
    }

    private IEnumerator DriveTurnsCoroutine()
    {
        yield return StartCoroutine(WaitMatchSeconds(0.55f));

        while (true)
        {
            while (offlineMatchPaused)
            {
                yield return null;
            }

            if (engine.IsRoundOver(out _))
            {
                FinishCurrentRound();
                yield break;
            }

            RoatanMatchEngine.MatchPlayer active = engine.CurrentPlayer;
            RefreshMatchHeader();
            RefreshOpponentSeats();
            RefreshHumanTakeoverIndicators();

            List<RoatanMatchEngine.LegalMove> moves = engine.GetLegalMoves(active);

            if (!active.IsBot)
            {
                if (active.IsBotControlled)
                {
                    // 3-strike AFK Bot Takeover: play automatically at standard bot pacing (~1.2s),
                    // while remaining instantly interruptible if the player taps any tile or Resume Control.
                    waitingForHumanInput = false;
                    currentHumanMoves.Clear();
                    selectedHandDomino = null;
                    boardView.ClearSlots();
                    actionButton.gameObject.SetActive(false);
                    if (slamButton != null) slamButton.gameObject.SetActive(false);
                    StopHumanTurnTimer();
                    RebuildHumanHand();
                    UpdateStatusBanner("Bot Auto-Playing your turn... Tap any tile or Resume Control.");

                    float elapsed = 0f;
                    float takeoverDelay = RoatanGameSettings.GetBotThinkDelaySeconds(moves.Count);
                    while (elapsed < takeoverDelay && active.IsBotControlled)
                    {
                        if (!offlineMatchPaused)
                        {
                            elapsed += Time.deltaTime;
                        }
                        yield return null;
                    }

                    while (offlineMatchPaused && active.IsBotControlled)
                    {
                        yield return null;
                    }

                    if (!active.IsBotControlled)
                    {
                        // Human reclaimed control during pacing window -> hand back manual control immediately
                        continue;
                    }

                    engine.ExecuteBotControlledTurn(
                        botBrain,
                        out RoatanMatchEngine.PlacedTile botPlaced,
                        out List<DominoDto> botDrawn,
                        out bool botPassed);

                    if (botPlaced != null)
                    {
                        boardView.RebuildFromEngine(engine, animateLastTile: true);
                        RoatanSoundFX.Instance?.PlayPlace();
                        string drawNote = botDrawn.Count > 0 ? $" (drew {botDrawn.Count})" : "";
                        UpdateStatusBanner($"Bot Auto-Played [{botPlaced.Domino.Side1}|{botPlaced.Domino.Side2}]{drawNote}");
                    }
                    else if (botPassed)
                    {
                        RecordPlayerPassedOpenEnds(active.Id);
                        RoatanSoundFX.Instance?.PlayPass();
                        UpdateStatusBanner("Bot Auto-Passed (Paso!)");
                    }

                    RebuildHumanHand();
                    RefreshMatchHeader();
                    RefreshOpponentSeats();
                    yield return StartCoroutine(WaitMatchSeconds(0.35f));
                    continue;
                }

                currentHumanMoves = moves;
                selectedHandDomino = null;
                boardView.ClearSlots();
                waitingForHumanInput = true;
                RebuildHumanHand();
                RoatanGameSettings.TriggerHapticFeedback(heavy: false);

                if (moves.Count > 0)
                {
                    actionButton.gameObject.SetActive(false);
                    bool isOpeningFreePose = engine.Phase == MatchPhase.AWAITING_POSE && !engine.HasBoardStarted;
                    if (isOpeningFreePose)
                    {
                        UpdateStatusBanner(RoatanGameSettings.OneTapAutoPlaySingleEnd
                            ? "You're posing! Tap any domino to open the round."
                            : "You're posing! Tap any domino twice (or tap SLAM!) to open.");
                    }
                    else
                    {
                        UpdateStatusBanner(RoatanGameSettings.OneTapAutoPlaySingleEnd
                            ? $"Your turn! Tap a domino ({moves.Count} playable • One-Tap ON)"
                            : $"Your turn! Tap a glowing domino ({moves.Count} playable)");
                    }
                    StartHumanTurnTimer(isAutoPass: false);
                }
                else if (engine.CanCurrentPlayerDraw())
                {
                    actionButton.gameObject.SetActive(true);
                    actionButton.GetComponent<Image>().color = RoatanVisualAssets.IslandGold;
                    actionButtonLabel.text = RoatanLocalization.Tf("draw_tile", engine.BoneyardCount);
                    UpdateStatusBanner("No matching tile — tap Draw Tile!");
                    StartHumanTurnTimer(isAutoPass: false);
                }
                else
                {
                    int autoSkipSec = RoatanGameSettings.AutoSkipSeconds;
                    actionButton.gameObject.SetActive(true);
                    actionButton.GetComponent<Image>().color = RoatanVisualAssets.SunsetCoral;
                    actionButtonLabel.text = autoSkipSec <= 0 ? "Auto-Pass..." : $"Pass ({autoSkipSec}s)";
                    UpdateStatusBanner(autoSkipSec <= 0
                        ? "No valid move — Instant Auto-Pass (no penalty)"
                        : $"No valid move — tap Pass or wait {autoSkipSec}s for Auto-Pass (no penalty)");
                    StartHumanTurnTimer(isAutoPass: true);
                }

                yield break;
            }

            // Bot turn
            waitingForHumanInput = false;
            currentHumanMoves.Clear();
            actionButton.gameObject.SetActive(false);
            RebuildHumanHand();

            UpdateStatusBanner($"{active.Name} ({RoatanLocalization.DifficultyLabel(engine.Difficulty)}) is thinking...");
            float thinkTime = RoatanGameSettings.GetBotThinkDelaySeconds(moves.Count);
            yield return StartCoroutine(WaitMatchSeconds(thinkTime));

            while (offlineMatchPaused)
            {
                yield return null;
            }

            if (moves.Count > 0)
            {
                RoatanMatchEngine.LegalMove chosen = botBrain.ChooseMove(engine, active, moves, engine.Difficulty);
                RoatanMatchEngine.PlacedTile placed = engine.PlayMove(chosen);
                if (placed != null)
                {
                    bool botDominoWin = active.Hand.Count == 0;
                    bool forcesNextPass = !botDominoWin && engine.GetLegalMoves(engine.CurrentPlayer).Count == 0 && !engine.CanCurrentPlayerDraw();
                    bool botSlam = botDominoWin || (forcesNextPass && engine.Difficulty == BotDifficulty.Pro);

                    boardView.RebuildFromEngine(engine, animateLastTile: true, slammedLastTile: botSlam);
                    if (botSlam)
                    {
                        RoatanSoundFX.Instance?.PlaySlam(heavy: true);
                        boardView.PlaySlamImpact(boardView.LastPlacedTilePos, highImpact: true);
                        ShowBotEmoteBubble(active, botDominoWin ? "Game Bruk!" : "Slam it!");
                        UpdateStatusBanner($"{active.Name} SLAMMED [{placed.Domino.Side1}|{placed.Domino.Side2}]!");
                    }
                    else
                    {
                        RoatanSoundFX.Instance?.PlayPlace();
                        UpdateStatusBanner(placed.EndPlaced == BoardEnd.Center
                            ? $"{active.Name} opened with [{placed.Domino.Side1}|{placed.Domino.Side2}]"
                            : $"{active.Name} played [{placed.Domino.Side1}|{placed.Domino.Side2}]");
                    }
                }
            }
            else if (engine.CanCurrentPlayerDraw())
            {
                botBrain.RecordBlocked(active.Id, engine.LeftEndPip, engine.RightEndPip);
                DominoDto drawn = engine.DrawFromBoneyard();
                if (drawn != null)
                {
                    botBrain.ClearVoidsAfterDraw(active.Id);
                    RoatanSoundFX.Instance?.PlayDraw();
                    UpdateStatusBanner($"{active.Name} drew from the boneyard");
                }
                List<RoatanMatchEngine.LegalMove> afterDraw = engine.GetLegalMoves(active);
                if (afterDraw.Count == 0 && !engine.CanCurrentPlayerDraw())
                {
                    RecordPlayerPassedOpenEnds(active.Id);
                    engine.PassTurn();
                    RoatanSoundFX.Instance?.PlayPass();
                    ShowBotEmoteBubble(active, "Pass!");
                    UpdateStatusBanner($"{active.Name} passed (Paso!)");
                }
            }
            else
            {
                botBrain.RecordBlocked(active.Id, engine.LeftEndPip, engine.RightEndPip);
                RecordPlayerPassedOpenEnds(active.Id);
                engine.PassTurn();
                RoatanSoundFX.Instance?.PlayPass();
                ShowBotEmoteBubble(active, "Pass!");
                UpdateStatusBanner($"{active.Name} passed (Paso!)");
            }

            RefreshMatchHeader();
            RefreshOpponentSeats();
            yield return StartCoroutine(WaitMatchSeconds(0.35f));
        }
    }

    private void OnHumanHandTileClicked(DominoDto domino)
    {
        if (engine == null || offlineMatchPaused || engine.Phase == MatchPhase.CHOOSE_POSER) return;

        // Instant Manual Reclaim: tapping ANY tile in hand while Bot Auto-Playing immediately reclaims control
        if (engine.Players.Count > 0 && engine.Players[0].IsBotControlled)
        {
            ReclaimHumanControl();
            if (!waitingForHumanInput) return;
        }

        if (!waitingForHumanInput) return;

        List<RoatanMatchEngine.LegalMove> tileMoves = currentHumanMoves
            .Where(m => (m.Domino.Side1 == domino.Side1 && m.Domino.Side2 == domino.Side2) ||
                        (m.Domino.Side1 == domino.Side2 && m.Domino.Side2 == domino.Side1))
            .ToList();

        if (tileMoves.Count == 0)
        {
            if (selectedHandDomino != null)
            {
                selectedHandDomino = null;
                slamArmed = false;
                if (slamButton != null) slamButton.gameObject.SetActive(false);
                boardView?.ClearSlots();
                RebuildHumanHand();
            }
            RoatanSoundFX.Instance?.PlayPass();
            UpdateStatusBanner($"[{domino.Side1}|{domino.Side2}] doesn't match ends {engine.LeftEndPip} or {engine.RightEndPip}");
            return;
        }

        RoatanSoundFX.Instance?.PlayTap();

        bool alreadySelected = selectedHandDomino != null &&
                               selectedHandDomino.Side1 == domino.Side1 &&
                               selectedHandDomino.Side2 == domino.Side2;

        if (tileMoves.Count == 1 && (alreadySelected || RoatanGameSettings.OneTapAutoPlaySingleEnd))
        {
            ExecuteHumanMove(tileMoves[0], isSlam: slamArmed);
            return;
        }

        selectedHandDomino = domino;
        slamArmed = false;
        if (slamButton != null) slamButton.gameObject.SetActive(true);
        RebuildHumanHand();

        bool isOpeningPose = tileMoves.Count == 1 && tileMoves[0].End == BoardEnd.Center;
        if (isOpeningPose)
        {
            boardView.ClearSlots();
            UpdateStatusBanner($"Tap [{domino.Side1}|{domino.Side2}] again (or tap SLAM!) to open the round!");
            return;
        }

        bool canLeft = tileMoves.Any(m => m.End == BoardEnd.Left);
        bool canRight = tileMoves.Any(m => m.End == BoardEnd.Right);
        boardView.ShowEndSlots(canLeft, canRight, selectedIsDouble: domino.Side1 == domino.Side2);

        UpdateStatusBanner(tileMoves.Count == 1
            ? "Tap the glowing end to place (or tap SLAM!)"
            : "Tap either glowing end to place (or tap SLAM!)");
    }

    private void OnHumanTileSlamFlicked(DominoDto domino)
    {
        if (offlineMatchPaused || !waitingForHumanInput || engine == null || domino == null || engine.Phase == MatchPhase.CHOOSE_POSER) return;

        List<RoatanMatchEngine.LegalMove> tileMoves = currentHumanMoves
            .Where(m => (m.Domino.Side1 == domino.Side1 && m.Domino.Side2 == domino.Side2) ||
                        (m.Domino.Side1 == domino.Side2 && m.Domino.Side2 == domino.Side1))
            .ToList();

        if (tileMoves.Count == 0) return;

        if (tileMoves.Count == 1)
        {
            ExecuteHumanMove(tileMoves[0], isSlam: true);
            return;
        }

        // Matches both ends: arm slam and highlight glowing end beacons so user taps target end to slam immediately
        selectedHandDomino = domino;
        slamArmed = true;
        if (slamButton != null) slamButton.gameObject.SetActive(true);
        RebuildHumanHand();
        boardView.ShowEndSlots(true, true, selectedIsDouble: domino.Side1 == domino.Side2);
        UpdateStatusBanner("SLAM ARMED! Tap either glowing end to SLAM!");
    }

    private void OnSlamButtonClicked()
    {
        if (offlineMatchPaused || !waitingForHumanInput || selectedHandDomino == null || engine == null) return;

        List<RoatanMatchEngine.LegalMove> tileMoves = currentHumanMoves
            .Where(m => (m.Domino.Side1 == selectedHandDomino.Side1 && m.Domino.Side2 == selectedHandDomino.Side2) ||
                        (m.Domino.Side1 == selectedHandDomino.Side2 && m.Domino.Side2 == selectedHandDomino.Side1))
            .ToList();

        if (tileMoves.Count == 0) return;

        if (tileMoves.Count == 1 || slamArmed)
        {
            ExecuteHumanMove(tileMoves[0], isSlam: true);
        }
        else
        {
            slamArmed = true;
            RoatanSoundFX.Instance?.PlayTap();
            UpdateStatusBanner("SLAM ARMED! Tap an open end (or tap SLAM again)!");
        }
    }

    private void OnBoardEndSlotClicked(BoardEnd end)
    {
        if (offlineMatchPaused || !waitingForHumanInput || selectedHandDomino == null) return;

        RoatanMatchEngine.LegalMove chosen = currentHumanMoves.FirstOrDefault(m =>
            m.End == end &&
            ((m.Domino.Side1 == selectedHandDomino.Side1 && m.Domino.Side2 == selectedHandDomino.Side2) ||
             (m.Domino.Side1 == selectedHandDomino.Side2 && m.Domino.Side2 == selectedHandDomino.Side1)));

        if (chosen != null)
        {
            ExecuteHumanMove(chosen, isSlam: slamArmed);
        }
    }

    private void OnOfflineEmptyFeltTapped()
    {
        if (!waitingForHumanInput || engine == null) return;
        if (selectedHandDomino == null) return;

        selectedHandDomino = null;
        slamArmed = false;
        if (slamButton != null) slamButton.gameObject.SetActive(false);
        boardView?.ClearSlots();
        RebuildHumanHand();

        if (currentHumanMoves.Count > 0)
        {
            UpdateStatusBanner(RoatanGameSettings.OneTapAutoPlaySingleEnd
                ? $"Your turn! Tap a domino ({currentHumanMoves.Count} playable • One-Tap ON)"
                : $"Your turn! Tap a glowing domino ({currentHumanMoves.Count} playable)");
        }
    }

    private void ExecuteHumanMove(RoatanMatchEngine.LegalMove move, bool isSlam = false)
    {
        StopHumanTurnTimer();
        waitingForHumanInput = false;
        selectedHandDomino = null;
        slamArmed = false;
        currentHumanMoves.Clear();
        boardView.ClearSlots();
        actionButton.gameObject.SetActive(false);
        if (slamButton != null) slamButton.gameObject.SetActive(false);

        // Manual move resets consecutiveAutoPlays = 0
        engine.RecordManualAction(0);
        RefreshHumanTakeoverIndicators();

        RoatanMatchEngine.PlacedTile placed = engine.PlayMove(move);
        if (placed != null)
        {
            bool isDominoWin = engine.Players[0].Hand.Count == 0;
            bool forcesNextPass = !isDominoWin && engine.GetLegalMoves(engine.CurrentPlayer).Count == 0 && !engine.CanCurrentPlayerDraw();
            bool highImpact = isDominoWin || forcesNextPass;

            boardView.RebuildFromEngine(engine, animateLastTile: true, slammedLastTile: isSlam);
            if (isSlam)
            {
                RoatanSoundFX.Instance?.PlaySlam(heavy: highImpact);
                boardView.PlaySlamImpact(boardView.LastPlacedTilePos, highImpact);
                UpdateStatusBanner(isDominoWin
                    ? $"DOMINO SLAM!! [{placed.Domino.Side1}|{placed.Domino.Side2}]"
                    : (forcesNextPass
                        ? $"HEAVY SLAM [{placed.Domino.Side1}|{placed.Domino.Side2}] — {engine.CurrentPlayer.Name} forced to PASS!"
                        : $"SLAMMED [{placed.Domino.Side1}|{placed.Domino.Side2}]!"));
            }
            else
            {
                RoatanSoundFX.Instance?.PlayPlace();
                UpdateStatusBanner(placed.EndPlaced == BoardEnd.Center
                    ? $"You opened with [{placed.Domino.Side1}|{placed.Domino.Side2}]"
                    : $"You played [{placed.Domino.Side1}|{placed.Domino.Side2}]");
            }
        }

        RebuildHumanHand();
        RefreshMatchHeader();
        RefreshOpponentSeats();

        turnRoutine = StartCoroutine(DriveTurnsCoroutine());
    }

    private void OnActionButtonClicked()
    {
        if (offlineMatchPaused || !waitingForHumanInput || engine == null) return;

        RoatanMatchEngine.MatchPlayer human = engine.CurrentPlayer;
        if (human.IsBot) return;

        if (engine.CanCurrentPlayerDraw())
        {
            engine.RecordManualAction(human.Id);
            RefreshHumanTakeoverIndicators();
            botBrain.RecordBlocked(human.Id, engine.LeftEndPip, engine.RightEndPip);
            DominoDto drawn = engine.DrawFromBoneyard();
            if (drawn != null)
            {
                botBrain.ClearVoidsAfterDraw(human.Id);
                RoatanSoundFX.Instance?.PlayDraw();
                UpdateStatusBanner($"Drew [{drawn.Side1}|{drawn.Side2}] from boneyard");
            }

            currentHumanMoves = engine.GetLegalMoves(human);
            RebuildHumanHand();
            RefreshMatchHeader();

            if (currentHumanMoves.Count > 0)
            {
                actionButton.gameObject.SetActive(false);
                UpdateStatusBanner($"Nice draw! Tap [{drawn.Side1}|{drawn.Side2}] to play!");
                StartHumanTurnTimer(isAutoPass: false);
            }
            else if (engine.CanCurrentPlayerDraw())
            {
                actionButtonLabel.text = RoatanLocalization.Tf("draw_tile", engine.BoneyardCount);
                StartHumanTurnTimer(isAutoPass: false);
            }
            else
            {
                int autoSkipSec = RoatanGameSettings.AutoSkipSeconds;
                actionButton.GetComponent<Image>().color = RoatanVisualAssets.SunsetCoral;
                actionButtonLabel.text = autoSkipSec <= 0 ? "Auto-Pass..." : $"Pass ({autoSkipSec}s)";
                UpdateStatusBanner(autoSkipSec <= 0
                    ? "Boneyard empty — Instant Auto-Pass"
                    : $"Boneyard empty — tap Pass or wait {autoSkipSec}s for Auto-Pass");
                StartHumanTurnTimer(isAutoPass: true);
            }
        }
        else
        {
            StopHumanTurnTimer();
            botBrain.RecordBlocked(human.Id, engine.LeftEndPip, engine.RightEndPip);
            RecordPlayerPassedOpenEnds(human.Id);
            waitingForHumanInput = false;
            actionButton.gameObject.SetActive(false);
            engine.PassTurn();
            RoatanSoundFX.Instance?.PlayPass();
            UpdateStatusBanner("You passed (Paso!)");
            turnRoutine = StartCoroutine(DriveTurnsCoroutine());
        }
    }

    private void FinishCurrentRound()
    {
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopHumanTurnTimer();
        waitingForHumanInput = false;
        slamArmed = false;
        actionButton.gameObject.SetActive(false);
        if (slamButton != null) slamButton.gameObject.SetActive(false);
        boardView.ClearSlots();

        turnRoutine = StartCoroutine(FinishCurrentRoundCoroutine());
    }

    private IEnumerator FinishCurrentRoundCoroutine()
    {
        RoatanMatchEngine.RoundResult result = engine.CompleteRound();

        // 1. Blocked-Board Pip Reveal Overlay (flips all remaining hands, counts pips, holds 3.5s)
        if (result.WasBlocked && pipRevealOverlay != null)
        {
            yield return StartCoroutine(pipRevealOverlay.ShowRevealCoroutine(engine, result));
        }

        // 2. Major state event celebratory banners + audio stings
        if (result.BreakTriggered)
        {
            RoatanSoundFX.Instance?.PlayBreakSting();
            boardView?.TriggerBoardShake(18f, 0.35f);
            string keyBreakNote = result.IsKeyWin ? " (by Key / Capicú!)" : "";
            tableTalkUI?.ShowCelebrationBanner(
                "GAME BRUK! (BREAK)",
                $"{result.Winner?.Name} broke the streak{keyBreakNote}! Scores reset to 0 — [6|6] poses next",
                new Color(0.56f, 0.16f, 0.14f, 0.96f),
                2.2f);
            yield return new WaitForSeconds(1.8f);
        }
        else if (result.MatchOver && engine.MatchFormat == MatchFormat.SIX_LOV && result.IsKeyWin)
        {
            RoatanSoundFX.Instance?.PlayKeySting();
            boardView?.TriggerBoardShake(22f, 0.42f);
            tableTalkUI?.ShowCelebrationBanner(
                "SIX-LOV BY KEY! (CAPICÚ!)",
                $"{result.Winner?.Name} sealed the 6–0 sweep with a Key (+2 wins)!",
                new Color(0.58f, 0.38f, 0.06f, 0.96f),
                2.8f);
            yield return new WaitForSeconds(2.0f);
        }
        else if (result.IsKeyWin)
        {
            RoatanSoundFX.Instance?.PlayKeySting();
            boardView?.TriggerBoardShake(18f, 0.36f);
            tableTalkUI?.ShowCelebrationBanner(
                "KEY! / CAPICÚ! (+2 WINS)",
                $"{result.Winner?.Name} exhausted both open suits on the final tile!",
                new Color(0.58f, 0.38f, 0.06f, 0.96f),
                2.6f);
            yield return new WaitForSeconds(1.9f);
        }
        else if (result.MatchOver && engine.MatchFormat == MatchFormat.SIX_LOV)
        {
            RoatanSoundFX.Instance?.PlaySixLovSting();
            tableTalkUI?.ShowCelebrationBanner(
                "SIX-LOV! (6–0)",
                "Clean sweep — Six consecutive hand wins!",
                new Color(0.08f, 0.44f, 0.30f, 0.96f),
                2.6f);
            yield return new WaitForSeconds(1.8f);
        }
        else if (result.MatchOver && engine.MatchFormat == MatchFormat.CUT_THROAT && result.CutThroatedPlayers.Count > 0)
        {
            RoatanSoundFX.Instance?.PlayCutThroatSting();
            string victims = string.Join(", ", result.CutThroatedPlayers.Select(p => p.Name));
            tableTalkUI?.ShowCelebrationBanner(
                "CUT-THROAT!",
                $"{result.MatchWinner?.Name} hit 6 wins • Cut-Throated at 0: {victims}",
                new Color(0.54f, 0.12f, 0.18f, 0.96f),
                2.6f);
            yield return new WaitForSeconds(1.8f);
        }

        // 3. Show Round Won / Round Summary modal FIRST; "Call Your Padna!" (CHOOSE_POSER)
        // triggers in BeginRoundWithShuffleCoroutine immediately AFTER next-round tiles are dealt.
        ShowRoundSummaryCard(result);
    }

    private void ShowRoundSummaryCard(RoatanMatchEngine.RoundResult result)
    {
        RoatanMatchEngine.MatchPlayer champion = null;
        bool hasChampion = !result.IsDraw && engine.HasMatchChampion(out champion);

        bool humanWonRound = !result.IsDraw && result.Winner != null &&
                             (result.Winner.Id == 0 || (engine.IsTeam2v2 && result.WinningTeamId == engine.Players[0].TeamId));
        bool humanWonMatch = hasChampion && champion != null &&
                             (champion.Id == 0 || (engine.IsTeam2v2 && result.MatchWinningTeamId == engine.Players[0].TeamId));

        if (!result.IsDraw && result.Winner != null && result.Winner.Id == 0)
        {
            RoatanSoundFX.Instance?.PlayWin();
        }
        else if (!result.BreakTriggered)
        {
            RoatanSoundFX.Instance?.PlayPass();
        }

        if (hasChampion)
        {
            int games = PlayerPrefs.GetInt(PrefGamesKey, 0) + 1;
            int wins = PlayerPrefs.GetInt(PrefWinsKey, 0) + (champion.Id == 0 ? 1 : 0);
            PlayerPrefs.SetInt(PrefGamesKey, games);
            PlayerPrefs.SetInt(PrefWinsKey, wins);
            PlayerPrefs.Save();
        }

        RefreshOpponentSeats();

        string reason = result.WasBlocked ? RoatanLocalization.T("blocked_reason") : RoatanLocalization.T("domino_reason");
        if (result.IsDraw)
        {
            summaryTitleLabel.text = $"ROUND {engine.RoundNumber} — DRAW!";
        }
        else if (result.BreakTriggered)
        {
            summaryTitleLabel.text = "GAME BRUK! (BREAK)";
        }
        else if (hasChampion && result.IsKeyWin && engine.MatchFormat == MatchFormat.SIX_LOV)
        {
            summaryTitleLabel.text = "SIX-LOV BY KEY! (CAPICÚ!)";
        }
        else if (result.IsKeyWin && !hasChampion)
        {
            summaryTitleLabel.text = "KEY! / CAPICÚ! (+2 WINS)";
        }
        else
        {
            summaryTitleLabel.text = hasChampion
                ? (humanWonMatch ? "MATCH VICTORY!" : $"{champion.Name.ToUpperInvariant()} WINS MATCH")
                : (humanWonRound ? $"YOU WON ROUND {engine.RoundNumber}!" : $"ROUND {engine.RoundNumber} OVER");
        }

        // Dynamic modal framing accents (gold for victories/keys, warm coral-gold for breaks, island gold for standard round end)
        Color accentBorder = result.BreakTriggered
            ? RoatanVisualAssets.SunsetCoral
            : ((humanWonMatch || humanWonRound || result.IsKeyWin) ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.IslandGold);
        if (summaryCardOutline != null) summaryCardOutline.color = accentBorder;
        if (summaryTrophyRing != null) summaryTrophyRing.color = accentBorder;
        if (summaryTrophyIcon != null)
        {
            summaryTrophyIcon.color = result.BreakTriggered
                ? RoatanVisualAssets.IslandGold
                : ((humanWonMatch || humanWonRound || result.IsKeyWin) ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.IvoryTile);
        }
        if (summaryTrophyDiscBg != null)
        {
            summaryTrophyDiscBg.color = result.BreakTriggered
                ? new Color(0.36f, 0.13f, 0.14f, 1f)
                : ((humanWonMatch || humanWonRound) ? new Color(0.07f, 0.32f, 0.28f, 1f) : new Color(0.06f, 0.22f, 0.30f, 1f));
        }
        if (summaryTitleLabel != null)
        {
            summaryTitleLabel.color = result.BreakTriggered
                ? new Color(1f, 0.80f, 0.48f, 1f)
                : ((humanWonMatch || humanWonRound || result.IsKeyWin) ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.IvoryTile);
        }

        string reasonSummary;
        bool hasSecondaryNote = false;
        if (result.IsDraw)
        {
            string samePoserName = (result.NextPoserIndex >= 0 && result.NextPoserIndex < engine.Players.Count)
                ? engine.Players[result.NextPoserIndex].Name
                : "Poser";
            reasonSummary = $"{reason}  •  0 pts (Tie)  •  {samePoserName} poses next";
        }
        else if (result.BreakTriggered)
        {
            reasonSummary = $"{reason}  •  {result.Winner.Name} broke the streak! Scores reset to 0 ([6|6] poses next)";
            hasSecondaryNote = true;
        }
        else
        {
            reasonSummary = result.IsKeyWin
                ? $"Won by KEY / CAPICÚ (+{result.PointsAwarded})  •  {result.Winner.Name}"
                : $"{reason}  •  +{result.PointsAwarded} hand win to {result.Winner.Name}";
            if (result.CutThroatedPlayers != null && result.CutThroatedPlayers.Count > 0)
            {
                string victims = string.Join(", ", result.CutThroatedPlayers.Select(p => p.Name));
                reasonSummary += $"\n<color=#F7C948>Cut-Throated at 0: {victims}</color>";
                hasSecondaryNote = true;
            }
        }

        if (summaryReasonLabel != null)
        {
            summaryReasonLabel.text = reasonSummary;
        }
        if (summaryReasonPillLayout != null)
        {
            summaryReasonPillLayout.preferredHeight = hasSecondaryNote ? 92f : 68f;
        }
        if (summaryReasonPillBg != null)
        {
            summaryReasonPillBg.color = result.BreakTriggered
                ? new Color(0.28f, 0.12f, 0.14f, 0.96f)
                : new Color(0.05f, 0.22f, 0.30f, 0.96f);
        }
        if (summaryReasonPillOutline != null)
        {
            summaryReasonPillOutline.color = result.BreakTriggered
                ? new Color(0.95f, 0.50f, 0.38f, 0.70f)
                : new Color(0.22f, 0.64f, 0.72f, 0.58f);
        }

        if (summaryStandingsHeaderLabel != null)
        {
            summaryStandingsHeaderLabel.text = engine.IsTeam2v2 ? "TEAM STANDINGS (2v2)" : "PLAYER STANDINGS";
        }

        // Rebuild structured high-contrast standing rows
        foreach (GameObject oldRow in spawnedSummaryRows)
        {
            if (oldRow != null) Destroy(oldRow);
        }
        spawnedSummaryRows.Clear();

        if (summaryStandingsContainer != null && result.Standings != null)
        {
            foreach (RoatanMatchEngine.MatchPlayer p in result.Standings)
            {
                bool isRoundWinner = !result.IsDraw && result.Winner != null && p.Id == result.Winner.Id;
                bool isWinningRow = isRoundWinner ||
                                    (!result.IsDraw && engine.IsTeam2v2 && result.WinningTeamId >= 0 && p.TeamId == result.WinningTeamId);
                bool isPartner = engine.IsTeam2v2 && p.Id != 0 && p.TeamId == engine.Players[0].TeamId;
                spawnedSummaryRows.Add(CreateSummaryStandingRow(summaryStandingsContainer, p, isWinningRow, isPartner));
            }
        }

        // Post-Hand UI Options:
        // - Break (Game Bruk): NO "Next Round" -> show Rematch, New Match, Leave
        // - Match Champion: show Play Again, New Match, Leave
        // - Normal non-Break hand end: show Next Round and Leave ONLY
        bool showRematchLayout = result.BreakTriggered || hasChampion;

        summaryNextBtn.onClick.RemoveAllListeners();
        if (showRematchLayout)
        {
            summaryNextBtnLabel.text = hasChampion ? "Play Again" : "Rematch";
            summaryNextBtn.GetComponent<Image>().color = RoatanVisualAssets.VibrantGreen;
            if (summaryNextBtnOutline != null) summaryNextBtnOutline.color = new Color(0.95f, 0.78f, 0.28f, 0.85f);
            summaryNextBtn.onClick.AddListener(() =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                BeginRematchAfterBreak();
            });
            if (summaryNewMatchBtn != null)
            {
                summaryNewMatchBtn.gameObject.SetActive(true);
            }
        }
        else
        {
            summaryNextBtnLabel.text = RoatanLocalization.Tf("next_round", engine.RoundNumber + 1);
            summaryNextBtn.GetComponent<Image>().color = RoatanVisualAssets.VibrantGreen;
            if (summaryNextBtnOutline != null) summaryNextBtnOutline.color = new Color(0.55f, 0.94f, 0.68f, 0.78f);
            summaryNextBtn.onClick.AddListener(() =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                BeginRound();
            });
            if (summaryNewMatchBtn != null)
            {
                summaryNewMatchBtn.gameObject.SetActive(false);
            }
        }

        if (summaryMenuBtnLabel != null)
        {
            summaryMenuBtnLabel.text = "Leave";
        }

        roundSummaryOverlay.transform.SetAsLastSibling();
        roundSummaryOverlay.SetActive(true);
        if (summaryCardRect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(summaryCardRect);
        }
    }

    private GameObject CreateSummaryStandingRow(Transform parent, RoatanMatchEngine.MatchPlayer player, bool isWinningRow, bool isPartner)
    {
        GameObject rowObj = CreateCard(
            parent,
            $"StandingRow_{player.Id}",
            isWinningRow ? new Color(0.07f, 0.30f, 0.25f, 0.98f) : new Color(0.055f, 0.165f, 0.245f, 0.96f),
            Vector2.zero,
            new Vector2(780f, 88f));
        LayoutElement rowLe = rowObj.AddComponent<LayoutElement>();
        rowLe.preferredHeight = 88f;
        rowLe.minHeight = 88f;

        Image rowOutline = CreateOutline(
            rowObj.transform,
            isWinningRow ? RoatanVisualAssets.BrightGold : new Color(0.24f, 0.46f, 0.56f, 0.50f));
        rowOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        // Left Trophy (winner) or User icon
        GameObject iconObj = new GameObject("RowIcon");
        iconObj.transform.SetParent(rowObj.transform, false);
        RectTransform iconRect = iconObj.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0f, 0.5f);
        iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = new Vector2(40f, 0f);
        iconRect.sizeDelta = isWinningRow ? new Vector2(34f, 34f) : new Vector2(28f, 28f);
        Image iconImg = iconObj.AddComponent<Image>();
        iconImg.sprite = isWinningRow ? RoatanVisualAssets.IconTrophySprite : RoatanVisualAssets.IconUserSprite;
        iconImg.preserveAspect = true;
        iconImg.color = isWinningRow ? RoatanVisualAssets.BrightGold : new Color(0.56f, 0.72f, 0.78f, 0.82f);
        iconImg.raycastTarget = false;

        // Player Name (bold)
        string displayName = isPartner ? $"{player.Name} (Padna)" : player.Name;
        TMP_Text nameLbl = CreateText(
            rowObj.transform,
            "PlayerName",
            displayName,
            27,
            FontStyles.Bold,
            isWinningRow ? RoatanVisualAssets.BrightGold : Color.white,
            Vector2.zero,
            Vector2.zero);
        RectTransform nameRect = nameLbl.GetComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.5f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        nameRect.offsetMin = new Vector2(74f, 0f);
        nameRect.offsetMax = new Vector2(-214f, -8f);
        nameLbl.alignment = TextAlignmentOptions.MidlineLeft;
        nameLbl.enableWordWrapping = false;
        nameLbl.enableAutoSizing = true;
        nameLbl.fontSizeMin = 20;
        nameLbl.fontSizeMax = 27;
        nameLbl.raycastTarget = false;

        // Pip / Tile Breakdown
        int pips = player.HandPipSum();
        int tiles = player.Hand.Count;
        string tileWord = tiles == 1 ? "tile" : "tiles";
        string detailText = tiles == 0 ? "Domino!  •  0 pips" : $"Hand: {pips} pips ({tiles} {tileWord})";
        TMP_Text detailLbl = CreateText(
            rowObj.transform,
            "HandDetail",
            detailText,
            21,
            FontStyles.Normal,
            isWinningRow ? new Color(0.88f, 0.97f, 0.93f) : new Color(0.76f, 0.89f, 0.94f),
            Vector2.zero,
            Vector2.zero);
        RectTransform detailRect = detailLbl.GetComponent<RectTransform>();
        detailRect.anchorMin = new Vector2(0f, 0f);
        detailRect.anchorMax = new Vector2(1f, 0.5f);
        detailRect.offsetMin = new Vector2(74f, 8f);
        detailRect.offsetMax = new Vector2(-214f, 0f);
        detailLbl.alignment = TextAlignmentOptions.MidlineLeft;
        detailLbl.enableWordWrapping = false;
        detailLbl.enableAutoSizing = true;
        detailLbl.fontSizeMin = 17;
        detailLbl.fontSizeMax = 21;
        detailLbl.raycastTarget = false;

        // Right Wins: X/Y Pill Badge
        GameObject winsBadge = CreateCard(
            rowObj.transform,
            "WinsBadge",
            isWinningRow ? new Color(0.10f, 0.42f, 0.30f, 1f) : RoatanVisualAssets.DeepNavyField,
            Vector2.zero,
            new Vector2(184f, 52f));
        RectTransform wbRect = winsBadge.GetComponent<RectTransform>();
        wbRect.anchorMin = new Vector2(1f, 0.5f);
        wbRect.anchorMax = new Vector2(1f, 0.5f);
        wbRect.pivot = new Vector2(1f, 0.5f);
        wbRect.anchoredPosition = new Vector2(-16f, 0f);
        winsBadge.GetComponent<Image>().raycastTarget = false;
        CreateOutline(winsBadge.transform, isWinningRow ? RoatanVisualAssets.IslandGold : new Color(0.28f, 0.48f, 0.58f, 0.58f));

        TMP_Text winsLbl = CreateText(
            winsBadge.transform,
            "WinsText",
            $"Wins: {player.MatchScore}/{engine.TargetMatchScore}",
            23,
            FontStyles.Bold,
            isWinningRow ? RoatanVisualAssets.BrightGold : Color.white,
            Vector2.zero,
            new Vector2(168f, 44f));
        winsLbl.enableWordWrapping = false;
        winsLbl.raycastTarget = false;

        return rowObj;
    }

    // ==================== RESILIENCE TIMERS & BOT TAKEOVER ====================

    private void StartHumanTurnTimer(bool isAutoPass)
    {
        StopHumanTurnTimer();
        humanTurnIsAutoPass = isAutoPass;

        if (!isAutoPass && RoatanGameSettings.TurnTimerSeconds <= 0)
        {
            if (humanTimerBadgeObj != null) humanTimerBadgeObj.SetActive(false);
            return;
        }

        humanTimerRoutine = StartCoroutine(HumanTurnTimerCoroutine(isAutoPass));
    }

    private void StopHumanTurnTimer()
    {
        if (humanTimerRoutine != null)
        {
            StopCoroutine(humanTimerRoutine);
            humanTimerRoutine = null;
        }
        if (humanTimerBadgeObj != null)
        {
            humanTimerBadgeObj.SetActive(false);
        }
    }

    private IEnumerator HumanTurnTimerCoroutine(bool isAutoPass)
    {
        float remaining = isAutoPass
            ? RoatanGameSettings.AutoSkipSeconds
            : RoatanGameSettings.TurnTimerSeconds;

        if (isAutoPass && remaining <= 0f)
        {
            if (humanTimerBadgeObj != null) humanTimerBadgeObj.SetActive(false);
            yield return StartCoroutine(WaitMatchSeconds(0.28f));
        }
        else
        {
            if (humanTimerBadgeObj != null) humanTimerBadgeObj.SetActive(true);
        }

        while (remaining > 0f && waitingForHumanInput && engine != null && !engine.CurrentPlayer.IsBot && !engine.CurrentPlayer.IsBotControlled)
        {
            if (offlineMatchPaused)
            {
                yield return null;
                continue;
            }

            int displaySec = Mathf.CeilToInt(remaining);
            if (isAutoPass)
            {
                if (actionButtonLabel != null) actionButtonLabel.text = $"Pass ({displaySec}s)";
                if (humanTimerLabel != null) humanTimerLabel.text = $"{displaySec}s";
                if (humanTimerBadgeBg != null) humanTimerBadgeBg.color = RoatanVisualAssets.SunsetCoral;
                if (humanTimerBadgeOutline != null) humanTimerBadgeOutline.color = new Color(1f, 0.80f, 0.74f, 0.90f);
            }
            else
            {
                if (humanTimerLabel != null) humanTimerLabel.text = $"{displaySec}s";
                bool isCritical = displaySec <= 2;
                bool isUrgent = displaySec <= 4;
                if (humanTimerBadgeBg != null)
                {
                    humanTimerBadgeBg.color = isCritical
                        ? RoatanVisualAssets.SunsetCoral
                        : (isUrgent ? RoatanVisualAssets.AmberHighlight : new Color(0.08f, 0.34f, 0.38f, 0.96f));
                }
                if (humanTimerBadgeOutline != null)
                {
                    humanTimerBadgeOutline.color = isCritical
                        ? new Color(1f, 0.80f, 0.74f, 0.90f)
                        : (isUrgent ? new Color(1f, 0.90f, 0.45f, 0.90f) : new Color(0.42f, 0.82f, 0.86f, 0.55f));
                }
            }

            remaining -= Time.deltaTime;
            yield return null;
        }

        while (offlineMatchPaused && waitingForHumanInput && engine != null && !engine.CurrentPlayer.IsBot && !engine.CurrentPlayer.IsBotControlled)
        {
            yield return null;
        }

        if (!waitingForHumanInput || engine == null || engine.CurrentPlayer.IsBot || engine.CurrentPlayer.IsBotControlled)
        {
            if (humanTimerBadgeObj != null) humanTimerBadgeObj.SetActive(false);
            humanTimerRoutine = null;
            yield break;
        }

        // Timer expired (0s)
        waitingForHumanInput = false;
        selectedHandDomino = null;
        slamArmed = false;
        currentHumanMoves.Clear();
        boardView.ClearSlots();
        actionButton.gameObject.SetActive(false);
        if (slamButton != null) slamButton.gameObject.SetActive(false);
        if (humanTimerBadgeObj != null) humanTimerBadgeObj.SetActive(false);
        humanTimerRoutine = null;

        if (isAutoPass)
        {
            // 5s Auto-Pass: MUST NOT increment AFK counter
            botBrain.RecordBlocked(0, engine.LeftEndPip, engine.RightEndPip);
            RecordPlayerPassedOpenEnds(0);
            engine.ExecuteAutoPassNoPenalty();
            RoatanSoundFX.Instance?.PlayPass();
            UpdateStatusBanner("Auto-passed (0s) — no AFK strike");
        }
        else
        {
            // 10s Turn Timeout: Auto-draw (if needed) + play via RoatanBotBrain + increment AFK counter (+1)
            RoatanMatchEngine.MatchPlayer human = engine.Players[0];
            engine.ExecuteTimeoutAutoPlay(
                botBrain,
                out RoatanMatchEngine.PlacedTile autoPlaced,
                out List<DominoDto> autoDrawn,
                out bool autoPassed,
                out bool triggeredBotTakeover);

            if (autoPlaced != null)
            {
                boardView.RebuildFromEngine(engine, animateLastTile: true);
                RoatanSoundFX.Instance?.PlayPlace();
                string drawNote = autoDrawn.Count > 0 ? $" (drew {autoDrawn.Count})" : "";
                UpdateStatusBanner(triggeredBotTakeover
                    ? $"3 AFK Timeouts — Bot Auto-Playing! Tap any tile or Resume Control."
                    : $"Time's up! Auto-played [{autoPlaced.Domino.Side1}|{autoPlaced.Domino.Side2}]{drawNote} (AFK {human.ConsecutiveAutoPlays}/{RoatanMatchEngine.BotTakeoverStrikeLimit})");
            }
            else if (autoPassed)
            {
                RecordPlayerPassedOpenEnds(0);
                RoatanSoundFX.Instance?.PlayPass();
                UpdateStatusBanner(triggeredBotTakeover
                    ? "3 AFK Timeouts — Bot Auto-Playing! Tap any tile or Resume Control."
                    : $"Time's up! Auto-passed after drawing (AFK {human.ConsecutiveAutoPlays}/{RoatanMatchEngine.BotTakeoverStrikeLimit})");
            }
        }

        RefreshHumanTakeoverIndicators();
        RebuildHumanHand();
        RefreshMatchHeader();
        RefreshOpponentSeats();
        turnRoutine = StartCoroutine(DriveTurnsCoroutine());
    }

    private void ReclaimHumanControl()
    {
        if (offlineMatchPaused || engine == null || engine.Players.Count == 0) return;
        if (!engine.Players[0].IsBotControlled) return;

        engine.ReclaimManualControl(0);
        RoatanSoundFX.Instance?.PlayTap();
        RefreshHumanTakeoverIndicators();
        RebuildHumanHand();
        UpdateStatusBanner("Control resumed! You're back in full manual control.");
    }

    private void RefreshHumanTakeoverIndicators()
    {
        bool botActive = engine != null && engine.Players.Count > 0 && engine.Players[0].IsBotControlled;
        if (humanBotIndicatorObj != null)
        {
            humanBotIndicatorObj.SetActive(botActive);
        }
        if (resumeControlBtn != null)
        {
            resumeControlBtn.gameObject.SetActive(botActive);
        }
    }

    private void ShowBotEmoteBubble(RoatanMatchEngine.MatchPlayer bot, string phrase)
    {
        if (tableTalkUI == null || engine == null || bot == null) return;
        bool isPartner = engine.IsTeam2v2 && engine.Players.Count > 0 && bot.TeamId == engine.Players[0].TeamId;
        if (RoatanGameSettings.MuteOpponentTableTalk && !isPartner) return;
        List<RoatanMatchEngine.MatchPlayer> bots = engine.Players.Where(p => p.IsBot).ToList();
        int idx = bots.FindIndex(b => b.Id == bot.Id);
        if (idx < 0) return;

        int[] seatMap = bots.Count == 1 ? new[] { 0 }
                      : bots.Count == 2 ? new[] { 1, 2 }
                      : new[] { 1, 0, 2 };
        int seatSlot = idx < seatMap.Length ? seatMap[idx] : 0;

        Vector2 bubblePos = seatSlot == 0 ? new Vector2(0f, 560f)
                          : seatSlot == 1 ? new Vector2(-280f, 445f)
                          : new Vector2(280f, 445f);

        tableTalkUI.ShowSpeechBubble(seatSlot, bot.Name, phrase, bubblePos);
    }

    private void RecordPlayerPassedOpenEnds(int playerId)
    {
        if (engine == null || !engine.HasBoardStarted) return;

        if (!playerPassedPips.TryGetValue(playerId, out HashSet<int> set))
        {
            set = new HashSet<int>();
            playerPassedPips[playerId] = set;
        }

        if (engine.LeftEndPip >= 0 && engine.LeftEndPip <= 6) set.Add(engine.LeftEndPip);
        if (engine.RightEndPip >= 0 && engine.RightEndPip <= 6) set.Add(engine.RightEndPip);

        if (playerId == 0)
        {
            RefreshHumanPassedPips();
        }
        else
        {
            RefreshOpponentSeats();
        }
    }

    private void RefreshHumanPassedPips()
    {
        foreach (GameObject go in humanPassedPipObjs) Destroy(go);
        humanPassedPipObjs.Clear();

        if (humanPassedPipsRow == null) return;
        if (!playerPassedPips.TryGetValue(0, out HashSet<int> passed) || passed.Count == 0)
        {
            humanPassedPipsRow.gameObject.SetActive(false);
            return;
        }

        humanPassedPipsRow.gameObject.SetActive(true);
        foreach (int pip in passed.OrderBy(p => p))
        {
            humanPassedPipObjs.Add(CreateMutedPipIcon(humanPassedPipsRow, pip));
        }
    }

    private GameObject CreateMutedPipIcon(Transform parent, int pip)
    {
        GameObject chip = new GameObject($"PassedPip_{pip}");
        chip.transform.SetParent(parent, false);
        RectTransform rect = chip.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(26f, 26f);
        LayoutElement le = chip.AddComponent<LayoutElement>();
        le.preferredWidth = 26f;
        le.preferredHeight = 26f;

        Image bg = chip.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.RoundedCardSprite;
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.11f, 0.21f, 0.26f, 0.86f);
        bg.raycastTarget = false;

        // Draw authentic muted mini pip dots (0 = hollow subtle dash, 1..6 = classic domino dot layout)
        Vector2[] dots = GetMiniPipDotOffsets(pip);
        if (dots.Length == 0)
        {
            TMP_Text zeroLbl = CreateText(chip.transform, "Zero", "0", 14, FontStyles.Bold, new Color(0.60f, 0.72f, 0.76f, 0.80f), Vector2.zero, new Vector2(22f, 22f));
            zeroLbl.raycastTarget = false;
        }
        else
        {
            Color dotColor = new Color(0.68f, 0.79f, 0.83f, 0.85f);
            for (int i = 0; i < dots.Length; i++)
            {
                GameObject dot = new GameObject("Dot");
                dot.transform.SetParent(chip.transform, false);
                RectTransform dr = dot.AddComponent<RectTransform>();
                dr.sizeDelta = new Vector2(5f, 5f);
                dr.anchoredPosition = dots[i];
                Image di = dot.AddComponent<Image>();
                di.sprite = RoatanVisualAssets.CircleSprite;
                di.color = dotColor;
                di.raycastTarget = false;
            }
        }

        return chip;
    }

    private static Vector2[] GetMiniPipDotOffsets(int pip)
    {
        const float o = 6.2f;
        switch (pip)
        {
            case 1: return new[] { Vector2.zero };
            case 2: return new[] { new Vector2(-o, o), new Vector2(o, -o) };
            case 3: return new[] { new Vector2(-o, o), Vector2.zero, new Vector2(o, -o) };
            case 4: return new[] { new Vector2(-o, o), new Vector2(o, o), new Vector2(-o, -o), new Vector2(o, -o) };
            case 5: return new[] { new Vector2(-o, o), new Vector2(o, o), Vector2.zero, new Vector2(-o, -o), new Vector2(o, -o) };
            case 6: return new[] { new Vector2(-o, o), new Vector2(o, o), new Vector2(-o, 0f), new Vector2(o, 0f), new Vector2(-o, -o), new Vector2(o, -o) };
            default: return new Vector2[0];
        }
    }

    private void StopMatchRoutine()
    {
        StopHumanTurnTimer();
        boardView?.CancelShuffle();
        RoatanSoundFX.Instance?.StopShuffleAndMix();
        if (turnRoutine != null)
        {
            StopCoroutine(turnRoutine);
            turnRoutine = null;
        }
    }

    // ==================== UI REFRESH HELPERS ====================

    private void RefreshStaticLabels()
    {
        if (subtitleLabel != null) subtitleLabel.text = RoatanLocalization.T("subtitle");
        if (subtitleShadowLabel != null) subtitleShadowLabel.text = RoatanLocalization.T("subtitle");
        if (topLangPillLabel != null) topLangPillLabel.text = $"{RoatanLocalization.CodeFor(RoatanLocalization.CurrentLanguage)} v";
        if (modeHeadingLabel != null) modeHeadingLabel.text = "TABLE STYLE";
        if (cerradoTitleLabel != null) cerradoTitleLabel.text = "Roatan Blocked";
        if (cerradoDescLabel != null) cerradoDescLabel.text = "No drawing • Pure strategy";
        if (drawTitleLabel != null) drawTitleLabel.text = "Classic Draw";
        if (drawDescLabel != null) drawDescLabel.text = "Draw from boneyard";
        if (diffHeadingLabel != null) diffHeadingLabel.text = RoatanLocalization.T("bot_difficulty");
        if (playNowBtnLabel != null) playNowBtnLabel.text = "PLAY OFFLINE";
        if (howToPlayBtnLabel != null) howToPlayBtnLabel.text = RoatanLocalization.T("how_to_play");
        if (onlineModeBtnLabel != null) onlineModeBtnLabel.text = "PLAY ONLINE";
        if (matchBackBtnLabel != null) matchBackBtnLabel.text = RoatanLocalization.T("menu_back");
        if (matchFitBtnLabel != null) matchFitBtnLabel.text = RoatanLocalization.T("settings");
        if (summaryMenuBtnLabel != null) summaryMenuBtnLabel.text = "Leave";
        if (rulesGotItLabel != null) rulesGotItLabel.text = RoatanLocalization.T("got_it");

        foreach (KeyValuePair<BotDifficulty, TMP_Text> kv in diffBtnLabels)
        {
            kv.Value.text = RoatanLocalization.DifficultyLabel(kv.Key);
        }
    }

    private void RefreshHomeSelections()
    {
        if (topLangPillLabel != null)
        {
            topLangPillLabel.text = $"{RoatanLocalization.CodeFor(RoatanLocalization.CurrentLanguage)} v";
        }

        foreach (KeyValuePair<RoatanGameMode, Image> kv in modeCardImages)
        {
            bool active = kv.Key == selectedMode;
            kv.Value.color = active ? new Color(0.08f, 0.42f, 0.44f, 1f) : new Color(0.08f, 0.16f, 0.24f, 0.94f);
            if (modeCardOutlines.TryGetValue(kv.Key, out Image outline) && outline != null)
            {
                outline.color = active ? RoatanVisualAssets.BrightGold : new Color(0.32f, 0.44f, 0.56f, 0.35f);
            }
        }

        foreach (KeyValuePair<MatchFormat, Image> kv in formatBtnImages)
        {
            bool active = kv.Key == selectedFormat;
            kv.Value.color = active ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.InactiveSlate;
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = active ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
            }
        }

        string tooltipRule;
        switch (selectedFormat)
        {
            case MatchFormat.SIX_LOV:
                tooltipRule = selectedOneOnePlayoff
                    ? "Six-Lov (2v2): First pair to 6-0 wins! 1-1 Playoff ON: trailing win at 1-0 sets 1-1; winner of 1-1 jumps to 2-0 (loss from 2-0+ triggers Game Bruk)."
                    : "Six-Lov (2v2): First pair to 6 consecutive hand wins (6-0) wins! Any trailing win triggers Game Bruk (scores reset to 0-0, [6|6] poses next).";
                break;
            case MatchFormat.TWO_BEST:
                tooltipRule = "Two-Best (Best of 3): First player or 2v2 pair to win 2 hands wins the match. No Break rule (1-1 plays a deciding 3rd hand).";
                break;
            default:
                tooltipRule = "Cut-Throat (FFA): Individual race to 6 wins! Wins needn't be consecutive while someone sits at 0. Once every player has >= 1 win, Game Bruk resets all to 0.";
                break;
        }
        if (formatDescLabel != null) formatDescLabel.text = tooltipRule;
        if (setupRuleTooltipText != null) setupRuleTooltipText.text = tooltipRule;

        if (oneOnePlayoffBtn != null)
        {
            oneOnePlayoffBtn.gameObject.SetActive(selectedFormat == MatchFormat.SIX_LOV);
            if (oneOnePlayoffBtnImg != null)
            {
                oneOnePlayoffBtnImg.color = selectedOneOnePlayoff
                    ? new Color(0.08f, 0.30f, 0.24f, 0.98f)
                    : new Color(0.04f, 0.10f, 0.17f, 0.96f);
            }
            if (oneOnePlayoffSwitchImg != null)
            {
                oneOnePlayoffSwitchImg.sprite = selectedOneOnePlayoff
                    ? RoatanVisualAssets.IconToggleOnSprite
                    : RoatanVisualAssets.IconToggleOffSprite;
            }
            if (oneOnePlayoffBtnLabel != null)
            {
                oneOnePlayoffBtnLabel.text = selectedOneOnePlayoff
                    ? "1-1 Playoff Rule: <color=#4BE38D>ON</color>"
                    : "1-1 Playoff Rule: <color=#A6B8C6>OFF</color>";
            }
        }

        foreach (KeyValuePair<BotDifficulty, Image> kv in diffBtnImages)
        {
            bool active = kv.Key == selectedDifficulty;
            if (!active)
            {
                kv.Value.color = RoatanVisualAssets.InactiveSlate;
            }
            else
            {
                kv.Value.color = kv.Key == BotDifficulty.Beginner
                    ? RoatanVisualAssets.VibrantGreen
                    : (kv.Key == BotDifficulty.Novice ? new Color(0.08f, 0.56f, 0.60f, 1f) : RoatanVisualAssets.BrightGold);
            }
            if (diffBtnOutlines.TryGetValue(kv.Key, out Image dOut) && dOut != null)
            {
                dOut.color = active ? RoatanVisualAssets.BrightGold : new Color(0.32f, 0.44f, 0.56f, 0.35f);
            }
            if (diffBtnLabels.TryGetValue(kv.Key, out TMP_Text dLbl) && dLbl != null)
            {
                dLbl.color = (active && kv.Key == BotDifficulty.Pro) ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
            }
        }

        // Enforce valid player counts per Match Format & update Padna lineup preview
        if (selectedFormat == MatchFormat.SIX_LOV)
        {
            selectedBotCount = 3;
            if (opponentsHeaderLabel != null) opponentsHeaderLabel.text = "PADNA TABLE LINEUP (2v2)";
            if (opponentsRowObj != null) opponentsRowObj.SetActive(false);
            if (fixed2v2NoteLabel != null)
            {
                fixed2v2NoteLabel.gameObject.SetActive(true);
                fixed2v2NoteLabel.text = "You & Patrik (Padna)  vs  Anthony & Astor";
            }
        }
        else if (selectedFormat == MatchFormat.TWO_BEST)
        {
            if (selectedBotCount == 2) selectedBotCount = 1;
            if (opponentsHeaderLabel != null) opponentsHeaderLabel.text = "MATCH SIZE (1v1 OR 2v2)";
            if (opponentsRowObj != null) opponentsRowObj.SetActive(true);
            if (fixed2v2NoteLabel != null)
            {
                fixed2v2NoteLabel.gameObject.SetActive(true);
                fixed2v2NoteLabel.text = selectedBotCount == 3
                    ? "Padna 2v2: You & Patrik  vs  Anthony & Astor"
                    : "Head-to-Head 1v1: You  vs  Anthony";
            }
            if (botCountBtnObjs.ContainsKey(1)) botCountBtnObjs[1].SetActive(true);
            if (botCountBtnObjs.ContainsKey(2)) botCountBtnObjs[2].SetActive(false);
            if (botCountBtnObjs.ContainsKey(3)) botCountBtnObjs[3].SetActive(true);
        }
        else
        {
            if (opponentsHeaderLabel != null) opponentsHeaderLabel.text = "PLAYERS (FREE-FOR-ALL)";
            if (opponentsRowObj != null) opponentsRowObj.SetActive(true);
            if (fixed2v2NoteLabel != null)
            {
                fixed2v2NoteLabel.gameObject.SetActive(true);
                fixed2v2NoteLabel.text = selectedBotCount == 1
                    ? "1v1 FFA: You vs Anthony"
                    : (selectedBotCount == 2 ? "3P FFA: You vs Anthony & Patrik" : "4P FFA: You vs Anthony, Patrik & Astor");
            }
            if (botCountBtnObjs.ContainsKey(1)) botCountBtnObjs[1].SetActive(true);
            if (botCountBtnObjs.ContainsKey(2)) botCountBtnObjs[2].SetActive(true);
            if (botCountBtnObjs.ContainsKey(3)) botCountBtnObjs[3].SetActive(true);
        }

        foreach (KeyValuePair<int, Image> kv in botCountBtnImages)
        {
            kv.Value.color = kv.Key == selectedBotCount ? RoatanVisualAssets.BrightLagoon : new Color(0.14f, 0.22f, 0.28f, 1f);
        }

        if (diffDescLabel != null)
        {
            switch (selectedDifficulty)
            {
                case BotDifficulty.Beginner:
                    diffDescLabel.text = RoatanLocalization.T("diff_beginner_desc");
                    break;
                case BotDifficulty.Novice:
                    diffDescLabel.text = RoatanLocalization.T("diff_novice_desc");
                    break;
                case BotDifficulty.Pro:
                    diffDescLabel.text = RoatanLocalization.T("diff_pro_desc");
                    break;
            }
        }

        if (activePresetPillLabel != null)
        {
            string fmtName = selectedFormat == MatchFormat.SIX_LOV ? "Six-Lov 2v2"
                           : (selectedFormat == MatchFormat.TWO_BEST ? "Two-Best" : "Cut-Throat");
            string tblName = selectedMode == RoatanGameMode.BlockedCerrado ? "Roatan Blocked" : "Classic Draw";
            string diffName = RoatanLocalization.DifficultyLabel(selectedDifficulty);
            activePresetPillLabel.text = $"Saved Preset:  {fmtName}  •  {tblName}  •  {diffName}";
        }

        int wins = PlayerPrefs.GetInt(PrefWinsKey, 0);
        int games = PlayerPrefs.GetInt(PrefGamesKey, 0);
        int winPct = games > 0 ? Mathf.RoundToInt((wins * 100f) / games) : 0;
        string statsSummary = $"Offline Record: {wins} Wins  •  {games} Matches  ({winPct}%)";
        if (statsLabel != null) statsLabel.text = statsSummary;
        if (drawerStatsLabel != null) drawerStatsLabel.text = $"Wins: {wins}\nMatches Played: {games}\nWin Rate: {winPct}%";
    }

    private void RefreshMatchHeader()
    {
        if (engine == null) return;
        string fmtShort = engine.MatchFormat == MatchFormat.SIX_LOV ? "Six-Lov"
                        : (engine.MatchFormat == MatchFormat.TWO_BEST ? "Two-Best" : "Cut-Throat");
        string styleShort = engine.TableStyle == TableStyle.BLOCK ? "Block" : "Draw";
        string pilePart = engine.TableStyle == TableStyle.DRAW
            ? $" • Bone:{engine.BoneyardCount}"
            : (engine.LockedPileCount > 0 ? $" • Lock:{engine.LockedPileCount}" : "");

        string scorePart = engine.IsTeam2v2
            ? $"Us {engine.TeamScores[0]}-{engine.TeamScores[1]} Them"
            : $"Wins {engine.Players[0].MatchScore}/{engine.TargetMatchScore}";

        int displayRound = Mathf.Max(1, engine.RoundNumber);
        matchHeaderPill.text = $"{fmtShort} ({styleShort}) • Rd {displayRound} • {scorePart}{pilePart}";
    }

    private void RefreshOpponentSeats()
    {
        if (engine == null) return;
        List<RoatanMatchEngine.MatchPlayer> bots = engine.Players.Where(p => p.IsBot).ToList();

        int[] seatMap = bots.Count == 1 ? new[] { 0 }
                      : bots.Count == 2 ? new[] { 1, 2 }
                      : new[] { 1, 0, 2 };

        foreach (OpponentSeatUI seat in opponentSeats)
        {
            seat.Root.SetActive(false);
        }

        for (int i = 0; i < bots.Count && i < seatMap.Length; i++)
        {
            RoatanMatchEngine.MatchPlayer bot = bots[i];
            OpponentSeatUI seat = opponentSeats[seatMap[i]];
            seat.Root.SetActive(true);
            bool isPartner = engine.IsTeam2v2 && bot.TeamId == engine.Players[0].TeamId;
            seat.NameText.text = isPartner ? $"{bot.Name} (Padna)" : bot.Name;
            seat.CountText.text = $"{bot.Hand.Count} {(bot.Hand.Count == 1 ? "tile" : "tiles")}";
            seat.ScoreText.text = $"{bot.MatchScore}/{engine.TargetMatchScore} W";

            bool isTurn = engine.CurrentPlayer.Id == bot.Id;
            seat.TurnRing.color = isTurn ? RoatanVisualAssets.IslandGold : (isPartner ? RoatanVisualAssets.PalmGreen : new Color(1f, 1f, 1f, 0.14f));
            seat.Background.color = isTurn ? new Color(0.12f, 0.36f, 0.38f, 0.96f) : new Color(0.06f, 0.17f, 0.22f, 0.88f);

            // Render small muted pip icons beneath nameplate for suits passed on in the current hand
            foreach (GameObject oldPip in seat.PassedPipObjs) Destroy(oldPip);
            seat.PassedPipObjs.Clear();

            if (seat.PassedPipsRow != null)
            {
                if (playerPassedPips.TryGetValue(bot.Id, out HashSet<int> passed) && passed.Count > 0)
                {
                    seat.PassedPipsRow.gameObject.SetActive(true);
                    foreach (int pip in passed.OrderBy(p => p))
                    {
                        seat.PassedPipObjs.Add(CreateMutedPipIcon(seat.PassedPipsRow, pip));
                    }
                }
                else
                {
                    seat.PassedPipsRow.gameObject.SetActive(false);
                }
            }
        }
    }

    private float GetHandViewportWidth()
    {
        if (handScrollViewport != null)
        {
            float w = handScrollViewport.rect.width;
            if (w <= 100f)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(handScrollViewport);
                w = handScrollViewport.rect.width;
            }
            if (w > 100f) return w;
        }

        if (safeAreaRoot != null && safeAreaRoot.rect.width > 100f)
        {
            return safeAreaRoot.rect.width - 36f;
        }

        return 890f;
    }

    private void RebuildHumanHand()
    {
        foreach (GameObject go in spawnedHandTiles) Destroy(go);
        spawnedHandTiles.Clear();

        if (engine == null) return;
        RoatanMatchEngine.MatchPlayer human = engine.Players[0];

        int count = human.Hand.Count;
        RoatanBoardView.HandTileLayoutMetrics metrics = RoatanBoardView.ComputeHandTileMetrics(
            count,
            GetHandViewportWidth(),
            defaultTileWidth: 112f,
            defaultTileHeight: 224f,
            defaultSpacing: 14f,
            defaultSideMargin: 20f);

        if (handLayoutGroup != null)
        {
            handLayoutGroup.spacing = metrics.Spacing;
            int padX = Mathf.RoundToInt(metrics.SideMargin);
            handLayoutGroup.padding = new RectOffset(padX, padX, 10, 10);
        }

        float tileW = metrics.TileWidth;
        float tileH = metrics.TileHeight;

        foreach (DominoDto tile in human.Hand)
        {
            DominoDto captured = tile;
            bool isPlayable = waitingForHumanInput && currentHumanMoves.Any(m =>
                (m.Domino.Side1 == tile.Side1 && m.Domino.Side2 == tile.Side2) ||
                (m.Domino.Side1 == tile.Side2 && m.Domino.Side2 == tile.Side1));

            bool isSelected = selectedHandDomino != null &&
                              selectedHandDomino.Side1 == tile.Side1 &&
                              selectedHandDomino.Side2 == tile.Side2;

            GameObject slot = new GameObject($"HandTile_{tile.Side1}_{tile.Side2}");
            slot.transform.SetParent(handContainer, false);
            LayoutElement le = slot.AddComponent<LayoutElement>();
            le.preferredWidth = tileW;
            le.preferredHeight = metrics.SlotHeight;

            GameObject tileBtnObj = new GameObject("TileVisual");
            tileBtnObj.transform.SetParent(slot.transform, false);
            RectTransform rect = tileBtnObj.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(tileW, tileH);
            rect.anchoredPosition = new Vector2(
                0f,
                isSelected ? metrics.SelectedOffsetY : (isPlayable ? metrics.PlayableOffsetY : metrics.IdleOffsetY));

            if (isSelected || (isPlayable && RoatanGameSettings.PlayableGlowEnabled))
            {
                GameObject ringObj = new GameObject("GlowRing");
                ringObj.transform.SetParent(tileBtnObj.transform, false);
                RectTransform ringRect = ringObj.AddComponent<RectTransform>();
                ringRect.anchorMin = Vector2.zero;
                ringRect.anchorMax = Vector2.one;
                ringRect.offsetMin = new Vector2(-metrics.GlowPadding, -metrics.GlowPadding);
                ringRect.offsetMax = new Vector2(metrics.GlowPadding, metrics.GlowPadding);
                Image ringImg = ringObj.AddComponent<Image>();
                ringImg.sprite = RoatanVisualAssets.RoundedOutlineSprite;
                ringImg.type = Image.Type.Sliced;
                ringImg.color = isSelected ? new Color(1f, 0.92f, 0.35f, 1f) : new Color(0.95f, 0.74f, 0.24f, 0.85f);
                ringImg.raycastTarget = false;
            }

            Image faceImg = tileBtnObj.AddComponent<Image>();
            faceImg.sprite = RoatanVisualAssets.GetDominoSprite(tile.Side1, tile.Side2);
            faceImg.color = (!waitingForHumanInput || isPlayable) ? Color.white : new Color(0.72f, 0.76f, 0.80f, 0.85f);

            RoatanTileSlamGesture slamGesture = tileBtnObj.AddComponent<RoatanTileSlamGesture>();
            slamGesture.Configure(captured, isPlayable, OnHumanTileSlamFlicked);

            Button btn = tileBtnObj.AddComponent<Button>();
            btn.targetGraphic = faceImg;
            btn.onClick.AddListener(() =>
            {
                if (slamGesture.SuppressNextClick)
                {
                    slamGesture.ConsumeSuppressedClick();
                    return;
                }
                OnHumanHandTileClicked(captured);
            });

            spawnedHandTiles.Add(slot);
        }

        if (handContainer != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(handContainer);
            handContainer.anchoredPosition = Vector2.zero;
        }
        if (handScrollRect != null)
        {
            handScrollRect.StopMovement();
            handScrollRect.horizontalNormalizedPosition = 0.5f;
        }
    }

    private void UpdateStatusBanner(string message)
    {
        if (matchStatusBanner != null)
        {
            matchStatusBanner.text = message;
        }
    }

    private void RefreshSoundLabels()
    {
        bool muted = RoatanSoundFX.Instance != null && RoatanSoundFX.Instance.IsMuted;
        if (homeSoundBtnLabel != null) homeSoundBtnLabel.text = muted ? RoatanLocalization.T("sound_off") : RoatanLocalization.T("sound_on");
        if (matchSoundBtnLabel != null) matchSoundBtnLabel.text = muted ? "Muted" : "SFX";
    }

    // ==================== UI CONSTRUCTION (PORTRAIT 1080x1920) ====================

    private void BuildRootCanvas()
    {
        GameObject canvasObj = new GameObject("RoatanPortraitCanvas");
        canvasObj.transform.SetParent(transform, false);

        rootCanvas = canvasObj.AddComponent<Canvas>();
        rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rootCanvas.sortingOrder = 200;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        Image bg = canvasObj.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.TableSurfaceSprite;
        bg.type = Image.Type.Simple;
        bg.preserveAspect = false;
        rootTableBgImg = bg;

        GameObject safeObj = new GameObject("SafeAreaRoot");
        safeObj.transform.SetParent(canvasObj.transform, false);
        safeAreaRoot = safeObj.AddComponent<RectTransform>();
        safeAreaRoot.anchorMin = Vector2.zero;
        safeAreaRoot.anchorMax = Vector2.one;
        safeAreaRoot.offsetMin = new Vector2(20f, 20f);
        safeAreaRoot.offsetMax = new Vector2(-20f, -20f);
    }

    private void BuildHomeScreen()
    {
        homeScreen = CreateStretchPanel(safeAreaRoot, "HomeScreen", Color.clear);

        // Enlarged Top Utility Bar: Top-Left Language Pill (Globe + "EN v") + Top-Right Utility Drawer Button (Hamburger + "MENU")
        GameObject topBar = new GameObject("HomeTopBar");
        topBar.transform.SetParent(homeScreen.transform, false);
        RectTransform topBarRect = topBar.AddComponent<RectTransform>();
        topBarRect.anchorMin = new Vector2(0f, 1f);
        topBarRect.anchorMax = new Vector2(1f, 1f);
        topBarRect.pivot = new Vector2(0.5f, 1f);
        topBarRect.sizeDelta = new Vector2(0f, 102f);
        topBarRect.anchoredPosition = new Vector2(0f, -10f);

        Button langPillBtn = CreatePillButton(topBar.transform, "BtnTopLang", "", RoatanVisualAssets.DeepNavyCard, new Vector2(-388f, 0f), new Vector2(216f, 80f), 28, CycleLanguage);
        CreateOutline(langPillBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f));
        CreateIcon(langPillBtn.transform, "GlobeIcon", RoatanVisualAssets.IconGlobeSprite, RoatanVisualAssets.IslandGold, new Vector2(-58f, 0f), new Vector2(40f, 40f));
        topLangPillLabel = CreateText(langPillBtn.transform, "LangText", "EN v", 31, FontStyles.Bold, Color.white, new Vector2(26f, 0f), new Vector2(126f, 56f));
        topLangPillLabel.raycastTarget = false;

        Button menuPillBtn = CreatePillButton(topBar.transform, "BtnUtilityMenu", "", RoatanVisualAssets.DeepNavyCard, new Vector2(374f, 0f), new Vector2(244f, 80f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RefreshHomeSelections();
            RefreshSoundLabels();
            RefreshUpdateBadges();
            if (utilityDrawerOverlay != null)
            {
                utilityDrawerOverlay.transform.SetAsLastSibling();
                utilityDrawerOverlay.SetActive(true);
            }
        });
        CreateOutline(menuPillBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f));
        CreateIcon(menuPillBtn.transform, "MenuIcon", RoatanVisualAssets.IconMenuSprite, RoatanVisualAssets.IslandGold, new Vector2(-68f, 0f), new Vector2(40f, 40f));
        TMP_Text menuLabel = CreateText(menuPillBtn.transform, "MenuText", "MENU", 30, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(28f, 0f), new Vector2(142f, 56f));
        menuLabel.raycastTarget = false;
        homeMenuUpdateBadgeObj = CreateExclamationBadge(menuPillBtn.transform, "MenuUpdateBadge", RoatanVisualAssets.NotificationCoral, new Vector2(1f, 1f), new Vector2(-4f, -4f), 34f);
        homeMenuUpdateBadgeObj.SetActive(false);

        // Enlarged Central ROATAN DOMINO Hero Card (Caribbean Edition • Play Offline or Online)
        GameObject headerCard = CreateCard(homeScreen.transform, "HeaderBanner", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, 445f), new Vector2(980f, 406f));
        headerCard.AddComponent<RectMask2D>();
        homeHeaderOutlineImg = CreateOutline(headerCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.90f));

        // Layer 1: Tropical Sunset & Caribbean Reef Radial Glow Backdrop
        GameObject glowObj = new GameObject("TropicalSunsetReefGlow");
        glowObj.transform.SetParent(headerCard.transform, false);
        RectTransform glowRect = glowObj.AddComponent<RectTransform>();
        glowRect.anchoredPosition = new Vector2(0f, 12f);
        glowRect.sizeDelta = new Vector2(960f, 380f);
        Image glowImg = glowObj.AddComponent<Image>();
        glowImg.sprite = RoatanVisualAssets.SunsetReefGlowSprite;
        glowImg.raycastTarget = false;

        // Layer 2: Stylized Curved Coconut Palm Silhouettes rising behind western/central ridge
        SpawnBannerPalm(headerCard.transform, "PalmWest", new Vector2(-218f, 6f), new Vector2(182f, 214f), 7f, flipX: false, new Color(0.05f, 0.26f, 0.25f, 0.78f));
        SpawnBannerPalm(headerCard.transform, "PalmRidgeCenter", new Vector2(-82f, 24f), new Vector2(198f, 232f), -8f, flipX: true, new Color(0.06f, 0.30f, 0.27f, 0.72f));
        SpawnBannerPalm(headerCard.transform, "PalmEastCay", new Vector2(152f, -4f), new Vector2(160f, 188f), -13f, flipX: false, new Color(0.05f, 0.24f, 0.25f, 0.68f));

        // Layer 3: Roatan Island Map Silhouette (Reef-Turquoise Glow Shadow + Luminous Turquoise-Emerald Landmass)
        GameObject mapShadowObj = new GameObject("RoatanIslandMapReefGlow");
        mapShadowObj.transform.SetParent(headerCard.transform, false);
        RectTransform msRect = mapShadowObj.AddComponent<RectTransform>();
        msRect.anchoredPosition = new Vector2(2f, 22f);
        msRect.sizeDelta = new Vector2(790f, 248f);
        msRect.localScale = new Vector3(1.03f, 1.05f, 1f);
        Image msImg = mapShadowObj.AddComponent<Image>();
        msImg.sprite = RoatanVisualAssets.RoatanIslandMapSprite;
        msImg.preserveAspect = true;
        msImg.color = new Color(0.11f, 0.85f, 0.80f, 0.50f);
        msImg.raycastTarget = false;

        GameObject mapObj = new GameObject("RoatanIslandMap");
        mapObj.transform.SetParent(headerCard.transform, false);
        RectTransform mRect = mapObj.AddComponent<RectTransform>();
        mRect.anchoredPosition = new Vector2(0f, 26f);
        mRect.sizeDelta = new Vector2(772f, 238f);
        Image mImg = mapObj.AddComponent<Image>();
        mImg.sprite = RoatanVisualAssets.RoatanIslandMapSprite;
        mImg.preserveAspect = true;
        mImg.color = new Color(0.12f, 0.78f, 0.68f, 0.90f);
        mImg.raycastTarget = false;

        // Layer 4: Enlarged Tilted [6|6] & [5|3] Domino Tiles + High-Contrast Foreground Typography
        GameObject leftDom = new GameObject("LogoDomLeft");
        leftDom.transform.SetParent(headerCard.transform, false);
        RectTransform lRect = leftDom.AddComponent<RectTransform>();
        lRect.sizeDelta = new Vector2(102f, 204f);
        lRect.anchoredPosition = new Vector2(-396f, 24f);
        lRect.localRotation = Quaternion.Euler(0f, 0f, 15f);
        Image lImg = leftDom.AddComponent<Image>();
        lImg.sprite = RoatanVisualAssets.GetDominoSprite(6, 6);
        lImg.raycastTarget = false;
        homeLogoDomLeftImg = lImg;

        GameObject rightDom = new GameObject("LogoDomRight");
        rightDom.transform.SetParent(headerCard.transform, false);
        RectTransform rRect = rightDom.AddComponent<RectTransform>();
        rRect.sizeDelta = new Vector2(102f, 204f);
        rRect.anchoredPosition = new Vector2(396f, 24f);
        rRect.localRotation = Quaternion.Euler(0f, 0f, -15f);
        Image rImg = rightDom.AddComponent<Image>();
        rImg.sprite = RoatanVisualAssets.GetDominoSprite(5, 3);
        rImg.raycastTarget = false;
        homeLogoDomRightImg = rImg;

        // Crisp dark drop-shadow behind "ROATAN DOMINO" for high contrast over the island map
        TMP_Text titleShadow = CreateText(headerCard.transform, "TitleShadow", "ROATAN DOMINO", 68, FontStyles.Bold, new Color(0.02f, 0.06f, 0.08f, 0.94f), new Vector2(4f, 66f), new Vector2(690f, 88f));
        titleShadow.raycastTarget = false;
        TMP_Text titleMain = CreateText(headerCard.transform, "Title", "ROATAN DOMINO", 68, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 70f), new Vector2(690f, 88f));
        titleMain.outlineWidth = 0.24f;
        titleMain.outlineColor = new Color32(8, 22, 28, 255);
        titleMain.raycastTarget = false;

        subtitleShadowLabel = CreateText(headerCard.transform, "SubtitleShadow", RoatanLocalization.T("subtitle"), 28, FontStyles.Bold, new Color(0.02f, 0.06f, 0.08f, 0.88f), new Vector2(2f, -32f), new Vector2(740f, 48f));
        subtitleShadowLabel.raycastTarget = false;
        subtitleLabel = CreateText(headerCard.transform, "Subtitle", RoatanLocalization.T("subtitle"), 28, FontStyles.Bold, Color.white, new Vector2(0f, -30f), new Vector2(740f, 48f));
        subtitleLabel.raycastTarget = false;

        // Enlarged Trophy Stats Pill ("Offline Record: ...")
        GameObject statPill = CreateCard(headerCard.transform, "StatReadabilityPill", new Color(0.05f, 0.34f, 0.42f, 0.94f), new Vector2(0f, -122f), new Vector2(710f, 60f));
        statPill.GetComponent<Image>().raycastTarget = false;
        CreateOutline(statPill.transform, new Color(0.18f, 0.72f, 0.76f, 0.55f));
        CreateIcon(statPill.transform, "TrophyIcon", RoatanVisualAssets.IconTrophySprite, RoatanVisualAssets.BrightGold, new Vector2(-306f, 0f), new Vector2(36f, 36f));
        statsLabel = CreateText(statPill.transform, "Stats", "Offline Record: 0 Wins  •  0 Matches (0%)", 25, FontStyles.Bold, Color.white, new Vector2(22f, 0f), new Vector2(636f, 44f));
        statsLabel.raycastTarget = false;

        // Active Preset Summary Chip
        GameObject presetChip = CreateCard(homeScreen.transform, "ActivePresetChip", new Color(0.04f, 0.16f, 0.23f, 0.94f), new Vector2(0f, 168f), new Vector2(936f, 76f));
        CreateOutline(presetChip.transform, new Color(0.18f, 0.56f, 0.64f, 0.55f));
        activePresetPillLabel = CreateText(presetChip.transform, "PresetText", "Saved Preset: Six-Lov 2v2 • Roatan Blocked • Novice", 26, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(896f, 58f));

        // 3 Full-Width, Tall, Bold-Text Icon Buttons: PLAY OFFLINE | CUSTOM MATCH | PLAY ONLINE
        Button playOfflineBtn = CreatePillButton(homeScreen.transform, "BtnPlayOffline", "", RoatanVisualAssets.VibrantGreen, new Vector2(0f, 0f), new Vector2(880f, 152f), 46, StartNewMatch);
        CreateOutline(playOfflineBtn.transform, new Color(0.45f, 0.92f, 0.62f, 0.55f));
        CreateIcon(playOfflineBtn.transform, "PlayIcon", RoatanVisualAssets.IconPlaySprite, Color.white, new Vector2(-334f, 0f), new Vector2(54f, 54f));
        playNowBtnLabel = CreateText(playOfflineBtn.transform, "PlayLabel", "PLAY OFFLINE", 48, FontStyles.Bold, Color.white, new Vector2(24f, 0f), new Vector2(680f, 92f));
        playNowBtnLabel.raycastTarget = false;

        Button customMatchBtn = CreatePillButton(homeScreen.transform, "BtnCustomMatch", "", RoatanVisualAssets.DarkTealButton, new Vector2(0f, -176f), new Vector2(880f, 144f), 42, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RefreshHomeSelections();
            if (setupRuleTooltipCard != null) setupRuleTooltipCard.SetActive(false);
            if (matchSetupSheet != null)
            {
                matchSetupSheet.transform.SetAsLastSibling();
                matchSetupSheet.SetActive(true);
            }
        });
        CreateOutline(customMatchBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.90f));
        CreateIcon(customMatchBtn.transform, "SlidersIcon", RoatanVisualAssets.IconSlidersSprite, RoatanVisualAssets.IslandGold, new Vector2(-334f, 0f), new Vector2(54f, 54f));
        TMP_Text customLbl = CreateText(customMatchBtn.transform, "CustomLabel", "CUSTOM MATCH", 44, FontStyles.Bold, Color.white, new Vector2(24f, 0f), new Vector2(680f, 86f));
        customLbl.raycastTarget = false;

        Button playOnlineBtn = CreatePillButton(homeScreen.transform, "BtnPlayOnline", "", RoatanVisualAssets.BrightGold, new Vector2(0f, -350f), new Vector2(880f, 144f), 42, OpenOnlineScreen);
        CreateOutline(playOnlineBtn.transform, new Color(1f, 0.90f, 0.52f, 0.80f));
        CreateIcon(playOnlineBtn.transform, "GlobeOnlineIcon", RoatanVisualAssets.IconGlobeSprite, new Color(0.06f, 0.10f, 0.15f, 1f), new Vector2(-334f, 0f), new Vector2(56f, 56f));
        onlineModeBtnLabel = CreateText(playOnlineBtn.transform, "OnlineLabel", "PLAY ONLINE", 44, FontStyles.Bold, new Color(0.06f, 0.10f, 0.15f, 1f), new Vector2(24f, 0f), new Vector2(680f, 86f));
        onlineModeBtnLabel.raycastTarget = false;
        homePlayOnlineMaintBadgeObj = CreateCard(playOnlineBtn.transform, "MaintPill", new Color(0.66f, 0.16f, 0.18f, 0.98f), new Vector2(310f, 44f), new Vector2(216f, 38f));
        homePlayOnlineMaintBadgeObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(homePlayOnlineMaintBadgeObj.transform, RoatanVisualAssets.OrientationGold);
        TMP_Text maintPillTxt = CreateText(homePlayOnlineMaintBadgeObj.transform, "MaintTxt", "MAINTENANCE", 18, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(204f, 32f));
        maintPillTxt.raycastTarget = false;
        homePlayOnlineMaintBadgeObj.SetActive(false);

        Button sandboxHomeBtn = CreatePillButton(homeScreen.transform, "BtnSandboxStudio", "", RoatanVisualAssets.OrientationCardNavy, new Vector2(0f, -502f), new Vector2(880f, 114f), 36, OpenSandboxStudio);
        homeSandboxBtnObj = sandboxHomeBtn.gameObject;
        CreateOutline(sandboxHomeBtn.transform, RoatanVisualAssets.OrientationGold);
        CreateIcon(sandboxHomeBtn.transform, "SandboxDominoIcon", RoatanVisualAssets.IconDominoMiniSprite, RoatanVisualAssets.OrientationGold, new Vector2(-334f, 0f), new Vector2(48f, 48f));
        TMP_Text sandboxHomeLbl = CreateText(sandboxHomeBtn.transform, "SandboxLabel", "SANDBOX STUDIO", 38, FontStyles.Bold, RoatanVisualAssets.OrientationGold, new Vector2(24f, 0f), new Vector2(680f, 72f));
        sandboxHomeLbl.raycastTarget = false;
        homeSandboxProBadgeObj = CreateGoldProBadge(sandboxHomeBtn.transform, new Vector2(356f, 0f));
        homeSandboxProBadgeObj.SetActive(false);

        CreateText(homeScreen.transform, "HomeFooterTip", "Tap CUSTOM MATCH to switch Six-Lov, Two-Best, Cut-Throat, or 1-1 Playoff", 24, FontStyles.Italic, new Color(0.84f, 0.94f, 0.96f, 0.90f), new Vector2(0f, -616f), new Vector2(920f, 54f));
    }

    private static void SpawnBannerPalm(Transform parent, string name, Vector2 pos, Vector2 size, float rotZ, bool flipX, Color tint)
    {
        GameObject palm = new GameObject(name);
        palm.transform.SetParent(parent, false);
        RectTransform pr = palm.AddComponent<RectTransform>();
        pr.anchoredPosition = pos;
        pr.sizeDelta = size;
        pr.localRotation = Quaternion.Euler(0f, 0f, rotZ);
        pr.localScale = new Vector3(flipX ? -1f : 1f, 1f, 1f);
        Image pi = palm.AddComponent<Image>();
        pi.sprite = RoatanVisualAssets.CoconutPalmSprite;
        pi.preserveAspect = true;
        pi.color = tint;
        pi.raycastTarget = false;
    }

    private void BuildMatchSetupSheet()
    {
        matchSetupSheet = CreateStretchPanel(safeAreaRoot, "MatchSetupSheet", new Color(0f, 0f, 0f, 0.78f));

        GameObject sheet = CreateCard(matchSetupSheet.transform, "SetupCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, -14f), new Vector2(990f, 1548f));
        CreateOutline(sheet.transform, new Color(0.32f, 0.48f, 0.62f, 0.45f));

        CreateText(sheet.transform, "SheetTitle", "CUSTOM MATCH SETUP", 42, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-54f, 692f), new Vector2(700f, 64f));

        // Round (?) Rule Tooltip Button + Round (X) Close Button
        CreateCircleButton(sheet.transform, "BtnRuleTooltip", "?", new Color(0.09f, 0.48f, 0.52f, 1f), new Vector2(328f, 692f), 78f, 38, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (setupRuleTooltipCard != null)
            {
                setupRuleTooltipCard.SetActive(!setupRuleTooltipCard.activeSelf);
                if (setupRuleTooltipCard.activeSelf) setupRuleTooltipCard.transform.SetAsLastSibling();
            }
        });

        CreateCircleButton(sheet.transform, "BtnCloseSetup", "X", new Color(0.14f, 0.19f, 0.26f, 1f), new Vector2(422f, 692f), 78f, 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SaveMatchPreset();
            matchSetupSheet.SetActive(false);
        });

        // 1. Table Style (Roatan Blocked | Classic Draw)
        modeHeadingLabel = CreateText(sheet.transform, "ModeHeading", "TABLE STYLE", 28, FontStyles.Bold, new Color(0.95f, 0.88f, 0.65f), new Vector2(0f, 594f), new Vector2(910f, 40f));

        Button cerrBtn = CreateCompactModeCard(
            sheet.transform,
            "CardCerrado",
            "Roatan Blocked",
            "No drawing • Pure strategy",
            new Vector2(-236f, 502f),
            new Vector2(454f, 132f),
            RoatanVisualAssets.IconDominoMiniSprite,
            () => { RoatanSoundFX.Instance?.PlayTap(); selectedMode = RoatanGameMode.BlockedCerrado; SaveMatchPreset(); RefreshHomeSelections(); },
            out cerradoTitleLabel,
            out cerradoDescLabel,
            out Image cerrOutline);
        modeCardImages[RoatanGameMode.BlockedCerrado] = cerrBtn.GetComponent<Image>();
        modeCardOutlines[RoatanGameMode.BlockedCerrado] = cerrOutline;

        Button drawBtn = CreateCompactModeCard(
            sheet.transform,
            "CardClassicDraw",
            "Classic Draw",
            "Draw from boneyard",
            new Vector2(236f, 502f),
            new Vector2(454f, 132f),
            null,
            () => { RoatanSoundFX.Instance?.PlayTap(); selectedMode = RoatanGameMode.ClassicDraw; SaveMatchPreset(); RefreshHomeSelections(); },
            out drawTitleLabel,
            out drawDescLabel,
            out Image drawOutline);
        modeCardImages[RoatanGameMode.ClassicDraw] = drawBtn.GetComponent<Image>();
        modeCardOutlines[RoatanGameMode.ClassicDraw] = drawOutline;

        // 2. Match Format (Six-Lov | Two-Best | Cut-Throat)
        CreateText(sheet.transform, "FormatHeading", "MATCH FORMAT", 28, FontStyles.Bold, new Color(0.95f, 0.88f, 0.65f), new Vector2(0f, 388f), new Vector2(910f, 40f));

        MatchFormat[] formats = { MatchFormat.SIX_LOV, MatchFormat.TWO_BEST, MatchFormat.CUT_THROAT };
        string[] fmtLabels = { "Six-Lov\n(2v2 • 6-0)", "Two-Best\n(Best of 3)", "Cut-Throat\n(FFA • 6 W)" };
        float[] triXs = { -310f, 0f, 310f };
        for (int i = 0; i < formats.Length; i++)
        {
            MatchFormat fmt = formats[i];
            Button fb = CreatePillButton(sheet.transform, $"BtnFmt_{fmt}", fmtLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(triXs[i], 294f), new Vector2(294f, 118f), 27, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                selectedFormat = fmt;
                SaveMatchPreset();
                RefreshHomeSelections();
            });
            CreateOutline(fb.transform, new Color(0.32f, 0.44f, 0.56f, 0.45f));
            formatBtnImages[fmt] = fb.GetComponent<Image>();
        }

        formatDescLabel = CreateText(sheet.transform, "FormatDesc", "", 22, FontStyles.Italic, new Color(0.92f, 0.90f, 0.78f), new Vector2(0f, 186f), new Vector2(900f, 74f));

        // Switch-Style 1-1 Playoff Rule Toggle (Six-Lov only)
        oneOnePlayoffBtn = CreatePillButton(sheet.transform, "BtnOneOnePlayoff", "", new Color(0.04f, 0.10f, 0.17f, 0.96f), new Vector2(0f, 88f), new Vector2(916f, 82f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            selectedOneOnePlayoff = !selectedOneOnePlayoff;
            SaveMatchPreset();
            RefreshHomeSelections();
        });
        CreateOutline(oneOnePlayoffBtn.transform, new Color(0.32f, 0.44f, 0.56f, 0.55f));
        oneOnePlayoffBtnImg = oneOnePlayoffBtn.GetComponent<Image>();
        oneOnePlayoffBtnLabel = CreateText(oneOnePlayoffBtn.transform, "PlayoffTxt", "1-1 Playoff Rule: OFF", 29, FontStyles.Bold, Color.white, new Vector2(-36f, 0f), new Vector2(680f, 54f));
        oneOnePlayoffBtnLabel.raycastTarget = false;
        oneOnePlayoffSwitchImg = CreateIcon(oneOnePlayoffBtn.transform, "PlayoffSwitch", RoatanVisualAssets.IconToggleOffSprite, Color.white, new Vector2(374f, 0f), new Vector2(104f, 52f));

        // 3. Bot Difficulty
        diffHeadingLabel = CreateText(sheet.transform, "DiffHeading", RoatanLocalization.T("bot_difficulty"), 28, FontStyles.Bold, new Color(0.95f, 0.88f, 0.65f), new Vector2(0f, -12f), new Vector2(910f, 40f));

        BotDifficulty[] diffs = { BotDifficulty.Beginner, BotDifficulty.Novice, BotDifficulty.Pro };
        for (int i = 0; i < diffs.Length; i++)
        {
            BotDifficulty d = diffs[i];
            Button b = CreatePillButton(sheet.transform, $"BtnDiff_{d}", RoatanLocalization.DifficultyLabel(d), RoatanVisualAssets.InactiveSlate, new Vector2(triXs[i], -96f), new Vector2(294f, 92f), 31, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (d == BotDifficulty.Pro &&
                    remoteConfigManager != null &&
                    !remoteConfigManager.CanAccessFeature(RoatanRemoteConfigManager.FeatureProBotDifficulty, out bool reqPrem))
                {
                    if (reqPrem)
                    {
                        string label = remoteConfigManager.GetFeatureLabel(RoatanRemoteConfigManager.FeatureProBotDifficulty, "Pro Bot Difficulty");
                        ShowGoPremiumModal(label, $"{label} requires Roatán Domino Premium to face expert card-counting Roatán bots.");
                    }
                    return;
                }
                selectedDifficulty = d;
                SaveMatchPreset();
                RefreshHomeSelections();
            });
            diffBtnOutlines[d] = CreateOutline(b.transform, new Color(0.32f, 0.44f, 0.56f, 0.45f));
            diffBtnImages[d] = b.GetComponent<Image>();
            diffBtnLabels[d] = b.GetComponentInChildren<TMP_Text>();
            if (d == BotDifficulty.Pro)
            {
                diffProBtnObj = b.gameObject;
                diffProBadgeObj = CreateGoldProBadge(b.transform, new Vector2(102f, 30f), compact: true);
                diffProBadgeObj.SetActive(false);
            }
        }

        diffDescLabel = CreateText(sheet.transform, "DiffDesc", "", 22, FontStyles.Italic, new Color(0.86f, 0.95f, 0.97f), new Vector2(0f, -174f), new Vector2(900f, 50f));

        // 4. Padna Table Lineup Preview & Match Size Selector
        opponentsHeaderLabel = CreateText(sheet.transform, "OppHeading", "PADNA TABLE LINEUP (2v2)", 28, FontStyles.Bold, new Color(0.95f, 0.88f, 0.65f), new Vector2(0f, -246f), new Vector2(910f, 40f));

        GameObject lineupCard = CreateCard(sheet.transform, "LineupPreviewCard", new Color(0.05f, 0.12f, 0.20f, 0.96f), new Vector2(0f, -326f), new Vector2(916f, 94f));
        CreateOutline(lineupCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.88f));
        CreateIcon(lineupCard.transform, "PadnaLeftIcon", RoatanVisualAssets.IconPeopleSprite, new Color(0.95f, 0.92f, 0.82f, 1f), new Vector2(-396f, 0f), new Vector2(54f, 54f));
        CreateIcon(lineupCard.transform, "PadnaRightIcon", RoatanVisualAssets.IconPeopleSprite, new Color(0.45f, 0.54f, 0.62f, 0.92f), new Vector2(396f, 0f), new Vector2(54f, 54f));
        fixed2v2NoteLabel = CreateText(lineupCard.transform, "Fixed2v2Note", "You & Patrik (Padna)  vs  Anthony & Astor", 27, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(720f, 66f));

        opponentsRowObj = new GameObject("OpponentsRow");
        opponentsRowObj.transform.SetParent(sheet.transform, false);
        RectTransform oppRowRect = opponentsRowObj.AddComponent<RectTransform>();
        oppRowRect.anchoredPosition = new Vector2(0f, -432f);
        oppRowRect.sizeDelta = new Vector2(916f, 88f);

        int[] botCounts = { 1, 2, 3 };
        string[] botLabels = { "1v1 (1 Bot)", "3P (2 Bots)", "4P (3 Bots)" };
        for (int i = 0; i < botCounts.Length; i++)
        {
            int c = botCounts[i];
            Button b = CreatePillButton(opponentsRowObj.transform, $"BtnBots_{c}", botLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(triXs[i], 0f), new Vector2(294f, 82f), 27, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                selectedBotCount = c;
                SaveMatchPreset();
                RefreshHomeSelections();
            });
            CreateOutline(b.transform, new Color(0.32f, 0.44f, 0.56f, 0.45f));
            botCountBtnImages[c] = b.GetComponent<Image>();
            botCountBtnObjs[c] = b.gameObject;
        }

        // Compact Rule Tooltip Popover (toggled by (?) button)
        setupRuleTooltipCard = CreateCard(sheet.transform, "RuleTooltipPopover", new Color(0.05f, 0.14f, 0.22f, 0.99f), new Vector2(0f, 455f), new Vector2(860f, 224f));
        CreateOutline(setupRuleTooltipCard.transform, RoatanVisualAssets.IslandGold);
        setupRuleTooltipText = CreateText(setupRuleTooltipCard.transform, "TipText", "", 24, FontStyles.Normal, Color.white, new Vector2(0f, 22f), new Vector2(800f, 134f));
        CreatePillButton(setupRuleTooltipCard.transform, "BtnCloseTip", "Got it", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -72f), new Vector2(210f, 56f), 25, () =>
        {
            setupRuleTooltipCard.SetActive(false);
        });
        setupRuleTooltipCard.SetActive(false);

        // Full-Width Green START MATCH CTA Button with Play Icon
        Button startBtn = CreatePillButton(sheet.transform, "BtnStartCustomMatch", "", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -616f), new Vector2(840f, 132f), 44, StartNewMatch);
        CreateOutline(startBtn.transform, new Color(0.95f, 0.78f, 0.28f, 0.85f));
        CreateIcon(startBtn.transform, "StartPlayIcon", RoatanVisualAssets.IconPlaySprite, new Color(0.84f, 0.95f, 0.72f, 1f), new Vector2(-196f, 0f), new Vector2(46f, 46f));
        TMP_Text startLbl = CreateText(startBtn.transform, "StartLabel", "START MATCH", 46, FontStyles.Bold, Color.white, new Vector2(36f, 0f), new Vector2(440f, 80f));
        startLbl.raycastTarget = false;

        matchSetupSheet.SetActive(false);
    }

    private void BuildUtilityDrawer()
    {
        utilityDrawerOverlay = CreateStretchPanel(safeAreaRoot, "UtilityDrawerOverlay", new Color(0f, 0f, 0f, 0.72f));

        // Backdrop click closes drawer
        Button scrimBtn = utilityDrawerOverlay.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(() => utilityDrawerOverlay.SetActive(false));

        // Enlarged Right-aligned Slide-Out Drawer Panel
        GameObject drawer = CreateCard(utilityDrawerOverlay.transform, "DrawerPanel", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(720f, 0f));
        CreateOutline(drawer.transform, new Color(0.95f, 0.74f, 0.24f, 0.65f));
        RectTransform dRect = drawer.GetComponent<RectTransform>();
        dRect.anchorMin = new Vector2(1f, 0f);
        dRect.anchorMax = new Vector2(1f, 1f);
        dRect.pivot = new Vector2(1f, 0.5f);
        dRect.offsetMin = new Vector2(-720f, 20f);
        dRect.offsetMax = new Vector2(-8f, -20f);

        CreateIcon(drawer.transform, "DrawerMenuIcon", RoatanVisualAssets.IconMenuSprite, RoatanVisualAssets.IslandGold, new Vector2(-286f, 824f), new Vector2(40f, 40f));
        CreateText(drawer.transform, "DrawerTitle", "ROATAN MENU", 42, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-28f, 824f), new Vector2(460f, 68f));
        CreateCircleButton(drawer.transform, "BtnCloseDrawer", "X", new Color(0.16f, 0.21f, 0.28f, 1f), new Vector2(276f, 824f), 76f, 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            utilityDrawerOverlay.SetActive(false);
        });

        // 1. Enlarged Offline Record / Stats Card
        GameObject statsCard = CreateCard(drawer.transform, "DrawerStatsCard", new Color(0.06f, 0.20f, 0.28f, 0.96f), new Vector2(0f, 656f), new Vector2(624f, 214f));
        CreateOutline(statsCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.60f));
        CreateIcon(statsCard.transform, "StatsTrophy", RoatanVisualAssets.IconTrophySprite, RoatanVisualAssets.BrightGold, new Vector2(-232f, 68f), new Vector2(36f, 36f));
        CreateText(statsCard.transform, "StatsHdr", "OFFLINE RECORD & STATS", 26, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(24f, 68f), new Vector2(490f, 40f));
        drawerStatsLabel = CreateText(statsCard.transform, "StatsBody", "Wins: 0\nMatches Played: 0\nWin Rate: 0%", 28, FontStyles.Bold, Color.white, new Vector2(0f, -24f), new Vector2(560f, 134f));

        // 2. Prominent SETTINGS Button (Match Timers, Bot Speed, Audio, Haptics, Aids, Privacy, Themes)
        Button drawerSettingsBtn = CreatePillButton(drawer.transform, "BtnDrawerSettings", "", new Color(0.08f, 0.34f, 0.42f, 1f), new Vector2(0f, 492f), new Vector2(624f, 88f), 32, () =>
        {
            OpenSettingsModal();
        });
        CreateOutline(drawerSettingsBtn.transform, RoatanVisualAssets.BrightGold);
        CreateIcon(drawerSettingsBtn.transform, "SettingsGearIco", RoatanVisualAssets.IconGearSprite, RoatanVisualAssets.BrightGold, new Vector2(-246f, 0f), new Vector2(44f, 44f));
        TMP_Text drawerSettingsTxt = CreateText(drawerSettingsBtn.transform, "SettingsLabel", "SETTINGS", 33, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(22f, 0f), new Vector2(470f, 56f));
        drawerSettingsTxt.raycastTarget = false;

        // 3. Sound ON/OFF Toggle
        Button soundBtn = CreatePillButton(drawer.transform, "BtnDrawerSound", RoatanLocalization.T("sound_on"), RoatanVisualAssets.DarkTealButton, new Vector2(0f, 394f), new Vector2(624f, 78f), 29, () =>
        {
            RoatanSoundFX.Instance?.ToggleMute();
            RoatanSoundFX.Instance?.PlayTap();
            RefreshSoundLabels();
        });
        CreateOutline(soundBtn.transform, new Color(0.32f, 0.56f, 0.64f, 0.55f));
        homeSoundBtnLabel = soundBtn.GetComponentInChildren<TMP_Text>();

        // 4. How to Play (opens Tabbed Rule Guide)
        Button howBtn = CreatePillButton(drawer.transform, "BtnDrawerHowToPlay", RoatanLocalization.T("how_to_play"), RoatanVisualAssets.BrightLagoon, new Vector2(0f, 304f), new Vector2(624f, 78f), 29, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            utilityDrawerOverlay.SetActive(false);
            SelectRulesTab("Six-Lov");
            howToPlayModal.transform.SetAsLastSibling();
            howToPlayModal.SetActive(true);
        });
        howToPlayBtnLabel = howBtn.GetComponentInChildren<TMP_Text>();

        // 5. Language quick cycle inside drawer too
        Button langDrawerBtn = CreatePillButton(drawer.transform, "BtnDrawerLang", "", RoatanVisualAssets.DarkTealButton, new Vector2(0f, 214f), new Vector2(624f, 76f), 26, CycleLanguage);
        CreateOutline(langDrawerBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
        CreateIcon(langDrawerBtn.transform, "DrawerGlobe", RoatanVisualAssets.IconGlobeSprite, RoatanVisualAssets.IslandGold, new Vector2(-248f, 0f), new Vector2(38f, 38f));
        TMP_Text drawerLangTxt = CreateText(langDrawerBtn.transform, "LangLabel", "Switch Language (EN/ES/FR/DE)", 26, FontStyles.Bold, Color.white, new Vector2(28f, 0f), new Vector2(510f, 54f));
        drawerLangTxt.raycastTarget = false;

        // 6. Manual "CHECK FOR UPDATES" Button (with installed version/build code & '!' badge when optional update detected)
        Button checkUpdateBtn = CreatePillButton(drawer.transform, "BtnCheckForUpdates", "", new Color(0.07f, 0.25f, 0.34f, 1f), new Vector2(0f, 100f), new Vector2(624f, 112f), 29, OnManualCheckForUpdatesClicked);
        CreateOutline(checkUpdateBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f));
        CreateIcon(checkUpdateBtn.transform, "UpdateDownloadIcon", RoatanVisualAssets.IconDownloadUpdateSprite, RoatanVisualAssets.BrightGold, new Vector2(-246f, 0f), new Vector2(46f, 46f));
        TMP_Text checkUpdateTitle = CreateText(checkUpdateBtn.transform, "UpdateBtnTitle", "CHECK FOR UPDATES", 30, FontStyles.Bold, Color.white, new Vector2(26f, 20f), new Vector2(490f, 44f));
        checkUpdateTitle.raycastTarget = false;
        drawerUpdateVersionLabel = CreateText(
            checkUpdateBtn.transform,
            "UpdateBtnVersion",
            $"Installed: {RoatanAppUpdateService.GetInstalledVersionDisplay()} (Build {RoatanBuildConstants.ClientVersionCode})",
            21,
            FontStyles.Bold,
            new Color(0.82f, 0.94f, 0.97f),
            new Vector2(26f, -24f),
            new Vector2(490f, 34f));
        drawerUpdateVersionLabel.raycastTarget = false;
        drawerUpdateBadgeObj = CreateExclamationBadge(checkUpdateBtn.transform, "DrawerUpdateBadge", RoatanVisualAssets.NotificationCoral, new Vector2(1f, 1f), new Vector2(-8f, -6f), 40f);
        drawerUpdateBadgeObj.SetActive(false);

        drawerUpdateStatusBannerObj = CreateCard(drawer.transform, "DrawerUpdateStatusBanner", new Color(0.06f, 0.30f, 0.22f, 0.96f), new Vector2(0f, 10f), new Vector2(624f, 52f));
        drawerUpdateStatusBannerBg = drawerUpdateStatusBannerObj.GetComponent<Image>();
        drawerUpdateStatusLabel = CreateText(drawerUpdateStatusBannerObj.transform, "UpdateStatusTxt", "", 22, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(596f, 42f));
        drawerUpdateStatusBannerObj.SetActive(false);

        // 7. Enlarged Online Server Endpoint Configuration (Production / Tunnel / Localhost)
        GameObject serverCard = CreateCard(drawer.transform, "DrawerServerCard", new Color(0.06f, 0.19f, 0.27f, 0.96f), new Vector2(0f, -296f), new Vector2(624f, 490f));
        CreateOutline(serverCard.transform, new Color(0.32f, 0.56f, 0.64f, 0.55f));
        CreateIcon(serverCard.transform, "ServerGlobe", RoatanVisualAssets.IconGlobeSprite, RoatanVisualAssets.IslandGold, new Vector2(-224f, 204f), new Vector2(34f, 34f));
        CreateText(serverCard.transform, "ServerHdr", "ONLINE SERVER URL", 27, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(20f, 204f), new Vector2(480f, 42f));

        RoatanServerPreset[] presets = { RoatanServerPreset.Production, RoatanServerPreset.CustomTunnel, RoatanServerPreset.Localhost };
        string[] presetLabels = { "Production", "Tunnel", "Localhost" };
        float[] presetXs = { -196f, 0f, 196f };
        for (int i = 0; i < presets.Length; i++)
        {
            RoatanServerPreset capturedPreset = presets[i];
            Button presetBtn = CreatePillButton(serverCard.transform, $"DrawerPreset_{capturedPreset}", presetLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(presetXs[i], 132f), new Vector2(186f, 66f), 25, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                SelectDrawerServerPreset(capturedPreset);
            });
            CreateOutline(presetBtn.transform, new Color(0.32f, 0.44f, 0.56f, 0.45f));
            drawerServerPresetBtns[capturedPreset] = presetBtn.GetComponent<Image>();
        }

        drawerServerUrlInput = CreateInputField(serverCard.transform, "DrawerServerUrlInput", "https://...trycloudflare.com", RoatanOnlineController.GetSavedServerUrl(), new Vector2(0f, 42f), new Vector2(576f, 76f));
        drawerServerUrlInput.onValueChanged.AddListener(OnDrawerServerUrlChanged);

        drawerServerPreviewLabel = CreateText(serverCard.transform, "DrawerServerPreview", "", 21, FontStyles.Italic, new Color(0.78f, 0.94f, 0.98f), new Vector2(0f, -26f), new Vector2(576f, 46f));

        CreatePillButton(serverCard.transform, "BtnDrawerSaveServer", "Save Server URL", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -104f), new Vector2(576f, 76f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SaveDrawerServerUrl();
        });

        CreatePillButton(serverCard.transform, "BtnDrawerConnectOnline", "Save & Open Online", RoatanVisualAssets.BrightLagoon, new Vector2(0f, -192f), new Vector2(576f, 72f), 27, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (SaveDrawerServerUrl())
            {
                OpenOnlineScreen();
                onlineController?.ConnectConfiguredServer();
            }
        });

        RoatanOnlineController.ServerEndpointChanged -= SyncDrawerServerEndpointFromPrefs;
        RoatanOnlineController.ServerEndpointChanged += SyncDrawerServerEndpointFromPrefs;
        SyncDrawerServerEndpointFromPrefs();

        // 8. Isolated Sandbox Studio entry inside ROATAN MENU drawer
        Button drawerSandboxBtn = CreatePillButton(drawer.transform, "BtnDrawerSandboxStudio", "", RoatanVisualAssets.OrientationCardNavy, new Vector2(0f, -606f), new Vector2(624f, 92f), 31, OpenSandboxStudio);
        drawerSandboxBtnObj = drawerSandboxBtn.gameObject;
        CreateOutline(drawerSandboxBtn.transform, RoatanVisualAssets.OrientationGold);
        CreateIcon(drawerSandboxBtn.transform, "DrawerSandboxIcon", RoatanVisualAssets.IconDominoMiniSprite, RoatanVisualAssets.OrientationGold, new Vector2(-246f, 0f), new Vector2(44f, 44f));
        TMP_Text drawerSandboxTxt = CreateText(drawerSandboxBtn.transform, "SandboxDrawerLabel", "SANDBOX STUDIO", 31, FontStyles.Bold, RoatanVisualAssets.OrientationGold, new Vector2(24f, 0f), new Vector2(470f, 56f));
        drawerSandboxTxt.raycastTarget = false;
        drawerSandboxProBadgeObj = CreateGoldProBadge(drawerSandboxBtn.transform, new Vector2(244f, 0f), compact: true);
        drawerSandboxProBadgeObj.SetActive(false);

        utilityDrawerOverlay.SetActive(false);
    }

    private void SelectDrawerServerPreset(RoatanServerPreset preset)
    {
        drawerServerPreset = preset;
        string presetUrl = RoatanOnlineController.GetPresetUrl(preset);

        if (drawerServerUrlInput != null)
        {
            suppressDrawerServerEvents = true;
            drawerServerUrlInput.text = presetUrl;
            suppressDrawerServerEvents = false;
        }

        if (!string.IsNullOrWhiteSpace(presetUrl))
        {
            RoatanOnlineController.SaveServerEndpoint(preset, presetUrl);
        }
        else
        {
            RefreshDrawerServerPresetVisuals();
            UpdateDrawerServerPreview(presetUrl);
        }
    }

    private void OnDrawerServerUrlChanged(string newText)
    {
        if (suppressDrawerServerEvents) return;
        drawerServerPreset = RoatanOnlineController.DetectPresetForUrl(newText, RoatanServerPreset.CustomTunnel);
        RefreshDrawerServerPresetVisuals();
        UpdateDrawerServerPreview(newText);
    }

    private bool SaveDrawerServerUrl()
    {
        string raw = drawerServerUrlInput != null ? drawerServerUrlInput.text.Trim() : string.Empty;
        if (!RoatanOnlineController.TryResolveServerEndpoint(raw, out Uri wsUri, out string displayUrl, out bool isTcp, out string tcpHost, out int tcpPort, out bool tcpSsl, out string err))
        {
            if (drawerServerPreviewLabel != null)
            {
                drawerServerPreviewLabel.text = err;
                drawerServerPreviewLabel.color = RoatanVisualAssets.SunsetCoral;
            }
            return false;
        }

        RoatanServerPreset resolvedPreset = RoatanOnlineController.DetectPresetForUrl(displayUrl, drawerServerPreset);
        RoatanOnlineController.SaveServerEndpoint(resolvedPreset, displayUrl);
        if (drawerServerPreviewLabel != null)
        {
            drawerServerPreviewLabel.text = isTcp
                ? $"Saved: {(tcpSsl ? "tcps" : "tcp")}://{tcpHost}:{tcpPort}"
                : $"Saved: {wsUri}";
            drawerServerPreviewLabel.color = new Color(0.68f, 0.95f, 0.80f);
        }
        return true;
    }

    private void SyncDrawerServerEndpointFromPrefs()
    {
        drawerServerPreset = RoatanOnlineController.GetSavedPreset();
        string saved = RoatanOnlineController.GetSavedServerUrl();
        if (drawerServerUrlInput != null)
        {
            suppressDrawerServerEvents = true;
            drawerServerUrlInput.text = saved;
            suppressDrawerServerEvents = false;
        }
        RefreshDrawerServerPresetVisuals();
        UpdateDrawerServerPreview(saved);
    }

    private void RefreshDrawerServerPresetVisuals()
    {
        foreach (KeyValuePair<RoatanServerPreset, Image> kv in drawerServerPresetBtns)
        {
            if (kv.Value == null) continue;
            bool selected = kv.Key == drawerServerPreset;
            kv.Value.color = selected ? RoatanVisualAssets.IslandGold : new Color(0.14f, 0.22f, 0.28f, 1f);
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = selected ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
            }
        }
    }

    private void UpdateDrawerServerPreview(string rawUrl)
    {
        if (drawerServerPreviewLabel == null) return;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            drawerServerPreviewLabel.text = "Paste your Cloudflare Tunnel URL above";
            drawerServerPreviewLabel.color = new Color(0.75f, 0.90f, 0.94f);
            return;
        }

        if (RoatanOnlineController.TryResolveServerEndpoint(rawUrl, out Uri wsUri, out _, out bool isTcp, out string tcpHost, out int tcpPort, out bool tcpSsl, out string err))
        {
            drawerServerPreviewLabel.text = isTcp
                ? $"Endpoint: {(tcpSsl ? "tcps" : "tcp")}://{tcpHost}:{tcpPort}"
                : $"WSS/WS: {wsUri}";
            drawerServerPreviewLabel.color = new Color(0.68f, 0.95f, 0.80f);
        }
        else
        {
            drawerServerPreviewLabel.text = err;
            drawerServerPreviewLabel.color = RoatanVisualAssets.SunsetCoral;
        }
    }

    private Button CreateCompactModeCard(Transform parent, string name, string title, string subtitle, Vector2 pos, Vector2 size, Sprite leftIcon, System.Action onClick, out TMP_Text titleOut, out TMP_Text descOut, out Image outlineOut)
    {
        GameObject card = CreateCard(parent, name, new Color(0.08f, 0.16f, 0.24f, 0.94f), pos, size);
        outlineOut = CreateOutline(card.transform, new Color(0.95f, 0.74f, 0.24f, 0.75f));

        float textShiftX = leftIcon != null ? 24f : 0f;
        float textW = leftIcon != null ? size.x - 84f : size.x - 28f;
        if (leftIcon != null)
        {
            CreateIcon(card.transform, "CardIcon", leftIcon, RoatanVisualAssets.IslandGold, new Vector2(-size.x * 0.5f + 46f, 0f), new Vector2(54f, 54f));
        }

        titleOut = CreateText(card.transform, "Title", title, 31, FontStyles.Bold, Color.white, new Vector2(textShiftX, 20f), new Vector2(textW, 44f));
        titleOut.raycastTarget = false;
        descOut = CreateText(card.transform, "Desc", subtitle, 22, FontStyles.Normal, new Color(0.84f, 0.94f, 0.94f), new Vector2(textShiftX, -24f), new Vector2(textW, 36f));
        descOut.raycastTarget = false;

        Button btn = card.AddComponent<Button>();
        btn.targetGraphic = card.GetComponent<Image>();
        btn.onClick.AddListener(() => onClick?.Invoke());
        return btn;
    }

    private void BuildMatchScreen()
    {
        matchScreen = CreateStretchPanel(safeAreaRoot, "MatchScreen", Color.clear);

        GameObject topBar = new GameObject("TopHudBar");
        topBar.transform.SetParent(matchScreen.transform, false);
        RectTransform topRect = topBar.AddComponent<RectTransform>();
        topRect.anchorMin = new Vector2(0f, 1f);
        topRect.anchorMax = new Vector2(1f, 1f);
        topRect.pivot = new Vector2(0.5f, 1f);
        topRect.sizeDelta = new Vector2(0f, 110f);
        topRect.anchoredPosition = new Vector2(0f, -6f);

        Button backBtn = CreatePillButton(topBar.transform, "BtnBack", "", RoatanVisualAssets.DeepNavyCard, new Vector2(-426f, 0f), new Vector2(156f, 78f), 27, OpenOfflineMatchMenu);
        CreateOutline(backBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));
        CreateIcon(backBtn.transform, "MenuIcon", RoatanVisualAssets.IconMenuSprite, RoatanVisualAssets.BrightGold, new Vector2(-48f, 0f), new Vector2(28f, 28f));
        matchBackBtnLabel = CreateText(backBtn.transform, "MenuTxt", RoatanLocalization.T("menu_back"), 25, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(106f, 52f));
        matchBackBtnLabel.enableWordWrapping = false;
        matchBackBtnLabel.enableAutoSizing = true;
        matchBackBtnLabel.fontSizeMin = 18;
        matchBackBtnLabel.fontSizeMax = 25;
        matchBackBtnLabel.raycastTarget = false;

        GameObject pillCard = CreateCard(topBar.transform, "MatchHeaderCard", RoatanVisualAssets.DeepNavyCard, new Vector2(-62f, 0f), new Vector2(520f, 78f));
        pillCard.GetComponent<Image>().raycastTarget = false;
        CreateOutline(pillCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
        matchHeaderPill = CreateText(pillCard.transform, "HeaderText", "", 24, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(496f, 66f));
        matchHeaderPill.raycastTarget = false;

        Button settingsBtn = CreatePillButton(topBar.transform, "BtnMatchSettings", "", RoatanVisualAssets.DeepNavyCard, new Vector2(292f, 0f), new Vector2(166f, 78f), 24, OpenSettingsModal);
        CreateOutline(settingsBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));
        CreateIcon(settingsBtn.transform, "GearIco", RoatanVisualAssets.IconGearSprite, RoatanVisualAssets.BrightGold, new Vector2(-54f, 0f), new Vector2(32f, 32f));
        matchFitBtnLabel = CreateText(settingsBtn.transform, "SettingsTxt", RoatanLocalization.T("settings"), 24, FontStyles.Bold, Color.white, new Vector2(20f, 0f), new Vector2(114f, 52f));
        matchFitBtnLabel.enableWordWrapping = false;
        matchFitBtnLabel.enableAutoSizing = true;
        matchFitBtnLabel.fontSizeMin = 18;
        matchFitBtnLabel.fontSizeMax = 24;
        matchFitBtnLabel.raycastTarget = false;

        Button sfxBtn = CreatePillButton(topBar.transform, "BtnMatchSfx", "SFX", RoatanVisualAssets.DeepNavyCard, new Vector2(444f, 0f), new Vector2(120f, 78f), 25, () =>
        {
            RoatanSoundFX.Instance?.ToggleMute();
            RoatanSoundFX.Instance?.PlayTap();
            RefreshSoundLabels();
        });
        CreateOutline(sfxBtn.transform, new Color(0.32f, 0.48f, 0.62f, 0.50f));
        matchSoundBtnLabel = sfxBtn.GetComponentInChildren<TMP_Text>();

        // Board Viewport
        GameObject boardViewportObj = new GameObject("BoardViewport");
        boardViewportObj.transform.SetParent(matchScreen.transform, false);
        RectTransform vpRect = boardViewportObj.AddComponent<RectTransform>();
        vpRect.anchorMin = new Vector2(0f, 0f);
        vpRect.anchorMax = new Vector2(1f, 1f);
        vpRect.offsetMin = new Vector2(10f, 365f);
        vpRect.offsetMax = new Vector2(-10f, -128f);
        boardViewportObj.AddComponent<RectMask2D>();

        boardView = boardViewportObj.AddComponent<RoatanBoardView>();
        boardView.Initialize(vpRect, uiFont);
        boardView.SetSafeMargins(left: 44f, right: 44f, top: 230f, bottom: 136f);
        boardView.EndSlotClicked += OnBoardEndSlotClicked;
        boardView.EmptyFeltTapped += OnOfflineEmptyFeltTapped;

        // Compact Upper-Flank Opponent Nameplates (clear of central domino snake, raycastTarget = false on labels)
        opponentSeats.Add(CreateOpponentSeat(matchScreen.transform, "SeatTop", new Vector2(0.5f, 1f), new Vector2(0f, -158f), new Vector2(312f, 86f)));
        opponentSeats.Add(CreateOpponentSeat(matchScreen.transform, "SeatLeft", new Vector2(0f, 1f), new Vector2(120f, -222f), new Vector2(224f, 86f)));
        opponentSeats.Add(CreateOpponentSeat(matchScreen.transform, "SeatRight", new Vector2(1f, 1f), new Vector2(-120f, -222f), new Vector2(224f, 86f)));

        // Compact Human Passed-Suit Pip Strip (just above bottom hand dock on right edge)
        GameObject hPassObj = new GameObject("HumanPassedPipsRow");
        hPassObj.transform.SetParent(matchScreen.transform, false);
        humanPassedPipsRow = hPassObj.AddComponent<RectTransform>();
        humanPassedPipsRow.anchorMin = new Vector2(1f, 0f);
        humanPassedPipsRow.anchorMax = new Vector2(1f, 0f);
        humanPassedPipsRow.pivot = new Vector2(1f, 0f);
        humanPassedPipsRow.anchoredPosition = new Vector2(-24f, 524f);
        humanPassedPipsRow.sizeDelta = new Vector2(220f, 30f);
        HorizontalLayoutGroup hpHlg = hPassObj.AddComponent<HorizontalLayoutGroup>();
        hpHlg.childAlignment = TextAnchor.MiddleRight;
        hpHlg.spacing = 4f;
        hpHlg.childControlWidth = false;
        hpHlg.childControlHeight = false;
        hPassObj.SetActive(false);

        // Enlarged Floating Turn Prompt / Status Banner
        GameObject statusCard = CreateCard(matchScreen.transform, "StatusBanner", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(980f, 76f));
        statusCard.GetComponent<Image>().raycastTarget = false;
        CreateOutline(statusCard.transform, new Color(0.28f, 0.44f, 0.56f, 0.55f));
        RectTransform statusRect = statusCard.GetComponent<RectTransform>();
        statusRect.anchorMin = new Vector2(0.5f, 0f);
        statusRect.anchorMax = new Vector2(0.5f, 0f);
        statusRect.pivot = new Vector2(0.5f, 0f);
        statusRect.anchoredPosition = new Vector2(0f, 344f);
        matchStatusBanner = CreateText(statusCard.transform, "StatusText", "", 28, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(940f, 62f));
        matchStatusBanner.raycastTarget = false;

        // Enlarged Floating Draw / Pass Action Button
        actionButton = CreatePillButton(matchScreen.transform, "BtnDrawOrPass", "Draw Tile", RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(440f, 96f), 36, OnActionButtonClicked);
        RectTransform actRect = actionButton.GetComponent<RectTransform>();
        actRect.anchorMin = new Vector2(1f, 0f);
        actRect.anchorMax = new Vector2(1f, 0f);
        actRect.pivot = new Vector2(1f, 0f);
        actRect.anchoredPosition = new Vector2(-24f, 434f);
        actionButtonLabel = actionButton.GetComponentInChildren<TMP_Text>();
        actionButtonLabel.color = new Color(0.08f, 0.10f, 0.13f, 1f);
        actionButton.gameObject.SetActive(false);

        // Dedicated SLAM Button (appears centered above status bar when a valid playable tile is selected)
        slamButton = CreatePillButton(matchScreen.transform, "BtnSlamTile", "SLAM TILE!", RoatanVisualAssets.SunsetCoral, Vector2.zero, new Vector2(326f, 90f), 32, OnSlamButtonClicked);
        CreateOutline(slamButton.transform, new Color(1f, 0.80f, 0.70f, 0.62f));
        RectTransform slamRect = slamButton.GetComponent<RectTransform>();
        slamRect.anchorMin = new Vector2(0.5f, 0f);
        slamRect.anchorMax = new Vector2(0.5f, 0f);
        slamRect.pivot = new Vector2(0.5f, 0f);
        slamRect.anchoredPosition = new Vector2(0f, 434f);
        slamButton.gameObject.SetActive(false);

        // Fast-Access Anti-Cheating Table Talk / Quick-Emote Wheel Button
        emoteWheelBtn = CreatePillButton(matchScreen.transform, "BtnTableTalk", "", RoatanVisualAssets.DarkTealButton, Vector2.zero, new Vector2(236f, 78f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            tableTalkUI?.ToggleEmoteWheel();
        });
        CreateOutline(emoteWheelBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.65f));
        CreateIcon(emoteWheelBtn.transform, "TalkIcon", RoatanVisualAssets.IconChatSprite, RoatanVisualAssets.IslandGold, new Vector2(-80f, 0f), new Vector2(32f, 32f));
        TMP_Text talkLbl = CreateText(emoteWheelBtn.transform, "TalkLabel", "Table Talk", 25, FontStyles.Bold, Color.white, new Vector2(22f, 0f), new Vector2(160f, 54f));
        talkLbl.raycastTarget = false;
        RectTransform emoteRect = emoteWheelBtn.GetComponent<RectTransform>();
        emoteRect.anchorMin = new Vector2(1f, 0f);
        emoteRect.anchorMax = new Vector2(1f, 0f);
        emoteRect.pivot = new Vector2(1f, 0f);
        emoteRect.anchoredPosition = new Vector2(-24f, 540f);

        // Compact Clock-Only Turn Timer Pill (zero overlap with SLAM TILE! or Pass)
        humanTimerBadgeObj = CreateCard(matchScreen.transform, "HumanTurnTimerBadge", new Color(0.08f, 0.34f, 0.38f, 0.96f), Vector2.zero, new Vector2(138f, 74f));
        humanTimerBadgeOutline = CreateOutline(humanTimerBadgeObj.transform, new Color(0.42f, 0.82f, 0.86f, 0.55f));
        RectTransform timerRect = humanTimerBadgeObj.GetComponent<RectTransform>();
        timerRect.anchorMin = new Vector2(0f, 0f);
        timerRect.anchorMax = new Vector2(0f, 0f);
        timerRect.pivot = new Vector2(0f, 0f);
        timerRect.anchoredPosition = new Vector2(24f, 442f);
        humanTimerBadgeBg = humanTimerBadgeObj.GetComponent<Image>();
        humanTimerBadgeBg.raycastTarget = false;
        CreateIcon(humanTimerBadgeObj.transform, "ClockIcon", RoatanVisualAssets.IconClockSprite, Color.white, new Vector2(-33f, 0f), new Vector2(34f, 34f));
        humanTimerLabel = CreateText(humanTimerBadgeObj.transform, "TimerText", "10s", 30, FontStyles.Bold, Color.white, new Vector2(22f, 0f), new Vector2(76f, 52f));
        humanTimerLabel.enableWordWrapping = false;
        humanTimerLabel.raycastTarget = false;
        humanTimerBadgeObj.SetActive(false);

        // "Bot Auto-Playing" Avatar/HUD Indicator + Instant "Resume Control" Banner
        humanBotIndicatorObj = CreateCard(matchScreen.transform, "BotAutoPlayingBadge", new Color(0.58f, 0.22f, 0.14f, 0.96f), Vector2.zero, new Vector2(290f, 58f));
        humanBotIndicatorObj.GetComponent<Image>().raycastTarget = false;
        RectTransform botIndRect = humanBotIndicatorObj.GetComponent<RectTransform>();
        botIndRect.anchorMin = new Vector2(0f, 0f);
        botIndRect.anchorMax = new Vector2(0f, 0f);
        botIndRect.pivot = new Vector2(0f, 0f);
        botIndRect.anchoredPosition = new Vector2(24f, 518f);
        humanBotIndicatorLabel = CreateText(humanBotIndicatorObj.transform, "BotIndText", "Bot Auto-Playing", 22, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(270f, 46f));
        humanBotIndicatorLabel.raycastTarget = false;
        humanBotIndicatorObj.SetActive(false);

        resumeControlBtn = CreatePillButton(matchScreen.transform, "BtnResumeControl", "Resume Control (Tap Here or Any Tile)", RoatanVisualAssets.PalmGreen, Vector2.zero, new Vector2(610f, 76f), 25, ReclaimHumanControl);
        RectTransform resumeRect = resumeControlBtn.GetComponent<RectTransform>();
        resumeRect.anchorMin = new Vector2(0.5f, 0f);
        resumeRect.anchorMax = new Vector2(0.5f, 0f);
        resumeRect.pivot = new Vector2(0.5f, 0f);
        resumeRect.anchoredPosition = new Vector2(0f, 420f);
        resumeControlBtn.gameObject.SetActive(false);

        // Attach Table Talk UI (Emote Wheel, Speech Bubbles, Celebratory Banners, Call Your Padna Modal)
        tableTalkUI = matchScreen.AddComponent<RoatanTableTalkUI>();
        tableTalkUI.Initialize(matchScreen.transform, uiFont, phrase =>
        {
            UpdateStatusBanner($"You called: \"{phrase}\"");
        });

        // Attach Blocked-Board Pip Reveal Overlay
        pipRevealOverlay = matchScreen.AddComponent<RoatanBlockedPipRevealOverlay>();
        pipRevealOverlay.Initialize(matchScreen.transform, uiFont);

        // Bottom Wood-Rimmed Player Hand Tray
        GameObject handDock = new GameObject("HandDock");
        handDock.transform.SetParent(matchScreen.transform, false);
        RectTransform dockRect = handDock.AddComponent<RectTransform>();
        dockRect.anchorMin = new Vector2(0f, 0f);
        dockRect.anchorMax = new Vector2(1f, 0f);
        dockRect.pivot = new Vector2(0.5f, 0f);
        dockRect.sizeDelta = new Vector2(0f, 330f);
        dockRect.anchoredPosition = Vector2.zero;

        Image dockImg = handDock.AddComponent<Image>();
        dockImg.sprite = RoatanVisualAssets.WoodFrameSprite;
        offlineHandDockImg = dockImg;

        GameObject scrollObj = new GameObject("HandScroll");
        scrollObj.transform.SetParent(handDock.transform, false);
        RectTransform scrollRectTransform = scrollObj.AddComponent<RectTransform>();
        scrollRectTransform.anchorMin = Vector2.zero;
        scrollRectTransform.anchorMax = Vector2.one;
        scrollRectTransform.offsetMin = new Vector2(18f, 16f);
        scrollRectTransform.offsetMax = new Vector2(-18f, -16f);
        scrollObj.AddComponent<RectMask2D>();
        handScrollViewport = scrollRectTransform;

        ScrollRect scroll = scrollObj.AddComponent<ScrollRect>();
        scroll.horizontal = true;
        scroll.vertical = false;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        handScrollRect = scroll;

        GameObject contentObj = new GameObject("HandContent");
        contentObj.transform.SetParent(scrollObj.transform, false);
        handContainer = contentObj.AddComponent<RectTransform>();
        handContainer.anchorMin = new Vector2(0.5f, 0.5f);
        handContainer.anchorMax = new Vector2(0.5f, 0.5f);
        handContainer.pivot = new Vector2(0.5f, 0.5f);
        handContainer.sizeDelta = new Vector2(960f, 290f);

        HorizontalLayoutGroup hlg = contentObj.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 14f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.padding = new RectOffset(20, 20, 10, 10);
        handLayoutGroup = hlg;

        ContentSizeFitter fitter = contentObj.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        scroll.content = handContainer;
        scroll.viewport = scrollRectTransform;

        // Offline Match Paused Banner Overlay (covers gameplay area while leaving top HUD bar accessible)
        offlinePausedBannerOverlay = new GameObject("OfflinePausedBannerOverlay");
        offlinePausedBannerOverlay.transform.SetParent(matchScreen.transform, false);
        RectTransform pauseRootRect = offlinePausedBannerOverlay.AddComponent<RectTransform>();
        pauseRootRect.anchorMin = Vector2.zero;
        pauseRootRect.anchorMax = Vector2.one;
        pauseRootRect.offsetMin = Vector2.zero;
        pauseRootRect.offsetMax = new Vector2(0f, -118f);
        Image pauseScrim = offlinePausedBannerOverlay.AddComponent<Image>();
        pauseScrim.color = new Color(0.02f, 0.06f, 0.11f, 0.76f);

        GameObject pauseCard = CreateCard(offlinePausedBannerOverlay.transform, "PausedCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, 50f), new Vector2(820f, 446f));
        CreateOutline(pauseCard.transform, RoatanVisualAssets.BrightGold);

        GameObject pauseBadge = CreateCard(pauseCard.transform, "PausedBadge", new Color(0.46f, 0.30f, 0.06f, 0.98f), new Vector2(0f, 152f), new Vector2(360f, 54f));
        CreateOutline(pauseBadge.transform, RoatanVisualAssets.BrightGold);
        CreateIcon(pauseBadge.transform, "PausedClock", RoatanVisualAssets.IconClockSprite, RoatanVisualAssets.BrightGold, new Vector2(-132f, 0f), new Vector2(28f, 28f));
        CreateText(pauseBadge.transform, "PausedBadgeTxt", "OFFLINE MATCH", 22, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(18f, 0f), new Vector2(260f, 40f));

        CreateText(pauseCard.transform, "PausedTitle", "MATCH PAUSED", 48, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 74f), new Vector2(740f, 68f));
        CreateText(pauseCard.transform, "PausedSubtitle", "Turn timer frozen • Bot turns paused", 25, FontStyles.Normal, new Color(0.82f, 0.93f, 0.96f), new Vector2(0f, 10f), new Vector2(740f, 44f));

        Button resumePausedBtn = CreatePillButton(pauseCard.transform, "BtnResumeFromPause", "Resume Match", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -84f), new Vector2(600f, 96f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SetOfflineMatchPaused(false);
        });
        CreateOutline(resumePausedBtn.transform, RoatanVisualAssets.BrightGold);

        Button openMenuFromPauseBtn = CreatePillButton(pauseCard.transform, "BtnMenuFromPause", "Match Menu", RoatanVisualAssets.DarkTealButton, new Vector2(0f, -180f), new Vector2(600f, 70f), 27, OpenOfflineMatchMenu);
        CreateOutline(openMenuFromPauseBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));

        offlinePausedBannerOverlay.SetActive(false);

        matchScreen.SetActive(false);
    }

    private void BuildHowToPlayModal()
    {
        howToPlayModal = CreateStretchPanel(safeAreaRoot, "HowToPlayModal", new Color(0f, 0f, 0f, 0.78f));

        GameObject card = CreateCard(howToPlayModal.transform, "RulesCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(940f, 1140f));
        CreateText(card.transform, "RulesTitle", "HOW TO PLAY — ROATAN RULES", 38, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 488f), new Vector2(860f, 60f));

        // 4 Rule Tabs: Six-Lov | Two-Best | Cut-Throat | Game Bruk
        string[] tabs = { "Six-Lov", "Two-Best", "Cut-Throat", "Game Bruk" };
        float[] tabXs = { -324f, -108f, 108f, 324f };
        for (int i = 0; i < tabs.Length; i++)
        {
            string tabName = tabs[i];
            Button tb = CreatePillButton(card.transform, $"RulesTab_{tabName}", tabName, new Color(0.14f, 0.22f, 0.28f, 1f), new Vector2(tabXs[i], 392f), new Vector2(206f, 68f), 23, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                SelectRulesTab(tabName);
            });
            rulesTabImages[tabName] = tb.GetComponent<Image>();
        }

        GameObject bodyCard = CreateCard(card.transform, "RulesBodyCard", new Color(0.06f, 0.16f, 0.22f, 0.92f), new Vector2(0f, -15f), new Vector2(860f, 690f));
        rulesBodyLabel = CreateText(bodyCard.transform, "RulesBody", "", 27, FontStyles.Normal, Color.white, Vector2.zero, new Vector2(800f, 630f));
        rulesBodyLabel.alignment = TextAlignmentOptions.TopLeft;

        Button gotItBtn = CreatePillButton(card.transform, "BtnCloseRules", RoatanLocalization.T("got_it"), RoatanVisualAssets.PalmGreen, new Vector2(0f, -468f), new Vector2(380f, 92f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            howToPlayModal.SetActive(false);
        });
        rulesGotItLabel = gotItBtn.GetComponentInChildren<TMP_Text>();

        SelectRulesTab("Six-Lov");
        howToPlayModal.SetActive(false);
    }

    private void SelectRulesTab(string tabName)
    {
        activeRulesTab = tabName;
        foreach (KeyValuePair<string, Image> kv in rulesTabImages)
        {
            bool active = kv.Key == tabName;
            kv.Value.color = active ? RoatanVisualAssets.IslandGold : new Color(0.14f, 0.22f, 0.28f, 1f);
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = active ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
            }
        }

        if (rulesBodyLabel == null) return;
        switch (tabName)
        {
            case "Six-Lov":
                rulesBodyLabel.text =
                    "<b>SIX-LOV (2v2 PARTNERS)</b>\n\n" +
                    "• <b>Goal:</b> First partnership to win <b>6 consecutive hands (6–0)</b> wins the match.\n\n" +
                    "• <b>Call Your Padna:</b> After winning a hand and dealing the next round's tiles, choose <b>Pose Myself</b> or <b>Pass Pose to Padna</b> within 25 seconds. Tap <b>View Hand</b> to inspect your tiles first; the chosen poser opens Turn 1 with any tile.\n\n" +
                    "• <b>1-1 Playoff Toggle:</b> Optional table rule where a trailing win at 1–0 moves to 1–1; the winner of 1–1 jumps straight to 2–0.\n\n" +
                    "• <b>Controls:</b> Tap a glowing tile to place, flick down or tap <b>SLAM</b> for a heavy table impact, and drag/pinch to pan or zoom.";
                break;
            case "Two-Best":
                rulesBodyLabel.text =
                    "<b>TWO-BEST (QUICK BEST OF 3)</b>\n\n" +
                    "• <b>Players:</b> Play <b>1v1</b> head-to-head or <b>2v2</b> partners.\n\n" +
                    "• <b>Goal:</b> First player or pair to reach <b>2 hand wins</b> wins the match.\n\n" +
                    "• <b>No Break Rule:</b> Wins do not have to be consecutive — a 1–1 tie goes straight to a deciding 3rd hand!\n\n" +
                    "• <b>1v1 Dealing:</b> Each player gets 7 tiles (never 14). In Blocked mode the remaining 14 stay face-down; in Draw mode they form the boneyard.";
                break;
            case "Cut-Throat":
                rulesBodyLabel.text =
                    "<b>CUT-THROAT (FREE-FOR-ALL)</b>\n\n" +
                    "• <b>Players:</b> 2, 3, or 4 players — every player for themselves (no partners).\n\n" +
                    "• <b>Goal:</b> First individual player to reach <b>6 hand wins</b> wins and \"Cut-Throats\" anyone still at 0 wins!\n\n" +
                    "• <b>3-Player Blocked Deck:</b> The [0|0] double blank is removed (27 tiles), dealing 9 tiles each.\n\n" +
                    "• <b>Cut-Throat Break:</b> Wins keep stacking while at least one player sits at 0. Once every player scores 1+, all scores reset to 0!";
                break;
            default:
                rulesBodyLabel.text =
                    "<b>GAME BRUK (THE BREAK) & TABLE RULES</b>\n\n" +
                    "• <b>Six-Lov Break:</b> If the trailing team wins while opponents hold 1–5 points, <b>Game Bruk!</b> triggers — scores reset to 0–0 and [6|6] must pose next.\n\n" +
                    "• <b>Blocked Board (Trancado):</b> All hands flip face-up! Lowest individual pip count wins. Opposing ties are a Draw (0 pts, same poser repeats).\n\n" +
                    "• <b>Pass-Suit Icons:</b> Small muted pip badges under each player's nameplate track suits they have already passed on this hand.\n\n" +
                    "• <b>Timers:</b> 10s turn timer (3 strikes = Bot Auto-Play, tap any tile to reclaim) and 5s no-penalty Auto-Pass.";
                break;
        }
    }

    private void BuildRoundSummaryOverlay()
    {
        roundSummaryOverlay = CreateStretchPanel(safeAreaRoot, "RoundSummaryOverlay", new Color(0f, 0f, 0f, 0.80f));

        // High-contrast Deep Navy/Teal Modal Card with Crisp Gold Border (matches ROATAN MENU)
        GameObject card = CreateCard(roundSummaryOverlay.transform, "SummaryCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(856f, 820f));
        summaryCardRect = card.GetComponent<RectTransform>();

        summaryCardOutline = CreateOutline(card.transform, RoatanVisualAssets.BrightGold);
        summaryCardOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        VerticalLayoutGroup cardVlg = card.AddComponent<VerticalLayoutGroup>();
        cardVlg.padding = new RectOffset(36, 36, 34, 32);
        cardVlg.spacing = 16f;
        cardVlg.childAlignment = TextAnchor.UpperCenter;
        cardVlg.childControlWidth = true;
        cardVlg.childControlHeight = false;
        cardVlg.childForceExpandWidth = true;
        cardVlg.childForceExpandHeight = false;

        ContentSizeFitter cardFitter = card.AddComponent<ContentSizeFitter>();
        cardFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        cardFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 1. Styled Header Section (Circular Gold-Rimmed Trophy Emblem + Bold Title + Gold Hairline)
        GameObject headerObj = new GameObject("SummaryHeader");
        headerObj.transform.SetParent(card.transform, false);
        headerObj.AddComponent<RectTransform>().sizeDelta = new Vector2(784f, 150f);
        LayoutElement headerLe = headerObj.AddComponent<LayoutElement>();
        headerLe.preferredHeight = 150f;

        GameObject emblemObj = new GameObject("TrophyEmblem");
        emblemObj.transform.SetParent(headerObj.transform, false);
        RectTransform emblemRect = emblemObj.AddComponent<RectTransform>();
        emblemRect.anchoredPosition = new Vector2(0f, 34f);
        emblemRect.sizeDelta = new Vector2(82f, 82f);
        summaryTrophyDiscBg = emblemObj.AddComponent<Image>();
        summaryTrophyDiscBg.sprite = RoatanVisualAssets.CircleSprite;
        summaryTrophyDiscBg.color = new Color(0.07f, 0.30f, 0.28f, 1f);
        summaryTrophyDiscBg.raycastTarget = false;

        GameObject ringObj = new GameObject("TrophyRing");
        ringObj.transform.SetParent(emblemObj.transform, false);
        RectTransform ringRect = ringObj.AddComponent<RectTransform>();
        ringRect.anchorMin = Vector2.zero;
        ringRect.anchorMax = Vector2.one;
        ringRect.offsetMin = new Vector2(-3f, -3f);
        ringRect.offsetMax = new Vector2(3f, 3f);
        summaryTrophyRing = ringObj.AddComponent<Image>();
        summaryTrophyRing.sprite = RoatanVisualAssets.CircleOutlineSprite;
        summaryTrophyRing.color = RoatanVisualAssets.BrightGold;
        summaryTrophyRing.raycastTarget = false;

        summaryTrophyIcon = CreateIcon(emblemObj.transform, "TrophyIcon", RoatanVisualAssets.IconTrophySprite, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(46f, 46f));

        summaryTitleLabel = CreateText(headerObj.transform, "SummaryTitle", "ROUND OVER", 40, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, -38f), new Vector2(776f, 58f));
        summaryTitleLabel.enableWordWrapping = false;
        summaryTitleLabel.enableAutoSizing = true;
        summaryTitleLabel.fontSizeMin = 26;
        summaryTitleLabel.fontSizeMax = 42;
        summaryTitleLabel.outlineWidth = 0.14f;
        summaryTitleLabel.outlineColor = new Color32(6, 16, 24, 255);
        summaryTitleLabel.raycastTarget = false;

        GameObject dividerObj = new GameObject("HeaderDivider");
        dividerObj.transform.SetParent(headerObj.transform, false);
        RectTransform divRect = dividerObj.AddComponent<RectTransform>();
        divRect.anchoredPosition = new Vector2(0f, -72f);
        divRect.sizeDelta = new Vector2(680f, 2f);
        Image divImg = dividerObj.AddComponent<Image>();
        divImg.color = new Color(0.95f, 0.74f, 0.24f, 0.34f);
        divImg.raycastTarget = false;

        // 2. Round Summary Reason Pill Badge
        GameObject reasonPill = CreateCard(card.transform, "SummaryReasonPill", new Color(0.05f, 0.22f, 0.30f, 0.96f), Vector2.zero, new Vector2(784f, 68f));
        summaryReasonPillBg = reasonPill.GetComponent<Image>();
        summaryReasonPillBg.raycastTarget = false;
        summaryReasonPillLayout = reasonPill.AddComponent<LayoutElement>();
        summaryReasonPillLayout.preferredHeight = 68f;
        summaryReasonPillOutline = CreateOutline(reasonPill.transform, new Color(0.22f, 0.64f, 0.72f, 0.58f));
        summaryReasonPillOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        summaryReasonLabel = CreateText(reasonPill.transform, "ReasonText", "", 24, FontStyles.Bold, RoatanVisualAssets.IvoryTile, Vector2.zero, Vector2.zero);
        RectTransform reasonTxtRect = summaryReasonLabel.GetComponent<RectTransform>();
        reasonTxtRect.anchorMin = Vector2.zero;
        reasonTxtRect.anchorMax = Vector2.one;
        reasonTxtRect.offsetMin = new Vector2(20f, 8f);
        reasonTxtRect.offsetMax = new Vector2(-20f, -8f);
        summaryReasonLabel.enableAutoSizing = true;
        summaryReasonLabel.fontSizeMin = 18;
        summaryReasonLabel.fontSizeMax = 24;
        summaryReasonLabel.raycastTarget = false;

        // 3. Structured Player / Team Standing Rows
        summaryStandingsHeaderLabel = CreateText(card.transform, "StandingsHeading", "PLAYER STANDINGS", 21, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(784f, 28f));
        summaryStandingsHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
        summaryStandingsHeaderLabel.raycastTarget = false;
        summaryStandingsHeaderLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;

        GameObject standingsListObj = new GameObject("StandingsList");
        standingsListObj.transform.SetParent(card.transform, false);
        standingsListObj.AddComponent<RectTransform>().sizeDelta = new Vector2(784f, 200f);
        VerticalLayoutGroup listVlg = standingsListObj.AddComponent<VerticalLayoutGroup>();
        listVlg.spacing = 12f;
        listVlg.childAlignment = TextAnchor.UpperCenter;
        listVlg.childControlWidth = true;
        listVlg.childControlHeight = false;
        listVlg.childForceExpandWidth = true;
        listVlg.childForceExpandHeight = false;
        ContentSizeFitter listFitter = standingsListObj.AddComponent<ContentSizeFitter>();
        listFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        listFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        summaryStandingsContainer = standingsListObj.transform;

        // Subtle spacing before action buttons
        GameObject btnSpacer = new GameObject("ActionsSpacer");
        btnSpacer.transform.SetParent(card.transform, false);
        btnSpacer.AddComponent<RectTransform>().sizeDelta = new Vector2(10f, 6f);
        btnSpacer.AddComponent<LayoutElement>().preferredHeight = 6f;

        // 4. High-Contrast Action Buttons (matching ROATAN MENU touch targets & framing)
        summaryNextBtn = CreatePillButton(card.transform, "BtnNextRound", "Next Round", RoatanVisualAssets.VibrantGreen, Vector2.zero, new Vector2(784f, 96f), 34, BeginRound);
        summaryNextBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 96f;
        summaryNextBtnOutline = CreateOutline(summaryNextBtn.transform, new Color(0.95f, 0.78f, 0.28f, 0.85f));
        summaryNextBtnLabel = summaryNextBtn.GetComponentInChildren<TMP_Text>();
        if (summaryNextBtnLabel != null)
        {
            RectTransform nxtLblRect = summaryNextBtnLabel.GetComponent<RectTransform>();
            nxtLblRect.anchorMin = Vector2.zero;
            nxtLblRect.anchorMax = Vector2.one;
            nxtLblRect.offsetMin = new Vector2(84f, 6f);
            nxtLblRect.offsetMax = new Vector2(-84f, -6f);
        }
        Image nextPlayIcon = CreateIcon(summaryNextBtn.transform, "NextPlayIcon", RoatanVisualAssets.IconPlaySprite, new Color(0.88f, 0.98f, 0.88f, 1f), Vector2.zero, new Vector2(36f, 36f));
        RectTransform nextPlayRect = nextPlayIcon.GetComponent<RectTransform>();
        nextPlayRect.anchorMin = new Vector2(0f, 0.5f);
        nextPlayRect.anchorMax = new Vector2(0f, 0.5f);
        nextPlayRect.pivot = new Vector2(0.5f, 0.5f);
        nextPlayRect.anchoredPosition = new Vector2(54f, 0f);

        // Secondary CTA (shown ONLY on Break / Match Over): "New Match"
        summaryNewMatchBtn = CreatePillButton(card.transform, "BtnSummaryNewMatch", "New Match", RoatanVisualAssets.BrightLagoon, Vector2.zero, new Vector2(784f, 84f), 30, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            ShowHomeScreen();
        });
        summaryNewMatchBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 84f;
        CreateOutline(summaryNewMatchBtn.transform, new Color(0.48f, 0.90f, 0.94f, 0.72f));
        summaryNewMatchBtnLabel = summaryNewMatchBtn.GetComponentInChildren<TMP_Text>();
        if (summaryNewMatchBtnLabel != null)
        {
            RectTransform nmLblRect = summaryNewMatchBtnLabel.GetComponent<RectTransform>();
            nmLblRect.anchorMin = Vector2.zero;
            nmLblRect.anchorMax = Vector2.one;
            nmLblRect.offsetMin = new Vector2(40f, 6f);
            nmLblRect.offsetMax = new Vector2(-40f, -6f);
        }
        summaryNewMatchBtn.gameObject.SetActive(false);

        // Leave button (always visible, styled like ROATAN MENU dark-teal framed button)
        Button menuBtn = CreatePillButton(card.transform, "BtnSummaryMenu", "Leave", RoatanVisualAssets.DarkTealButton, Vector2.zero, new Vector2(784f, 82f), 29, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            ShowHomeScreen();
        });
        menuBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 82f;
        CreateOutline(menuBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        summaryMenuBtnLabel = menuBtn.GetComponentInChildren<TMP_Text>();
        if (summaryMenuBtnLabel != null)
        {
            RectTransform menuLblRect = summaryMenuBtnLabel.GetComponent<RectTransform>();
            menuLblRect.anchorMin = Vector2.zero;
            menuLblRect.anchorMax = Vector2.one;
            menuLblRect.offsetMin = new Vector2(84f, 6f);
            menuLblRect.offsetMax = new Vector2(-84f, -6f);
        }
        Image exitIcon = CreateIcon(menuBtn.transform, "LeaveDoorIcon", RoatanVisualAssets.IconDoorExitSprite, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(32f, 32f));
        RectTransform exitRect = exitIcon.GetComponent<RectTransform>();
        exitRect.anchorMin = new Vector2(0f, 0.5f);
        exitRect.anchorMax = new Vector2(0f, 0.5f);
        exitRect.pivot = new Vector2(0.5f, 0.5f);
        exitRect.anchoredPosition = new Vector2(54f, 0f);

        roundSummaryOverlay.SetActive(false);
    }

    // ==================== APP VERSION UPDATE MODAL & MENU FLOW ====================

    private void BuildAppUpdateModal()
    {
        appUpdateModal = CreateStretchPanel(safeAreaRoot, "AppUpdateModal", new Color(0f, 0f, 0f, 0.84f));

        GameObject card = CreateCard(appUpdateModal.transform, "UpdateCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(956f, 1080f));
        appUpdateModalOutline = CreateOutline(card.transform, RoatanVisualAssets.BrightGold);

        // Top Circular Icon Emblem
        GameObject badgeObj = new GameObject("UpdateEmblem");
        badgeObj.transform.SetParent(card.transform, false);
        RectTransform badgeRect = badgeObj.AddComponent<RectTransform>();
        badgeRect.anchoredPosition = new Vector2(0f, 422f);
        badgeRect.sizeDelta = new Vector2(126f, 126f);
        appUpdateBadgeDiscImg = badgeObj.AddComponent<Image>();
        appUpdateBadgeDiscImg.sprite = RoatanVisualAssets.CircleSprite;
        appUpdateBadgeDiscImg.color = new Color(0.08f, 0.36f, 0.42f, 1f);
        appUpdateBadgeDiscImg.raycastTarget = false;

        GameObject emblemRing = new GameObject("EmblemRing");
        emblemRing.transform.SetParent(badgeObj.transform, false);
        RectTransform erRect = emblemRing.AddComponent<RectTransform>();
        erRect.anchorMin = Vector2.zero;
        erRect.anchorMax = Vector2.one;
        erRect.offsetMin = new Vector2(-4f, -4f);
        erRect.offsetMax = new Vector2(4f, 4f);
        Image erImg = emblemRing.AddComponent<Image>();
        erImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        erImg.color = RoatanVisualAssets.BrightGold;
        erImg.raycastTarget = false;

        CreateIcon(badgeObj.transform, "DownloadIcon", RoatanVisualAssets.IconDownloadUpdateSprite, Color.white, Vector2.zero, new Vector2(68f, 68f));

        appUpdateTitleLabel = CreateText(card.transform, "UpdateTitle", "UPDATE AVAILABLE", 44, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 304f), new Vector2(880f, 64f));

        GameObject verPill = CreateCard(card.transform, "VersionComparisonPill", new Color(0.05f, 0.22f, 0.30f, 0.96f), new Vector2(0f, 214f), new Vector2(860f, 70f));
        CreateOutline(verPill.transform, new Color(0.24f, 0.60f, 0.68f, 0.55f));
        appUpdateVersionLabel = CreateText(verPill.transform, "VersionText", "", 25, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(820f, 52f));

        GameObject notesCard = CreateCard(card.transform, "ReleaseNotesCard", RoatanVisualAssets.DeepNavyField, new Vector2(0f, -14f), new Vector2(860f, 336f));
        CreateOutline(notesCard.transform, new Color(0.28f, 0.44f, 0.56f, 0.45f));
        TMP_Text notesHdr = CreateText(notesCard.transform, "NotesHeader", "WHAT'S NEW", 24, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 128f), new Vector2(804f, 36f));
        notesHdr.alignment = TextAlignmentOptions.MidlineLeft;
        appUpdateNotesLabel = CreateText(notesCard.transform, "NotesBody", "", 26, FontStyles.Normal, new Color(0.92f, 0.97f, 0.99f), new Vector2(0f, -20f), new Vector2(804f, 244f));
        appUpdateNotesLabel.alignment = TextAlignmentOptions.TopLeft;

        // Primary Full-Width "UPDATE NOW" Button
        Button updateNowBtn = CreatePillButton(card.transform, "BtnUpdateNow", "", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -284f), new Vector2(860f, 118f), 36, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            appUpdateService?.OpenStoreUpdatePage();
        });
        CreateOutline(updateNowBtn.transform, new Color(0.95f, 0.78f, 0.28f, 0.85f));
        CreateIcon(updateNowBtn.transform, "UpdateNowIco", RoatanVisualAssets.IconDownloadUpdateSprite, Color.white, new Vector2(-186f, 0f), new Vector2(44f, 44f));
        TMP_Text updateNowTxt = CreateText(updateNowBtn.transform, "UpdateNowTxt", "UPDATE NOW", 38, FontStyles.Bold, Color.white, new Vector2(28f, 0f), new Vector2(420f, 68f));
        updateNowTxt.raycastTarget = false;

        // Optional Dismiss Button ("LATER") — hidden when update is Mandatory
        appUpdateLaterBtn = CreatePillButton(card.transform, "BtnUpdateLater", "LATER", RoatanVisualAssets.InactiveSlate, new Vector2(0f, -424f), new Vector2(860f, 94f), 31, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            appUpdateModal.SetActive(false);
        });
        CreateOutline(appUpdateLaterBtn.transform, new Color(0.32f, 0.46f, 0.58f, 0.55f));

        appUpdateModal.SetActive(false);
    }

    private void BuildSettingsModal()
    {
        settingsModal = CreateStretchPanel(safeAreaRoot, "RoatanSettingsModal", new Color(0f, 0f, 0f, 0.80f));

        // Backdrop dismiss
        Button scrimBtn = settingsModal.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(() =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseSettingsModal();
        });

        GameObject card = CreateCard(settingsModal.transform, "SettingsCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(968f, 1620f));
        CreateOutline(card.transform, RoatanVisualAssets.BrightGold);

        // Header bar
        CreateIcon(card.transform, "HeaderGear", RoatanVisualAssets.IconGearSprite, RoatanVisualAssets.BrightGold, new Vector2(-404f, 748f), new Vector2(46f, 46f));
        TMP_Text titleTxt = CreateText(card.transform, "SettingsTitle", "SETTINGS", 44, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-34f, 748f), new Vector2(640f, 64f));
        titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
        CreateCircleButton(card.transform, "BtnCloseSettings", "X", new Color(0.16f, 0.21f, 0.28f, 1f), new Vector2(414f, 748f), 74f, 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseSettingsModal();
        });

        // Scrollable categorized sections container
        GameObject scrollObj = new GameObject("SettingsScroll");
        scrollObj.transform.SetParent(card.transform, false);
        RectTransform srRect = scrollObj.AddComponent<RectTransform>();
        srRect.anchorMin = Vector2.zero;
        srRect.anchorMax = Vector2.one;
        srRect.offsetMin = new Vector2(24f, 118f);
        srRect.offsetMax = new Vector2(-24f, -118f);
        scrollObj.AddComponent<RectMask2D>();
        ScrollRect sr = scrollObj.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.vertical = true;
        sr.scrollSensitivity = 36f;

        GameObject contentObj = new GameObject("SettingsContent");
        contentObj.transform.SetParent(scrollObj.transform, false);
        RectTransform contentRect = contentObj.AddComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.sizeDelta = new Vector2(0f, 1800f);

        VerticalLayoutGroup vlg = contentObj.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 18f;
        vlg.padding = new RectOffset(8, 8, 8, 16);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        contentObj.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        sr.content = contentRect;
        sr.viewport = srRect;

        // ==================== 1. MATCH TIMERS & BOT SPEED ====================
        GameObject timersCard = CreateSettingsSectionCard(contentRect, "CardTimersAndBots", "MATCH TIMERS & BOT SPEED", RoatanVisualAssets.IconClockSprite, 456f);
        settingsTimersCard = timersCard;

        // Turn Timer stepper (5s increments: OFF, 5s..60s)
        CreateSettingsStepperRow(
            timersCard.transform,
            "RowTurnTimer",
            "Turn Timer",
            "Offline: OFF or 5s–60s (5s steps)",
            122f,
            () => { RoatanSoundFX.Instance?.PlayTap(); RoatanGameSettings.StepTurnTimer(-1); },
            () => { RoatanSoundFX.Instance?.PlayTap(); RoatanGameSettings.StepTurnTimer(1); },
            out settingsTurnTimerValueLabel,
            out settingsTurnTimerNoteLabel);

        // Auto-Skip Timer stepper (5s increments: 0s Instant..30s)
        CreateSettingsStepperRow(
            timersCard.transform,
            "RowAutoSkip",
            "Auto-Skip Timer",
            "0s = Instant pass when blocked (no penalty)",
            20f,
            () => { RoatanSoundFX.Instance?.PlayTap(); RoatanGameSettings.StepAutoSkipTimer(-1); },
            () => { RoatanSoundFX.Instance?.PlayTap(); RoatanGameSettings.StepAutoSkipTimer(1); },
            out settingsAutoSkipValueLabel,
            out _);

        // Bot Play Speed 3-button segmented toggle (Fast | Natural | Relaxed)
        TMP_Text botHdr = CreateText(timersCard.transform, "BotSpeedHdr", "Bot Play Speed", 26, FontStyles.Bold, Color.white, new Vector2(-180f, -70f), new Vector2(480f, 36f));
        botHdr.alignment = TextAlignmentOptions.MidlineLeft;
        settingsBotSpeedDetailLabel = CreateText(timersCard.transform, "BotSpeedDetail", "Natural (1.1s – 2.2s per move)", 21, FontStyles.Italic, new Color(0.76f, 0.92f, 0.96f), new Vector2(170f, -70f), new Vector2(460f, 34f));
        settingsBotSpeedDetailLabel.alignment = TextAlignmentOptions.MidlineRight;

        BotSpeedMode[] speedModes = { BotSpeedMode.Fast, BotSpeedMode.Natural, BotSpeedMode.Relaxed };
        string[] speedLabels = { "Fast", "Natural", "Relaxed" };
        float[] speedXs = { -280f, 0f, 280f };
        for (int i = 0; i < speedModes.Length; i++)
        {
            BotSpeedMode capturedMode = speedModes[i];
            Button sb = CreatePillButton(timersCard.transform, $"BtnBotSpeed_{capturedMode}", speedLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(speedXs[i], -148f), new Vector2(266f, 76f), 27, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetBotSpeedMode(capturedMode);
            });
            CreateOutline(sb.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
            settingsBotSpeedBtns[capturedMode] = sb.GetComponent<Image>();
        }

        // ==================== 2. AUDIO & HAPTICS ====================
        GameObject audioCard = CreateSettingsSectionCard(contentRect, "CardAudioHaptics", "AUDIO & HAPTICS", RoatanVisualAssets.IconBroadcastSprite, 356f);

        CreateSettingsToggleRow(
            audioCard.transform,
            "RowSfxToggle",
            "Sound Effects (SFX)",
            "Synced with in-match SFX button",
            94f,
            () =>
            {
                RoatanGameSettings.SetSfxEnabled(!RoatanGameSettings.SfxEnabled);
                if (RoatanGameSettings.SfxEnabled) RoatanSoundFX.Instance?.PlayTap();
            },
            out settingsSfxSwitchImg,
            out settingsSfxStatusLabel);

        // SFX Volume stepper (25% steps, 0%..100%)
        GameObject volRow = CreateCard(audioCard.transform, "RowSfxVolume", RoatanVisualAssets.DeepNavyField, new Vector2(0f, -8f), new Vector2(848f, 88f));
        CreateOutline(volRow.transform, new Color(0.28f, 0.46f, 0.58f, 0.48f));
        TMP_Text volTitle = CreateText(volRow.transform, "VolTitle", "SFX Volume", 26, FontStyles.Bold, Color.white, new Vector2(-296f, 12f), new Vector2(220f, 36f));
        volTitle.alignment = TextAlignmentOptions.MidlineLeft;
        settingsSfxVolLabel = CreateText(volRow.transform, "VolPct", "100%", 23, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-296f, -20f), new Vector2(220f, 30f));
        settingsSfxVolLabel.alignment = TextAlignmentOptions.MidlineLeft;

        Button volMinusBtn = CreatePillButton(volRow.transform, "BtnVolMinus", "-", RoatanVisualAssets.DarkTealButton, new Vector2(-88f, 0f), new Vector2(78f, 60f), 38, () =>
        {
            RoatanGameSettings.StepSfxVolume(-1);
            RoatanSoundFX.Instance?.PlayTap();
        });
        CreateOutline(volMinusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.65f));

        GameObject volBarBg = CreateCard(volRow.transform, "VolBarBg", new Color(0.08f, 0.16f, 0.24f, 1f), new Vector2(126f, 0f), new Vector2(304f, 24f));
        GameObject volFillObj = new GameObject("VolFill");
        volFillObj.transform.SetParent(volBarBg.transform, false);
        RectTransform vfRect = volFillObj.AddComponent<RectTransform>();
        vfRect.anchorMin = Vector2.zero;
        vfRect.anchorMax = Vector2.one;
        vfRect.offsetMin = Vector2.zero;
        vfRect.offsetMax = Vector2.zero;
        settingsSfxVolFillImg = volFillObj.AddComponent<Image>();
        settingsSfxVolFillImg.sprite = RoatanVisualAssets.RoundedCardSprite;
        settingsSfxVolFillImg.type = Image.Type.Filled;
        settingsSfxVolFillImg.fillMethod = Image.FillMethod.Horizontal;
        settingsSfxVolFillImg.color = RoatanVisualAssets.BrightGold;

        Button volPlusBtn = CreatePillButton(volRow.transform, "BtnVolPlus", "+", RoatanVisualAssets.DarkTealButton, new Vector2(340f, 0f), new Vector2(78f, 60f), 36, () =>
        {
            RoatanGameSettings.StepSfxVolume(1);
            RoatanSoundFX.Instance?.PlayTap();
        });
        CreateOutline(volPlusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.65f));

        CreateSettingsToggleRow(
            audioCard.transform,
            "RowHapticsToggle",
            "Turn & Slam Haptics",
            "Light vibration on your turn start & tile slam",
            -110f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetHapticsEnabled(!RoatanGameSettings.HapticsEnabled);
            },
            out settingsHapticsSwitchImg,
            out settingsHapticsStatusLabel);

        // ==================== 3. GAMEPLAY AIDS & TABLE STYLE ====================
        GameObject aidsCard = CreateSettingsSectionCard(contentRect, "CardGameplayAids", "GAMEPLAY AIDS & TABLE STYLE", RoatanVisualAssets.IconDominoMiniSprite, 412f);
        settingsGameplayAidsCard = aidsCard;
        settingsGameplayAidsLayout = aidsCard.GetComponent<LayoutElement>();

        CreateSettingsToggleRow(
            aidsCard.transform,
            "RowPlayableGlow",
            "Playable Tile Glow",
            "Gold highlight ring on legal tiles in your hand",
            118f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetPlayableGlowEnabled(!RoatanGameSettings.PlayableGlowEnabled);
            },
            out settingsGlowSwitchImg,
            out settingsGlowStatusLabel);

        CreateSettingsToggleRow(
            aidsCard.transform,
            "RowOneTapPlay",
            "One-Tap Single-End Play",
            "Play immediately when tile fits only one board end",
            16f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetOneTapAutoPlaySingleEnd(!RoatanGameSettings.OneTapAutoPlaySingleEnd);
            },
            out settingsOneTapSwitchImg,
            out settingsOneTapStatusLabel);

        // Table Style Selector (Horizontal [Default] | Vertical) — locked during active matches
        TMP_Text tsHdr = CreateText(aidsCard.transform, "TableStyleHdr", "Table Style", 26, FontStyles.Bold, Color.white, new Vector2(-246f, -64f), new Vector2(340f, 36f));
        tsHdr.alignment = TextAlignmentOptions.MidlineLeft;
        settingsTableStyleHeaderObj = tsHdr.gameObject;
        settingsTableStyleStatusLabel = CreateText(aidsCard.transform, "TableStyleStatus", "Default: Horizontal • Locks on Round 1", 20, FontStyles.Italic, new Color(0.76f, 0.92f, 0.96f), new Vector2(150f, -64f), new Vector2(540f, 34f));
        settingsTableStyleStatusLabel.alignment = TextAlignmentOptions.MidlineRight;

        settingsTableStyleBtnRefs.Clear();
        settingsTableStyleBtns.Clear();
        RoatanTableStyle[] layoutStyles = { RoatanTableStyle.Horizontal, RoatanTableStyle.Vertical };
        string[] layoutLabels = { "Horizontal (Default)", "Vertical" };
        float[] layoutXs = { -216f, 216f };
        for (int i = 0; i < layoutStyles.Length; i++)
        {
            RoatanTableStyle capturedStyle = layoutStyles[i];
            Button tb = CreatePillButton(aidsCard.transform, $"BtnTableStyle_{capturedStyle}", layoutLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(layoutXs[i], -138f), new Vector2(416f, 76f), 26, () =>
            {
                if (IsTableStyleLockedForActiveMatch()) return;
                RoatanSoundFX.Instance?.PlayTap();
                if (capturedStyle == RoatanTableStyle.Vertical &&
                    remoteConfigManager != null &&
                    !remoteConfigManager.CanAccessFeature(RoatanRemoteConfigManager.FeatureVerticalTableStyle, out bool reqPrem))
                {
                    if (reqPrem)
                    {
                        string label = remoteConfigManager.GetFeatureLabel(RoatanRemoteConfigManager.FeatureVerticalTableStyle, "Vertical Table Style");
                        ShowGoPremiumModal(label, $"{label} requires Roatán Domino Premium to switch between Horizontal and Vertical table layouts.");
                    }
                    return;
                }
                RoatanGameSettings.SetTableStyle(capturedStyle);
            });
            CreateOutline(tb.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
            settingsTableStyleBtnRefs[capturedStyle] = tb;
            settingsTableStyleBtns[capturedStyle] = tb.GetComponent<Image>();
            if (capturedStyle == RoatanTableStyle.Vertical)
            {
                settingsTableStyleVerticalProBadgeObj = CreateGoldProBadge(tb.transform, new Vector2(154f, 24f), compact: true);
                settingsTableStyleVerticalProBadgeObj.SetActive(false);
            }
        }

        // ==================== 4. SOCIAL & PRIVACY ====================
        GameObject socialCard = CreateSettingsSectionCard(contentRect, "CardSocialPrivacy", "SOCIAL & PRIVACY", RoatanVisualAssets.IconShieldSprite, 256f);
        settingsSocialPrivacyCard = socialCard;

        CreateSettingsToggleRow(
            socialCard.transform,
            "RowMuteTalk",
            "Opponent Table Talk",
            "Hide incoming opponent Table Talk popups",
            44f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetMuteOpponentTableTalk(!RoatanGameSettings.MuteOpponentTableTalk);
            },
            out settingsMuteTalkSwitchImg,
            out settingsMuteTalkStatusLabel);

        CreateSettingsToggleRow(
            socialCard.transform,
            "RowDmPrivacy",
            "Direct Messages",
            "Restrict direct messages to crew teammates only",
            -58f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetDirectMessagesTeammatesOnly(!RoatanGameSettings.DirectMessagesTeammatesOnly);
            },
            out settingsDmTeamSwitchImg,
            out settingsDmTeamStatusLabel);

        // ==================== 5. TABLE & TILE THEMES ====================
        GameObject themesCard = CreateSettingsSectionCard(contentRect, "CardThemesPreview", "TABLE & TILE THEMES", RoatanVisualAssets.IconTrophySprite, 412f);
        settingsThemesCard = themesCard;

        Vector2[] swatchPositions =
        {
            new Vector2(-214f, 64f),
            new Vector2(214f, 64f),
            new Vector2(-214f, -72f),
            new Vector2(214f, -72f)
        };

        settingsThemeCardObjs.Clear();
        settingsThemeCardOutlines.Clear();
        settingsThemeBadgeLabels.Clear();
        settingsThemeBadgeBgs.Clear();
        settingsThemeLockIcons.Clear();
        settingsThemeNameLabels.Clear();
        for (int i = 0; i < RoatanThemeCatalog.Themes.Length && i < swatchPositions.Length; i++)
        {
            RoatanThemeDefinition theme = RoatanThemeCatalog.Themes[i];
            RoatanThemeDefinition capturedTheme = theme;
            bool unlockedNow = RoatanThemeCatalog.IsThemeUnlocked(theme.Id);

            GameObject swObj = CreateCard(themesCard.transform, $"ThemeSwatch_{theme.Id}", theme.CardBgColor, swatchPositions[i], new Vector2(412f, 120f));
            settingsThemeCardObjs[theme.Id] = swObj;
            Image swOutline = CreateOutline(swObj.transform, unlockedNow ? RoatanVisualAssets.BrightGold : new Color(0.42f, 0.52f, 0.62f, 0.55f));
            settingsThemeCardOutlines[theme.Id] = swOutline;

            // Mini visual swatch (felt circle + wood/gold rim + mini domino tile tint)
            GameObject feltSwatch = CreateCard(swObj.transform, "FeltSwatch", theme.TableCenterColor, new Vector2(-148f, 0f), new Vector2(82f, 82f));
            feltSwatch.GetComponent<Image>().raycastTarget = false;
            CreateOutline(feltSwatch.transform, theme.AccentGoldColor);
            GameObject miniTile = CreateCard(feltSwatch.transform, "TileChip", theme.TileFaceColor, Vector2.zero, new Vector2(26f, 48f));
            miniTile.GetComponent<Image>().raycastTarget = false;
            miniTile.GetComponent<RectTransform>().localRotation = Quaternion.Euler(0f, 0f, -14f);

            Image lockIcon = CreateIcon(swObj.transform, "LockIcon", RoatanVisualAssets.IconLockSprite, RoatanVisualAssets.BrightGold, new Vector2(174f, 34f), new Vector2(28f, 28f));
            settingsThemeLockIcons[theme.Id] = lockIcon.gameObject;
            lockIcon.gameObject.SetActive(!unlockedNow);

            TMP_Text tName = CreateText(swObj.transform, "ThemeName", RoatanThemeCatalog.GetLiveDisplayName(theme), 24, FontStyles.Bold, Color.white, new Vector2(36f, 24f), new Vector2(270f, 34f));
            tName.alignment = TextAlignmentOptions.MidlineLeft;
            tName.raycastTarget = false;
            settingsThemeNameLabels[theme.Id] = tName;

            TMP_Text tSub = CreateText(swObj.transform, "ThemeSub", theme.Subtitle, 17, FontStyles.Normal, new Color(0.80f, 0.90f, 0.94f), new Vector2(36f, -4f), new Vector2(270f, 26f));
            tSub.alignment = TextAlignmentOptions.MidlineLeft;
            tSub.enableWordWrapping = false;
            tSub.enableAutoSizing = true;
            tSub.fontSizeMin = 13;
            tSub.fontSizeMax = 17;
            tSub.raycastTarget = false;

            GameObject badgePill = CreateCard(
                swObj.transform,
                "ThemeBadge",
                unlockedNow ? RoatanVisualAssets.VibrantGreen : new Color(0.40f, 0.27f, 0.06f, 0.98f),
                new Vector2(22f, -36f),
                new Vector2(240f, 30f));
            Image badgeBg = badgePill.GetComponent<Image>();
            badgeBg.raycastTarget = false;
            settingsThemeBadgeBgs[theme.Id] = badgeBg;
            TMP_Text badgeLbl = CreateText(
                badgePill.transform,
                "BadgeTxt",
                RoatanThemeCatalog.GetLiveBadgeText(theme, RoatanGameSettings.SelectedThemeId),
                16,
                FontStyles.Bold,
                unlockedNow ? Color.white : RoatanVisualAssets.BrightGold,
                Vector2.zero,
                new Vector2(228f, 26f));
            badgeLbl.raycastTarget = false;
            settingsThemeBadgeLabels[theme.Id] = badgeLbl;

            Button swBtn = swObj.AddComponent<Button>();
            swBtn.targetGraphic = swObj.GetComponent<Image>();
            swBtn.onClick.AddListener(() =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                string liveName = RoatanThemeCatalog.GetLiveDisplayName(capturedTheme);
                if (RoatanGameSettings.TrySelectTheme(capturedTheme.Id))
                {
                    if (settingsThemeFeedbackLabel != null)
                    {
                        settingsThemeFeedbackLabel.text = $"{liveName} theme is now active!";
                        settingsThemeFeedbackLabel.color = new Color(0.45f, 0.95f, 0.65f);
                    }
                    RefreshSettingsModalUI();
                }
                else
                {
                    RoatanThemeCatalog.IsThemeUnlocked(capturedTheme.Id, out ThemeCatalogItemDto liveItem);
                    string priceLine = RoatanRemoteConfigManager.FormatThemePriceSummary(liveItem);
                    if (settingsThemeFeedbackLabel != null)
                    {
                        settingsThemeFeedbackLabel.text = $"{liveName} is locked ({priceLine}).";
                        settingsThemeFeedbackLabel.color = RoatanVisualAssets.BrightGold;
                    }
                    ShowGoPremiumModal(
                        $"{liveName} Theme",
                        $"Unlock {liveName} ({capturedTheme.Subtitle}) with Roatán Domino Premium or individual theme access.\n\nCatalog Price: {priceLine}");
                }
            });
        }

        settingsThemeFeedbackLabel = CreateText(
            themesCard.transform,
            "ThemeFeedback",
            "Classic Roatan is active. Tap any unlocked theme to apply immediately.",
            20,
            FontStyles.Italic,
            new Color(0.76f, 0.90f, 0.94f),
            new Vector2(0f, -166f),
            new Vector2(840f, 36f));

        // Footer CTA Row (Recenter Board during offline or online match + Done)
        settingsRecenterBoardBtn = CreatePillButton(card.transform, "BtnSettingsRecenter", "Recenter Board", RoatanVisualAssets.DarkTealButton, new Vector2(-270f, -748f), new Vector2(340f, 88f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (matchScreen != null && matchScreen.activeSelf)
            {
                boardView?.RecenterBoard();
            }
            else if (onlineController != null && onlineController.IsInAnyOnlineMatchView)
            {
                onlineController.RecenterOnlineBoard();
            }
            CloseSettingsModal();
        });
        CreateOutline(settingsRecenterBoardBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));
        settingsRecenterBoardBtn.gameObject.SetActive(false);

        settingsDoneBtn = CreatePillButton(card.transform, "BtnSettingsDone", "DONE", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -748f), new Vector2(880f, 88f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseSettingsModal();
        });
        CreateOutline(settingsDoneBtn.transform, new Color(0.95f, 0.78f, 0.28f, 0.85f));

        RefreshSettingsModalUI();
        settingsModal.SetActive(false);
    }

    // ==================== OFFLINE MATCH NAVIGATION DRAWER ====================

    private void BuildOfflineMatchMenuOverlay()
    {
        offlineMatchMenuOverlay = CreateStretchPanel(safeAreaRoot, "OfflineMatchMenuOverlay", new Color(0f, 0f, 0f, 0.80f));

        Button scrimBtn = offlineMatchMenuOverlay.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(() =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseOfflineMatchMenu();
        });

        GameObject card = CreateCard(offlineMatchMenuOverlay.transform, "OfflineMatchMenuCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(880f, 1080f));
        CreateOutline(card.transform, RoatanVisualAssets.BrightGold);

        // ---- Main Menu Panel ----
        offlineMatchMenuMainPanel = new GameObject("MainPanel");
        offlineMatchMenuMainPanel.transform.SetParent(card.transform, false);
        RectTransform mainRect = offlineMatchMenuMainPanel.AddComponent<RectTransform>();
        mainRect.anchorMin = Vector2.zero;
        mainRect.anchorMax = Vector2.one;
        mainRect.offsetMin = Vector2.zero;
        mainRect.offsetMax = Vector2.zero;

        CreateIcon(offlineMatchMenuMainPanel.transform, "MenuIcon", RoatanVisualAssets.IconMenuSprite, RoatanVisualAssets.BrightGold, new Vector2(-356f, 472f), new Vector2(44f, 44f));
        TMP_Text headerTxt = CreateText(offlineMatchMenuMainPanel.transform, "MenuTitle", "MATCH MENU", 42, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-28f, 472f), new Vector2(560f, 64f));
        headerTxt.alignment = TextAlignmentOptions.MidlineLeft;
        CreateCircleButton(offlineMatchMenuMainPanel.transform, "BtnCloseMatchMenu", "X", new Color(0.16f, 0.21f, 0.28f, 1f), new Vector2(368f, 472f), 74f, 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseOfflineMatchMenu();
        });

        // Paused state indicator pill (shown when match is currently paused)
        offlineMatchPausedBadgeObj = CreateCard(offlineMatchMenuMainPanel.transform, "PausedStatusPill", new Color(0.46f, 0.30f, 0.06f, 0.98f), new Vector2(0f, 396f), new Vector2(420f, 48f));
        CreateOutline(offlineMatchPausedBadgeObj.transform, RoatanVisualAssets.BrightGold);
        CreateText(offlineMatchPausedBadgeObj.transform, "PausedPillTxt", "MATCH PAUSED — TIMER FROZEN", 20, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(396f, 38f));
        offlineMatchPausedBadgeObj.SetActive(false);

        // 1. Continue / Resume Match (Primary Action)
        Button continueBtn = CreatePillButton(offlineMatchMenuMainPanel.transform, "BtnOfflineContinue", "Continue Match", RoatanVisualAssets.VibrantGreen, new Vector2(0f, 304f), new Vector2(780f, 96f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SetOfflineMatchPaused(false);
            CloseOfflineMatchMenu();
        });
        CreateOutline(continueBtn.transform, RoatanVisualAssets.BrightGold);
        offlineMatchContinueBtnLabel = continueBtn.GetComponentInChildren<TMP_Text>();

        // 2. Pause Match Toggle
        Button pauseBtn = CreatePillButton(offlineMatchMenuMainPanel.transform, "BtnOfflinePause", "Pause Match", RoatanVisualAssets.DarkTealButton, new Vector2(0f, 192f), new Vector2(780f, 88f), 31, ToggleOfflineMatchPausedFromMenu);
        CreateOutline(pauseBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.80f));
        offlineMatchPauseBtnImg = pauseBtn.GetComponent<Image>();
        offlineMatchPauseBtnLabel = pauseBtn.GetComponentInChildren<TMP_Text>();

        // Local Audio & Visual Quick Settings (does NOT disrupt match state)
        GameObject quickSettingsCard = CreateCard(offlineMatchMenuMainPanel.transform, "QuickAudioVisualCard", new Color(0.06f, 0.17f, 0.25f, 0.97f), new Vector2(0f, -108f), new Vector2(780f, 450f));
        CreateOutline(quickSettingsCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        CreateIcon(quickSettingsCard.transform, "QuickGear", RoatanVisualAssets.IconGearSprite, RoatanVisualAssets.BrightGold, new Vector2(-346f, 188f), new Vector2(30f, 30f));
        TMP_Text qsHdr = CreateText(quickSettingsCard.transform, "QuickSettingsHdr", "AUDIO & VISUALS", 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-104f, 188f), new Vector2(420f, 38f));
        qsHdr.alignment = TextAlignmentOptions.MidlineLeft;

        Button fullSettingsBtn = CreatePillButton(quickSettingsCard.transform, "BtnAllSettings", "All Settings", RoatanVisualAssets.DarkTealButton, new Vector2(252f, 188f), new Vector2(216f, 48f), 21, () =>
        {
            CloseOfflineMatchMenu();
            OpenSettingsModal();
        });
        CreateOutline(fullSettingsBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));

        CreateCompactMatchToggleRow(
            quickSettingsCard.transform,
            "RowOfflineSfx",
            "Sound Effects (SFX)",
            "Table clicks, shuffles & slams",
            98f,
            () =>
            {
                RoatanGameSettings.SetSfxEnabled(!RoatanGameSettings.SfxEnabled);
                if (RoatanGameSettings.SfxEnabled) RoatanSoundFX.Instance?.PlayTap();
            },
            out offlineMatchSfxSwitchImg,
            out offlineMatchSfxStatusLabel);

        CreateCompactMatchToggleRow(
            quickSettingsCard.transform,
            "RowOfflineHaptics",
            "Haptics",
            "Turn & slam vibration feedback",
            -8f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetHapticsEnabled(!RoatanGameSettings.HapticsEnabled);
            },
            out offlineMatchHapticsSwitchImg,
            out offlineMatchHapticsStatusLabel);

        CreateCompactMatchToggleRow(
            quickSettingsCard.transform,
            "RowOfflineGlow",
            "Playable Glow",
            "Highlight legal tiles in hand",
            -114f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetPlayableGlowEnabled(!RoatanGameSettings.PlayableGlowEnabled);
            },
            out offlineMatchGlowSwitchImg,
            out offlineMatchGlowStatusLabel);

        // 3. Abandon Match (Danger Action)
        Button abandonBtn = CreatePillButton(offlineMatchMenuMainPanel.transform, "BtnOfflineAbandon", "", new Color(0.68f, 0.17f, 0.18f, 1f), new Vector2(0f, -430f), new Vector2(780f, 92f), 32, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            ShowOfflineAbandonConfirmation();
        });
        CreateOutline(abandonBtn.transform, new Color(1f, 0.68f, 0.64f, 0.80f));
        CreateIcon(abandonBtn.transform, "AbandonExitIco", RoatanVisualAssets.IconDoorExitSprite, Color.white, new Vector2(-180f, 0f), new Vector2(36f, 36f));
        TMP_Text abandonLbl = CreateText(abandonBtn.transform, "AbandonTxt", "Abandon Match", 32, FontStyles.Bold, Color.white, new Vector2(20f, 0f), new Vector2(340f, 56f));
        abandonLbl.raycastTarget = false;

        // ---- Abandon Confirmation Sub-Panel ----
        offlineMatchAbandonConfirmPanel = new GameObject("AbandonConfirmPanel");
        offlineMatchAbandonConfirmPanel.transform.SetParent(card.transform, false);
        RectTransform confRect = offlineMatchAbandonConfirmPanel.AddComponent<RectTransform>();
        confRect.anchorMin = Vector2.zero;
        confRect.anchorMax = Vector2.one;
        confRect.offsetMin = Vector2.zero;
        confRect.offsetMax = Vector2.zero;

        GameObject warnDisc = CreateCard(offlineMatchAbandonConfirmPanel.transform, "WarnDisc", new Color(0.56f, 0.15f, 0.16f, 1f), new Vector2(0f, 308f), new Vector2(116f, 116f));
        CreateOutline(warnDisc.transform, RoatanVisualAssets.NotificationCoral);
        CreateIcon(warnDisc.transform, "WarnIcon", RoatanVisualAssets.IconExclamationSprite, Color.white, Vector2.zero, new Vector2(62f, 62f));

        CreateText(offlineMatchAbandonConfirmPanel.transform, "ConfirmTitle", "ABANDON MATCH?", 44, FontStyles.Bold, RoatanVisualAssets.NotificationCoral, new Vector2(0f, 188f), new Vector2(780f, 64f));

        GameObject msgCard = CreateCard(offlineMatchAbandonConfirmPanel.transform, "ConfirmMsgCard", RoatanVisualAssets.DeepNavyField, new Vector2(0f, 22f), new Vector2(760f, 196f));
        CreateOutline(msgCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
        CreateText(msgCard.transform, "ConfirmBody", "Abandon Match? Progress in this match will be lost.", 30, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(700f, 150f));

        Button stayBtn = CreatePillButton(offlineMatchAbandonConfirmPanel.transform, "BtnOfflineConfirmStay", "Stay", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -182f), new Vector2(740f, 96f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            HideOfflineAbandonConfirmation();
        });
        CreateOutline(stayBtn.transform, RoatanVisualAssets.BrightGold);

        Button confirmAbandonBtn = CreatePillButton(offlineMatchAbandonConfirmPanel.transform, "BtnOfflineConfirmAbandon", "Abandon", new Color(0.74f, 0.16f, 0.18f, 1f), new Vector2(0f, -304f), new Vector2(740f, 92f), 32, ConfirmAbandonOfflineMatch);
        CreateOutline(confirmAbandonBtn.transform, new Color(1f, 0.72f, 0.68f, 0.85f));

        offlineMatchAbandonConfirmPanel.SetActive(false);
        offlineMatchMenuOverlay.SetActive(false);
        RefreshOfflineMatchMenuUI();
    }

    private void CreateCompactMatchToggleRow(
        Transform parent,
        string name,
        string title,
        string subtitle,
        float posY,
        UnityEngine.Events.UnityAction onToggle,
        out Image switchImg,
        out TMP_Text statusLabel)
    {
        Button rowBtn = CreatePillButton(parent, name, "", RoatanVisualAssets.DeepNavyField, new Vector2(0f, posY), new Vector2(724f, 90f), 25, onToggle);
        CreateOutline(rowBtn.transform, new Color(0.28f, 0.46f, 0.58f, 0.48f));

        TMP_Text titleTxt = CreateText(rowBtn.transform, "Title", title, 25, FontStyles.Bold, Color.white, new Vector2(-118f, 16f), new Vector2(440f, 34f));
        titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
        titleTxt.raycastTarget = false;

        TMP_Text subTxt = CreateText(rowBtn.transform, "Sub", subtitle, 18, FontStyles.Normal, new Color(0.74f, 0.88f, 0.92f), new Vector2(-118f, -18f), new Vector2(440f, 28f));
        subTxt.alignment = TextAlignmentOptions.MidlineLeft;
        subTxt.raycastTarget = false;

        statusLabel = CreateText(rowBtn.transform, "Status", "ON", 22, FontStyles.Bold, new Color(0.32f, 0.92f, 0.58f), new Vector2(182f, 0f), new Vector2(120f, 40f));
        statusLabel.alignment = TextAlignmentOptions.MidlineRight;
        statusLabel.raycastTarget = false;

        switchImg = CreateIcon(rowBtn.transform, "Switch", RoatanVisualAssets.IconToggleOnSprite, Color.white, new Vector2(298f, 0f), new Vector2(92f, 46f));
    }

    private void OpenOfflineMatchMenu()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (offlineMatchMenuOverlay == null) return;
        tableTalkUI?.HideAllOverlays();
        HideOfflineAbandonConfirmation();
        RefreshOfflineMatchMenuUI();
        offlineMatchMenuOverlay.transform.SetAsLastSibling();
        offlineMatchMenuOverlay.SetActive(true);
    }

    private void CloseOfflineMatchMenu()
    {
        if (offlineMatchMenuOverlay != null)
        {
            offlineMatchMenuOverlay.SetActive(false);
        }
        HideOfflineAbandonConfirmation();
    }

    private void SetOfflineMatchPaused(bool paused)
    {
        offlineMatchPaused = paused;
        if (paused)
        {
            tableTalkUI?.HideAllOverlays();
        }
        if (offlinePausedBannerOverlay != null)
        {
            offlinePausedBannerOverlay.SetActive(paused);
            if (paused)
            {
                offlinePausedBannerOverlay.transform.SetAsLastSibling();
            }
        }
        RefreshOfflineMatchMenuUI();
    }

    private void ToggleOfflineMatchPausedFromMenu()
    {
        RoatanSoundFX.Instance?.PlayTap();
        bool nextPaused = !offlineMatchPaused;
        SetOfflineMatchPaused(nextPaused);
        CloseOfflineMatchMenu();
    }

    private void ShowOfflineAbandonConfirmation()
    {
        if (offlineMatchMenuMainPanel != null) offlineMatchMenuMainPanel.SetActive(false);
        if (offlineMatchAbandonConfirmPanel != null) offlineMatchAbandonConfirmPanel.SetActive(true);
    }

    private void HideOfflineAbandonConfirmation()
    {
        if (offlineMatchAbandonConfirmPanel != null) offlineMatchAbandonConfirmPanel.SetActive(false);
        if (offlineMatchMenuMainPanel != null) offlineMatchMenuMainPanel.SetActive(true);
    }

    private void ConfirmAbandonOfflineMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        SetOfflineMatchPaused(false);
        CloseOfflineMatchMenu();
        StopMatchRoutine();
        waitingForHumanInput = false;
        selectedHandDomino = null;
        slamArmed = false;
        currentHumanMoves.Clear();
        engine = null;
        ShowHomeScreen();
    }

    private void RefreshOfflineMatchMenuUI()
    {
        if (offlineMatchPausedBadgeObj != null)
        {
            offlineMatchPausedBadgeObj.SetActive(offlineMatchPaused);
        }
        if (offlineMatchContinueBtnLabel != null)
        {
            offlineMatchContinueBtnLabel.text = offlineMatchPaused ? "Resume Match" : "Continue Match";
        }
        if (offlineMatchPauseBtnLabel != null)
        {
            offlineMatchPauseBtnLabel.text = offlineMatchPaused ? "Resume Match (Unpause)" : "Pause Match";
            offlineMatchPauseBtnLabel.color = offlineMatchPaused ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
        }
        if (offlineMatchPauseBtnImg != null)
        {
            offlineMatchPauseBtnImg.color = offlineMatchPaused ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.DarkTealButton;
        }
        ApplySettingsToggleVisual(offlineMatchSfxSwitchImg, offlineMatchSfxStatusLabel, RoatanGameSettings.SfxEnabled, "ON", "OFF");
        ApplySettingsToggleVisual(offlineMatchHapticsSwitchImg, offlineMatchHapticsStatusLabel, RoatanGameSettings.HapticsEnabled, "ON", "OFF");
        ApplySettingsToggleVisual(offlineMatchGlowSwitchImg, offlineMatchGlowStatusLabel, RoatanGameSettings.PlayableGlowEnabled, "ON", "OFF");
    }

    private GameObject CreateSettingsSectionCard(Transform parent, string name, string heading, Sprite icon, float preferredHeight)
    {
        GameObject card = CreateCard(parent, name, new Color(0.06f, 0.17f, 0.25f, 0.97f), Vector2.zero, new Vector2(896f, preferredHeight));
        LayoutElement le = card.AddComponent<LayoutElement>();
        le.preferredHeight = preferredHeight;
        le.minHeight = preferredHeight;

        Image outline = CreateOutline(card.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        outline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        float topY = preferredHeight * 0.5f - 32f;
        if (icon != null)
        {
            CreateIcon(card.transform, "SecIcon", icon, RoatanVisualAssets.BrightGold, new Vector2(-404f, topY), new Vector2(32f, 32f));
        }
        TMP_Text hdr = CreateText(card.transform, "SecTitle", heading, 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(18f, topY), new Vector2(780f, 38f));
        hdr.alignment = TextAlignmentOptions.MidlineLeft;
        return card;
    }

    private void CreateSettingsStepperRow(
        Transform parent,
        string name,
        string title,
        string subtitle,
        float posY,
        UnityEngine.Events.UnityAction onMinus,
        UnityEngine.Events.UnityAction onPlus,
        out TMP_Text valueLabel,
        out TMP_Text subtitleLabel)
    {
        GameObject row = CreateCard(parent, name, RoatanVisualAssets.DeepNavyField, new Vector2(0f, posY), new Vector2(848f, 88f));
        CreateOutline(row.transform, new Color(0.28f, 0.46f, 0.58f, 0.48f));

        TMP_Text titleTxt = CreateText(row.transform, "Title", title, 26, FontStyles.Bold, Color.white, new Vector2(-174f, 16f), new Vector2(456f, 36f));
        titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
        subtitleLabel = CreateText(row.transform, "Sub", subtitle, 19, FontStyles.Normal, new Color(0.74f, 0.88f, 0.92f), new Vector2(-174f, -18f), new Vector2(456f, 30f));
        subtitleLabel.alignment = TextAlignmentOptions.MidlineLeft;

        Button minusBtn = CreatePillButton(row.transform, "BtnMinus", "-", RoatanVisualAssets.DarkTealButton, new Vector2(108f, 0f), new Vector2(82f, 64f), 38, onMinus);
        CreateOutline(minusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));

        GameObject valPill = CreateCard(row.transform, "ValPill", new Color(0.08f, 0.23f, 0.31f, 1f), new Vector2(236f, 0f), new Vector2(158f, 60f));
        CreateOutline(valPill.transform, new Color(0.95f, 0.74f, 0.24f, 0.52f));
        valueLabel = CreateText(valPill.transform, "ValTxt", "15s", 25, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(148f, 46f));
        valueLabel.enableWordWrapping = false;
        valueLabel.enableAutoSizing = true;
        valueLabel.fontSizeMin = 18;
        valueLabel.fontSizeMax = 25;

        Button plusBtn = CreatePillButton(row.transform, "BtnPlus", "+", RoatanVisualAssets.DarkTealButton, new Vector2(364f, 0f), new Vector2(82f, 64f), 36, onPlus);
        CreateOutline(plusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.72f));
    }

    private void CreateSettingsToggleRow(
        Transform parent,
        string name,
        string title,
        string subtitle,
        float posY,
        UnityEngine.Events.UnityAction onToggle,
        out Image switchImg,
        out TMP_Text statusLabel)
    {
        Button rowBtn = CreatePillButton(parent, name, "", RoatanVisualAssets.DeepNavyField, new Vector2(0f, posY), new Vector2(848f, 88f), 26, onToggle);
        CreateOutline(rowBtn.transform, new Color(0.28f, 0.46f, 0.58f, 0.48f));

        TMP_Text titleTxt = CreateText(rowBtn.transform, "Title", title, 26, FontStyles.Bold, Color.white, new Vector2(-132f, 16f), new Vector2(540f, 36f));
        titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
        titleTxt.raycastTarget = false;

        TMP_Text subTxt = CreateText(rowBtn.transform, "Sub", subtitle, 19, FontStyles.Normal, new Color(0.74f, 0.88f, 0.92f), new Vector2(-132f, -18f), new Vector2(540f, 30f));
        subTxt.alignment = TextAlignmentOptions.MidlineLeft;
        subTxt.raycastTarget = false;

        statusLabel = CreateText(rowBtn.transform, "Status", "ON", 23, FontStyles.Bold, new Color(0.32f, 0.92f, 0.58f), new Vector2(218f, 0f), new Vector2(180f, 44f));
        statusLabel.alignment = TextAlignmentOptions.MidlineRight;
        statusLabel.raycastTarget = false;

        switchImg = CreateIcon(rowBtn.transform, "Switch", RoatanVisualAssets.IconToggleOnSprite, Color.white, new Vector2(364f, 0f), new Vector2(96f, 48f));
    }

    private void RefreshSettingsModalUI()
    {
        if (settingsTurnTimerValueLabel != null)
        {
            int turnSec = RoatanGameSettings.TurnTimerSeconds;
            settingsTurnTimerValueLabel.text = RoatanGameSettings.FormatTurnTimer(turnSec);
            settingsTurnTimerValueLabel.color = turnSec <= 0 ? new Color(0.72f, 0.86f, 0.92f) : RoatanVisualAssets.BrightGold;
        }
        if (settingsTurnTimerNoteLabel != null)
        {
            settingsTurnTimerNoteLabel.text = RoatanGameSettings.TurnTimerSeconds <= 0
                ? "OFF in offline matches • Online uses table rules"
                : "Steps of 5s (OFF, 5s – 60s)";
        }
        if (settingsAutoSkipValueLabel != null)
        {
            settingsAutoSkipValueLabel.text = RoatanGameSettings.FormatAutoSkip(RoatanGameSettings.AutoSkipSeconds);
        }
        if (settingsBotSpeedDetailLabel != null)
        {
            settingsBotSpeedDetailLabel.text = RoatanGameSettings.FormatBotSpeedDetail(RoatanGameSettings.BotSpeedMode);
        }
        foreach (KeyValuePair<BotSpeedMode, Image> kv in settingsBotSpeedBtns)
        {
            if (kv.Value == null) continue;
            bool active = kv.Key == RoatanGameSettings.BotSpeedMode;
            kv.Value.color = active ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.InactiveSlate;
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = active ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
            }
        }

        ApplySettingsToggleVisual(settingsSfxSwitchImg, settingsSfxStatusLabel, RoatanGameSettings.SfxEnabled, "ON", "OFF");
        if (settingsSfxVolLabel != null)
        {
            settingsSfxVolLabel.text = $"{RoatanGameSettings.SfxVolumePercent}%";
        }
        if (settingsSfxVolFillImg != null)
        {
            settingsSfxVolFillImg.fillAmount = Mathf.Clamp01(RoatanGameSettings.SfxVolumePercent / 100f);
            settingsSfxVolFillImg.color = RoatanGameSettings.SfxEnabled ? RoatanVisualAssets.BrightGold : new Color(0.45f, 0.52f, 0.58f, 1f);
        }

        ApplySettingsToggleVisual(settingsHapticsSwitchImg, settingsHapticsStatusLabel, RoatanGameSettings.HapticsEnabled, "ON", "OFF");
        ApplySettingsToggleVisual(settingsGlowSwitchImg, settingsGlowStatusLabel, RoatanGameSettings.PlayableGlowEnabled, "ON", "OFF");
        ApplySettingsToggleVisual(settingsOneTapSwitchImg, settingsOneTapStatusLabel, RoatanGameSettings.OneTapAutoPlaySingleEnd, "ON", "OFF");

        bool showTableStyleSetting = remoteConfigManager == null || remoteConfigManager.IsMenuVisible(RoatanRemoteConfigManager.MenuShowTableStyleSetting);
        bool verticalEnabled = remoteConfigManager == null || remoteConfigManager.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureVerticalTableStyle);
        bool verticalRequiresPremium = false;
        bool verticalAccessible = remoteConfigManager == null || remoteConfigManager.CanAccessFeature(RoatanRemoteConfigManager.FeatureVerticalTableStyle, out verticalRequiresPremium);
        if (!verticalEnabled && RoatanGameSettings.TableStyle == RoatanTableStyle.Vertical && !IsTableStyleLockedForActiveMatch())
        {
            RoatanGameSettings.SetTableStyle(RoatanTableStyle.Horizontal);
        }

        if (settingsTableStyleHeaderObj != null) settingsTableStyleHeaderObj.SetActive(showTableStyleSetting);
        if (settingsTableStyleStatusLabel != null) settingsTableStyleStatusLabel.gameObject.SetActive(showTableStyleSetting);
        if (settingsGameplayAidsLayout != null)
        {
            settingsGameplayAidsLayout.preferredHeight = showTableStyleSetting ? 412f : 262f;
        }
        if (settingsGameplayAidsCard != null)
        {
            RectTransform aidsRt = settingsGameplayAidsCard.GetComponent<RectTransform>();
            if (aidsRt != null) aidsRt.sizeDelta = new Vector2(aidsRt.sizeDelta.x, showTableStyleSetting ? 412f : 262f);
        }
        if (settingsTableStyleVerticalProBadgeObj != null)
        {
            settingsTableStyleVerticalProBadgeObj.SetActive(showTableStyleSetting && verticalEnabled && !verticalAccessible && verticalRequiresPremium);
        }

        bool isOfflineLocked = IsOfflineMatchInProgress();
        bool isOnlineLocked = onlineController != null && onlineController.IsInAnyOnlineMatchView;
        bool isTableStyleLocked = isOfflineLocked || isOnlineLocked;
        RoatanTableStyle displayedTableStyle = isOfflineLocked
            ? engine.LockedMatchTableStyle
            : (isOnlineLocked ? onlineController.ActiveOnlineBoardTableStyle : RoatanGameSettings.TableStyle);

        if (settingsTableStyleStatusLabel != null)
        {
            if (isTableStyleLocked)
            {
                settingsTableStyleStatusLabel.text = $"Locked for active match ({RoatanGameSettings.FormatTableStyleLabel(displayedTableStyle)})";
                settingsTableStyleStatusLabel.color = RoatanVisualAssets.BrightGold;
            }
            else
            {
                settingsTableStyleStatusLabel.text = "Default: Horizontal • Locks on Round 1";
                settingsTableStyleStatusLabel.color = new Color(0.76f, 0.92f, 0.96f);
            }
        }

        foreach (KeyValuePair<RoatanTableStyle, Image> kv in settingsTableStyleBtns)
        {
            if (kv.Value == null) continue;
            bool visible = showTableStyleSetting && (kv.Key == RoatanTableStyle.Horizontal || verticalEnabled);
            kv.Value.gameObject.SetActive(visible);
            if (!visible) continue;

            bool active = kv.Key == displayedTableStyle;
            if (settingsTableStyleBtnRefs.TryGetValue(kv.Key, out Button btnRef) && btnRef != null)
            {
                btnRef.interactable = !isTableStyleLocked;
            }

            if (isTableStyleLocked)
            {
                kv.Value.color = active
                    ? new Color(0.56f, 0.45f, 0.18f, 0.92f)
                    : new Color(0.11f, 0.16f, 0.22f, 0.72f);
                TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
                if (lbl != null)
                {
                    lbl.color = active ? new Color(1f, 0.94f, 0.72f, 0.95f) : new Color(0.56f, 0.64f, 0.70f, 0.75f);
                }
            }
            else
            {
                kv.Value.color = active ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.InactiveSlate;
                TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
                if (lbl != null)
                {
                    lbl.color = active ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
                }
            }
        }

        bool showSocialPrivacy = remoteConfigManager == null || remoteConfigManager.IsMenuVisible(RoatanRemoteConfigManager.MenuShowSocialPrivacySettings);
        if (settingsSocialPrivacyCard != null)
        {
            settingsSocialPrivacyCard.SetActive(showSocialPrivacy);
        }

        ApplySettingsToggleVisual(settingsMuteTalkSwitchImg, settingsMuteTalkStatusLabel, !RoatanGameSettings.MuteOpponentTableTalk, "Allowed", "Muted");
        ApplySettingsToggleVisual(settingsDmTeamSwitchImg, settingsDmTeamStatusLabel, RoatanGameSettings.DirectMessagesTeammatesOnly, "Teammates Only", "Everyone");

        bool showThemesSettings = remoteConfigManager == null || remoteConfigManager.IsMenuVisible(RoatanRemoteConfigManager.MenuShowThemesSettings);
        if (settingsThemesCard != null)
        {
            settingsThemesCard.SetActive(showThemesSettings);
        }

        string activeThemeId = RoatanGameSettings.SelectedThemeId;
        foreach (RoatanThemeDefinition t in RoatanThemeCatalog.Themes)
        {
            bool enabled = RoatanThemeCatalog.IsThemeEnabled(t.Id);
            bool unlocked = RoatanThemeCatalog.IsThemeUnlocked(t.Id);
            bool isSelected = unlocked && string.Equals(t.Id, activeThemeId, StringComparison.OrdinalIgnoreCase);

            if (settingsThemeCardObjs.TryGetValue(t.Id, out GameObject cardObj) && cardObj != null)
            {
                cardObj.SetActive(enabled);
            }
            if (settingsThemeNameLabels.TryGetValue(t.Id, out TMP_Text nameLbl) && nameLbl != null)
            {
                nameLbl.text = RoatanThemeCatalog.GetLiveDisplayName(t);
            }
            if (settingsThemeLockIcons.TryGetValue(t.Id, out GameObject lockObj) && lockObj != null)
            {
                lockObj.SetActive(!unlocked);
            }
            if (settingsThemeCardOutlines.TryGetValue(t.Id, out Image outline) && outline != null)
            {
                outline.color = isSelected ? RoatanVisualAssets.BrightGold : (unlocked ? new Color(0.28f, 0.78f, 0.56f, 0.75f) : new Color(0.42f, 0.52f, 0.62f, 0.55f));
            }
            if (settingsThemeBadgeBgs.TryGetValue(t.Id, out Image badgeBg) && badgeBg != null)
            {
                badgeBg.color = isSelected
                    ? RoatanVisualAssets.VibrantGreen
                    : (unlocked ? RoatanVisualAssets.DarkTealButton : new Color(0.40f, 0.27f, 0.06f, 0.98f));
            }
            if (settingsThemeBadgeLabels.TryGetValue(t.Id, out TMP_Text badge) && badge != null)
            {
                badge.text = RoatanThemeCatalog.GetLiveBadgeText(t, activeThemeId);
                badge.color = unlocked ? Color.white : RoatanVisualAssets.BrightGold;
            }
        }
    }

    private static void ApplySettingsToggleVisual(Image switchImg, TMP_Text statusLabel, bool isPositiveOn, string onText, string offText)
    {
        if (switchImg != null)
        {
            switchImg.sprite = isPositiveOn ? RoatanVisualAssets.IconToggleOnSprite : RoatanVisualAssets.IconToggleOffSprite;
        }
        if (statusLabel != null)
        {
            statusLabel.text = isPositiveOn ? onText : offText;
            statusLabel.color = isPositiveOn ? new Color(0.32f, 0.92f, 0.58f) : new Color(0.74f, 0.82f, 0.88f);
        }
    }

    // ==================== LIVEOPS GATES, MODALS & THEME APPLICATION ====================

    private void OnRemoteConfigUpdated(PlayerConfigResponseDto response)
    {
        _ = response;
        RefreshLiveOpsUI();
    }

    private void OnThemeApplied(RoatanThemeDefinition theme)
    {
        if (rootTableBgImg != null)
        {
            rootTableBgImg.sprite = RoatanVisualAssets.TableSurfaceSprite;
        }
        if (offlineHandDockImg != null)
        {
            offlineHandDockImg.sprite = RoatanVisualAssets.WoodFrameSprite;
        }
        if (homeLogoDomLeftImg != null)
        {
            homeLogoDomLeftImg.sprite = RoatanVisualAssets.GetDominoSprite(6, 6);
        }
        if (homeLogoDomRightImg != null)
        {
            homeLogoDomRightImg.sprite = RoatanVisualAssets.GetDominoSprite(5, 3);
        }
        if (homeHeaderOutlineImg != null && theme != null)
        {
            homeHeaderOutlineImg.color = new Color(theme.AccentGoldColor.r, theme.AccentGoldColor.g, theme.AccentGoldColor.b, 0.90f);
        }
        if (matchScreen != null && matchScreen.activeSelf && engine != null)
        {
            boardView?.RefreshThemeVisuals();
            RebuildHumanHand();
        }
        RefreshSettingsModalUI();
    }

    private void RefreshLiveOpsUI()
    {
        RoatanRemoteConfigManager cfg = remoteConfigManager;

        // 1. Maintenance badge on PLAY ONLINE
        bool maintenanceOn = cfg != null && cfg.IsMaintenanceActive(out _);
        if (homePlayOnlineMaintBadgeObj != null)
        {
            homePlayOnlineMaintBadgeObj.SetActive(maintenanceOn);
        }

        // 2. Sandbox Studio visibility + PRO badge (Home & Utility Drawer)
        bool sandboxFeatureEnabled = cfg == null || cfg.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureSandboxStudio);
        bool sandboxMenuVisible = cfg == null || cfg.IsMenuVisible(RoatanRemoteConfigManager.MenuShowSandbox);
        bool showSandbox = sandboxFeatureEnabled && sandboxMenuVisible;
        bool sandboxRequiresPremium = false;
        bool sandboxAccessible = cfg == null || cfg.CanAccessFeature(RoatanRemoteConfigManager.FeatureSandboxStudio, out sandboxRequiresPremium);

        if (homeSandboxBtnObj != null) homeSandboxBtnObj.SetActive(showSandbox);
        if (homeSandboxProBadgeObj != null) homeSandboxProBadgeObj.SetActive(showSandbox && !sandboxAccessible && sandboxRequiresPremium);
        if (drawerSandboxBtnObj != null) drawerSandboxBtnObj.SetActive(showSandbox);
        if (drawerSandboxProBadgeObj != null) drawerSandboxProBadgeObj.SetActive(showSandbox && !sandboxAccessible && sandboxRequiresPremium);

        // 3. Pro Bot Difficulty gate
        bool proBotEnabled = cfg == null || cfg.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureProBotDifficulty);
        bool proBotRequiresPremium = false;
        bool proBotAccessible = cfg == null || cfg.CanAccessFeature(RoatanRemoteConfigManager.FeatureProBotDifficulty, out proBotRequiresPremium);

        if (diffProBtnObj != null) diffProBtnObj.SetActive(proBotEnabled);
        if (diffProBadgeObj != null) diffProBadgeObj.SetActive(proBotEnabled && !proBotAccessible && proBotRequiresPremium);
        if ((!proBotEnabled || !proBotAccessible) && selectedDifficulty == BotDifficulty.Pro)
        {
            selectedDifficulty = BotDifficulty.Novice;
            SaveMatchPreset();
            RefreshHomeSelections();
        }

        // 4. Settings visibility + themes + vertical table style
        RefreshSettingsModalUI();
    }

    private void BuildLiveOpsModals()
    {
        // 1. Maintenance Mode Modal (dark-navy #0D2238 & gold #E8B931)
        maintenanceModal = CreateStretchPanel(safeAreaRoot, "LiveOpsMaintenanceModal", new Color(0f, 0f, 0f, 0.84f));
        GameObject maintCard = CreateCard(maintenanceModal.transform, "MaintenanceCard", RoatanVisualAssets.OrientationCardNavy, Vector2.zero, new Vector2(880f, 680f));
        CreateOutline(maintCard.transform, RoatanVisualAssets.OrientationGold);

        GameObject maintDisc = CreateCard(maintCard.transform, "MaintBadgeDisc", new Color(0.58f, 0.18f, 0.14f, 0.98f), new Vector2(0f, 232f), new Vector2(114f, 114f));
        maintDisc.GetComponent<Image>().sprite = RoatanVisualAssets.CircleSprite;
        CreateIcon(maintDisc.transform, "MaintIco", RoatanVisualAssets.IconShieldSprite, RoatanVisualAssets.OrientationGold, Vector2.zero, new Vector2(58f, 58f));

        CreateText(maintCard.transform, "MaintTitle", "SERVER MAINTENANCE", 40, FontStyles.Bold, RoatanVisualAssets.OrientationGold, new Vector2(0f, 126f), new Vector2(800f, 58f));
        maintenanceMessageLabel = CreateText(
            maintCard.transform,
            "MaintMessage",
            "Roatán Domino is undergoing scheduled maintenance. Offline play remains available!",
            26,
            FontStyles.Normal,
            Color.white,
            new Vector2(0f, 18f),
            new Vector2(780f, 140f));
        maintenanceStatusLabel = CreateText(
            maintCard.transform,
            "MaintStatus",
            "Offline matches and Sandbox remain available while servers update.",
            22,
            FontStyles.Italic,
            new Color(0.76f, 0.90f, 0.96f),
            new Vector2(0f, -86f),
            new Vector2(780f, 52f));

        maintenanceRefreshBtn = CreatePillButton(maintCard.transform, "BtnMaintRefresh", "Refresh Status", RoatanVisualAssets.OrientationGold, new Vector2(0f, -172f), new Vector2(760f, 82f), 30, OnMaintenanceRefreshClicked);
        TMP_Text mrLbl = maintenanceRefreshBtn.GetComponentInChildren<TMP_Text>();
        if (mrLbl != null) mrLbl.color = new Color(0.05f, 0.09f, 0.14f, 1f);

        Button maintCloseBtn = CreatePillButton(maintCard.transform, "BtnMaintOffline", "Play Offline Instead", RoatanVisualAssets.DarkTealButton, new Vector2(0f, -268f), new Vector2(760f, 76f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            maintenanceModal.SetActive(false);
        });
        CreateOutline(maintCloseBtn.transform, new Color(0.91f, 0.73f, 0.19f, 0.65f));
        maintenanceModal.SetActive(false);

        // 2. Reusable "Go Premium" Modal (dark-navy #0D2238 & gold #E8B931)
        goPremiumModal = CreateStretchPanel(safeAreaRoot, "LiveOpsGoPremiumModal", new Color(0f, 0f, 0f, 0.84f));
        Button premScrim = goPremiumModal.AddComponent<Button>();
        premScrim.transition = Selectable.Transition.None;
        premScrim.onClick.AddListener(() =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            goPremiumModal.SetActive(false);
        });

        GameObject premCard = CreateCard(goPremiumModal.transform, "GoPremiumCard", RoatanVisualAssets.OrientationCardNavy, Vector2.zero, new Vector2(880f, 740f));
        CreateOutline(premCard.transform, RoatanVisualAssets.OrientationGold);

        GameObject premDisc = CreateCard(premCard.transform, "PremBadgeDisc", new Color(0.24f, 0.18f, 0.04f, 0.98f), new Vector2(0f, 266f), new Vector2(114f, 114f));
        premDisc.GetComponent<Image>().sprite = RoatanVisualAssets.CircleSprite;
        CreateIcon(premDisc.transform, "PremLockIco", RoatanVisualAssets.IconLockSprite, RoatanVisualAssets.OrientationGold, Vector2.zero, new Vector2(56f, 56f));

        CreateText(premCard.transform, "PremEyebrow", "ROATÁN DOMINO PREMIUM", 22, FontStyles.Bold, RoatanVisualAssets.OrientationGold, new Vector2(0f, 178f), new Vector2(780f, 36f));
        goPremiumFeatureTitleLabel = CreateText(premCard.transform, "PremFeatureTitle", "Go Premium", 40, FontStyles.Bold, Color.white, new Vector2(0f, 126f), new Vector2(780f, 56f));
        goPremiumBodyLabel = CreateText(
            premCard.transform,
            "PremBody",
            "This feature requires Roatán Domino Premium.",
            25,
            FontStyles.Normal,
            new Color(0.86f, 0.93f, 0.97f),
            new Vector2(0f, 4f),
            new Vector2(770f, 170f));
        goPremiumStatusLabel = CreateText(
            premCard.transform,
            "PremStatus",
            "Already upgraded? Tap Refresh Status to sync your entitlements.",
            21,
            FontStyles.Italic,
            RoatanVisualAssets.OrientationGold,
            new Vector2(0f, -112f),
            new Vector2(770f, 52f));

        goPremiumRefreshBtn = CreatePillButton(premCard.transform, "BtnPremRefresh", "Refresh Status", RoatanVisualAssets.OrientationGold, new Vector2(0f, -204f), new Vector2(760f, 84f), 30, OnGoPremiumRefreshClicked);
        TMP_Text prLbl = goPremiumRefreshBtn.GetComponentInChildren<TMP_Text>();
        if (prLbl != null) prLbl.color = new Color(0.05f, 0.09f, 0.14f, 1f);

        Button premCloseBtn = CreatePillButton(premCard.transform, "BtnPremClose", "Close", RoatanVisualAssets.InactiveSlate, new Vector2(0f, -300f), new Vector2(760f, 74f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            goPremiumModal.SetActive(false);
        });
        CreateOutline(premCloseBtn.transform, new Color(0.91f, 0.73f, 0.19f, 0.50f));
        goPremiumModal.SetActive(false);
    }

    public void ShowMaintenanceModal(string message)
    {
        if (maintenanceModal == null) return;
        if (maintenanceMessageLabel != null)
        {
            maintenanceMessageLabel.text = !string.IsNullOrWhiteSpace(message)
                ? message
                : "Roatán Domino is undergoing scheduled maintenance. Please check back shortly.";
        }
        if (maintenanceStatusLabel != null)
        {
            maintenanceStatusLabel.text = "Offline play remains available while online servers update.";
            maintenanceStatusLabel.color = new Color(0.76f, 0.90f, 0.96f);
        }
        maintenanceModal.transform.SetAsLastSibling();
        maintenanceModal.SetActive(true);
    }

    public void ShowGoPremiumModal(string featureTitle, string detailMessage)
    {
        if (goPremiumModal == null) return;
        if (goPremiumFeatureTitleLabel != null)
        {
            goPremiumFeatureTitleLabel.text = string.IsNullOrWhiteSpace(featureTitle) ? "Roatán Domino Premium" : featureTitle;
        }
        if (goPremiumBodyLabel != null)
        {
            goPremiumBodyLabel.text = string.IsNullOrWhiteSpace(detailMessage)
                ? "This feature requires Roatán Domino Premium."
                : detailMessage;
        }
        if (goPremiumStatusLabel != null)
        {
            goPremiumStatusLabel.text = "Already upgraded or granted access? Tap Refresh Status below.";
            goPremiumStatusLabel.color = RoatanVisualAssets.OrientationGold;
        }
        goPremiumModal.transform.SetAsLastSibling();
        goPremiumModal.SetActive(true);
    }

    private void OnMaintenanceRefreshClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (remoteConfigManager == null) return;
        if (maintenanceRefreshBtn != null) maintenanceRefreshBtn.interactable = false;
        if (maintenanceStatusLabel != null)
        {
            maintenanceStatusLabel.text = "Checking live server status...";
            maintenanceStatusLabel.color = RoatanVisualAssets.OrientationGold;
        }

        remoteConfigManager.RefreshConfig(force: true, ok =>
        {
            if (maintenanceRefreshBtn != null) maintenanceRefreshBtn.interactable = true;
            if (!ok)
            {
                if (maintenanceStatusLabel != null)
                {
                    maintenanceStatusLabel.text = "Unable to reach server. Offline play is still ready.";
                    maintenanceStatusLabel.color = RoatanVisualAssets.SunsetCoral;
                }
                return;
            }

            if (remoteConfigManager.IsMaintenanceActive(out string latestMsg))
            {
                if (maintenanceMessageLabel != null) maintenanceMessageLabel.text = latestMsg;
                if (maintenanceStatusLabel != null)
                {
                    maintenanceStatusLabel.text = "Maintenance is still active. Please check back soon.";
                    maintenanceStatusLabel.color = RoatanVisualAssets.OrientationGold;
                }
            }
            else
            {
                maintenanceModal.SetActive(false);
                OpenOnlineScreen();
            }
        });
    }

    private void OnGoPremiumRefreshClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (remoteConfigManager == null) return;
        if (goPremiumRefreshBtn != null) goPremiumRefreshBtn.interactable = false;
        if (goPremiumStatusLabel != null)
        {
            goPremiumStatusLabel.text = "Refreshing LiveOps entitlements from server...";
            goPremiumStatusLabel.color = RoatanVisualAssets.OrientationGold;
        }

        remoteConfigManager.RefreshConfig(force: true, ok =>
        {
            if (goPremiumRefreshBtn != null) goPremiumRefreshBtn.interactable = true;
            if (!ok)
            {
                if (goPremiumStatusLabel != null)
                {
                    goPremiumStatusLabel.text = "Could not reach server. Check connection and try again.";
                    goPremiumStatusLabel.color = RoatanVisualAssets.SunsetCoral;
                }
                return;
            }

            RefreshLiveOpsUI();
            if (remoteConfigManager.IsPremium)
            {
                if (goPremiumStatusLabel != null)
                {
                    goPremiumStatusLabel.text = "Roatán Domino Premium is active! All PRO features unlocked.";
                    goPremiumStatusLabel.color = new Color(0.40f, 0.95f, 0.65f);
                }
                goPremiumModal.SetActive(false);
            }
            else
            {
                if (goPremiumStatusLabel != null)
                {
                    goPremiumStatusLabel.text = "Status synced: Standard account (sign in online to sync account entitlements).";
                    goPremiumStatusLabel.color = new Color(0.76f, 0.90f, 0.96f);
                }
            }
        });
    }

    private GameObject CreateGoldProBadge(Transform parent, Vector2 anchoredPos, bool compact = false)
    {
        Vector2 size = compact ? new Vector2(90f, 34f) : new Vector2(112f, 40f);
        GameObject pill = CreateCard(parent, "ProBadge", RoatanVisualAssets.OrientationGold, anchoredPos, size);
        Image pillImg = pill.GetComponent<Image>();
        pillImg.raycastTarget = false;
        CreateOutline(pill.transform, new Color(0.05f, 0.13f, 0.22f, 0.95f));
        CreateIcon(pill.transform, "ProLock", RoatanVisualAssets.IconLockSprite, new Color(0.05f, 0.13f, 0.22f, 1f), new Vector2(compact ? -24f : -30f, 0f), compact ? new Vector2(18f, 18f) : new Vector2(22f, 22f));
        TMP_Text txt = CreateText(pill.transform, "ProTxt", "PRO", compact ? 16 : 19, FontStyles.Bold, new Color(0.05f, 0.13f, 0.22f, 1f), new Vector2(compact ? 11f : 13f, 0f), new Vector2(size.x - 24f, size.y - 4f));
        txt.raycastTarget = false;
        return pill;
    }

    private void OnManualCheckForUpdatesClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (appUpdateService == null) return;

        SetDrawerUpdateStatus("Checking for updates...", new Color(0.08f, 0.28f, 0.38f, 0.96f), RoatanVisualAssets.BrightGold);
        appUpdateService.CheckForUpdates(isManual: true, OnAppUpdateCheckCompleted);
    }

    private void OnAppUpdateCheckCompleted(AppUpdateCheckResult result)
    {
        if (result == null) return;

        RefreshUpdateBadges();

        if (result.Status == AppUpdateStatus.MandatoryUpdate)
        {
            // Mandatory update blocks multiplayer lobby access and displays non-dismissable prompt
            onlineController?.HideOnline();
            if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
            string latestVer = !string.IsNullOrWhiteSpace(result.VersionInfo?.LatestVersion) ? result.VersionInfo.LatestVersion : RoatanBuildConstants.ClientVersion;
            SetDrawerUpdateStatus($"UPDATE REQUIRED (v{latestVer})", new Color(0.66f, 0.16f, 0.18f, 0.98f), Color.white);
            ShowAppUpdateModal(result.VersionInfo, isMandatory: true);
            return;
        }

        if (result.Status == AppUpdateStatus.OptionalUpdate)
        {
            string latestVer = !string.IsNullOrWhiteSpace(result.VersionInfo?.LatestVersion) ? result.VersionInfo.LatestVersion : RoatanBuildConstants.ClientVersion;
            SetDrawerUpdateStatus($"UPDATE AVAILABLE (v{latestVer})", new Color(0.56f, 0.36f, 0.08f, 0.96f), RoatanVisualAssets.BrightGold);
            if (utilityDrawerOverlay != null) utilityDrawerOverlay.SetActive(false);
            ShowAppUpdateModal(result.VersionInfo, isMandatory: false);
            return;
        }

        if (!result.IsManual)
        {
            // Fail silently on network timeout/offline during startup so offline/local play is never blocked
            return;
        }

        if (result.Status == AppUpdateStatus.UpToDate)
        {
            string installedVer = RoatanAppUpdateService.GetInstalledVersionDisplay();
            SetDrawerUpdateStatus($"YOU'RE UP TO DATE ({installedVer})", new Color(0.08f, 0.42f, 0.26f, 0.98f), Color.white);
        }
        else
        {
            string msg = !string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? result.ErrorMessage
                : "Could not reach update server — check connection";
            SetDrawerUpdateStatus(msg, new Color(0.56f, 0.20f, 0.16f, 0.96f), Color.white);
        }
    }

    private void ShowAppUpdateModal(AppVersionInfo info, bool isMandatory)
    {
        if (appUpdateModal == null) return;

        string installedVer = RoatanAppUpdateService.GetInstalledVersionDisplay();
        string latestVer = !string.IsNullOrWhiteSpace(info?.LatestVersion) ? info.LatestVersion.Trim() : RoatanBuildConstants.ClientVersion;
        int latestCode = info != null && info.LatestVersionCode > 0 ? info.LatestVersionCode : RoatanBuildConstants.ClientVersionCode;
        string notes = !string.IsNullOrWhiteSpace(info?.ReleaseNotes)
            ? info.ReleaseNotes.Trim()
            : RoatanBuildConstants.DefaultReleaseNotes;

        if (appUpdateTitleLabel != null)
        {
            appUpdateTitleLabel.text = isMandatory ? "UPDATE REQUIRED" : "UPDATE AVAILABLE";
            appUpdateTitleLabel.color = isMandatory ? RoatanVisualAssets.NotificationCoral : RoatanVisualAssets.BrightGold;
        }
        if (appUpdateModalOutline != null)
        {
            appUpdateModalOutline.color = isMandatory ? RoatanVisualAssets.NotificationCoral : RoatanVisualAssets.BrightGold;
        }
        if (appUpdateBadgeDiscImg != null)
        {
            appUpdateBadgeDiscImg.color = isMandatory ? new Color(0.68f, 0.18f, 0.20f, 1f) : new Color(0.08f, 0.36f, 0.42f, 1f);
        }
        if (appUpdateVersionLabel != null)
        {
            appUpdateVersionLabel.text = $"Installed: {installedVer} (Build {RoatanBuildConstants.ClientVersionCode})   •   Latest: v{latestVer} (Build {latestCode})";
        }
        if (appUpdateNotesLabel != null)
        {
            appUpdateNotesLabel.text = isMandatory
                ? $"This version is no longer supported for online multiplayer. Please update to v{latestVer} to continue playing online.\n\n{notes}"
                : notes;
        }
        if (appUpdateLaterBtn != null)
        {
            appUpdateLaterBtn.gameObject.SetActive(!isMandatory);
        }

        appUpdateModal.transform.SetAsLastSibling();
        appUpdateModal.SetActive(true);
    }

    private void RefreshUpdateBadges()
    {
        bool showBadge = appUpdateService != null && appUpdateService.HasAnyUpdateAvailable;
        if (homeMenuUpdateBadgeObj != null) homeMenuUpdateBadgeObj.SetActive(showBadge);
        if (drawerUpdateBadgeObj != null) drawerUpdateBadgeObj.SetActive(showBadge);
        if (drawerUpdateVersionLabel != null)
        {
            drawerUpdateVersionLabel.text = $"Installed: {RoatanAppUpdateService.GetInstalledVersionDisplay()} (Build {RoatanBuildConstants.ClientVersionCode})";
        }
    }

    private void SetDrawerUpdateStatus(string message, Color bgColor, Color textColor)
    {
        if (drawerUpdateStatusBannerObj == null || drawerUpdateStatusLabel == null) return;
        drawerUpdateStatusBannerObj.SetActive(!string.IsNullOrWhiteSpace(message));
        if (drawerUpdateStatusBannerBg != null) drawerUpdateStatusBannerBg.color = bgColor;
        drawerUpdateStatusLabel.text = message;
        drawerUpdateStatusLabel.color = textColor;
    }

    private GameObject CreateExclamationBadge(Transform parent, string name, Color badgeColor, Vector2 anchor, Vector2 anchoredPos, float diameter)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.AddComponent<RectTransform>();
        rootRect.anchorMin = anchor;
        rootRect.anchorMax = anchor;
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.anchoredPosition = anchoredPos;
        rootRect.sizeDelta = new Vector2(diameter, diameter);

        Image outlineImg = root.AddComponent<Image>();
        outlineImg.sprite = RoatanVisualAssets.CircleSprite;
        outlineImg.color = new Color(0.05f, 0.11f, 0.16f, 0.96f);
        outlineImg.raycastTarget = false;

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(root.transform, false);
        RectTransform fillRect = fillObj.AddComponent<RectTransform>();
        fillRect.anchoredPosition = Vector2.zero;
        fillRect.sizeDelta = new Vector2(diameter - 4f, diameter - 4f);
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.sprite = RoatanVisualAssets.CircleSprite;
        fillImg.color = badgeColor;
        fillImg.raycastTarget = false;

        CreateIcon(fillObj.transform, "BangIcon", RoatanVisualAssets.IconExclamationSprite, Color.white, Vector2.zero, new Vector2(diameter * 0.64f, diameter * 0.64f));
        return root;
    }

    private OpponentSeatUI CreateOpponentSeat(Transform parent, string name, Vector2 anchor, Vector2 anchoredPos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPos;

        Image bg = obj.AddComponent<Image>();
        bg.sprite = RoatanVisualAssets.RoundedCardSprite;
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.06f, 0.17f, 0.22f, 0.88f);
        bg.raycastTarget = false;

        GameObject ringObj = new GameObject("TurnRing");
        ringObj.transform.SetParent(obj.transform, false);
        RectTransform ringRect = ringObj.AddComponent<RectTransform>();
        ringRect.anchorMin = Vector2.zero;
        ringRect.anchorMax = Vector2.one;
        ringRect.offsetMin = Vector2.zero;
        ringRect.offsetMax = Vector2.zero;
        Image ringImg = ringObj.AddComponent<Image>();
        ringImg.sprite = RoatanVisualAssets.RoundedOutlineSprite;
        ringImg.type = Image.Type.Sliced;
        ringImg.color = new Color(1f, 1f, 1f, 0.15f);
        ringImg.raycastTarget = false;

        TMP_Text nameTxt = CreateText(obj.transform, "Name", "Bot", 22, FontStyles.Bold, Color.white, new Vector2(0f, size.y * 0.24f), new Vector2(size.x - 14f, 28f));
        nameTxt.raycastTarget = false;
        TMP_Text countTxt = CreateText(obj.transform, "Count", "7 tiles", 20, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-size.x * 0.22f, -size.y * 0.20f), new Vector2(size.x * 0.52f, 26f));
        countTxt.raycastTarget = false;
        TMP_Text scoreTxt = CreateText(obj.transform, "Score", "0/6 W", 19, FontStyles.Normal, new Color(0.78f, 0.90f, 0.94f), new Vector2(size.x * 0.24f, -size.y * 0.20f), new Vector2(size.x * 0.44f, 26f));
        scoreTxt.raycastTarget = false;

        // Compact muted Pass-Suit Pip Row directly beneath each nameplate
        GameObject pipsRowObj = new GameObject("PassedPipsRow");
        pipsRowObj.transform.SetParent(obj.transform, false);
        RectTransform pipsRect = pipsRowObj.AddComponent<RectTransform>();
        pipsRect.anchorMin = new Vector2(0.5f, 0f);
        pipsRect.anchorMax = new Vector2(0.5f, 0f);
        pipsRect.pivot = new Vector2(0.5f, 1f);
        pipsRect.anchoredPosition = new Vector2(0f, -5f);
        pipsRect.sizeDelta = new Vector2(size.x + 12f, 28f);

        HorizontalLayoutGroup pipsHlg = pipsRowObj.AddComponent<HorizontalLayoutGroup>();
        pipsHlg.childAlignment = TextAnchor.MiddleCenter;
        pipsHlg.spacing = 4f;
        pipsHlg.childControlWidth = false;
        pipsHlg.childControlHeight = false;
        pipsRowObj.SetActive(false);

        return new OpponentSeatUI
        {
            Root = obj,
            Background = bg,
            TurnRing = ringImg,
            NameText = nameTxt,
            CountText = countTxt,
            ScoreText = scoreTxt,
            PassedPipsRow = pipsRect
        };
    }

    private Button CreateModeCard(
        Transform parent,
        string name,
        string title,
        string desc,
        Vector2 pos,
        UnityEngine.Events.UnityAction onClick,
        out TMP_Text titleText,
        out TMP_Text descText)
    {
        GameObject card = CreateCard(parent, name, new Color(0.08f, 0.21f, 0.27f, 0.92f), pos, new Vector2(920f, 152f));
        Button btn = card.AddComponent<Button>();
        btn.targetGraphic = card.GetComponent<Image>();
        btn.onClick.AddListener(onClick);

        GameObject border = new GameObject("Border");
        border.transform.SetParent(card.transform, false);
        RectTransform bRect = border.AddComponent<RectTransform>();
        bRect.anchorMin = Vector2.zero;
        bRect.anchorMax = Vector2.one;
        bRect.offsetMin = Vector2.zero;
        bRect.offsetMax = Vector2.zero;
        Image bImg = border.AddComponent<Image>();
        bImg.sprite = RoatanVisualAssets.RoundedOutlineSprite;
        bImg.type = Image.Type.Sliced;
        bImg.color = new Color(0.95f, 0.74f, 0.24f, 0.55f);
        bImg.raycastTarget = false;

        titleText = CreateText(card.transform, "Title", title, 34, FontStyles.Bold, Color.white, new Vector2(0f, 28f), new Vector2(850f, 48f));
        titleText.raycastTarget = false;
        descText = CreateText(card.transform, "Desc", desc, 23, FontStyles.Normal, new Color(0.84f, 0.94f, 0.96f), new Vector2(0f, -26f), new Vector2(850f, 48f));
        descText.raycastTarget = false;
        return btn;
    }

    private GameObject CreateStretchPanel(Transform parent, string name, Color color)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        if (color.a > 0.001f)
        {
            Image img = obj.AddComponent<Image>();
            img.color = color;
        }
        return obj;
    }

    private GameObject CreateCard(Transform parent, string name, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        Image img = obj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.RoundedCardSprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        return obj;
    }

    private Button CreatePillButton(Transform parent, string name, string label, Color color, Vector2 pos, Vector2 size, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = CreateCard(parent, name, color, pos, size);
        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = obj.GetComponent<Image>();
        btn.onClick.AddListener(onClick);

        if (!string.IsNullOrEmpty(label))
        {
            TMP_Text txt = CreateText(obj.transform, "Label", label, fontSize, FontStyles.Bold, Color.white, Vector2.zero, size - new Vector2(20f, 10f));
            txt.raycastTarget = false;
        }
        return btn;
    }

    private static Image CreateOutline(Transform parent, Color color)
    {
        GameObject outlineObj = new GameObject("Outline");
        outlineObj.transform.SetParent(parent, false);
        RectTransform rect = outlineObj.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image img = outlineObj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.RoundedOutlineSprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Image CreateIcon(Transform parent, string name, Sprite sprite, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        Image img = obj.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private Button CreateCircleButton(Transform parent, string name, string label, Color fillColor, Vector2 pos, float diameter, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(diameter, diameter);
        Image img = obj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.CircleSprite;
        img.color = fillColor;

        GameObject ring = new GameObject("Ring");
        ring.transform.SetParent(obj.transform, false);
        RectTransform rRect = ring.AddComponent<RectTransform>();
        rRect.anchorMin = Vector2.zero;
        rRect.anchorMax = Vector2.one;
        rRect.offsetMin = Vector2.zero;
        rRect.offsetMax = Vector2.zero;
        Image rImg = ring.AddComponent<Image>();
        rImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        rImg.color = new Color(0.95f, 0.74f, 0.24f, 0.85f);
        rImg.raycastTarget = false;

        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        TMP_Text txt = CreateText(obj.transform, "Label", label, fontSize, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(diameter, diameter));
        txt.raycastTarget = false;
        return btn;
    }

    private TMP_InputField CreateInputField(Transform parent, string name, string placeholder, string initialValue, Vector2 pos, Vector2 size, bool isPassword = false)
    {
        GameObject obj = CreateCard(parent, name, new Color(0.04f, 0.11f, 0.16f, 1f), pos, size);

        GameObject textArea = new GameObject("TextArea");
        textArea.transform.SetParent(obj.transform, false);
        RectTransform taRect = textArea.AddComponent<RectTransform>();
        taRect.anchorMin = Vector2.zero;
        taRect.anchorMax = Vector2.one;
        taRect.offsetMin = new Vector2(18f, 6f);
        taRect.offsetMax = new Vector2(-18f, -6f);
        textArea.AddComponent<RectMask2D>();

        TMP_Text ph = CreateText(textArea.transform, "Placeholder", placeholder, 26, FontStyles.Italic, new Color(0.55f, 0.68f, 0.74f, 0.85f), Vector2.zero, Vector2.zero);
        RectTransform phRect = ph.GetComponent<RectTransform>();
        phRect.anchorMin = Vector2.zero;
        phRect.anchorMax = Vector2.one;
        phRect.offsetMin = Vector2.zero;
        phRect.offsetMax = Vector2.zero;
        ph.alignment = TextAlignmentOptions.MidlineLeft;
        ph.enableWordWrapping = false;

        TMP_Text txt = CreateText(textArea.transform, "Text", "", 27, FontStyles.Normal, Color.white, Vector2.zero, Vector2.zero);
        RectTransform tRect = txt.GetComponent<RectTransform>();
        tRect.anchorMin = Vector2.zero;
        tRect.anchorMax = Vector2.one;
        tRect.offsetMin = Vector2.zero;
        tRect.offsetMax = Vector2.zero;
        txt.alignment = TextAlignmentOptions.MidlineLeft;
        txt.enableWordWrapping = false;

        TMP_InputField input = obj.AddComponent<TMP_InputField>();
        input.textViewport = taRect;
        input.textComponent = txt;
        input.placeholder = ph;
        input.contentType = isPassword ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        input.text = initialValue ?? string.Empty;

        return input;
    }

    private TMP_Text CreateText(Transform parent, string name, string content, int fontSize, FontStyles style, Color color, Vector2 pos, Vector2 size)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        if (uiFont != null)
        {
            tmp.font = uiFont;
        }
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = true;
        return tmp;
    }
}
