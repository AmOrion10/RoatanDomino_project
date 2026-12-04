using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Chat;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Teams;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;

using Newtonsoft.Json.Linq;

using TMPro;

using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public enum RoatanServerPreset
{
    Production = 0,
    CustomTunnel = 1,
    Localhost = 2
}

public class RoatanOnlineController : MonoBehaviour
{
    private const string PrefHostKey = "RoatanDomino_ServerHost";
    private const string PrefPortKey = "RoatanDomino_ServerPort";
    private const string PrefServerUrlKey = "RoatanDomino_ServerUrl";
    private const string PrefServerPresetKey = "RoatanDomino_ServerPreset";
    private const string PrefCustomServerUrlKey = "RoatanDomino_CustomServerUrl";
    private const string PrefSocialDeviceIdKey = "RoatanDomino_SocialDeviceId";

    private static readonly Regex EmailValidationRegex = new Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    private static readonly Regex UsernameValidationRegex = new Regex(@"^[A-Za-z0-9_]{3,16}$", RegexOptions.Compiled);
    private static readonly Regex HasCapitalRegex = new Regex(@"[A-Z]", RegexOptions.Compiled);
    private static readonly Regex HasNumberOrSymbolRegex = new Regex(@"[\d\W_]", RegexOptions.Compiled);

    public const string ProductionServerUrl = "https://domino.roatandomino.com";
    public static event Action ServerEndpointChanged;

    private TMP_FontAsset uiFont;
    private Action onReturnHome;
    private Action onRejoinEnteredMatch;

    private GameObject onlineRoot;
    private GameObject authView;
    private GameObject hubView;
    private GameObject lobbyView;
    private GameObject onlineGameView;

    // Startup / Lobby Rejoin Modal ("Match in Progress — Rejoin?")
    private GameObject rejoinModal;
    private TMP_Text rejoinModalBodyLabel;
    private TMP_Text rejoinModalTimerLabel;
    private Button rejoinConfirmBtn;
    private RoatanMatchSessionStore.ActiveMatchSessionData pendingSavedSession;
    private bool waitingForConnectToCheckRejoin;
    private bool rejoinModalActive;
    private float rejoinModalRemainingSeconds;

    // Header & status
    private TMP_Text titleLabel;
    private TMP_Text backBtnLabel;
    private Image backBtnIconImg;
    private Image backBtnOutlineImg;
    private GameObject onlineMatchMenuOverlay;
    private GameObject onlineMatchMenuMainPanel;
    private GameObject onlineMatchAbandonConfirmPanel;
    private Image onlineMenuSfxSwitchImg;
    private TMP_Text onlineMenuSfxStatusLabel;
    private Image onlineMenuHapticsSwitchImg;
    private TMP_Text onlineMenuHapticsStatusLabel;
    private Image onlineMenuGlowSwitchImg;
    private TMP_Text onlineMenuGlowStatusLabel;
    private TMP_Text connectionBadgeText;
    private Image connectionBadgeBg;
    private GameObject onlineTopConnBadgeObj;
    private GameObject onlineEditServerBtnObj;
    private GameObject onlineMatchSettingsBtnObj;
    private TMP_Text onlineMatchSettingsBtnLabel;
    private GameObject onlineMatchSfxBtnObj;
    private TMP_Text onlineMatchSfxBtnLabel;
    private TMP_Text editServerPillBtnLabel;
    private GameObject serverSettingsDrawer;
    private bool serverSettingsExpanded;
    private GameObject onlineToastCardObj;
    private Image onlineToastIconImg;
    private TMP_Text feedbackToast;

    // Auth view
    private TMP_InputField serverUrlInput;
    private TMP_Text serverEndpointPreviewLabel;
    private readonly Dictionary<RoatanServerPreset, Image> serverPresetBtns = new Dictionary<RoatanServerPreset, Image>();
    private RoatanServerPreset activeServerPreset = RoatanServerPreset.Localhost;
    private bool suppressServerInputEvents;
    private TMP_Text connectBtnLabel;
    private Image signInTabImg;
    private Image registerTabImg;
    private TMP_Text signInTabLabel;
    private TMP_Text registerTabLabel;
    private GameObject authErrorBannerObj;
    private TMP_Text authErrorBannerText;
    private GameObject signInPanel;
    private GameObject registerPanel;
    private TMP_InputField loginUserInput;
    private TMP_InputField loginPassInput;
    private TMP_Text loginShowPassLabel;
    private bool loginPassVisible;
    private TMP_InputField regEmailInput;
    private TMP_InputField regUserInput;
    private TMP_InputField regPassInput;
    private TMP_Text regShowPassLabel;
    private bool regPassVisible;
    private TMP_Text passRuleLenLabel;
    private TMP_Text passRuleCapLabel;
    private TMP_Text passRuleNumSymLabel;
    private TMP_InputField regBirthInput;
    private Button signInSubmitButton;
    private Button registerSubmitButton;
    private Button googleAuthButton;
    private Button facebookAuthButton;
    private Button guestAuthButton;
    private TMP_Text signInSubmitLabel;
    private TMP_Text registerSubmitLabel;

    // Hub view (Tables + Players Roster)
    private Image hubAvatarImg;
    private TMP_Text hubAvatarInitialsLabel;
    private TMP_Text hubWelcomeLabel;
    private GameObject hubProfileBtnObj;
    private GameObject hubSignOutBtnObj;
    private GameObject hubGuestUpgradeBtnObj;
    private GameObject hubGuestExitBtnObj;
    private TMP_Text signOutBtnLabel;
    private Button quickRankedBtn;
    private Image quickRankedBtnImg;
    private Image quickRankedOutlineImg;
    private TMP_Text quickRankedLabel;

    // Guest incognito prompt modal (non-blocking upgrade prompt)
    private const string GuestIncognitoPromptMessage = "Guest Mode is incognito — Create an account to save stats, earn Elo, and join Teams!";
    private GameObject guestGateModal;
    private TMP_Text guestGateModalBody;

    // Manual Auth (Register / Sign In) timeout & retry state
    private const float ManualAuthTimeoutSeconds = 15f;
    private Coroutine manualAuthTimeoutCoroutine;
    private int manualAuthAttemptSequence;
    private bool manualAuthInFlight;
    private bool manualAuthIsRegistration;

    // OAuth Account Chooser & Browser Wait Modal
    private const float OAuthFocusReturnTimeoutSeconds = 15f;
    private const float OAuthRedeemTimeoutSeconds = 15f;
    private const float OAuthMaxBackgroundWaitSeconds = 180f;
    private const float OAuthPollIntervalSeconds = 1.25f;

    private Coroutine oauthFlowCoroutine;
    private Coroutine oauthFocusPollCoroutine;
    private Coroutine oauthRedeemTimeoutCoroutine;
    private int oauthAttemptSequence;
    private string pendingOAuthProvider;
    private string pendingOAuthState;
    private string pendingOAuthHttpBase;
    private bool oauthCodeSubmitted;
    private bool oauthExternalFlowActive;
    private bool oauthPollRequestInFlight;
    private bool oauthLostFocusWhilePending;
    private float oauthBrowserLaunchedRealtime = -1f;
    private float oauthFocusRegainedRealtime = -1f;
    private readonly HashSet<string> redeemedOAuthCodes = new HashSet<string>(StringComparer.Ordinal);
    private string lastProcessedDeepLinkUrl;
    private GameObject oauthWaitingModal;
    private TMP_Text oauthWaitingLabel;

    // Player Profile & Delete Account Modals
    private GameObject profileModal;
    private Image profileModalAvatarImg;
    private TMP_Text profileModalAvatarInitials;
    private TMP_Text profileModalNameLabel;
    private TMP_Text profileModalEmailLabel;
    private TMP_Text profileModalProviderBadge;
    private TMP_Text profileModalStatsLabel;
    private TMP_Text profileModalStatusLabel;
    private Button profileAdoptSocialBtn;
    private GameObject profileChangePhotoBtnObj;
    private GameObject profileDeleteAccountBtnObj;
    private GameObject profileGuestUpgradeBtnObj;

    private GameObject deleteAccountModal;
    private TMP_InputField deleteConfirmInput;
    private TMP_Text deleteConfirmBtnLabel;
    private TMP_Text deleteConfirmErrorLabel;
    private bool deleteConfirmSecondTapArmed;
    private TMP_Text createLobbyBtnLabel;
    private TMP_Text joinCodeBtnLabel;
    private TMP_Text refreshLobbiesBtnLabel;
    private TMP_InputField createLobbyNameInput;
    private TMP_InputField joinCodeInput;
    private enum HubBrowserTab
    {
        Tables = 0,
        Players = 1,
        Leaderboard = 2,
        Teams = 3,
        Chat = 4
    }

    private sealed class PlayerActionProfileData
    {
        public long UserId;
        public string Username;
        public string AvatarBase64;
        public int Elo;
        public int Wins;
        public int Losses;
        public int WinAssists;
        public int TotalMoves;
        public int OptimalMoves;
        public double AverageTurnSeconds;
        public bool IsOnline;
        public long? TeamId;
        public string TeamTag;
    }

    private static readonly int[] TeamMinEloOptions = { 100, 500, 900, 1200, 1500, 1800, 2100 };
    private static readonly int[] OpenChallengeMinEloOptions = { 100, 900, 1200, 1500 };

    private OpenTeamChallengesDto latestOpenChallenges;
    private MatchFormat openChSelectedMode = MatchFormat.SIX_LOV;
    private TableStyle openChSelectedVariant = TableStyle.DRAW;
    private int openChMinEloIndex = 0;
    private bool openChRequireHumansOnly = false;

    private Image hubTablesTabImg;
    private Image hubPlayersTabImg;
    private Image hubLeaderboardTabImg;
    private Image hubTeamsTabImg;
    private GameObject hubTeamsTabObj;
    private GameObject hubTeamsProBadgeObj;
    private GameObject lbTeamsSubTabObj;
    private GameObject lbTeamsProBadgeObj;
    private GameObject createTableCardObj;
    private GameObject createTableProBadgeObj;
    private GameObject joinCodeProBadgeObj;
    private GameObject createVerticalStyleBtnObj;
    private GameObject createVerticalStyleProBadgeObj;
    private GameObject lobbyVerticalStyleProBadgeObj;
    private Image onlineHandDockImg;
    private Image hubChatTabImg;
    private Image hubTablesTabIconImg;
    private Image hubPlayersTabIconImg;
    private Image hubLeaderboardTabIconImg;
    private Image hubTeamsTabIconImg;
    private Image hubChatTabIconImg;
    private Image hubRefreshTabIconImg;
    private GameObject hubTeamsPendingBadgeObj;
    private TMP_Text hubTablesTabLabel;
    private TMP_Text hubPlayersTabLabel;
    private TMP_Text hubLeaderboardTabLabel;
    private TMP_Text hubTeamsTabLabel;
    private TMP_Text hubChatTabLabel;
    private GameObject hubTablesScrollObj;
    private GameObject hubPlayersScrollObj;
    private GameObject hubLeaderboardViewObj;
    private GameObject hubTeamsScrollObj;
    private GameObject hubChatViewObj;
    private HubBrowserTab activeHubTab = HubBrowserTab.Tables;
    private RectTransform lobbiesListContent;
    private RectTransform playersRosterContent;
    private RectTransform leaderboardListContent;
    private RectTransform teamsContentRoot;
    private GameObject leaderboardSelfBannerCard;
    private Image leaderboardSelfAvatarImg;
    private TMP_Text leaderboardSelfAvatarInitials;
    private TMP_Text leaderboardSelfRankLabel;
    private TMP_Text leaderboardSelfNameTierLabel;
    private TMP_Text leaderboardSelfStatsLabel;
    private bool leaderboardShowingTeams;
    private Image lbPlayersSubTabImg;
    private Image lbTeamsSubTabImg;
    private TMP_Text lbPlayersSubTabLabel;
    private TMP_Text lbTeamsSubTabLabel;
    private GameObject lbPlayersSubViewObj;
    private GameObject lbTeamsSubViewObj;
    private GameObject teamLeaderboardSelfCard;
    private TMP_Text teamLeaderboardSelfRankLabel;
    private TMP_Text teamLeaderboardSelfNameTierLabel;
    private TMP_Text teamLeaderboardSelfStatsLabel;
    private RectTransform teamLeaderboardListContent;
    private readonly List<GameObject> spawnedLobbyRows = new List<GameObject>();
    private readonly List<GameObject> spawnedRosterRows = new List<GameObject>();
    private readonly List<GameObject> spawnedLeaderboardRows = new List<GameObject>();
    private readonly List<GameObject> spawnedTeamLeaderboardRows = new List<GameObject>();
    private readonly List<GameObject> spawnedTeamSectionObjs = new List<GameObject>();
    private readonly List<PlayerPresenceDto> latestRoster = new List<PlayerPresenceDto>();
    private LeaderboardDto latestLeaderboard;
    private TeamLeaderboardDto latestTeamLeaderboard;
    private MyTeamDetailsDto myTeamDetails;
    private TeamsListDto latestTeamsList;
    private string createTeamNameDraft = string.Empty;
    private string createTeamTagDraft = string.Empty;
    private TeamJoinPolicy createTeamJoinPolicy = TeamJoinPolicy.Open;
    private int createTeamMinEloIndex = 0;
    private TeamActivityRequirement createTeamActivityReq = TeamActivityRequirement.Any;
    private string teamSearchQuery = string.Empty;
    private string editTeamNameDraft = string.Empty;
    private string editTeamTagDraft = string.Empty;
    private TeamJoinPolicy editTeamJoinPolicy = TeamJoinPolicy.Open;
    private int editTeamMinEloIndex = 0;
    private TeamActivityRequirement editTeamActivityReq = TeamActivityRequirement.Any;
    private long editTeamDraftTeamId = -1;
    private string teamInviteUsernameDraft = string.Empty;
    private int createLobbyMaxPlayers = 4;
    private TableStyle createTableStyle = TableStyle.BLOCK;
    private RoatanTableStyle createBoardTableStyle = RoatanTableStyle.Horizontal;
    private MatchFormat createMatchFormat = MatchFormat.SIX_LOV;
    private bool createOneOnePlayoff = false;
    private readonly Dictionary<int, Image> createMaxPlayerBtns = new Dictionary<int, Image>();
    private readonly Dictionary<int, GameObject> createMaxPlayerObjs = new Dictionary<int, GameObject>();
    private readonly Dictionary<TableStyle, Image> createTableStyleBtns = new Dictionary<TableStyle, Image>();
    private readonly Dictionary<RoatanTableStyle, Image> createBoardTableStyleBtns = new Dictionary<RoatanTableStyle, Image>();
    private readonly Dictionary<MatchFormat, Image> createMatchFormatBtns = new Dictionary<MatchFormat, Image>();
    private Button createOneOnePlayoffBtn;
    private Image createOneOnePlayoffImg;
    private TMP_Text createOneOnePlayoffLabel;
    private int createTurnTimerSeconds = RoatanGameSettings.DefaultTurnTimerSeconds;
    private int createAutoSkipSeconds = RoatanGameSettings.DefaultAutoSkipSeconds;
    private TMP_Text createTurnTimerValueLabel;
    private TMP_Text createAutoSkipValueLabel;

    // In-Table Waiting Room (Visual 4-Seat / 2-Seat Table Diagram, Host Bot Controls & Invites)
    private TMP_Text lobbyTitleLabel;
    private TMP_Text lobbyInfoLabel;
    private TMP_Text lobbyTimerLabel;
    private RectTransform tableDiagramRoot;
    private TMP_Text tableFeltLabel;
    private TMP_Text lobbyTableStyleLabel;
    private readonly Dictionary<RoatanTableStyle, Button> lobbyTableStyleBtnRefs = new Dictionary<RoatanTableStyle, Button>();
    private readonly Dictionary<RoatanTableStyle, Image> lobbyTableStyleBtns = new Dictionary<RoatanTableStyle, Image>();
    private readonly List<GameObject> spawnedSeatCards = new List<GameObject>();
    private Button startMatchBtn;
    private Image startMatchBtnImg;
    private TMP_Text startMatchBtnLabel;
    private Button readyBtnObj;
    private TMP_Text readyBtnLabel;
    private Image readyBtnImg;
    private Image readyToggleSwitchImg;
    private GameObject readyPromptBannerObj;
    private Image readyPromptBannerBg;
    private TMP_Text readyPromptBannerLabel;
    private bool readyPromptPulseActive;
    private float readyPromptPulsePhase;
    private float lastReadyPromptSoundTime = -10f;
    private TMP_Text leaveLobbyBtnLabel;
    private bool localReady;
    private LobbyDto currentLobby;
    private readonly List<Image> liveBroadcastBadgeImgs = new List<Image>();
    private float liveBroadcastPulsePhase;

    private sealed class LiveRejoinRowTracker
    {
        public int MatchId;
        public string MatchName;
        public float RemainingSeconds;
        public Button ActionButton;
        public Image ActionButtonImg;
        public TMP_Text ActionButtonLabel;
        public TMP_Text TitleLabel;
        public int SpectatorCount;
        public int NumberOfPlayer;
        public int MaxNumberOfPlayer;
        public bool SwitchedToSpectate;
    }

    private readonly List<LiveRejoinRowTracker> liveRejoinRowTrackers = new List<LiveRejoinRowTracker>();

    // Table Invite Modal (Incoming + Send Invite Popover)
    private GameObject incomingInviteModal;
    private TMP_Text incomingInviteBodyLabel;
    private TableInviteDto pendingIncomingInvite;
    private GameObject invitePlayersModal;
    private RectTransform invitePlayersListContent;
    private readonly List<GameObject> spawnedInviteModalRows = new List<GameObject>();

    // Team Challenge Modals (Send Challenge + Incoming Crew Challenge)
    private GameObject challengeTeamModal;
    private TMP_Text challengeTeamModalTitle;
    private TeamLeaderboardEntryDto challengeTargetTeam;
    private MatchFormat challengeSelectedMode = MatchFormat.SIX_LOV;
    private TableStyle challengeSelectedVariant = TableStyle.DRAW;
    private Image challengeModeSixLovImg;
    private Image challengeModeTwoBestImg;
    private Image challengeVariantDrawImg;
    private Image challengeVariantBlockImg;
    private GameObject incomingTeamChallengeModal;
    private TMP_Text incomingTeamChallengeTitle;
    private TMP_Text incomingTeamChallengeBody;
    private Button incomingTeamChallengeAcceptBtn;
    private TMP_Text incomingTeamChallengeAcceptLabel;
    private Button incomingTeamChallengeDeclineBtn;
    private TMP_Text incomingTeamChallengeDeclineLabel;
    private TeamChallengeDto pendingTeamChallenge;

    // Live Match Spectating State & HUD
    private bool isSpectatingMatch;
    private int spectatingGameId;
    private int liveSpectatorCount;
    private string spectatingMatchTitle = string.Empty;
    private readonly List<PlayerDto> spectatingPlayers = new List<PlayerDto>();
    private GameObject onlineSpectatorBadgeObj;
    private TMP_Text onlineSpectatorBadgeLabel;
    private Button onlineLeaveSpectateBtn;

    // Player Action Card & Direct Player Challenge Modals
    private GameObject playerActionModal;
    private Image playerActionAvatarImg;
    private TMP_Text playerActionAvatarInitials;
    private TMP_Text playerActionNameTierLabel;
    private TMP_Text playerActionStatsLabel;
    private Button playerActionChallengeBtn;
    private Button playerActionMessageBtn;
    private Button playerActionInviteTeamBtn;
    private PlayerActionProfileData selectedActionPlayer;

    private GameObject directChallengeModal;
    private TMP_Text directChallengeModalTitle;
    private MatchFormat directChallengeMode = MatchFormat.TWO_BEST;
    private TableStyle directChallengeVariant = TableStyle.DRAW;
    private Image directChallengeTwoBestImg;
    private Image directChallengeCutThroatImg;
    private Image directChallengeDrawImg;
    private Image directChallengeBlockImg;

    private GameObject incomingDirectChallengeModal;
    private TMP_Text incomingDirectChallengeBody;
    private DirectChallengeDto pendingDirectChallenge;

    // Team Chat & Direct Messages UI & State
    private bool chatShowingDirectMessages;
    private long activeDmPartnerUserId;
    private string activeDmPartnerUsername = string.Empty;
    private Image chatTeamSubTabImg;
    private Image chatDmSubTabImg;
    private TMP_Text chatTeamSubTabLabel;
    private TMP_Text chatDmSubTabLabel;
    private GameObject hubChatBellBadgeObj;
    private Image hubChatBellGlowImg;
    private Image hubChatBellIconImg;
    private GameObject chatTeamUnreadBadgeObj;
    private GameObject chatDmUnreadBadgeObj;
    private float chatNotifPulsePhase;
    private TMP_Text chatActiveChannelHeader;
    private RectTransform chatDmPartnersContent;
    private GameObject chatDmPartnersStripObj;
    private RectTransform chatMessagesListContent;
    private TMP_InputField chatComposeInput;
    private readonly List<GameObject> spawnedChatPartnerChips = new List<GameObject>();
    private readonly List<GameObject> spawnedChatMessageRows = new List<GameObject>();
    private readonly List<ChatMessageDto> teamChatMessages = new List<ChatMessageDto>();
    private readonly Dictionary<long, List<ChatMessageDto>> dmThreadsByUserId = new Dictionary<long, List<ChatMessageDto>>();
    private readonly Dictionary<long, string> dmPartnerNamesByUserId = new Dictionary<long, string>();
    private int unreadTeamChatCount;
    private readonly Dictionary<long, int> unreadDmCountByUserId = new Dictionary<long, int>();

    // Online Match View (Roatan Tropical Tabletop!)
    private TMP_Text onlineMatchHeader;
    private TMP_Text onlineMatchStatus;
    private RoatanBoardView onlineBoardView;
    private RectTransform onlineBoardContent;
    private RectTransform onlineTilesLayer;
    private RectTransform onlineSlotsLayer;
    private Button onlineRecenterBtn;
    private TMP_Text onlineRecenterBtnLabel;
    private RectTransform onlineHandContent;
    private RectTransform onlineHandScrollViewport;
    private ScrollRect onlineHandScrollRect;
    private HorizontalLayoutGroup onlineHandLayoutGroup;
    private Button onlineDrawBtn;
    private TMP_Text onlineDrawBtnLabel;
    private Button onlineSlamBtn;
    private Image onlineSlamBtnBg;
    private Image onlineSlamBtnOutline;
    private TMP_Text onlineSlamBtnLabel;
    private bool onlineSlamArmed;
    private GameObject onlineTimerBadgeObj;
    private Image onlineTimerBadgeBg;
    private Image onlineTimerBadgeOutline;
    private TMP_Text onlineTimerLabel;
    private GameObject onlineBotIndicatorObj;
    private Button onlineResumeControlBtn;
    private Button onlineTableTalkBtn;
    private RoatanTableTalkUI onlineTableTalkUI;
    private int activeOnlineGameChatId = -1;
    private int activeOnlineRoomTurnTimerSeconds = MatchTimingConfig.DefaultServerTurnTimerSeconds;
    private int activeOnlineRoomAutoSkipSeconds = MatchTimingConfig.DefaultAutoSkipSeconds;
    private BotSpeedMode activeOnlineRoomBotSpeedMode = MatchTimingConfig.DefaultOnlineBotSpeedMode;
    private GameObject onlineEndOverlay;
    private RectTransform onlineEndCardRect;
    private TMP_Text onlineEndTitleLabel;
    private TMP_Text onlineEndBodyLabel;
    private TMP_Text onlineEndScoreboardHeading;
    private Transform onlineEndScoreboardContainer;
    private readonly List<GameObject> spawnedOnlineEndRows = new List<GameObject>();
    private static readonly Color WinnerGoldColor = new Color(0.910f, 0.725f, 0.192f, 1f);
    private GameObject onlineEndEloBreakdownCard;
    private TMP_Text onlineEndEloBreakdownTitle;
    private TMP_Text onlineEndEloBreakdownBody;
    private MatchEloBreakdownDto latestMatchEloBreakdown;
    private Button onlineEndPrimaryBtn;
    private TMP_Text onlineEndPrimaryBtnLabel;
    private Button onlineEndNewMatchBtn;
    private readonly List<GameObject> onlineBoardObjs = new List<GameObject>();
    private readonly List<GameObject> onlineSlotObjs = new List<GameObject>();
    private readonly List<GameObject> onlineHandObjs = new List<GameObject>();
    private readonly List<DominoDto> onlineHand = new List<DominoDto>();
    private PossibleMovesDto onlinePossibleMoves;
    private DominoDto onlineSelectedDomino;
    private long onlineActiveUserId = -1;
    private readonly GameGridDto onlineGridValue = new GameGridDto(60, 60);

    // Online Match Resilience state (5s Auto-Pass, 10s Turn Timer, 3-Strike Bot Takeover & Instant Reclaim)
    private bool onlineTurnTimerActive;
    private bool onlineIsAutoPassTurn;
    private float onlineTurnTimeRemaining;
    private int onlineConsecutiveAutoPlays;
    private bool onlineIsBotControlled;
    private float onlineBotPacingRemaining;
    private bool onlineTurnActionDispatched;

    // Online Two-Stage Shuffle & Deal Presentation (Stage 1: ~1.8s Shuffle, Stage 2: ~1.2s Deal = 3.0s total)
    private const float OnlineShuffleStageDurationSeconds = 1.8f;
    private const float OnlineDealStageDurationSeconds = 1.2f;
    private const float OnlineTotalPresentationDurationSeconds = OnlineShuffleStageDurationSeconds + OnlineDealStageDurationSeconds;
    private const float OnlineMinScaledPresentationSeconds = 0.9f;

    private enum BufferedOnlinePacketKind
    {
        PlayerPlays,
        ChangePlayerTurn,
        PossibleMoves,
        NumberOfDominoPerPlayer,
        SyncMatchStatePush
    }

    private readonly struct BufferedOnlinePacket
    {
        public readonly BufferedOnlinePacketKind Kind;
        public readonly PlayerPlayDto Play;
        public readonly PlayerTurnDto Turn;
        public readonly PossibleMovesDto Moves;
        public readonly NumberOfDominoPerPlayerDto Counts;
        public readonly RejoinMatchSnapshotDto Snapshot;

        public BufferedOnlinePacket(PlayerPlayDto play)
        {
            Kind = BufferedOnlinePacketKind.PlayerPlays;
            Play = play;
            Turn = null;
            Moves = null;
            Counts = null;
            Snapshot = null;
        }

        public BufferedOnlinePacket(PlayerTurnDto turn)
        {
            Kind = BufferedOnlinePacketKind.ChangePlayerTurn;
            Play = null;
            Turn = turn;
            Moves = null;
            Counts = null;
            Snapshot = null;
        }

        public BufferedOnlinePacket(PossibleMovesDto moves)
        {
            Kind = BufferedOnlinePacketKind.PossibleMoves;
            Play = null;
            Turn = null;
            Moves = moves;
            Counts = null;
            Snapshot = null;
        }

        public BufferedOnlinePacket(NumberOfDominoPerPlayerDto counts)
        {
            Kind = BufferedOnlinePacketKind.NumberOfDominoPerPlayer;
            Play = null;
            Turn = null;
            Moves = null;
            Counts = counts;
            Snapshot = null;
        }

        public BufferedOnlinePacket(RejoinMatchSnapshotDto snapshot)
        {
            Kind = BufferedOnlinePacketKind.SyncMatchStatePush;
            Play = null;
            Turn = null;
            Moves = null;
            Counts = null;
            Snapshot = snapshot;
        }
    }

    private GameObject onlineDealPhasePillObj;
    private TMP_Text onlineDealPhasePillLabel;
    private bool onlineShufflePlaying;
    private bool isFlushingBufferedOnlinePackets;
    private Coroutine onlineShuffleRoutine;
    private int lastShuffledOnlineMatchId;
    private int lastShuffledOnlineHandNumber;
    private readonly List<GameObject> onlineShuffleTiles = new List<GameObject>();
    private readonly Queue<BufferedOnlinePacket> bufferedOnlinePacketsDuringShuffle = new Queue<BufferedOnlinePacket>();

    // Authoritative Online State Sync & Deduplication
    private const float OnlineDealSafetyTimeoutSeconds = 4.0f;
    private const float OnlineSyncInFlightTimeoutSeconds = 3.0f;
    private int activeOnlineMatchId;
    private long lastAppliedOnlineStateVersion;
    private float onlineSyncRetryTimer;
    private float onlineWaitingForDealElapsed;
    private float onlineSyncInFlightElapsed;
    private bool onlineSyncInFlight;
    private string activeOnlineMatchTitle = string.Empty;
    private int activeOnlineHandNumber = 1;
    private MatchFormat activeOnlineMatchFormat = MatchFormat.SIX_LOV;
    private TableStyle activeOnlineTableStyle = TableStyle.BLOCK;
    private RoatanTableStyle activeOnlineBoardTableStyle = RoatanTableStyle.Horizontal;
    private bool activeOnlineOneOnePlayoff;
    private bool activeOnlineIsTeam2v2;
    private readonly Dictionary<int, int> activeOnlineTeamScores = new Dictionary<int, int>();
    private readonly Dictionary<long, int> activeOnlinePlayerScores = new Dictionary<long, int>();
    private readonly Dictionary<long, int> activeOnlineTileCounts = new Dictionary<long, int>();
    private readonly List<PlayerDto> activeOnlinePlayers = new List<PlayerDto>();
    private readonly HashSet<int> spawnedOnlineBoardCellKeys = new HashSet<int>();

    // Post-deal "Call Your Padna!" (CHOOSE_POSER) state for online 2v2 matches
    private bool onlineAwaitingPoserChoice;
    private bool onlinePoserChoiceSubmitted;
    private string onlineChoosePoserPromptHandKey = string.Empty;
    private string onlineChoosePoserWaitingName = string.Empty;
    private float onlineChoosePoserWaitRemaining;
    private readonly List<string> renderedOnlineMoveKeys = new List<string>();

    private IClient subscribedClient;
    private bool isConnecting;
    private bool isSignedIn;

    public bool IsInLiveOnlineMatch =>
        onlineRoot != null && onlineRoot.activeSelf &&
        onlineGameView != null && onlineGameView.activeSelf &&
        !isSpectatingMatch;

    public bool IsInAnyOnlineMatchView =>
        onlineRoot != null && onlineRoot.activeSelf &&
        onlineGameView != null && onlineGameView.activeSelf;

    public RoatanTableStyle ActiveOnlineBoardTableStyle => activeOnlineBoardTableStyle;

    public void RecenterOnlineBoard()
    {
        onlineBoardView?.RecenterBoard();
    }

    public void Initialize(RectTransform safeRoot, TMP_FontAsset font, Action returnHomeCallback, Action onRejoinEnteredMatchCallback = null)
    {
        uiFont = font;
        onReturnHome = returnHomeCallback;
        onRejoinEnteredMatch = onRejoinEnteredMatchCallback;

        SyncCreateTableDefaultsFromSettings();
        BuildOnlineScreen(safeRoot);
        BuildOnlineMatchMenuOverlay(safeRoot);
        BuildRejoinModal(safeRoot);
        BuildIncomingInviteModal(safeRoot);
        BuildInvitePlayersModal(safeRoot);
        BuildChallengeTeamModal(safeRoot);
        BuildIncomingTeamChallengeModal(safeRoot);
        BuildPlayerActionModal(safeRoot);
        BuildDirectChallengeModal(safeRoot);
        BuildIncomingDirectChallengeModal(safeRoot);
        BuildOAuthWaitingModal(safeRoot);
        BuildProfileModal(safeRoot);
        BuildDeleteAccountModal(safeRoot);
        BuildGuestGateModal(safeRoot);
        RoatanLocalization.LanguageChanged += RefreshLocalizedTexts;
        RoatanGameSettings.SettingsChanged += OnOnlineGameSettingsChanged;
        RoatanVisualAssets.ThemeApplied += OnOnlineThemeApplied;
        if (RoatanRemoteConfigManager.Instance != null)
        {
            RoatanRemoteConfigManager.Instance.OnConfigUpdated += OnOnlineRemoteConfigUpdated;
        }
        ServerEndpointChanged += SyncServerEndpointFieldsFromPrefs;
        Application.deepLinkActivated += OnDeepLinkActivated;
        RefreshLocalizedTexts();
        RefreshOnlineSettingsHud();
        RefreshOnlineLiveOpsGates();
        onlineRoot.SetActive(false);
    }

    private void OnOnlineThemeApplied(RoatanThemeDefinition theme)
    {
        _ = theme;
        if (onlineHandDockImg != null)
        {
            onlineHandDockImg.sprite = RoatanVisualAssets.WoodFrameSprite;
        }
        onlineBoardView?.RefreshThemeVisuals();
        if (onlineGameView != null && onlineGameView.activeSelf)
        {
            RebuildOnlineHandUI();
        }
    }

    private void OnOnlineRemoteConfigUpdated(PlayerConfigResponseDto response)
    {
        _ = response;
        RefreshOnlineLiveOpsGates();
    }

    private void SyncCreateTableDefaultsFromSettings()
    {
        createTurnTimerSeconds = RoatanGameSettings.GetOnlineTurnTimerSeconds();
        createAutoSkipSeconds = RoatanGameSettings.AutoSkipSeconds;
    }

    private void OnOnlineGameSettingsChanged()
    {
        RefreshOnlineSettingsHud();
        if (onlineGameView != null && onlineGameView.activeSelf)
        {
            RebuildOnlineHandUI();
        }
    }

    private void RefreshOnlineSettingsHud()
    {
        bool muted = RoatanSoundFX.Instance != null ? RoatanSoundFX.Instance.IsMuted : !RoatanGameSettings.SfxEnabled;
        if (onlineMatchSfxBtnLabel != null)
        {
            onlineMatchSfxBtnLabel.text = muted ? "Muted" : "SFX";
        }
        if (onlineMatchSettingsBtnLabel != null)
        {
            onlineMatchSettingsBtnLabel.text = RoatanLocalization.T("settings");
        }
        RefreshOnlineMatchMenuUI();
    }

    /// <summary>
    /// Checks PlayerPrefs on app startup / lobby initialization for an unexpired active match session
    /// and sends a lightweight CheckActiveMatch handshake to DominoServer.
    /// </summary>
    public void CheckPendingRejoinOnStartup()
    {
        RoatanMatchSessionStore.ActiveMatchSessionData saved = RoatanMatchSessionStore.LoadValidSession();
        if (saved == null || Networking.Instance == null)
        {
            return;
        }

        pendingSavedSession = saved;
        Networking.Instance.ConnectionEvent -= OnConnectionStatusChanged;
        Networking.Instance.ConnectionEvent += OnConnectionStatusChanged;
        SubscribeToCurrentClient();

        if (Networking.Instance.IsConnected && !Networking.Instance.IsOfflineMode && subscribedClient != null)
        {
            waitingForConnectToCheckRejoin = false;
            SendCheckActiveMatch(saved);
        }
        else if (!isConnecting)
        {
            waitingForConnectToCheckRejoin = true;
            isConnecting = true;
            if (!string.IsNullOrWhiteSpace(saved.ServerUrl))
            {
                string savedUrl = saved.ServerUrl;
                Task.Run(() => Networking.Instance.ConnectOnlineUrl(savedUrl));
            }
            else
            {
                string host = saved.ServerHost;
                int port = saved.ServerPort;
                Task.Run(() => Networking.Instance.ConnectOnline(host, port, false));
            }
        }
    }

    private void SendCheckActiveMatch(RoatanMatchSessionStore.ActiveMatchSessionData session)
    {
        if (subscribedClient == null || session == null) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.CheckActiveMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = session.MatchId,
            LobbyId = session.LobbyId,
            PlayerId = session.PlayerId,
            ReconnectToken = session.ReconnectToken
        }));
    }

    private void OnDestroy()
    {
        CancelPendingManualAuth();
        CancelPendingOAuthFlow();
        RoatanLocalization.LanguageChanged -= RefreshLocalizedTexts;
        RoatanGameSettings.SettingsChanged -= OnOnlineGameSettingsChanged;
        RoatanVisualAssets.ThemeApplied -= OnOnlineThemeApplied;
        if (RoatanRemoteConfigManager.Instance != null)
        {
            RoatanRemoteConfigManager.Instance.OnConfigUpdated -= OnOnlineRemoteConfigUpdated;
        }
        ServerEndpointChanged -= SyncServerEndpointFieldsFromPrefs;
        Application.deepLinkActivated -= OnDeepLinkActivated;
        UnsubscribeClient();
        if (Networking.Instance != null)
        {
            Networking.Instance.ConnectionEvent -= OnConnectionStatusChanged;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        HandleOAuthLifecycleVisibilityChange(isForeground: hasFocus);
    }

    private void OnApplicationPause(bool paused)
    {
        HandleOAuthLifecycleVisibilityChange(isForeground: !paused);
    }

    private void HandleOAuthLifecycleVisibilityChange(bool isForeground)
    {
        if (isSignedIn || !IsOAuthFlowInProgress())
        {
            return;
        }

        if (!isForeground)
        {
            oauthLostFocusWhilePending = true;
            oauthFocusRegainedRealtime = -1f;
            return;
        }

        // Check if a custom-scheme deep link arrived while returning to foreground (deduplicated).
        if (!string.IsNullOrWhiteSpace(Application.absoluteURL) &&
            !string.Equals(Application.absoluteURL, lastProcessedDeepLinkUrl, StringComparison.Ordinal))
        {
            OnDeepLinkActivated(Application.absoluteURL);
            if (oauthCodeSubmitted || !IsOAuthFlowInProgress())
            {
                return;
            }
        }

        bool returnedFromExternal = oauthLostFocusWhilePending ||
            (oauthBrowserLaunchedRealtime >= 0f && (Time.realtimeSinceStartup - oauthBrowserLaunchedRealtime) >= 0.5f);
        if (!returnedFromExternal)
        {
            return;
        }

        if (oauthFocusRegainedRealtime < 0f)
        {
            oauthFocusRegainedRealtime = Time.realtimeSinceStartup;
        }

        if (oauthWaitingModal != null && oauthWaitingModal.activeSelf && oauthWaitingLabel != null)
        {
            string activeProvider = string.IsNullOrWhiteSpace(pendingOAuthProvider) ? "social" : pendingOAuthProvider;
            oauthWaitingLabel.text = $"Checking {activeProvider} sign-in...\nTap Cancel if you closed the browser tab.";
        }

        TriggerImmediateOAuthFocusPoll();
    }

    public void ShowOnline()
    {
        if (RoatanMobileApp.Instance != null && !RoatanMobileApp.Instance.EnsureMultiplayerAllowedOrShowMandatoryUpdate())
        {
            HideOnline();
            return;
        }

        onlineRoot.SetActive(true);
        if (Networking.Instance != null)
        {
            Networking.Instance.StopOfflineMode();
            Networking.Instance.ConnectionEvent -= OnConnectionStatusChanged;
            Networking.Instance.ConnectionEvent += OnConnectionStatusChanged;
            SubscribeToCurrentClient();
        }

        if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
        {
            RefreshHubProfileHeader();
            ShowSubView(hubView);
            RequestLobbiesList();
            RequestPlayerRoster();
            RequestLeaderboard();
            RequestTeamLeaderboard();
            RequestMyTeam();
            RequestTeamsList();
            RequestOpenTeamChallenges();
        }
        else
        {
            ShowSubView(authView);
            CancelPendingManualAuth();
            ClearAuthError();
            SetAuthButtonsInteractable(true);
            SetServerSettingsExpanded(false);
            if (Networking.Instance != null && !IsLiveOnlineSocketConnected() && !isConnecting)
            {
                AttemptServerConnect();
            }
            if (!string.IsNullOrWhiteSpace(Application.absoluteURL))
            {
                OnDeepLinkActivated(Application.absoluteURL);
            }
        }

        RefreshConnectionBadge();
        SyncServerEndpointFieldsFromPrefs();
        SyncCreateTableDefaultsFromSettings();
        RefreshCreateLobbySelections();
        RefreshLocalizedTexts();
        RefreshOnlineSettingsHud();
        CheckPendingRejoinOnStartup();
    }

    public void ConnectConfiguredServer()
    {
        SyncServerEndpointFieldsFromPrefs();
        AttemptServerConnect();
    }

    public void HideOnline()
    {
        CloseOnlineMatchMenu();
        CancelPendingManualAuth();
        CancelPendingOAuthFlow();
        CancelOnlineShuffle();
        ChatManager.Instance?.SetActiveRoundChatLocked(false);
        onlineRoot.SetActive(false);
    }

    private void SetOnlineDealPhasePill(string text)
    {
        bool visible = !string.IsNullOrWhiteSpace(text);
        if (onlineDealPhasePillObj != null)
        {
            onlineDealPhasePillObj.SetActive(visible);
        }
        if (visible && onlineDealPhasePillLabel != null)
        {
            onlineDealPhasePillLabel.text = text;
        }
        if (visible && onlineMatchStatus != null)
        {
            onlineMatchStatus.text = text;
        }
    }

    private void CancelOnlineShuffle()
    {
        onlineShufflePlaying = false;
        isFlushingBufferedOnlinePackets = false;
        if (onlineShuffleRoutine != null)
        {
            StopCoroutine(onlineShuffleRoutine);
            onlineShuffleRoutine = null;
        }
        onlineBoardView?.CancelShuffle();
        foreach (GameObject go in onlineShuffleTiles)
        {
            if (go != null) Destroy(go);
        }
        onlineShuffleTiles.Clear();
        bufferedOnlinePacketsDuringShuffle.Clear();
        SetOnlineDealPhasePill(null);
        RoatanSoundFX.Instance?.StopShuffleAndMix();
    }

    // ==================== NETWORKING & EVENTS ====================

    private void SubscribeToCurrentClient()
    {
        UnsubscribeClient();
        if (Networking.Instance == null) return;

        subscribedClient = Networking.Instance.GetClient();
        if (subscribedClient == null) return;

        MessageFrameEventHandler eh = subscribedClient.EventHandlers;
        eh.ConnectionResponseEvent += OnLoginResponse;
        eh.RegistrationResponseEvent += OnRegisterResponse;
        eh.DisconnectionResponseEvent += OnLogoutResponse;
        eh.GetAllLobbiesResponseEvent += OnGetAllLobbiesResponse;
        eh.CreateLobbyResponseEvent += OnLobbyEnteredResponse;
        eh.JoinLobbyResponseEvent += OnLobbyEnteredResponse;
        eh.JoinLobbyWithCodeResponseEvent += OnJoinCodeResponse;
        eh.PlayerJoinedLobbyEvent += OnPlayerJoinedLobby;
        eh.PlayerLeftLobbyEvent += OnPlayerLeftLobby;
        eh.LobbyPlayerReadyStateChangedEvent += OnLobbyReadyChanged;
        eh.LobbyTimerUpdatedEvent += OnLobbyTimerUpdated;
        eh.LobbyTimerExpiredEvent += OnLobbyTimerExpired;
        eh.DominoDistrubitionEvent += OnOnlineHandDistributed;
        eh.PlayerPlaysEvent += OnOnlinePlayerPlays;
        eh.PlayerPlaysResponseEvent += OnOnlinePlayerPlaysResponse;
        eh.ChangePlayerTurnEvent += OnOnlineTurnChanged;
        eh.PossiblesMovesEvent += OnOnlinePossibleMoves;
        eh.NumberOfDominoPerPlayerEvent += OnOnlineCountsUpdated;
        eh.EndGameEvent += OnOnlineEndGame;
        eh.MatchEloBreakdownEvent += OnMatchEloBreakdown;
        eh.LeaveGameResponseEvent += OnOnlineLeaveGameResponse;
        eh.CheckActiveMatchResponseEvent += OnCheckActiveMatchResponse;
        eh.RejoinMatchResponseEvent += OnRejoinMatchResponse;
        eh.AbandonMatchResponseEvent += OnAbandonMatchResponse;
        eh.SocialAuthResponseEvent += OnSocialAuthResponse;
        eh.GuestLoginResponseEvent += OnGuestLoginResponse;
        eh.JoinRankedResponseEvent += OnJoinRankedResponse;
        eh.GetPlayerRosterResponseEvent += OnGetPlayerRosterResponse;
        eh.PlayerRosterUpdatedEvent += OnPlayerRosterUpdated;
        eh.TableInviteReceivedEvent += OnTableInviteReceived;
        eh.SendTableInviteResponseEvent += OnSendTableInviteResponse;
        eh.SwitchTableSeatResponseEvent += OnTableActionLobbyUpdatedResponse;
        eh.AddTableBotResponseEvent += OnTableActionLobbyUpdatedResponse;
        eh.RemoveTableBotResponseEvent += OnTableActionLobbyUpdatedResponse;
        eh.UpdateLobbySettingsResponseEvent += OnTableActionLobbyUpdatedResponse;
        eh.StartTableMatchResponseEvent += OnStartTableMatchResponse;
        eh.TableStateUpdatedEvent += OnTableStateUpdated;
        eh.GetInfoProfileResponseEvent += OnGetInfoProfileResponse;
        eh.UpdateProfileAvatarResponseEvent += OnUpdateProfileAvatarResponse;
        eh.DeleteAccountResponseEvent += OnDeleteAccountResponse;
        eh.GetLeaderboardResponseEvent += OnGetLeaderboardResponse;
        eh.GetTeamsResponseEvent += OnGetTeamsResponse;
        eh.GetMyTeamResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.CreateTeamResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.UpdateTeamSettingsResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.JoinOrRequestTeamResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.RespondTeamJoinRequestResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.InviteToTeamResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.RespondTeamInviteResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.PromoteOrDemoteMemberResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.KickTeamMemberResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.LeaveTeamResponseEvent += OnTeamMutationOrDetailsResponse;
        eh.GetTeamLeaderboardResponseEvent += OnGetTeamLeaderboardResponse;
        eh.SendTeamChallengeResponseEvent += OnSendTeamChallengeResponse;
        eh.RespondTeamChallengeResponseEvent += OnRespondTeamChallengeResponse;
        eh.TeamChallengeNotificationEvent += OnTeamChallengeNotification;
        eh.JoinAsSpectatorResponseEvent += OnJoinAsSpectatorResponse;
        eh.LeaveSpectatorResponseEvent += OnLeaveSpectatorResponse;
        eh.SpectatorCountUpdatedEvent += OnSpectatorCountUpdated;
        eh.SendDirectChallengeResponseEvent += OnSendDirectChallengeResponse;
        eh.RespondDirectChallengeResponseEvent += OnRespondDirectChallengeResponse;
        eh.DirectChallengeNotificationEvent += OnDirectChallengeNotification;
        eh.SendSocialChatMessageResponseEvent += OnSendSocialChatMessageResponse;
        eh.GetChatHistoryResponseEvent += OnGetChatHistoryResponse;
        eh.ChatMessageReceivedEvent += OnChatMessageReceived;
        eh.GetOpenTeamChallengesResponseEvent += OnGetOpenTeamChallengesResponse;
        eh.PostOpenTeamChallengeResponseEvent += OnPostOpenTeamChallengeResponse;
        eh.CancelOpenTeamChallengeResponseEvent += OnCancelOpenTeamChallengeResponse;
        eh.RequestAcceptTeamChallengeResponseEvent += OnRequestAcceptTeamChallengeResponse;
        eh.AcceptOpenTeamChallengeResponseEvent += OnAcceptOpenTeamChallengeResponse;
        eh.LobbyReadyPromptEvent += OnLobbyReadyPrompt;
        eh.SyncMatchStateResponseEvent += OnSyncMatchStateResponse;
        eh.SyncMatchStatePushEvent += OnSyncMatchStatePush;
        eh.ConfirmPoserChoiceResponseEvent += OnConfirmPoserChoiceResponse;
        eh.JoinChatEvent += OnOnlineJoinChat;
        eh.ReceiveChatMessageEvent += OnOnlineReceiveGameChat;
    }

    private void UnsubscribeClient()
    {
        if (subscribedClient == null) return;

        MessageFrameEventHandler eh = subscribedClient.EventHandlers;
        eh.ConnectionResponseEvent -= OnLoginResponse;
        eh.RegistrationResponseEvent -= OnRegisterResponse;
        eh.DisconnectionResponseEvent -= OnLogoutResponse;
        eh.GetAllLobbiesResponseEvent -= OnGetAllLobbiesResponse;
        eh.CreateLobbyResponseEvent -= OnLobbyEnteredResponse;
        eh.JoinLobbyResponseEvent -= OnLobbyEnteredResponse;
        eh.JoinLobbyWithCodeResponseEvent -= OnJoinCodeResponse;
        eh.PlayerJoinedLobbyEvent -= OnPlayerJoinedLobby;
        eh.PlayerLeftLobbyEvent -= OnPlayerLeftLobby;
        eh.LobbyPlayerReadyStateChangedEvent -= OnLobbyReadyChanged;
        eh.LobbyTimerUpdatedEvent -= OnLobbyTimerUpdated;
        eh.LobbyTimerExpiredEvent -= OnLobbyTimerExpired;
        eh.DominoDistrubitionEvent -= OnOnlineHandDistributed;
        eh.PlayerPlaysEvent -= OnOnlinePlayerPlays;
        eh.PlayerPlaysResponseEvent -= OnOnlinePlayerPlaysResponse;
        eh.ChangePlayerTurnEvent -= OnOnlineTurnChanged;
        eh.PossiblesMovesEvent -= OnOnlinePossibleMoves;
        eh.NumberOfDominoPerPlayerEvent -= OnOnlineCountsUpdated;
        eh.EndGameEvent -= OnOnlineEndGame;
        eh.MatchEloBreakdownEvent -= OnMatchEloBreakdown;
        eh.LeaveGameResponseEvent -= OnOnlineLeaveGameResponse;
        eh.CheckActiveMatchResponseEvent -= OnCheckActiveMatchResponse;
        eh.RejoinMatchResponseEvent -= OnRejoinMatchResponse;
        eh.AbandonMatchResponseEvent -= OnAbandonMatchResponse;
        eh.SocialAuthResponseEvent -= OnSocialAuthResponse;
        eh.GuestLoginResponseEvent -= OnGuestLoginResponse;
        eh.JoinRankedResponseEvent -= OnJoinRankedResponse;
        eh.GetPlayerRosterResponseEvent -= OnGetPlayerRosterResponse;
        eh.PlayerRosterUpdatedEvent -= OnPlayerRosterUpdated;
        eh.TableInviteReceivedEvent -= OnTableInviteReceived;
        eh.SendTableInviteResponseEvent -= OnSendTableInviteResponse;
        eh.SwitchTableSeatResponseEvent -= OnTableActionLobbyUpdatedResponse;
        eh.AddTableBotResponseEvent -= OnTableActionLobbyUpdatedResponse;
        eh.RemoveTableBotResponseEvent -= OnTableActionLobbyUpdatedResponse;
        eh.UpdateLobbySettingsResponseEvent -= OnTableActionLobbyUpdatedResponse;
        eh.StartTableMatchResponseEvent -= OnStartTableMatchResponse;
        eh.TableStateUpdatedEvent -= OnTableStateUpdated;
        eh.GetInfoProfileResponseEvent -= OnGetInfoProfileResponse;
        eh.UpdateProfileAvatarResponseEvent -= OnUpdateProfileAvatarResponse;
        eh.DeleteAccountResponseEvent -= OnDeleteAccountResponse;
        eh.GetLeaderboardResponseEvent -= OnGetLeaderboardResponse;
        eh.GetTeamsResponseEvent -= OnGetTeamsResponse;
        eh.GetMyTeamResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.CreateTeamResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.UpdateTeamSettingsResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.JoinOrRequestTeamResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.RespondTeamJoinRequestResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.InviteToTeamResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.RespondTeamInviteResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.PromoteOrDemoteMemberResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.KickTeamMemberResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.LeaveTeamResponseEvent -= OnTeamMutationOrDetailsResponse;
        eh.GetTeamLeaderboardResponseEvent -= OnGetTeamLeaderboardResponse;
        eh.SendTeamChallengeResponseEvent -= OnSendTeamChallengeResponse;
        eh.RespondTeamChallengeResponseEvent -= OnRespondTeamChallengeResponse;
        eh.TeamChallengeNotificationEvent -= OnTeamChallengeNotification;
        eh.JoinAsSpectatorResponseEvent -= OnJoinAsSpectatorResponse;
        eh.LeaveSpectatorResponseEvent -= OnLeaveSpectatorResponse;
        eh.SpectatorCountUpdatedEvent -= OnSpectatorCountUpdated;
        eh.SendDirectChallengeResponseEvent -= OnSendDirectChallengeResponse;
        eh.RespondDirectChallengeResponseEvent -= OnRespondDirectChallengeResponse;
        eh.DirectChallengeNotificationEvent -= OnDirectChallengeNotification;
        eh.SendSocialChatMessageResponseEvent -= OnSendSocialChatMessageResponse;
        eh.GetChatHistoryResponseEvent -= OnGetChatHistoryResponse;
        eh.ChatMessageReceivedEvent -= OnChatMessageReceived;
        eh.GetOpenTeamChallengesResponseEvent -= OnGetOpenTeamChallengesResponse;
        eh.PostOpenTeamChallengeResponseEvent -= OnPostOpenTeamChallengeResponse;
        eh.CancelOpenTeamChallengeResponseEvent -= OnCancelOpenTeamChallengeResponse;
        eh.RequestAcceptTeamChallengeResponseEvent -= OnRequestAcceptTeamChallengeResponse;
        eh.AcceptOpenTeamChallengeResponseEvent -= OnAcceptOpenTeamChallengeResponse;
        eh.LobbyReadyPromptEvent -= OnLobbyReadyPrompt;
        eh.SyncMatchStateResponseEvent -= OnSyncMatchStateResponse;
        eh.SyncMatchStatePushEvent -= OnSyncMatchStatePush;
        eh.ConfirmPoserChoiceResponseEvent -= OnConfirmPoserChoiceResponse;
        eh.JoinChatEvent -= OnOnlineJoinChat;
        eh.ReceiveChatMessageEvent -= OnOnlineReceiveGameChat;
        subscribedClient = null;
    }

    private void AttemptServerConnect()
    {
        if (isConnecting || Networking.Instance == null) return;
        RoatanSoundFX.Instance?.PlayTap();

        string rawUrl = serverUrlInput != null && !string.IsNullOrWhiteSpace(serverUrlInput.text)
            ? serverUrlInput.text.Trim()
            : GetSavedServerUrl();

        if (!TryResolveServerEndpoint(
            rawUrl,
            out _,
            out string normalizedDisplayUrl,
            out _,
            out _,
            out _,
            out _,
            out string errorMessage))
        {
            SetFeedback($"Invalid server URL: {errorMessage}", RoatanVisualAssets.SunsetCoral);
            return;
        }

        RoatanServerPreset resolvedPreset = DetectPresetForUrl(normalizedDisplayUrl, activeServerPreset);
        SaveServerEndpoint(resolvedPreset, normalizedDisplayUrl);

        isConnecting = true;
        SetFeedback($"{RoatanLocalization.T("connecting")} ({normalizedDisplayUrl})", RoatanVisualAssets.IslandGold);
        RefreshConnectionBadge();

        Task.Run(() => Networking.Instance.ConnectOnlineUrl(normalizedDisplayUrl));
    }

    private void OnConnectionStatusChanged()
    {
        isConnecting = false;
        SubscribeToCurrentClient();
        RefreshConnectionBadge();

        if (IsLiveOnlineSocketConnected())
        {
            if (authErrorBannerObj != null && authErrorBannerObj.activeSelf &&
                authErrorBannerText != null &&
                authErrorBannerText.text.StartsWith("Not connected to server", StringComparison.OrdinalIgnoreCase))
            {
                ClearAuthError();
            }

            SetFeedback(RoatanLocalization.T("server_connected"), RoatanVisualAssets.PalmGreen);
            RoatanRemoteConfigManager.Instance?.RefreshConfig(force: true);
            if (waitingForConnectToCheckRejoin && pendingSavedSession != null)
            {
                waitingForConnectToCheckRejoin = false;
                SendCheckActiveMatch(pendingSavedSession);
            }
        }
        else
        {
            waitingForConnectToCheckRejoin = false;
            if (manualAuthInFlight)
            {
                bool wasRegistration = manualAuthIsRegistration;
                FailPendingManualAuth(wasRegistration
                    ? "Disconnected from server while creating account. Please try again."
                    : "Disconnected from server while signing in. Please try again.");
                return;
            }
            if (oauthCodeSubmitted)
            {
                FailPendingOAuthFlow("Connection lost while finishing sign-in. Please try again.");
                return;
            }
            SetFeedback(RoatanLocalization.T("server_offline"), RoatanVisualAssets.SunsetCoral);
        }
    }

    private void SubmitLogin()
    {
        if (manualAuthInFlight) return;
        RoatanSoundFX.Instance?.PlayTap();
        ClearAuthError();

        string login = loginUserInput != null ? loginUserInput.text.Trim() : string.Empty;
        string pass = loginPassInput != null ? loginPassInput.text : string.Empty;

        if (string.IsNullOrWhiteSpace(login))
        {
            ShowAuthError("Please enter your username or email address.");
            return;
        }
        if (string.IsNullOrEmpty(pass))
        {
            ShowAuthError("Please enter your password.");
            return;
        }

        if (!IsLiveOnlineSocketConnected())
        {
            RefreshConnectionBadge();
            if (!isConnecting)
            {
                AttemptServerConnect();
            }
            ShowAuthError("Not connected to server — reconnecting...");
            SetFeedback("Not connected to server — reconnecting...", RoatanVisualAssets.IslandGold);
            return;
        }

        BeginManualAuthRequest(isRegistration: false);
        subscribedClient.AddToSendQueue(MessageFrameBuilder.ConnectionFrame(new LoggingDto
        {
            Login = login,
            Password = pass
        }));
    }

    private void SubmitRegister()
    {
        if (manualAuthInFlight) return;
        RoatanSoundFX.Instance?.PlayTap();
        ClearAuthError();

        string email = regEmailInput != null ? regEmailInput.text.Trim() : string.Empty;
        string username = regUserInput != null ? regUserInput.text.Trim() : string.Empty;
        string pass = regPassInput != null ? regPassInput.text : string.Empty;
        string birth = regBirthInput != null ? regBirthInput.text.Trim() : string.Empty;

        if (!ValidateRegistrationInputs(email, username, pass, birth, out string validationError))
        {
            ShowAuthError(validationError);
            return;
        }

        if (!IsLiveOnlineSocketConnected())
        {
            RefreshConnectionBadge();
            if (!isConnecting)
            {
                AttemptServerConnect();
            }
            ShowAuthError("Not connected to server — reconnecting...");
            SetFeedback("Not connected to server — reconnecting...", RoatanVisualAssets.IslandGold);
            return;
        }

        BeginManualAuthRequest(isRegistration: true);
        subscribedClient.AddToSendQueue(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = email,
            Login = username,
            Password = pass,
            Birthdate = birth
        }));
    }

    private void BeginManualAuthRequest(bool isRegistration)
    {
        CancelPendingOAuthFlow(clearFeedback: false);
        CancelPendingManualAuth(clearFeedback: false);

        int attemptId = ++manualAuthAttemptSequence;
        manualAuthInFlight = true;
        manualAuthIsRegistration = isRegistration;
        SetAuthButtonsInteractable(false);
        SetFeedback(isRegistration ? "Creating account..." : "Signing in...", RoatanVisualAssets.IslandGold);
        manualAuthTimeoutCoroutine = StartCoroutine(ManualAuthTimeoutCoroutine(attemptId, isRegistration));
    }

    private void CancelPendingManualAuth(bool clearFeedback = false)
    {
        manualAuthAttemptSequence++;
        if (manualAuthTimeoutCoroutine != null)
        {
            StopCoroutine(manualAuthTimeoutCoroutine);
            manualAuthTimeoutCoroutine = null;
        }
        manualAuthInFlight = false;
        manualAuthIsRegistration = false;
        SetAuthButtonsInteractable(true);
        if (clearFeedback)
        {
            ClearFeedback();
        }
    }

    private void FailPendingManualAuth(string errorMessage)
    {
        CancelPendingManualAuth(clearFeedback: true);
        if (!string.IsNullOrWhiteSpace(errorMessage))
        {
            ShowAuthError(errorMessage);
            SetFeedback(errorMessage, RoatanVisualAssets.SunsetCoral);
        }
    }

    private IEnumerator ManualAuthTimeoutCoroutine(int attemptId, bool isRegistration)
    {
        yield return new WaitForSecondsRealtime(ManualAuthTimeoutSeconds);
        if (attemptId == manualAuthAttemptSequence && manualAuthInFlight && !isSignedIn)
        {
            string timeoutMsg = isRegistration
                ? "Account creation timed out. Check server logs and try again."
                : "Sign-in timed out. Check server logs and try again.";
            FailPendingManualAuth(timeoutMsg);
        }
    }

    private void SubmitSocialAuth(string provider)
    {
        RoatanSoundFX.Instance?.PlayTap();
        ClearAuthError();

        // Always cancel any prior pending manual auth or OAuth wait/poll/redeem flow immediately so retrying never stays stuck.
        CancelPendingManualAuth(clearFeedback: false);
        CancelPendingOAuthFlow(clearFeedback: true);

        if (!EnsureConnectedForRequest())
        {
            ShowAuthError("Unable to reach server. Tap [Edit] above to check your Server URL.");
            SetAuthButtonsInteractable(true);
            return;
        }

        int attemptId = ++oauthAttemptSequence;
        pendingOAuthProvider = provider;
        oauthExternalFlowActive = true;
        SetAuthButtonsInteractable(true);
        oauthFlowCoroutine = StartCoroutine(BeginSocialOAuthCoroutine(provider, attemptId));
    }

    private bool IsOAuthFlowInProgress()
    {
        return oauthExternalFlowActive
            || oauthFlowCoroutine != null
            || oauthFocusPollCoroutine != null
            || oauthRedeemTimeoutCoroutine != null
            || oauthCodeSubmitted
            || !string.IsNullOrWhiteSpace(pendingOAuthState);
    }

    private bool IsCurrentUserGuest()
    {
        UserDto user = subscribedClient?.User;
        if (user == null) return false;
        return user.IsGuest || string.Equals(user.AuthProvider, "Guest", StringComparison.OrdinalIgnoreCase);
    }

    private void SubmitGuestLogin()
    {
        if (manualAuthInFlight) return;
        RoatanSoundFX.Instance?.PlayTap();
        ClearAuthError();

        if (!IsLiveOnlineSocketConnected())
        {
            RefreshConnectionBadge();
            if (!isConnecting)
            {
                AttemptServerConnect();
            }
            ShowAuthError("Not connected to server — reconnecting...");
            SetFeedback("Not connected to server — reconnecting...", RoatanVisualAssets.IslandGold);
            return;
        }

        BeginManualAuthRequest(isRegistration: false);
        SetFeedback("Entering Guest Mode...", RoatanVisualAssets.IslandGold);
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GuestLoginFrame(new GuestLoginDto
        {
            ClientVersion = DominoCommon.com.domino.common.Scripts.RoatanBuildConstants.ClientVersion
        }));
    }

    private void UpgradeGuestToAccount(bool openRegisterTab)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (guestGateModal != null) guestGateModal.SetActive(false);
        if (profileModal != null) profileModal.SetActive(false);
        SubmitLogout();
        SelectAuthTab(isSignIn: !openRegisterTab);
        SetFeedback(
            openRegisterTab
                ? "Create a free account to save stats, earn Elo, and join Teams!"
                : "Sign in to your account to access Ranked play, stats, and Teams!",
            RoatanVisualAssets.IslandGold);
    }

    private void ShowGuestUpgradePrompt(string customMessage = null)
    {
        string msg = string.IsNullOrWhiteSpace(customMessage) ? GuestIncognitoPromptMessage : customMessage;
        SetFeedback(msg, RoatanVisualAssets.IslandGold);
        if (guestGateModal != null)
        {
            if (guestGateModalBody != null) guestGateModalBody.text = msg;
            guestGateModal.transform.SetAsLastSibling();
            guestGateModal.SetActive(true);
        }
    }

    private void SetAuthButtonsInteractable(bool interactable)
    {
        if (googleAuthButton != null) googleAuthButton.interactable = interactable;
        if (facebookAuthButton != null) facebookAuthButton.interactable = interactable;
        if (guestAuthButton != null) guestAuthButton.interactable = interactable;
        if (signInSubmitButton != null) signInSubmitButton.interactable = interactable;
        if (registerSubmitButton != null) registerSubmitButton.interactable = interactable;
    }

    private void CancelPendingOAuthFlow(bool clearFeedback = false)
    {
        oauthAttemptSequence++;
        if (oauthFlowCoroutine != null)
        {
            StopCoroutine(oauthFlowCoroutine);
            oauthFlowCoroutine = null;
        }
        if (oauthFocusPollCoroutine != null)
        {
            StopCoroutine(oauthFocusPollCoroutine);
            oauthFocusPollCoroutine = null;
        }
        if (oauthRedeemTimeoutCoroutine != null)
        {
            StopCoroutine(oauthRedeemTimeoutCoroutine);
            oauthRedeemTimeoutCoroutine = null;
        }
        pendingOAuthProvider = null;
        pendingOAuthState = null;
        pendingOAuthHttpBase = null;
        oauthCodeSubmitted = false;
        oauthExternalFlowActive = false;
        oauthPollRequestInFlight = false;
        oauthLostFocusWhilePending = false;
        oauthBrowserLaunchedRealtime = -1f;
        oauthFocusRegainedRealtime = -1f;
        if (oauthWaitingModal != null) oauthWaitingModal.SetActive(false);
        SetAuthButtonsInteractable(true);
        if (clearFeedback)
        {
            ClearFeedback();
        }
    }

    private void FailPendingOAuthFlow(string errorMessage)
    {
        CancelPendingOAuthFlow(clearFeedback: true);
        if (!string.IsNullOrWhiteSpace(errorMessage))
        {
            ShowAuthError(errorMessage);
            SetFeedback(errorMessage, RoatanVisualAssets.SunsetCoral);
        }
    }

    public static string GetActiveOrSavedServerEndpoint()
    {
        if (Networking.Instance != null &&
            !Networking.Instance.IsOfflineMode &&
            Networking.Instance.IsConnected &&
            !string.IsNullOrWhiteSpace(Networking.Instance.CurrentServerUrl))
        {
            return Networking.Instance.CurrentServerUrl;
        }
        return GetSavedServerUrl();
    }

    private string GetHttpBaseUrl()
    {
        return RoatanAppUpdateService.DeriveHttpBaseUrlFromServerEndpoint(GetActiveOrSavedServerEndpoint());
    }

    private IEnumerator BeginSocialOAuthCoroutine(string provider, int attemptId)
    {
        string httpBase = GetHttpBaseUrl();
        string startUrl = $"{httpBase}/auth/oauth/{provider.ToLowerInvariant()}/start?mode=json";
        SetFeedback($"Opening {provider} sign-in...", RoatanVisualAssets.IslandGold);

        using (UnityWebRequest req = UnityWebRequest.Get(startUrl))
        {
            req.timeout = 10;
            yield return req.SendWebRequest();

            if (attemptId != oauthAttemptSequence)
            {
                yield break;
            }

            if (req.result != UnityWebRequest.Result.Success)
            {
                string unreachableMsg = $"Unable to reach server for {provider} Sign-In. Check your Server URL and try again.";
                FailPendingOAuthFlow(unreachableMsg);
                yield break;
            }

            bool configured = false;
            bool idTokenConfigured = false;
            string clientId = string.Empty;
            string authorizeUrl = string.Empty;
            string state = string.Empty;
            string serverMsg = string.Empty;
            try
            {
                JObject json = JObject.Parse(req.downloadHandler.text);
                configured = json["configured"] != null && json["configured"].Value<bool>();
                idTokenConfigured = json["idTokenConfigured"] != null && json["idTokenConfigured"].Value<bool>();
                clientId = json["clientId"]?.ToString() ?? string.Empty;
                authorizeUrl = json["authorizeUrl"]?.ToString() ?? string.Empty;
                state = json["state"]?.ToString() ?? string.Empty;
                serverMsg = json["message"]?.ToString() ?? string.Empty;
            }
            catch
            {
                configured = false;
            }

            string defaultSetupMsg = string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase)
                ? "Google Sign-In is not configured on this server yet — add GOOGLE_CLIENT_ID to .env"
                : "Facebook Sign-In is not configured on this server yet — add FACEBOOK_APP_ID to .env";
            string effectiveSetupMsg = string.IsNullOrWhiteSpace(serverMsg) ? defaultSetupMsg : serverMsg;

            bool isGoogle = string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase);

            // Native Android Google Account Chooser (Credential Manager ID Token or AccountManager -> Chrome Custom Tab)
            if (isGoogle && RoatanGoogleSignIn.IsNativeAndroidChooserAvailable)
            {
                if (!configured && !idTokenConfigured)
                {
                    FailPendingOAuthFlow(effectiveSetupMsg);
                    yield break;
                }

                oauthFlowCoroutine = null;
                oauthExternalFlowActive = true;
                oauthLostFocusWhilePending = false;
                oauthBrowserLaunchedRealtime = Time.realtimeSinceStartup;
                oauthFocusRegainedRealtime = -1f;
                SetFeedback("Choose your Google account...", RoatanVisualAssets.IslandGold);

                RoatanGoogleSignIn.LaunchGoogleAccountChooser(
                    clientId,
                    onIdToken: idToken =>
                    {
                        if (attemptId != oauthAttemptSequence) return;
                        oauthFocusRegainedRealtime = -1f;
                        oauthFlowCoroutine = StartCoroutine(SubmitGoogleIdTokenCoroutine(httpBase, idToken, attemptId));
                    },
                    onAccountEmailSelected: selectedEmail =>
                    {
                        if (attemptId != oauthAttemptSequence) return;
                        if (!configured || string.IsNullOrWhiteSpace(authorizeUrl) || string.IsNullOrWhiteSpace(state))
                        {
                            FailPendingOAuthFlow(effectiveSetupMsg);
                            return;
                        }

                        string hintedUrl = authorizeUrl.IndexOf("login_hint=", StringComparison.OrdinalIgnoreCase) >= 0
                            ? authorizeUrl
                            : $"{authorizeUrl}&login_hint={Uri.EscapeDataString(selectedEmail)}";
                        LaunchOAuthBrowserAndPoll("Google", state, httpBase, hintedUrl, attemptId);
                    },
                    onFallbackBrowser: () =>
                    {
                        if (attemptId != oauthAttemptSequence) return;
                        if (!configured || string.IsNullOrWhiteSpace(authorizeUrl) || string.IsNullOrWhiteSpace(state))
                        {
                            FailPendingOAuthFlow(effectiveSetupMsg);
                            return;
                        }

                        LaunchOAuthBrowserAndPoll("Google", state, httpBase, authorizeUrl, attemptId);
                    },
                    onCancelOrError: reason =>
                    {
                        if (attemptId != oauthAttemptSequence) return;
                        if (string.Equals(reason, "CANCELLED", StringComparison.OrdinalIgnoreCase))
                        {
                            FailPendingOAuthFlow("Sign-in canceled or timed out. Please try again.");
                        }
                        else
                        {
                            FailPendingOAuthFlow(reason);
                        }
                    });
                yield break;
            }

            if (!configured || string.IsNullOrWhiteSpace(authorizeUrl) || string.IsNullOrWhiteSpace(state))
            {
                FailPendingOAuthFlow(effectiveSetupMsg);
                yield break;
            }

            LaunchOAuthBrowserAndPoll(provider, state, httpBase, authorizeUrl, attemptId);
        }
    }

    private void LaunchOAuthBrowserAndPoll(string provider, string state, string httpBase, string authorizeUrl, int attemptId)
    {
        if (attemptId != oauthAttemptSequence) return;

        pendingOAuthProvider = provider;
        pendingOAuthState = state;
        pendingOAuthHttpBase = httpBase;
        oauthCodeSubmitted = false;
        oauthExternalFlowActive = true;
        oauthPollRequestInFlight = false;
        oauthLostFocusWhilePending = false;
        oauthBrowserLaunchedRealtime = Time.realtimeSinceStartup;
        oauthFocusRegainedRealtime = -1f;

        if (oauthWaitingModal != null && oauthWaitingLabel != null)
        {
            oauthWaitingLabel.text = $"Choose your {provider} account in the browser window.\nYou will return to Roatan Domino automatically once signed in.";
            oauthWaitingModal.transform.SetAsLastSibling();
            oauthWaitingModal.SetActive(true);
        }

        RoatanGoogleSignIn.OpenAuthBrowser(authorizeUrl);
        oauthFlowCoroutine = StartCoroutine(PollOAuthSessionCoroutine(provider, state, httpBase, attemptId));
    }

    private IEnumerator SubmitGoogleIdTokenCoroutine(string httpBase, string idToken, int attemptId)
    {
        string verifyUrl = $"{httpBase}/auth/oauth/google/id-token";
        SetFeedback("Verifying Google account...", RoatanVisualAssets.IslandGold);

        JObject payload = new JObject
        {
            ["idToken"] = idToken
        };
        byte[] bodyBytes = System.Text.Encoding.UTF8.GetBytes(payload.ToString());

        using (UnityWebRequest req = new UnityWebRequest(verifyUrl, UnityWebRequest.kHttpVerbPOST))
        {
            req.uploadHandler = new UploadHandlerRaw(bodyBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 12;

            yield return req.SendWebRequest();
            if (attemptId != oauthAttemptSequence)
            {
                yield break;
            }
            oauthFlowCoroutine = null;

            string responseText = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            if (req.result != UnityWebRequest.Result.Success)
            {
                string errMsg = "Google sign-in verification failed. Please try again.";
                try
                {
                    JObject errJson = JObject.Parse(responseText);
                    string serverErr = errJson["error"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(serverErr)) errMsg = serverErr;
                }
                catch
                {
                }
                FailPendingOAuthFlow(errMsg);
                yield break;
            }

            try
            {
                JObject json = JObject.Parse(responseText);
                bool ok = json["ok"] != null && json["ok"].Value<bool>();
                string oneTimeCode = json["oneTimeCode"]?.ToString() ?? string.Empty;
                if (ok && !string.IsNullOrWhiteSpace(oneTimeCode))
                {
                    RedeemOAuthOneTimeCode("Google", oneTimeCode, attemptId);
                    yield break;
                }

                string err = json["error"]?.ToString() ?? "Google sign-in could not be completed.";
                FailPendingOAuthFlow(err);
            }
            catch
            {
                FailPendingOAuthFlow("Unexpected response from server during Google sign-in.");
            }
        }
    }

    private void TriggerImmediateOAuthFocusPoll()
    {
        if (oauthCodeSubmitted ||
            oauthPollRequestInFlight ||
            string.IsNullOrWhiteSpace(pendingOAuthState) ||
            string.IsNullOrWhiteSpace(pendingOAuthHttpBase))
        {
            return;
        }

        int attemptId = oauthAttemptSequence;
        string provider = string.IsNullOrWhiteSpace(pendingOAuthProvider) ? "Google" : pendingOAuthProvider;
        string state = pendingOAuthState;
        string httpBase = pendingOAuthHttpBase;

        if (oauthFocusPollCoroutine != null)
        {
            StopCoroutine(oauthFocusPollCoroutine);
            oauthFocusPollCoroutine = null;
        }
        oauthFocusPollCoroutine = StartCoroutine(RunImmediateOAuthFocusPollCoroutine(provider, state, httpBase, attemptId));
    }

    private IEnumerator RunImmediateOAuthFocusPollCoroutine(string provider, string state, string httpBase, int attemptId)
    {
        yield return PollOAuthSessionOnceCoroutine(provider, state, httpBase, attemptId);
        if (attemptId == oauthAttemptSequence)
        {
            oauthFocusPollCoroutine = null;
        }
    }

    private IEnumerator PollOAuthSessionCoroutine(string provider, string state, string httpBase, int attemptId)
    {
        float startedRealtime = Time.realtimeSinceStartup;

        while (attemptId == oauthAttemptSequence &&
               !oauthCodeSubmitted &&
               string.Equals(pendingOAuthState, state, StringComparison.Ordinal))
        {
            if ((Time.realtimeSinceStartup - startedRealtime) >= OAuthMaxBackgroundWaitSeconds)
            {
                break;
            }
            if (oauthFocusRegainedRealtime >= 0f &&
                (Time.realtimeSinceStartup - oauthFocusRegainedRealtime) >= OAuthFocusReturnTimeoutSeconds)
            {
                break;
            }

            yield return new WaitForSecondsRealtime(OAuthPollIntervalSeconds);

            if (attemptId != oauthAttemptSequence ||
                oauthCodeSubmitted ||
                !string.Equals(pendingOAuthState, state, StringComparison.Ordinal))
            {
                yield break;
            }

            if (oauthFocusRegainedRealtime >= 0f &&
                (Time.realtimeSinceStartup - oauthFocusRegainedRealtime) >= OAuthFocusReturnTimeoutSeconds)
            {
                break;
            }

            if (!oauthPollRequestInFlight)
            {
                yield return PollOAuthSessionOnceCoroutine(provider, state, httpBase, attemptId);
            }
        }

        if (attemptId == oauthAttemptSequence &&
            !oauthCodeSubmitted &&
            string.Equals(pendingOAuthState, state, StringComparison.Ordinal))
        {
            FailPendingOAuthFlow("Sign-in canceled or timed out. Please try again.");
        }
    }

    private IEnumerator PollOAuthSessionOnceCoroutine(string provider, string state, string httpBase, int attemptId)
    {
        if (oauthPollRequestInFlight ||
            oauthCodeSubmitted ||
            attemptId != oauthAttemptSequence ||
            !string.Equals(pendingOAuthState, state, StringComparison.Ordinal))
        {
            yield break;
        }

        oauthPollRequestInFlight = true;
        string pollUrl = $"{httpBase}/auth/oauth/poll/{Uri.EscapeDataString(state)}";
        int requestTimeoutSeconds = 8;
        if (oauthFocusRegainedRealtime >= 0f)
        {
            float remaining = OAuthFocusReturnTimeoutSeconds - (Time.realtimeSinceStartup - oauthFocusRegainedRealtime);
            requestTimeoutSeconds = Mathf.Clamp(Mathf.CeilToInt(remaining), 2, 8);
        }

        using (UnityWebRequest req = UnityWebRequest.Get(pollUrl))
        {
            req.timeout = requestTimeoutSeconds;
            yield return req.SendWebRequest();

            oauthPollRequestInFlight = false;

            if (attemptId != oauthAttemptSequence ||
                oauthCodeSubmitted ||
                !string.Equals(pendingOAuthState, state, StringComparison.Ordinal))
            {
                yield break;
            }

            if (req.result != UnityWebRequest.Result.Success)
            {
                if (req.responseCode == 404)
                {
                    FailPendingOAuthFlow($"{provider} sign-in session expired. Please try again.");
                }
                yield break;
            }

            try
            {
                JObject json = JObject.Parse(req.downloadHandler.text);
                string status = json["status"]?.ToString() ?? "pending";
                if (string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase))
                {
                    string oneTimeCode = json["oneTimeCode"]?.ToString() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(oneTimeCode))
                    {
                        RedeemOAuthOneTimeCode(provider, oneTimeCode, attemptId);
                    }
                }
                else if (string.Equals(status, "error", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase))
                {
                    string err = json["error"]?.ToString() ?? "Sign-in canceled or timed out. Please try again.";
                    FailPendingOAuthFlow(err);
                }
            }
            catch
            {
                // Ignore transient JSON parse error and continue polling.
            }
        }
    }

    private void OnDeepLinkActivated(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!url.StartsWith("roatandomino://auth", StringComparison.OrdinalIgnoreCase)) return;

        string code = ExtractQueryParam(url, "code");
        string provider = ExtractQueryParam(url, "provider");
        string state = ExtractQueryParam(url, "state");
        if (string.IsNullOrWhiteSpace(provider))
        {
            provider = pendingOAuthProvider ?? "Google";
        }

        if (string.IsNullOrWhiteSpace(code)) return;

        // Ignore stale deep link redirects from a previously canceled/retried attempt.
        if (!string.IsNullOrWhiteSpace(pendingOAuthState) &&
            !string.IsNullOrWhiteSpace(state) &&
            !string.Equals(state, pendingOAuthState, StringComparison.Ordinal))
        {
            return;
        }

        lastProcessedDeepLinkUrl = url;
        RedeemOAuthOneTimeCode(provider, code, oauthAttemptSequence);
    }

    private static string ExtractQueryParam(string url, string key)
    {
        int qIdx = url.IndexOf('?');
        if (qIdx < 0 || qIdx >= url.Length - 1) return string.Empty;
        string query = url.Substring(qIdx + 1);
        string[] pairs = query.Split('&');
        foreach (string pair in pairs)
        {
            int eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            string k = Uri.UnescapeDataString(pair.Substring(0, eq));
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair.Substring(eq + 1));
            }
        }
        return string.Empty;
    }

    private void RedeemOAuthOneTimeCode(string provider, string oneTimeCode, int attemptId)
    {
        string trimmedCode = (oneTimeCode ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedCode)) return;
        if (oauthCodeSubmitted || redeemedOAuthCodes.Contains(trimmedCode)) return;

        if (!EnsureConnectedForRequest())
        {
            FailPendingOAuthFlow("Disconnected from server. Please reconnect and try again.");
            return;
        }

        oauthCodeSubmitted = true;
        redeemedOAuthCodes.Add(trimmedCode);
        pendingOAuthProvider = provider;
        pendingOAuthState = null;
        pendingOAuthHttpBase = null;
        oauthPollRequestInFlight = false;
        oauthFocusRegainedRealtime = -1f;

        if (oauthFlowCoroutine != null)
        {
            StopCoroutine(oauthFlowCoroutine);
            oauthFlowCoroutine = null;
        }
        if (oauthFocusPollCoroutine != null)
        {
            StopCoroutine(oauthFocusPollCoroutine);
            oauthFocusPollCoroutine = null;
        }
        if (oauthRedeemTimeoutCoroutine != null)
        {
            StopCoroutine(oauthRedeemTimeoutCoroutine);
            oauthRedeemTimeoutCoroutine = null;
        }
        if (oauthWaitingModal != null) oauthWaitingModal.SetActive(false);

        // Keep auth buttons interactable so tapping Google/Facebook again always cancels and retries immediately.
        SetAuthButtonsInteractable(true);

        subscribedClient.AddToSendQueue(MessageFrameBuilder.SocialAuthFrame(new SocialAuthDto
        {
            Provider = provider,
            OneTimeCode = trimmedCode
        }));
        SetFeedback($"Finishing {provider} sign-in...", RoatanVisualAssets.IslandGold);
        oauthRedeemTimeoutCoroutine = StartCoroutine(OAuthRedeemTimeoutCoroutine(attemptId));
    }

    private IEnumerator OAuthRedeemTimeoutCoroutine(int attemptId)
    {
        yield return new WaitForSecondsRealtime(OAuthRedeemTimeoutSeconds);
        if (attemptId == oauthAttemptSequence && oauthCodeSubmitted && !isSignedIn)
        {
            FailPendingOAuthFlow("Sign-in canceled or timed out. Please try again.");
        }
    }

    public static bool ValidateRegistrationInputs(string email, string username, string password, string birthdate, out string error)
    {
        if (string.IsNullOrWhiteSpace(email) || !EmailValidationRegex.IsMatch(email))
        {
            error = "Please enter a valid email address.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(username) || !UsernameValidationRegex.IsMatch(username))
        {
            error = "Username must be 3–16 letters or numbers.";
            return false;
        }

        if (string.IsNullOrEmpty(password) || password.Length < 8 || !HasCapitalRegex.IsMatch(password) || !HasNumberOrSymbolRegex.IsMatch(password))
        {
            error = "Password must be at least 8 characters and include at least one capital letter (A-Z) and one number or special character (!@#$%).";
            return false;
        }

        string[] dateFormats = { "MM/dd/yyyy", "M/d/yyyy", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" };
        if (string.IsNullOrWhiteSpace(birthdate) || !DateTime.TryParseExact(birthdate.Trim(), dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            error = "Please enter a valid date of birth (MM/DD/YYYY).";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private void SubmitLogout()
    {
        RoatanSoundFX.Instance?.PlayTap();
        CancelPendingManualAuth(clearFeedback: false);
        CancelPendingOAuthFlow(clearFeedback: true);
        if (subscribedClient != null)
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.DisconnectionFrame());
        }
        isSignedIn = false;
        currentLobby = null;
        myTeamDetails = null;
        latestTeamsList = null;
        latestTeamLeaderboard = null;
        latestOpenChallenges = null;
        pendingTeamChallenge = null;
        pendingDirectChallenge = null;
        selectedActionPlayer = null;
        isSpectatingMatch = false;
        spectatingGameId = 0;
        liveSpectatorCount = 0;
        spectatingPlayers.Clear();
        teamChatMessages.Clear();
        dmThreadsByUserId.Clear();
        dmPartnerNamesByUserId.Clear();
        unreadTeamChatCount = 0;
        unreadDmCountByUserId.Clear();
        activeDmPartnerUserId = 0;
        activeDmPartnerUsername = string.Empty;
        UpdateChatTabUnreadBadges();
        editTeamDraftTeamId = -1;
        if (challengeTeamModal != null) challengeTeamModal.SetActive(false);
        if (incomingTeamChallengeModal != null) incomingTeamChallengeModal.SetActive(false);
        if (playerActionModal != null) playerActionModal.SetActive(false);
        if (directChallengeModal != null) directChallengeModal.SetActive(false);
        if (incomingDirectChallengeModal != null) incomingDirectChallengeModal.SetActive(false);
        if (guestGateModal != null) guestGateModal.SetActive(false);
        RoatanRemoteConfigManager.Instance?.ClearAuthenticatedSession(refreshNow: true);
        ShowSubView(authView);
    }

    private void RequestChatHistories()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetChatHistoryFrame(new GetChatHistoryDto
        {
            ChannelType = SocialChatChannelType.Team,
            Limit = 60
        }));
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetChatHistoryFrame(new GetChatHistoryDto
        {
            ChannelType = SocialChatChannelType.Direct,
            OtherUserId = null,
            Limit = 100
        }));
    }

    private void RequestLobbiesList()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetAllLobbyFrame());
    }

    private void RequestPlayerRoster()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetPlayerRosterFrame());
    }

    private void RequestLeaderboard()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetLeaderboardFrame());
    }

    private void RequestTeamLeaderboard()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetTeamLeaderboardFrame());
    }

    private void RequestMyTeam()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetMyTeamFrame());
    }

    private void RequestTeamsList(string query = null)
    {
        if (!EnsureConnectedForRequest()) return;
        string q = query ?? teamSearchQuery;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetTeamsFrame(new GetTeamsRequestDto { SearchQuery = q }));
    }

    private void RequestOpenTeamChallenges()
    {
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.GetOpenTeamChallengesFrame());
    }

    private void RequestQuickRanked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (IsCurrentUserGuest())
        {
            ShowGuestUpgradePrompt();
            return;
        }
        if (!EnsureConnectedForRequest()) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinRankedFrame());
        SetFeedback("Searching for ranked match...", RoatanVisualAssets.IslandGold);
    }

    private void RequestCreateLobby()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!CheckOnlineFeatureOrShowPremium(
                RoatanRemoteConfigManager.FeatureCustomPrivateTables,
                "Custom Private Tables",
                "Creating custom online tables requires Roatán Domino Premium."))
        {
            return;
        }
        if (!EnsureConnectedForRequest()) return;

        if (createBoardTableStyle == RoatanTableStyle.Vertical &&
            !IsOnlineFeatureAccessible(RoatanRemoteConfigManager.FeatureVerticalTableStyle))
        {
            createBoardTableStyle = RoatanTableStyle.Horizontal;
        }

        string tableName = string.IsNullOrWhiteSpace(createLobbyNameInput.text)
            ? "Roatan Table"
            : createLobbyNameInput.text.Trim();

        int effectiveMaxPlayers = createMatchFormat == MatchFormat.SIX_LOV
            ? 4
            : (createMatchFormat == MatchFormat.TWO_BEST && createLobbyMaxPlayers == 3 ? 2 : createLobbyMaxPlayers);

        subscribedClient.AddToSendQueue(MessageFrameBuilder.CreateLobbyFrame(new CreateLobbyDto
        {
            Name = tableName,
            MaxNumberOfPlayer = effectiveMaxPlayers,
            Public = true,
            TableStyle = createTableStyle,
            RoatanTableStyle = createBoardTableStyle,
            MatchFormat = createMatchFormat,
            OneOnePlayoff = createMatchFormat == MatchFormat.SIX_LOV ? createOneOnePlayoff : false,
            TurnTimerSeconds = createTurnTimerSeconds,
            AutoSkipSeconds = createAutoSkipSeconds
        }));
    }

    private void RequestUpdateLobbyTableStyle(RoatanTableStyle style)
    {
        if (!EnsureConnectedForRequest() || currentLobby == null) return;
        if (!IsLocalPlayerTableHost() || localReady) return;
        if (currentLobby.RoatanTableStyle == style) return;
        if (style == RoatanTableStyle.Vertical &&
            !CheckOnlineFeatureOrShowPremium(
                RoatanRemoteConfigManager.FeatureVerticalTableStyle,
                "Vertical Table Style",
                "Vertical Table Style requires Roatán Domino Premium."))
        {
            return;
        }

        RoatanSoundFX.Instance?.PlayTap();
        subscribedClient.AddToSendQueue(MessageFrameBuilder.UpdateLobbySettingsFrame(new LobbySettingsUpdateDto
        {
            LobbyId = currentLobby.Id,
            TableStyle = style
        }));
    }

    private void RequestJoinByCode()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!CheckOnlineFeatureOrShowPremium(
                RoatanRemoteConfigManager.FeatureCustomPrivateTables,
                "Custom Private Tables",
                "Joining private tables by code requires Roatán Domino Premium."))
        {
            return;
        }
        if (!EnsureConnectedForRequest()) return;
        if (string.IsNullOrWhiteSpace(joinCodeInput.text))
        {
            SetFeedback("Enter a private table code first.", RoatanVisualAssets.SunsetCoral);
            return;
        }

        subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyWithCodeFrame(new LobbyCodeDto
        {
            Code = joinCodeInput.text.Trim()
        }));
    }

    private void RequestSwitchSeat(int targetSeatIndex)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!EnsureConnectedForRequest() || currentLobby == null) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.SwitchTableSeatFrame(new SwitchTableSeatDto
        {
            TargetSeatIndex = targetSeatIndex
        }));
    }

    private void RequestAddBot(int seatIndex)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!EnsureConnectedForRequest() || currentLobby == null) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.AddTableBotFrame(new AddTableBotDto
        {
            SeatIndex = seatIndex,
            Difficulty = "Expert"
        }));
    }

    private void RequestRemoveBot(int seatIndex)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!EnsureConnectedForRequest() || currentLobby == null) return;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.RemoveTableBotFrame(new RemoveTableBotDto
        {
            SeatIndex = seatIndex
        }));
    }

    private void RequestStartTableMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!EnsureConnectedForRequest() || currentLobby == null) return;

        int humanCount = currentLobby.Players != null ? currentLobby.Players.Count(p => !p.IsBot) : 0;
        if (humanCount < 2)
        {
            SetFeedback($"Need at least 2 real players to start online ({humanCount}/2 humans seated). Use Offline Mode to play solo vs bots.", RoatanVisualAssets.SunsetCoral);
            return;
        }

        bool hasUnreadyHumans =
            (currentLobby.UnreadyHumanIds != null && currentLobby.UnreadyHumanIds.Count > 0) ||
            (currentLobby.Seats != null && currentLobby.Seats.Any(s => s != null && s.IsOccupied && !s.IsBot && !s.IsReady));

        subscribedClient.AddToSendQueue(MessageFrameBuilder.StartTableMatchFrame());
        if (hasUnreadyHumans)
        {
            SetFeedback("Waiting for all seated players to hit Ready...", RoatanVisualAssets.IslandGold);
        }
        else
        {
            SetFeedback("Starting match...", RoatanVisualAssets.IslandGold);
        }
    }

    private void RequestInvitePlayer(PlayerPresenceDto target)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!EnsureConnectedForRequest() || target == null) return;
        if (currentLobby == null)
        {
            SetFeedback("Join or create a table first to invite players.", RoatanVisualAssets.IslandGold);
            return;
        }
        if (IsPlayerSeatedInCurrentLobby(target.UserId))
        {
            SetFeedback($"{target.Username} is already seated at this table.", RoatanVisualAssets.IslandGold);
            return;
        }
        subscribedClient.AddToSendQueue(MessageFrameBuilder.SendTableInviteFrame(new TableInviteDto
        {
            TargetUserId = target.UserId,
            TargetUsername = target.Username
        }));
        if (invitePlayersModal != null && invitePlayersModal.activeSelf)
        {
            invitePlayersModal.SetActive(false);
        }
        SetFeedback($"Invite sent to {target.Username}", RoatanVisualAssets.PalmGreen);
    }

    private void ToggleLobbyReady()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (subscribedClient == null) return;
        localReady = !localReady;
        if (localReady)
        {
            ClearReadyPromptBanner();
        }
        subscribedClient.AddToSendQueue(MessageFrameBuilder.ReadyLobbyFrame());
        RefreshLobbyReadyButton();
        RefreshLobbyTableStyleBar(IsLocalPlayerTableHost());
    }

    private void RefreshLobbyTableStyleBar(bool isHost)
    {
        if (currentLobby == null) return;
        RoatanTableStyle lobbyBoardStyle = currentLobby.RoatanTableStyle;
        bool hostCanEditStyle = isHost && !localReady;
        if (lobbyTableStyleLabel != null)
        {
            if (hostCanEditStyle)
            {
                lobbyTableStyleLabel.text = "Table Style:";
                lobbyTableStyleLabel.color = RoatanVisualAssets.BrightGold;
            }
            else if (isHost && localReady)
            {
                lobbyTableStyleLabel.text = "Table Style (Unready to edit):";
                lobbyTableStyleLabel.color = new Color(1f, 0.80f, 0.36f);
            }
            else
            {
                lobbyTableStyleLabel.text = "Table Style (Host):";
                lobbyTableStyleLabel.color = new Color(0.76f, 0.92f, 0.96f);
            }
        }

        foreach (KeyValuePair<RoatanTableStyle, Image> kv in lobbyTableStyleBtns)
        {
            if (kv.Value == null) continue;
            bool active = kv.Key == lobbyBoardStyle;
            if (lobbyTableStyleBtnRefs.TryGetValue(kv.Key, out Button btnRef) && btnRef != null)
            {
                btnRef.interactable = hostCanEditStyle;
            }

            if (hostCanEditStyle)
            {
                kv.Value.color = active ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.InactiveSlate;
                TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
                if (lbl != null)
                {
                    lbl.color = active ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
                }
            }
            else
            {
                kv.Value.color = active
                    ? new Color(0.56f, 0.45f, 0.18f, 0.94f)
                    : new Color(0.11f, 0.16f, 0.22f, 0.72f);
                TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
                if (lbl != null)
                {
                    lbl.color = active ? new Color(1f, 0.94f, 0.72f, 0.98f) : new Color(0.56f, 0.64f, 0.70f, 0.75f);
                }
            }
        }
    }

    private void LeaveCurrentLobby()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (subscribedClient != null)
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveLobbyFrame());
        }
        currentLobby = null;
        localReady = false;
        ClearReadyPromptBanner();
        if (invitePlayersModal != null) invitePlayersModal.SetActive(false);
        ShowSubView(hubView);
        RequestLobbiesList();
        RequestPlayerRoster();
    }

    private bool IsLiveOnlineSocketConnected()
    {
        if (Networking.Instance == null || Networking.Instance.IsOfflineMode)
        {
            return false;
        }

        IClient activeClient = Networking.Instance.GetClient();
        if (activeClient != null && subscribedClient != activeClient)
        {
            SubscribeToCurrentClient();
        }

        return Networking.Instance.IsConnected
            && subscribedClient != null
            && subscribedClient.IsConnected;
    }

    private bool EnsureConnectedForRequest()
    {
        if (!IsLiveOnlineSocketConnected())
        {
            RefreshConnectionBadge();
            SetFeedback(RoatanLocalization.T("server_offline"), RoatanVisualAssets.SunsetCoral);
            return false;
        }
        return true;
    }

    // ==================== SERVER CALLBACKS ====================

    private void OnLoginResponse(ResponseDto dto)
    {
        CancelPendingManualAuth(clearFeedback: true);
        if (dto != null && dto.OkResult)
        {
            CompleteSignInSuccess(loginUserInput != null ? loginUserInput.text : string.Empty);
        }
        else
        {
            string err = FormatFriendlyError(dto, "Incorrect username or password.");
            ShowAuthError(err);
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnSocialAuthResponse(ResponseDto dto)
    {
        CancelPendingOAuthFlow(clearFeedback: true);
        if (dto != null && dto.OkResult)
        {
            CompleteSignInSuccess("Player");
        }
        else
        {
            string err = FormatFriendlyError(dto, "Social sign-in failed. Please try again.");
            ShowAuthError(err);
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnGuestLoginResponse(ResponseDto dto)
    {
        CancelPendingManualAuth(clearFeedback: true);
        if (dto != null && dto.OkResult)
        {
            CompleteSignInSuccess("Guest");
        }
        else
        {
            string err = FormatFriendlyError(dto, "Unable to enter Guest Mode right now. Please try again.");
            ShowAuthError(err);
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnJoinRankedResponse(ResponseDto dto)
    {
        if (dto == null || dto.OkResult) return;
        string err = FormatFriendlyError(dto, GuestIncognitoPromptMessage);
        if (dto.ErrorType == ErrorTypes.GuestActionNotAllowed || IsCurrentUserGuest())
        {
            ShowGuestUpgradePrompt(err);
        }
        else
        {
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void CompleteSignInSuccess(string fallbackName)
    {
        CancelPendingManualAuth();
        CancelPendingOAuthFlow();
        isSignedIn = true;
        ClearAuthError();
        SetServerSettingsExpanded(false);
        if (oauthWaitingModal != null) oauthWaitingModal.SetActive(false);
        if (guestGateModal != null) guestGateModal.SetActive(false);
        bool isGuest = IsCurrentUserGuest();
        string welcomeName = subscribedClient?.User != null && !string.IsNullOrWhiteSpace(subscribedClient.User.Login)
            ? subscribedClient.User.Login
            : fallbackName;
        SetFeedback(
            isGuest
                ? $"Playing as {welcomeName} [Guest] • Instant casual play (no stats or Elo saved)."
                : "Welcome back!",
            isGuest ? RoatanVisualAssets.IslandGold : RoatanVisualAssets.PalmGreen);

        List<MessageFrame> initFrames = new List<MessageFrame>
        {
            MessageFrameBuilder.ReadyConnectedFrame(),
            MessageFrameBuilder.CheckActiveMatchFrame(new RejoinSessionRequestDto
            {
                MatchId = pendingSavedSession?.MatchId ?? 0,
                LobbyId = pendingSavedSession?.LobbyId ?? 0,
                PlayerId = subscribedClient.User != null ? subscribedClient.User.Id : (pendingSavedSession?.PlayerId ?? 0),
                ReconnectToken = pendingSavedSession?.ReconnectToken
            }),
            MessageFrameBuilder.GetAllLobbyFrame(),
            MessageFrameBuilder.GetPlayerRosterFrame(),
            MessageFrameBuilder.GetLeaderboardFrame(),
            MessageFrameBuilder.GetTeamLeaderboardFrame(),
            MessageFrameBuilder.GetTeamsFrame(new GetTeamsRequestDto())
        };
        if (!isGuest)
        {
            initFrames.Add(MessageFrameBuilder.GetMyTeamFrame());
            initFrames.Add(MessageFrameBuilder.GetOpenTeamChallengesFrame());
            initFrames.Add(MessageFrameBuilder.GetChatHistoryFrame(new GetChatHistoryDto { ChannelType = SocialChatChannelType.Team, Limit = 60 }));
            initFrames.Add(MessageFrameBuilder.GetChatHistoryFrame(new GetChatHistoryDto { ChannelType = SocialChatChannelType.Direct, Limit = 100 }));
        }
        subscribedClient.AddToSendQueue(initFrames);
        RefreshHubProfileHeader(fallbackName);
        ShowSubView(hubView);

        // Automatically download & cache social profile photo (Google/Facebook) if we have an AvatarUrl without cached bytes yet
        UserDto user = subscribedClient?.User;
        if (!isGuest && user != null && user.Id > 0)
        {
            string sessionToken = subscribedClient is Client concreteClient && concreteClient.SessionToken != Guid.Empty
                ? concreteClient.SessionToken.ToString()
                : string.Empty;
            RoatanRemoteConfigManager.Instance?.SetAuthenticatedSession(user.Id, sessionToken, refreshNow: true);
        }
        else
        {
            RoatanRemoteConfigManager.Instance?.ClearAuthenticatedSession(refreshNow: true);
        }
        RefreshOnlineLiveOpsGates();

        if (!isGuest && user != null && !string.IsNullOrWhiteSpace(user.AvatarUrl) && string.IsNullOrWhiteSpace(user.AvatarBase64))
        {
            StartCoroutine(AdoptSocialPhotoCoroutine(user.AvatarUrl, silent: true));
        }
    }

    private static int ResolveDisplayElo(UserDto user)
    {
        if (user == null) return RoatanRankTierHelper.DefaultElo;
        return user.Elo >= RoatanRankTierHelper.MinElo ? user.Elo : RoatanRankTierHelper.DefaultElo;
    }

    private static int ResolveDisplayElo(int rawElo)
    {
        return rawElo >= RoatanRankTierHelper.MinElo ? rawElo : RoatanRankTierHelper.DefaultElo;
    }

    private void RefreshHubProfileHeader(string fallbackName = "Online Player")
    {
        UserDto user = subscribedClient?.User;
        bool isGuest = IsCurrentUserGuest();
        string loginName = user != null && !string.IsNullOrWhiteSpace(user.Login) ? user.Login : fallbackName;

        if (hubWelcomeLabel != null)
        {
            RectTransform welcomeRect = hubWelcomeLabel.GetComponent<RectTransform>();
            if (isGuest)
            {
                if (welcomeRect != null)
                {
                    welcomeRect.anchoredPosition = new Vector2(-180f, 0f);
                    welcomeRect.sizeDelta = new Vector2(384f, 84f);
                }
                hubWelcomeLabel.text = $"{loginName} <color=#F7C948>[Guest]</color>\n<size=19><color=#9FC5D0>Incognito • Casual Play</color></size>";
            }
            else
            {
                if (welcomeRect != null)
                {
                    welcomeRect.anchoredPosition = new Vector2(-148f, 0f);
                    welcomeRect.sizeDelta = new Vector2(448f, 84f);
                }
                int elo = ResolveDisplayElo(user);
                string rankBadge = RoatanRankTierHelper.FormatRichBadge(elo);
                hubWelcomeLabel.text = $"{loginName}  <size=24>{rankBadge}</size>";
            }
        }

        if (hubProfileBtnObj != null) hubProfileBtnObj.SetActive(!isGuest);
        if (hubSignOutBtnObj != null) hubSignOutBtnObj.SetActive(!isGuest);
        if (hubGuestUpgradeBtnObj != null) hubGuestUpgradeBtnObj.SetActive(isGuest);
        if (hubGuestExitBtnObj != null) hubGuestExitBtnObj.SetActive(isGuest);

        RefreshQuickRankedButtonForAccountType();

        ApplyCircularAvatar(
            hubAvatarImg,
            hubAvatarInitialsLabel,
            user != null ? $"u_{user.Id}" : "local",
            isGuest ? null : user?.AvatarBase64,
            loginName);
    }

    private void RefreshQuickRankedButtonForAccountType()
    {
        bool isGuest = IsCurrentUserGuest();
        if (quickRankedBtnImg != null)
        {
            quickRankedBtnImg.color = isGuest
                ? new Color(0.20f, 0.26f, 0.33f, 0.96f)
                : RoatanVisualAssets.BrightGold;
        }
        if (quickRankedOutlineImg != null)
        {
            quickRankedOutlineImg.color = isGuest
                ? new Color(0.55f, 0.62f, 0.70f, 0.45f)
                : new Color(1f, 0.90f, 0.52f, 0.80f);
        }
        if (quickRankedLabel != null)
        {
            quickRankedLabel.text = isGuest
                ? $"{RoatanLocalization.T("quick_ranked")}  <size=22><color=#F7C948>[Account Required]</color></size>"
                : RoatanLocalization.T("quick_ranked");
            quickRankedLabel.color = isGuest
                ? new Color(0.76f, 0.84f, 0.90f, 0.95f)
                : new Color(0.06f, 0.10f, 0.14f, 1f);
        }
    }

    private void OnGetInfoProfileResponse(ResponseObjectDto<InfoProfileDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        RefreshHubProfileHeader();
        if (profileModal != null && profileModal.activeSelf)
        {
            RefreshProfileModalUI(dto.Object.Statistic);
        }
    }

    private void OnUpdateProfileAvatarResponse(ResponseObjectDto<UserDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            string err = FormatFriendlyError(dto, "Could not update profile photo.");
            if (profileModalStatusLabel != null) profileModalStatusLabel.text = err;
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        RefreshHubProfileHeader();
        if (profileModal != null && profileModal.activeSelf)
        {
            RefreshProfileModalUI(null);
            if (profileModalStatusLabel != null)
            {
                profileModalStatusLabel.text = "Profile photo saved!";
                profileModalStatusLabel.color = RoatanVisualAssets.PalmGreen;
            }
        }
        if (lobbyView != null && lobbyView.activeSelf && currentLobby != null)
        {
            RefreshLobbyView();
        }
        SetFeedback("Profile photo updated!", RoatanVisualAssets.PalmGreen);
    }

    private void OnDeleteAccountResponse(ResponseDto dto)
    {
        if (dto == null || !dto.OkResult)
        {
            string err = FormatFriendlyError(dto, "Could not delete account. Please try again.");
            if (deleteConfirmErrorLabel != null) deleteConfirmErrorLabel.text = err;
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        // Clear all local credentials, cached avatars, and active match sessions
        PlayerPrefs.DeleteKey(PrefSocialDeviceIdKey);
        PlayerPrefs.Save();
        RoatanMatchSessionStore.ClearSession();
        RoatanAndroidPhotoPicker.ClearCache();
        pendingSavedSession = null;
        currentLobby = null;
        localReady = false;
        isSignedIn = false;

        if (loginUserInput != null) loginUserInput.text = string.Empty;
        if (loginPassInput != null) loginPassInput.text = string.Empty;
        if (regEmailInput != null) regEmailInput.text = string.Empty;
        if (regUserInput != null) regUserInput.text = string.Empty;
        if (regPassInput != null) regPassInput.text = string.Empty;
        if (profileModal != null) profileModal.SetActive(false);
        if (deleteAccountModal != null) deleteAccountModal.SetActive(false);

        ShowSubView(authView);
        SelectAuthTab(isSignIn: true);
        SetFeedback("Your account has been permanently deleted.", RoatanVisualAssets.IslandGold);
    }

    private IEnumerator AdoptSocialPhotoCoroutine(string avatarUrl, bool silent)
    {
        if (!silent && profileModalStatusLabel != null)
        {
            profileModalStatusLabel.text = "Downloading social photo...";
            profileModalStatusLabel.color = RoatanVisualAssets.IslandGold;
        }

        yield return RoatanAndroidPhotoPicker.DownloadAndCompressUrlCoroutine(
            avatarUrl,
            base64 =>
            {
                if (EnsureConnectedForRequest())
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.UpdateProfileAvatarFrame(new UpdateProfileAvatarDto
                    {
                        AvatarBase64 = base64,
                        AvatarUrl = avatarUrl
                    }));
                }
            },
            err =>
            {
                if (!silent)
                {
                    if (profileModalStatusLabel != null)
                    {
                        profileModalStatusLabel.text = err;
                        profileModalStatusLabel.color = RoatanVisualAssets.SunsetCoral;
                    }
                    SetFeedback(err, RoatanVisualAssets.SunsetCoral);
                }
            });
    }

    private void OpenProfileModal()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (subscribedClient?.User == null) return;
        RefreshProfileModalUI(null);
        if (profileModalStatusLabel != null) profileModalStatusLabel.text = string.Empty;
        if (profileModal != null)
        {
            profileModal.transform.SetAsLastSibling();
            profileModal.SetActive(true);
        }
        if (!IsCurrentUserGuest() && EnsureConnectedForRequest())
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.GetInfoProfileFrame());
        }
    }

    private void RefreshProfileModalUI(StatisticDto stats)
    {
        UserDto user = subscribedClient?.User;
        if (user == null) return;
        bool isGuest = IsCurrentUserGuest();

        ApplyCircularAvatar(profileModalAvatarImg, profileModalAvatarInitials, $"u_{user.Id}", isGuest ? null : user.AvatarBase64, user.Login);
        if (profileModalNameLabel != null)
        {
            profileModalNameLabel.text = isGuest ? $"{user.Login} <color=#F7C948>[Guest]</color>" : user.Login;
        }
        if (profileModalEmailLabel != null)
        {
            profileModalEmailLabel.text = isGuest
                ? "Incognito Guest Session • Temporary"
                : (string.IsNullOrWhiteSpace(user.Email) ? "No email on file" : user.Email);
        }

        string provider = string.IsNullOrWhiteSpace(user.AuthProvider) ? "Email" : user.AuthProvider;
        if (profileModalProviderBadge != null)
        {
            profileModalProviderBadge.text = isGuest ? "Incognito Guest Mode" : $"Signed in with {provider}";
        }

        if (profileModalStatsLabel != null)
        {
            if (isGuest)
            {
                profileModalStatsLabel.text = $"<color=#F7C948>Ranked Stats Disabled in Guest Mode</color>\n<size=20><color=#CBE6EE>{GuestIncognitoPromptMessage}</color></size>";
            }
            else
            {
                int elo = ResolveDisplayElo(user);
                string rankBadge = RoatanRankTierHelper.FormatRichBadge(elo);
                int wins = user.Wins > 0 || user.Losses > 0 ? user.Wins : (stats != null ? stats.NumberOfGameWon : 0);
                int losses = user.Wins > 0 || user.Losses > 0 ? user.Losses : (stats != null ? stats.NumberOfGameLost : 0);
                string accStr = user.TotalMoves > 0 ? $"{user.AccuracyPercent:0.#}%" : "—";
                string speedStr = user.AverageTurnSeconds > 0.01 ? $"{user.AverageTurnSeconds:0.0}s" : "—";
                profileModalStatsLabel.text = $"{rankBadge} Elo\n<size=22>W/L: {wins}-{losses}  •  Acc: {accStr}  •  Assists: {user.WinAssists}  •  Avg: {speedStr}</size>";
            }
        }

        if (profileChangePhotoBtnObj != null) profileChangePhotoBtnObj.SetActive(!isGuest);
        if (profileDeleteAccountBtnObj != null) profileDeleteAccountBtnObj.SetActive(!isGuest);
        if (profileGuestUpgradeBtnObj != null) profileGuestUpgradeBtnObj.SetActive(isGuest);

        if (profileAdoptSocialBtn != null)
        {
            bool hasSocialPhoto = !isGuest && !string.IsNullOrWhiteSpace(user.AvatarUrl);
            profileAdoptSocialBtn.gameObject.SetActive(hasSocialPhoto);
        }
    }

    private void OpenDeleteAccountModal()
    {
        RoatanSoundFX.Instance?.PlayTap();
        deleteConfirmSecondTapArmed = false;
        if (deleteConfirmInput != null) deleteConfirmInput.text = string.Empty;
        if (deleteConfirmErrorLabel != null) deleteConfirmErrorLabel.text = string.Empty;
        if (deleteConfirmBtnLabel != null) deleteConfirmBtnLabel.text = "Confirm Delete";
        if (deleteAccountModal != null)
        {
            deleteAccountModal.transform.SetAsLastSibling();
            deleteAccountModal.SetActive(true);
        }
    }

    private void SubmitDeleteAccountConfirmed()
    {
        RoatanSoundFX.Instance?.PlayTap();
        string typed = deleteConfirmInput != null ? deleteConfirmInput.text.Trim() : string.Empty;
        bool typedDelete = string.Equals(typed, "DELETE", StringComparison.OrdinalIgnoreCase);

        if (!typedDelete && !deleteConfirmSecondTapArmed)
        {
            deleteConfirmSecondTapArmed = true;
            if (deleteConfirmBtnLabel != null) deleteConfirmBtnLabel.text = "Tap Again to Permanently Delete";
            if (deleteConfirmErrorLabel != null)
            {
                deleteConfirmErrorLabel.text = "Type DELETE or tap once more to permanently delete your account.";
                deleteConfirmErrorLabel.color = RoatanVisualAssets.IslandGold;
            }
            return;
        }

        if (!EnsureConnectedForRequest())
        {
            if (deleteConfirmErrorLabel != null)
            {
                deleteConfirmErrorLabel.text = "Not connected to server.";
                deleteConfirmErrorLabel.color = RoatanVisualAssets.SunsetCoral;
            }
            return;
        }

        subscribedClient.AddToSendQueue(MessageFrameBuilder.DeleteAccountFrame());
        if (deleteConfirmErrorLabel != null)
        {
            deleteConfirmErrorLabel.text = "Deleting account...";
            deleteConfirmErrorLabel.color = RoatanVisualAssets.IslandGold;
        }
    }

    private static void ApplyCircularAvatar(Image avatarImg, TMP_Text initialsLbl, string cacheKey, string base64, string displayName)
    {
        if (avatarImg == null) return;
        Color bg = RoatanAndroidPhotoPicker.GetFallbackAvatarColor(displayName);
        Sprite sprite = RoatanAndroidPhotoPicker.GetOrCreateCircularAvatarSprite(cacheKey, base64, bg, out bool hasPhoto);
        avatarImg.sprite = sprite;
        avatarImg.color = Color.white;
        if (initialsLbl != null)
        {
            initialsLbl.gameObject.SetActive(!hasPhoto);
            if (!hasPhoto)
            {
                initialsLbl.text = RoatanAndroidPhotoPicker.GetInitials(displayName);
            }
        }
    }

    private void OnRegisterResponse(ResponseDto dto)
    {
        CancelPendingManualAuth(clearFeedback: true);
        if (dto != null && dto.OkResult)
        {
            ClearAuthError();
            SelectAuthTab(isSignIn: true);
            if (loginUserInput != null && regUserInput != null)
            {
                loginUserInput.text = regUserInput.text;
            }
            SetFeedback("Account created! You can now Sign In.", RoatanVisualAssets.PalmGreen);
        }
        else
        {
            string err = FormatFriendlyError(dto, "Could not create account. Please check your details.");
            ShowAuthError(err);
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnLogoutResponse(ResponseDto dto)
    {
        isSignedIn = false;
        currentLobby = null;
        myTeamDetails = null;
        latestTeamsList = null;
        editTeamDraftTeamId = -1;
        ShowSubView(authView);
    }

    private void OnGetAllLobbiesResponse(ResponseObjectDto<LobbiesInfoDto> dto)
    {
        foreach (GameObject row in spawnedLobbyRows) Destroy(row);
        spawnedLobbyRows.Clear();
        liveRejoinRowTrackers.Clear();
        liveBroadcastBadgeImgs.Clear();

        if (!dto.OkResult || dto.Object == null || dto.Object.Lobbies == null || dto.Object.Lobbies.Count == 0)
        {
            GameObject emptyRow = CreateCard(lobbiesListContent, "EmptyRow", new Color(0.08f, 0.21f, 0.27f, 0.78f), Vector2.zero, new Vector2(900f, 102f));
            emptyRow.AddComponent<LayoutElement>().preferredHeight = 102f;
            CreateText(emptyRow.transform, "EmptyLbl", "No public tables open yet — create one above!", 26, FontStyles.Italic, new Color(0.84f, 0.94f, 0.97f), Vector2.zero, new Vector2(850f, 70f));
            spawnedLobbyRows.Add(emptyRow);
            return;
        }

        foreach (LobbyInfoDto table in dto.Object.Lobbies)
        {
            LobbyInfoDto captured = table;
            bool isLive = table.IsInProgress;
            bool canRejoin = isLive && table.CanRejoin && table.RejoinSecondsRemaining > 0;
            bool isFull = table.NumberOfPlayer >= table.MaxNumberOfPlayer;
            Color cardColor = canRejoin
                ? new Color(0.09f, 0.30f, 0.24f, 0.98f)
                : (isLive
                    ? new Color(0.10f, 0.19f, 0.30f, 0.98f)
                    : (table.IsHouseTable
                        ? new Color(0.07f, 0.24f, 0.30f, 0.98f)
                        : new Color(0.06f, 0.18f, 0.26f, 0.96f)));

            GameObject row = CreateCard(lobbiesListContent, $"Table_{table.Id}_{(isLive ? "Live" : "Open")}", cardColor, Vector2.zero, new Vector2(900f, 168f));
            row.AddComponent<LayoutElement>().preferredHeight = 168f;
            CreateOutline(row.transform, isLive
                ? new Color(1f, 0.36f, 0.34f, 0.65f)
                : (table.IsHouseTable ? new Color(0.95f, 0.74f, 0.24f, 0.75f) : new Color(0.24f, 0.48f, 0.58f, 0.45f)));

            // Left Circular Icon Badge (Teal House for Open Tables, Pulsing Red Broadcast for Live Matches)
            GameObject badgeObj = new GameObject("TableIconBadge");
            badgeObj.transform.SetParent(row.transform, false);
            RectTransform bRect = badgeObj.AddComponent<RectTransform>();
            bRect.anchoredPosition = new Vector2(-392f, 0f);
            bRect.sizeDelta = new Vector2(78f, 78f);
            Image bImg = badgeObj.AddComponent<Image>();
            bImg.sprite = RoatanVisualAssets.CircleSprite;
            bImg.color = isLive ? RoatanVisualAssets.NotificationCoral : new Color(0.08f, 0.40f, 0.46f, 1f);
            bImg.raycastTarget = false;
            CreateCircleRing(badgeObj.transform, isLive ? new Color(1f, 0.78f, 0.72f, 0.85f) : new Color(0.95f, 0.74f, 0.24f, 0.75f));

            CreateIcon(
                badgeObj.transform,
                "BadgeIcon",
                isLive ? RoatanVisualAssets.IconBroadcastSprite : RoatanVisualAssets.IconHouseTableSprite,
                isLive ? Color.white : RoatanVisualAssets.BrightGold,
                Vector2.zero,
                new Vector2(44f, 44f));

            if (isLive)
            {
                liveBroadcastBadgeImgs.Add(bImg);
            }

            string liveTag = canRejoin
                ? $"  <color=#4BE38D>[REJOIN • {table.RejoinSecondsRemaining}s]</color>"
                : (isLive
                    ? $"  <color=#FF6B6B>[LIVE • {table.SpectatorCount}]</color>"
                    : (table.IsHouseTable ? "  <color=#F7C948>[HOUSE]</color>" : string.Empty));
            string hostName = string.IsNullOrWhiteSpace(table.Creator) ? "House" : table.Creator;
            string modeBadge = FormatLobbyRulesBadge(table.MatchFormat, table.TableStyle, table.OneOnePlayoff, table.TurnTimerSeconds, table.AutoSkipSeconds, table.BotSpeedMode, table.RoatanTableStyle);
            string seatedSummary = (table.SeatedPlayers != null && table.SeatedPlayers.Count > 0)
                ? string.Join(", ", table.SeatedPlayers)
                : "Open — tap Join to sit!";

            TMP_Text titleTxt = CreateText(row.transform, "TTitle", $"{table.Name}{liveTag} ({table.NumberOfPlayer}/{table.MaxNumberOfPlayer})", 25, FontStyles.Bold, Color.white, new Vector2(-72f, 48f), new Vector2(536f, 40f));
            titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(row.transform, "TMeta", canRejoin ? $"Your Seat Reserved  •  {modeBadge}" : (isLive ? $"In Progress  •  {modeBadge}" : $"Host: {hostName}  •  {modeBadge}"), 21, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-72f, 4f), new Vector2(536f, 34f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(row.transform, "TSeated", $"Players: {seatedSummary}", 20, FontStyles.Italic, new Color(0.82f, 0.94f, 0.97f), new Vector2(-72f, -42f), new Vector2(536f, 36f)).alignment = TextAlignmentOptions.MidlineLeft;

            if (isLive)
            {
                if (canRejoin)
                {
                    Button playBtn = CreatePillButton(row.transform, "BtnRejoinPlay", "", RoatanVisualAssets.VibrantGreen, new Vector2(320f, 0f), new Vector2(220f, 86f), 24, () =>
                    {
                        RequestRejoinLiveMatch(captured.Id, captured.Name);
                    });
                    CreateIcon(playBtn.transform, "PlayIco", RoatanVisualAssets.IconPlaySprite, Color.white, new Vector2(-78f, 0f), new Vector2(28f, 28f));
                    TMP_Text playLbl = CreateText(playBtn.transform, "PlayTxt", $"PLAY ({table.RejoinSecondsRemaining}s)", 23, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(168f, 52f));
                    playLbl.raycastTarget = false;
                    liveRejoinRowTrackers.Add(new LiveRejoinRowTracker
                    {
                        MatchId = captured.Id,
                        MatchName = captured.Name,
                        RemainingSeconds = captured.RejoinSecondsRemaining,
                        ActionButton = playBtn,
                        ActionButtonImg = playBtn.GetComponent<Image>(),
                        ActionButtonLabel = playLbl,
                        TitleLabel = titleTxt,
                        SpectatorCount = captured.SpectatorCount,
                        NumberOfPlayer = captured.NumberOfPlayer,
                        MaxNumberOfPlayer = captured.MaxNumberOfPlayer,
                        SwitchedToSpectate = false
                    });
                }
                else
                {
                    RoatanRemoteConfigManager liveCfg = RoatanRemoteConfigManager.Instance;
                    bool spectateEnabled = liveCfg == null || liveCfg.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureSpectateLive);
                    bool spectateRequiresPremium = false;
                    bool spectateAccessible = liveCfg == null || liveCfg.CanAccessFeature(RoatanRemoteConfigManager.FeatureSpectateLive, out spectateRequiresPremium);

                    if (spectateEnabled)
                    {
                        Button watchBtn = CreatePillButton(row.transform, "BtnSpectateLive", "", RoatanVisualAssets.BrightLagoon, new Vector2(320f, 0f), new Vector2(220f, 86f), 23, () =>
                        {
                            RoatanSoundFX.Instance?.PlayTap();
                            if (!CheckOnlineFeatureOrShowPremium(
                                    RoatanRemoteConfigManager.FeatureSpectateLive,
                                    "Spectate Live Matches",
                                    "Live Match Spectating requires Roatán Domino Premium."))
                            {
                                return;
                            }
                            if (!EnsureConnectedForRequest()) return;
                            subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinAsSpectatorFrame(new JoinSpectatorDto { GameId = captured.Id }));
                            SetFeedback($"Joining {captured.Name} as spectator...", RoatanVisualAssets.IslandGold);
                        });
                        CreateIcon(watchBtn.transform, "EyeIco", RoatanVisualAssets.IconEyeSprite, Color.white, new Vector2(-76f, 0f), new Vector2(30f, 30f));
                        TMP_Text watchLbl = CreateText(watchBtn.transform, "WatchTxt", "Watch Live", 24, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(166f, 52f));
                        watchLbl.raycastTarget = false;
                        if (!spectateAccessible && spectateRequiresPremium)
                        {
                            CreateOnlineGoldProBadge(watchBtn.transform, new Vector2(74f, 32f));
                        }
                    }
                }
            }
            else
            {
                string joinLabel = isFull ? $"FULL ({table.NumberOfPlayer}/{table.MaxNumberOfPlayer})" : "Join";
                Color joinColor = isFull ? new Color(0.38f, 0.24f, 0.25f, 0.95f) : RoatanVisualAssets.VibrantGreen;
                Button joinBtn = CreatePillButton(row.transform, "BtnJoinTable", isFull ? joinLabel : "", joinColor, new Vector2(320f, 0f), new Vector2(220f, 86f), isFull ? 22 : 28, () =>
                {
                    if (captured.NumberOfPlayer >= captured.MaxNumberOfPlayer)
                    {
                        SetFeedback($"This table is full ({captured.NumberOfPlayer}/{captured.MaxNumberOfPlayer} players).", RoatanVisualAssets.SunsetCoral);
                        return;
                    }
                    RoatanSoundFX.Instance?.PlayTap();
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyFrame(new JoinLobbyDto { LobbyIdToJoin = captured.Id }));
                });
                if (!isFull)
                {
                    CreateIcon(joinBtn.transform, "JoinPlayIco", RoatanVisualAssets.IconPlaySprite, Color.white, new Vector2(-46f, 0f), new Vector2(30f, 30f));
                    TMP_Text joinLbl = CreateText(joinBtn.transform, "JoinTxt", "Join", 29, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(124f, 56f));
                    joinLbl.raycastTarget = false;
                }
                joinBtn.interactable = !isFull;
            }

            spawnedLobbyRows.Add(row);
        }
    }

    private void RequestRejoinLiveMatch(int matchId, string matchName)
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (!EnsureConnectedForRequest()) return;

        string token = (pendingSavedSession != null && pendingSavedSession.MatchId == matchId)
            ? pendingSavedSession.ReconnectToken
            : null;
        long playerId = subscribedClient?.User != null
            ? subscribedClient.User.Id
            : (pendingSavedSession?.PlayerId ?? 0);

        subscribedClient.AddToSendQueue(MessageFrameBuilder.RejoinMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = matchId,
            LobbyId = matchId,
            PlayerId = playerId,
            ReconnectToken = token
        }));
        SetFeedback($"Rejoining {matchName}...", RoatanVisualAssets.PalmGreen);
    }

    private void OnLobbyEnteredResponse(ResponseObjectDto<LobbyDto> dto)
    {
        if (!dto.OkResult || dto.Object == null)
        {
            string err = FormatFriendlyError(dto, "Unable to enter table.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        currentLobby = dto.Object;
        localReady = false;
        InLobby.SetOfflineLobby(currentLobby);
        ShowSubView(lobbyView);
        RefreshLobbyView();
        RequestPlayerRoster();
    }

    private void OnTableActionLobbyUpdatedResponse(ResponseObjectDto<LobbyDto> dto)
    {
        if (!dto.OkResult || dto.Object == null)
        {
            string err = FormatFriendlyError(dto, "Table action failed.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        currentLobby = dto.Object;
        InLobby.SetOfflineLobby(currentLobby);
        RefreshLobbyView();
    }

    private void OnTableStateUpdated(LobbyDto updatedTable)
    {
        if (updatedTable == null) return;
        currentLobby = updatedTable;
        InLobby.SetOfflineLobby(currentLobby);
        if (lobbyView != null && lobbyView.activeSelf)
        {
            RefreshLobbyView();
        }
        if (invitePlayersModal != null && invitePlayersModal.activeSelf)
        {
            RefreshInvitePlayersModalUI();
        }
    }

    private void OnStartTableMatchResponse(ResponseDto dto)
    {
        if (!dto.OkResult)
        {
            string err = FormatFriendlyError(dto, "Cannot start match yet.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnSendTableInviteResponse(ResponseDto dto)
    {
        if (!dto.OkResult)
        {
            string err = FormatFriendlyError(dto, "Could not send table invite.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnGetPlayerRosterResponse(ResponseObjectDto<PlayerRosterDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        ApplyRosterUpdate(dto.Object);
    }

    private void OnPlayerRosterUpdated(PlayerRosterDto roster)
    {
        if (roster == null) return;
        ApplyRosterUpdate(roster);
    }

    private void ApplyRosterUpdate(PlayerRosterDto roster)
    {
        latestRoster.Clear();
        if (roster.Players != null)
        {
            latestRoster.AddRange(roster.Players);
        }

        int onlineCount = latestRoster.Count(p => p.IsOnline);
        if (hubPlayersTabLabel != null)
        {
            hubPlayersTabLabel.text = $"Players ({onlineCount})";
        }

        RefreshPlayersRosterUI();
        if (invitePlayersModal != null && invitePlayersModal.activeSelf)
        {
            RefreshInvitePlayersModalUI();
        }
    }

    private void OnTableInviteReceived(TableInviteDto invite)
    {
        if (invite == null) return;
        pendingIncomingInvite = invite;
        if (incomingInviteModal != null && incomingInviteBodyLabel != null)
        {
            incomingInviteBodyLabel.text = $"<b>{invite.FromUsername}</b> invited you to join:\n\n<color=#F7C948><b>{invite.TableName}</b></color>\nCode: {invite.TableCode}";
            incomingInviteModal.transform.SetAsLastSibling();
            incomingInviteModal.SetActive(true);
            RoatanSoundFX.Instance?.PlayWin();
        }
    }

    private void OnJoinCodeResponse(ResponseDto dto)
    {
        if (!dto.OkResult)
        {
            string err = FormatFriendlyError(dto, "Invalid table code.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        }
    }

    private void OnPlayerJoinedLobby(PlayerDto player)
    {
        if (currentLobby == null) return;
        if (!currentLobby.Players.Any(p => p.Id == player.Id))
        {
            currentLobby.Players.Add(player);
        }
        RefreshLobbyView();
        if (invitePlayersModal != null && invitePlayersModal.activeSelf)
        {
            RefreshInvitePlayersModalUI();
        }
    }

    private void OnPlayerLeftLobby(PlayerDto player)
    {
        if (currentLobby == null) return;
        currentLobby.Players.RemoveAll(p => p.Id == player.Id);
        RefreshLobbyView();
        if (invitePlayersModal != null && invitePlayersModal.activeSelf)
        {
            RefreshInvitePlayersModalUI();
        }
    }

    private void OnLobbyReadyChanged(PlayerReadyDto dto)
    {
        if (currentLobby?.Seats != null)
        {
            foreach (LobbySeatDto s in currentLobby.Seats)
            {
                if (s.Player != null && s.Player.Id == dto.PlayerId)
                {
                    s.IsReady = dto.IsReady;
                    break;
                }
            }
        }

        if (subscribedClient?.User != null && dto.PlayerId == subscribedClient.User.Id)
        {
            localReady = dto.IsReady;
            if (localReady)
            {
                ClearReadyPromptBanner();
            }
            RefreshLobbyReadyButton();
        }
    }

    private void OnLobbyReadyPrompt(LobbyReadyPromptDto prompt)
    {
        if (prompt == null) return;
        long localUserId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        bool isLocalUnready = !localReady &&
            (prompt.UnreadyPlayerIds == null || prompt.UnreadyPlayerIds.Count == 0 || prompt.UnreadyPlayerIds.Contains(localUserId));

        if (isLocalUnready)
        {
            ActivateReadyPromptBanner("HIT READY TO START!\nThe table is waiting on you — tap READY now!", playAudio: true);
            SetFeedback("Hit Ready to Start! Your table is waiting on you.", RoatanVisualAssets.IslandGold);
        }
        else if (!string.IsNullOrWhiteSpace(prompt.Message))
        {
            SetFeedback(prompt.Message, RoatanVisualAssets.IslandGold);
        }
    }

    private void ActivateReadyPromptBanner(string message, bool playAudio)
    {
        bool wasActive = readyPromptPulseActive;
        readyPromptPulseActive = true;
        if (readyPromptBannerLabel != null)
        {
            readyPromptBannerLabel.text = string.IsNullOrWhiteSpace(message) ? "HIT READY TO START!" : message;
        }
        if (readyPromptBannerObj != null)
        {
            readyPromptBannerObj.SetActive(true);
            readyPromptBannerObj.transform.SetAsLastSibling();
        }
        if (playAudio && (!wasActive || Time.unscaledTime - lastReadyPromptSoundTime >= 1.5f))
        {
            lastReadyPromptSoundTime = Time.unscaledTime;
            RoatanSoundFX.Instance?.PlayEmoteCallout();
        }
    }

    private void ClearReadyPromptBanner()
    {
        readyPromptPulseActive = false;
        readyPromptPulsePhase = 0f;
        if (readyPromptBannerObj != null)
        {
            readyPromptBannerObj.SetActive(false);
        }
        if (readyBtnObj != null)
        {
            readyBtnObj.transform.localScale = Vector3.one;
        }
        RefreshLobbyReadyButton();
    }

    private void OnLobbyTimerUpdated(TimerDto dto)
    {
        if (lobbyTimerLabel != null)
        {
            if (dto.HasStarted)
            {
                lobbyTimerLabel.text = $"All players READY — match starting in {dto.Duration}s...";
                lobbyTimerLabel.color = new Color(0.45f, 0.95f, 0.65f);
            }
            else
            {
                RefreshLobbyView();
            }
        }
    }

    private void OnLobbyTimerExpired()
    {
        ClearReadyPromptBanner();
        ClearFeedback();
        if (onlineGameView != null && onlineGameView.activeSelf && !isSpectatingMatch && onlineHand.Count > 0)
        {
            return;
        }
        EnterOnlineMatchTable();
    }

    // ==================== ONLINE MATCH ON ROATAN TABLETOP ====================

    private void EnterOnlineMatchTable(bool isRoundTransition = false)
    {
        ClearFeedback();
        ClearReadyPromptBanner();
        CancelOnlineShuffle();
        ClearOnlineBoardVisuals();
        isSpectatingMatch = false;
        spectatingGameId = 0;
        liveSpectatorCount = 0;
        spectatingPlayers.Clear();
        RefreshOnlineSpectatorHUD();
        onlineHand.Clear();
        onlinePossibleMoves = null;
        onlineSelectedDomino = null;
        onlineActiveUserId = -1;
        onlineTurnTimerActive = false;
        onlineIsAutoPassTurn = false;
        onlineTurnTimeRemaining = 0f;
        onlineConsecutiveAutoPlays = 0;
        onlineIsBotControlled = false;
        onlineBotPacingRemaining = 0f;
        onlineTurnActionDispatched = false;
        onlineSlamArmed = false;
        onlineSyncRetryTimer = 1.2f;
        onlineWaitingForDealElapsed = 0f;
        onlineSyncInFlightElapsed = 0f;
        onlineSyncInFlight = false;
        latestMatchEloBreakdown = null;

        if (!isRoundTransition)
        {
            lastAppliedOnlineStateVersion = 0;
            lastShuffledOnlineMatchId = 0;
            lastShuffledOnlineHandNumber = 0;
            activeOnlineMatchId = currentLobby != null ? currentLobby.Id : 0;
            activeOnlineMatchTitle = currentLobby != null && !string.IsNullOrWhiteSpace(currentLobby.Name)
                ? currentLobby.Name
                : "Roatan Table";
            activeOnlineHandNumber = 1;
            activeOnlineMatchFormat = currentLobby?.MatchFormat ?? MatchFormat.SIX_LOV;
            activeOnlineTableStyle = currentLobby?.TableStyle ?? TableStyle.BLOCK;
            activeOnlineBoardTableStyle = currentLobby?.RoatanTableStyle ?? RoatanTableStyle.Horizontal;
            activeOnlineOneOnePlayoff = currentLobby?.OneOnePlayoff ?? false;
            activeOnlinePlayers.Clear();
            if (currentLobby?.Players != null)
            {
                activeOnlinePlayers.AddRange(currentLobby.Players);
            }
            activeOnlineIsTeam2v2 = activeOnlinePlayers.Count == 4 && activeOnlineMatchFormat != MatchFormat.CUT_THROAT;
            activeOnlineTeamScores.Clear();
            activeOnlinePlayerScores.Clear();
            activeOnlineTileCounts.Clear();
        }
        else if (string.IsNullOrWhiteSpace(activeOnlineMatchTitle) && currentLobby != null && !string.IsNullOrWhiteSpace(currentLobby.Name))
        {
            activeOnlineMatchTitle = currentLobby.Name;
        }

        if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
        if (onlineSlamBtn != null) onlineSlamBtn.gameObject.SetActive(false);
        if (onlineEndOverlay != null) onlineEndOverlay.SetActive(false);
        if (onlineEndEloBreakdownCard != null) onlineEndEloBreakdownCard.SetActive(false);
        RefreshOnlineTakeoverIndicators();

        for (int r = 0; r < 60; r++)
        {
            for (int c = 0; c < 60; c++)
            {
                onlineGridValue[r][c] = GameGridDto.EmptySpotValue;
            }
        }

        ChatManager.Instance?.SetActiveRoundChatLocked(true);
        ShowSubView(onlineGameView);
        int displayRound = isRoundTransition ? Math.Max(2, activeOnlineHandNumber + 1) : Math.Max(1, activeOnlineHandNumber);
        onlineMatchHeader.text = BuildOnlineRoundTransitionHeader(displayRound);
        onlineMatchStatus.text = "Waiting for server to deal dominoes...";
        subscribedClient?.AddToSendQueue(MessageFrameBuilder.ReadyInGameFrame());
    }

    private string BuildOnlineRoundTransitionHeader(int roundNumber)
    {
        string title = !string.IsNullOrWhiteSpace(activeOnlineMatchTitle)
            ? activeOnlineMatchTitle
            : (currentLobby != null && !string.IsNullOrWhiteSpace(currentLobby.Name) ? currentLobby.Name : "Roatan Table");
        int displayRound = Math.Max(1, roundNumber);
        int targetWins = activeOnlineMatchFormat == MatchFormat.TWO_BEST ? 2 : 6;
        string scoreSummary = BuildOnlineScoreSummaryText(targetWins);
        return string.IsNullOrWhiteSpace(scoreSummary)
            ? $"{title}  •  Rd {displayRound}"
            : $"{title}  •  Rd {displayRound}  •  {scoreSummary}";
    }

    private string BuildOnlineScoreSummaryText(int targetWins)
    {
        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        if (activeOnlineIsTeam2v2 && activeOnlineTeamScores.Count > 0)
        {
            int localTeam = ResolveOnlinePlayerTeamId(selfId);
            int t0 = activeOnlineTeamScores.TryGetValue(0, out int s0) ? s0 : 0;
            int t1 = activeOnlineTeamScores.TryGetValue(1, out int s1) ? s1 : 0;
            if (localTeam == 0)
            {
                return $"Us {t0}-{t1} Them";
            }
            if (localTeam == 1)
            {
                return $"Us {t1}-{t0} Them";
            }
            return $"Team A {t0}-{t1} Team B";
        }

        if (selfId > 0 && activeOnlinePlayerScores.TryGetValue(selfId, out int myScore))
        {
            return $"Wins {myScore}/{targetWins}";
        }

        if (activeOnlinePlayerScores.Count > 0)
        {
            int topScore = activeOnlinePlayerScores.Values.Max();
            return $"Lead {topScore}/{targetWins}";
        }

        return FormatLobbyRulesBadge(activeOnlineMatchFormat, activeOnlineTableStyle, activeOnlineOneOnePlayoff, boardTableStyle: activeOnlineBoardTableStyle);
    }

    private int ResolveOnlinePlayerTeamId(long playerId)
    {
        if (playerId <= 0) return -1;
        List<PlayerDto> roster = activeOnlinePlayers.Count > 0 ? activeOnlinePlayers : currentLobby?.Players;
        if (roster == null) return -1;
        for (int i = 0; i < roster.Count; i++)
        {
            if (roster[i] != null && roster[i].Id == playerId)
            {
                int seatIdx = roster[i].SeatIndex >= 0 ? roster[i].SeatIndex : i;
                return activeOnlineIsTeam2v2 ? (seatIdx % 2) : i;
            }
        }
        return -1;
    }

    private void Update()
    {
        // Enforce 15-second timeout after regaining app focus if browser/chooser sign-in did not complete
        if (!isSignedIn && oauthFocusRegainedRealtime >= 0f && IsOAuthFlowInProgress())
        {
            if ((Time.realtimeSinceStartup - oauthFocusRegainedRealtime) >= OAuthFocusReturnTimeoutSeconds)
            {
                FailPendingOAuthFlow("Sign-in canceled or timed out. Please try again.");
            }
        }

        // Pulse Ready button & prompt banner when local player is holding up a ready-to-launch table
        if (readyPromptPulseActive && lobbyView != null && lobbyView.activeSelf && !localReady)
        {
            readyPromptPulsePhase += Time.deltaTime * 5.2f;
            float wave = Mathf.Abs(Mathf.Sin(readyPromptPulsePhase));
            if (readyBtnObj != null)
            {
                float scale = 1.0f + 0.065f * wave;
                readyBtnObj.transform.localScale = new Vector3(scale, scale, 1f);
            }
            if (readyBtnImg != null)
            {
                readyBtnImg.color = Color.Lerp(RoatanVisualAssets.PalmGreen, RoatanVisualAssets.IslandGold, wave * 0.75f);
            }
            if (readyPromptBannerBg != null)
            {
                readyPromptBannerBg.color = Color.Lerp(new Color(0.76f, 0.34f, 0.12f, 0.96f), new Color(0.92f, 0.54f, 0.14f, 0.98f), wave);
            }
        }

        // Subtle pulse & gentle ring animation on unread Chat bell icon and sub-tab '!' badges
        if (hubView != null && hubView.activeSelf && (unreadTeamChatCount > 0 || GetTotalUnreadDmCount() > 0))
        {
            chatNotifPulsePhase += Time.deltaTime * 4.4f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(chatNotifPulsePhase);

            if (hubChatBellBadgeObj != null && hubChatBellBadgeObj.activeSelf)
            {
                float badgeScale = 1.0f + 0.10f * pulse;
                hubChatBellBadgeObj.transform.localScale = new Vector3(badgeScale, badgeScale, 1f);
                if (hubChatBellIconImg != null)
                {
                    float swingDeg = Mathf.Sin(chatNotifPulsePhase * 1.5f) * 10f;
                    hubChatBellIconImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, swingDeg);
                    hubChatBellIconImg.color = Color.Lerp(RoatanVisualAssets.NotificationGold, new Color(1f, 0.88f, 0.36f, 1f), pulse * 0.65f);
                }
                if (hubChatBellGlowImg != null)
                {
                    Color glow = Color.Lerp(RoatanVisualAssets.NotificationCoral, RoatanVisualAssets.NotificationGold, pulse * 0.45f);
                    glow.a = Mathf.Lerp(0.55f, 0.98f, pulse);
                    hubChatBellGlowImg.color = glow;
                }
            }

            if (hubChatViewObj != null && hubChatViewObj.activeSelf)
            {
                float subScale = 1.0f + 0.08f * pulse;
                if (chatTeamUnreadBadgeObj != null && chatTeamUnreadBadgeObj.activeSelf)
                {
                    chatTeamUnreadBadgeObj.transform.localScale = new Vector3(subScale, subScale, 1f);
                }
                if (chatDmUnreadBadgeObj != null && chatDmUnreadBadgeObj.activeSelf)
                {
                    chatDmUnreadBadgeObj.transform.localScale = new Vector3(subScale, subScale, 1f);
                }
            }
        }

        // Pulsing red broadcast icon on live matches in Tables tab
        if (hubView != null && hubView.activeSelf && activeHubTab == HubBrowserTab.Tables && liveBroadcastBadgeImgs.Count > 0)
        {
            liveBroadcastPulsePhase += Time.deltaTime * 4.5f;
            float lp = 0.5f + 0.5f * Mathf.Sin(liveBroadcastPulsePhase);
            Color pulseCol = Color.Lerp(new Color(0.84f, 0.18f, 0.20f, 1f), RoatanVisualAssets.NotificationCoral, lp);
            float pulseScale = 1f + 0.07f * lp;
            for (int i = 0; i < liveBroadcastBadgeImgs.Count; i++)
            {
                if (liveBroadcastBadgeImgs[i] != null)
                {
                    liveBroadcastBadgeImgs[i].color = pulseCol;
                    liveBroadcastBadgeImgs[i].transform.localScale = new Vector3(pulseScale, pulseScale, 1f);
                }
            }
        }

        // Live countdown on any "PLAY (Xs)" rejoin rows in the Tables hub — flips to "Watch Live" when 60s expires
        if (hubView != null && hubView.activeSelf && liveRejoinRowTrackers.Count > 0)
        {
            bool anyExpired = false;
            for (int i = 0; i < liveRejoinRowTrackers.Count; i++)
            {
                LiveRejoinRowTracker tracker = liveRejoinRowTrackers[i];
                if (tracker == null || tracker.SwitchedToSpectate) continue;

                tracker.RemainingSeconds -= Time.deltaTime;
                int sec = Mathf.Max(0, Mathf.CeilToInt(tracker.RemainingSeconds));
                if (sec > 0)
                {
                    if (tracker.ActionButtonLabel != null)
                    {
                        tracker.ActionButtonLabel.text = $"PLAY ({sec}s)";
                    }
                    if (tracker.TitleLabel != null)
                    {
                        tracker.TitleLabel.text = $"{tracker.MatchName}  <color=#4BE38D>[REJOIN • {sec}s]</color> ({tracker.NumberOfPlayer}/{tracker.MaxNumberOfPlayer})";
                    }
                }
                else
                {
                    tracker.SwitchedToSpectate = true;
                    anyExpired = true;
                    int matchId = tracker.MatchId;
                    string matchName = tracker.MatchName;
                    if (tracker.ActionButtonLabel != null) tracker.ActionButtonLabel.text = "Watch Live";
                    if (tracker.ActionButtonImg != null) tracker.ActionButtonImg.color = RoatanVisualAssets.BrightLagoon;
                    if (tracker.TitleLabel != null)
                    {
                        tracker.TitleLabel.text = $"{matchName}  <color=#FF6B6B>[LIVE • {tracker.SpectatorCount}]</color> ({tracker.NumberOfPlayer}/{tracker.MaxNumberOfPlayer})";
                    }
                    if (tracker.ActionButton != null)
                    {
                        tracker.ActionButton.onClick.RemoveAllListeners();
                        tracker.ActionButton.onClick.AddListener(() =>
                        {
                            RoatanSoundFX.Instance?.PlayTap();
                            if (!CheckOnlineFeatureOrShowPremium(
                                    RoatanRemoteConfigManager.FeatureSpectateLive,
                                    "Spectate Live Matches",
                                    "Live Match Spectating requires Roatán Domino Premium."))
                            {
                                return;
                            }
                            if (!EnsureConnectedForRequest()) return;
                            subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinAsSpectatorFrame(new JoinSpectatorDto { GameId = matchId }));
                            SetFeedback($"Joining {matchName} as spectator...", RoatanVisualAssets.IslandGold);
                        });
                    }
                }
            }

            if (anyExpired && EnsureConnectedForRequest())
            {
                RequestLobbiesList();
            }
        }

        // Live countdown inside the "Match in Progress — Rejoin?" modal
        if (rejoinModalActive && rejoinModal != null && rejoinModal.activeSelf)
        {
            rejoinModalRemainingSeconds -= Time.deltaTime;
            int sec = Mathf.Max(0, Mathf.CeilToInt(rejoinModalRemainingSeconds));
            if (rejoinModalTimerLabel != null)
            {
                rejoinModalTimerLabel.text = sec > 0
                    ? $"Time remaining to rejoin: {sec}s"
                    : "Rejoin window expired — seat forfeited.";
                rejoinModalTimerLabel.color = sec <= 10 ? RoatanVisualAssets.SunsetCoral : RoatanVisualAssets.IslandGold;
            }
            if (rejoinModalRemainingSeconds <= 0f)
            {
                rejoinModalActive = false;
                if (rejoinConfirmBtn != null) rejoinConfirmBtn.interactable = false;
                RoatanMatchSessionStore.ClearSession();
                pendingSavedSession = null;
                if (hubView != null && hubView.activeSelf && EnsureConnectedForRequest())
                {
                    RequestLobbiesList();
                }
            }
        }

        if (onlineGameView == null || !onlineGameView.activeSelf) return;

        if (onlineSyncInFlight)
        {
            onlineSyncInFlightElapsed += Time.deltaTime;
            if (onlineSyncInFlightElapsed >= OnlineSyncInFlightTimeoutSeconds)
            {
                onlineSyncInFlight = false;
                onlineSyncInFlightElapsed = 0f;
            }
        }

        // Auto-recover from any missed deal frame:
        // - Safety timeout after 4s on "Waiting for server to deal dominoes..." forcibly requests a fresh SyncMatchState snapshot.
        // - Periodic lightweight retry recovers quickly if an opening packet was dropped.
        if (!isSpectatingMatch && !onlineShufflePlaying && onlineHand.Count == 0 &&
            (onlineEndOverlay == null || !onlineEndOverlay.activeSelf))
        {
            onlineWaitingForDealElapsed += Time.deltaTime;
            if (onlineWaitingForDealElapsed >= OnlineDealSafetyTimeoutSeconds)
            {
                onlineWaitingForDealElapsed = 0f;
                onlineSyncRetryTimer = 1.5f;
                RequestSyncMatchState(force: true);
            }
            else
            {
                onlineSyncRetryTimer -= Time.deltaTime;
                if (onlineSyncRetryTimer <= 0f)
                {
                    onlineSyncRetryTimer = 1.5f;
                    RequestSyncMatchState();
                }
            }
        }
        else
        {
            onlineWaitingForDealElapsed = 0f;
        }

        if (onlineShufflePlaying) return;
        if (subscribedClient?.User == null || onlineActiveUserId != subscribedClient.User.Id) return;
        if (onlineTurnActionDispatched) return;

        if (onlineIsBotControlled)
        {
            if (onlineBotPacingRemaining > 0f)
            {
                onlineBotPacingRemaining -= Time.deltaTime;
                if (onlineBotPacingRemaining <= 0f)
                {
                    ExecuteOnlineAutoTurn(incrementStrike: false);
                }
            }
            return;
        }

        if (onlineAwaitingPoserChoice)
        {
            if (onlineChoosePoserWaitRemaining > 0f &&
                (onlineTableTalkUI == null || !onlineTableTalkUI.IsChoosePoserActive))
            {
                onlineChoosePoserWaitRemaining = Mathf.Max(0f, onlineChoosePoserWaitRemaining - Time.deltaTime);
                if (onlineMatchStatus != null && !string.IsNullOrEmpty(onlineChoosePoserWaitingName))
                {
                    int waitSecs = Mathf.Max(0, Mathf.CeilToInt(onlineChoosePoserWaitRemaining));
                    onlineMatchStatus.text = $"Waiting for {onlineChoosePoserWaitingName} to choose who poses ({waitSecs}s)...";
                }
            }
            return;
        }

        if (!onlineTurnTimerActive) return;

        onlineTurnTimeRemaining -= Time.deltaTime;
        int displaySec = Mathf.Max(0, Mathf.CeilToInt(onlineTurnTimeRemaining));
        UpdateOnlineTimerUI(displaySec);

        if (onlineTurnTimeRemaining <= 0f)
        {
            onlineTurnTimerActive = false;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);

            if (onlineIsAutoPassTurn)
            {
                // 5-second Auto-Pass: MUST NOT increment AFK auto-play counter
                ExecuteOnlineAutoPassNoPenalty();
            }
            else
            {
                // 10-second Turn Timeout: auto-play / auto-draw and increment AFK strike counter (+1)
                ExecuteOnlineAutoTurn(incrementStrike: true);
            }
        }
    }

    private void OnOnlineHandDistributed(HandDto dto)
    {
        ClearFeedback();
        onlineWaitingForDealElapsed = 0f;
        onlineSyncInFlight = false;
        onlineSyncInFlightElapsed = 0f;
        if (onlineEndOverlay != null) onlineEndOverlay.SetActive(false);
        isSpectatingMatch = false;
        spectatingGameId = 0;
        liveSpectatorCount = 0;
        spectatingPlayers.Clear();
        RefreshOnlineSpectatorHUD();

        int resolvedMatchId = dto?.MatchId ?? (activeOnlineMatchId > 0 ? activeOnlineMatchId : (currentLobby != null ? currentLobby.Id : 0));
        if (dto != null)
        {
            activeOnlineBoardTableStyle = dto.RoatanTableStyle;
        }

        // Persist active match session in PlayerPrefs so player can rejoin after disconnect/crash
        if (dto != null && !string.IsNullOrWhiteSpace(dto.ReconnectToken) && subscribedClient?.User != null)
        {
            int matchId = dto.MatchId ?? (currentLobby != null ? currentLobby.Id : 0);
            int lobbyId = dto.LobbyId ?? (currentLobby != null ? currentLobby.Id : matchId);
            string host = Networking.Instance != null ? Networking.Instance.CurrentHost : GetDefaultHost();
            int port = Networking.Instance != null ? Networking.Instance.CurrentPort : 5000;
            string serverUrl = Networking.Instance != null ? Networking.Instance.CurrentServerUrl : GetSavedServerUrl();
            RoatanMatchSessionStore.SaveSession(matchId, lobbyId, subscribedClient.User.Id, dto.ReconnectToken, host, port, 1800, serverUrl);
        }

        int resolvedHandNumber = dto != null && dto.HandNumber > 0
            ? dto.HandNumber
            : ((lastShuffledOnlineMatchId == resolvedMatchId && lastShuffledOnlineHandNumber > 0)
                ? lastShuffledOnlineHandNumber + 1
                : 1);

        // If a pre-deal shuffle is already running for this match & hand (e.g., triggered by an earlier initial SyncMatchStatePush),
        // do not cancel/restart the shuffle animation or interrupt the shuffle sound.
        if (onlineShufflePlaying &&
            resolvedMatchId > 0 &&
            resolvedMatchId == lastShuffledOnlineMatchId &&
            resolvedHandNumber == lastShuffledOnlineHandNumber)
        {
            activeOnlineMatchId = resolvedMatchId;
            return;
        }

        CancelOnlineShuffle();
        ClearOnlineBoardVisuals();
        onlineHand.Clear();
        onlinePossibleMoves = null;
        onlineSelectedDomino = null;
        onlineActiveUserId = -1;
        onlineTurnTimerActive = false;
        onlineIsAutoPassTurn = false;
        onlineTurnActionDispatched = false;
        onlineSlamArmed = false;
        ResetOnlineChoosePoserState();
        if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
        if (onlineDrawBtn != null) onlineDrawBtn.gameObject.SetActive(false);
        if (onlineSlamBtn != null) onlineSlamBtn.gameObject.SetActive(false);
        if (onlineBotIndicatorObj != null) onlineBotIndicatorObj.SetActive(false);
        if (onlineResumeControlBtn != null) onlineResumeControlBtn.gameObject.SetActive(false);

        if (dto?.MatchId.HasValue == true)
        {
            activeOnlineMatchId = dto.MatchId.Value;
        }
        TrackIncomingStateVersion(dto?.StateVersion ?? 0);

        List<DominoDto> dealtHand = new List<DominoDto>();
        if (dto?.Dominoes != null)
        {
            dealtHand.AddRange(dto.Dominoes);
        }

        if (currentLobby != null)
        {
            activeOnlineRoomTurnTimerSeconds = MatchTimingConfig.NormalizeOnlineTurnTimer(currentLobby.TurnTimerSeconds, MatchTimingConfig.DefaultServerTurnTimerSeconds);
            activeOnlineRoomAutoSkipSeconds = MatchTimingConfig.NormalizeAutoSkipSeconds(currentLobby.AutoSkipSeconds, MatchTimingConfig.DefaultAutoSkipSeconds);
            activeOnlineRoomBotSpeedMode = MatchTimingConfig.DefaultOnlineBotSpeedMode;
        }
        activeOnlineHandNumber = resolvedHandNumber;
        if (onlineMatchHeader != null)
        {
            onlineMatchHeader.text = BuildOnlineRoundTransitionHeader(activeOnlineHandNumber);
        }
        onlineTableTalkUI?.HideAllOverlays();

        StartOnlinePreDealShuffle(
            resolvedMatchId,
            resolvedHandNumber,
            dealtHand,
            dto?.DealPresentationRemainingMs ?? 0,
            dto?.PresentationDelayMs ?? 0);
    }

    private static void ResolveOnlinePresentationDurations(
        int dealPresentationRemainingMs,
        int presentationDelayMs,
        out float shuffleDurationSeconds,
        out float dealDurationSeconds)
    {
        float targetTotal = OnlineTotalPresentationDurationSeconds;
        if (dealPresentationRemainingMs > 0)
        {
            // Leave a ~0.2s cushion so the client reveals hands right before the server's presentation window elapses
            float remainingSec = (dealPresentationRemainingMs / 1000f) - 0.20f;
            if (remainingSec < OnlineTotalPresentationDurationSeconds)
            {
                targetTotal = Mathf.Clamp(remainingSec, OnlineMinScaledPresentationSeconds, OnlineTotalPresentationDurationSeconds);
            }
        }
        else if (presentationDelayMs > 0)
        {
            targetTotal = OnlineMinScaledPresentationSeconds;
        }

        float scale = targetTotal / OnlineTotalPresentationDurationSeconds;
        shuffleDurationSeconds = Mathf.Max(0.54f, OnlineShuffleStageDurationSeconds * scale);
        dealDurationSeconds = Mathf.Max(0.36f, OnlineDealStageDurationSeconds * scale);
    }

    private void StartOnlinePreDealShuffle(
        int matchId,
        int handNumber,
        List<DominoDto> dealtHand,
        int dealPresentationRemainingMs = 0,
        int presentationDelayMs = 0)
    {
        lastShuffledOnlineMatchId = matchId;
        lastShuffledOnlineHandNumber = handNumber;

        ResolveOnlinePresentationDurations(
            dealPresentationRemainingMs,
            presentationDelayMs,
            out float shuffleDur,
            out float dealDur);

        if (onlineTilesLayer != null && onlineGameView != null && onlineGameView.activeInHierarchy)
        {
            onlineShufflePlaying = true;
            onlineShuffleRoutine = StartCoroutine(PlayOnlinePreDealShuffleCoroutine(dealtHand, shuffleDur, dealDur));
            return;
        }

        // Fallback if board layer isn't active in hierarchy yet: reveal immediately with sound cue
        onlineShufflePlaying = false;
        onlineShuffleRoutine = null;
        SetOnlineDealPhasePill(null);
        RoatanSoundFX.Instance?.PlayShuffleAndMix();
        RevealOnlineHandAndFlushPendingEvents(dealtHand);
    }

    private IEnumerator PlayOnlinePreDealShuffleCoroutine(
        List<DominoDto> dealtHand,
        float shuffleStageDurationSeconds,
        float dealStageDurationSeconds)
    {
        // Stage 1 — Shuffle & Mix (~1.8s): clear board, show crisp status pill, play wash audio, animate 28-tile wash
        ClearOnlineBoardVisuals();
        SetOnlineDealPhasePill("Shuffling tiles...");
        RoatanSoundFX.Instance?.PlayShuffleAndMix();

        int playerCount = currentLobby != null && currentLobby.Players != null && currentLobby.Players.Count >= 2
            ? currentLobby.Players.Count
            : 4;

        Action onStage2Started = () =>
        {
            SetOnlineDealPhasePill("Dealing hands...");
            RoatanSoundFX.Instance?.StopShuffleAndMix();
            RoatanSoundFX.Instance?.PlayDeal();
        };

        Action onDealTick = () =>
        {
            RoatanSoundFX.Instance?.PlayDeal();
        };

        if (onlineBoardView != null)
        {
            yield return StartCoroutine(onlineBoardView.PlayTwoStageShuffleAndDealCoroutine(
                shuffleStageDurationSeconds,
                dealStageDurationSeconds,
                playerCount,
                msg => SetOnlineDealPhasePill(msg),
                onStage2Started,
                onDealTick));
        }
        else
        {
            yield return StartCoroutine(RoatanBoardView.PlayTwoStageShuffleAndDealOnLayerCoroutine(
                onlineTilesLayer,
                shuffleStageDurationSeconds,
                dealStageDurationSeconds,
                playerCount,
                onlineShuffleTiles,
                msg => SetOnlineDealPhasePill(msg),
                onStage2Started,
                onDealTick));
        }

        RoatanSoundFX.Instance?.StopShuffleAndMix();
        SetOnlineDealPhasePill(null);

        onlineShufflePlaying = false;
        onlineShuffleRoutine = null;

        // Reveal local player's hand & apply all buffered WebSocket packets in strict chronological order
        RevealOnlineHandAndFlushPendingEvents(dealtHand);
    }

    private void RevealOnlineHandAndFlushPendingEvents(List<DominoDto> dealtHand)
    {
        List<BufferedOnlinePacket> chronologicalPackets = new List<BufferedOnlinePacket>(bufferedOnlinePacketsDuringShuffle.Count);
        while (bufferedOnlinePacketsDuringShuffle.Count > 0)
        {
            chronologicalPackets.Add(bufferedOnlinePacketsDuringShuffle.Dequeue());
        }

        onlineHand.Clear();
        if (dealtHand != null)
        {
            onlineHand.AddRange(dealtHand);
        }

        bool playedOpeningTileSfx = false;
        int movesCountBeforeFlush = renderedOnlineMoveKeys.Count;

        isFlushingBufferedOnlinePackets = true;
        try
        {
            for (int i = 0; i < chronologicalPackets.Count; i++)
            {
                BufferedOnlinePacket pkt = chronologicalPackets[i];
                switch (pkt.Kind)
                {
                    case BufferedOnlinePacketKind.PlayerPlays:
                        if (pkt.Play != null)
                        {
                            int beforePlay = renderedOnlineMoveKeys.Count;
                            OnOnlinePlayerPlays(pkt.Play);
                            if (renderedOnlineMoveKeys.Count > beforePlay)
                            {
                                playedOpeningTileSfx = true;
                            }
                        }
                        break;

                    case BufferedOnlinePacketKind.ChangePlayerTurn:
                        if (pkt.Turn != null)
                        {
                            OnOnlineTurnChanged(pkt.Turn);
                        }
                        break;

                    case BufferedOnlinePacketKind.PossibleMoves:
                        if (pkt.Moves != null)
                        {
                            OnOnlinePossibleMoves(pkt.Moves);
                        }
                        break;

                    case BufferedOnlinePacketKind.NumberOfDominoPerPlayer:
                        if (pkt.Counts != null)
                        {
                            OnOnlineCountsUpdated(pkt.Counts);
                        }
                        break;

                    case BufferedOnlinePacketKind.SyncMatchStatePush:
                        if (pkt.Snapshot != null)
                        {
                            int beforeSnap = renderedOnlineMoveKeys.Count;
                            ApplyGameStateSnapshot(pkt.Snapshot, isRejoin: false);
                            if (!playedOpeningTileSfx && renderedOnlineMoveKeys.Count > beforeSnap)
                            {
                                playedOpeningTileSfx = true;
                                bool lastMoveSlammed = pkt.Snapshot.BoardMoves != null &&
                                                       pkt.Snapshot.BoardMoves.Count > 0 &&
                                                       pkt.Snapshot.BoardMoves[pkt.Snapshot.BoardMoves.Count - 1].IsSlam;
                                if (lastMoveSlammed)
                                {
                                    TriggerOnlineSlamFeedback(highImpact: false);
                                }
                                else
                                {
                                    RoatanSoundFX.Instance?.PlayTilePlace();
                                }
                            }
                        }
                        break;
                }
            }
        }
        finally
        {
            isFlushingBufferedOnlinePackets = false;
        }

        // Perform a single clean hand reveal & layout pass after chronological replay completes
        RebuildOnlineHandUI();

        if (!playedOpeningTileSfx && renderedOnlineMoveKeys.Count > movesCountBeforeFlush)
        {
            RoatanSoundFX.Instance?.PlayTilePlace();
        }

        if (chronologicalPackets.Count == 0 && onlineActiveUserId < 0 && onlineMatchStatus != null)
        {
            onlineMatchStatus.text = "Waiting for opening pose...";
        }
    }

    private void OnOnlinePlayerPlaysResponse(ResponseDto dto)
    {
        if (dto == null || dto.OkResult) return;

        onlineTurnActionDispatched = false;
        onlineSlamArmed = false;
        RefreshOnlineSlamButtonUI();
        ClearOnlineSlots();
        string err = FormatFriendlyError(dto, "That domino cannot be placed there.");
        SetFeedback(err, RoatanVisualAssets.SunsetCoral);
        RequestSyncMatchState();
    }

    private void RequestSyncMatchState(bool force = false)
    {
        if (subscribedClient == null || subscribedClient.User == null) return;
        if (Networking.Instance == null || !Networking.Instance.IsConnected || Networking.Instance.IsOfflineMode) return;
        if (onlineSyncInFlight && !force) return;

        onlineSyncInFlight = true;
        onlineSyncInFlightElapsed = 0f;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.SyncMatchStateRequestFrame(new RejoinSessionRequestDto
        {
            MatchId = activeOnlineMatchId,
            LobbyId = currentLobby != null ? currentLobby.Id : 0,
            PlayerId = subscribedClient.User.Id
        }));
    }

    private void TrackIncomingStateVersion(long incomingVersion)
    {
        if (incomingVersion <= 0) return;

        if (lastAppliedOnlineStateVersion > 0 && incomingVersion > lastAppliedOnlineStateVersion + 1)
        {
            lastAppliedOnlineStateVersion = incomingVersion;
            RequestSyncMatchState();
            return;
        }

        if (incomingVersion > lastAppliedOnlineStateVersion)
        {
            lastAppliedOnlineStateVersion = incomingVersion;
        }
    }

    private void OnSyncMatchStateResponse(ResponseObjectDto<RejoinMatchSnapshotDto> dto)
    {
        onlineSyncInFlight = false;
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        ApplyGameStateSnapshot(dto.Object, isRejoin: false);
    }

    private void OnSyncMatchStatePush(RejoinMatchSnapshotDto snap)
    {
        onlineSyncInFlight = false;
        if (snap == null) return;
        ApplyGameStateSnapshot(snap, isRejoin: false);
    }

    private void OnOnlinePlayerPlays(PlayerPlayDto dto)
    {
        if (dto == null) return;
        if (onlineShufflePlaying)
        {
            bufferedOnlinePacketsDuringShuffle.Enqueue(new BufferedOnlinePacket(dto));
            return;
        }

        ClearFeedback();
        TrackIncomingStateVersion(dto.StateVersion);

        if (dto.PlayActionType == PlayActionType.PlaceDomino && dto.Moves != null)
        {
            bool isLocalActor = subscribedClient?.User != null && dto.IdUserPlayed == subscribedClient.User.Id;
            if (isLocalActor)
            {
                DominoDto found = onlineHand.FirstOrDefault(d =>
                    (d.Side1 == dto.Moves.Domino.Side1 && d.Side2 == dto.Moves.Domino.Side2) ||
                    (d.Side1 == dto.Moves.Domino.Side2 && d.Side2 == dto.Moves.Domino.Side1));
                if (found != null) onlineHand.Remove(found);
            }

            bool isSlam = dto.IsSlam || dto.Moves.IsSlam;
            bool highImpact = isSlam && isLocalActor && onlineHand.Count == 0;

            onlinePossibleMoves = null;
            onlineSelectedDomino = null;
            onlineSlamArmed = false;
            RefreshOnlineSlamButtonUI();
            ClearOnlineSlots();
            onlineBoardView?.SetOpenEndTargetMoves(null, allowAutoFit: false);
            bool spawned = SpawnOnlineBoardMove(dto.Moves, animate: true, recenterOnPlace: true, isSlam: isSlam);
            if (spawned)
            {
                if (isSlam)
                {
                    TriggerOnlineSlamFeedback(highImpact);
                }
                else
                {
                    RoatanSoundFX.Instance?.PlayTilePlace();
                }
            }
            RebuildOnlineHandUI();
        }
        else if (dto.PlayActionType == PlayActionType.Draw)
        {
            if (subscribedClient?.User != null && dto.IdUserPlayed == subscribedClient.User.Id && dto.Moves?.Domino != null)
            {
                onlineHand.Add(dto.Moves.Domino);
                RoatanSoundFX.Instance?.PlayDraw();
                RebuildOnlineHandUI();
            }
        }
    }

    private void OnOnlineTurnChanged(PlayerTurnDto dto)
    {
        if (dto == null) return;
        if (onlineShufflePlaying)
        {
            bufferedOnlinePacketsDuringShuffle.Enqueue(new BufferedOnlinePacket(dto));
            return;
        }

        ClearFeedback();
        TrackIncomingStateVersion(dto?.StateVersion ?? 0);
        ResetOnlineChoosePoserState();

        onlineActiveUserId = dto.IdUserPlaying;
        onlineTurnActionDispatched = false;
        onlineSlamArmed = false;
        bool isMyTurn = subscribedClient?.User != null && dto.IdUserPlaying == subscribedClient.User.Id;

        if (isMyTurn)
        {
            if (dto.ConsecutiveAutoPlays.HasValue)
            {
                onlineConsecutiveAutoPlays = dto.ConsecutiveAutoPlays.Value;
            }
            if (dto.IsBotControlled.HasValue)
            {
                onlineIsBotControlled = dto.IsBotControlled.Value;
            }

            onlineIsAutoPassTurn = dto.IsAutoPassTurn == true;
            RefreshOnlineTakeoverIndicators();

            if (onlineIsBotControlled)
            {
                onlineTurnTimerActive = false;
                onlineBotPacingRemaining = RoatanGameSettings.GetBotThinkDelaySeconds(
                    activeOnlineRoomBotSpeedMode,
                    onlinePossibleMoves?.Moves?.Count ?? 1);
                if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
                onlineDrawBtn.gameObject.SetActive(false);
                onlineMatchStatus.text = "Bot Auto-Playing your turn... Tap any tile or Resume Control.";
            }
            else
            {
                RoatanGameSettings.TriggerHapticFeedback(heavy: false);
                int roomTurnSec = dto.Timer != null && dto.Timer.Duration > 0
                    ? dto.Timer.Duration
                    : activeOnlineRoomTurnTimerSeconds;
                int roomSkipSec = activeOnlineRoomAutoSkipSeconds;
                onlineTurnTimeRemaining = onlineIsAutoPassTurn
                    ? (roomSkipSec <= 0 ? 0.25f : roomSkipSec)
                    : roomTurnSec;
                onlineTurnTimerActive = true;
                if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(!(onlineIsAutoPassTurn && roomSkipSec <= 0));
                UpdateOnlineTimerUI(Mathf.CeilToInt(onlineTurnTimeRemaining));

                onlineDrawBtn.gameObject.SetActive(true);
                onlineDrawBtn.GetComponent<Image>().color = onlineIsAutoPassTurn
                    ? RoatanVisualAssets.SunsetCoral
                    : RoatanVisualAssets.IslandGold;
                onlineMatchStatus.text = onlineIsAutoPassTurn
                    ? (roomSkipSec <= 0
                        ? "No valid move — Instant Auto-Pass (no penalty)"
                        : $"No valid move — tap Pass or wait {roomSkipSec}s for Auto-Pass (no penalty)")
                    : (renderedOnlineMoveKeys.Count == 0
                        ? "You're posing! Tap any domino to open the round."
                        : "Your turn! Tap a glowing domino to place.");
            }
        }
        else
        {
            onlineTurnTimerActive = false;
            onlineIsAutoPassTurn = false;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
            onlineDrawBtn.gameObject.SetActive(false);

            string playerName = (isSpectatingMatch ? spectatingPlayers : currentLobby?.Players)?
                .FirstOrDefault(p => p.Id == dto.IdUserPlaying)?.Name ?? $"Player {dto.IdUserPlaying}";
            string botSuffix = dto.IsBotControlled == true ? " [Bot Auto-Playing]" : "";
            onlineMatchStatus.text = isSpectatingMatch
                ? $"SPECTATING  •  {playerName}{botSuffix}'s turn..."
                : $"{playerName}{botSuffix}'s turn...";
        }

        RefreshOnlineSlamButtonUI();
    }

    private void OnOnlinePossibleMoves(PossibleMovesDto dto)
    {
        if (onlineShufflePlaying)
        {
            bufferedOnlinePacketsDuringShuffle.Enqueue(new BufferedOnlinePacket(dto));
            return;
        }

        onlinePossibleMoves = dto;
        onlineBoardView?.SetOpenEndTargetMoves(dto?.Moves, allowAutoFit: true);

        bool isMyTurn = subscribedClient?.User != null && onlineActiveUserId == subscribedClient.User.Id;
        if (isMyTurn && !onlineIsBotControlled)
        {
            bool hasMoves = dto != null && dto.Moves != null && dto.Moves.Count > 0;
            bool isBlockMode = currentLobby != null && currentLobby.TableStyle == TableStyle.BLOCK;
            if (!hasMoves && isBlockMode && !onlineIsAutoPassTurn)
            {
                onlineIsAutoPassTurn = true;
                onlineTurnTimeRemaining = activeOnlineRoomAutoSkipSeconds <= 0 ? 0.25f : activeOnlineRoomAutoSkipSeconds;
                onlineDrawBtn.gameObject.SetActive(true);
                onlineDrawBtn.GetComponent<Image>().color = RoatanVisualAssets.SunsetCoral;
                UpdateOnlineTimerUI(Mathf.CeilToInt(onlineTurnTimeRemaining));
            }
            else if (hasMoves)
            {
                onlineIsAutoPassTurn = false;
                onlineDrawBtn.gameObject.SetActive(false);
            }
        }

        RefreshOnlineSlamButtonUI();
        RebuildOnlineHandUI();
    }

    private void UpdateOnlineTimerUI(int displaySec)
    {
        if (onlineIsAutoPassTurn)
        {
            if (onlineDrawBtnLabel != null) onlineDrawBtnLabel.text = $"Pass ({displaySec}s)";
            if (onlineTimerLabel != null) onlineTimerLabel.text = $"{displaySec}s";
            if (onlineTimerBadgeBg != null) onlineTimerBadgeBg.color = RoatanVisualAssets.SunsetCoral;
            if (onlineTimerBadgeOutline != null) onlineTimerBadgeOutline.color = new Color(1f, 0.80f, 0.74f, 0.90f);
        }
        else
        {
            if (onlineDrawBtnLabel != null) onlineDrawBtnLabel.text = "Draw / Pass";
            if (onlineTimerLabel != null) onlineTimerLabel.text = $"{displaySec}s";
            bool isCritical = displaySec <= 2;
            bool isUrgent = displaySec <= 4;
            if (onlineTimerBadgeBg != null)
            {
                onlineTimerBadgeBg.color = isCritical
                    ? RoatanVisualAssets.SunsetCoral
                    : (isUrgent ? RoatanVisualAssets.AmberHighlight : new Color(0.08f, 0.34f, 0.38f, 0.96f));
            }
            if (onlineTimerBadgeOutline != null)
            {
                onlineTimerBadgeOutline.color = isCritical
                    ? new Color(1f, 0.80f, 0.74f, 0.90f)
                    : (isUrgent ? new Color(1f, 0.90f, 0.45f, 0.90f) : new Color(0.42f, 0.82f, 0.86f, 0.55f));
            }
        }
    }

    private void ExecuteOnlineAutoPassNoPenalty()
    {
        if (subscribedClient?.User == null || onlineTurnActionDispatched) return;
        onlineTurnActionDispatched = true;
        onlineDrawBtn.gameObject.SetActive(false);
        RoatanSoundFX.Instance?.PlayPass();
        onlineMatchStatus.text = "Auto-passed (0s) — no AFK strike";
        subscribedClient.AddToSendQueue(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = subscribedClient.User.Id,
            PlayActionType = PlayActionType.Pass
        }));
    }

    private void ExecuteOnlineAutoTurn(bool incrementStrike)
    {
        if (subscribedClient?.User == null || onlineTurnActionDispatched) return;
        onlineTurnActionDispatched = true;
        onlineDrawBtn.gameObject.SetActive(false);

        if (incrementStrike)
        {
            onlineConsecutiveAutoPlays++;
            if (onlineConsecutiveAutoPlays >= RoatanMatchEngine.BotTakeoverStrikeLimit)
            {
                onlineIsBotControlled = true;
            }
            RefreshOnlineTakeoverIndicators();
        }

        if (onlinePossibleMoves != null && onlinePossibleMoves.Moves != null && onlinePossibleMoves.Moves.Count > 0)
        {
            MoveDto chosen = onlinePossibleMoves.Moves
                .OrderByDescending(m => m.Domino.Side1 == m.Domino.Side2 ? 1 : 0)
                .ThenByDescending(m => m.Domino.Side1 + m.Domino.Side2)
                .First();

            onlineMatchStatus.text = onlineIsBotControlled
                ? $"Bot Auto-Playing [{chosen.Domino.Side1}|{chosen.Domino.Side2}] — Tap any tile or Resume Control"
                : $"Time's up! Auto-played [{chosen.Domino.Side1}|{chosen.Domino.Side2}] (AFK {onlineConsecutiveAutoPlays}/3)";

            subscribedClient.AddToSendQueue(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
            {
                IdUserPlayed = subscribedClient.User.Id,
                Moves = chosen,
                PlayActionType = PlayActionType.PlaceDomino
            }));
        }
        else
        {
            PlayActionType fallbackAction = onlineIsAutoPassTurn ? PlayActionType.Pass : PlayActionType.Draw;
            onlineMatchStatus.text = onlineIsBotControlled
                ? "Bot Auto-Playing... Tap any tile or Resume Control."
                : $"Time's up! Auto-{(fallbackAction == PlayActionType.Pass ? "passed" : "drew")} (AFK {onlineConsecutiveAutoPlays}/3)";

            subscribedClient.AddToSendQueue(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
            {
                IdUserPlayed = subscribedClient.User.Id,
                PlayActionType = fallbackAction
            }));
        }
    }

    private void ReclaimOnlineManualControl()
    {
        if (!onlineIsBotControlled) return;
        onlineIsBotControlled = false;
        onlineConsecutiveAutoPlays = 0;
        onlineBotPacingRemaining = 0f;
        RoatanSoundFX.Instance?.PlayTap();
        RefreshOnlineTakeoverIndicators();

        bool isMyTurn = subscribedClient?.User != null && onlineActiveUserId == subscribedClient.User.Id && !onlineTurnActionDispatched;
        if (isMyTurn)
        {
            onlineTurnTimeRemaining = onlineIsAutoPassTurn
                ? (activeOnlineRoomAutoSkipSeconds <= 0 ? 0.25f : activeOnlineRoomAutoSkipSeconds)
                : activeOnlineRoomTurnTimerSeconds;
            onlineTurnTimerActive = true;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(true);
            UpdateOnlineTimerUI(Mathf.CeilToInt(onlineTurnTimeRemaining));
            bool hasMoves = onlinePossibleMoves != null && onlinePossibleMoves.Moves != null && onlinePossibleMoves.Moves.Count > 0;
            onlineDrawBtn.gameObject.SetActive(!hasMoves);
        }

        onlineMatchStatus.text = "Control resumed! You're back in full manual control.";
        RefreshOnlineSlamButtonUI();
        RebuildOnlineHandUI();
    }

    private void RefreshOnlineTakeoverIndicators()
    {
        if (onlineBotIndicatorObj != null)
        {
            onlineBotIndicatorObj.SetActive(onlineIsBotControlled);
        }
        if (onlineResumeControlBtn != null)
        {
            onlineResumeControlBtn.gameObject.SetActive(onlineIsBotControlled);
        }
    }

    private void OnOnlineCountsUpdated(NumberOfDominoPerPlayerDto dto)
    {
        if (onlineShufflePlaying)
        {
            bufferedOnlinePacketsDuringShuffle.Enqueue(new BufferedOnlinePacket(dto));
            return;
        }

        List<PlayerDto> roster = isSpectatingMatch
            ? spectatingPlayers
            : (activeOnlinePlayers.Count > 0 ? activeOnlinePlayers : currentLobby?.Players);
        if (dto?.NumberOfDomino == null || roster == null) return;

        foreach (KeyValuePair<long, int> kv in dto.NumberOfDomino)
        {
            activeOnlineTileCounts[kv.Key] = kv.Value;
        }

        List<string> parts = new List<string>();
        foreach (PlayerDto p in roster)
        {
            if (dto.NumberOfDomino.TryGetValue(p.Id, out int count))
            {
                string tileWord = count == 1 ? "tile" : "tiles";
                parts.Add($"<color=#F7C948>{p.Name}:</color> {count} {tileWord}");
            }
        }
        onlineMatchHeader.text = isSpectatingMatch
            ? $"<color=#FF6B6B>[LIVE]</color> {spectatingMatchTitle}  •  {string.Join("  •  ", parts)}"
            : $"Rd {Math.Max(1, activeOnlineHandNumber)}  •  {string.Join("  •  ", parts)}";
    }

    private void OnOnlineEndGame(EndGameDto dto)
    {
        CancelOnlineShuffle();
        CloseOnlineMatchMenu();
        ResetOnlineChoosePoserState();
        onlineTurnTimerActive = false;
        onlineIsBotControlled = false;
        onlineSlamArmed = false;
        if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
        if (onlineSlamBtn != null) onlineSlamBtn.gameObject.SetActive(false);
        RefreshOnlineTakeoverIndicators();
        ChatManager.Instance?.SetActiveRoundChatLocked(false);

        bool breakTriggered = dto != null && dto.BreakTriggered == true;
        bool matchOver = dto == null || dto.MatchOver != false;
        bool isKeyWin = dto != null && dto.IsKeyWin == true;
        bool isDraw = dto != null && dto.IsDraw == true;
        int ptsAwarded = dto != null && dto.PointsAwarded.HasValue ? dto.PointsAwarded.Value : (isKeyWin ? 2 : 1);
        bool isSixLov = (currentLobby != null && currentLobby.MatchFormat == MatchFormat.SIX_LOV) ||
                        activeOnlineMatchFormat == MatchFormat.SIX_LOV;

        if (dto != null)
        {
            if (dto.HandNumber.HasValue && dto.HandNumber.Value > 0)
            {
                activeOnlineHandNumber = dto.HandNumber.Value;
            }
            if (dto.IsTeam2v2.HasValue)
            {
                activeOnlineIsTeam2v2 = dto.IsTeam2v2.Value;
            }
            if (dto.TeamScores != null)
            {
                activeOnlineTeamScores.Clear();
                foreach (KeyValuePair<int, int> kv in dto.TeamScores)
                {
                    activeOnlineTeamScores[kv.Key] = kv.Value;
                }
            }
            if (dto.PlayerScores != null)
            {
                activeOnlinePlayerScores.Clear();
                foreach (KeyValuePair<long, int> kv in dto.PlayerScores)
                {
                    activeOnlinePlayerScores[kv.Key] = kv.Value;
                }
            }
        }

        // Clear saved session ONLY when match officially ends (MATCH_OVER)
        if (matchOver && !breakTriggered)
        {
            RoatanMatchSessionStore.ClearSession();
            pendingSavedSession = null;
        }

        if (onlineGameView == null || !onlineGameView.activeSelf)
        {
            return;
        }

        if (breakTriggered)
        {
            RoatanSoundFX.Instance?.PlayBreakSting();
        }
        else if (isKeyWin)
        {
            RoatanSoundFX.Instance?.PlayKeySting();
        }
        else
        {
            RoatanSoundFX.Instance?.PlayWin();
        }

        List<PlayerDto> seatRoster = activeOnlinePlayers.Count > 0 ? activeOnlinePlayers : currentLobby?.Players;
        long winningPlayerId = dto?.WinnerPlayerId ?? (dto?.Rankings != null && dto.Rankings.Count > 0 ? dto.Rankings[0].Id : -1);
        string winnerName = isDraw ? "Round Draw — Scores Unchanged" : "Match Complete";
        if (!isDraw && winningPlayerId > 0)
        {
            string resolvedWinner = dto?.Rankings?.FirstOrDefault(r => r.Id == winningPlayerId)?.Name
                ?? seatRoster?.FirstOrDefault(p => p.Id == winningPlayerId)?.Name;
            if (!string.IsNullOrWhiteSpace(resolvedWinner))
            {
                winnerName = $"Winner: {resolvedWinner}!";
            }
        }
        onlineMatchStatus.text = breakTriggered
            ? "GAME BRUK! (BREAK)"
            : (isKeyWin
                ? (matchOver && isSixLov ? "SIX-LOV BY KEY! (CAPICÚ!)" : $"KEY! / CAPICÚ! (+{ptsAwarded} WINS) — {winnerName}")
                : winnerName);
        onlineDrawBtn.gameObject.SetActive(false);

        if (onlineEndOverlay != null)
        {
            if (!string.IsNullOrWhiteSpace(dto?.ForfeitReason))
            {
                onlineEndTitleLabel.text = "FORFEIT VICTORY";
                onlineEndBodyLabel.text = $"{winnerName}\n{dto.ForfeitReason}";
            }
            else if (breakTriggered)
            {
                onlineEndTitleLabel.text = "GAME BRUK! (BREAK)";
                onlineEndBodyLabel.text = $"{winnerName}\nScores reset to 0 — [6|6] poses next on Rematch.";
            }
            else if (isKeyWin && matchOver && isSixLov)
            {
                onlineEndTitleLabel.text = "SIX-LOV BY KEY! (CAPICÚ!)";
                onlineEndBodyLabel.text = $"{winnerName}\nWon by KEY / CAPICÚ (+{ptsAwarded}) — 6–0 Clean Sweep!";
            }
            else if (isKeyWin)
            {
                onlineEndTitleLabel.text = "KEY! / CAPICÚ! (+2 WINS)";
                onlineEndBodyLabel.text = $"{winnerName}\nWon by KEY / CAPICÚ (+{ptsAwarded})";
            }
            else if (isDraw)
            {
                onlineEndTitleLabel.text = $"HAND {Math.Max(1, activeOnlineHandNumber)} — DRAW";
                onlineEndBodyLabel.text = "Blocked tie — same poser opens next round.";
            }
            else
            {
                onlineEndTitleLabel.text = matchOver ? "MATCH COMPLETE" : "HAND COMPLETE";
                onlineEndBodyLabel.text = winnerName;
            }

            PopulateOnlineEndScoreboard(dto, matchOver, breakTriggered, isDraw, winningPlayerId);

            bool showRematchLayout = breakTriggered || matchOver;
            onlineEndPrimaryBtn.onClick.RemoveAllListeners();
            if (isSpectatingMatch)
            {
                onlineEndPrimaryBtnLabel.text = "Leave Spectating";
                onlineEndPrimaryBtn.onClick.AddListener(() =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    onlineEndOverlay.SetActive(false);
                    LeaveSpectatingMatch();
                });
                onlineEndNewMatchBtn.gameObject.SetActive(false);
            }
            else if (showRematchLayout)
            {
                onlineEndPrimaryBtnLabel.text = "Rematch";
                onlineEndPrimaryBtn.onClick.AddListener(() =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    onlineEndOverlay.SetActive(false);
                    if (currentLobby != null && subscribedClient != null)
                    {
                        ShowSubView(lobbyView);
                        RefreshLobbyView();
                    }
                    else
                    {
                        ShowSubView(hubView);
                        RequestLobbiesList();
                    }
                });
                onlineEndNewMatchBtn.gameObject.SetActive(true);
            }
            else
            {
                onlineEndPrimaryBtnLabel.text = "Next Round";
                onlineEndPrimaryBtn.onClick.AddListener(() =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    onlineEndOverlay.SetActive(false);
                    EnterOnlineMatchTable(isRoundTransition: true);
                });
                onlineEndNewMatchBtn.gameObject.SetActive(false);
            }

            onlineEndOverlay.transform.SetAsLastSibling();
            onlineEndOverlay.SetActive(true);
            if (onlineEndCardRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(onlineEndCardRect);
            }
        }

        if (dto?.EloBreakdown != null)
        {
            OnMatchEloBreakdown(dto.EloBreakdown);
        }
        else if (latestMatchEloBreakdown != null)
        {
            RefreshOnlineEndEloBreakdownUI(latestMatchEloBreakdown);
        }
        else if (onlineEndEloBreakdownCard != null)
        {
            onlineEndEloBreakdownCard.SetActive(false);
            if (onlineEndCardRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(onlineEndCardRect);
            }
        }
    }

    private sealed class OnlineEndScoreRowData
    {
        public long PlayerId;
        public string Name;
        public int TeamId;
        public int RemainingTiles;
        public int RemainingPips;
        public bool HasPipInfo;
        public int MatchScore;
        public int Rank;
    }

    private void PopulateOnlineEndScoreboard(
        EndGameDto dto,
        bool matchOver,
        bool breakTriggered,
        bool isDraw,
        long winningPlayerId)
    {
        if (onlineEndScoreboardContainer == null) return;

        foreach (GameObject oldRow in spawnedOnlineEndRows)
        {
            if (oldRow != null) Destroy(oldRow);
        }
        spawnedOnlineEndRows.Clear();

        List<PlayerDto> seatRoster = activeOnlinePlayers.Count > 0
            ? activeOnlinePlayers
            : (isSpectatingMatch ? spectatingPlayers : currentLobby?.Players);

        int targetWins = dto?.TargetWins ?? (activeOnlineMatchFormat == MatchFormat.TWO_BEST ? 2 : 6);
        bool isTeam2v2 = dto?.IsTeam2v2 ?? activeOnlineIsTeam2v2;
        int winningTeamId = dto?.WinningTeamId ?? -1;
        long localUserId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;

        List<OnlineEndScoreRowData> rows = new List<OnlineEndScoreRowData>();
        Dictionary<long, PlayerRankingsDto> rankById = new Dictionary<long, PlayerRankingsDto>();
        if (dto?.Rankings != null)
        {
            foreach (PlayerRankingsDto r in dto.Rankings)
            {
                if (r != null) rankById[r.Id] = r;
            }
        }

        if (seatRoster != null && seatRoster.Count > 0)
        {
            for (int i = 0; i < seatRoster.Count; i++)
            {
                PlayerDto p = seatRoster[i];
                if (p == null) continue;
                rankById.TryGetValue(p.Id, out PlayerRankingsDto rk);
                int seatIdx = p.SeatIndex >= 0 ? p.SeatIndex : i;
                int resolvedTeam = rk?.TeamId ?? (isTeam2v2 ? (seatIdx % 2) : i);
                int remTiles = rk?.RemainingTiles ?? (activeOnlineTileCounts.TryGetValue(p.Id, out int tc) ? tc : 0);
                int remPips = rk?.RemainingPips ?? 0;
                int score = rk?.MatchScore
                    ?? (dto?.PlayerScores != null && dto.PlayerScores.TryGetValue(p.Id, out int ps) ? ps
                        : (activeOnlinePlayerScores.TryGetValue(p.Id, out int cachedPs) ? cachedPs : 0));
                rows.Add(new OnlineEndScoreRowData
                {
                    PlayerId = p.Id,
                    Name = !string.IsNullOrWhiteSpace(rk?.Name) ? rk.Name : (!string.IsNullOrWhiteSpace(p.Name) ? p.Name : $"Player {p.Id}"),
                    TeamId = resolvedTeam,
                    RemainingTiles = remTiles,
                    RemainingPips = remPips,
                    HasPipInfo = rk?.RemainingPips.HasValue == true,
                    MatchScore = score,
                    Rank = rk?.Rank ?? (i + 1)
                });
            }
        }
        else if (dto?.Rankings != null)
        {
            for (int i = 0; i < dto.Rankings.Count; i++)
            {
                PlayerRankingsDto rk = dto.Rankings[i];
                if (rk == null) continue;
                rows.Add(new OnlineEndScoreRowData
                {
                    PlayerId = rk.Id,
                    Name = !string.IsNullOrWhiteSpace(rk.Name) ? rk.Name : $"Player {rk.Id}",
                    TeamId = rk.TeamId ?? (isTeam2v2 ? (i % 2) : i),
                    RemainingTiles = rk.RemainingTiles ?? 0,
                    RemainingPips = rk.RemainingPips ?? 0,
                    HasPipInfo = rk.RemainingPips.HasValue,
                    MatchScore = rk.MatchScore ?? 0,
                    Rank = rk.Rank > 0 ? rk.Rank : (i + 1)
                });
            }
        }

        if (!isDraw && winningTeamId < 0 && winningPlayerId > 0)
        {
            OnlineEndScoreRowData winRow = rows.FirstOrDefault(r => r.PlayerId == winningPlayerId);
            if (winRow != null) winningTeamId = winRow.TeamId;
        }

        if (onlineEndScoreboardHeading != null)
        {
            int roundNum = Math.Max(1, activeOnlineHandNumber);
            onlineEndScoreboardHeading.text = isTeam2v2
                ? $"ROUND {roundNum} SCOREBOARD  •  TEAMS (2v2)"
                : $"ROUND {roundNum} SCOREBOARD";
        }

        string winBadgeText = matchOver ? "WINNER" : "ROUND WON";

        if (isTeam2v2 && rows.Count >= 2)
        {
            int localTeam = rows.FirstOrDefault(r => r.PlayerId == localUserId)?.TeamId ?? -1;
            List<int> teamOrder = rows.Select(r => r.TeamId).Distinct().OrderBy(t => (!isDraw && t == winningTeamId) ? 0 : 1).ThenBy(t => t).ToList();

            foreach (int teamId in teamOrder)
            {
                List<OnlineEndScoreRowData> teamMembers = rows.Where(r => r.TeamId == teamId).OrderBy(r => r.Rank).ToList();
                bool isWinningTeam = !isDraw && !breakTriggered && teamId == winningTeamId;
                int teamScore = dto?.TeamScores != null && dto.TeamScores.TryGetValue(teamId, out int ts)
                    ? ts
                    : (activeOnlineTeamScores.TryGetValue(teamId, out int cts) ? cts : (teamMembers.FirstOrDefault()?.MatchScore ?? 0));

                string teamLabel = localTeam >= 0
                    ? (teamId == localTeam ? "YOUR TEAM" : "OPPONENTS")
                    : $"TEAM {(teamId == 0 ? "A" : "B")}";

                spawnedOnlineEndRows.Add(CreateOnlineEndTeamCard(
                    onlineEndScoreboardContainer,
                    teamLabel,
                    teamMembers,
                    teamScore,
                    targetWins,
                    isWinningTeam,
                    winBadgeText,
                    winningPlayerId,
                    localUserId));
            }
        }
        else
        {
            List<OnlineEndScoreRowData> ordered = rows
                .OrderBy(r => (!isDraw && r.PlayerId == winningPlayerId) ? 0 : 1)
                .ThenBy(r => r.Rank)
                .ThenBy(r => r.RemainingPips)
                .ToList();

            foreach (OnlineEndScoreRowData entry in ordered)
            {
                bool isWinner = !isDraw && !breakTriggered && entry.PlayerId == winningPlayerId;
                spawnedOnlineEndRows.Add(CreateOnlineEndPlayerRow(
                    onlineEndScoreboardContainer,
                    entry,
                    targetWins,
                    isWinner,
                    winBadgeText,
                    entry.PlayerId == localUserId));
            }
        }
    }

    private GameObject CreateOnlineEndTeamCard(
        Transform parent,
        string teamLabel,
        List<OnlineEndScoreRowData> members,
        int teamScore,
        int targetWins,
        bool isWinningTeam,
        string winBadgeText,
        long winningPlayerId,
        long localUserId)
    {
        float cardHeight = 52f + members.Count * 48f + 16f;
        Color cardBg = isWinningTeam
            ? new Color(0.24f, 0.20f, 0.08f, 0.97f)
            : new Color(0.055f, 0.165f, 0.245f, 0.96f);

        GameObject card = CreateCard(parent, $"TeamScoreCard_{teamLabel}", cardBg, Vector2.zero, new Vector2(784f, cardHeight));
        card.GetComponent<Image>().raycastTarget = false;
        LayoutElement le = card.AddComponent<LayoutElement>();
        le.preferredHeight = cardHeight;
        le.minHeight = cardHeight;

        Image outline = CreateOutline(card.transform, isWinningTeam ? WinnerGoldColor : new Color(0.24f, 0.46f, 0.56f, 0.50f));
        outline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        VerticalLayoutGroup vlg = card.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(20, 20, 12, 12);
        vlg.spacing = 6f;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // Team Header Row
        GameObject hdrRow = new GameObject("TeamHeaderRow");
        hdrRow.transform.SetParent(card.transform, false);
        hdrRow.AddComponent<RectTransform>().sizeDelta = new Vector2(744f, 38f);
        hdrRow.AddComponent<LayoutElement>().preferredHeight = 38f;

        TMP_Text teamTitle = CreateText(
            hdrRow.transform,
            "TeamTitle",
            teamLabel,
            22,
            FontStyles.Bold,
            isWinningTeam ? WinnerGoldColor : new Color(0.76f, 0.90f, 0.96f),
            Vector2.zero,
            Vector2.zero);
        RectTransform ttRect = teamTitle.GetComponent<RectTransform>();
        ttRect.anchorMin = new Vector2(0f, 0f);
        ttRect.anchorMax = new Vector2(0.45f, 1f);
        ttRect.offsetMin = Vector2.zero;
        ttRect.offsetMax = Vector2.zero;
        teamTitle.alignment = TextAlignmentOptions.MidlineLeft;
        teamTitle.raycastTarget = false;

        if (isWinningTeam)
        {
            GameObject badgeObj = CreateCard(hdrRow.transform, "WinBadge", WinnerGoldColor, Vector2.zero, new Vector2(158f, 32f));
            badgeObj.GetComponent<Image>().raycastTarget = false;
            RectTransform bRect = badgeObj.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0.56f, 0.5f);
            bRect.anchorMax = new Vector2(0.56f, 0.5f);
            bRect.pivot = new Vector2(0.5f, 0.5f);
            bRect.anchoredPosition = Vector2.zero;
            TMP_Text bTxt = CreateText(badgeObj.transform, "BadgeTxt", winBadgeText, 17, FontStyles.Bold, new Color(0.06f, 0.09f, 0.13f, 1f), Vector2.zero, new Vector2(148f, 28f));
            bTxt.enableWordWrapping = false;
            bTxt.raycastTarget = false;
        }

        TMP_Text scoreTxt = CreateText(
            hdrRow.transform,
            "TeamScore",
            $"Wins: {teamScore}/{targetWins}",
            22,
            FontStyles.Bold,
            isWinningTeam ? WinnerGoldColor : Color.white,
            Vector2.zero,
            Vector2.zero);
        RectTransform scRect = scoreTxt.GetComponent<RectTransform>();
        scRect.anchorMin = new Vector2(0.70f, 0f);
        scRect.anchorMax = new Vector2(1f, 1f);
        scRect.offsetMin = Vector2.zero;
        scRect.offsetMax = Vector2.zero;
        scoreTxt.alignment = TextAlignmentOptions.MidlineRight;
        scoreTxt.enableWordWrapping = false;
        scoreTxt.raycastTarget = false;

        // Member Rows
        foreach (OnlineEndScoreRowData m in members)
        {
            GameObject mRow = new GameObject($"Member_{m.PlayerId}");
            mRow.transform.SetParent(card.transform, false);
            mRow.AddComponent<RectTransform>().sizeDelta = new Vector2(744f, 42f);
            mRow.AddComponent<LayoutElement>().preferredHeight = 42f;

            string youTag = m.PlayerId == localUserId ? " (You)" : string.Empty;
            string starPrefix = (isWinningTeam && m.PlayerId == winningPlayerId) ? "★ " : "• ";
            TMP_Text nameLbl = CreateText(
                mRow.transform,
                "Name",
                $"{starPrefix}{m.Name}{youTag}",
                23,
                FontStyles.Bold,
                isWinningTeam ? Color.white : new Color(0.90f, 0.95f, 0.98f),
                Vector2.zero,
                Vector2.zero);
            RectTransform nRect = nameLbl.GetComponent<RectTransform>();
            nRect.anchorMin = new Vector2(0f, 0f);
            nRect.anchorMax = new Vector2(0.56f, 1f);
            nRect.offsetMin = new Vector2(6f, 0f);
            nRect.offsetMax = Vector2.zero;
            nameLbl.alignment = TextAlignmentOptions.MidlineLeft;
            nameLbl.enableWordWrapping = false;
            nameLbl.enableAutoSizing = true;
            nameLbl.fontSizeMin = 17;
            nameLbl.fontSizeMax = 23;
            nameLbl.raycastTarget = false;

            string tileWord = m.RemainingTiles == 1 ? "tile" : "tiles";
            string handDetail = m.RemainingTiles == 0
                ? "Domino! • 0 pips"
                : (m.HasPipInfo ? $"{m.RemainingTiles} {tileWord} • {m.RemainingPips} pips" : $"{m.RemainingTiles} {tileWord}");

            TMP_Text detailLbl = CreateText(
                mRow.transform,
                "Detail",
                handDetail,
                20,
                FontStyles.Normal,
                isWinningTeam ? new Color(0.98f, 0.92f, 0.68f) : new Color(0.75f, 0.88f, 0.94f),
                Vector2.zero,
                Vector2.zero);
            RectTransform dRect = detailLbl.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0.56f, 0f);
            dRect.anchorMax = new Vector2(1f, 1f);
            dRect.offsetMin = Vector2.zero;
            dRect.offsetMax = Vector2.zero;
            detailLbl.alignment = TextAlignmentOptions.MidlineRight;
            detailLbl.enableWordWrapping = false;
            detailLbl.enableAutoSizing = true;
            detailLbl.fontSizeMin = 16;
            detailLbl.fontSizeMax = 20;
            detailLbl.raycastTarget = false;
        }

        return card;
    }

    private GameObject CreateOnlineEndPlayerRow(
        Transform parent,
        OnlineEndScoreRowData entry,
        int targetWins,
        bool isWinner,
        string winBadgeText,
        bool isLocalPlayer)
    {
        Color rowBg = isWinner
            ? new Color(0.24f, 0.20f, 0.08f, 0.97f)
            : new Color(0.055f, 0.165f, 0.245f, 0.96f);

        GameObject rowObj = CreateCard(parent, $"ScoreRow_{entry.PlayerId}", rowBg, Vector2.zero, new Vector2(784f, 82f));
        rowObj.GetComponent<Image>().raycastTarget = false;
        LayoutElement rowLe = rowObj.AddComponent<LayoutElement>();
        rowLe.preferredHeight = 82f;
        rowLe.minHeight = 82f;

        Image rowOutline = CreateOutline(rowObj.transform, isWinner ? WinnerGoldColor : new Color(0.24f, 0.46f, 0.56f, 0.50f));
        rowOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        GameObject iconObj = new GameObject("RowIcon");
        iconObj.transform.SetParent(rowObj.transform, false);
        RectTransform iconRect = iconObj.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0f, 0.5f);
        iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.pivot = new Vector2(0.5f, 0.5f);
        iconRect.anchoredPosition = new Vector2(36f, 0f);
        iconRect.sizeDelta = isWinner ? new Vector2(32f, 32f) : new Vector2(26f, 26f);
        Image iconImg = iconObj.AddComponent<Image>();
        iconImg.sprite = isWinner ? RoatanVisualAssets.IconTrophySprite : RoatanVisualAssets.IconUserSprite;
        iconImg.preserveAspect = true;
        iconImg.color = isWinner ? WinnerGoldColor : new Color(0.56f, 0.72f, 0.78f, 0.82f);
        iconImg.raycastTarget = false;

        string youSuffix = isLocalPlayer ? " (You)" : string.Empty;
        TMP_Text nameLbl = CreateText(
            rowObj.transform,
            "PlayerName",
            $"{entry.Name}{youSuffix}",
            25,
            FontStyles.Bold,
            isWinner ? WinnerGoldColor : Color.white,
            Vector2.zero,
            Vector2.zero);
        RectTransform nameRect = nameLbl.GetComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.5f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        nameRect.offsetMin = new Vector2(68f, 0f);
        nameRect.offsetMax = new Vector2(isWinner ? -342f : -196f, -6f);
        nameLbl.alignment = TextAlignmentOptions.MidlineLeft;
        nameLbl.enableWordWrapping = false;
        nameLbl.enableAutoSizing = true;
        nameLbl.fontSizeMin = 18;
        nameLbl.fontSizeMax = 25;
        nameLbl.raycastTarget = false;

        string tileWord = entry.RemainingTiles == 1 ? "tile" : "tiles";
        string detailText = entry.RemainingTiles == 0
            ? "Domino!  •  0 pips"
            : (entry.HasPipInfo ? $"{entry.RemainingTiles} {tileWord}  •  {entry.RemainingPips} pips" : $"{entry.RemainingTiles} {tileWord}");

        TMP_Text detailLbl = CreateText(
            rowObj.transform,
            "HandDetail",
            detailText,
            20,
            FontStyles.Normal,
            isWinner ? new Color(0.98f, 0.92f, 0.68f) : new Color(0.76f, 0.89f, 0.94f),
            Vector2.zero,
            Vector2.zero);
        RectTransform detailRect = detailLbl.GetComponent<RectTransform>();
        detailRect.anchorMin = new Vector2(0f, 0f);
        detailRect.anchorMax = new Vector2(1f, 0.5f);
        detailRect.offsetMin = new Vector2(68f, 6f);
        detailRect.offsetMax = new Vector2(-196f, 0f);
        detailLbl.alignment = TextAlignmentOptions.MidlineLeft;
        detailLbl.enableWordWrapping = false;
        detailLbl.enableAutoSizing = true;
        detailLbl.fontSizeMin = 16;
        detailLbl.fontSizeMax = 20;
        detailLbl.raycastTarget = false;

        if (isWinner)
        {
            GameObject winPill = CreateCard(rowObj.transform, "WinnerBadge", WinnerGoldColor, Vector2.zero, new Vector2(142f, 34f));
            winPill.GetComponent<Image>().raycastTarget = false;
            RectTransform wpRect = winPill.GetComponent<RectTransform>();
            wpRect.anchorMin = new Vector2(1f, 0.5f);
            wpRect.anchorMax = new Vector2(1f, 0.5f);
            wpRect.pivot = new Vector2(1f, 0.5f);
            wpRect.anchoredPosition = new Vector2(-194f, 12f);
            TMP_Text wpTxt = CreateText(winPill.transform, "WinBadgeTxt", winBadgeText, 16, FontStyles.Bold, new Color(0.06f, 0.09f, 0.13f, 1f), Vector2.zero, new Vector2(134f, 28f));
            wpTxt.enableWordWrapping = false;
            wpTxt.raycastTarget = false;
        }

        GameObject winsBadge = CreateCard(
            rowObj.transform,
            "WinsBadge",
            isWinner ? new Color(0.16f, 0.14f, 0.06f, 1f) : RoatanVisualAssets.DeepNavyField,
            Vector2.zero,
            new Vector2(170f, 48f));
        winsBadge.GetComponent<Image>().raycastTarget = false;
        RectTransform wbRect = winsBadge.GetComponent<RectTransform>();
        wbRect.anchorMin = new Vector2(1f, 0.5f);
        wbRect.anchorMax = new Vector2(1f, 0.5f);
        wbRect.pivot = new Vector2(1f, 0.5f);
        wbRect.anchoredPosition = new Vector2(-14f, 0f);
        CreateOutline(winsBadge.transform, isWinner ? WinnerGoldColor : new Color(0.28f, 0.48f, 0.58f, 0.58f));

        TMP_Text winsLbl = CreateText(
            winsBadge.transform,
            "WinsText",
            $"Wins: {entry.MatchScore}/{targetWins}",
            22,
            FontStyles.Bold,
            isWinner ? WinnerGoldColor : Color.white,
            Vector2.zero,
            new Vector2(156f, 40f));
        winsLbl.enableWordWrapping = false;
        winsLbl.raycastTarget = false;

        return rowObj;
    }

    private void OnMatchEloBreakdown(MatchEloBreakdownDto breakdown)
    {
        if (breakdown == null) return;
        latestMatchEloBreakdown = breakdown;

        if (subscribedClient?.User != null && breakdown.Players != null)
        {
            PlayerEloBreakdownDto local = breakdown.Players.FirstOrDefault(p => p.PlayerId == subscribedClient.User.Id);
            if (local != null && local.IsRankedApplied)
            {
                subscribedClient.User.Elo = local.NewElo;
                RefreshHubProfileHeader();
            }
        }

        RefreshOnlineEndEloBreakdownUI(breakdown);
        if (EnsureConnectedForRequest())
        {
            RequestLeaderboard();
            RequestTeamLeaderboard();
            RequestMyTeam();
        }
    }

    private void RefreshOnlineEndEloBreakdownUI(MatchEloBreakdownDto breakdown)
    {
        if (onlineEndEloBreakdownCard == null || onlineEndEloBreakdownTitle == null || onlineEndEloBreakdownBody == null)
        {
            return;
        }

        long localUserId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        PlayerEloBreakdownDto local = breakdown?.Players?.FirstOrDefault(p => p.PlayerId == localUserId)
            ?? breakdown?.Players?.FirstOrDefault();

        if (local == null)
        {
            onlineEndEloBreakdownCard.SetActive(false);
            if (onlineEndCardRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(onlineEndCardRect);
            return;
        }

        string tierHex = string.IsNullOrWhiteSpace(local.TierColorHex)
            ? local.NewTier.GetBadgeColorHex()
            : local.TierColorHex;
        string tierName = string.IsNullOrWhiteSpace(local.TierName)
            ? local.NewTier.GetDisplayName()
            : local.TierName;

        string teamLine = FormatTeamBreakdownLine(breakdown?.TeamBreakdown);

        if (!local.IsRankedApplied)
        {
            if (IsCurrentUserGuest())
            {
                onlineEndEloBreakdownTitle.text = "<color=#F7C948>[GUEST]</color>  •  Unranked Casual Match";
                onlineEndEloBreakdownBody.text = GuestIncognitoPromptMessage;
            }
            else
            {
                onlineEndEloBreakdownTitle.text = $"<color={tierHex}>[{tierName}]</color>  •  {local.NewElo} Elo (Unranked)";
                onlineEndEloBreakdownBody.text = string.IsNullOrEmpty(teamLine)
                    ? "Online matches with 2+ real registered players update Elo ratings."
                    : $"Online matches with 2+ real registered players update Elo ratings.\n{teamLine}";
            }
            onlineEndEloBreakdownCard.SetActive(true);
            if (onlineEndCardRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(onlineEndCardRect);
            return;
        }

        string deltaColor = local.Delta > 0 ? "#4BE38D" : (local.Delta < 0 ? "#F26D5B" : "#B8D8E0");
        string signedDelta = local.Delta >= 0 ? $"+{local.Delta}" : local.Delta.ToString();
        string promoTag = local.NewTier > local.PreviousTier ? "  <color=#F7C948>▲ RANK UP!</color>" : string.Empty;

        onlineEndEloBreakdownTitle.text = $"<color={tierHex}>[{tierName}]</color>  •  {local.PreviousElo} → <b>{local.NewElo}</b>  (<color={deltaColor}><b>{signedDelta}</b></color>){promoTag}";

        string speedStr = local.AverageTurnSeconds > 0.01 ? $"{local.AverageTurnSeconds:0.0}s" : "—";
        string bonusPart = local.SpecialWinBonus > 0 ? $"  |  Bonus +{local.SpecialWinBonus}" : string.Empty;
        string perfSign = local.PerformanceModifier >= 0 ? $"+{local.PerformanceModifier}" : local.PerformanceModifier.ToString();
        string baseSign = local.BaseEloDelta >= 0 ? $"+{local.BaseEloDelta}" : local.BaseEloDelta.ToString();

        string bodyText =
            $"Result: <b>{local.ResultLabel}</b>  •  Assists: <b>{local.WinAssists}</b>  •  Accuracy: <b>{local.AccuracyPercent:0.#}%</b>  •  Avg Speed: <b>{speedStr}</b>\n" +
            $"<size=17><color=#9FC5D0>Base {baseSign}{bonusPart}  |  Performance {perfSign}</color></size>";
        if (!string.IsNullOrEmpty(teamLine))
        {
            bodyText += $"\n{teamLine}";
        }

        onlineEndEloBreakdownBody.text = bodyText;
        onlineEndEloBreakdownCard.SetActive(true);
        if (onlineEndCardRect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(onlineEndCardRect);
        }
    }

    private static string FormatTeamBreakdownLine(TeamEloBreakdownDto teamBreakdown)
    {
        if (teamBreakdown?.TeamA == null || teamBreakdown.TeamB == null) return string.Empty;
        TeamEloChangeDto a = teamBreakdown.TeamA;
        TeamEloChangeDto b = teamBreakdown.TeamB;
        string aDelta = a.Delta >= 0 ? $"+{a.Delta}" : a.Delta.ToString();
        string bDelta = b.Delta >= 0 ? $"+{b.Delta}" : b.Delta.ToString();
        string aColor = a.Delta >= 0 ? "#4BE38D" : "#F26D5B";
        string bColor = b.Delta >= 0 ? "#4BE38D" : "#F26D5B";
        return $"<size=17><color=#F7C948>Crew Elo:</color> [{a.TeamTag}] {a.NewElo} (<color={aColor}>{aDelta}</color>)  vs  [{b.TeamTag}] {b.NewElo} (<color={bColor}>{bDelta}</color>)</size>";
    }

    private void OnOnlineLeaveGameResponse(ResponseDto dto)
    {
        // Keep saved rejoin session intact if leaving an in-progress match so the 60s PLAY rejoin window works;
        // session is cleared on MATCH_OVER, explicit Abandon/Forfeit, or grace expiry.
        ChatManager.Instance?.SetActiveRoundChatLocked(false);
        ShowSubView(hubView);
        RequestLobbiesList();
    }

    // ==================== REJOIN HANDSHAKE & SNAPSHOT SYNC ====================

    private void OnCheckActiveMatchResponse(ResponseObjectDto<ActiveMatchCheckResponseDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null || !dto.Object.HasActiveMatch || dto.Object.RemainingGraceSeconds <= 0)
        {
            RoatanMatchSessionStore.ClearSession();
            pendingSavedSession = null;
            rejoinModalActive = false;
            if (rejoinModal != null) rejoinModal.SetActive(false);
            return;
        }

        ActiveMatchCheckResponseDto info = dto.Object;
        rejoinModalRemainingSeconds = info.RemainingGraceSeconds;
        rejoinModalActive = true;

        if (pendingSavedSession == null || pendingSavedSession.MatchId != info.MatchId)
        {
            pendingSavedSession = new RoatanMatchSessionStore.ActiveMatchSessionData
            {
                MatchId = info.MatchId,
                LobbyId = info.LobbyId > 0 ? info.LobbyId : info.MatchId,
                PlayerId = info.PlayerId > 0 ? info.PlayerId : (subscribedClient?.User?.Id ?? 0),
                ReconnectToken = pendingSavedSession != null && pendingSavedSession.MatchId == info.MatchId ? pendingSavedSession.ReconnectToken : null
            };
        }

        if (rejoinModal != null)
        {
            string rules = FormatLobbyRulesBadge(info.MatchFormat, info.TableStyle, null, boardTableStyle: info.RoatanTableStyle);
            string title = string.IsNullOrWhiteSpace(info.MatchTitle) ? $"Match #{info.MatchId}" : info.MatchTitle;
            rejoinModalBodyLabel.text = $"You have a reserved seat in an active match:\n<b>{title}</b>\n{rules}\n\nTap <b>PLAY</b> within the 60s window to reclaim your seat with zero penalty!";
            rejoinModalTimerLabel.text = $"Time remaining to rejoin: {info.RemainingGraceSeconds}s";
            rejoinModalTimerLabel.color = RoatanVisualAssets.IslandGold;
            if (rejoinConfirmBtn != null) rejoinConfirmBtn.interactable = true;
            rejoinModal.transform.SetAsLastSibling();
            rejoinModal.SetActive(true);
        }
    }

    private void RequestRejoinMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (pendingSavedSession == null || subscribedClient == null)
        {
            if (rejoinModal != null) rejoinModal.SetActive(false);
            return;
        }

        if (rejoinConfirmBtn != null) rejoinConfirmBtn.interactable = false;
        subscribedClient.AddToSendQueue(MessageFrameBuilder.RejoinMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = pendingSavedSession.MatchId,
            LobbyId = pendingSavedSession.LobbyId,
            PlayerId = pendingSavedSession.PlayerId,
            ReconnectToken = pendingSavedSession.ReconnectToken
        }));
    }

    private void RequestAbandonMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (pendingSavedSession != null && subscribedClient != null)
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.AbandonMatchFrame(new RejoinSessionRequestDto
            {
                MatchId = pendingSavedSession.MatchId,
                LobbyId = pendingSavedSession.LobbyId,
                PlayerId = pendingSavedSession.PlayerId,
                ReconnectToken = pendingSavedSession.ReconnectToken
            }));
        }

        RoatanMatchSessionStore.ClearSession();
        pendingSavedSession = null;
        rejoinModalActive = false;
        if (rejoinModal != null) rejoinModal.SetActive(false);
    }

    private void OnAbandonMatchResponse(ResponseDto dto)
    {
        RoatanMatchSessionStore.ClearSession();
        pendingSavedSession = null;
        rejoinModalActive = false;
        if (rejoinModal != null) rejoinModal.SetActive(false);

        if (hubView != null && hubView.activeSelf && EnsureConnectedForRequest())
        {
            RequestLobbiesList();
            RequestPlayerRoster();
            RequestLeaderboard();
            RequestTeamLeaderboard();
        }
    }

    private void OnRejoinMatchResponse(ResponseObjectDto<RejoinMatchSnapshotDto> dto)
    {
        rejoinModalActive = false;
        if (rejoinModal != null) rejoinModal.SetActive(false);

        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            RoatanMatchSessionStore.ClearSession();
            pendingSavedSession = null;
            SetFeedback("Match expired or already ended.", RoatanVisualAssets.SunsetCoral);
            return;
        }

        ApplyRejoinSnapshot(dto.Object);
    }

    private void ApplyRejoinSnapshot(RejoinMatchSnapshotDto snap)
    {
        ApplyGameStateSnapshot(snap, isRejoin: true);
    }

    private void ApplyGameStateSnapshot(RejoinMatchSnapshotDto snap, bool isRejoin)
    {
        if (snap == null) return;

        int snapHandNum = snap.HandNumber > 0 ? snap.HandNumber : 1;

        // Non-blocking sync: if the two-stage shuffle/deal animation is currently running for this match,
        // buffer the authoritative snapshot in chronological order instead of cancelling the shuffle/audio.
        if (!isRejoin && onlineShufflePlaying && (activeOnlineMatchId == 0 || snap.MatchId == activeOnlineMatchId))
        {
            activeOnlineMatchId = snap.MatchId;
            onlineSyncInFlight = false;
            bufferedOnlinePacketsDuringShuffle.Enqueue(new BufferedOnlinePacket(snap));
            return;
        }

        bool isFreshRoundStart = !isRejoin &&
            !onlineShufflePlaying &&
            snap.Hand != null &&
            snap.Hand.Count > 0 &&
            (snap.MatchId != lastShuffledOnlineMatchId || snapHandNum != lastShuffledOnlineHandNumber) &&
            (snap.DealPresentationRemainingMs > 0 || snap.StateVersion <= 1 || snap.BoardMoves == null || snap.BoardMoves.Count <= 1);

        ClearFeedback();
        if (!isFreshRoundStart)
        {
            CancelOnlineShuffle();
        }
        ClearReadyPromptBanner();
        activeOnlineMatchId = snap.MatchId;
        if (snap.StateVersion > lastAppliedOnlineStateVersion)
        {
            lastAppliedOnlineStateVersion = snap.StateVersion;
        }
        onlineSyncInFlight = false;
        onlineSyncInFlightElapsed = 0f;
        onlineWaitingForDealElapsed = 0f;
        isSpectatingMatch = false;
        spectatingGameId = 0;
        liveSpectatorCount = Math.Max(0, snap.SpectatorCount);
        spectatingPlayers.Clear();
        RefreshOnlineSpectatorHUD();
        isSignedIn = true;
        activeOnlineRoomTurnTimerSeconds = MatchTimingConfig.NormalizeOnlineTurnTimer(snap.TurnTimerSeconds, activeOnlineRoomTurnTimerSeconds);
        activeOnlineRoomAutoSkipSeconds = MatchTimingConfig.NormalizeAutoSkipSeconds(snap.AutoSkipSeconds, activeOnlineRoomAutoSkipSeconds);
        activeOnlineRoomBotSpeedMode = MatchTimingConfig.DefaultOnlineBotSpeedMode;

        activeOnlineMatchTitle = string.IsNullOrWhiteSpace(snap.MatchTitle) ? $"Match #{snap.MatchId}" : snap.MatchTitle;
        activeOnlineHandNumber = snapHandNum;
        activeOnlineMatchFormat = snap.MatchFormat;
        activeOnlineTableStyle = snap.TableStyle;
        activeOnlineBoardTableStyle = snap.RoatanTableStyle;
        activeOnlineOneOnePlayoff = snap.OneOnePlayoff;
        activeOnlinePlayers.Clear();
        if (snap.Players != null)
        {
            activeOnlinePlayers.AddRange(snap.Players);
        }
        activeOnlineIsTeam2v2 = activeOnlinePlayers.Count == 4 && activeOnlineMatchFormat != MatchFormat.CUT_THROAT;
        activeOnlineTeamScores.Clear();
        if (snap.TeamScores != null)
        {
            foreach (KeyValuePair<int, int> kv in snap.TeamScores) activeOnlineTeamScores[kv.Key] = kv.Value;
        }
        activeOnlinePlayerScores.Clear();
        if (snap.PlayerScores != null)
        {
            foreach (KeyValuePair<long, int> kv in snap.PlayerScores) activeOnlinePlayerScores[kv.Key] = kv.Value;
        }
        activeOnlineTileCounts.Clear();
        if (snap.NumberOfDominoPerPlayer != null)
        {
            foreach (KeyValuePair<long, int> kv in snap.NumberOfDominoPerPlayer) activeOnlineTileCounts[kv.Key] = kv.Value;
        }

        currentLobby = new LobbyDto
        {
            Id = snap.LobbyId,
            Name = activeOnlineMatchTitle,
            MatchFormat = snap.MatchFormat,
            TableStyle = snap.TableStyle,
            RoatanTableStyle = snap.RoatanTableStyle,
            OneOnePlayoff = snap.OneOnePlayoff,
            TurnTimerSeconds = activeOnlineRoomTurnTimerSeconds,
            AutoSkipSeconds = activeOnlineRoomAutoSkipSeconds,
            BotSpeedMode = activeOnlineRoomBotSpeedMode,
            Players = snap.Players ?? new List<PlayerDto>()
        };

        // Refresh saved session token/expiry in PlayerPrefs
        if (!string.IsNullOrWhiteSpace(snap.ReconnectToken))
        {
            string host = Networking.Instance != null ? Networking.Instance.CurrentHost : GetDefaultHost();
            int port = Networking.Instance != null ? Networking.Instance.CurrentPort : 5000;
            string serverUrl = Networking.Instance != null ? Networking.Instance.CurrentServerUrl : GetSavedServerUrl();
            RoatanMatchSessionStore.SaveSession(snap.MatchId, snap.LobbyId, snap.PlayerId, snap.ReconnectToken, host, port, 1800, serverUrl);
        }

        // Switch UI into Online Match view cleanly (hides Home screen if triggered on app startup or direct challenge accept)
        if (isRejoin)
        {
            onRejoinEnteredMatch?.Invoke();
        }
        onlineRoot.SetActive(true);
        ShowSubView(onlineGameView);
        if (onlineEndOverlay != null) onlineEndOverlay.SetActive(false);

        if (isFreshRoundStart)
        {
            ClearOnlineBoardVisuals();
            onlineHand.Clear();
            onlinePossibleMoves = null;
            onlineSelectedDomino = null;
            onlineActiveUserId = -1;
            onlineTurnTimerActive = false;
            onlineIsAutoPassTurn = false;
            onlineTurnActionDispatched = false;
            onlineSlamArmed = false;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
            if (onlineDrawBtn != null) onlineDrawBtn.gameObject.SetActive(false);
            if (onlineSlamBtn != null) onlineSlamBtn.gameObject.SetActive(false);
            if (onlineBotIndicatorObj != null) onlineBotIndicatorObj.SetActive(false);
            if (onlineResumeControlBtn != null) onlineResumeControlBtn.gameObject.SetActive(false);
            ChatManager.Instance?.SetActiveRoundChatLocked(true);
            if (onlineMatchHeader != null)
            {
                onlineMatchHeader.text = BuildOnlineRoundTransitionHeader(snapHandNum);
            }
            bufferedOnlinePacketsDuringShuffle.Enqueue(new BufferedOnlinePacket(snap));
            StartOnlinePreDealShuffle(
                snap.MatchId,
                snapHandNum,
                new List<DominoDto>(snap.Hand),
                snap.DealPresentationRemainingMs,
                snap.PresentationDelayMs);
            return;
        }

        // Sync live tiles without jitter (preserves manual pan on unchanged ticks; auto-centers on new tiles or rejoin)
        onlineHand.Clear();
        onlineSelectedDomino = null;
        onlineConsecutiveAutoPlays = 0;
        onlineIsBotControlled = false;
        onlineTurnActionDispatched = false;
        if (snap.CurrentTurnPlayerId != snap.PlayerId)
        {
            onlineSlamArmed = false;
        }
        RefreshOnlineTakeoverIndicators();

        SyncOnlineBoardFromSnapshot(snap.BoardMoves, snap.PossibleMoves?.Moves, isRejoin: isRejoin);

        if (snap.Hand != null)
        {
            onlineHand.AddRange(snap.Hand);
        }

        onlinePossibleMoves = snap.PossibleMoves;
        onlineActiveUserId = snap.CurrentTurnPlayerId;
        onlineIsAutoPassTurn = snap.IsAutoPassTurn;

        // Update header with live counts, round & scores
        List<string> headerParts = new List<string>();
        string rulesShort = FormatLobbyRulesBadge(snap.MatchFormat, snap.TableStyle, snap.OneOnePlayoff, boardTableStyle: snap.RoatanTableStyle);
        headerParts.Add($"{rulesShort} • Rd {snapHandNum}");
        if (snap.Players != null && snap.NumberOfDominoPerPlayer != null)
        {
            foreach (PlayerDto p in snap.Players)
            {
                if (snap.NumberOfDominoPerPlayer.TryGetValue(p.Id, out int cnt))
                {
                    int pts = snap.PlayerScores != null && snap.PlayerScores.TryGetValue(p.Id, out int sc) ? sc : 0;
                    headerParts.Add($"{p.Name}:{cnt}({pts}W)");
                }
            }
        }
        onlineMatchHeader.text = string.Join(" • ", headerParts);

        bool isPostDealChoosePoser = snap.MatchPhase == MatchPhase.CHOOSE_POSER && snap.HasDealtForChoosePoser == true;
        if (isPostDealChoosePoser)
        {
            onlineAwaitingPoserChoice = true;
            onlineTurnTimerActive = false;
            onlineIsAutoPassTurn = false;
            onlinePossibleMoves = null;
            onlineSelectedDomino = null;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
            if (onlineDrawBtn != null) onlineDrawBtn.gameObject.SetActive(false);
            if (onlineSlamBtn != null) onlineSlamBtn.gameObject.SetActive(false);

            float remainingChooseSecs = Mathf.Clamp(
                (float)(snap.ChoosePoserRemainingSeconds ?? RoatanMatchEngine.ChoosePoserTimeoutSeconds),
                1f,
                RoatanMatchEngine.ChoosePoserTimeoutSeconds);

            bool isLocalChooser = !isSpectatingMatch &&
                                  snap.PoserChooserId.HasValue &&
                                  snap.PoserChooserId.Value == snap.PlayerId;

            if (isLocalChooser)
            {
                onlineChoosePoserWaitingName = string.Empty;
                onlineChoosePoserWaitRemaining = 0f;
                string partnerName = snap.PartnerCandidateId.HasValue
                    ? (snap.Players?.FirstOrDefault(p => p.Id == snap.PartnerCandidateId.Value)?.Name ?? "Padna")
                    : "Padna";
                onlineMatchStatus.text = "Call Your Padna! Inspect your hand and choose who poses first.";

                string promptKey = $"{snap.MatchId}:{snapHandNum}";
                if (onlineTableTalkUI != null &&
                    !onlinePoserChoiceSubmitted &&
                    (!onlineTableTalkUI.IsChoosePoserActive || onlineChoosePoserPromptHandKey != promptKey))
                {
                    onlineChoosePoserPromptHandKey = promptKey;
                    int capturedMatchId = snap.MatchId;
                    onlineTableTalkUI.ShowChoosePoserPrompt(
                        partnerName,
                        remainingChooseSecs,
                        choice => SubmitOnlinePoserChoice(capturedMatchId, choice),
                        shouldPauseTimer: null,
                        totalDurationSeconds: RoatanMatchEngine.ChoosePoserTimeoutSeconds);
                }
            }
            else
            {
                onlineTableTalkUI?.DismissChoosePoserPrompt();
                onlineChoosePoserPromptHandKey = string.Empty;
                onlineChoosePoserWaitingName = snap.PoserChooserId.HasValue
                    ? (snap.Players?.FirstOrDefault(p => p.Id == snap.PoserChooserId.Value)?.Name ?? "Round Winner")
                    : "Round Winner";
                onlineChoosePoserWaitRemaining = remainingChooseSecs;
                int waitSecs = Mathf.Max(1, Mathf.CeilToInt(remainingChooseSecs));
                onlineMatchStatus.text = $"Waiting for {onlineChoosePoserWaitingName} to choose who poses ({waitSecs}s)...";
            }

            ChatManager.Instance?.SetActiveRoundChatLocked(true);
            RefreshOnlineSlamButtonUI();
            RebuildOnlineHandUI();
            if (isRejoin)
            {
                RoatanSoundFX.Instance?.PlayWin();
            }
            return;
        }

        ResetOnlineChoosePoserState();

        bool isMyTurn = snap.CurrentTurnPlayerId == snap.PlayerId;
        if (isMyTurn)
        {
            onlineTurnTimeRemaining = snap.IsAutoPassTurn
                ? (activeOnlineRoomAutoSkipSeconds <= 0 ? 0.25f : activeOnlineRoomAutoSkipSeconds)
                : (snap.TurnTimer != null && snap.TurnTimer.Duration > 0 ? snap.TurnTimer.Duration : activeOnlineRoomTurnTimerSeconds);
            onlineTurnTimerActive = true;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(!(snap.IsAutoPassTurn && activeOnlineRoomAutoSkipSeconds <= 0));
            UpdateOnlineTimerUI(Mathf.CeilToInt(onlineTurnTimeRemaining));

            bool hasMoves = snap.PossibleMoves != null && snap.PossibleMoves.Moves != null && snap.PossibleMoves.Moves.Count > 0;
            bool isOpeningPoseTurn = snap.MatchPhase == MatchPhase.AWAITING_POSE &&
                                     (snap.BoardMoves == null || snap.BoardMoves.Count == 0);
            onlineDrawBtn.gameObject.SetActive(!hasMoves);
            onlineDrawBtn.GetComponent<Image>().color = snap.IsAutoPassTurn ? RoatanVisualAssets.SunsetCoral : RoatanVisualAssets.IslandGold;
            onlineMatchStatus.text = isRejoin
                ? "Rejoined live match! It's your turn!"
                : (snap.IsAutoPassTurn
                    ? (activeOnlineRoomAutoSkipSeconds <= 0
                        ? "No valid move — Instant Auto-Pass (no penalty)"
                        : $"No valid move — tap Pass or wait {activeOnlineRoomAutoSkipSeconds}s for Auto-Pass (no penalty)")
                    : (isOpeningPoseTurn
                        ? (RoatanGameSettings.OneTapAutoPlaySingleEnd
                            ? "You're posing! Tap any domino to open the round."
                            : "You're posing! Tap any domino twice (or tap SLAM!) to open.")
                        : "Your turn! Tap a glowing domino to place."));
        }
        else
        {
            onlineTurnTimerActive = false;
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
            onlineDrawBtn.gameObject.SetActive(false);
            string activeName = snap.Players?.FirstOrDefault(p => p.Id == snap.CurrentTurnPlayerId)?.Name ?? $"Player {snap.CurrentTurnPlayerId}";
            onlineMatchStatus.text = isRejoin
                ? $"Rejoined live match! Waiting for {activeName}..."
                : $"{activeName}'s turn...";
        }

        ChatManager.Instance?.SetActiveRoundChatLocked(true);
        RefreshOnlineSlamButtonUI();
        RebuildOnlineHandUI();
        if (isRejoin)
        {
            RoatanSoundFX.Instance?.PlayWin();
        }
    }

    private void ResetOnlineChoosePoserState()
    {
        onlineAwaitingPoserChoice = false;
        onlinePoserChoiceSubmitted = false;
        onlineChoosePoserPromptHandKey = string.Empty;
        onlineChoosePoserWaitingName = string.Empty;
        onlineChoosePoserWaitRemaining = 0f;
        onlineTableTalkUI?.DismissChoosePoserPrompt();
    }

    private void SubmitOnlinePoserChoice(int matchId, PoserChoice choice)
    {
        if (onlinePoserChoiceSubmitted || subscribedClient == null || !subscribedClient.IsConnected) return;
        onlinePoserChoiceSubmitted = true;
        if (onlineMatchStatus != null)
        {
            onlineMatchStatus.text = choice == PoserChoice.PASS_TO_PADNA
                ? "Passing pose to Padna..."
                : "Confirming Pose Myself...";
        }

        subscribedClient.AddToSendQueue(MessageFrameBuilder.ConfirmPoserChoiceFrame(new ConfirmPoserChoiceDto
        {
            MatchId = matchId > 0 ? matchId : activeOnlineMatchId,
            Choice = choice
        }));
    }

    private void OnConfirmPoserChoiceResponse(ResponseDto dto)
    {
        if (dto == null || dto.OkResult) return;
        onlinePoserChoiceSubmitted = false;
        if (!string.IsNullOrWhiteSpace(dto.ErrorMessage))
        {
            SetFeedback(dto.ErrorMessage, RoatanVisualAssets.SunsetCoral);
        }
    }

    private static string BuildOnlineMoveSignature(MoveDto move)
    {
        if (move == null || move.Domino == null) return string.Empty;
        return $"{move.Row}:{move.Col}:{(int)move.Orientation}:{move.Domino.Side1}:{move.Domino.Side2}:{move.InnerPip}:{move.OuterPip}";
    }

    private void SyncOnlineBoardFromSnapshot(IReadOnlyList<MoveDto> boardMoves, IReadOnlyList<MoveDto> openEndTargets, bool isRejoin)
    {
        int incomingCount = boardMoves != null ? boardMoves.Count : 0;

        // 1. Exact match with already-rendered board: avoid tearing down tiles (zero jitter) and NEVER overwrite manual user pan.
        if (!isRejoin && incomingCount == renderedOnlineMoveKeys.Count)
        {
            bool identical = true;
            for (int i = 0; i < incomingCount; i++)
            {
                if (!string.Equals(BuildOnlineMoveSignature(boardMoves[i]), renderedOnlineMoveKeys[i], StringComparison.Ordinal))
                {
                    identical = false;
                    break;
                }
            }

            if (identical)
            {
                onlineBoardView?.SetOpenEndTargetMoves(openEndTargets, allowAutoFit: true);
                return;
            }
        }

        // 2. Pure append (1+ new tiles added onto the existing chain): only spawn the missing tail tiles & smoothly auto-center.
        if (!isRejoin && incomingCount > renderedOnlineMoveKeys.Count && renderedOnlineMoveKeys.Count > 0)
        {
            bool prefixMatches = true;
            for (int i = 0; i < renderedOnlineMoveKeys.Count; i++)
            {
                if (!string.Equals(BuildOnlineMoveSignature(boardMoves[i]), renderedOnlineMoveKeys[i], StringComparison.Ordinal))
                {
                    prefixMatches = false;
                    break;
                }
            }

            if (prefixMatches)
            {
                ClearOnlineSlots();
                bool anyAppended = false;
                bool appendedSlam = false;
                for (int i = renderedOnlineMoveKeys.Count; i < incomingCount; i++)
                {
                    bool animateThis = i == incomingCount - 1;
                    bool moveIsSlam = boardMoves[i] != null && boardMoves[i].IsSlam;
                    if (SpawnOnlineBoardMove(boardMoves[i], animate: animateThis, recenterOnPlace: false, isSlam: animateThis && moveIsSlam))
                    {
                        anyAppended = true;
                        if (animateThis && moveIsSlam)
                        {
                            appendedSlam = true;
                        }
                    }
                }

                onlineBoardView?.SetOpenEndTargetMoves(openEndTargets, allowAutoFit: false);
                if (anyAppended)
                {
                    onlineBoardView?.OnNewTilesPlaced(snapImmediately: false);
                    if (appendedSlam && !isFlushingBufferedOnlinePackets)
                    {
                        TriggerOnlineSlamFeedback(highImpact: false);
                    }
                }
                else
                {
                    onlineBoardView?.SetOpenEndTargetMoves(openEndTargets, allowAutoFit: true);
                }
                return;
            }
        }

        // 3. Full rebuild (initial deal, new hand, rejoin, or resync after mismatch)
        ClearOnlineBoardTilesOnly();
        if (boardMoves != null)
        {
            for (int i = 0; i < boardMoves.Count; i++)
            {
                bool animateOpening = !isRejoin && boardMoves.Count == 1 && i == 0;
                bool moveIsSlam = animateOpening && boardMoves[i] != null && boardMoves[i].IsSlam;
                SpawnOnlineBoardMove(boardMoves[i], animate: animateOpening, recenterOnPlace: false, isSlam: moveIsSlam);
            }
        }

        onlineBoardView?.SetOpenEndTargetMoves(openEndTargets, allowAutoFit: false);
        onlineBoardView?.OnNewTilesPlaced(snapImmediately: isRejoin || incomingCount <= 1);
    }

    private bool SpawnOnlineBoardMove(MoveDto move, bool animate = true, bool recenterOnPlace = true, bool isSlam = false)
    {
        if (move == null || move.Domino == null) return false;

        // Prevent double-spawning the same cell if both PlayerPlays and SyncMatchStatePush deliver the same move
        int cellKey = move.Row * 1000 + move.Col;
        if (!spawnedOnlineBoardCellKeys.Add(cellKey))
        {
            return false;
        }

        // Resolve exact (InnerPip, OuterPip) from server-authoritative chain metadata so the matching pip
        // ALWAYS physically touches the adjacent tile across all orientations, corners, and U-turns.
        // In CreateDominoFaceSprite(topPip, bottomPip): topPip is at local +Y (outer end) and bottomPip is at local -Y (inner end).
        int innerPip;
        int outerPip;
        if (move.InnerPip.HasValue && move.OuterPip.HasValue)
        {
            innerPip = move.InnerPip.Value;
            outerPip = move.OuterPip.Value;
        }
        else if (move.Domino.Side1 == move.Domino.Side2)
        {
            innerPip = move.Domino.Side1;
            outerPip = move.Domino.Side2;
        }
        else
        {
            innerPip = ResolveFallbackInnerPip(move);
            outerPip = move.Domino.Side1 == innerPip ? move.Domino.Side2 : move.Domino.Side1;
        }

        RecordOnlineGridPips(move, innerPip, outerPip);
        renderedOnlineMoveKeys.Add(BuildOnlineMoveSignature(move));

        if (onlineBoardView != null)
        {
            onlineBoardView.AddOnlineTile(move, innerPip, outerPip, animate, recenterOnPlace, slammed: isSlam);
        }

        return true;
    }

    private int ResolveFallbackInnerPip(MoveDto move)
    {
        int r = move.Row;
        int c = move.Col;
        int s1 = move.Domino.Side1;
        int s2 = move.Domino.Side2;

        int[] neighbors =
        {
            c - 1 >= 0 ? onlineGridValue[r][c - 1] : GameGridDto.EmptySpotValue,
            c + 1 < 60 ? onlineGridValue[r][c + 1] : GameGridDto.EmptySpotValue,
            r - 1 >= 0 ? onlineGridValue[r - 1][c] : GameGridDto.EmptySpotValue,
            r + 1 < 60 ? onlineGridValue[r + 1][c] : GameGridDto.EmptySpotValue
        };

        foreach (int n in neighbors)
        {
            if (n == s1) return s1;
            if (n == s2) return s2;
        }

        // Opening non-double HorizontalLeft places Side2 at (row, col) [inner] and Side1 at (row, col - 1) [outer]
        return s2;
    }

    private void RecordOnlineGridPips(MoveDto move, int innerPip, int outerPip)
    {
        if (move.Row < 1 || move.Row >= 59 || move.Col < 1 || move.Col >= 59) return;
        onlineGridValue[move.Row][move.Col] = innerPip;
        switch (move.Orientation)
        {
            case Orientation.HorizontalLeft:
                onlineGridValue[move.Row][move.Col - 1] = outerPip;
                break;
            case Orientation.HorizontalRight:
                onlineGridValue[move.Row][move.Col + 1] = outerPip;
                break;
            case Orientation.VerticalUp:
                onlineGridValue[move.Row - 1][move.Col] = outerPip;
                break;
            case Orientation.VerticalDown:
                onlineGridValue[move.Row + 1][move.Col] = outerPip;
                break;
            case Orientation.PerpendicularHorizontalFromBottom:
            case Orientation.PerpendicularHorizontalFromTop:
                onlineGridValue[move.Row][move.Col - 1] = innerPip;
                onlineGridValue[move.Row][move.Col + 1] = innerPip;
                break;
            case Orientation.PerpendicularVerticalFromLeft:
            case Orientation.PerpendicularVerticalFromRight:
                onlineGridValue[move.Row - 1][move.Col] = innerPip;
                onlineGridValue[move.Row + 1][move.Col] = innerPip;
                break;
        }
    }

    private float GetOnlineHandViewportWidth()
    {
        if (onlineHandScrollViewport != null)
        {
            float w = onlineHandScrollViewport.rect.width;
            if (w <= 100f)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(onlineHandScrollViewport);
                w = onlineHandScrollViewport.rect.width;
            }
            if (w > 100f) return w;
        }

        return 890f;
    }

    private void RebuildOnlineHandUI()
    {
        if (onlineShufflePlaying || isFlushingBufferedOnlinePackets)
        {
            return;
        }

        foreach (GameObject go in onlineHandObjs) Destroy(go);
        onlineHandObjs.Clear();

        int count = onlineHand.Count;
        RoatanBoardView.HandTileLayoutMetrics metrics = RoatanBoardView.ComputeHandTileMetrics(
            count,
            GetOnlineHandViewportWidth(),
            defaultTileWidth: 116f,
            defaultTileHeight: 232f,
            defaultSpacing: 14f,
            defaultSideMargin: 16f);

        if (onlineHandLayoutGroup != null)
        {
            onlineHandLayoutGroup.spacing = metrics.Spacing;
            int padX = Mathf.RoundToInt(metrics.SideMargin);
            onlineHandLayoutGroup.padding = new RectOffset(padX, padX, 8, 8);
        }

        float tileW = metrics.TileWidth;
        float tileH = metrics.TileHeight;

        foreach (DominoDto tile in onlineHand)
        {
            DominoDto captured = tile;
            bool playable = onlinePossibleMoves != null && onlinePossibleMoves.Moves.Any(m =>
                (m.Domino.Side1 == tile.Side1 && m.Domino.Side2 == tile.Side2) ||
                (m.Domino.Side1 == tile.Side2 && m.Domino.Side2 == tile.Side1));
            bool selected = onlineSelectedDomino != null &&
                            onlineSelectedDomino.Side1 == tile.Side1 &&
                            onlineSelectedDomino.Side2 == tile.Side2;

            GameObject slot = new GameObject("OnlineHandTile");
            slot.transform.SetParent(onlineHandContent, false);
            LayoutElement le = slot.AddComponent<LayoutElement>();
            le.preferredWidth = tileW;
            le.preferredHeight = metrics.SlotHeight;

            GameObject btnObj = new GameObject("Face");
            btnObj.transform.SetParent(slot.transform, false);
            RectTransform rect = btnObj.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(tileW, tileH);
            rect.anchoredPosition = new Vector2(
                0f,
                selected ? metrics.SelectedOffsetY : (playable ? metrics.PlayableOffsetY : metrics.IdleOffsetY));

            if (selected || (playable && RoatanGameSettings.PlayableGlowEnabled))
            {
                GameObject ringObj = new GameObject("GlowRing");
                ringObj.transform.SetParent(btnObj.transform, false);
                RectTransform ringRect = ringObj.AddComponent<RectTransform>();
                ringRect.anchorMin = Vector2.zero;
                ringRect.anchorMax = Vector2.one;
                ringRect.offsetMin = new Vector2(-metrics.GlowPadding, -metrics.GlowPadding);
                ringRect.offsetMax = new Vector2(metrics.GlowPadding, metrics.GlowPadding);
                Image ringImg = ringObj.AddComponent<Image>();
                ringImg.sprite = RoatanVisualAssets.RoundedOutlineSprite;
                ringImg.type = Image.Type.Sliced;
                ringImg.color = selected ? new Color(1f, 0.94f, 0.36f, 1f) : new Color(0.98f, 0.78f, 0.24f, 0.92f);
                ringImg.raycastTarget = false;
            }

            Image img = btnObj.AddComponent<Image>();
            img.sprite = RoatanVisualAssets.GetDominoSprite(tile.Side1, tile.Side2);
            img.color = (playable || onlineAwaitingPoserChoice) ? Color.white : new Color(0.75f, 0.78f, 0.82f, 0.85f);

            Button btn = btnObj.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => OnOnlineHandTileClicked(captured));

            onlineHandObjs.Add(slot);
        }

        if (onlineHandContent != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(onlineHandContent);
            onlineHandContent.anchoredPosition = Vector2.zero;
        }
        if (onlineHandScrollRect != null)
        {
            onlineHandScrollRect.StopMovement();
            onlineHandScrollRect.horizontalNormalizedPosition = 0.5f;
        }
    }

    private void OnOnlineEmptyFeltTapped()
    {
        if (onlineSelectedDomino == null)
        {
            return;
        }

        onlineSelectedDomino = null;
        ClearOnlineSlots();
        RebuildOnlineHandUI();

        bool isMyTurn = subscribedClient?.User != null &&
                        onlineActiveUserId == subscribedClient.User.Id &&
                        !isSpectatingMatch &&
                        !onlineIsBotControlled;
        if (isMyTurn && onlineMatchStatus != null && onlinePossibleMoves != null &&
            onlinePossibleMoves.Moves != null && onlinePossibleMoves.Moves.Count > 0)
        {
            onlineMatchStatus.text = "Your turn! Tap a glowing domino to place.";
        }
    }

    private void OnOnlineHandTileClicked(DominoDto tile)
    {
        if (onlineShufflePlaying || onlineAwaitingPoserChoice) return;

        // Instant Manual Reclaim: tapping ANY tile in hand while Bot Auto-Playing immediately reclaims control
        if (onlineIsBotControlled)
        {
            ReclaimOnlineManualControl();
        }

        if (onlinePossibleMoves == null) return;
        List<MoveDto> matching = onlinePossibleMoves.Moves.Where(m =>
            (m.Domino.Side1 == tile.Side1 && m.Domino.Side2 == tile.Side2) ||
            (m.Domino.Side1 == tile.Side2 && m.Domino.Side2 == tile.Side1)).ToList();

        if (matching.Count == 0)
        {
            if (onlineSelectedDomino != null)
            {
                onlineSelectedDomino = null;
                ClearOnlineSlots();
                RebuildOnlineHandUI();
            }
            RoatanSoundFX.Instance?.PlayPass();
            return;
        }

        RoatanSoundFX.Instance?.PlayTap();

        bool alreadySelected = onlineSelectedDomino != null &&
                               ((onlineSelectedDomino.Side1 == tile.Side1 && onlineSelectedDomino.Side2 == tile.Side2) ||
                                (onlineSelectedDomino.Side1 == tile.Side2 && onlineSelectedDomino.Side2 == tile.Side1));

        // Deduplicate by distinct open board end so single-end tiles place immediately on re-tap or One-Tap setting
        List<MoveDto> distinctEndMoves = new List<MoveDto>();
        HashSet<long> seenEndKeys = new HashSet<long>();
        for (int i = 0; i < matching.Count; i++)
        {
            MoveDto m = matching[i];
            if (m == null) continue;
            long key = ((long)m.Row << 16) | (uint)(m.Col & 0xFFFF);
            if (seenEndKeys.Add(key))
            {
                distinctEndMoves.Add(m);
            }
        }

        if (distinctEndMoves.Count == 1 && (alreadySelected || RoatanGameSettings.OneTapAutoPlaySingleEnd))
        {
            SubmitOnlineMove(distinctEndMoves[0]);
            return;
        }

        onlineSelectedDomino = tile;
        RebuildOnlineHandUI();

        if (onlineBoardView != null)
        {
            foreach (GameObject go in onlineSlotObjs)
            {
                if (go != null) Destroy(go);
            }
            onlineSlotObjs.Clear();

            onlineBoardView.ShowOnlineMoveSlots(distinctEndMoves, SubmitOnlineMove);

            if (onlineMatchStatus != null)
            {
                if (onlineSlamArmed)
                {
                    onlineMatchStatus.text = distinctEndMoves.Count == 1
                        ? "SLAM ARMED! Tap the glowing end to SLAM!"
                        : "SLAM ARMED! Tap a glowing end to SLAM!";
                }
                else
                {
                    onlineMatchStatus.text = distinctEndMoves.Count == 1
                        ? "Tap the glowing end to place (or tap tile again)."
                        : "Tap a glowing end to place.";
                }
            }
        }
    }

    private void OnOnlineSlamButtonClicked()
    {
        if (onlineShufflePlaying || onlineAwaitingPoserChoice || isSpectatingMatch || onlineTurnActionDispatched || onlineIsBotControlled) return;
        bool isMyTurn = subscribedClient?.User != null && onlineActiveUserId == subscribedClient.User.Id;
        bool hasMoves = onlinePossibleMoves != null && onlinePossibleMoves.Moves != null && onlinePossibleMoves.Moves.Count > 0;
        if (!isMyTurn || !hasMoves) return;

        onlineSlamArmed = !onlineSlamArmed;
        RoatanSoundFX.Instance?.PlayTap();
        if (onlineSlamArmed)
        {
            RoatanGameSettings.TriggerHapticFeedback(heavy: false);
        }

        RefreshOnlineSlamButtonUI();

        if (onlineMatchStatus != null)
        {
            if (onlineSlamArmed)
            {
                onlineMatchStatus.text = onlineSelectedDomino != null
                    ? "SLAM ARMED! Tap a glowing end to SLAM!"
                    : "SLAM ARMED! Tap a glowing domino to SLAM!";
            }
            else if (onlineSelectedDomino != null)
            {
                onlineMatchStatus.text = "Tap a glowing end to place.";
            }
            else
            {
                onlineMatchStatus.text = "Your turn! Tap a glowing domino to place.";
            }
        }
    }

    private void RefreshOnlineSlamButtonUI()
    {
        if (onlineSlamBtn == null) return;

        bool isMyTurn = subscribedClient?.User != null && onlineActiveUserId == subscribedClient.User.Id;
        bool hasMoves = onlinePossibleMoves != null && onlinePossibleMoves.Moves != null && onlinePossibleMoves.Moves.Count > 0;
        bool showSlam = isMyTurn &&
                        !isSpectatingMatch &&
                        !onlineShufflePlaying &&
                        !onlineAwaitingPoserChoice &&
                        !onlineIsBotControlled &&
                        !onlineTurnActionDispatched &&
                        hasMoves;

        if (!showSlam)
        {
            onlineSlamArmed = false;
        }

        onlineSlamBtn.gameObject.SetActive(showSlam);
        if (!showSlam) return;

        if (onlineSlamBtnLabel != null)
        {
            onlineSlamBtnLabel.text = onlineSlamArmed ? "SLAM ARMED" : "SLAM";
            onlineSlamBtnLabel.color = onlineSlamArmed ? RoatanVisualAssets.BrightGold : Color.white;
        }
        if (onlineSlamBtnBg != null)
        {
            onlineSlamBtnBg.color = onlineSlamArmed
                ? new Color(0.92f, 0.16f, 0.14f, 1f)
                : RoatanVisualAssets.SunsetCoral;
        }
        if (onlineSlamBtnOutline != null)
        {
            onlineSlamBtnOutline.color = onlineSlamArmed
                ? RoatanVisualAssets.BrightGold
                : new Color(1f, 0.80f, 0.70f, 0.70f);
        }
    }

    private void TriggerOnlineSlamFeedback(bool highImpact)
    {
        RoatanSoundFX.Instance?.PlaySlam(heavy: highImpact);
        RoatanGameSettings.TriggerHapticFeedback(heavy: true);
        if (onlineBoardView != null)
        {
            onlineBoardView.PlaySlamImpact(onlineBoardView.LastPlacedTilePos, highImpact);
        }
    }

    private void SubmitOnlineMove(MoveDto move)
    {
        if (move == null || subscribedClient?.User == null || onlineTurnActionDispatched) return;
        bool isSlam = onlineSlamArmed;
        onlineSlamArmed = false;
        onlineTurnTimerActive = false;
        onlineTurnActionDispatched = true;
        onlineConsecutiveAutoPlays = 0;
        onlineIsBotControlled = false;
        onlineSelectedDomino = null;
        ClearOnlineSlots();
        if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
        RefreshOnlineSlamButtonUI();
        RefreshOnlineTakeoverIndicators();

        MoveDto movePayload = new MoveDto
        {
            Domino = move.Domino != null ? new DominoDto { Side1 = move.Domino.Side1, Side2 = move.Domino.Side2 } : null,
            Row = move.Row,
            Col = move.Col,
            Orientation = move.Orientation,
            PlayerId = subscribedClient.User.Id,
            InnerPip = move.InnerPip,
            OuterPip = move.OuterPip,
            BranchSide = move.BranchSide,
            IsSlam = isSlam
        };

        subscribedClient.AddToSendQueue(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = subscribedClient.User.Id,
            Moves = movePayload,
            PlayActionType = PlayActionType.PlaceDomino,
            IsSlam = isSlam
        }));
    }

    private void ClearOnlineBoardTilesOnly()
    {
        onlineBoardView?.ClearBoard();
        foreach (GameObject go in onlineBoardObjs)
        {
            if (go != null) Destroy(go);
        }
        onlineBoardObjs.Clear();
        spawnedOnlineBoardCellKeys.Clear();
        renderedOnlineMoveKeys.Clear();
        for (int r = 0; r < 60; r++)
        {
            for (int c = 0; c < 60; c++)
            {
                onlineGridValue[r][c] = GameGridDto.EmptySpotValue;
            }
        }
        ClearOnlineSlots();
    }

    private void ClearOnlineBoardVisuals()
    {
        ClearOnlineBoardTilesOnly();
        foreach (GameObject go in onlineHandObjs)
        {
            if (go != null) Destroy(go);
        }
        onlineHandObjs.Clear();
    }

    private void ClearOnlineSlots()
    {
        onlineBoardView?.ClearSlots();
        foreach (GameObject go in onlineSlotObjs)
        {
            if (go != null) Destroy(go);
        }
        onlineSlotObjs.Clear();
    }

    // ==================== UI BUILDERS (ROATAN TROPICAL THEME) ====================

    private void BuildOnlineScreen(RectTransform safeRoot)
    {
        onlineRoot = CreateStretchPanel(safeRoot, "RoatanOnlineRoot", Color.clear);

        // Unified Sleek High-Contrast Top Bar (< Home | ONLINE MULTIPLAYER | ● Server Connected | Edit)
        GameObject topBar = CreateCard(onlineRoot.transform, "OnlineTopBar", new Color(0.03f, 0.08f, 0.14f, 0.98f), Vector2.zero, new Vector2(0f, 102f));
        RectTransform topRect = topBar.GetComponent<RectTransform>();
        topRect.anchorMin = new Vector2(0f, 1f);
        topRect.anchorMax = new Vector2(1f, 1f);
        topRect.pivot = new Vector2(0.5f, 1f);
        topRect.sizeDelta = new Vector2(0f, 102f);
        topRect.anchoredPosition = new Vector2(0f, -2f);

        Button backBtn = CreatePillButton(topBar.transform, "BtnOnlineHome", "", new Color(0.05f, 0.12f, 0.19f, 0.92f), Vector2.zero, new Vector2(166f, 70f), 27, OnOnlineTopLeftNavClicked);
        RectTransform backBtnRect = backBtn.GetComponent<RectTransform>();
        backBtnRect.anchorMin = new Vector2(0f, 0.5f);
        backBtnRect.anchorMax = new Vector2(0f, 0.5f);
        backBtnRect.pivot = new Vector2(0f, 0.5f);
        backBtnRect.anchoredPosition = new Vector2(24f, 0f);
        backBtnOutlineImg = CreateOutline(backBtn.transform, new Color(0.32f, 0.48f, 0.62f, 0.50f));
        backBtnIconImg = CreateIcon(backBtn.transform, "BackChev", RoatanVisualAssets.IconBackChevronSprite, Color.white, new Vector2(-56f, 0f), new Vector2(30f, 30f));
        backBtnLabel = CreateText(backBtn.transform, "HomeTxt", "Home", 28, FontStyles.Bold, Color.white, new Vector2(16f, 0f), new Vector2(112f, 52f));
        backBtnLabel.raycastTarget = false;

        titleLabel = CreateText(topBar.transform, "OnlineTitle", "ONLINE MULTIPLAYER", 30, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(360f, 62f));
        RectTransform titleRect = titleLabel.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 0.5f);
        titleRect.anchorMax = new Vector2(0f, 0.5f);
        titleRect.pivot = new Vector2(0f, 0.5f);
        titleRect.anchoredPosition = new Vector2(204f, 0f);
        titleLabel.alignment = TextAlignmentOptions.MidlineLeft;
        titleLabel.enableWordWrapping = false;
        titleLabel.enableAutoSizing = true;
        titleLabel.fontSizeMin = 20;
        titleLabel.fontSizeMax = 30;
        titleLabel.raycastTarget = false;

        // Compact Server Status Pill (green "● Server Connected") + [Edit] Button
        GameObject badgeCard = CreateCard(topBar.transform, "ConnBadge", new Color(0.08f, 0.34f, 0.22f, 0.96f), Vector2.zero, new Vector2(276f, 58f));
        RectTransform badgeCardRect = badgeCard.GetComponent<RectTransform>();
        badgeCardRect.anchorMin = new Vector2(1f, 0.5f);
        badgeCardRect.anchorMax = new Vector2(1f, 0.5f);
        badgeCardRect.pivot = new Vector2(1f, 0.5f);
        badgeCardRect.anchoredPosition = new Vector2(-150f, 0f);
        badgeCard.GetComponent<Image>().raycastTarget = false;
        CreateOutline(badgeCard.transform, new Color(0.24f, 0.78f, 0.46f, 0.70f));
        onlineTopConnBadgeObj = badgeCard;
        connectionBadgeBg = badgeCard.GetComponent<Image>();
        connectionBadgeText = CreateText(badgeCard.transform, "ConnText", "● Server Connected", 21, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(256f, 48f));
        connectionBadgeText.enableWordWrapping = false;
        connectionBadgeText.raycastTarget = false;

        Button editServerBtn = CreatePillButton(topBar.transform, "BtnEditServer", "Edit", new Color(0.08f, 0.16f, 0.24f, 0.98f), Vector2.zero, new Vector2(114f, 58f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SetServerSettingsExpanded(!serverSettingsExpanded);
        });
        RectTransform editBtnRect = editServerBtn.GetComponent<RectTransform>();
        editBtnRect.anchorMin = new Vector2(1f, 0.5f);
        editBtnRect.anchorMax = new Vector2(1f, 0.5f);
        editBtnRect.pivot = new Vector2(1f, 0.5f);
        editBtnRect.anchoredPosition = new Vector2(-24f, 0f);
        CreateOutline(editServerBtn.transform, new Color(0.32f, 0.48f, 0.62f, 0.65f));
        onlineEditServerBtnObj = editServerBtn.gameObject;
        editServerPillBtnLabel = editServerBtn.GetComponentInChildren<TMP_Text>();

        // Online Match HUD Top-Bar Settings + SFX Buttons (shown during active online match)
        Button onlineSettingsBtn = CreatePillButton(topBar.transform, "BtnOnlineMatchSettings", "", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(166f, 66f), 24, () =>
        {
            RoatanMobileApp.Instance?.OpenSettingsModal();
        });
        RectTransform settingsBtnRect = onlineSettingsBtn.GetComponent<RectTransform>();
        settingsBtnRect.anchorMin = new Vector2(1f, 0.5f);
        settingsBtnRect.anchorMax = new Vector2(1f, 0.5f);
        settingsBtnRect.pivot = new Vector2(1f, 0.5f);
        settingsBtnRect.anchoredPosition = new Vector2(-154f, 0f);
        CreateOutline(onlineSettingsBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.78f));
        CreateIcon(onlineSettingsBtn.transform, "GearIco", RoatanVisualAssets.IconGearSprite, RoatanVisualAssets.BrightGold, new Vector2(-54f, 0f), new Vector2(30f, 30f));
        onlineMatchSettingsBtnLabel = CreateText(onlineSettingsBtn.transform, "SettingsTxt", RoatanLocalization.T("settings"), 23, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(114f, 48f));
        onlineMatchSettingsBtnLabel.enableWordWrapping = false;
        onlineMatchSettingsBtnLabel.enableAutoSizing = true;
        onlineMatchSettingsBtnLabel.fontSizeMin = 17;
        onlineMatchSettingsBtnLabel.fontSizeMax = 23;
        onlineMatchSettingsBtnLabel.raycastTarget = false;
        onlineMatchSettingsBtnObj = onlineSettingsBtn.gameObject;
        onlineMatchSettingsBtnObj.SetActive(false);

        Button onlineSfxBtn = CreatePillButton(topBar.transform, "BtnOnlineMatchSfx", "SFX", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(118f, 66f), 24, () =>
        {
            RoatanSoundFX.Instance?.ToggleMute();
            RoatanSoundFX.Instance?.PlayTap();
            RefreshOnlineSettingsHud();
        });
        RectTransform sfxBtnRect = onlineSfxBtn.GetComponent<RectTransform>();
        sfxBtnRect.anchorMin = new Vector2(1f, 0.5f);
        sfxBtnRect.anchorMax = new Vector2(1f, 0.5f);
        sfxBtnRect.pivot = new Vector2(1f, 0.5f);
        sfxBtnRect.anchoredPosition = new Vector2(-24f, 0f);
        CreateOutline(onlineSfxBtn.transform, new Color(0.32f, 0.48f, 0.62f, 0.65f));
        onlineMatchSfxBtnLabel = onlineSfxBtn.GetComponentInChildren<TMP_Text>();
        onlineMatchSfxBtnObj = onlineSfxBtn.gameObject;
        onlineMatchSfxBtnObj.SetActive(false);

        // Icon Footer Status Bar (hidden automatically during active live gameplay)
        onlineToastCardObj = CreateCard(onlineRoot.transform, "OnlineToast", new Color(0.05f, 0.22f, 0.20f, 0.96f), Vector2.zero, new Vector2(970f, 74f));
        onlineToastCardObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(onlineToastCardObj.transform, new Color(0.22f, 0.62f, 0.48f, 0.55f));
        RectTransform toastRect = onlineToastCardObj.GetComponent<RectTransform>();
        toastRect.anchorMin = new Vector2(0.5f, 0f);
        toastRect.anchorMax = new Vector2(0.5f, 0f);
        toastRect.pivot = new Vector2(0.5f, 0f);
        toastRect.anchoredPosition = new Vector2(0f, 14f);
        onlineToastIconImg = CreateIcon(onlineToastCardObj.transform, "ToastIcon", RoatanVisualAssets.IconCheckSprite, new Color(0.30f, 0.92f, 0.56f, 1f), new Vector2(-438f, 0f), new Vector2(36f, 36f));
        feedbackToast = CreateText(onlineToastCardObj.transform, "ToastText", "Sign in to join Roatan House Table or create your own table.", 24, FontStyles.Bold, new Color(0.86f, 0.97f, 0.94f), new Vector2(18f, 0f), new Vector2(880f, 60f));
        feedbackToast.raycastTarget = false;

        BuildAuthView(onlineRoot.transform);
        BuildHubView(onlineRoot.transform);
        BuildLobbyView(onlineRoot.transform);
        BuildOnlineGameView(onlineRoot.transform);
        BuildCollapsibleServerDrawer(onlineRoot.transform);
    }

    private void BuildCollapsibleServerDrawer(Transform parent)
    {
        serverSettingsDrawer = CreateCard(parent, "ServerCardDrawer", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(966f, 376f));
        CreateOutline(serverSettingsDrawer.transform, new Color(0.95f, 0.74f, 0.24f, 0.75f));
        RectTransform dRect = serverSettingsDrawer.GetComponent<RectTransform>();
        dRect.anchorMin = new Vector2(0.5f, 1f);
        dRect.anchorMax = new Vector2(0.5f, 1f);
        dRect.pivot = new Vector2(0.5f, 1f);
        dRect.anchoredPosition = new Vector2(0f, -112f);

        CreateIcon(serverSettingsDrawer.transform, "SrvGlobe", RoatanVisualAssets.IconGlobeSprite, RoatanVisualAssets.IslandGold, new Vector2(-216f, 150f), new Vector2(32f, 32f));
        CreateText(serverSettingsDrawer.transform, "ServerHdr", "SERVER URL & PRESETS", 26, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(16f, 150f), new Vector2(460f, 40f));

        RoatanServerPreset[] presets = { RoatanServerPreset.Production, RoatanServerPreset.CustomTunnel, RoatanServerPreset.Localhost };
        string[] presetLabels = { "Production", "Tunnel", "Localhost" };
        float[] presetXs = { -302f, 0f, 302f };
        for (int i = 0; i < presets.Length; i++)
        {
            RoatanServerPreset capturedPreset = presets[i];
            Button pBtn = CreatePillButton(serverSettingsDrawer.transform, $"Preset_{capturedPreset}", presetLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(presetXs[i], 82f), new Vector2(286f, 62f), 25, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                SelectServerPresetInAuthView(capturedPreset);
            });
            CreateOutline(pBtn.transform, new Color(0.32f, 0.44f, 0.56f, 0.45f));
            serverPresetBtns[capturedPreset] = pBtn.GetComponent<Image>();
        }

        string savedUrl = GetSavedServerUrl();
        activeServerPreset = GetSavedPreset();

        serverUrlInput = CreateInputField(serverSettingsDrawer.transform, "ServerUrlInput", "https://your-tunnel.trycloudflare.com", savedUrl, new Vector2(0f, 2f), new Vector2(900f, 72f));
        serverUrlInput.onValueChanged.AddListener(OnAuthServerUrlChanged);

        serverEndpointPreviewLabel = CreateText(serverSettingsDrawer.transform, "EndpointPreview", "", 21, FontStyles.Italic, new Color(0.75f, 0.92f, 0.96f), new Vector2(0f, -54f), new Vector2(890f, 34f));

        Button connBtn = CreatePillButton(serverSettingsDrawer.transform, "BtnConnect", "Connect / Retry", RoatanVisualAssets.VibrantGreen, new Vector2(-128f, -124f), new Vector2(480f, 70f), 27, AttemptServerConnect);
        connectBtnLabel = connBtn.GetComponentInChildren<TMP_Text>();

        CreatePillButton(serverSettingsDrawer.transform, "BtnCloseServerDrawer", "Done", RoatanVisualAssets.InactiveSlate, new Vector2(276f, -124f), new Vector2(236f, 70f), 27, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SetServerSettingsExpanded(false);
        });

        SyncServerEndpointFieldsFromPrefs();
        SetServerSettingsExpanded(false);
    }

    private void SetServerSettingsExpanded(bool expanded)
    {
        serverSettingsExpanded = expanded;
        if (serverSettingsDrawer != null)
        {
            serverSettingsDrawer.SetActive(expanded);
            if (expanded) serverSettingsDrawer.transform.SetAsLastSibling();
        }
        if (editServerPillBtnLabel != null)
        {
            editServerPillBtnLabel.text = expanded ? "Close" : "Edit";
        }
    }

    private void BuildAuthView(Transform parent)
    {
        authView = CreateStretchPanel(parent, "AuthView", Color.clear);

        // High-Contrast Enlarged Sign In / Create Account Modal Card with Gold Frame
        GameObject formCard = CreateCard(authView.transform, "AuthFormCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, -12f), new Vector2(968f, 1516f));
        CreateOutline(formCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.90f));

        Button tabIn = CreatePillButton(formCard.transform, "TabSignIn", "Sign In", RoatanVisualAssets.DarkTealButton, new Vector2(-224f, 616f), new Vector2(436f, 86f), 33, () => SelectAuthTab(true));
        CreateOutline(tabIn.transform, new Color(0.24f, 0.62f, 0.68f, 0.65f));
        signInTabImg = tabIn.GetComponent<Image>();
        signInTabLabel = tabIn.GetComponentInChildren<TMP_Text>();

        Button tabReg = CreatePillButton(formCard.transform, "TabRegister", "Create Account", RoatanVisualAssets.InactiveSlate, new Vector2(224f, 616f), new Vector2(436f, 86f), 32, () => SelectAuthTab(false));
        CreateOutline(tabReg.transform, new Color(0.24f, 0.44f, 0.56f, 0.45f));
        registerTabImg = tabReg.GetComponent<Image>();
        registerTabLabel = tabReg.GetComponentInChildren<TMP_Text>();

        // Dedicated Inline Error Banner (replaces cryptic server errors)
        authErrorBannerObj = CreateCard(formCard.transform, "AuthErrorBanner", new Color(0.64f, 0.16f, 0.16f, 0.98f), new Vector2(0f, 520f), new Vector2(880f, 88f));
        authErrorBannerText = CreateText(authErrorBannerObj.transform, "ErrText", "", 22, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(840f, 76f));
        authErrorBannerObj.SetActive(false);

        // Sign In Panel
        signInPanel = CreateStretchPanel(formCard.transform, "SignInPanel", Color.clear);
        CreateFieldTitle(signInPanel.transform, "SignInUserTitle", "Username or Email", new Vector2(0f, 434f));
        loginUserInput = CreateIconInputField(signInPanel.transform, "LoginUser", "Enter username or email", "", new Vector2(0f, 360f), new Vector2(880f, 94f), RoatanVisualAssets.IconUserSprite);
        loginUserInput.onValueChanged.AddListener(_ => ClearAuthError());

        CreateFieldTitle(signInPanel.transform, "SignInPassTitle", "Password", new Vector2(0f, 256f));
        loginPassInput = CreateIconInputField(signInPanel.transform, "LoginPass", "Enter password", "", new Vector2(-88f, 182f), new Vector2(704f, 94f), RoatanVisualAssets.IconLockSprite, isPassword: true);
        loginPassInput.onValueChanged.AddListener(_ => ClearAuthError());
        Button loginShowBtn = CreatePillButton(signInPanel.transform, "BtnLoginShowPass", "", RoatanVisualAssets.DarkTealButton, new Vector2(360f, 182f), new Vector2(160f, 94f), 25, ToggleLoginPasswordVisibility);
        CreateOutline(loginShowBtn.transform, new Color(0.28f, 0.56f, 0.64f, 0.55f));
        CreateIcon(loginShowBtn.transform, "ShowEye", RoatanVisualAssets.IconEyeSprite, new Color(0.84f, 0.94f, 0.98f, 0.92f), new Vector2(-46f, 0f), new Vector2(30f, 30f));
        loginShowPassLabel = CreateText(loginShowBtn.transform, "ShowTxt", "Show", 25, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(96f, 52f));
        loginShowPassLabel.raycastTarget = false;

        signInSubmitButton = CreatePillButton(signInPanel.transform, "BtnSubmitLogin", "Sign In", RoatanVisualAssets.VibrantGreen, new Vector2(0f, 42f), new Vector2(880f, 108f), 40, SubmitLogin);
        CreateOutline(signInSubmitButton.transform, new Color(0.45f, 0.92f, 0.62f, 0.50f));
        signInSubmitLabel = signInSubmitButton.GetComponentInChildren<TMP_Text>();

        // Register Panel (with clear gold field titles, icons, Show/Hide toggle, and live password checklist)
        registerPanel = CreateStretchPanel(formCard.transform, "RegisterPanel", Color.clear);
        CreateFieldTitle(registerPanel.transform, "RegEmailTitle", "Email Address", new Vector2(0f, 456f));
        regEmailInput = CreateIconInputField(registerPanel.transform, "RegEmail", "you@example.com", "", new Vector2(0f, 396f), new Vector2(880f, 76f), RoatanVisualAssets.IconUserSprite);
        regEmailInput.onValueChanged.AddListener(_ => ClearAuthError());

        CreateFieldTitle(registerPanel.transform, "RegUserTitle", "Username", new Vector2(0f, 326f));
        regUserInput = CreateIconInputField(registerPanel.transform, "RegUser", "3–16 letters or numbers", "", new Vector2(0f, 266f), new Vector2(880f, 76f), RoatanVisualAssets.IconUserSprite);
        regUserInput.onValueChanged.AddListener(_ => ClearAuthError());

        CreateFieldTitle(registerPanel.transform, "RegPassTitle", "Password", new Vector2(0f, 196f));
        regPassInput = CreateIconInputField(registerPanel.transform, "RegPass", "Create a strong password", "", new Vector2(-88f, 136f), new Vector2(704f, 76f), RoatanVisualAssets.IconLockSprite, isPassword: true);
        regPassInput.onValueChanged.AddListener(val =>
        {
            ClearAuthError();
            UpdatePasswordChecklist(val);
        });
        Button regShowBtn = CreatePillButton(registerPanel.transform, "BtnRegShowPass", "", RoatanVisualAssets.DarkTealButton, new Vector2(360f, 136f), new Vector2(160f, 76f), 24, ToggleRegisterPasswordVisibility);
        CreateOutline(regShowBtn.transform, new Color(0.28f, 0.56f, 0.64f, 0.55f));
        CreateIcon(regShowBtn.transform, "RegEye", RoatanVisualAssets.IconEyeSprite, new Color(0.84f, 0.94f, 0.98f, 0.92f), new Vector2(-46f, 0f), new Vector2(28f, 28f));
        regShowPassLabel = CreateText(regShowBtn.transform, "ShowTxt", "Show", 24, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(96f, 48f));
        regShowPassLabel.raycastTarget = false;

        // Compact Live Password Requirement Checklist (turns green as each rule is satisfied)
        GameObject checkCard = CreateCard(registerPanel.transform, "PasswordChecklist", RoatanVisualAssets.DeepNavyField, new Vector2(0f, 52f), new Vector2(880f, 68f));
        passRuleLenLabel = CreateText(checkCard.transform, "RuleLen", "○ 8+ chars", 20, FontStyles.Bold, new Color(0.70f, 0.80f, 0.84f), new Vector2(-290f, 0f), new Vector2(240f, 46f));
        passRuleCapLabel = CreateText(checkCard.transform, "RuleCap", "○ 1 Capital (A-Z)", 20, FontStyles.Bold, new Color(0.70f, 0.80f, 0.84f), new Vector2(-28f, 0f), new Vector2(256f, 46f));
        passRuleNumSymLabel = CreateText(checkCard.transform, "RuleNumSym", "○ 1 Number / !@#$%", 20, FontStyles.Bold, new Color(0.70f, 0.80f, 0.84f), new Vector2(272f, 0f), new Vector2(296f, 46f));

        CreateFieldTitle(registerPanel.transform, "RegBirthTitle", "Date of Birth (MM/DD/YYYY)", new Vector2(0f, -18f));
        regBirthInput = CreateInputField(registerPanel.transform, "RegBirth", "MM/DD/YYYY", "", new Vector2(0f, -78f), new Vector2(880f, 74f));
        regBirthInput.onValueChanged.AddListener(_ => ClearAuthError());

        registerSubmitButton = CreatePillButton(registerPanel.transform, "BtnSubmitReg", "Create Account", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -184f), new Vector2(880f, 94f), 36, SubmitRegister);
        registerSubmitLabel = registerSubmitButton.GetComponentInChildren<TMP_Text>();

        // Social Sign-In Buttons (Full-Width Continue with Google & Continue with Facebook)
        CreateText(formCard.transform, "SocialDivider", "────────   OR CONTINUE WITH   ────────", 23, FontStyles.Bold, new Color(0.76f, 0.88f, 0.92f), new Vector2(0f, -302f), new Vector2(880f, 38f));

        googleAuthButton = CreatePillButton(formCard.transform, "BtnGoogleAuth", "", new Color(0.98f, 0.98f, 0.99f, 1f), new Vector2(0f, -396f), new Vector2(880f, 92f), 31, () => SubmitSocialAuth("Google"));
        CreateIcon(googleAuthButton.transform, "GoogleIcon", RoatanVisualAssets.IconGoogleSprite, Color.white, new Vector2(-196f, 0f), new Vector2(44f, 44f));
        TMP_Text googleLbl = CreateText(googleAuthButton.transform, "GoogleTxt", "Continue with Google", 32, FontStyles.Bold, new Color(0.08f, 0.11f, 0.15f, 1f), new Vector2(28f, 0f), new Vector2(440f, 64f));
        googleLbl.raycastTarget = false;

        facebookAuthButton = CreatePillButton(formCard.transform, "BtnFacebookAuth", "", new Color(0.094f, 0.467f, 0.949f, 1f), new Vector2(0f, -504f), new Vector2(880f, 92f), 31, () => SubmitSocialAuth("Facebook"));
        CreateIcon(facebookAuthButton.transform, "FacebookIcon", RoatanVisualAssets.IconFacebookSprite, Color.white, new Vector2(-212f, 0f), new Vector2(44f, 44f));
        TMP_Text fbLbl = CreateText(facebookAuthButton.transform, "FacebookTxt", "Continue with Facebook", 32, FontStyles.Bold, Color.white, new Vector2(28f, 0f), new Vector2(460f, 64f));
        fbLbl.raycastTarget = false;

        // Prominent High-Contrast "Continue as Guest" Button + Incognito Subtitle
        guestAuthButton = CreatePillButton(formCard.transform, "BtnGuestAuth", "", RoatanVisualAssets.BrightGold, new Vector2(0f, -622f), new Vector2(880f, 96f), 32, SubmitGuestLogin);
        CreateOutline(guestAuthButton.transform, new Color(1f, 0.92f, 0.62f, 0.92f));
        CreateIcon(guestAuthButton.transform, "GuestUserIcon", RoatanVisualAssets.IconUserSprite, new Color(0.06f, 0.10f, 0.15f, 1f), new Vector2(-186f, 0f), new Vector2(40f, 40f));
        TMP_Text guestLbl = CreateText(guestAuthButton.transform, "GuestTxt", "Continue as Guest", 33, FontStyles.Bold, new Color(0.06f, 0.10f, 0.15f, 1f), new Vector2(24f, 0f), new Vector2(420f, 62f));
        guestLbl.raycastTarget = false;

        TMP_Text guestSubtitle = CreateText(formCard.transform, "GuestSubtitle", "Instant play • No progress or ranking saved", 21, FontStyles.Italic, new Color(0.79f, 0.91f, 0.95f, 0.95f), new Vector2(0f, -692f), new Vector2(880f, 36f));
        guestSubtitle.raycastTarget = false;

        UpdatePasswordChecklist(string.Empty);
        SelectAuthTab(isSignIn: true);
    }

    private void BuildHubView(Transform parent)
    {
        hubView = CreateStretchPanel(parent, "HubView", Color.clear);

        // Enlarged Gold-Rimmed Profile Strip
        GameObject profileBar = CreateCard(hubView.transform, "HubProfileCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, 706f), new Vector2(972f, 108f));
        CreateOutline(profileBar.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f));
        GameObject hubAvObj = new GameObject("HubAvatar");
        hubAvObj.transform.SetParent(profileBar.transform, false);
        RectTransform hubAvRect = hubAvObj.AddComponent<RectTransform>();
        hubAvRect.anchoredPosition = new Vector2(-426f, 0f);
        hubAvRect.sizeDelta = new Vector2(78f, 78f);
        hubAvatarImg = hubAvObj.AddComponent<Image>();
        hubAvatarImg.raycastTarget = true;
        CreateCircleRing(hubAvObj.transform, RoatanVisualAssets.BrightGold, 8f);
        Button hubAvBtn = hubAvObj.AddComponent<Button>();
        hubAvBtn.targetGraphic = hubAvatarImg;
        hubAvBtn.onClick.AddListener(OpenProfileModal);
        hubAvatarInitialsLabel = CreateText(hubAvObj.transform, "Init", "?", 30, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(68f, 52f));
        hubAvatarInitialsLabel.raycastTarget = false;

        hubWelcomeLabel = CreateText(profileBar.transform, "HubWelcome", "Online Player", 27, FontStyles.Bold, Color.white, new Vector2(-148f, 0f), new Vector2(448f, 84f));
        hubWelcomeLabel.alignment = TextAlignmentOptions.MidlineLeft;
        Button profileBtn = CreatePillButton(profileBar.transform, "BtnOpenProfile", "Profile", RoatanVisualAssets.BrightLagoon, new Vector2(174f, 0f), new Vector2(174f, 70f), 26, OpenProfileModal);
        hubProfileBtnObj = profileBtn.gameObject;
        Button outBtn = CreatePillButton(profileBar.transform, "BtnSignOut", "Sign Out", new Color(0.76f, 0.16f, 0.18f, 1f), new Vector2(372f, 0f), new Vector2(198f, 70f), 26, SubmitLogout);
        hubSignOutBtnObj = outBtn.gameObject;
        signOutBtnLabel = outBtn.GetComponentInChildren<TMP_Text>();

        // Guest-only Upgrade ("Sign Up / Sign In") + "Exit Guest" Controls (shown instead of Sign Out when in Guest Mode)
        Button guestUpgradeBtn = CreatePillButton(profileBar.transform, "BtnGuestUpgrade", "Sign Up / Sign In", RoatanVisualAssets.VibrantGreen, new Vector2(150f, 0f), new Vector2(252f, 70f), 23, () => UpgradeGuestToAccount(openRegisterTab: true));
        CreateOutline(guestUpgradeBtn.transform, new Color(0.45f, 0.94f, 0.64f, 0.65f));
        hubGuestUpgradeBtnObj = guestUpgradeBtn.gameObject;
        hubGuestUpgradeBtnObj.SetActive(false);

        Button guestExitBtn = CreatePillButton(profileBar.transform, "BtnExitGuest", "Exit Guest", new Color(0.76f, 0.16f, 0.18f, 1f), new Vector2(380f, 0f), new Vector2(182f, 70f), 23, SubmitLogout);
        hubGuestExitBtnObj = guestExitBtn.gameObject;
        hubGuestExitBtnObj.SetActive(false);

        // Full-Width Tall Gold Quick Ranked Match Button
        quickRankedBtn = CreatePillButton(hubView.transform, "BtnQuickRanked", "Quick Ranked Match", RoatanVisualAssets.BrightGold, new Vector2(0f, 590f), new Vector2(972f, 94f), 38, RequestQuickRanked);
        quickRankedBtnImg = quickRankedBtn.GetComponent<Image>();
        quickRankedOutlineImg = CreateOutline(quickRankedBtn.transform, new Color(1f, 0.90f, 0.52f, 0.80f));
        quickRankedLabel = quickRankedBtn.GetComponentInChildren<TMP_Text>();
        quickRankedLabel.color = new Color(0.06f, 0.10f, 0.14f, 1f);

        // Compact Create Table Card (Mode Pills, Board Layout Style, Host Timers, Sliders Icon & Private Table Code Row)
        GameObject createCard = CreateCard(hubView.transform, "CreateTableCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, 250f), new Vector2(972f, 584f));
        createTableCardObj = createCard;
        CreateOutline(createCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.80f));

        CreateText(createCard.transform, "CreateHdr", "Create Table", 30, FontStyles.Bold, Color.white, new Vector2(-286f, 254f), new Vector2(340f, 44f)).alignment = TextAlignmentOptions.MidlineLeft;
        createLobbyNameInput = CreateInputField(createCard.transform, "TableNameInput", "New Table Name", "Roatan Table", new Vector2(176f, 254f), new Vector2(560f, 48f));

        // Game Variant Row (Block | Draw)
        TableStyle[] styles = { TableStyle.BLOCK, TableStyle.DRAW };
        string[] styleLabels = { "Block (Cerrado)", "Classic Draw" };
        float[] styleXs = { -232f, 232f };
        for (int i = 0; i < styles.Length; i++)
        {
            TableStyle st = styles[i];
            Button sb = CreatePillButton(createCard.transform, $"Style_{st}", styleLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(styleXs[i], 192f), new Vector2(448f, 54f), 25, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                createTableStyle = st;
                RefreshCreateLobbySelections();
            });
            CreateOutline(sb.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
            createTableStyleBtns[st] = sb.GetComponent<Image>();
        }

        // Match Format Row (Six-Lov 2v2 | Two-Best | Cut-Throat)
        MatchFormat[] formats = { MatchFormat.SIX_LOV, MatchFormat.TWO_BEST, MatchFormat.CUT_THROAT };
        string[] formatLabels = { "Six-Lov (2v2)", "Two-Best", "Cut-Throat" };
        float[] fmtXs = { -306f, 0f, 306f };
        for (int i = 0; i < formats.Length; i++)
        {
            MatchFormat mf = formats[i];
            Button fb = CreatePillButton(createCard.transform, $"Fmt_{mf}", formatLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(fmtXs[i], 130f), new Vector2(294f, 54f), 24, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                createMatchFormat = mf;
                RefreshCreateLobbySelections();
            });
            CreateOutline(fb.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
            createMatchFormatBtns[mf] = fb.GetComponent<Image>();
        }

        // Player Count / 1-1 Playoff Row with Sliders Icon
        int[] maxChoices = { 2, 3, 4 };
        float[] xs = { -306f, 0f, 306f };
        for (int i = 0; i < maxChoices.Length; i++)
        {
            int count = maxChoices[i];
            Button b = CreatePillButton(createCard.transform, $"MaxP_{count}", $"{count} Players", RoatanVisualAssets.InactiveSlate, new Vector2(xs[i], 68f), new Vector2(294f, 54f), 23, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                createLobbyMaxPlayers = count;
                RefreshCreateLobbySelections();
            });
            CreateOutline(b.transform, new Color(0.32f, 0.44f, 0.56f, 0.50f));
            createMaxPlayerBtns[count] = b.GetComponent<Image>();
            createMaxPlayerObjs[count] = b.gameObject;
        }

        createOneOnePlayoffBtn = CreatePillButton(createCard.transform, "BtnOnlineOneOne", "", RoatanVisualAssets.InactiveSlate, new Vector2(0f, 68f), new Vector2(912f, 54f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            createOneOnePlayoff = !createOneOnePlayoff;
            RefreshCreateLobbySelections();
        });
        CreateOutline(createOneOnePlayoffBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
        createOneOnePlayoffImg = createOneOnePlayoffBtn.GetComponent<Image>();
        createOneOnePlayoffLabel = CreateText(createOneOnePlayoffBtn.transform, "OneOneTxt", "4P (2v2 Partners)  •  1-1 Playoff: OFF", 24, FontStyles.Bold, Color.white, new Vector2(-36f, 0f), new Vector2(780f, 44f));
        createOneOnePlayoffLabel.alignment = TextAlignmentOptions.MidlineLeft;
        createOneOnePlayoffLabel.raycastTarget = false;
        CreateIcon(createOneOnePlayoffBtn.transform, "SlidersIco", RoatanVisualAssets.IconSlidersSprite, Color.white, new Vector2(414f, 0f), new Vector2(36f, 36f));

        // Table Style Row (Horizontal [Default] | Vertical) — locked when match starts
        GameObject boardStyleRow = CreateCard(createCard.transform, "CreateTableStyleRow", RoatanVisualAssets.DeepNavyField, new Vector2(0f, 6f), new Vector2(912f, 54f));
        CreateOutline(boardStyleRow.transform, new Color(0.28f, 0.46f, 0.58f, 0.52f));
        TMP_Text btsLbl = CreateText(boardStyleRow.transform, "TableStyleLbl", "Table Style:", 22, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-334f, 0f), new Vector2(210f, 42f));
        btsLbl.alignment = TextAlignmentOptions.MidlineLeft;
        RoatanTableStyle[] boardStyles = { RoatanTableStyle.Horizontal, RoatanTableStyle.Vertical };
        string[] boardStyleLabels = { "Horizontal", "Vertical" };
        float[] boardStyleXs = { -58f, 276f };
        for (int i = 0; i < boardStyles.Length; i++)
        {
            RoatanTableStyle capturedBoardStyle = boardStyles[i];
            Button bsb = CreatePillButton(boardStyleRow.transform, $"CreateBoardStyle_{capturedBoardStyle}", boardStyleLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(boardStyleXs[i], 0f), new Vector2(316f, 42f), 22, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (capturedBoardStyle == RoatanTableStyle.Vertical &&
                    !CheckOnlineFeatureOrShowPremium(
                        RoatanRemoteConfigManager.FeatureVerticalTableStyle,
                        "Vertical Table Style",
                        "Vertical Table Style requires Roatán Domino Premium."))
                {
                    return;
                }
                createBoardTableStyle = capturedBoardStyle;
                RefreshCreateLobbySelections();
            });
            CreateOutline(bsb.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
            createBoardTableStyleBtns[capturedBoardStyle] = bsb.GetComponent<Image>();
            if (capturedBoardStyle == RoatanTableStyle.Vertical)
            {
                createVerticalStyleBtnObj = bsb.gameObject;
                createVerticalStyleProBadgeObj = CreateOnlineGoldProBadge(bsb.transform, new Vector2(114f, 0f));
                createVerticalStyleProBadgeObj.SetActive(false);
            }
        }

        // Host Turn Timer (5s–60s, 5s steps) + Auto-Skip Timer (0s–30s, 5s steps) Row
        GameObject turnTimerBox = CreateCard(createCard.transform, "CreateTurnTimerBox", RoatanVisualAssets.DeepNavyField, new Vector2(-232f, -58f), new Vector2(448f, 56f));
        CreateOutline(turnTimerBox.transform, new Color(0.28f, 0.46f, 0.58f, 0.52f));
        TMP_Text turnLbl = CreateText(turnTimerBox.transform, "TurnLbl", "Turn:", 22, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-168f, 0f), new Vector2(96f, 44f));
        turnLbl.alignment = TextAlignmentOptions.MidlineLeft;
        Button turnMinusBtn = CreatePillButton(turnTimerBox.transform, "BtnTurnMinus", "-", RoatanVisualAssets.DarkTealButton, new Vector2(-62f, 0f), new Vector2(62f, 44f), 30, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            createTurnTimerSeconds = MatchTimingConfig.NormalizeOnlineTurnTimer(createTurnTimerSeconds - MatchTimingConfig.TimerStepSeconds);
            RefreshCreateLobbySelections();
        });
        CreateOutline(turnMinusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        createTurnTimerValueLabel = CreateText(turnTimerBox.transform, "TurnVal", "15s", 24, FontStyles.Bold, Color.white, new Vector2(42f, 0f), new Vector2(126f, 44f));
        Button turnPlusBtn = CreatePillButton(turnTimerBox.transform, "BtnTurnPlus", "+", RoatanVisualAssets.DarkTealButton, new Vector2(150f, 0f), new Vector2(62f, 44f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            createTurnTimerSeconds = MatchTimingConfig.NormalizeOnlineTurnTimer(createTurnTimerSeconds + MatchTimingConfig.TimerStepSeconds);
            RefreshCreateLobbySelections();
        });
        CreateOutline(turnPlusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));

        GameObject skipTimerBox = CreateCard(createCard.transform, "CreateAutoSkipBox", RoatanVisualAssets.DeepNavyField, new Vector2(232f, -58f), new Vector2(448f, 56f));
        CreateOutline(skipTimerBox.transform, new Color(0.28f, 0.46f, 0.58f, 0.52f));
        TMP_Text skipLbl = CreateText(skipTimerBox.transform, "SkipLbl", "Skip:", 22, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-168f, 0f), new Vector2(96f, 44f));
        skipLbl.alignment = TextAlignmentOptions.MidlineLeft;
        Button skipMinusBtn = CreatePillButton(skipTimerBox.transform, "BtnSkipMinus", "-", RoatanVisualAssets.DarkTealButton, new Vector2(-62f, 0f), new Vector2(62f, 44f), 30, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            createAutoSkipSeconds = MatchTimingConfig.NormalizeAutoSkipSeconds(createAutoSkipSeconds - MatchTimingConfig.TimerStepSeconds);
            RefreshCreateLobbySelections();
        });
        CreateOutline(skipMinusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        createAutoSkipValueLabel = CreateText(skipTimerBox.transform, "SkipVal", "5s", 23, FontStyles.Bold, Color.white, new Vector2(42f, 0f), new Vector2(130f, 44f));
        createAutoSkipValueLabel.enableWordWrapping = false;
        createAutoSkipValueLabel.enableAutoSizing = true;
        createAutoSkipValueLabel.fontSizeMin = 17;
        createAutoSkipValueLabel.fontSizeMax = 23;
        Button skipPlusBtn = CreatePillButton(skipTimerBox.transform, "BtnSkipPlus", "+", RoatanVisualAssets.DarkTealButton, new Vector2(150f, 0f), new Vector2(62f, 44f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            createAutoSkipSeconds = MatchTimingConfig.NormalizeAutoSkipSeconds(createAutoSkipSeconds + MatchTimingConfig.TimerStepSeconds);
            RefreshCreateLobbySelections();
        });
        CreateOutline(skipPlusBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));

        Button createBtn = CreatePillButton(createCard.transform, "BtnCreateTable", "Create Table", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -134f), new Vector2(912f, 68f), 31, RequestCreateLobby);
        CreateOutline(createBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.70f));
        createLobbyBtnLabel = createBtn.GetComponentInChildren<TMP_Text>();
        createTableProBadgeObj = CreateOnlineGoldProBadge(createBtn.transform, new Vector2(390f, 0f));
        createTableProBadgeObj.SetActive(false);

        // Private Table Code + Join Code Row integrated at bottom of Create Table Card
        joinCodeInput = CreateInputField(createCard.transform, "JoinCodeInput", "Private Table Code", "", new Vector2(-156f, -218f), new Vector2(598f, 64f));
        Button codeBtn = CreatePillButton(createCard.transform, "BtnJoinCode", "Join Code", RoatanVisualAssets.BrightLagoon, new Vector2(304f, -218f), new Vector2(302f, 64f), 27, RequestJoinByCode);
        joinCodeBtnLabel = codeBtn.GetComponentInChildren<TMP_Text>();
        joinCodeProBadgeObj = CreateOnlineGoldProBadge(codeBtn.transform, new Vector2(106f, 24f));
        joinCodeProBadgeObj.SetActive(false);

        RefreshCreateLobbySelections();

        // Expanded Browser Card: Icon-Driven Navigation Bar (Tables | Players | Ranks | Teams | Chat | Refresh)
        GameObject listCard = CreateCard(hubView.transform, "TablesBrowserCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, -460f), new Vector2(972f, 780f));
        CreateOutline(listCard.transform, new Color(0.28f, 0.46f, 0.58f, 0.50f));

        const float tabY = 355f;
        const float tabH = 84f;

        CreateNavTabButton(listCard.transform, "TabPublicTables", "Tables", RoatanVisualAssets.IconGridTableSprite, RoatanVisualAssets.BrightLagoon, new Vector2(-400f, tabY), new Vector2(146f, tabH), 20, () => SelectHubBrowserTab(HubBrowserTab.Tables), out hubTablesTabImg, out hubTablesTabIconImg, out hubTablesTabLabel);

        CreateNavTabButton(listCard.transform, "TabPlayersRoster", "Players (0)", RoatanVisualAssets.IconPeopleSprite, RoatanVisualAssets.InactiveSlate, new Vector2(-232f, tabY), new Vector2(176f, tabH), 19, () => SelectHubBrowserTab(HubBrowserTab.Players), out hubPlayersTabImg, out hubPlayersTabIconImg, out hubPlayersTabLabel);

        CreateNavTabButton(listCard.transform, "TabLeaderboard", "Ranks", RoatanVisualAssets.IconTrophySprite, RoatanVisualAssets.InactiveSlate, new Vector2(-64f, tabY), new Vector2(146f, tabH), 20, () => SelectHubBrowserTab(HubBrowserTab.Leaderboard), out hubLeaderboardTabImg, out hubLeaderboardTabIconImg, out hubLeaderboardTabLabel);

        Button teamsTabBtn = CreateNavTabButton(listCard.transform, "TabTeams", "Teams", RoatanVisualAssets.IconShieldSprite, RoatanVisualAssets.InactiveSlate, new Vector2(90f, tabY), new Vector2(148f, tabH), 20, () => SelectHubBrowserTab(HubBrowserTab.Teams), out hubTeamsTabImg, out hubTeamsTabIconImg, out hubTeamsTabLabel);
        hubTeamsTabObj = teamsTabBtn.gameObject;
        hubTeamsPendingBadgeObj = CreateExclamationBadge(teamsTabBtn.transform, "TeamsPendingBadge", RoatanVisualAssets.NotificationGold, new Vector2(1f, 1f), new Vector2(-6f, -4f), 26f);
        hubTeamsPendingBadgeObj.SetActive(false);
        hubTeamsProBadgeObj = CreateOnlineGoldProBadge(teamsTabBtn.transform, new Vector2(32f, 30f));
        hubTeamsProBadgeObj.SetActive(false);

        Button chatTabBtn = CreateNavTabButton(listCard.transform, "TabSocialChat", "Chat", RoatanVisualAssets.IconChatSprite, RoatanVisualAssets.InactiveSlate, new Vector2(244f, tabY), new Vector2(146f, tabH), 20, () => SelectHubBrowserTab(HubBrowserTab.Chat), out hubChatTabImg, out hubChatTabIconImg, out hubChatTabLabel);
        hubChatBellBadgeObj = CreateChatBellBadge(chatTabBtn.transform, out hubChatBellGlowImg, out hubChatBellIconImg);
        hubChatBellBadgeObj.SetActive(false);

        CreateNavTabButton(listCard.transform, "BtnRefreshTables", "Refresh", RoatanVisualAssets.IconRefreshSprite, new Color(0.09f, 0.28f, 0.36f, 1f), new Vector2(398f, tabY), new Vector2(146f, tabH), 20, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RequestLobbiesList();
            RequestPlayerRoster();
            RequestLeaderboard();
            RequestTeamLeaderboard();
            RequestMyTeam();
            RequestTeamsList();
            RequestOpenTeamChallenges();
            RequestChatHistories();
        }, out _, out hubRefreshTabIconImg, out refreshLobbiesBtnLabel);

        hubTablesScrollObj = CreateVerticalScrollList(listCard.transform, "TablesScroll", new Vector2(20f, 18f), new Vector2(-20f, -110f), out lobbiesListContent);
        hubPlayersScrollObj = CreateVerticalScrollList(listCard.transform, "PlayersScroll", new Vector2(20f, 18f), new Vector2(-20f, -110f), out playersRosterContent);
        hubTeamsScrollObj = CreateVerticalScrollList(listCard.transform, "TeamsScroll", new Vector2(20f, 18f), new Vector2(-20f, -110f), out teamsContentRoot);

        // Chat Tab View: Enlarged Team Chat | Direct Messages + ! Badges + Thread Chips + Scrollable Bubbles + Tall Compose Bar
        hubChatViewObj = new GameObject("SocialChatView");
        hubChatViewObj.transform.SetParent(listCard.transform, false);
        RectTransform chatRootRect = hubChatViewObj.AddComponent<RectTransform>();
        chatRootRect.anchorMin = Vector2.zero;
        chatRootRect.anchorMax = Vector2.one;
        chatRootRect.offsetMin = new Vector2(20f, 18f);
        chatRootRect.offsetMax = new Vector2(-20f, -110f);

        Button chatTeamBtn = CreatePillButton(hubChatViewObj.transform, "BtnChatTeamChannel", "Team Chat", RoatanVisualAssets.VibrantGreen, Vector2.zero, new Vector2(452f, 58f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SelectChatChannel(showDirectMessages: false);
        });
        RectTransform ctbRect = chatTeamBtn.GetComponent<RectTransform>();
        ctbRect.anchorMin = new Vector2(0.5f, 1f);
        ctbRect.anchorMax = new Vector2(0.5f, 1f);
        ctbRect.pivot = new Vector2(0.5f, 0.5f);
        ctbRect.anchoredPosition = new Vector2(-232f, -30f);
        chatTeamSubTabImg = chatTeamBtn.GetComponent<Image>();
        chatTeamSubTabLabel = chatTeamBtn.GetComponentInChildren<TMP_Text>();
        chatTeamUnreadBadgeObj = CreateExclamationBadge(chatTeamBtn.transform, "TeamChatUnreadBadge", RoatanVisualAssets.NotificationCoral, new Vector2(1f, 1f), new Vector2(-8f, -2f), 38f);
        chatTeamUnreadBadgeObj.SetActive(false);

        Button chatDmBtn = CreatePillButton(hubChatViewObj.transform, "BtnChatDmChannel", "Direct Messages", RoatanVisualAssets.InactiveSlate, Vector2.zero, new Vector2(452f, 58f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SelectChatChannel(showDirectMessages: true);
        });
        RectTransform cdbRect = chatDmBtn.GetComponent<RectTransform>();
        cdbRect.anchorMin = new Vector2(0.5f, 1f);
        cdbRect.anchorMax = new Vector2(0.5f, 1f);
        cdbRect.pivot = new Vector2(0.5f, 0.5f);
        cdbRect.anchoredPosition = new Vector2(232f, -30f);
        chatDmSubTabImg = chatDmBtn.GetComponent<Image>();
        chatDmSubTabLabel = chatDmBtn.GetComponentInChildren<TMP_Text>();
        chatDmUnreadBadgeObj = CreateExclamationBadge(chatDmBtn.transform, "DmUnreadBadge", RoatanVisualAssets.NotificationGold, new Vector2(1f, 1f), new Vector2(-8f, -2f), 38f);
        chatDmUnreadBadgeObj.SetActive(false);

        GameObject chatHdrBar = CreateCard(hubChatViewObj.transform, "ChatChannelHeader", RoatanVisualAssets.DeepNavyField, Vector2.zero, new Vector2(920f, 48f));
        RectTransform chbRect = chatHdrBar.GetComponent<RectTransform>();
        chbRect.anchorMin = new Vector2(0.5f, 1f);
        chbRect.anchorMax = new Vector2(0.5f, 1f);
        chbRect.pivot = new Vector2(0.5f, 0.5f);
        chbRect.anchoredPosition = new Vector2(0f, -92f);
        chatActiveChannelHeader = CreateText(chatHdrBar.transform, "HeaderTxt", "TEAM CHAT", 22, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(880f, 38f));
        chatActiveChannelHeader.alignment = TextAlignmentOptions.MidlineLeft;

        // Horizontal DM Partners Strip (visible only in Direct Messages mode)
        chatDmPartnersStripObj = CreateCard(hubChatViewObj.transform, "ChatDmPartnersStrip", new Color(0.05f, 0.14f, 0.21f, 0.94f), Vector2.zero, new Vector2(920f, 64f));
        RectTransform dpsRect = chatDmPartnersStripObj.GetComponent<RectTransform>();
        dpsRect.anchorMin = new Vector2(0.5f, 1f);
        dpsRect.anchorMax = new Vector2(0.5f, 1f);
        dpsRect.pivot = new Vector2(0.5f, 0.5f);
        dpsRect.anchoredPosition = new Vector2(0f, -154f);
        GameObject dmStripContentObj = new GameObject("DmPartnersContent");
        dmStripContentObj.transform.SetParent(chatDmPartnersStripObj.transform, false);
        chatDmPartnersContent = dmStripContentObj.AddComponent<RectTransform>();
        chatDmPartnersContent.anchorMin = Vector2.zero;
        chatDmPartnersContent.anchorMax = Vector2.one;
        chatDmPartnersContent.offsetMin = new Vector2(10f, 6f);
        chatDmPartnersContent.offsetMax = new Vector2(-10f, -6f);
        HorizontalLayoutGroup dmHlg = dmStripContentObj.AddComponent<HorizontalLayoutGroup>();
        dmHlg.spacing = 10f;
        dmHlg.childAlignment = TextAnchor.MiddleLeft;
        dmHlg.childControlWidth = false;
        dmHlg.childControlHeight = false;
        dmHlg.childForceExpandWidth = false;
        dmHlg.childForceExpandHeight = false;
        chatDmPartnersStripObj.SetActive(false);

        CreateVerticalScrollList(hubChatViewObj.transform, "ChatMessagesScroll", new Vector2(0f, 92f), new Vector2(0f, -190f), out chatMessagesListContent);

        GameObject composeBar = CreateCard(hubChatViewObj.transform, "ChatComposeBar", RoatanVisualAssets.DeepNavyField, Vector2.zero, new Vector2(920f, 84f));
        RectTransform compRect = composeBar.GetComponent<RectTransform>();
        compRect.anchorMin = new Vector2(0.5f, 0f);
        compRect.anchorMax = new Vector2(0.5f, 0f);
        compRect.pivot = new Vector2(0.5f, 0.5f);
        compRect.anchoredPosition = new Vector2(0f, 44f);
        CreateOutline(composeBar.transform, new Color(0.24f, 0.40f, 0.52f, 0.45f));
        chatComposeInput = CreateInputField(composeBar.transform, "ChatComposeInput", "Type a message...", "", new Vector2(-104f, 0f), new Vector2(686f, 66f));
        Button sendChatBtn = CreatePillButton(composeBar.transform, "BtnSendSocialChat", "", RoatanVisualAssets.VibrantGreen, new Vector2(348f, 0f), new Vector2(198f, 66f), 25, SubmitSocialChatMessage);
        CreateIcon(sendChatBtn.transform, "SendPlane", RoatanVisualAssets.IconPaperPlaneSprite, Color.white, new Vector2(-50f, 0f), new Vector2(30f, 30f));
        TMP_Text sendLbl = CreateText(sendChatBtn.transform, "SendTxt", "Send", 26, FontStyles.Bold, Color.white, new Vector2(20f, 0f), new Vector2(108f, 48f));
        sendLbl.raycastTarget = false;

        // Leaderboard Tab View: Enlarged Players | Teams Sub-Tabs + Highlighted Self Banner + Column Headers + Spacious Rows
        hubLeaderboardViewObj = new GameObject("LeaderboardView");
        hubLeaderboardViewObj.transform.SetParent(listCard.transform, false);
        RectTransform lbRootRect = hubLeaderboardViewObj.AddComponent<RectTransform>();
        lbRootRect.anchorMin = Vector2.zero;
        lbRootRect.anchorMax = Vector2.one;
        lbRootRect.offsetMin = new Vector2(20f, 18f);
        lbRootRect.offsetMax = new Vector2(-20f, -110f);

        GameObject lbToggleRow = new GameObject("LeaderboardSubToggle");
        lbToggleRow.transform.SetParent(hubLeaderboardViewObj.transform, false);
        RectTransform lbToggleRect = lbToggleRow.AddComponent<RectTransform>();
        lbToggleRect.anchorMin = new Vector2(0.5f, 1f);
        lbToggleRect.anchorMax = new Vector2(0.5f, 1f);
        lbToggleRect.pivot = new Vector2(0.5f, 1f);
        lbToggleRect.anchoredPosition = new Vector2(0f, 0f);
        lbToggleRect.sizeDelta = new Vector2(920f, 60f);

        Button lbPlayersBtn = CreatePillButton(lbToggleRow.transform, "BtnLbPlayers", "", RoatanVisualAssets.BrightGold, new Vector2(-232f, -30f), new Vector2(452f, 56f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SelectLeaderboardSubTab(showTeams: false);
        });
        CreateIcon(lbPlayersBtn.transform, "LbPIco", RoatanVisualAssets.IconPeopleSprite, new Color(0.08f, 0.12f, 0.16f, 0.90f), new Vector2(-92f, 0f), new Vector2(30f, 30f));
        lbPlayersSubTabImg = lbPlayersBtn.GetComponent<Image>();
        lbPlayersSubTabLabel = CreateText(lbPlayersBtn.transform, "LbPTxt", "Players", 26, FontStyles.Bold, new Color(0.08f, 0.10f, 0.12f, 1f), new Vector2(18f, 0f), new Vector2(200f, 44f));
        lbPlayersSubTabLabel.raycastTarget = false;

        Button lbTeamsBtn = CreatePillButton(lbToggleRow.transform, "BtnLbTeams", "", RoatanVisualAssets.InactiveSlate, new Vector2(232f, -30f), new Vector2(452f, 56f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            SelectLeaderboardSubTab(showTeams: true);
        });
        lbTeamsSubTabObj = lbTeamsBtn.gameObject;
        CreateIcon(lbTeamsBtn.transform, "LbTIco", RoatanVisualAssets.IconShieldSprite, Color.white, new Vector2(-88f, 0f), new Vector2(28f, 28f));
        lbTeamsSubTabImg = lbTeamsBtn.GetComponent<Image>();
        lbTeamsSubTabLabel = CreateText(lbTeamsBtn.transform, "LbTTxt", "Teams", 26, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(200f, 44f));
        lbTeamsSubTabLabel.raycastTarget = false;
        lbTeamsProBadgeObj = CreateOnlineGoldProBadge(lbTeamsBtn.transform, new Vector2(174f, 0f));
        lbTeamsProBadgeObj.SetActive(false);

        // --- Players Sub-View ---
        lbPlayersSubViewObj = new GameObject("PlayersLeaderboardSubView");
        lbPlayersSubViewObj.transform.SetParent(hubLeaderboardViewObj.transform, false);
        RectTransform lbpRect = lbPlayersSubViewObj.AddComponent<RectTransform>();
        lbpRect.anchorMin = Vector2.zero;
        lbpRect.anchorMax = Vector2.one;
        lbpRect.offsetMin = new Vector2(0f, 0f);
        lbpRect.offsetMax = new Vector2(0f, -68f);

        leaderboardSelfBannerCard = CreateCard(lbPlayersSubViewObj.transform, "LeaderboardSelfBanner", new Color(0.08f, 0.30f, 0.36f, 0.98f), Vector2.zero, new Vector2(920f, 108f));
        CreateOutline(leaderboardSelfBannerCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f));
        RectTransform selfRect = leaderboardSelfBannerCard.GetComponent<RectTransform>();
        selfRect.anchorMin = new Vector2(0.5f, 1f);
        selfRect.anchorMax = new Vector2(0.5f, 1f);
        selfRect.pivot = new Vector2(0.5f, 1f);
        selfRect.anchoredPosition = new Vector2(0f, 0f);

        leaderboardSelfRankLabel = CreateText(leaderboardSelfBannerCard.transform, "SelfRank", "#—", 30, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-416f, 0f), new Vector2(82f, 60f));
        GameObject selfAvObj = new GameObject("SelfAvatar");
        selfAvObj.transform.SetParent(leaderboardSelfBannerCard.transform, false);
        RectTransform selfAvRect = selfAvObj.AddComponent<RectTransform>();
        selfAvRect.anchoredPosition = new Vector2(-334f, 0f);
        selfAvRect.sizeDelta = new Vector2(68f, 68f);
        leaderboardSelfAvatarImg = selfAvObj.AddComponent<Image>();
        leaderboardSelfAvatarImg.raycastTarget = false;
        CreateCircleRing(selfAvObj.transform, RoatanVisualAssets.BrightGold, 6f);
        leaderboardSelfAvatarInitials = CreateText(selfAvObj.transform, "Init", "?", 24, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(58f, 44f));
        leaderboardSelfAvatarInitials.raycastTarget = false;

        leaderboardSelfNameTierLabel = CreateText(leaderboardSelfBannerCard.transform, "SelfNameTier", "Your Rank", 24, FontStyles.Bold, Color.white, new Vector2(-100f, 0f), new Vector2(376f, 84f));
        leaderboardSelfNameTierLabel.alignment = TextAlignmentOptions.MidlineLeft;
        leaderboardSelfStatsLabel = CreateText(leaderboardSelfBannerCard.transform, "SelfStats", "1000 Elo  •  0/0", 23, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(262f, 0f), new Vector2(368f, 78f));
        leaderboardSelfStatsLabel.alignment = TextAlignmentOptions.MidlineRight;

        GameObject colHdr = CreateCard(lbPlayersSubViewObj.transform, "LeaderboardColumns", RoatanVisualAssets.DeepNavyField, Vector2.zero, new Vector2(920f, 42f));
        RectTransform chRect = colHdr.GetComponent<RectTransform>();
        chRect.anchorMin = new Vector2(0.5f, 1f);
        chRect.anchorMax = new Vector2(0.5f, 1f);
        chRect.pivot = new Vector2(0.5f, 1f);
        chRect.anchoredPosition = new Vector2(0f, -116f);
        CreateText(colHdr.transform, "ColRank", "#", 20, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(-416f, 0f), new Vector2(68f, 34f));
        TMP_Text colPlayer = CreateText(colHdr.transform, "ColPlayer", "PLAYER / TIER", 19, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(-152f, 0f), new Vector2(332f, 34f));
        colPlayer.alignment = TextAlignmentOptions.MidlineLeft;
        CreateText(colHdr.transform, "ColElo", "ELO", 19, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(106f, 0f), new Vector2(98f, 34f));
        CreateText(colHdr.transform, "ColWL", "W/L", 19, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(214f, 0f), new Vector2(98f, 34f));
        CreateText(colHdr.transform, "ColAcc", "ACC %", 19, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(318f, 0f), new Vector2(98f, 34f));
        CreateText(colHdr.transform, "ColAst", "AST", 19, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(410f, 0f), new Vector2(78f, 34f));

        CreateVerticalScrollList(lbPlayersSubViewObj.transform, "LeaderboardScroll", new Vector2(0f, 0f), new Vector2(0f, -166f), out leaderboardListContent);

        // --- Teams Sub-View ---
        lbTeamsSubViewObj = new GameObject("TeamsLeaderboardSubView");
        lbTeamsSubViewObj.transform.SetParent(hubLeaderboardViewObj.transform, false);
        RectTransform lbtRect = lbTeamsSubViewObj.AddComponent<RectTransform>();
        lbtRect.anchorMin = Vector2.zero;
        lbtRect.anchorMax = Vector2.one;
        lbtRect.offsetMin = new Vector2(0f, 0f);
        lbtRect.offsetMax = new Vector2(0f, -68f);

        teamLeaderboardSelfCard = CreateCard(lbTeamsSubViewObj.transform, "TeamLeaderboardSelfBanner", new Color(0.08f, 0.29f, 0.32f, 0.98f), Vector2.zero, new Vector2(920f, 102f));
        CreateOutline(teamLeaderboardSelfCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.80f));
        RectTransform tSelfRect = teamLeaderboardSelfCard.GetComponent<RectTransform>();
        tSelfRect.anchorMin = new Vector2(0.5f, 1f);
        tSelfRect.anchorMax = new Vector2(0.5f, 1f);
        tSelfRect.pivot = new Vector2(0.5f, 1f);
        tSelfRect.anchoredPosition = new Vector2(0f, 0f);

        teamLeaderboardSelfRankLabel = CreateText(teamLeaderboardSelfCard.transform, "MyTeamRank", "#—", 28, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-416f, 0f), new Vector2(80f, 56f));
        teamLeaderboardSelfNameTierLabel = CreateText(teamLeaderboardSelfCard.transform, "MyTeamNameTier", "Join or create a team to climb the Crew Leaderboard!", 22, FontStyles.Bold, Color.white, new Vector2(-110f, 0f), new Vector2(490f, 78f));
        teamLeaderboardSelfNameTierLabel.alignment = TextAlignmentOptions.MidlineLeft;
        teamLeaderboardSelfStatsLabel = CreateText(teamLeaderboardSelfCard.transform, "MyTeamStats", "—", 21, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(288f, 0f), new Vector2(304f, 72f));
        teamLeaderboardSelfStatsLabel.alignment = TextAlignmentOptions.MidlineRight;

        GameObject tColHdr = CreateCard(lbTeamsSubViewObj.transform, "TeamLeaderboardColumns", RoatanVisualAssets.DeepNavyField, Vector2.zero, new Vector2(920f, 42f));
        RectTransform tchRect = tColHdr.GetComponent<RectTransform>();
        tchRect.anchorMin = new Vector2(0.5f, 1f);
        tchRect.anchorMax = new Vector2(0.5f, 1f);
        tchRect.pivot = new Vector2(0.5f, 1f);
        tchRect.anchoredPosition = new Vector2(0f, -110f);
        CreateText(tColHdr.transform, "TColRank", "#", 19, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(-416f, 0f), new Vector2(64f, 34f));
        TMP_Text tColTeam = CreateText(tColHdr.transform, "TColTeam", "TEAM / TIER / CAPTAIN", 18, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(-180f, 0f), new Vector2(370f, 34f));
        tColTeam.alignment = TextAlignmentOptions.MidlineLeft;
        CreateText(tColHdr.transform, "TColElo", "ELO", 19, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(60f, 0f), new Vector2(90f, 34f));
        CreateText(tColHdr.transform, "TColWL", "W/L", 19, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(154f, 0f), new Vector2(88f, 34f));
        CreateText(tColHdr.transform, "TColCrew", "CREW", 18, FontStyles.Bold, new Color(0.76f, 0.90f, 0.94f), new Vector2(242f, 0f), new Vector2(80f, 34f));
        CreateText(tColHdr.transform, "TColAction", "CHALLENGE", 17, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(368f, 0f), new Vector2(156f, 34f));

        CreateVerticalScrollList(lbTeamsSubViewObj.transform, "TeamLeaderboardScroll", new Vector2(0f, 0f), new Vector2(0f, -160f), out teamLeaderboardListContent);

        SelectLeaderboardSubTab(showTeams: false);
        SelectHubBrowserTab(HubBrowserTab.Tables);
    }

    private void BuildLobbyView(Transform parent)
    {
        lobbyView = CreateStretchPanel(parent, "TableWaitingRoomView", Color.clear);

        GameObject card = CreateCard(lobbyView.transform, "InTableCard", RoatanVisualAssets.DeepNavyCard, new Vector2(0f, -10f), new Vector2(972f, 1540f));
        CreateOutline(card.transform, new Color(0.95f, 0.74f, 0.24f, 0.80f));

        lobbyTitleLabel = CreateText(card.transform, "TTitle", "Roatan House Table", 44, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 704f), new Vector2(890f, 62f));
        lobbyInfoLabel = CreateText(card.transform, "TInfo", "", 25, FontStyles.Bold, new Color(0.86f, 0.96f, 0.98f), new Vector2(0f, 626f), new Vector2(890f, 74f));
        lobbyTimerLabel = CreateText(card.transform, "TTimer", "Tap an open seat to switch, or add bots to start!", 24, FontStyles.Italic, Color.white, new Vector2(0f, 554f), new Vector2(890f, 44f));

        // Prominent Pulsing "HIT READY TO START!" Alert Banner (visible when table is waiting on local player)
        readyPromptBannerObj = CreateCard(card.transform, "ReadyPromptBanner", new Color(0.84f, 0.42f, 0.12f, 0.98f), new Vector2(0f, -396f), new Vector2(886f, 84f));
        CreateOutline(readyPromptBannerObj.transform, RoatanVisualAssets.BrightGold);
        readyPromptBannerBg = readyPromptBannerObj.GetComponent<Image>();
        readyPromptBannerLabel = CreateText(readyPromptBannerObj.transform, "ReadyPromptTxt", "HIT READY TO START!", 27, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(840f, 70f));
        readyPromptBannerObj.SetActive(false);

        // Enlarged Visual 4-Seat / 2-Seat Domino Table Cross Diagram
        GameObject diagramObj = new GameObject("DominoTableDiagram");
        diagramObj.transform.SetParent(card.transform, false);
        tableDiagramRoot = diagramObj.AddComponent<RectTransform>();
        tableDiagramRoot.anchoredPosition = new Vector2(0f, 196f);
        tableDiagramRoot.sizeDelta = new Vector2(920f, 640f);

        GameObject felt = CreateCard(tableDiagramRoot, "TableFelt", new Color(0.05f, 0.34f, 0.25f, 0.98f), Vector2.zero, new Vector2(380f, 232f));
        CreateOutline(felt.transform, new Color(0.95f, 0.74f, 0.24f, 0.90f));
        // Tilted [6|6] Domino Tile Graphic centered on the ROATAN TABLE felt card
        GameObject feltDomObj = new GameObject("FeltDominoGraphic");
        feltDomObj.transform.SetParent(felt.transform, false);
        RectTransform fdRect = feltDomObj.AddComponent<RectTransform>();
        fdRect.anchoredPosition = new Vector2(0f, 46f);
        fdRect.sizeDelta = new Vector2(46f, 92f);
        fdRect.localRotation = Quaternion.Euler(0f, 0f, -22f);
        Image fdImg = feltDomObj.AddComponent<Image>();
        fdImg.sprite = RoatanVisualAssets.GetDominoSprite(6, 6);
        fdImg.raycastTarget = false;
        tableFeltLabel = CreateText(felt.transform, "FeltLabel", "ROATAN TABLE\n2v2 Partners", 25, FontStyles.Bold, new Color(0.98f, 0.94f, 0.80f), new Vector2(0f, -44f), new Vector2(346f, 114f));

        // Pre-Match Table Style Setup Bar (Host toggles Horizontal | Vertical before hitting Ready)
        GameObject lobbyStyleBar = CreateCard(card.transform, "LobbyTableStyleBar", RoatanVisualAssets.DeepNavyField, new Vector2(0f, -176f), new Vector2(886f, 70f));
        CreateOutline(lobbyStyleBar.transform, new Color(0.95f, 0.74f, 0.24f, 0.58f));
        lobbyTableStyleLabel = CreateText(lobbyStyleBar.transform, "LobbyTableStyleLbl", "Table Style:", 22, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-248f, 0f), new Vector2(356f, 48f));
        lobbyTableStyleLabel.alignment = TextAlignmentOptions.MidlineLeft;
        lobbyTableStyleLabel.enableWordWrapping = false;
        lobbyTableStyleLabel.enableAutoSizing = true;
        lobbyTableStyleLabel.fontSizeMin = 16;
        lobbyTableStyleLabel.fontSizeMax = 22;

        lobbyTableStyleBtnRefs.Clear();
        lobbyTableStyleBtns.Clear();
        RoatanTableStyle[] lobbyStyles = { RoatanTableStyle.Horizontal, RoatanTableStyle.Vertical };
        string[] lobbyStyleLabels = { "Horizontal", "Vertical" };
        float[] lobbyStyleXs = { 66f, 308f };
        for (int i = 0; i < lobbyStyles.Length; i++)
        {
            RoatanTableStyle capturedStyle = lobbyStyles[i];
            Button lsb = CreatePillButton(lobbyStyleBar.transform, $"BtnLobbyTableStyle_{capturedStyle}", lobbyStyleLabels[i], RoatanVisualAssets.InactiveSlate, new Vector2(lobbyStyleXs[i], 0f), new Vector2(226f, 52f), 22, () =>
            {
                RequestUpdateLobbyTableStyle(capturedStyle);
            });
            CreateOutline(lsb.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
            lobbyTableStyleBtnRefs[capturedStyle] = lsb;
            lobbyTableStyleBtns[capturedStyle] = lsb.GetComponent<Image>();
            if (capturedStyle == RoatanTableStyle.Vertical)
            {
                lobbyVerticalStyleProBadgeObj = CreateOnlineGoldProBadge(lsb.transform, new Vector2(76f, 20f));
                lobbyVerticalStyleProBadgeObj.SetActive(false);
            }
        }

        // Full-Width Icon Button: Invite Online Players (Online bots are locked server-side to Relaxed pacing & competitive AI)
        Button inviteBtn = CreatePillButton(card.transform, "BtnInviteOnlinePlayers", "", RoatanVisualAssets.BrightLagoon, new Vector2(0f, -268f), new Vector2(886f, 82f), 27, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RequestPlayerRoster();
            if (invitePlayersModal != null)
            {
                RefreshInvitePlayersModalUI();
                invitePlayersModal.transform.SetAsLastSibling();
                invitePlayersModal.SetActive(true);
            }
        });
        CreateIcon(inviteBtn.transform, "InvitePeopleIco", RoatanVisualAssets.IconPeopleSprite, Color.white, new Vector2(-212f, 0f), new Vector2(38f, 38f));
        TMP_Text invLbl = CreateText(inviteBtn.transform, "InviteTxt", "Invite Online Players", 29, FontStyles.Bold, Color.white, new Vector2(24f, 0f), new Vector2(440f, 54f));
        invLbl.raycastTarget = false;

        // Primary Action Row: Host Start Match + Toggle-Style Ready / Not Ready
        startMatchBtn = CreatePillButton(card.transform, "BtnStartMatch", "", RoatanVisualAssets.VibrantGreen, new Vector2(-224f, -498f), new Vector2(436f, 98f), 30, RequestStartTableMatch);
        CreateIcon(startMatchBtn.transform, "StartPlayIco", RoatanVisualAssets.IconPlaySprite, Color.white, new Vector2(-162f, 0f), new Vector2(34f, 34f));
        startMatchBtnImg = startMatchBtn.GetComponent<Image>();
        startMatchBtnLabel = CreateText(startMatchBtn.transform, "StartTxt", "Start Match", 30, FontStyles.Bold, Color.white, new Vector2(20f, 0f), new Vector2(340f, 60f));
        startMatchBtnLabel.raycastTarget = false;

        readyBtnObj = CreatePillButton(card.transform, "BtnTableReady", "", RoatanVisualAssets.VibrantGreen, new Vector2(224f, -498f), new Vector2(436f, 98f), 30, ToggleLobbyReady);
        CreateOutline(readyBtnObj.transform, new Color(0.95f, 0.74f, 0.24f, 0.70f));
        readyBtnImg = readyBtnObj.GetComponent<Image>();
        readyToggleSwitchImg = CreateIcon(readyBtnObj.transform, "ReadySwitch", RoatanVisualAssets.IconToggleOffSprite, Color.white, new Vector2(-148f, 0f), new Vector2(82f, 42f));
        readyBtnLabel = CreateText(readyBtnObj.transform, "ReadyTxt", "Ready", 31, FontStyles.Bold, Color.white, new Vector2(42f, 0f), new Vector2(290f, 60f));
        readyBtnLabel.raycastTarget = false;

        // Full-Width Leave Table Button with Door/Exit Icon
        Button leaveBtn = CreatePillButton(card.transform, "BtnTableLeave", "", new Color(0.76f, 0.20f, 0.22f, 1f), new Vector2(0f, -616f), new Vector2(886f, 82f), 29, LeaveCurrentLobby);
        CreateIcon(leaveBtn.transform, "LeaveDoorIco", RoatanVisualAssets.IconDoorExitSprite, Color.white, new Vector2(-142f, 0f), new Vector2(38f, 38f));
        leaveLobbyBtnLabel = CreateText(leaveBtn.transform, "LeaveTxt", "Leave Table", 30, FontStyles.Bold, Color.white, new Vector2(26f, 0f), new Vector2(320f, 56f));
        leaveLobbyBtnLabel.raycastTarget = false;
    }

    private void BuildOnlineGameView(Transform parent)
    {
        onlineGameView = CreateStretchPanel(parent, "OnlineGameView", Color.clear);

        // Enlarged Top Tile-Count Bar ("player1: X tiles • opponent: Y tiles") with Flanking Mini Domino Graphics
        GameObject hdr = CreateCard(onlineGameView.transform, "OnlineMatchHdr", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(968f, 84f));
        hdr.GetComponent<Image>().raycastTarget = false;
        CreateOutline(hdr.transform, new Color(0.32f, 0.48f, 0.62f, 0.60f));
        RectTransform hdrRect = hdr.GetComponent<RectTransform>();
        hdrRect.anchorMin = new Vector2(0.5f, 1f);
        hdrRect.anchorMax = new Vector2(0.5f, 1f);
        hdrRect.pivot = new Vector2(0.5f, 1f);
        hdrRect.anchoredPosition = new Vector2(0f, -112f);

        GameObject leftTile = new GameObject("HdrTileLeft");
        leftTile.transform.SetParent(hdr.transform, false);
        RectTransform ltRect = leftTile.AddComponent<RectTransform>();
        ltRect.anchoredPosition = new Vector2(-426f, 0f);
        ltRect.sizeDelta = new Vector2(34f, 68f);
        ltRect.localRotation = Quaternion.Euler(0f, 0f, 14f);
        Image ltImg = leftTile.AddComponent<Image>();
        ltImg.sprite = RoatanVisualAssets.GetDominoSprite(6, 4);
        ltImg.raycastTarget = false;

        GameObject rightTile = new GameObject("HdrTileRight");
        rightTile.transform.SetParent(hdr.transform, false);
        RectTransform rtRect = rightTile.AddComponent<RectTransform>();
        rtRect.anchoredPosition = new Vector2(426f, 0f);
        rtRect.sizeDelta = new Vector2(34f, 68f);
        rtRect.localRotation = Quaternion.Euler(0f, 0f, -14f);
        Image rtImg = rightTile.AddComponent<Image>();
        rtImg.sprite = RoatanVisualAssets.GetDominoSprite(5, 2);
        rtImg.raycastTarget = false;

        onlineMatchHeader = CreateText(hdr.transform, "Text", "ONLINE MATCH", 26, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(780f, 64f));
        onlineMatchHeader.enableWordWrapping = false;
        onlineMatchHeader.enableAutoSizing = true;
        onlineMatchHeader.fontSizeMin = 17;
        onlineMatchHeader.fontSizeMax = 26;
        onlineMatchHeader.raycastTarget = false;

        // Board area (uses shared RoatanBoardView for identical bounding-box fit, pan, pinch-zoom & double-tap recenter)
        GameObject boardVp = new GameObject("OnlineBoardVP");
        boardVp.transform.SetParent(onlineGameView.transform, false);
        RectTransform vpRect = boardVp.AddComponent<RectTransform>();
        vpRect.anchorMin = Vector2.zero;
        vpRect.anchorMax = Vector2.one;
        vpRect.offsetMin = new Vector2(12f, 386f);
        vpRect.offsetMax = new Vector2(-12f, -210f);
        boardVp.AddComponent<RectMask2D>();

        onlineBoardView = boardVp.AddComponent<RoatanBoardView>();
        onlineBoardView.Initialize(vpRect, uiFont);
        onlineBoardView.SetSafeMargins(left: 44f, right: 44f, top: 74f, bottom: 132f);
        onlineBoardView.EmptyFeltTapped += OnOnlineEmptyFeltTapped;
        onlineBoardContent = onlineBoardView.BoardContent;
        onlineTilesLayer = onlineBoardView.TilesLayer;
        onlineSlotsLayer = onlineBoardView.SlotsLayer;

        // Responsive One-Tap Recenter Board Pill (Top-Left below header, clear of board tiles and spectator badge)
        onlineRecenterBtn = CreatePillButton(onlineGameView.transform, "BtnOnlineRecenter", "", RoatanVisualAssets.DarkTealButton, Vector2.zero, new Vector2(204f, 56f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RecenterOnlineBoard();
        });
        CreateOutline(onlineRecenterBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.74f));
        CreateIcon(onlineRecenterBtn.transform, "RecenterIco", RoatanVisualAssets.IconRefreshSprite, RoatanVisualAssets.BrightGold, new Vector2(-66f, 0f), new Vector2(26f, 26f));
        onlineRecenterBtnLabel = CreateText(onlineRecenterBtn.transform, "RecenterTxt", "Recenter", 22, FontStyles.Bold, Color.white, new Vector2(18f, 0f), new Vector2(134f, 44f));
        onlineRecenterBtnLabel.enableWordWrapping = false;
        onlineRecenterBtnLabel.raycastTarget = false;
        RectTransform recRect = onlineRecenterBtn.GetComponent<RectTransform>();
        recRect.anchorMin = new Vector2(0f, 1f);
        recRect.anchorMax = new Vector2(0f, 1f);
        recRect.pivot = new Vector2(0f, 1f);
        recRect.anchoredPosition = new Vector2(24f, -206f);

        // Live Spectator Viewer Count Badge + Leave Spectating Button
        onlineSpectatorBadgeObj = CreateCard(onlineGameView.transform, "OnlineSpectatorBadge", new Color(0.10f, 0.25f, 0.35f, 0.96f), Vector2.zero, new Vector2(266f, 56f));
        onlineSpectatorBadgeObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(onlineSpectatorBadgeObj.transform, new Color(0.95f, 0.74f, 0.24f, 0.65f));
        RectTransform spBadgeRect = onlineSpectatorBadgeObj.GetComponent<RectTransform>();
        spBadgeRect.anchorMin = new Vector2(1f, 1f);
        spBadgeRect.anchorMax = new Vector2(1f, 1f);
        spBadgeRect.pivot = new Vector2(1f, 1f);
        spBadgeRect.anchoredPosition = new Vector2(-24f, -206f);
        CreateIcon(onlineSpectatorBadgeObj.transform, "SpecEye", RoatanVisualAssets.IconEyeSprite, RoatanVisualAssets.BrightGold, new Vector2(-96f, 0f), new Vector2(30f, 30f));
        onlineSpectatorBadgeLabel = CreateText(onlineSpectatorBadgeObj.transform, "SpectatorCountTxt", "Watching: 0", 22, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(18f, 0f), new Vector2(200f, 42f));
        onlineSpectatorBadgeLabel.raycastTarget = false;
        onlineSpectatorBadgeObj.SetActive(false);

        // Crisp Floating Shuffle / Deal Status Pill ("Shuffling tiles..." -> "Dealing hands...") centered above board
        onlineDealPhasePillObj = CreateCard(onlineGameView.transform, "OnlineDealPhasePill", new Color(0.05f, 0.14f, 0.22f, 0.96f), Vector2.zero, new Vector2(360f, 56f));
        onlineDealPhasePillObj.GetComponent<Image>().raycastTarget = false;
        CreateOutline(onlineDealPhasePillObj.transform, RoatanVisualAssets.BrightGold);
        RectTransform dealPillRect = onlineDealPhasePillObj.GetComponent<RectTransform>();
        dealPillRect.anchorMin = new Vector2(0.5f, 1f);
        dealPillRect.anchorMax = new Vector2(0.5f, 1f);
        dealPillRect.pivot = new Vector2(0.5f, 1f);
        dealPillRect.anchoredPosition = new Vector2(0f, -206f);
        onlineDealPhasePillLabel = CreateText(onlineDealPhasePillObj.transform, "DealPhaseTxt", "Shuffling tiles...", 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(332f, 44f));
        onlineDealPhasePillLabel.enableWordWrapping = false;
        onlineDealPhasePillLabel.raycastTarget = false;
        onlineDealPhasePillObj.SetActive(false);

        onlineLeaveSpectateBtn = CreatePillButton(onlineGameView.transform, "BtnLeaveSpectating", "", RoatanVisualAssets.SunsetCoral, Vector2.zero, new Vector2(420f, 84f), 27, LeaveSpectatingMatch);
        CreateIcon(onlineLeaveSpectateBtn.transform, "SpecExitIco", RoatanVisualAssets.IconDoorExitSprite, Color.white, new Vector2(-150f, 0f), new Vector2(34f, 34f));
        TMP_Text lsLbl = CreateText(onlineLeaveSpectateBtn.transform, "LeaveSpecTxt", "Leave Spectating", 27, FontStyles.Bold, Color.white, new Vector2(22f, 0f), new Vector2(310f, 52f));
        lsLbl.raycastTarget = false;
        RectTransform lsRect = onlineLeaveSpectateBtn.GetComponent<RectTransform>();
        lsRect.anchorMin = new Vector2(0.5f, 0f);
        lsRect.anchorMax = new Vector2(0.5f, 0f);
        lsRect.pivot = new Vector2(0.5f, 0f);
        lsRect.anchoredPosition = new Vector2(0f, 44f);
        onlineLeaveSpectateBtn.gameObject.SetActive(false);

        // Enlarged Turn Prompt Banner ("Your turn! Tap a glowing domino to place.")
        GameObject statusCard = CreateCard(onlineGameView.transform, "OnlineStatusCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(980f, 78f));
        statusCard.GetComponent<Image>().raycastTarget = false;
        CreateOutline(statusCard.transform, new Color(0.28f, 0.44f, 0.56f, 0.55f));
        RectTransform sRect = statusCard.GetComponent<RectTransform>();
        sRect.anchorMin = new Vector2(0.5f, 0f);
        sRect.anchorMax = new Vector2(0.5f, 0f);
        sRect.pivot = new Vector2(0.5f, 0f);
        sRect.anchoredPosition = new Vector2(0f, 302f);
        onlineMatchStatus = CreateText(statusCard.transform, "Text", "", 29, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(940f, 62f));
        onlineMatchStatus.raycastTarget = false;

        // Enlarged Bright Gold Draw / Pass Button (Bottom-Right above prompt banner)
        onlineDrawBtn = CreatePillButton(onlineGameView.transform, "BtnOnlineDraw", "Draw / Pass", RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(436f, 92f), 36, () =>
        {
            if (subscribedClient?.User == null || onlineActiveUserId != subscribedClient.User.Id || onlineTurnActionDispatched) return;
            onlineTurnTimerActive = false;
            onlineTurnActionDispatched = true;
            onlineSlamArmed = false;
            RefreshOnlineSlamButtonUI();
            if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);

            if (!onlineIsAutoPassTurn)
            {
                onlineConsecutiveAutoPlays = 0;
                onlineIsBotControlled = false;
                RefreshOnlineTakeoverIndicators();
            }

            subscribedClient.AddToSendQueue(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
            {
                IdUserPlayed = subscribedClient.User.Id,
                PlayActionType = onlineIsAutoPassTurn ? PlayActionType.Pass : PlayActionType.Draw
            }));
        });
        CreateOutline(onlineDrawBtn.transform, new Color(1f, 0.92f, 0.54f, 0.75f));
        RectTransform dRect = onlineDrawBtn.GetComponent<RectTransform>();
        dRect.anchorMin = new Vector2(1f, 0f);
        dRect.anchorMax = new Vector2(1f, 0f);
        dRect.pivot = new Vector2(1f, 0f);
        dRect.anchoredPosition = new Vector2(-24f, 396f);
        onlineDrawBtnLabel = onlineDrawBtn.GetComponentInChildren<TMP_Text>();
        onlineDrawBtnLabel.color = new Color(0.06f, 0.09f, 0.13f, 1f);
        onlineDrawBtn.gameObject.SetActive(false);

        // Online SLAM Toggle Button (Bottom-Right action strip aligned with timer badge; never overlaps hand rack or orientation preview cards)
        onlineSlamBtn = CreatePillButton(onlineGameView.transform, "BtnOnlineSlam", "SLAM", RoatanVisualAssets.SunsetCoral, Vector2.zero, new Vector2(248f, 74f), 27, OnOnlineSlamButtonClicked);
        onlineSlamBtnBg = onlineSlamBtn.GetComponent<Image>();
        onlineSlamBtnOutline = CreateOutline(onlineSlamBtn.transform, new Color(1f, 0.80f, 0.70f, 0.70f));
        RectTransform osRect = onlineSlamBtn.GetComponent<RectTransform>();
        osRect.anchorMin = new Vector2(1f, 0f);
        osRect.anchorMax = new Vector2(1f, 0f);
        osRect.pivot = new Vector2(1f, 0f);
        osRect.anchoredPosition = new Vector2(-24f, 404f);
        onlineSlamBtnLabel = onlineSlamBtn.GetComponentInChildren<TMP_Text>();
        onlineSlamBtnLabel.enableWordWrapping = false;
        onlineSlamBtnLabel.color = Color.white;
        onlineSlamBtn.gameObject.SetActive(false);

        // Compact Clock-Only Online Turn Timer Pill (Bottom-Left above prompt banner, zero overlap)
        onlineTimerBadgeObj = CreateCard(onlineGameView.transform, "OnlineTurnTimerBadge", new Color(0.08f, 0.34f, 0.38f, 0.96f), Vector2.zero, new Vector2(138f, 74f));
        onlineTimerBadgeOutline = CreateOutline(onlineTimerBadgeObj.transform, new Color(0.42f, 0.82f, 0.86f, 0.55f));
        RectTransform otRect = onlineTimerBadgeObj.GetComponent<RectTransform>();
        otRect.anchorMin = new Vector2(0f, 0f);
        otRect.anchorMax = new Vector2(0f, 0f);
        otRect.pivot = new Vector2(0f, 0f);
        otRect.anchoredPosition = new Vector2(24f, 404f);
        onlineTimerBadgeBg = onlineTimerBadgeObj.GetComponent<Image>();
        onlineTimerBadgeBg.raycastTarget = false;
        CreateIcon(onlineTimerBadgeObj.transform, "ClockIcon", RoatanVisualAssets.IconClockSprite, Color.white, new Vector2(-33f, 0f), new Vector2(34f, 34f));
        onlineTimerLabel = CreateText(onlineTimerBadgeObj.transform, "TimerText", "10s", 30, FontStyles.Bold, Color.white, new Vector2(22f, 0f), new Vector2(76f, 52f));
        onlineTimerLabel.enableWordWrapping = false;
        onlineTimerLabel.raycastTarget = false;
        onlineTimerBadgeObj.SetActive(false);

        // Online "Bot Auto-Playing" Indicator + Instant "Resume Control" Banner
        onlineBotIndicatorObj = CreateCard(onlineGameView.transform, "OnlineBotIndicator", new Color(0.62f, 0.22f, 0.14f, 0.97f), Vector2.zero, new Vector2(316f, 64f));
        onlineBotIndicatorObj.GetComponent<Image>().raycastTarget = false;
        RectTransform obiRect = onlineBotIndicatorObj.GetComponent<RectTransform>();
        obiRect.anchorMin = new Vector2(0f, 0f);
        obiRect.anchorMax = new Vector2(0f, 0f);
        obiRect.pivot = new Vector2(0f, 0f);
        obiRect.anchoredPosition = new Vector2(24f, 496f);
        TMP_Text botIndTxt = CreateText(onlineBotIndicatorObj.transform, "BotText", "Bot Auto-Playing", 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(292f, 48f));
        botIndTxt.raycastTarget = false;
        onlineBotIndicatorObj.SetActive(false);

        onlineResumeControlBtn = CreatePillButton(onlineGameView.transform, "BtnOnlineResumeControl", "Resume Control (Tap Here or Any Tile)", RoatanVisualAssets.VibrantGreen, Vector2.zero, new Vector2(660f, 82f), 27, ReclaimOnlineManualControl);
        RectTransform orcRect = onlineResumeControlBtn.GetComponent<RectTransform>();
        orcRect.anchorMin = new Vector2(0.5f, 0f);
        orcRect.anchorMax = new Vector2(0.5f, 0f);
        orcRect.pivot = new Vector2(0.5f, 0f);
        orcRect.anchoredPosition = new Vector2(0f, 396f);
        onlineResumeControlBtn.gameObject.SetActive(false);

        // Online Table Talk Quick-Emote Picker Button + RoatanTableTalkUI (with X close button & outside-tap dismiss)
        onlineTableTalkBtn = CreatePillButton(onlineGameView.transform, "BtnOnlineTableTalk", "", RoatanVisualAssets.DarkTealButton, Vector2.zero, new Vector2(236f, 76f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            onlineTableTalkUI?.ToggleEmoteWheel();
        });
        CreateOutline(onlineTableTalkBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.68f));
        CreateIcon(onlineTableTalkBtn.transform, "TalkIcon", RoatanVisualAssets.IconChatSprite, RoatanVisualAssets.IslandGold, new Vector2(-80f, 0f), new Vector2(30f, 30f));
        TMP_Text onlineTalkLbl = CreateText(onlineTableTalkBtn.transform, "TalkLabel", "Table Talk", 24, FontStyles.Bold, Color.white, new Vector2(22f, 0f), new Vector2(158f, 52f));
        onlineTalkLbl.raycastTarget = false;
        RectTransform ottRect = onlineTableTalkBtn.GetComponent<RectTransform>();
        ottRect.anchorMin = new Vector2(1f, 0f);
        ottRect.anchorMax = new Vector2(1f, 0f);
        ottRect.pivot = new Vector2(1f, 0f);
        ottRect.anchoredPosition = new Vector2(-24f, 502f);

        onlineTableTalkUI = onlineGameView.AddComponent<RoatanTableTalkUI>();
        onlineTableTalkUI.Initialize(onlineGameView.transform, uiFont, phrase =>
        {
            if (subscribedClient != null && activeOnlineGameChatId > 0)
            {
                subscribedClient.AddToSendQueue(MessageFrameBuilder.SendMessageFrame(new SendChatMessageDto
                {
                    ChatId = activeOnlineGameChatId,
                    Message = phrase
                }));
            }
        });

        // Online Post-Hand / Post-Break Overlay (High-Fidelity ROATAN MENU Style + Live Scoreboard + Post-Match Elo Breakdown)
        onlineEndOverlay = CreateStretchPanel(onlineGameView.transform, "OnlineEndOverlay", new Color(0f, 0f, 0f, 0.80f));
        GameObject endCard = CreateCard(onlineEndOverlay.transform, "EndCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(856f, 940f));
        onlineEndCardRect = endCard.GetComponent<RectTransform>();
        Image endCardOutline = CreateOutline(endCard.transform, RoatanVisualAssets.BrightGold);
        endCardOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

        VerticalLayoutGroup endVlg = endCard.AddComponent<VerticalLayoutGroup>();
        endVlg.padding = new RectOffset(36, 36, 30, 28);
        endVlg.spacing = 14f;
        endVlg.childAlignment = TextAnchor.UpperCenter;
        endVlg.childControlWidth = true;
        endVlg.childControlHeight = false;
        endVlg.childForceExpandWidth = true;
        endVlg.childForceExpandHeight = false;

        ContentSizeFitter endFitter = endCard.AddComponent<ContentSizeFitter>();
        endFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        endFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 1. Header Section (Circular Gold-Rimmed Trophy Emblem + Title + Hairline)
        GameObject endHeaderObj = new GameObject("EndHeader");
        endHeaderObj.transform.SetParent(endCard.transform, false);
        endHeaderObj.AddComponent<RectTransform>().sizeDelta = new Vector2(784f, 146f);
        endHeaderObj.AddComponent<LayoutElement>().preferredHeight = 146f;

        GameObject endEmblem = new GameObject("EndTrophyEmblem");
        endEmblem.transform.SetParent(endHeaderObj.transform, false);
        RectTransform eeRect = endEmblem.AddComponent<RectTransform>();
        eeRect.anchoredPosition = new Vector2(0f, 34f);
        eeRect.sizeDelta = new Vector2(78f, 78f);
        Image eeBg = endEmblem.AddComponent<Image>();
        eeBg.sprite = RoatanVisualAssets.CircleSprite;
        eeBg.color = new Color(0.07f, 0.30f, 0.28f, 1f);
        eeBg.raycastTarget = false;
        GameObject eeRing = new GameObject("Ring");
        eeRing.transform.SetParent(endEmblem.transform, false);
        RectTransform eerRect = eeRing.AddComponent<RectTransform>();
        eerRect.anchorMin = Vector2.zero;
        eerRect.anchorMax = Vector2.one;
        eerRect.offsetMin = new Vector2(-3f, -3f);
        eerRect.offsetMax = new Vector2(3f, 3f);
        Image eerImg = eeRing.AddComponent<Image>();
        eerImg.sprite = RoatanVisualAssets.CircleOutlineSprite;
        eerImg.color = RoatanVisualAssets.BrightGold;
        eerImg.raycastTarget = false;
        CreateIcon(endEmblem.transform, "TrophyIcon", RoatanVisualAssets.IconTrophySprite, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(44f, 44f));

        onlineEndTitleLabel = CreateText(endHeaderObj.transform, "EndTitle", "MATCH COMPLETE", 40, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, -36f), new Vector2(784f, 56f));
        onlineEndTitleLabel.enableWordWrapping = false;
        onlineEndTitleLabel.enableAutoSizing = true;
        onlineEndTitleLabel.fontSizeMin = 26;
        onlineEndTitleLabel.fontSizeMax = 40;
        onlineEndTitleLabel.raycastTarget = false;

        GameObject endDivider = new GameObject("EndHeaderDivider");
        endDivider.transform.SetParent(endHeaderObj.transform, false);
        RectTransform edRect = endDivider.AddComponent<RectTransform>();
        edRect.anchoredPosition = new Vector2(0f, -70f);
        edRect.sizeDelta = new Vector2(680f, 2f);
        Image edImg = endDivider.AddComponent<Image>();
        edImg.color = new Color(0.95f, 0.74f, 0.24f, 0.34f);
        edImg.raycastTarget = false;

        // 2. Outcome Summary Pill
        GameObject endReasonPill = CreateCard(endCard.transform, "EndReasonPill", new Color(0.05f, 0.22f, 0.30f, 0.96f), Vector2.zero, new Vector2(784f, 68f));
        endReasonPill.GetComponent<Image>().raycastTarget = false;
        endReasonPill.AddComponent<LayoutElement>().preferredHeight = 68f;
        Image endReasonOutline = CreateOutline(endReasonPill.transform, new Color(0.22f, 0.64f, 0.72f, 0.58f));
        endReasonOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        onlineEndBodyLabel = CreateText(endReasonPill.transform, "EndBody", "", 24, FontStyles.Bold, RoatanVisualAssets.IvoryTile, Vector2.zero, Vector2.zero);
        RectTransform endBodyRect = onlineEndBodyLabel.GetComponent<RectTransform>();
        endBodyRect.anchorMin = Vector2.zero;
        endBodyRect.anchorMax = Vector2.one;
        endBodyRect.offsetMin = new Vector2(18f, 6f);
        endBodyRect.offsetMax = new Vector2(-18f, -6f);
        onlineEndBodyLabel.enableAutoSizing = true;
        onlineEndBodyLabel.fontSizeMin = 18;
        onlineEndBodyLabel.fontSizeMax = 24;
        onlineEndBodyLabel.raycastTarget = false;

        // 3. Compact Live Scoreboard Section (All Seated Players / 2v2 Teams)
        onlineEndScoreboardHeading = CreateText(endCard.transform, "ScoreboardHeading", "ROUND SCOREBOARD", 20, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(784f, 26f));
        onlineEndScoreboardHeading.alignment = TextAlignmentOptions.MidlineLeft;
        onlineEndScoreboardHeading.raycastTarget = false;
        onlineEndScoreboardHeading.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

        GameObject scoreboardListObj = new GameObject("OnlineEndScoreboardList");
        scoreboardListObj.transform.SetParent(endCard.transform, false);
        scoreboardListObj.AddComponent<RectTransform>().sizeDelta = new Vector2(784f, 160f);
        VerticalLayoutGroup sbVlg = scoreboardListObj.AddComponent<VerticalLayoutGroup>();
        sbVlg.spacing = 10f;
        sbVlg.childAlignment = TextAnchor.UpperCenter;
        sbVlg.childControlWidth = true;
        sbVlg.childControlHeight = false;
        sbVlg.childForceExpandWidth = true;
        sbVlg.childForceExpandHeight = false;
        ContentSizeFitter sbFitter = scoreboardListObj.AddComponent<ContentSizeFitter>();
        sbFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        sbFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        onlineEndScoreboardContainer = scoreboardListObj.transform;

        // 4. Optional Post-Match Elo Breakdown Card (collapses cleanly when inactive)
        onlineEndEloBreakdownCard = CreateCard(endCard.transform, "EloBreakdownCard", new Color(0.05f, 0.17f, 0.24f, 0.96f), Vector2.zero, new Vector2(784f, 148f));
        onlineEndEloBreakdownCard.GetComponent<Image>().raycastTarget = false;
        onlineEndEloBreakdownCard.AddComponent<LayoutElement>().preferredHeight = 148f;
        Image eloCardOutline = CreateOutline(onlineEndEloBreakdownCard.transform, new Color(0.28f, 0.52f, 0.62f, 0.52f));
        eloCardOutline.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        onlineEndEloBreakdownTitle = CreateText(onlineEndEloBreakdownCard.transform, "EloTitle", "", 25, FontStyles.Bold, Color.white, new Vector2(0f, 34f), new Vector2(744f, 44f));
        onlineEndEloBreakdownTitle.raycastTarget = false;
        onlineEndEloBreakdownBody = CreateText(onlineEndEloBreakdownCard.transform, "EloBody", "", 20, FontStyles.Normal, new Color(0.86f, 0.95f, 0.98f), new Vector2(0f, -24f), new Vector2(744f, 74f));
        onlineEndEloBreakdownBody.raycastTarget = false;
        onlineEndEloBreakdownCard.SetActive(false);

        // 5. Action Buttons
        onlineEndPrimaryBtn = CreatePillButton(endCard.transform, "BtnOnlinePrimary", "Next Round", RoatanVisualAssets.VibrantGreen, Vector2.zero, new Vector2(784f, 92f), 33, () => { });
        onlineEndPrimaryBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 92f;
        CreateOutline(onlineEndPrimaryBtn.transform, new Color(0.95f, 0.78f, 0.28f, 0.85f));
        onlineEndPrimaryBtnLabel = onlineEndPrimaryBtn.GetComponentInChildren<TMP_Text>();

        onlineEndNewMatchBtn = CreatePillButton(endCard.transform, "BtnOnlineNewMatch", "New Match", RoatanVisualAssets.BrightLagoon, Vector2.zero, new Vector2(784f, 80f), 29, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            onlineEndOverlay.SetActive(false);
            ShowSubView(hubView);
            RequestLobbiesList();
            RequestLeaderboard();
        });
        onlineEndNewMatchBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 80f;
        CreateOutline(onlineEndNewMatchBtn.transform, new Color(0.48f, 0.90f, 0.94f, 0.72f));
        onlineEndNewMatchBtn.gameObject.SetActive(false);

        Button onlineLeaveBtn = CreatePillButton(endCard.transform, "BtnOnlineLeave", "Leave", RoatanVisualAssets.DarkTealButton, Vector2.zero, new Vector2(784f, 78f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RoatanMatchSessionStore.ClearSession();
            pendingSavedSession = null;
            onlineEndOverlay.SetActive(false);
            subscribedClient?.AddToSendQueue(MessageFrameBuilder.LeaveGameFrame());
            ShowSubView(hubView);
            RequestLobbiesList();
            RequestLeaderboard();
        });
        onlineLeaveBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 78f;
        CreateOutline(onlineLeaveBtn.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        onlineEndOverlay.SetActive(false);

        // Flush Bottom Wood Hand Dock (no stale footer underneath!)
        GameObject handDock = new GameObject("OnlineHandDock");
        handDock.transform.SetParent(onlineGameView.transform, false);
        RectTransform dockRect = handDock.AddComponent<RectTransform>();
        dockRect.anchorMin = new Vector2(0f, 0f);
        dockRect.anchorMax = new Vector2(1f, 0f);
        dockRect.pivot = new Vector2(0.5f, 0f);
        dockRect.sizeDelta = new Vector2(0f, 294f);
        dockRect.anchoredPosition = Vector2.zero;
        onlineHandDockImg = handDock.AddComponent<Image>();
        onlineHandDockImg.sprite = RoatanVisualAssets.WoodFrameSprite;

        GameObject scrollObj = new GameObject("HandScroll");
        scrollObj.transform.SetParent(handDock.transform, false);
        RectTransform srRect = scrollObj.AddComponent<RectTransform>();
        srRect.anchorMin = Vector2.zero;
        srRect.anchorMax = Vector2.one;
        srRect.offsetMin = new Vector2(14f, 12f);
        srRect.offsetMax = new Vector2(-14f, -12f);
        scrollObj.AddComponent<RectMask2D>();
        onlineHandScrollViewport = srRect;
        ScrollRect sr = scrollObj.AddComponent<ScrollRect>();
        sr.horizontal = true;
        sr.vertical = false;
        onlineHandScrollRect = sr;

        GameObject hcObj = new GameObject("HandContent");
        hcObj.transform.SetParent(scrollObj.transform, false);
        onlineHandContent = hcObj.AddComponent<RectTransform>();
        onlineHandContent.anchorMin = new Vector2(0.5f, 0.5f);
        onlineHandContent.anchorMax = new Vector2(0.5f, 0.5f);
        onlineHandContent.pivot = new Vector2(0.5f, 0.5f);
        onlineHandContent.sizeDelta = new Vector2(960f, 266f);
        HorizontalLayoutGroup hlg = hcObj.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 14f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.padding = new RectOffset(16, 16, 8, 8);
        onlineHandLayoutGroup = hlg;
        hcObj.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.content = onlineHandContent;
        sr.viewport = srRect;
    }

    // ==================== ONLINE MATCH NAVIGATION DRAWER ====================

    private void BuildOnlineMatchMenuOverlay(Transform safeRoot)
    {
        onlineMatchMenuOverlay = CreateStretchPanel(safeRoot, "OnlineMatchMenuOverlay", new Color(0f, 0f, 0f, 0.80f));

        Button scrimBtn = onlineMatchMenuOverlay.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(() =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseOnlineMatchMenu();
        });

        GameObject card = CreateCard(onlineMatchMenuOverlay.transform, "OnlineMatchMenuCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(880f, 996f));
        CreateOutline(card.transform, RoatanVisualAssets.BrightGold);

        // ---- Main Online Match Menu Panel (NO Pause / Resume, NO offline timer settings) ----
        onlineMatchMenuMainPanel = new GameObject("OnlineMainPanel");
        onlineMatchMenuMainPanel.transform.SetParent(card.transform, false);
        RectTransform mainRect = onlineMatchMenuMainPanel.AddComponent<RectTransform>();
        mainRect.anchorMin = Vector2.zero;
        mainRect.anchorMax = Vector2.one;
        mainRect.offsetMin = Vector2.zero;
        mainRect.offsetMax = Vector2.zero;

        CreateIcon(onlineMatchMenuMainPanel.transform, "OnlineMenuIcon", RoatanVisualAssets.IconMenuSprite, RoatanVisualAssets.BrightGold, new Vector2(-356f, 430f), new Vector2(44f, 44f));
        TMP_Text titleTxt = CreateText(onlineMatchMenuMainPanel.transform, "OnlineMenuTitle", "ONLINE MATCH MENU", 38, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-28f, 430f), new Vector2(560f, 60f));
        titleTxt.alignment = TextAlignmentOptions.MidlineLeft;
        CreateCircleButton(onlineMatchMenuMainPanel.transform, "BtnCloseOnlineMenu", "X", new Color(0.16f, 0.21f, 0.28f, 1f), new Vector2(368f, 430f), 74f, 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseOnlineMatchMenu();
        });

        GameObject liveBadge = CreateCard(onlineMatchMenuMainPanel.transform, "LiveMatchBadge", new Color(0.07f, 0.26f, 0.28f, 0.96f), new Vector2(0f, 354f), new Vector2(560f, 46f));
        CreateOutline(liveBadge.transform, new Color(0.32f, 0.82f, 0.68f, 0.62f));
        CreateText(liveBadge.transform, "LiveBadgeTxt", "LIVE MULTIPLAYER • SERVER TIMERS ACTIVE", 19, FontStyles.Bold, new Color(0.76f, 0.96f, 0.92f), Vector2.zero, new Vector2(536f, 36f));

        // 1. Stay in Match (Primary Button)
        Button stayInMatchBtn = CreatePillButton(onlineMatchMenuMainPanel.transform, "BtnOnlineStayInMatch", "Stay in Match", RoatanVisualAssets.VibrantGreen, new Vector2(0f, 258f), new Vector2(780f, 96f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            CloseOnlineMatchMenu();
        });
        CreateOutline(stayInMatchBtn.transform, RoatanVisualAssets.BrightGold);

        // 2. Local Client-Only Audio & Visual Toggles (SFX, Haptics, Playable Glow ONLY)
        GameObject localCard = CreateCard(onlineMatchMenuMainPanel.transform, "OnlineLocalAudioVisualCard", new Color(0.06f, 0.17f, 0.25f, 0.97f), new Vector2(0f, -54f), new Vector2(780f, 436f));
        CreateOutline(localCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.62f));
        CreateIcon(localCard.transform, "LocalGear", RoatanVisualAssets.IconGearSprite, RoatanVisualAssets.BrightGold, new Vector2(-346f, 180f), new Vector2(30f, 30f));
        TMP_Text localHdr = CreateText(localCard.transform, "LocalSettingsHdr", "AUDIO & VISUALS (LOCAL)", 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(20f, 180f), new Vector2(660f, 38f));
        localHdr.alignment = TextAlignmentOptions.MidlineLeft;

        CreateOnlineMatchToggleRow(
            localCard.transform,
            "RowOnlineSfx",
            "SFX",
            "Table clicks, shuffles & slams",
            92f,
            () =>
            {
                RoatanGameSettings.SetSfxEnabled(!RoatanGameSettings.SfxEnabled);
                if (RoatanGameSettings.SfxEnabled) RoatanSoundFX.Instance?.PlayTap();
            },
            out onlineMenuSfxSwitchImg,
            out onlineMenuSfxStatusLabel);

        CreateOnlineMatchToggleRow(
            localCard.transform,
            "RowOnlineHaptics",
            "Haptics",
            "Turn & slam vibration feedback",
            -14f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetHapticsEnabled(!RoatanGameSettings.HapticsEnabled);
            },
            out onlineMenuHapticsSwitchImg,
            out onlineMenuHapticsStatusLabel);

        CreateOnlineMatchToggleRow(
            localCard.transform,
            "RowOnlineGlow",
            "Playable Glow",
            "Gold highlight on legal tiles",
            -120f,
            () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                RoatanGameSettings.SetPlayableGlowEnabled(!RoatanGameSettings.PlayableGlowEnabled);
            },
            out onlineMenuGlowSwitchImg,
            out onlineMenuGlowStatusLabel);

        // 3. Abandon Match (Danger Button -> Explicit Confirmation)
        Button abandonBtn = CreatePillButton(onlineMatchMenuMainPanel.transform, "BtnOnlineAbandonMatch", "", new Color(0.68f, 0.17f, 0.18f, 1f), new Vector2(0f, -384f), new Vector2(780f, 92f), 32, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            ShowOnlineAbandonConfirmation();
        });
        CreateOutline(abandonBtn.transform, new Color(1f, 0.68f, 0.64f, 0.80f));
        CreateIcon(abandonBtn.transform, "AbandonExitIco", RoatanVisualAssets.IconDoorExitSprite, Color.white, new Vector2(-180f, 0f), new Vector2(36f, 36f));
        TMP_Text abandonLbl = CreateText(abandonBtn.transform, "AbandonTxt", "Abandon Match", 32, FontStyles.Bold, Color.white, new Vector2(20f, 0f), new Vector2(340f, 56f));
        abandonLbl.raycastTarget = false;

        // ---- Abandon Online Match Confirmation Panel ----
        onlineMatchAbandonConfirmPanel = new GameObject("OnlineAbandonConfirmPanel");
        onlineMatchAbandonConfirmPanel.transform.SetParent(card.transform, false);
        RectTransform confRect = onlineMatchAbandonConfirmPanel.AddComponent<RectTransform>();
        confRect.anchorMin = Vector2.zero;
        confRect.anchorMax = Vector2.one;
        confRect.offsetMin = Vector2.zero;
        confRect.offsetMax = Vector2.zero;

        GameObject warnDisc = CreateCard(onlineMatchAbandonConfirmPanel.transform, "WarnDisc", new Color(0.56f, 0.15f, 0.16f, 1f), new Vector2(0f, 286f), new Vector2(116f, 116f));
        CreateOutline(warnDisc.transform, RoatanVisualAssets.NotificationCoral);
        CreateIcon(warnDisc.transform, "WarnIcon", RoatanVisualAssets.IconExclamationSprite, Color.white, Vector2.zero, new Vector2(62f, 62f));

        CreateText(onlineMatchAbandonConfirmPanel.transform, "ConfirmTitle", "ABANDON ONLINE MATCH?", 40, FontStyles.Bold, RoatanVisualAssets.NotificationCoral, new Vector2(0f, 166f), new Vector2(780f, 62f));

        GameObject msgCard = CreateCard(onlineMatchAbandonConfirmPanel.transform, "ConfirmMsgCard", RoatanVisualAssets.DeepNavyField, new Vector2(0f, 6f), new Vector2(760f, 206f));
        CreateOutline(msgCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
        CreateText(msgCard.transform, "ConfirmBody", "Abandon Online Match? Leaving now counts as a forfeit/abandonment.", 29, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(700f, 162f));

        Button confirmStayBtn = CreatePillButton(onlineMatchAbandonConfirmPanel.transform, "BtnOnlineConfirmStay", "Stay", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -196f), new Vector2(740f, 96f), 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            HideOnlineAbandonConfirmation();
        });
        CreateOutline(confirmStayBtn.transform, RoatanVisualAssets.BrightGold);

        Button confirmAbandonBtn = CreatePillButton(onlineMatchAbandonConfirmPanel.transform, "BtnOnlineConfirmAbandon", "Abandon Match", new Color(0.74f, 0.16f, 0.18f, 1f), new Vector2(0f, -318f), new Vector2(740f, 92f), 32, ConfirmAbandonOnlineMatch);
        CreateOutline(confirmAbandonBtn.transform, new Color(1f, 0.72f, 0.68f, 0.85f));

        onlineMatchAbandonConfirmPanel.SetActive(false);
        onlineMatchMenuOverlay.SetActive(false);
        RefreshOnlineMatchMenuUI();
    }

    private void CreateOnlineMatchToggleRow(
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

    private void OnOnlineTopLeftNavClicked()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (onlineGameView != null && onlineGameView.activeSelf)
        {
            if (isSpectatingMatch)
            {
                LeaveSpectatingMatch();
            }
            else
            {
                OpenOnlineMatchMenu();
            }
            return;
        }

        HideOnline();
        onReturnHome?.Invoke();
    }

    private void RefreshOnlineTopLeftNavButton()
    {
        if (backBtnLabel == null) return;
        bool inGame = onlineGameView != null && onlineGameView.activeSelf;
        if (inGame && !isSpectatingMatch)
        {
            backBtnLabel.text = "Menu";
            if (backBtnIconImg != null)
            {
                backBtnIconImg.sprite = RoatanVisualAssets.IconMenuSprite;
                backBtnIconImg.color = RoatanVisualAssets.BrightGold;
            }
            if (backBtnOutlineImg != null)
            {
                backBtnOutlineImg.color = new Color(0.95f, 0.74f, 0.24f, 0.78f);
            }
        }
        else if (inGame && isSpectatingMatch)
        {
            backBtnLabel.text = "Lobby";
            if (backBtnIconImg != null)
            {
                backBtnIconImg.sprite = RoatanVisualAssets.IconBackChevronSprite;
                backBtnIconImg.color = Color.white;
            }
            if (backBtnOutlineImg != null)
            {
                backBtnOutlineImg.color = new Color(0.32f, 0.48f, 0.62f, 0.50f);
            }
        }
        else
        {
            backBtnLabel.text = "Home";
            if (backBtnIconImg != null)
            {
                backBtnIconImg.sprite = RoatanVisualAssets.IconBackChevronSprite;
                backBtnIconImg.color = Color.white;
            }
            if (backBtnOutlineImg != null)
            {
                backBtnOutlineImg.color = new Color(0.32f, 0.48f, 0.62f, 0.50f);
            }
        }
    }

    private void OpenOnlineMatchMenu()
    {
        if (onlineMatchMenuOverlay == null) return;
        onlineTableTalkUI?.HideAllOverlays();
        HideOnlineAbandonConfirmation();
        RefreshOnlineMatchMenuUI();
        onlineMatchMenuOverlay.transform.SetAsLastSibling();
        onlineMatchMenuOverlay.SetActive(true);
    }

    private void CloseOnlineMatchMenu()
    {
        if (onlineMatchMenuOverlay != null)
        {
            onlineMatchMenuOverlay.SetActive(false);
        }
        HideOnlineAbandonConfirmation();
    }

    private void ShowOnlineAbandonConfirmation()
    {
        if (onlineMatchMenuMainPanel != null) onlineMatchMenuMainPanel.SetActive(false);
        if (onlineMatchAbandonConfirmPanel != null) onlineMatchAbandonConfirmPanel.SetActive(true);
    }

    private void HideOnlineAbandonConfirmation()
    {
        if (onlineMatchAbandonConfirmPanel != null) onlineMatchAbandonConfirmPanel.SetActive(false);
        if (onlineMatchMenuMainPanel != null) onlineMatchMenuMainPanel.SetActive(true);
    }

    private void ConfirmAbandonOnlineMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        CloseOnlineMatchMenu();
        if (onlineEndOverlay != null) onlineEndOverlay.SetActive(false);
        onlineTableTalkUI?.HideAllOverlays();
        ResetOnlineChoosePoserState();
        CancelOnlineShuffle();

        onlineTurnTimerActive = false;
        onlineIsAutoPassTurn = false;
        onlineTurnTimeRemaining = 0f;
        onlineTurnActionDispatched = false;
        onlineSlamArmed = false;
        onlineIsBotControlled = false;
        onlineActiveUserId = -1;
        onlinePossibleMoves = null;
        onlineSelectedDomino = null;
        onlineHand.Clear();
        ClearOnlineBoardVisuals();
        if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
        if (onlineDrawBtn != null) onlineDrawBtn.gameObject.SetActive(false);
        if (onlineSlamBtn != null) onlineSlamBtn.gameObject.SetActive(false);
        RefreshOnlineTakeoverIndicators();
        ChatManager.Instance?.SetActiveRoundChatLocked(false);

        RoatanMatchSessionStore.ActiveMatchSessionData savedSession = pendingSavedSession ?? RoatanMatchSessionStore.LoadValidSession();
        int matchIdToAbandon = activeOnlineMatchId > 0
            ? activeOnlineMatchId
            : (savedSession != null ? savedSession.MatchId : (currentLobby != null ? currentLobby.Id : 0));
        int lobbyIdToAbandon = currentLobby != null
            ? currentLobby.Id
            : (savedSession != null ? savedSession.LobbyId : matchIdToAbandon);
        long playerIdToAbandon = subscribedClient?.User != null
            ? subscribedClient.User.Id
            : (savedSession != null ? savedSession.PlayerId : 0);
        string reconnectTokenToAbandon = savedSession != null && (matchIdToAbandon <= 0 || savedSession.MatchId == matchIdToAbandon)
            ? savedSession.ReconnectToken
            : null;

        if (subscribedClient != null)
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.AbandonMatchFrame(new RejoinSessionRequestDto
            {
                MatchId = matchIdToAbandon,
                LobbyId = lobbyIdToAbandon,
                PlayerId = playerIdToAbandon,
                ReconnectToken = reconnectTokenToAbandon
            }));
        }

        RoatanMatchSessionStore.ClearSession();
        pendingSavedSession = null;
        rejoinModalActive = false;
        if (rejoinModal != null) rejoinModal.SetActive(false);
        activeOnlineMatchId = 0;
        activeOnlineGameChatId = -1;
        currentLobby = null;
        localReady = false;

        // Route directly back to the Online Multiplayer Lobby (never kicking a signed-in user to Home)
        ShowSubView(hubView);
        RefreshHubProfileHeader();
        if (EnsureConnectedForRequest())
        {
            RequestLobbiesList();
            RequestPlayerRoster();
            RequestLeaderboard();
            RequestTeamLeaderboard();
        }
        SetFeedback("Match abandoned — returned to Online Multiplayer Lobby.", RoatanVisualAssets.IslandGold);
    }

    private void RefreshOnlineMatchMenuUI()
    {
        ApplyOnlineMenuToggleVisual(onlineMenuSfxSwitchImg, onlineMenuSfxStatusLabel, RoatanGameSettings.SfxEnabled);
        ApplyOnlineMenuToggleVisual(onlineMenuHapticsSwitchImg, onlineMenuHapticsStatusLabel, RoatanGameSettings.HapticsEnabled);
        ApplyOnlineMenuToggleVisual(onlineMenuGlowSwitchImg, onlineMenuGlowStatusLabel, RoatanGameSettings.PlayableGlowEnabled);
    }

    private static void ApplyOnlineMenuToggleVisual(Image switchImg, TMP_Text statusLabel, bool isOn)
    {
        if (switchImg != null)
        {
            switchImg.sprite = isOn ? RoatanVisualAssets.IconToggleOnSprite : RoatanVisualAssets.IconToggleOffSprite;
        }
        if (statusLabel != null)
        {
            statusLabel.text = isOn ? "ON" : "OFF";
            statusLabel.color = isOn ? new Color(0.32f, 0.92f, 0.58f) : new Color(0.74f, 0.82f, 0.88f);
        }
    }

    private void BuildRejoinModal(Transform safeRoot)
    {
        rejoinModal = CreateStretchPanel(safeRoot, "MatchRejoinModal", new Color(0f, 0f, 0f, 0.78f));

        GameObject card = CreateCard(rejoinModal.transform, "RejoinCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(880f, 680f));
        CreateText(card.transform, "RejoinTitle", "Match in Progress — Rejoin?", 40, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 245f), new Vector2(800f, 64f));
        rejoinModalBodyLabel = CreateText(card.transform, "RejoinBody", "", 27, FontStyles.Normal, Color.white, new Vector2(0f, 92f), new Vector2(780f, 200f));
        rejoinModalTimerLabel = CreateText(card.transform, "RejoinTimer", "Time remaining to rejoin: 60s", 30, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, -35f), new Vector2(780f, 52f));

        rejoinConfirmBtn = CreatePillButton(card.transform, "BtnRejoinMatch", "PLAY (Rejoin)", RoatanVisualAssets.PalmGreen, new Vector2(0f, -145f), new Vector2(540f, 96f), 34, RequestRejoinMatch);
        CreatePillButton(card.transform, "BtnAbandonMatch", "Forfeit / Abandon", RoatanVisualAssets.SunsetCoral, new Vector2(0f, -258f), new Vector2(400f, 80f), 28, RequestAbandonMatch);

        rejoinModal.SetActive(false);
    }

    private void BuildIncomingInviteModal(Transform safeRoot)
    {
        incomingInviteModal = CreateStretchPanel(safeRoot, "IncomingInviteModal", new Color(0f, 0f, 0f, 0.76f));
        GameObject card = CreateCard(incomingInviteModal.transform, "InviteCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(840f, 540f));
        CreateText(card.transform, "InvTitle", "TABLE INVITE", 38, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 195f), new Vector2(760f, 58f));
        incomingInviteBodyLabel = CreateText(card.transform, "InvBody", "", 27, FontStyles.Normal, Color.white, new Vector2(0f, 45f), new Vector2(760f, 180f));

        CreatePillButton(card.transform, "BtnAcceptInvite", "Join Table", RoatanVisualAssets.PalmGreen, new Vector2(0f, -105f), new Vector2(520f, 88f), 32, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            incomingInviteModal.SetActive(false);
            if (pendingIncomingInvite != null && EnsureConnectedForRequest())
            {
                if (currentLobby != null)
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveLobbyFrame());
                    currentLobby = null;
                }
                if (!string.IsNullOrWhiteSpace(pendingIncomingInvite.TableCode))
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyWithCodeFrame(new LobbyCodeDto { Code = pendingIncomingInvite.TableCode }));
                }
                else
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyFrame(new JoinLobbyDto { LobbyIdToJoin = pendingIncomingInvite.TableId }));
                }
            }
            pendingIncomingInvite = null;
        });

        CreatePillButton(card.transform, "BtnDeclineInvite", "Dismiss", new Color(0.24f, 0.22f, 0.26f, 1f), new Vector2(0f, -205f), new Vector2(360f, 70f), 26, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            pendingIncomingInvite = null;
            incomingInviteModal.SetActive(false);
        });

        incomingInviteModal.SetActive(false);
    }

    private void BuildInvitePlayersModal(Transform safeRoot)
    {
        invitePlayersModal = CreateStretchPanel(safeRoot, "InvitePlayersModal", new Color(0f, 0f, 0f, 0.76f));
        GameObject card = CreateCard(invitePlayersModal.transform, "InviteRosterCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(880f, 960f));
        CreateText(card.transform, "Title", "INVITE ONLINE PLAYERS", 34, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-40f, 422f), new Vector2(680f, 54f));
        CreatePillButton(card.transform, "BtnCloseInviteModal", "X", new Color(0.24f, 0.22f, 0.26f, 1f), new Vector2(375f, 422f), new Vector2(68f, 60f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            invitePlayersModal.SetActive(false);
        });

        CreateVerticalScrollList(card.transform, "InviteRosterScroll", new Vector2(28f, 28f), new Vector2(-28f, -110f), out invitePlayersListContent);
        invitePlayersModal.SetActive(false);
    }

    private void BuildChallengeTeamModal(Transform safeRoot)
    {
        challengeTeamModal = CreateStretchPanel(safeRoot, "ChallengeTeamModal", new Color(0f, 0f, 0f, 0.78f));
        GameObject card = CreateCard(challengeTeamModal.transform, "ChallengeTeamCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(840f, 650f));

        CreateText(card.transform, "Header", "CHALLENGE TEAM", 34, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 256f), new Vector2(760f, 52f));
        challengeTeamModalTitle = CreateText(card.transform, "TargetTeam", "Target Crew", 23, FontStyles.Bold, Color.white, new Vector2(0f, 196f), new Vector2(760f, 44f));

        CreateText(card.transform, "ModeLbl", "GAME MODE", 19, FontStyles.Bold, new Color(0.75f, 0.88f, 0.93f), new Vector2(0f, 130f), new Vector2(740f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
        Button btnSixLov = CreatePillButton(card.transform, "BtnChSixLov", "Six-Lov (2v2)", RoatanVisualAssets.IslandGold, new Vector2(-186f, 70f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            challengeSelectedMode = MatchFormat.SIX_LOV;
            RefreshChallengeModalButtons();
        });
        challengeModeSixLovImg = btnSixLov.GetComponent<Image>();

        Button btnTwoBest = CreatePillButton(card.transform, "BtnChTwoBest", "Two-Best (1v1)", new Color(0.14f, 0.22f, 0.28f, 1f), new Vector2(186f, 70f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            challengeSelectedMode = MatchFormat.TWO_BEST;
            RefreshChallengeModalButtons();
        });
        challengeModeTwoBestImg = btnTwoBest.GetComponent<Image>();

        CreateText(card.transform, "VarLbl", "VARIANT", 19, FontStyles.Bold, new Color(0.75f, 0.88f, 0.93f), new Vector2(0f, -4f), new Vector2(740f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
        Button btnDraw = CreatePillButton(card.transform, "BtnChDraw", "Draw", RoatanVisualAssets.BrightLagoon, new Vector2(-186f, -64f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            challengeSelectedVariant = TableStyle.DRAW;
            RefreshChallengeModalButtons();
        });
        challengeVariantDrawImg = btnDraw.GetComponent<Image>();

        Button btnBlock = CreatePillButton(card.transform, "BtnChBlock", "Block (Cerrado)", new Color(0.14f, 0.22f, 0.28f, 1f), new Vector2(186f, -64f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            challengeSelectedVariant = TableStyle.BLOCK;
            RefreshChallengeModalButtons();
        });
        challengeVariantBlockImg = btnBlock.GetComponent<Image>();

        CreatePillButton(card.transform, "BtnSubmitTeamChallenge", "Send Challenge & Open Table", RoatanVisualAssets.PalmGreen, new Vector2(0f, -166f), new Vector2(640f, 80f), 24, SubmitTeamChallenge);
        CreatePillButton(card.transform, "BtnCancelTeamChallenge", "Cancel", new Color(0.24f, 0.22f, 0.26f, 1f), new Vector2(0f, -254f), new Vector2(360f, 64f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            challengeTargetTeam = null;
            challengeTeamModal.SetActive(false);
        });

        RefreshChallengeModalButtons();
        challengeTeamModal.SetActive(false);
    }

    private void BuildIncomingTeamChallengeModal(Transform safeRoot)
    {
        incomingTeamChallengeModal = CreateStretchPanel(safeRoot, "IncomingTeamChallengeModal", new Color(0f, 0f, 0f, 0.80f));
        GameObject card = CreateCard(incomingTeamChallengeModal.transform, "IncomingChallengeCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(840f, 590f));

        incomingTeamChallengeTitle = CreateText(card.transform, "Title", "TEAM CHALLENGE!", 36, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 214f), new Vector2(760f, 54f));
        incomingTeamChallengeBody = CreateText(card.transform, "Body", "A rival crew has challenged your team!", 23, FontStyles.Normal, Color.white, new Vector2(0f, 68f), new Vector2(740f, 210f));

        incomingTeamChallengeAcceptBtn = CreatePillButton(card.transform, "BtnAcceptTeamChallenge", "Accept & Join Table", RoatanVisualAssets.PalmGreen, new Vector2(0f, -110f), new Vector2(600f, 84f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            incomingTeamChallengeModal.SetActive(false);
            TeamChallengeDto ch = pendingTeamChallenge;
            pendingTeamChallenge = null;
            if (ch == null || !EnsureConnectedForRequest()) return;

            if (ch.Status == TeamChallengeStatus.Pending)
            {
                if (currentLobby != null)
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveLobbyFrame());
                    currentLobby = null;
                }
                subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondTeamChallengeFrame(new RespondTeamChallengeDto
                {
                    ChallengeId = ch.ChallengeId,
                    Accept = true
                }));
            }
            else if (ch.Status == TeamChallengeStatus.Accepted)
            {
                if (currentLobby != null && currentLobby.Id == ch.TableId)
                {
                    ShowSubView(lobbyView);
                    RefreshLobbyView();
                    return;
                }
                if (currentLobby != null)
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveLobbyFrame());
                    currentLobby = null;
                }
                if (!string.IsNullOrWhiteSpace(ch.TableCode))
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyWithCodeFrame(new LobbyCodeDto { Code = ch.TableCode }));
                }
                else
                {
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyFrame(new JoinLobbyDto { LobbyIdToJoin = ch.TableId }));
                }
            }
        });
        incomingTeamChallengeAcceptLabel = incomingTeamChallengeAcceptBtn.GetComponentInChildren<TMP_Text>();

        incomingTeamChallengeDeclineBtn = CreatePillButton(card.transform, "BtnDeclineTeamChallenge", "Decline", RoatanVisualAssets.SunsetCoral, new Vector2(0f, -210f), new Vector2(400f, 70f), 23, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            incomingTeamChallengeModal.SetActive(false);
            TeamChallengeDto ch = pendingTeamChallenge;
            pendingTeamChallenge = null;
            if (ch != null && ch.Status == TeamChallengeStatus.Pending && EnsureConnectedForRequest())
            {
                subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondTeamChallengeFrame(new RespondTeamChallengeDto
                {
                    ChallengeId = ch.ChallengeId,
                    Accept = false
                }));
            }
        });
        incomingTeamChallengeDeclineLabel = incomingTeamChallengeDeclineBtn.GetComponentInChildren<TMP_Text>();

        incomingTeamChallengeModal.SetActive(false);
    }

    private void BuildPlayerActionModal(Transform safeRoot)
    {
        playerActionModal = CreateStretchPanel(safeRoot, "PlayerActionModal", new Color(0f, 0f, 0f, 0.80f));
        GameObject card = CreateCard(playerActionModal.transform, "PlayerActionCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(860f, 820f));

        CreateText(card.transform, "Header", "PLAYER PROFILE", 34, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-30f, 354f), new Vector2(680f, 50f));
        CreatePillButton(card.transform, "BtnClosePlayerAction", "X", new Color(0.24f, 0.22f, 0.26f, 1f), new Vector2(368f, 354f), new Vector2(66f, 56f), 26, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            playerActionModal.SetActive(false);
        });

        GameObject avObj = new GameObject("ActionAvatar");
        avObj.transform.SetParent(card.transform, false);
        RectTransform avRect = avObj.AddComponent<RectTransform>();
        avRect.anchoredPosition = new Vector2(0f, 232f);
        avRect.sizeDelta = new Vector2(138f, 138f);
        playerActionAvatarImg = avObj.AddComponent<Image>();
        playerActionAvatarInitials = CreateText(avObj.transform, "Init", "?", 48, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(120f, 88f));
        playerActionAvatarInitials.raycastTarget = false;

        playerActionNameTierLabel = CreateText(card.transform, "NameTier", "Player", 28, FontStyles.Bold, Color.white, new Vector2(0f, 120f), new Vector2(780f, 76f));

        GameObject statsBox = CreateCard(card.transform, "ActionStatsBox", new Color(0.04f, 0.14f, 0.19f, 0.95f), new Vector2(0f, 14f), new Vector2(780f, 118f));
        playerActionStatsLabel = CreateText(statsBox.transform, "StatsTxt", "W/L: 0-0 • Acc: — • Assists: 0 • Avg: —", 21, FontStyles.Bold, new Color(0.86f, 0.95f, 0.98f), Vector2.zero, new Vector2(746f, 102f));

        playerActionChallengeBtn = CreatePillButton(card.transform, "BtnActionChallenge", "Challenge Player (1v1)", RoatanVisualAssets.SunsetCoral, new Vector2(0f, -110f), new Vector2(640f, 78f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            playerActionModal.SetActive(false);
            OpenDirectChallengeModal(selectedActionPlayer);
        });

        playerActionMessageBtn = CreatePillButton(card.transform, "BtnActionMessage", "Send Message", RoatanVisualAssets.BrightLagoon, new Vector2(0f, -204f), new Vector2(640f, 78f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            PlayerActionProfileData target = selectedActionPlayer;
            playerActionModal.SetActive(false);
            if (target != null)
            {
                OpenDirectMessageThread(target.UserId, target.Username);
            }
        });

        playerActionInviteTeamBtn = CreatePillButton(card.transform, "BtnActionInviteTeam", "Invite to Team", RoatanVisualAssets.PalmGreen, new Vector2(0f, -298f), new Vector2(640f, 78f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            PlayerActionProfileData target = selectedActionPlayer;
            playerActionModal.SetActive(false);
            if (target != null && EnsureConnectedForRequest())
            {
                subscribedClient.AddToSendQueue(MessageFrameBuilder.InviteToTeamFrame(new InviteToTeamDto
                {
                    TargetUserId = target.UserId,
                    TargetUsername = target.Username
                }));
                SetFeedback($"Sent team invite to {target.Username}!", RoatanVisualAssets.PalmGreen);
            }
        });

        playerActionModal.SetActive(false);
    }

    private void BuildDirectChallengeModal(Transform safeRoot)
    {
        directChallengeModal = CreateStretchPanel(safeRoot, "DirectChallengeModal", new Color(0f, 0f, 0f, 0.80f));
        GameObject card = CreateCard(directChallengeModal.transform, "DirectChallengeCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(840f, 640f));

        CreateText(card.transform, "Header", "CHALLENGE PLAYER (1v1)", 32, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 250f), new Vector2(760f, 50f));
        directChallengeModalTitle = CreateText(card.transform, "TargetLbl", "Player", 23, FontStyles.Bold, Color.white, new Vector2(0f, 192f), new Vector2(760f, 42f));

        CreateText(card.transform, "ModeHdr", "GAME MODE", 19, FontStyles.Bold, new Color(0.75f, 0.88f, 0.93f), new Vector2(0f, 126f), new Vector2(740f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
        Button btnTwoBest = CreatePillButton(card.transform, "BtnDcTwoBest", "Two-Best (1v1)", RoatanVisualAssets.IslandGold, new Vector2(-186f, 66f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            directChallengeMode = MatchFormat.TWO_BEST;
            RefreshDirectChallengeModalButtons();
        });
        directChallengeTwoBestImg = btnTwoBest.GetComponent<Image>();

        Button btnCutThroat = CreatePillButton(card.transform, "BtnDcCutThroat", "Cut-Throat (1v1)", new Color(0.14f, 0.22f, 0.28f, 1f), new Vector2(186f, 66f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            directChallengeMode = MatchFormat.CUT_THROAT;
            RefreshDirectChallengeModalButtons();
        });
        directChallengeCutThroatImg = btnCutThroat.GetComponent<Image>();

        CreateText(card.transform, "VarHdr", "VARIANT", 19, FontStyles.Bold, new Color(0.75f, 0.88f, 0.93f), new Vector2(0f, -8f), new Vector2(740f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
        Button btnDraw = CreatePillButton(card.transform, "BtnDcDraw", "Draw", RoatanVisualAssets.BrightLagoon, new Vector2(-186f, -68f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            directChallengeVariant = TableStyle.DRAW;
            RefreshDirectChallengeModalButtons();
        });
        directChallengeDrawImg = btnDraw.GetComponent<Image>();

        Button btnBlock = CreatePillButton(card.transform, "BtnDcBlock", "Block (Cerrado)", new Color(0.14f, 0.22f, 0.28f, 1f), new Vector2(186f, -68f), new Vector2(356f, 68f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            directChallengeVariant = TableStyle.BLOCK;
            RefreshDirectChallengeModalButtons();
        });
        directChallengeBlockImg = btnBlock.GetComponent<Image>();

        CreatePillButton(card.transform, "BtnSubmitDirectChallenge", "Send 1v1 Challenge", RoatanVisualAssets.PalmGreen, new Vector2(0f, -168f), new Vector2(600f, 78f), 24, SubmitDirectChallenge);
        CreatePillButton(card.transform, "BtnCancelDirectChallenge", "Cancel", new Color(0.24f, 0.22f, 0.26f, 1f), new Vector2(0f, -254f), new Vector2(340f, 62f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            directChallengeModal.SetActive(false);
        });

        RefreshDirectChallengeModalButtons();
        directChallengeModal.SetActive(false);
    }

    private void BuildIncomingDirectChallengeModal(Transform safeRoot)
    {
        incomingDirectChallengeModal = CreateStretchPanel(safeRoot, "IncomingDirectChallengeModal", new Color(0f, 0f, 0f, 0.80f));
        GameObject card = CreateCard(incomingDirectChallengeModal.transform, "IncomingDcCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(840f, 540f));

        CreateText(card.transform, "Title", "1v1 PLAYER CHALLENGE!", 34, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 194f), new Vector2(760f, 52f));
        incomingDirectChallengeBody = CreateText(card.transform, "Body", "A player challenged you to a 1v1 match!", 23, FontStyles.Normal, Color.white, new Vector2(0f, 54f), new Vector2(740f, 190f));

        CreatePillButton(card.transform, "BtnAcceptDirectChallenge", "Accept", RoatanVisualAssets.PalmGreen, new Vector2(0f, -104f), new Vector2(560f, 82f), 26, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            incomingDirectChallengeModal.SetActive(false);
            DirectChallengeDto ch = pendingDirectChallenge;
            pendingDirectChallenge = null;
            if (ch != null && EnsureConnectedForRequest())
            {
                subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondDirectChallengeFrame(new RespondDirectChallengeDto
                {
                    ChallengeId = ch.ChallengeId,
                    Accept = true
                }));
            }
        });

        CreatePillButton(card.transform, "BtnIgnoreDirectChallenge", "Ignore", new Color(0.28f, 0.24f, 0.26f, 1f), new Vector2(0f, -200f), new Vector2(400f, 68f), 23, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            incomingDirectChallengeModal.SetActive(false);
            DirectChallengeDto ch = pendingDirectChallenge;
            pendingDirectChallenge = null;
            if (ch != null && EnsureConnectedForRequest())
            {
                subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondDirectChallengeFrame(new RespondDirectChallengeDto
                {
                    ChallengeId = ch.ChallengeId,
                    Accept = false
                }));
            }
        });

        incomingDirectChallengeModal.SetActive(false);
    }

    private void BuildOAuthWaitingModal(Transform safeRoot)
    {
        oauthWaitingModal = CreateStretchPanel(safeRoot, "OAuthWaitingModal", new Color(0f, 0f, 0f, 0.78f));
        GameObject card = CreateCard(oauthWaitingModal.transform, "OAuthWaitCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(840f, 460f));
        CreateText(card.transform, "Title", "BROWSER SIGN-IN", 36, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 155f), new Vector2(760f, 54f));
        oauthWaitingLabel = CreateText(card.transform, "Body", "Complete sign-in in your browser...", 25, FontStyles.Normal, Color.white, new Vector2(0f, 20f), new Vector2(740f, 160f));
        CreatePillButton(card.transform, "BtnCancelOAuth", "Cancel", RoatanVisualAssets.SunsetCoral, new Vector2(0f, -135f), new Vector2(380f, 76f), 26, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            FailPendingOAuthFlow("Sign-in canceled or timed out. Please try again.");
        });
        oauthWaitingModal.SetActive(false);
    }

    private void BuildProfileModal(Transform safeRoot)
    {
        profileModal = CreateStretchPanel(safeRoot, "PlayerProfileModal", new Color(0f, 0f, 0f, 0.82f));
        GameObject card = CreateCard(profileModal.transform, "ProfileCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(920f, 1150f));
        CreateOutline(card.transform, new Color(0.95f, 0.74f, 0.24f, 0.88f));

        CreateText(card.transform, "Title", "PLAYER PROFILE", 42, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(-34f, 504f), new Vector2(720f, 62f));
        CreateCircleButton(card.transform, "BtnCloseProfile", "X", new Color(0.14f, 0.19f, 0.26f, 1f), new Vector2(394f, 504f), 78f, 34, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            profileModal.SetActive(false);
        });

        // Large Gold-Rimmed Circular Avatar (204x204)
        GameObject avObj = new GameObject("ProfileAvatar");
        avObj.transform.SetParent(card.transform, false);
        RectTransform avRect = avObj.AddComponent<RectTransform>();
        avRect.anchoredPosition = new Vector2(0f, 340f);
        avRect.sizeDelta = new Vector2(204f, 204f);
        profileModalAvatarImg = avObj.AddComponent<Image>();
        CreateCircleRing(avObj.transform, RoatanVisualAssets.BrightGold, 12f);
        profileModalAvatarInitials = CreateText(avObj.transform, "Init", "?", 70, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(174f, 120f));
        profileModalAvatarInitials.raycastTarget = false;

        profileModalNameLabel = CreateText(card.transform, "PName", "Player", 40, FontStyles.Bold, Color.white, new Vector2(0f, 198f), new Vector2(820f, 56f));
        profileModalEmailLabel = CreateText(card.transform, "PEmail", "player@example.com", 26, FontStyles.Normal, new Color(0.82f, 0.93f, 0.97f), new Vector2(0f, 142f), new Vector2(820f, 40f));

        GameObject badge = CreateCard(card.transform, "ProviderBadge", new Color(0.08f, 0.27f, 0.35f, 0.96f), new Vector2(0f, 80f), new Vector2(520f, 54f));
        CreateOutline(badge.transform, new Color(0.24f, 0.62f, 0.68f, 0.55f));
        profileModalProviderBadge = CreateText(badge.transform, "BadgeTxt", "Signed in with Email", 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, Vector2.zero, new Vector2(480f, 40f));

        GameObject statsCard = CreateCard(card.transform, "StatsCard", RoatanVisualAssets.DeepNavyField, new Vector2(0f, -14f), new Vector2(836f, 126f));
        CreateOutline(statsCard.transform, new Color(0.95f, 0.74f, 0.24f, 0.55f));
        profileModalStatsLabel = CreateText(statsCard.transform, "StatsTxt", "[Sailor] • 1000 Elo", 27, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(796f, 108f));

        profileModalStatusLabel = CreateText(card.transform, "StatusTxt", "", 22, FontStyles.Italic, RoatanVisualAssets.IslandGold, new Vector2(0f, -94f), new Vector2(820f, 40f));

        // Tall Teal Change Photo Button with Camera Icon
        Button changePhotoBtn = CreatePillButton(card.transform, "BtnChangePhoto", "", RoatanVisualAssets.BrightLagoon, new Vector2(0f, -172f), new Vector2(740f, 92f), 30, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RoatanAndroidPhotoPicker.PickPhoto(
                b64 =>
                {
                    if (EnsureConnectedForRequest())
                    {
                        if (profileModalStatusLabel != null)
                        {
                            profileModalStatusLabel.text = "Uploading profile photo...";
                            profileModalStatusLabel.color = RoatanVisualAssets.IslandGold;
                        }
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.UpdateProfileAvatarFrame(new UpdateProfileAvatarDto
                        {
                            AvatarBase64 = b64
                        }));
                    }
                },
                err =>
                {
                    if (profileModalStatusLabel != null)
                    {
                        profileModalStatusLabel.text = err;
                        profileModalStatusLabel.color = RoatanVisualAssets.SunsetCoral;
                    }
                    SetFeedback(err, RoatanVisualAssets.SunsetCoral);
                });
        });
        CreateIcon(changePhotoBtn.transform, "CamIco", RoatanVisualAssets.IconCameraSprite, Color.white, new Vector2(-152f, 0f), new Vector2(40f, 40f));
        TMP_Text cpLbl = CreateText(changePhotoBtn.transform, "CamTxt", "Change Photo", 31, FontStyles.Bold, Color.white, new Vector2(24f, 0f), new Vector2(360f, 56f));
        cpLbl.raycastTarget = false;
        profileChangePhotoBtnObj = changePhotoBtn.gameObject;

        profileAdoptSocialBtn = CreatePillButton(card.transform, "BtnAdoptSocialPhoto", "Adopt Social Photo", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -278f), new Vector2(740f, 84f), 28, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            string url = subscribedClient?.User?.AvatarUrl;
            if (!string.IsNullOrWhiteSpace(url))
            {
                StartCoroutine(AdoptSocialPhotoCoroutine(url, silent: false));
            }
        });
        profileAdoptSocialBtn.gameObject.SetActive(false);

        // Tall Green Sign Up / Sign In CTA shown only for Guest sessions
        Button profileGuestUpgradeBtn = CreatePillButton(card.transform, "BtnProfileGuestUpgrade", "Sign Up / Sign In", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -242f), new Vector2(740f, 96f), 32, () => UpgradeGuestToAccount(openRegisterTab: true));
        CreateOutline(profileGuestUpgradeBtn.transform, new Color(0.45f, 0.94f, 0.64f, 0.65f));
        profileGuestUpgradeBtnObj = profileGuestUpgradeBtn.gameObject;
        profileGuestUpgradeBtnObj.SetActive(false);

        // Tall Red Delete Account Button with Trash Icon
        Button delBtn = CreatePillButton(card.transform, "BtnDeleteAccount", "", new Color(0.74f, 0.16f, 0.18f, 1f), new Vector2(0f, -396f), new Vector2(740f, 88f), 29, OpenDeleteAccountModal);
        CreateIcon(delBtn.transform, "TrashIco", RoatanVisualAssets.IconTrashSprite, Color.white, new Vector2(-160f, 0f), new Vector2(38f, 38f));
        TMP_Text delLbl = CreateText(delBtn.transform, "DelTxt", "Delete Account", 30, FontStyles.Bold, Color.white, new Vector2(24f, 0f), new Vector2(360f, 54f));
        delLbl.raycastTarget = false;
        profileDeleteAccountBtnObj = delBtn.gameObject;

        CreatePillButton(card.transform, "BtnProfileDone", "Close", RoatanVisualAssets.InactiveSlate, new Vector2(0f, -504f), new Vector2(480f, 78f), 29, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            profileModal.SetActive(false);
        });

        profileModal.SetActive(false);
    }

    private void BuildDeleteAccountModal(Transform safeRoot)
    {
        deleteAccountModal = CreateStretchPanel(safeRoot, "DeleteAccountModal", new Color(0f, 0f, 0f, 0.84f));
        GameObject card = CreateCard(deleteAccountModal.transform, "DeleteCard", RoatanVisualAssets.DarkSlate, Vector2.zero, new Vector2(860f, 680f));

        CreateText(card.transform, "Title", "DELETE ACCOUNT?", 38, FontStyles.Bold, RoatanVisualAssets.SunsetCoral, new Vector2(0f, 265f), new Vector2(780f, 56f));
        CreateText(card.transform, "WarnBody", "This will permanently delete your account, profile photo, and Elo history, and remove you from all tables.\n\nType DELETE or tap Confirm to permanently delete your account:", 23, FontStyles.Normal, Color.white, new Vector2(0f, 130f), new Vector2(780f, 175f));

        deleteConfirmInput = CreateInputField(card.transform, "DeleteConfirmInput", "Type DELETE to confirm", "", new Vector2(0f, -2f), new Vector2(680f, 72f));
        deleteConfirmErrorLabel = CreateText(card.transform, "DelErr", "", 20, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, -72f), new Vector2(760f, 44f));

        Button confirmBtn = CreatePillButton(card.transform, "BtnConfirmDeleteAccount", "Confirm Delete", new Color(0.74f, 0.16f, 0.18f, 1f), new Vector2(0f, -162f), new Vector2(620f, 86f), 27, SubmitDeleteAccountConfirmed);
        deleteConfirmBtnLabel = confirmBtn.GetComponentInChildren<TMP_Text>();

        CreatePillButton(card.transform, "BtnCancelDeleteAccount", "Cancel", new Color(0.22f, 0.26f, 0.30f, 1f), new Vector2(0f, -264f), new Vector2(380f, 72f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            deleteConfirmSecondTapArmed = false;
            deleteAccountModal.SetActive(false);
        });

        deleteAccountModal.SetActive(false);
    }

    private void BuildGuestGateModal(Transform safeRoot)
    {
        guestGateModal = CreateStretchPanel(safeRoot, "GuestGateModal", new Color(0f, 0f, 0f, 0.78f));
        GameObject card = CreateCard(guestGateModal.transform, "GuestGateCard", RoatanVisualAssets.DeepNavyCard, Vector2.zero, new Vector2(880f, 610f));
        CreateOutline(card.transform, new Color(0.95f, 0.74f, 0.24f, 0.90f));

        CreateText(card.transform, "GuestGateTitle", "GUEST MODE • INCOGNITO", 36, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 224f), new Vector2(800f, 54f));
        guestGateModalBody = CreateText(card.transform, "GuestGateBody", GuestIncognitoPromptMessage, 25, FontStyles.Normal, new Color(0.88f, 0.96f, 0.98f), new Vector2(0f, 108f), new Vector2(800f, 130f));

        Button createBtn = CreatePillButton(card.transform, "BtnGuestGateCreate", "Create Account", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -26f), new Vector2(680f, 86f), 30, () => UpgradeGuestToAccount(openRegisterTab: true));
        CreateOutline(createBtn.transform, new Color(0.45f, 0.94f, 0.64f, 0.65f));

        CreatePillButton(card.transform, "BtnGuestGateSignIn", "Sign In", RoatanVisualAssets.BrightLagoon, new Vector2(0f, -130f), new Vector2(680f, 80f), 28, () => UpgradeGuestToAccount(openRegisterTab: false));

        CreatePillButton(card.transform, "BtnGuestGateDismiss", "Keep Playing as Guest", RoatanVisualAssets.InactiveSlate, new Vector2(0f, -230f), new Vector2(480f, 72f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            guestGateModal.SetActive(false);
        });

        guestGateModal.SetActive(false);
    }

    // ==================== HELPERS ====================

    private void ShowSubView(GameObject target)
    {
        bool enteringGame = target == onlineGameView;
        bool onAuthView = target == authView;
        authView.SetActive(onAuthView);
        hubView.SetActive(target == hubView);
        lobbyView.SetActive(target == lobbyView);
        onlineGameView.SetActive(enteringGame);
        if (onlineTopConnBadgeObj != null)
        {
            onlineTopConnBadgeObj.SetActive(!enteringGame);
            RectTransform badgeRect = onlineTopConnBadgeObj.GetComponent<RectTransform>();
            if (badgeRect != null)
            {
                badgeRect.anchoredPosition = onAuthView ? new Vector2(-150f, 0f) : new Vector2(-24f, 0f);
            }
        }
        // Keep Online Lobby & Table Waiting Room top bar clean by hiding the Edit / Settings shortcut outside Auth & live match
        if (onlineEditServerBtnObj != null) onlineEditServerBtnObj.SetActive(onAuthView);
        if (onlineMatchSettingsBtnObj != null) onlineMatchSettingsBtnObj.SetActive(enteringGame);
        if (onlineMatchSfxBtnObj != null) onlineMatchSfxBtnObj.SetActive(enteringGame);
        if (onlineTableTalkBtn != null) onlineTableTalkBtn.gameObject.SetActive(enteringGame && !isSpectatingMatch);
        if (!enteringGame)
        {
            CloseOnlineMatchMenu();
            onlineTableTalkUI?.HideAllOverlays();
        }
        else
        {
            RefreshOnlineSettingsHud();
        }
        RefreshOnlineTopLeftNavButton();
        if (onlineToastCardObj != null)
        {
            onlineToastCardObj.SetActive(!enteringGame);
        }
        if (enteringGame)
        {
            ClearFeedback();
        }
        if (target != authView)
        {
            SetServerSettingsExpanded(false);
        }
        if (target == hubView)
        {
            if (activeHubTab == HubBrowserTab.Chat)
            {
                if (chatShowingDirectMessages)
                {
                    EnsureActiveDmPartnerForViewing(preferUnreadPartner: false);
                }
                ClearCurrentChatChannelUnread();
                RefreshChatTabUI();
            }
            else
            {
                UpdateChatTabUnreadBadges();
            }
        }
    }

    private void SelectAuthTab(bool isSignIn)
    {
        CancelPendingManualAuth(clearFeedback: true);
        ClearAuthError();
        signInPanel.SetActive(isSignIn);
        registerPanel.SetActive(!isSignIn);
        signInTabImg.color = isSignIn ? RoatanVisualAssets.DarkTealButton : RoatanVisualAssets.InactiveSlate;
        registerTabImg.color = !isSignIn ? RoatanVisualAssets.DarkTealButton : RoatanVisualAssets.InactiveSlate;
        if (signInTabLabel != null) signInTabLabel.color = isSignIn ? RoatanVisualAssets.BrightGold : Color.white;
        if (registerTabLabel != null) registerTabLabel.color = !isSignIn ? RoatanVisualAssets.BrightGold : Color.white;
    }

    private void ToggleLoginPasswordVisibility()
    {
        RoatanSoundFX.Instance?.PlayTap();
        loginPassVisible = !loginPassVisible;
        ApplyPasswordFieldVisibility(loginPassInput, loginShowPassLabel, loginPassVisible);
    }

    private void ToggleRegisterPasswordVisibility()
    {
        RoatanSoundFX.Instance?.PlayTap();
        regPassVisible = !regPassVisible;
        ApplyPasswordFieldVisibility(regPassInput, regShowPassLabel, regPassVisible);
    }

    private static void ApplyPasswordFieldVisibility(TMP_InputField field, TMP_Text toggleLabel, bool visible)
    {
        if (field != null)
        {
            field.contentType = visible ? TMP_InputField.ContentType.Standard : TMP_InputField.ContentType.Password;
            field.ForceLabelUpdate();
        }
        if (toggleLabel != null)
        {
            toggleLabel.text = visible ? "Hide" : "Show";
        }
    }

    private void UpdatePasswordChecklist(string password)
    {
        string value = password ?? string.Empty;
        bool hasLen = value.Length >= 8;
        bool hasCap = HasCapitalRegex.IsMatch(value);
        bool hasNumSym = HasNumberOrSymbolRegex.IsMatch(value);

        Color okColor = new Color(0.32f, 0.90f, 0.56f, 1f);
        Color pendingColor = new Color(0.70f, 0.80f, 0.84f, 1f);

        if (passRuleLenLabel != null)
        {
            passRuleLenLabel.text = hasLen ? "✓ 8+ chars" : "○ 8+ chars";
            passRuleLenLabel.color = hasLen ? okColor : pendingColor;
        }
        if (passRuleCapLabel != null)
        {
            passRuleCapLabel.text = hasCap ? "✓ 1 Capital (A-Z)" : "○ 1 Capital (A-Z)";
            passRuleCapLabel.color = hasCap ? okColor : pendingColor;
        }
        if (passRuleNumSymLabel != null)
        {
            passRuleNumSymLabel.text = hasNumSym ? "✓ 1 Number / !@#$%" : "○ 1 Number / !@#$%";
            passRuleNumSymLabel.color = hasNumSym ? okColor : pendingColor;
        }
    }

    private void ShowAuthError(string message)
    {
        if (authErrorBannerObj == null || authErrorBannerText == null) return;
        authErrorBannerText.text = message;
        authErrorBannerObj.SetActive(!string.IsNullOrWhiteSpace(message));
    }

    private void ClearAuthError()
    {
        if (authErrorBannerObj != null) authErrorBannerObj.SetActive(false);
    }

    private static string FormatFriendlyError(ResponseDto dto, string fallback)
    {
        if (dto != null && !string.IsNullOrWhiteSpace(dto.ErrorMessage))
        {
            return dto.ErrorMessage;
        }
        if (dto == null || !dto.ErrorType.HasValue)
        {
            return fallback;
        }

        switch (dto.ErrorType.Value)
        {
            case ErrorTypes.InvalidPasswordFormat:
                return "Password must be at least 8 characters and include at least one capital letter (A-Z) and one number or special character (!@#$%).";
            case ErrorTypes.InvalidEmailFormat:
                return "Please enter a valid email address.";
            case ErrorTypes.LoginTooLong:
                return "Username must be 3–16 letters or numbers.";
            case ErrorTypes.InvalidDateFormat:
                return "Please enter a valid date of birth (MM/DD/YYYY).";
            case ErrorTypes.UserAlreadyExist:
                return "An account with that email or username already exists.";
            case ErrorTypes.UserNotFound:
                return "No account found with that username or email.";
            case ErrorTypes.WrongLoggingOrPassword:
                return "Incorrect username or password. Please try again.";
            case ErrorTypes.UserAlreadyLoggedIn:
                return "This account is already signed in on another device.";
            case ErrorTypes.LobbyFull:
                return "This table is full.";
            case ErrorTypes.LobbyNotFound:
                return "Table not found. Check the code and try again.";
            case ErrorTypes.AlreadyInALobby:
                return "You are already seated at a table.";
            case ErrorTypes.CreationLobbyFailed:
                return "You already host an active table.";
            case ErrorTypes.GuestActionNotAllowed:
                return GuestIncognitoPromptMessage;
            case ErrorTypes.AccountBanned:
                return "This account has been suspended. Please contact support for assistance.";
            default:
                return fallback;
        }
    }

    private void SelectHubBrowserTab(HubBrowserTab tab, bool autoSelectUnreadDm = true)
    {
        if (tab == HubBrowserTab.Teams &&
            !CheckOnlineFeatureOrShowPremium(
                RoatanRemoteConfigManager.FeatureTeamsCrews,
                "Teams & Crews",
                "Teams & Crews requires Roatán Domino Premium to create crews, recruit padnas, and enter team challenges."))
        {
            return;
        }

        activeHubTab = tab;
        if (hubTablesScrollObj != null) hubTablesScrollObj.SetActive(tab == HubBrowserTab.Tables);
        if (hubPlayersScrollObj != null) hubPlayersScrollObj.SetActive(tab == HubBrowserTab.Players);
        if (hubLeaderboardViewObj != null) hubLeaderboardViewObj.SetActive(tab == HubBrowserTab.Leaderboard);
        if (hubTeamsScrollObj != null) hubTeamsScrollObj.SetActive(tab == HubBrowserTab.Teams);
        if (hubChatViewObj != null) hubChatViewObj.SetActive(tab == HubBrowserTab.Chat);

        Color inactive = RoatanVisualAssets.InactiveSlate;
        Color darkInk = new Color(0.06f, 0.10f, 0.14f, 1f);
        if (hubTablesTabImg != null) hubTablesTabImg.color = tab == HubBrowserTab.Tables ? RoatanVisualAssets.BrightLagoon : inactive;
        if (hubPlayersTabImg != null) hubPlayersTabImg.color = tab == HubBrowserTab.Players ? RoatanVisualAssets.BrightLagoon : inactive;
        if (hubLeaderboardTabImg != null) hubLeaderboardTabImg.color = tab == HubBrowserTab.Leaderboard ? RoatanVisualAssets.BrightGold : inactive;
        if (hubTeamsTabImg != null) hubTeamsTabImg.color = tab == HubBrowserTab.Teams ? RoatanVisualAssets.VibrantGreen : inactive;
        if (hubChatTabImg != null) hubChatTabImg.color = tab == HubBrowserTab.Chat ? RoatanVisualAssets.BrightLagoon : inactive;
        if (hubLeaderboardTabLabel != null)
        {
            hubLeaderboardTabLabel.color = tab == HubBrowserTab.Leaderboard ? darkInk : Color.white;
        }
        if (hubLeaderboardTabIconImg != null)
        {
            hubLeaderboardTabIconImg.color = tab == HubBrowserTab.Leaderboard ? darkInk : RoatanVisualAssets.IslandGold;
        }
        if (hubTablesTabIconImg != null) hubTablesTabIconImg.color = tab == HubBrowserTab.Tables ? Color.white : RoatanVisualAssets.IslandGold;
        if (hubPlayersTabIconImg != null) hubPlayersTabIconImg.color = tab == HubBrowserTab.Players ? Color.white : RoatanVisualAssets.IslandGold;
        if (hubTeamsTabIconImg != null) hubTeamsTabIconImg.color = tab == HubBrowserTab.Teams ? Color.white : RoatanVisualAssets.IslandGold;
        if (hubChatTabIconImg != null) hubChatTabIconImg.color = tab == HubBrowserTab.Chat ? Color.white : RoatanVisualAssets.IslandGold;

        if (tab == HubBrowserTab.Players)
        {
            RefreshPlayersRosterUI();
        }
        else if (tab == HubBrowserTab.Leaderboard)
        {
            RefreshLeaderboardUI();
            RefreshTeamLeaderboardUI();
            if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
            {
                RequestLeaderboard();
                RequestTeamLeaderboard();
                RequestMyTeam();
            }
        }
        else if (tab == HubBrowserTab.Teams)
        {
            RefreshTeamsTabUI();
            if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
            {
                RequestMyTeam();
                RequestTeamsList();
                RequestOpenTeamChallenges();
            }
        }
        else if (tab == HubBrowserTab.Chat)
        {
            if (myTeamDetails?.TeamInfo == null && !chatShowingDirectMessages)
            {
                chatShowingDirectMessages = true;
            }
            if (chatShowingDirectMessages)
            {
                EnsureActiveDmPartnerForViewing(preferUnreadPartner: autoSelectUnreadDm);
            }
            ClearCurrentChatChannelUnread();
            RefreshChatTabUI();
            if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
            {
                RequestChatHistories();
            }
        }
    }

    // ==================== TEAMS / CREWS HUB & ROSTER MANAGEMENT ====================

    private void OnGetTeamsResponse(ResponseObjectDto<TeamsListDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        latestTeamsList = dto.Object;
        if (myTeamDetails == null)
        {
            myTeamDetails = new MyTeamDetailsDto
            {
                PendingInvites = dto.Object.PendingInvites ?? new List<TeamInviteDto>()
            };
        }
        else if (myTeamDetails.TeamInfo == null && dto.Object.PendingInvites != null)
        {
            myTeamDetails.PendingInvites = dto.Object.PendingInvites;
        }
        UpdateTeamsTabBadge();
        if (activeHubTab == HubBrowserTab.Teams)
        {
            RefreshTeamsTabUI();
        }
    }

    private void OnTeamMutationOrDetailsResponse(ResponseObjectDto<MyTeamDetailsDto> dto)
    {
        if (dto == null) return;
        if (!dto.OkResult)
        {
            string err = FormatFriendlyError(dto, "Team action failed.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        if (dto.Object != null)
        {
            myTeamDetails = dto.Object;
            if (myTeamDetails.TeamInfo != null && editTeamDraftTeamId != myTeamDetails.TeamInfo.Id)
            {
                SyncEditTeamDraftFromTeamInfo(myTeamDetails.TeamInfo);
            }
            else if (myTeamDetails.TeamInfo == null)
            {
                editTeamDraftTeamId = -1;
            }

            if (!string.IsNullOrWhiteSpace(myTeamDetails.StatusMessage))
            {
                SetFeedback(myTeamDetails.StatusMessage, RoatanVisualAssets.PalmGreen);
            }
        }

        UpdateTeamsTabBadge();
        if (activeHubTab == HubBrowserTab.Teams)
        {
            RefreshTeamsTabUI();
        }
        RefreshTeamLeaderboardUI();
        if (myTeamDetails?.TeamInfo == null && isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
        {
            RequestTeamsList();
        }
    }

    private void UpdateTeamsTabBadge()
    {
        if (hubTeamsTabLabel != null)
        {
            // Keep the Teams tab permanently labeled "Teams" (never replace with player's [TAG])
            hubTeamsTabLabel.text = "Teams";
        }
        if (hubTeamsPendingBadgeObj != null)
        {
            int pendingCount = myTeamDetails?.TeamInfo != null
                ? (myTeamDetails.PendingRequests != null ? myTeamDetails.PendingRequests.Count : 0)
                : GetPendingTeamInvites().Count;
            hubTeamsPendingBadgeObj.SetActive(pendingCount > 0);
        }
    }

    private List<TeamInviteDto> GetPendingTeamInvites()
    {
        if (myTeamDetails?.PendingInvites != null && myTeamDetails.PendingInvites.Count > 0)
        {
            return myTeamDetails.PendingInvites;
        }
        if (latestTeamsList?.PendingInvites != null)
        {
            return latestTeamsList.PendingInvites;
        }
        return new List<TeamInviteDto>();
    }

    private void SyncEditTeamDraftFromTeamInfo(TeamInfoDto info)
    {
        if (info == null) return;
        editTeamDraftTeamId = info.Id;
        editTeamNameDraft = info.Name ?? string.Empty;
        editTeamTagDraft = info.Tag ?? string.Empty;
        editTeamJoinPolicy = info.JoinPolicy;
        editTeamActivityReq = info.ActivityRequirement;
        editTeamMinEloIndex = FindClosestMinEloOptionIndex(info.MinElo);
    }

    private static int FindClosestMinEloOptionIndex(int minElo)
    {
        int bestIdx = 0;
        for (int i = 0; i < TeamMinEloOptions.Length; i++)
        {
            if (TeamMinEloOptions[i] <= minElo) bestIdx = i;
        }
        return bestIdx;
    }

    private static string FormatMinEloOptionLabel(int minElo)
    {
        if (minElo <= RoatanRankTierHelper.MinElo)
        {
            return "Any Elo (100+)";
        }
        string tierName = RoatanRankTierHelper.FromElo(minElo).GetDisplayName();
        return $"{tierName} ({minElo}+)";
    }

    private void RefreshTeamsTabUI()
    {
        if (teamsContentRoot == null) return;
        foreach (GameObject go in spawnedTeamSectionObjs) Destroy(go);
        spawnedTeamSectionObjs.Clear();

        if (myTeamDetails?.TeamInfo != null)
        {
            BuildMyTeamDashboardUI(myTeamDetails);
        }
        else
        {
            BuildNoTeamHubUI();
        }
    }

    private void BuildNoTeamHubUI()
    {
        bool isGuest = IsCurrentUserGuest();

        if (isGuest)
        {
            GameObject guestNotice = CreateCard(teamsContentRoot, "GuestTeamsNoticeCard", new Color(0.11f, 0.24f, 0.30f, 0.98f), Vector2.zero, new Vector2(900f, 188f));
            guestNotice.AddComponent<LayoutElement>().preferredHeight = 188f;
            CreateOutline(guestNotice.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f));
            CreateText(guestNotice.transform, "GuestNoticeHdr", "GUEST MODE • TEAMS LOCKED", 24, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 58f), new Vector2(844f, 36f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(guestNotice.transform, "GuestNoticeBody", GuestIncognitoPromptMessage, 21, FontStyles.Normal, new Color(0.88f, 0.96f, 0.98f), new Vector2(0f, 6f), new Vector2(844f, 54f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreatePillButton(guestNotice.transform, "BtnGuestTeamsUpgrade", "Sign Up / Sign In", RoatanVisualAssets.VibrantGreen, new Vector2(0f, -54f), new Vector2(520f, 56f), 24, () => UpgradeGuestToAccount(openRegisterTab: true));
            spawnedTeamSectionObjs.Add(guestNotice);
        }

        // 1. Pending Team Invites Banner (Accept / Decline)
        List<TeamInviteDto> invites = isGuest ? new List<TeamInviteDto>() : GetPendingTeamInvites();
        if (invites.Count > 0)
        {
            GameObject invHdr = CreateCard(teamsContentRoot, "PendingInvitesHdr", new Color(0.11f, 0.30f, 0.34f, 0.96f), Vector2.zero, new Vector2(860f, 44f));
            invHdr.AddComponent<LayoutElement>().preferredHeight = 44f;
            CreateText(invHdr.transform, "Title", $"PENDING TEAM INVITES ({invites.Count})", 20, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(820f, 34f)).alignment = TextAlignmentOptions.MidlineLeft;
            spawnedTeamSectionObjs.Add(invHdr);

            foreach (TeamInviteDto invite in invites)
            {
                TeamInviteDto capturedInv = invite;
                GameObject invRow = CreateCard(teamsContentRoot, $"TeamInvite_{invite.InviteId}", new Color(0.08f, 0.26f, 0.30f, 0.98f), Vector2.zero, new Vector2(860f, 108f));
                invRow.AddComponent<LayoutElement>().preferredHeight = 108f;

                string teamBadge = RoatanRankTierHelper.FormatRichBadge(invite.TeamElo);
                CreateText(invRow.transform, "InvTeam", $"[{invite.TeamTag}] {invite.TeamName}  <size=17>{teamBadge}</size>", 21, FontStyles.Bold, Color.white, new Vector2(-135f, 20f), new Vector2(540f, 36f)).alignment = TextAlignmentOptions.MidlineLeft;
                CreateText(invRow.transform, "InvBy", $"Invited by {invite.InvitedByUsername}", 18, FontStyles.Italic, new Color(0.78f, 0.92f, 0.96f), new Vector2(-135f, -20f), new Vector2(540f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;

                CreatePillButton(invRow.transform, "BtnAcceptTeamInvite", "Accept", RoatanVisualAssets.PalmGreen, new Vector2(214f, 0f), new Vector2(138f, 60f), 20, () =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    if (!EnsureConnectedForRequest()) return;
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondTeamInviteFrame(new RespondTeamInviteDto
                    {
                        InviteId = capturedInv.InviteId,
                        Accept = true
                    }));
                });

                CreatePillButton(invRow.transform, "BtnDeclineTeamInvite", "Decline", RoatanVisualAssets.SunsetCoral, new Vector2(358f, 0f), new Vector2(132f, 60f), 19, () =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    if (!EnsureConnectedForRequest()) return;
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondTeamInviteFrame(new RespondTeamInviteDto
                    {
                        InviteId = capturedInv.InviteId,
                        Accept = false
                    }));
                });

                spawnedTeamSectionObjs.Add(invRow);
            }
        }

        // 2. Enlarged Create Team Form Card
        GameObject createCard = CreateCard(teamsContentRoot, "CreateTeamCard", isGuest ? new Color(0.06f, 0.14f, 0.20f, 0.86f) : new Color(0.07f, 0.20f, 0.28f, 0.97f), Vector2.zero, new Vector2(900f, 404f));
        createCard.AddComponent<LayoutElement>().preferredHeight = 404f;
        CreateOutline(createCard.transform, isGuest ? new Color(0.46f, 0.54f, 0.62f, 0.45f) : new Color(0.95f, 0.74f, 0.24f, 0.65f));

        CreateIcon(createCard.transform, "CreateShieldIco", RoatanVisualAssets.IconShieldSprite, isGuest ? new Color(0.62f, 0.70f, 0.76f) : RoatanVisualAssets.BrightGold, new Vector2(-410f, 166f), new Vector2(34f, 34f));
        CreateText(createCard.transform, "CreateTeamHdr", isGuest ? "CREATE A TEAM / CREW  [ACCOUNT REQUIRED]" : "CREATE A TEAM / CREW", 26, FontStyles.Bold, isGuest ? new Color(0.74f, 0.82f, 0.88f) : RoatanVisualAssets.BrightGold, new Vector2(18f, 166f), new Vector2(812f, 40f)).alignment = TextAlignmentOptions.MidlineLeft;

        TMP_InputField nameInput = CreateInputField(createCard.transform, "CreateTeamName", "Team Name (3-24 chars)", createTeamNameDraft, new Vector2(-128f, 96f), new Vector2(600f, 68f));
        nameInput.interactable = !isGuest;
        nameInput.onValueChanged.AddListener(v => createTeamNameDraft = v);

        TMP_InputField tagInput = CreateInputField(createCard.transform, "CreateTeamTag", "TAG (3-4)", createTeamTagDraft, new Vector2(310f, 96f), new Vector2(246f, 68f));
        tagInput.characterLimit = 4;
        tagInput.interactable = !isGuest;
        tagInput.onValueChanged.AddListener(v => createTeamTagDraft = v);

        // Enlarged Join Policy toggle pills (Open vs Approval Required)
        Color activeBlue = RoatanVisualAssets.BrightLagoon;
        Color inactiveDark = RoatanVisualAssets.InactiveSlate;
        Button policyOpenBtn = CreatePillButton(createCard.transform, "BtnPolicyOpen", "Open Join", (!isGuest && createTeamJoinPolicy == TeamJoinPolicy.Open) ? activeBlue : inactiveDark, new Vector2(-220f, 12f), new Vector2(420f, 64f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (isGuest) { ShowGuestUpgradePrompt(); return; }
            createTeamJoinPolicy = TeamJoinPolicy.Open;
            RefreshTeamsTabUI();
        });
        policyOpenBtn.interactable = !isGuest;
        Button policyAppBtn = CreatePillButton(createCard.transform, "BtnPolicyApproval", "Approval Required", (!isGuest && createTeamJoinPolicy == TeamJoinPolicy.ApprovalRequired) ? activeBlue : inactiveDark, new Vector2(220f, 12f), new Vector2(420f, 64f), 24, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (isGuest) { ShowGuestUpgradePrompt(); return; }
            createTeamJoinPolicy = TeamJoinPolicy.ApprovalRequired;
            RefreshTeamsTabUI();
        });
        policyAppBtn.interactable = !isGuest;

        // Enlarged Min Elo & Activity Requirement selector dropdown buttons
        int selectedMinElo = TeamMinEloOptions[Mathf.Clamp(createTeamMinEloIndex, 0, TeamMinEloOptions.Length - 1)];
        Button minEloBtn = CreatePillButton(createCard.transform, "BtnCreateMinElo", $"Min Elo: {FormatMinEloOptionLabel(selectedMinElo)}  ▾", isGuest ? inactiveDark : RoatanVisualAssets.DarkTealButton, new Vector2(-220f, -66f), new Vector2(420f, 62f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (isGuest) { ShowGuestUpgradePrompt(); return; }
            createTeamMinEloIndex = (createTeamMinEloIndex + 1) % TeamMinEloOptions.Length;
            RefreshTeamsTabUI();
        });
        minEloBtn.interactable = !isGuest;
        Button actBtn = CreatePillButton(createCard.transform, "BtnCreateActivity", $"Activity: {createTeamActivityReq.GetDisplayName()}  ▾", isGuest ? inactiveDark : RoatanVisualAssets.DarkTealButton, new Vector2(220f, -66f), new Vector2(420f, 62f), 22, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (isGuest) { ShowGuestUpgradePrompt(); return; }
            createTeamActivityReq = (TeamActivityRequirement)(((int)createTeamActivityReq + 1) % 3);
            RefreshTeamsTabUI();
        });
        actBtn.interactable = !isGuest;

        // Full-Width Green Create Team CTA Button (gated for Guests with non-blocking upgrade prompt)
        CreatePillButton(createCard.transform, "BtnSubmitCreateTeam", isGuest ? "Create Team (Account Required)" : "Create Team (Starts at 1000 Elo)", isGuest ? new Color(0.24f, 0.28f, 0.34f, 0.95f) : RoatanVisualAssets.VibrantGreen, new Vector2(0f, -150f), new Vector2(860f, 76f), 27, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (IsCurrentUserGuest())
            {
                ShowGuestUpgradePrompt();
                return;
            }
            if (!EnsureConnectedForRequest()) return;
            subscribedClient.AddToSendQueue(MessageFrameBuilder.CreateTeamFrame(new CreateTeamDto
            {
                Name = createTeamNameDraft.Trim(),
                Tag = createTeamTagDraft.Trim().ToUpperInvariant(),
                JoinPolicy = createTeamJoinPolicy,
                MinElo = TeamMinEloOptions[Mathf.Clamp(createTeamMinEloIndex, 0, TeamMinEloOptions.Length - 1)],
                ActivityRequirement = createTeamActivityReq
            }));
        });
        spawnedTeamSectionObjs.Add(createCard);

        // 3. Enlarged Browse Teams Search Bar + List
        GameObject searchCard = CreateCard(teamsContentRoot, "BrowseTeamsSearch", new Color(0.06f, 0.19f, 0.26f, 0.96f), Vector2.zero, new Vector2(900f, 134f));
        searchCard.AddComponent<LayoutElement>().preferredHeight = 134f;
        CreateOutline(searchCard.transform, new Color(0.28f, 0.46f, 0.58f, 0.45f));
        CreateText(searchCard.transform, "BrowseHdr", "BROWSE TEAMS", 25, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, 38f), new Vector2(856f, 36f)).alignment = TextAlignmentOptions.MidlineLeft;
        TMP_InputField searchInput = CreateInputField(searchCard.transform, "TeamSearchInput", "Search teams by name or tag...", teamSearchQuery, new Vector2(-116f, -20f), new Vector2(624f, 64f));
        searchInput.onValueChanged.AddListener(v => teamSearchQuery = v);
        CreatePillButton(searchCard.transform, "BtnSearchTeams", "Search", RoatanVisualAssets.BrightLagoon, new Vector2(322f, -20f), new Vector2(214f, 64f), 25, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            RequestTeamsList(teamSearchQuery);
        });
        spawnedTeamSectionObjs.Add(searchCard);

        List<TeamInfoDto> teams = latestTeamsList?.Teams;
        if (teams == null || teams.Count == 0)
        {
            GameObject emptyCard = CreateCard(teamsContentRoot, "NoTeamsRow", new Color(0.07f, 0.19f, 0.25f, 0.78f), Vector2.zero, new Vector2(900f, 92f));
            emptyCard.AddComponent<LayoutElement>().preferredHeight = 92f;
            CreateText(emptyCard.transform, "EmptyLbl", "No teams found yet — create the first crew above!", 24, FontStyles.Italic, new Color(0.84f, 0.94f, 0.96f), Vector2.zero, new Vector2(856f, 60f));
            spawnedTeamSectionObjs.Add(emptyCard);
            return;
        }

        foreach (TeamInfoDto team in teams)
        {
            TeamInfoDto capturedTeam = team;
            bool canJoin = !isGuest && team.MeetsRequirements;
            float rowHeight = canJoin ? 158f : 184f;
            GameObject row = CreateCard(teamsContentRoot, $"TeamRow_{team.Id}", new Color(0.07f, 0.21f, 0.28f, 0.97f), Vector2.zero, new Vector2(900f, rowHeight));
            row.AddComponent<LayoutElement>().preferredHeight = rowHeight;
            CreateOutline(row.transform, new Color(0.28f, 0.48f, 0.58f, 0.45f));

            string tierBadge = RoatanRankTierHelper.FormatRichBadge(team.TeamElo);
            float topY = rowHeight * 0.5f - 32f;
            CreateText(row.transform, "TName", $"[{team.Tag}] {team.Name}  <size=21>{tierBadge}</size>", 26, FontStyles.Bold, Color.white, new Vector2(-118f, topY), new Vector2(616f, 40f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(row.transform, "TMeta", $"Capt: {team.CaptainUsername}  •  {team.MemberCount}/{team.MaxMembers}  •  W/L: {team.TeamWins}-{team.TeamLosses}  •  Avg: {team.AverageMemberElo}", 20, FontStyles.Normal, new Color(0.86f, 0.95f, 0.98f), new Vector2(-118f, topY - 40f), new Vector2(616f, 32f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(row.transform, "TReqs", $"{team.JoinPolicy.GetDisplayName()}  •  Min: {FormatMinEloOptionLabel(team.MinElo)}  •  {team.ActivityRequirement.GetDisplayName()}", 19, FontStyles.Italic, RoatanVisualAssets.IslandGold, new Vector2(-118f, topY - 76f), new Vector2(616f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;

            string disqReason = isGuest ? "Account required to join Teams" : team.DisqualifyReason;
            if (!canJoin && !string.IsNullOrWhiteSpace(disqReason))
            {
                CreateText(row.transform, "TDisq", $"✗ {disqReason}", 19, FontStyles.Bold, RoatanVisualAssets.SunsetCoral, new Vector2(-118f, topY - 110f), new Vector2(616f, 32f)).alignment = TextAlignmentOptions.MidlineLeft;
            }

            string actionLabel = isGuest ? "Sign Up" : (team.JoinPolicy == TeamJoinPolicy.ApprovalRequired ? "Request" : "Join");
            Color btnColor = canJoin
                ? (team.JoinPolicy == TeamJoinPolicy.ApprovalRequired ? RoatanVisualAssets.BrightLagoon : RoatanVisualAssets.VibrantGreen)
                : new Color(0.28f, 0.24f, 0.26f, 0.90f);
            Button joinBtn = CreatePillButton(row.transform, "BtnJoinTeam", actionLabel, btnColor, new Vector2(320f, 0f), new Vector2(216f, 76f), 25, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (IsCurrentUserGuest())
                {
                    ShowGuestUpgradePrompt();
                    return;
                }
                if (!EnsureConnectedForRequest()) return;
                subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinOrRequestTeamFrame(new JoinOrRequestTeamDto
                {
                    TeamId = capturedTeam.Id
                }));
            });
            joinBtn.interactable = canJoin || isGuest;

            spawnedTeamSectionObjs.Add(row);
        }
    }

    private void BuildMyTeamDashboardUI(MyTeamDetailsDto details)
    {
        TeamInfoDto info = details.TeamInfo;
        TeamRole myRole = details.MyRole ?? TeamRole.Teammate;
        bool isCaptain = myRole == TeamRole.Captain;
        bool isCaptainOrVice = myRole == TeamRole.Captain || myRole == TeamRole.ViceCaptain;
        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;

        if (editTeamDraftTeamId != info.Id)
        {
            SyncEditTeamDraftFromTeamInfo(info);
        }

        // 1. My Team Header Card
        GameObject hdrCard = CreateCard(teamsContentRoot, "MyTeamHeader", new Color(0.08f, 0.27f, 0.32f, 0.98f), Vector2.zero, new Vector2(860f, 168f));
        hdrCard.AddComponent<LayoutElement>().preferredHeight = 168f;

        string teamBadge = RoatanRankTierHelper.FormatRichBadge(info.TeamElo);
        string roleHex = myRole.GetBadgeColorHex();
        CreateText(hdrCard.transform, "MyTeamTitle", $"[{info.Tag}] {info.Name}", 28, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-115f, 48f), new Vector2(590f, 40f)).alignment = TextAlignmentOptions.MidlineLeft;
        CreateText(hdrCard.transform, "MyTeamElo", $"{teamBadge} Team  •  Squad Avg: {info.AverageMemberElo}  •  W/L: {info.TeamWins}-{info.TeamLosses}  •  {info.MemberCount}/{info.MaxMembers}", 17, FontStyles.Bold, Color.white, new Vector2(-115f, 8f), new Vector2(590f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
        CreateText(hdrCard.transform, "MyTeamReqs", $"Entry: {info.JoinPolicy.GetDisplayName()}  •  {FormatMinEloOptionLabel(info.MinElo)}  •  {info.ActivityRequirement.GetDisplayName()}", 16, FontStyles.Normal, new Color(0.80f, 0.93f, 0.96f), new Vector2(-115f, -26f), new Vector2(590f, 26f)).alignment = TextAlignmentOptions.MidlineLeft;
        CreateText(hdrCard.transform, "MyTeamRole", $"Your Role: <color={roleHex}><b>{myRole.GetDisplayName()}</b></color>", 18, FontStyles.Bold, Color.white, new Vector2(-115f, -56f), new Vector2(590f, 28f)).alignment = TextAlignmentOptions.MidlineLeft;

        CreatePillButton(hdrCard.transform, "BtnLeaveTeam", "Leave Team", RoatanVisualAssets.SunsetCoral, new Vector2(316f, 0f), new Vector2(186f, 62f), 19, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (!EnsureConnectedForRequest()) return;
            subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveTeamFrame());
        });
        spawnedTeamSectionObjs.Add(hdrCard);

        // 2. Invite Player Card (available to Captain, Vice-Captain, AND Teammates)
        GameObject inviteCard = CreateCard(teamsContentRoot, "TeamInviteCard", new Color(0.06f, 0.20f, 0.26f, 0.95f), Vector2.zero, new Vector2(860f, 108f));
        inviteCard.AddComponent<LayoutElement>().preferredHeight = 108f;
        CreateText(inviteCard.transform, "InvHdr", "INVITE PLAYER TO TEAM", 19, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 32f), new Vector2(820f, 28f)).alignment = TextAlignmentOptions.MidlineLeft;
        TMP_InputField invInput = CreateInputField(inviteCard.transform, "TeamInviteUserInput", "Enter player username to invite...", teamInviteUsernameDraft, new Vector2(-108f, -16f), new Vector2(604f, 52f));
        invInput.onValueChanged.AddListener(v => teamInviteUsernameDraft = v);
        CreatePillButton(inviteCard.transform, "BtnSendTeamInvite", "Send Invite", RoatanVisualAssets.PalmGreen, new Vector2(308f, -16f), new Vector2(200f, 52f), 19, () =>
        {
            RoatanSoundFX.Instance?.PlayTap();
            if (!EnsureConnectedForRequest()) return;
            if (string.IsNullOrWhiteSpace(teamInviteUsernameDraft))
            {
                SetFeedback("Enter a player's username to send a team invite.", RoatanVisualAssets.SunsetCoral);
                return;
            }
            string targetUsername = teamInviteUsernameDraft.Trim();
            teamInviteUsernameDraft = string.Empty;
            subscribedClient.AddToSendQueue(MessageFrameBuilder.InviteToTeamFrame(new InviteToTeamDto
            {
                TargetUsername = targetUsername
            }));
        });
        spawnedTeamSectionObjs.Add(inviteCard);

        // 3. Pending Join Requests (shown ONLY to Captain & Vice-Captain)
        if (isCaptainOrVice)
        {
            List<TeamJoinRequestDto> requests = details.PendingRequests ?? new List<TeamJoinRequestDto>();
            GameObject reqHdr = CreateCard(teamsContentRoot, "JoinReqHdr", new Color(0.09f, 0.24f, 0.30f, 0.95f), Vector2.zero, new Vector2(860f, 42f));
            reqHdr.AddComponent<LayoutElement>().preferredHeight = 42f;
            CreateText(reqHdr.transform, "Title", $"PENDING JOIN REQUESTS ({requests.Count})", 19, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(820f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
            spawnedTeamSectionObjs.Add(reqHdr);

            if (requests.Count == 0)
            {
                GameObject noneReq = CreateCard(teamsContentRoot, "NoJoinReqs", new Color(0.06f, 0.17f, 0.22f, 0.72f), Vector2.zero, new Vector2(860f, 54f));
                noneReq.AddComponent<LayoutElement>().preferredHeight = 54f;
                CreateText(noneReq.transform, "Lbl", "No pending join requests right now.", 18, FontStyles.Italic, new Color(0.76f, 0.88f, 0.92f), Vector2.zero, new Vector2(820f, 34f));
                spawnedTeamSectionObjs.Add(noneReq);
            }
            else
            {
                foreach (TeamJoinRequestDto req in requests)
                {
                    TeamJoinRequestDto capturedReq = req;
                    GameObject reqRow = CreateCard(teamsContentRoot, $"JoinReq_{req.RequestId}", new Color(0.07f, 0.22f, 0.28f, 0.96f), Vector2.zero, new Vector2(860f, 88f));
                    reqRow.AddComponent<LayoutElement>().preferredHeight = 88f;

                    GameObject avObj = new GameObject("ReqAvatar");
                    avObj.transform.SetParent(reqRow.transform, false);
                    RectTransform avRect = avObj.AddComponent<RectTransform>();
                    avRect.anchoredPosition = new Vector2(-382f, 0f);
                    avRect.sizeDelta = new Vector2(54f, 54f);
                    Image avImg = avObj.AddComponent<Image>();
                    avImg.raycastTarget = false;
                    TMP_Text avInit = CreateText(avObj.transform, "Init", "?", 19, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(46f, 36f));
                    avInit.raycastTarget = false;
                    ApplyCircularAvatar(avImg, avInit, $"treq_{req.UserId}", req.AvatarBase64, req.Username);

                    string reqBadge = RoatanRankTierHelper.FormatRichBadge(req.Elo);
                    CreateText(reqRow.transform, "ReqName", $"{req.Username}  <size=17>{reqBadge}</size>", 20, FontStyles.Bold, Color.white, new Vector2(-110f, 0f), new Vector2(460f, 44f)).alignment = TextAlignmentOptions.MidlineLeft;

                    CreatePillButton(reqRow.transform, "BtnApproveReq", "Approve", RoatanVisualAssets.PalmGreen, new Vector2(216f, 0f), new Vector2(138f, 54f), 19, () =>
                    {
                        RoatanSoundFX.Instance?.PlayTap();
                        if (!EnsureConnectedForRequest()) return;
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondTeamJoinRequestFrame(new RespondTeamJoinRequestDto
                        {
                            RequestId = capturedReq.RequestId,
                            Approve = true
                        }));
                    });

                    CreatePillButton(reqRow.transform, "BtnDenyReq", "Deny", RoatanVisualAssets.SunsetCoral, new Vector2(360f, 0f), new Vector2(124f, 54f), 19, () =>
                    {
                        RoatanSoundFX.Instance?.PlayTap();
                        if (!EnsureConnectedForRequest()) return;
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.RespondTeamJoinRequestFrame(new RespondTeamJoinRequestDto
                        {
                            RequestId = capturedReq.RequestId,
                            Approve = false
                        }));
                    });

                    spawnedTeamSectionObjs.Add(reqRow);
                }
            }
        }

        // 4. Team Settings Edit Panel (shown ONLY to Captain)
        if (isCaptain)
        {
            GameObject settingsCard = CreateCard(teamsContentRoot, "TeamSettingsCard", new Color(0.07f, 0.21f, 0.27f, 0.96f), Vector2.zero, new Vector2(860f, 326f));
            settingsCard.AddComponent<LayoutElement>().preferredHeight = 326f;

            CreateText(settingsCard.transform, "SettingsHdr", "TEAM SETTINGS (CAPTAIN ONLY)", 20, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 132f), new Vector2(820f, 32f)).alignment = TextAlignmentOptions.MidlineLeft;

            TMP_InputField editName = CreateInputField(settingsCard.transform, "EditTeamName", "Team Name", editTeamNameDraft, new Vector2(-120f, 74f), new Vector2(570f, 56f));
            editName.onValueChanged.AddListener(v => editTeamNameDraft = v);

            TMP_InputField editTag = CreateInputField(settingsCard.transform, "EditTeamTag", "TAG", editTeamTagDraft, new Vector2(292f, 74f), new Vector2(236f, 56f));
            editTag.characterLimit = 4;
            editTag.onValueChanged.AddListener(v => editTeamTagDraft = v);

            Color activeBlue = RoatanVisualAssets.BrightLagoon;
            Color inactiveDark = new Color(0.14f, 0.22f, 0.28f, 1f);
            CreatePillButton(settingsCard.transform, "BtnEditPolicyOpen", "Open Join", editTeamJoinPolicy == TeamJoinPolicy.Open ? activeBlue : inactiveDark, new Vector2(-210f, 6f), new Vector2(400f, 52f), 19, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                editTeamJoinPolicy = TeamJoinPolicy.Open;
                RefreshTeamsTabUI();
            });
            CreatePillButton(settingsCard.transform, "BtnEditPolicyApproval", "Approval Required", editTeamJoinPolicy == TeamJoinPolicy.ApprovalRequired ? activeBlue : inactiveDark, new Vector2(210f, 6f), new Vector2(400f, 52f), 19, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                editTeamJoinPolicy = TeamJoinPolicy.ApprovalRequired;
                RefreshTeamsTabUI();
            });

            int editMinElo = TeamMinEloOptions[Mathf.Clamp(editTeamMinEloIndex, 0, TeamMinEloOptions.Length - 1)];
            CreatePillButton(settingsCard.transform, "BtnEditMinElo", $"Min Elo: {FormatMinEloOptionLabel(editMinElo)}  ▾", new Color(0.10f, 0.28f, 0.35f, 1f), new Vector2(-210f, -58f), new Vector2(400f, 52f), 18, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                editTeamMinEloIndex = (editTeamMinEloIndex + 1) % TeamMinEloOptions.Length;
                RefreshTeamsTabUI();
            });
            CreatePillButton(settingsCard.transform, "BtnEditActivity", $"Activity: {editTeamActivityReq.GetDisplayName()}  ▾", new Color(0.10f, 0.28f, 0.35f, 1f), new Vector2(210f, -58f), new Vector2(400f, 52f), 18, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                editTeamActivityReq = (TeamActivityRequirement)(((int)editTeamActivityReq + 1) % 3);
                RefreshTeamsTabUI();
            });

            CreatePillButton(settingsCard.transform, "BtnSaveTeamSettings", "Save Team Settings", RoatanVisualAssets.IslandGold, new Vector2(0f, -124f), new Vector2(520f, 58f), 21, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (!EnsureConnectedForRequest()) return;
                subscribedClient.AddToSendQueue(MessageFrameBuilder.UpdateTeamSettingsFrame(new UpdateTeamSettingsDto
                {
                    Name = editTeamNameDraft.Trim(),
                    Tag = editTeamTagDraft.Trim().ToUpperInvariant(),
                    JoinPolicy = editTeamJoinPolicy,
                    MinElo = TeamMinEloOptions[Mathf.Clamp(editTeamMinEloIndex, 0, TeamMinEloOptions.Length - 1)],
                    ActivityRequirement = editTeamActivityReq
                }));
            }).GetComponentInChildren<TMP_Text>().color = new Color(0.08f, 0.10f, 0.12f, 1f);

            spawnedTeamSectionObjs.Add(settingsCard);
        }

        // 5. Team Roster List with Role Badges & Role-Appropriate Contextual Actions
        List<TeamMemberDto> members = details.Members ?? new List<TeamMemberDto>();
        GameObject rosterHdr = CreateCard(teamsContentRoot, "TeamRosterHdr", new Color(0.09f, 0.24f, 0.30f, 0.95f), Vector2.zero, new Vector2(860f, 42f));
        rosterHdr.AddComponent<LayoutElement>().preferredHeight = 42f;
        CreateText(rosterHdr.transform, "Title", $"TEAM ROSTER ({members.Count}/{info.MaxMembers})", 19, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(820f, 30f)).alignment = TextAlignmentOptions.MidlineLeft;
        spawnedTeamSectionObjs.Add(rosterHdr);

        foreach (TeamMemberDto member in members)
        {
            TeamMemberDto capturedMember = member;
            bool isSelf = member.UserId == selfId;
            Color bg = isSelf
                ? new Color(0.10f, 0.31f, 0.30f, 0.98f)
                : new Color(0.07f, 0.20f, 0.26f, 0.95f);

            GameObject mRow = CreateCard(teamsContentRoot, $"TeamMember_{member.UserId}", bg, Vector2.zero, new Vector2(860f, 92f));
            mRow.AddComponent<LayoutElement>().preferredHeight = 92f;

            Color dotColor = member.IsOnline ? new Color(0.22f, 0.88f, 0.48f, 1f) : new Color(0.50f, 0.56f, 0.60f, 1f);
            CreateText(mRow.transform, "Dot", "●", 22, FontStyles.Bold, dotColor, new Vector2(-404f, 0f), new Vector2(28f, 36f));

            GameObject avObj = new GameObject("MemberAvatar");
            avObj.transform.SetParent(mRow.transform, false);
            RectTransform avRect = avObj.AddComponent<RectTransform>();
            avRect.anchoredPosition = new Vector2(-354f, 0f);
            avRect.sizeDelta = new Vector2(54f, 54f);
            Image avImg = avObj.AddComponent<Image>();
            avImg.raycastTarget = false;
            TMP_Text avInit = CreateText(avObj.transform, "Init", "?", 19, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(46f, 36f));
            avInit.raycastTarget = false;
            ApplyCircularAvatar(avImg, avInit, $"tmem_{member.UserId}", member.AvatarBase64, member.Username);

            string mRoleHex = member.Role.GetBadgeColorHex();
            string mRankBadge = RoatanRankTierHelper.FormatRichBadge(ResolveDisplayElo(member.Elo));
            string youTag = isSelf ? " <color=#F7C948>(You)</color>" : string.Empty;

            CreateText(mRow.transform, "MName", $"{member.Username}{youTag}  <size=17><color={mRoleHex}>[{member.Role.GetDisplayName()}]</color></size>", 20, FontStyles.Bold, Color.white, new Vector2(-98f, 15f), new Vector2(440f, 34f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(mRow.transform, "MElo", mRankBadge, 17, FontStyles.Normal, new Color(0.84f, 0.94f, 0.97f), new Vector2(-98f, -18f), new Vector2(440f, 28f)).alignment = TextAlignmentOptions.MidlineLeft;

            if (!isSelf)
            {
                Button rowClickBtn = mRow.AddComponent<Button>();
                rowClickBtn.transition = Selectable.Transition.ColorTint;
                rowClickBtn.onClick.AddListener(() =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    OpenPlayerActionModal(new PlayerActionProfileData
                    {
                        UserId = capturedMember.UserId,
                        Username = capturedMember.Username,
                        AvatarBase64 = capturedMember.AvatarBase64,
                        Elo = ResolveDisplayElo(capturedMember.Elo),
                        Wins = capturedMember.Wins,
                        Losses = capturedMember.Losses,
                        WinAssists = capturedMember.WinAssists,
                        TotalMoves = capturedMember.TotalMoves,
                        OptimalMoves = capturedMember.OptimalMoves,
                        AverageTurnSeconds = capturedMember.AverageTurnSeconds,
                        IsOnline = capturedMember.IsOnline,
                        TeamId = info.Id,
                        TeamTag = info.Tag
                    });
                });
            }

            if (!isSelf)
            {
                bool canPromote = isCaptain && member.Role == TeamRole.Teammate;
                bool canDemote = isCaptain && member.Role == TeamRole.ViceCaptain;
                bool canKick = (isCaptain && member.Role != TeamRole.Captain) ||
                               (myRole == TeamRole.ViceCaptain && member.Role == TeamRole.Teammate);

                if (canPromote)
                {
                    CreatePillButton(mRow.transform, "BtnPromote", "Promote", RoatanVisualAssets.BrightLagoon, new Vector2(216f, 0f), new Vector2(138f, 52f), 18, () =>
                    {
                        RoatanSoundFX.Instance?.PlayTap();
                        if (!EnsureConnectedForRequest()) return;
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.PromoteOrDemoteMemberFrame(new PromoteOrDemoteMemberDto
                        {
                            TargetUserId = capturedMember.UserId,
                            NewRole = TeamRole.ViceCaptain
                        }));
                    });
                }
                else if (canDemote)
                {
                    CreatePillButton(mRow.transform, "BtnDemote", "Demote", new Color(0.42f, 0.34f, 0.14f, 1f), new Vector2(216f, 0f), new Vector2(138f, 52f), 18, () =>
                    {
                        RoatanSoundFX.Instance?.PlayTap();
                        if (!EnsureConnectedForRequest()) return;
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.PromoteOrDemoteMemberFrame(new PromoteOrDemoteMemberDto
                        {
                            TargetUserId = capturedMember.UserId,
                            NewRole = TeamRole.Teammate
                        }));
                    });
                }

                if (canKick)
                {
                    float kickX = (canPromote || canDemote) ? 358f : 316f;
                    float kickW = (canPromote || canDemote) ? 124f : 168f;
                    CreatePillButton(mRow.transform, "BtnKick", "Kick", RoatanVisualAssets.SunsetCoral, new Vector2(kickX, 0f), new Vector2(kickW, 52f), 18, () =>
                    {
                        RoatanSoundFX.Instance?.PlayTap();
                        if (!EnsureConnectedForRequest()) return;
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.KickTeamMemberFrame(new KickTeamMemberDto
                        {
                            TargetUserId = capturedMember.UserId
                        }));
                    });
                }
            }

            spawnedTeamSectionObjs.Add(mRow);
        }

        // 6. Open Challenge Board & Active 24h Team Challenges
        BuildOpenChallengeBoardSection(info, myRole);
    }

    private static string FormatPlayWindowRemaining(DateTime? playDeadlineUtc)
    {
        if (!playDeadlineUtc.HasValue) return "24h window";
        TimeSpan remaining = playDeadlineUtc.Value - DateTime.UtcNow;
        if (remaining.TotalSeconds <= 0) return "Expired";
        int hours = (int)remaining.TotalHours;
        int mins = remaining.Minutes;
        return hours > 0 ? $"{hours}h {mins}m left to play" : $"{Math.Max(1, mins)}m left to play";
    }

    private static string FormatOpenChallengeMinEloLabel(int minElo)
    {
        if (minElo <= RoatanRankTierHelper.MinElo) return "Any Team (100+)";
        string tierName = RoatanRankTierHelper.FromElo(minElo).GetDisplayName();
        return $"{tierName} ({minElo}+)";
    }

    private void BuildOpenChallengeBoardSection(TeamInfoDto myTeamInfo, TeamRole? myRole)
    {
        bool isCaptainOrVice = myTeamInfo != null && (myRole == TeamRole.Captain || myRole == TeamRole.ViceCaptain);
        bool isTeammate = myTeamInfo != null && myRole == TeamRole.Teammate;
        long myTeamId = myTeamInfo != null ? myTeamInfo.Id : -1;

        // A. Active Accepted Team Challenges (24-Hour Play Window)
        List<TeamChallengeDto> activeAccepted = latestOpenChallenges?.ActiveAcceptedChallenges;
        if (myTeamInfo != null && activeAccepted != null && activeAccepted.Count > 0)
        {
            GameObject actHdr = CreateCard(teamsContentRoot, "ActiveChallengesHdr", new Color(0.11f, 0.30f, 0.28f, 0.96f), Vector2.zero, new Vector2(860f, 44f));
            actHdr.AddComponent<LayoutElement>().preferredHeight = 44f;
            CreateText(actHdr.transform, "Title", $"ACTIVE TEAM CHALLENGES ({activeAccepted.Count}) — 24H PLAY WINDOW", 19, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(820f, 32f)).alignment = TextAlignmentOptions.MidlineLeft;
            spawnedTeamSectionObjs.Add(actHdr);

            foreach (TeamChallengeDto ch in activeAccepted)
            {
                TeamChallengeDto capturedCh = ch;
                GameObject row = CreateCard(teamsContentRoot, $"ActiveCh_{ch.ChallengeId}", new Color(0.08f, 0.26f, 0.30f, 0.98f), Vector2.zero, new Vector2(860f, 122f));
                row.AddComponent<LayoutElement>().preferredHeight = 122f;

                string modeStr = ch.GameMode == MatchFormat.TWO_BEST ? "Two-Best 1v1" : "Six-Lov 2v2";
                string varStr = ch.Variant == TableStyle.BLOCK ? "Block" : "Draw";
                string countdown = FormatPlayWindowRemaining(ch.PlayDeadlineUtc);
                string humansTag = ch.RequireFullHumanSquad ? "  •  <color=#FF9F43>[Humans Only]</color>" : string.Empty;
                string checkInStatus = $"Check-In: [{ch.ChallengerTeamTag}] {(ch.TeamACheckedIn ? "✓" : "…")}  vs  [{ch.TargetTeamTag ?? "Rival"}] {(ch.TeamBCheckedIn ? "✓" : "…")}";

                CreateText(row.transform, "Matchup", $"[{ch.ChallengerTeamTag}] {ch.ChallengerTeamName}  vs  [{ch.TargetTeamTag}] {ch.TargetTeamName}", 20, FontStyles.Bold, Color.white, new Vector2(-120f, 32f), new Vector2(580f, 32f)).alignment = TextAlignmentOptions.MidlineLeft;
                CreateText(row.transform, "Meta", $"{modeStr} • {varStr}{humansTag}  •  <color=#4BE38D><b>{countdown}</b></color>", 16, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(-120f, 0f), new Vector2(580f, 28f)).alignment = TextAlignmentOptions.MidlineLeft;
                CreateText(row.transform, "CheckIn", checkInStatus, 15, FontStyles.Normal, new Color(0.80f, 0.93f, 0.96f), new Vector2(-120f, -32f), new Vector2(580f, 26f)).alignment = TextAlignmentOptions.MidlineLeft;

                CreatePillButton(row.transform, "BtnJoinActiveCh", "Join Team Table", RoatanVisualAssets.PalmGreen, new Vector2(310f, 0f), new Vector2(204f, 62f), 18, () =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    if (!EnsureConnectedForRequest()) return;
                    if (!string.IsNullOrWhiteSpace(capturedCh.TableCode))
                    {
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyWithCodeFrame(new LobbyCodeDto { Code = capturedCh.TableCode }));
                    }
                    else if (capturedCh.TableId > 0)
                    {
                        subscribedClient.AddToSendQueue(MessageFrameBuilder.JoinLobbyFrame(new JoinLobbyDto { LobbyIdToJoin = capturedCh.TableId }));
                    }
                });

                spawnedTeamSectionObjs.Add(row);
            }
        }

        // B. Open Challenge Board Header
        GameObject boardHdr = CreateCard(teamsContentRoot, "OpenChallengeBoardHdr", new Color(0.09f, 0.24f, 0.30f, 0.96f), Vector2.zero, new Vector2(860f, 44f));
        boardHdr.AddComponent<LayoutElement>().preferredHeight = 44f;
        CreateText(boardHdr.transform, "Title", "OPEN CHALLENGE BOARD", 20, FontStyles.Bold, RoatanVisualAssets.IslandGold, Vector2.zero, new Vector2(820f, 32f)).alignment = TextAlignmentOptions.MidlineLeft;
        spawnedTeamSectionObjs.Add(boardHdr);

        // C. Post Open Challenge Form (Captain & Vice-Captain ONLY)
        if (isCaptainOrVice)
        {
            GameObject postCard = CreateCard(teamsContentRoot, "PostOpenChallengeCard", new Color(0.06f, 0.19f, 0.26f, 0.96f), Vector2.zero, new Vector2(860f, 276f));
            postCard.AddComponent<LayoutElement>().preferredHeight = 276f;

            CreateText(postCard.transform, "PostHdr", "POST AN OPEN CHALLENGE (CAPTAIN / VICE-CAPTAIN)", 18, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(0f, 108f), new Vector2(820f, 28f)).alignment = TextAlignmentOptions.MidlineLeft;

            Color activeGold = RoatanVisualAssets.IslandGold;
            Color activeBlue = RoatanVisualAssets.BrightLagoon;
            Color inactiveDark = new Color(0.14f, 0.22f, 0.28f, 1f);

            Button bSix = CreatePillButton(postCard.transform, "BtnOpenSixLov", "Six-Lov (2v2)", openChSelectedMode == MatchFormat.SIX_LOV ? activeGold : inactiveDark, new Vector2(-315f, 52f), new Vector2(194f, 50f), 17, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                openChSelectedMode = MatchFormat.SIX_LOV;
                RefreshTeamsTabUI();
            });
            if (openChSelectedMode == MatchFormat.SIX_LOV) bSix.GetComponentInChildren<TMP_Text>().color = new Color(0.08f, 0.10f, 0.12f, 1f);

            Button bTwo = CreatePillButton(postCard.transform, "BtnOpenTwoBest", "Two-Best (1v1)", openChSelectedMode == MatchFormat.TWO_BEST ? activeGold : inactiveDark, new Vector2(-110f, 52f), new Vector2(194f, 50f), 17, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                openChSelectedMode = MatchFormat.TWO_BEST;
                RefreshTeamsTabUI();
            });
            if (openChSelectedMode == MatchFormat.TWO_BEST) bTwo.GetComponentInChildren<TMP_Text>().color = new Color(0.08f, 0.10f, 0.12f, 1f);

            CreatePillButton(postCard.transform, "BtnOpenDraw", "Draw", openChSelectedVariant == TableStyle.DRAW ? activeBlue : inactiveDark, new Vector2(110f, 52f), new Vector2(194f, 50f), 17, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                openChSelectedVariant = TableStyle.DRAW;
                RefreshTeamsTabUI();
            });

            CreatePillButton(postCard.transform, "BtnOpenBlock", "Block", openChSelectedVariant == TableStyle.BLOCK ? activeBlue : inactiveDark, new Vector2(315f, 52f), new Vector2(194f, 50f), 17, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                openChSelectedVariant = TableStyle.BLOCK;
                RefreshTeamsTabUI();
            });

            int minEloVal = OpenChallengeMinEloOptions[Mathf.Clamp(openChMinEloIndex, 0, OpenChallengeMinEloOptions.Length - 1)];
            CreatePillButton(postCard.transform, "BtnOpenMinElo", $"Min Rival Elo: {FormatOpenChallengeMinEloLabel(minEloVal)}  ▾", new Color(0.10f, 0.28f, 0.35f, 1f), new Vector2(-210f, -14f), new Vector2(400f, 52f), 17, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                openChMinEloIndex = (openChMinEloIndex + 1) % OpenChallengeMinEloOptions.Length;
                RefreshTeamsTabUI();
            });

            CreatePillButton(postCard.transform, "BtnOpenNoBots", openChRequireHumansOnly ? "No Bots (Humans Only): ON ✓" : "No Bots (Humans Only): OFF", openChRequireHumansOnly ? RoatanVisualAssets.SunsetCoral : inactiveDark, new Vector2(210f, -14f), new Vector2(400f, 52f), 17, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                openChRequireHumansOnly = !openChRequireHumansOnly;
                RefreshTeamsTabUI();
            });

            CreatePillButton(postCard.transform, "BtnSubmitOpenChallenge", "Post Open Challenge", RoatanVisualAssets.PalmGreen, new Vector2(0f, -92f), new Vector2(600f, 58f), 21, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                if (!EnsureConnectedForRequest()) return;
                subscribedClient.AddToSendQueue(MessageFrameBuilder.PostOpenTeamChallengeFrame(new PostOpenTeamChallengeDto
                {
                    GameMode = openChSelectedMode,
                    Variant = openChSelectedVariant,
                    MinOpponentTeamElo = OpenChallengeMinEloOptions[Mathf.Clamp(openChMinEloIndex, 0, OpenChallengeMinEloOptions.Length - 1)],
                    RequireFullHumanSquad = openChRequireHumansOnly
                }));
            });

            spawnedTeamSectionObjs.Add(postCard);
        }

        // D. Open Board Challenge Rows (Role-Aware: Accept / Ask Leaders / Cancel)
        List<TeamChallengeDto> openList = latestOpenChallenges?.OpenChallenges;
        if (openList == null || openList.Count == 0)
        {
            GameObject emptyCard = CreateCard(teamsContentRoot, "NoOpenChallengesRow", new Color(0.06f, 0.17f, 0.22f, 0.72f), Vector2.zero, new Vector2(860f, 64f));
            emptyCard.AddComponent<LayoutElement>().preferredHeight = 64f;
            CreateText(emptyCard.transform, "Lbl", "No open challenges on the board right now — leaders can post one above!", 18, FontStyles.Italic, new Color(0.76f, 0.88f, 0.92f), Vector2.zero, new Vector2(820f, 40f));
            spawnedTeamSectionObjs.Add(emptyCard);
            return;
        }

        foreach (TeamChallengeDto ch in openList)
        {
            TeamChallengeDto capturedCh = ch;
            bool isOwnTeam = myTeamId > 0 && ch.ChallengerTeamId == myTeamId;
            bool hasEndorsements = !isOwnTeam && ch.RequestedByTeammateUsernames != null && ch.RequestedByTeammateUsernames.Count > 0;
            bool showDisqualify = !isOwnTeam && !ch.MeetsConditions && !string.IsNullOrWhiteSpace(ch.DisqualifyReason);
            float rowH = (hasEndorsements || showDisqualify) ? 148f : 118f;

            GameObject row = CreateCard(teamsContentRoot, $"OpenCh_{ch.ChallengeId}", new Color(0.07f, 0.21f, 0.28f, 0.96f), Vector2.zero, new Vector2(860f, rowH));
            row.AddComponent<LayoutElement>().preferredHeight = rowH;

            string tierBadge = RoatanRankTierHelper.FormatRichBadge(ch.ChallengerTeamElo);
            string modeStr = ch.GameMode == MatchFormat.TWO_BEST ? "Two-Best 1v1" : "Six-Lov 2v2";
            string varStr = ch.Variant == TableStyle.BLOCK ? "Block" : "Draw";
            string humansStr = ch.RequireFullHumanSquad ? "  •  <color=#FF9F43>Humans Only (No Bots)</color>" : string.Empty;
            float topY = rowH * 0.5f - 26f;

            CreateText(row.transform, "ChTeam", $"[{ch.ChallengerTeamTag}] {ch.ChallengerTeamName}  <size=17>{tierBadge}</size>", 21, FontStyles.Bold, Color.white, new Vector2(-120f, topY), new Vector2(580f, 34f)).alignment = TextAlignmentOptions.MidlineLeft;
            CreateText(row.transform, "ChMeta", $"{modeStr} • {varStr}  •  Min Rival: {FormatOpenChallengeMinEloLabel(ch.MinOpponentTeamElo)}{humansStr}", 16, FontStyles.Normal, RoatanVisualAssets.IslandGold, new Vector2(-120f, topY - 32f), new Vector2(580f, 28f)).alignment = TextAlignmentOptions.MidlineLeft;

            if (hasEndorsements)
            {
                string reqNames = string.Join(", ", ch.RequestedByTeammateUsernames);
                CreateText(row.transform, "ChEndorse", $"★ Requested by {reqNames}", 16, FontStyles.Bold, new Color(0.42f, 0.95f, 0.68f), new Vector2(-120f, topY - 64f), new Vector2(580f, 26f)).alignment = TextAlignmentOptions.MidlineLeft;
            }
            else if (showDisqualify)
            {
                CreateText(row.transform, "ChDisq", $"✗ {ch.DisqualifyReason}", 16, FontStyles.Bold, RoatanVisualAssets.SunsetCoral, new Vector2(-120f, topY - 64f), new Vector2(580f, 26f)).alignment = TextAlignmentOptions.MidlineLeft;
            }

            if (isOwnTeam && isCaptainOrVice)
            {
                CreatePillButton(row.transform, "BtnCancelOpenCh", "Cancel", RoatanVisualAssets.SunsetCoral, new Vector2(310f, 0f), new Vector2(198f, 58f), 19, () =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    if (!EnsureConnectedForRequest()) return;
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.CancelOpenTeamChallengeFrame(new CancelOpenTeamChallengeDto
                    {
                        ChallengeId = capturedCh.ChallengeId
                    }));
                });
            }
            else if (isOwnTeam)
            {
                CreateText(row.transform, "OwnPostLbl", "YOUR POST", 16, FontStyles.Bold, RoatanVisualAssets.IslandGold, new Vector2(310f, 0f), new Vector2(198f, 40f));
            }
            else if (isCaptainOrVice)
            {
                bool canAccept = ch.MeetsConditions;
                Button accBtn = CreatePillButton(row.transform, "BtnAcceptOpenCh", "Accept Challenge", canAccept ? RoatanVisualAssets.PalmGreen : new Color(0.28f, 0.24f, 0.26f, 0.90f), new Vector2(310f, 0f), new Vector2(204f, 60f), 17, () =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    if (!EnsureConnectedForRequest()) return;
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.AcceptOpenTeamChallengeFrame(new AcceptOpenTeamChallengeDto
                    {
                        ChallengeId = capturedCh.ChallengeId
                    }));
                });
                accBtn.interactable = canAccept;
            }
            else if (isTeammate)
            {
                bool alreadyAsked = ch.AlreadyRequestedByMe;
                bool canAsk = ch.MeetsConditions && !alreadyAsked;
                string askLabel = alreadyAsked ? "Asked Leaders ✓" : "Ask Leaders";
                Color askColor = alreadyAsked
                    ? new Color(0.14f, 0.42f, 0.28f, 0.95f)
                    : (canAsk ? RoatanVisualAssets.BrightLagoon : new Color(0.28f, 0.24f, 0.26f, 0.90f));
                Button askBtn = CreatePillButton(row.transform, "BtnAskLeaders", askLabel, askColor, new Vector2(310f, 0f), new Vector2(204f, 60f), 18, () =>
                {
                    RoatanSoundFX.Instance?.PlayTap();
                    if (!EnsureConnectedForRequest()) return;
                    subscribedClient.AddToSendQueue(MessageFrameBuilder.RequestAcceptTeamChallengeFrame(new RequestAcceptTeamChallengeDto
                    {
                        ChallengeId = capturedCh.ChallengeId
                    }));
                });
                askBtn.interactable = canAsk;
            }

            spawnedTeamSectionObjs.Add(row);
        }
    }

    private void OnGetLeaderboardResponse(ResponseObjectDto<LeaderboardDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        latestLeaderboard = dto.Object;
        RefreshLeaderboardUI();
    }

    private void RefreshLeaderboardUI()
    {
        RefreshLeaderboardSelfBanner();

        if (leaderboardListContent == null) return;
        foreach (GameObject row in spawnedLeaderboardRows) Destroy(row);
        spawnedLeaderboardRows.Clear();

        List<LeaderboardEntryDto> entries = latestLeaderboard?.Entries;
        if (entries == null || entries.Count == 0)
        {
            GameObject emptyRow = CreateCard(leaderboardListContent, "EmptyLeaderboardRow", new Color(0.08f, 0.21f, 0.27f, 0.7f), Vector2.zero, new Vector2(870f, 84f));
            emptyRow.AddComponent<LayoutElement>().preferredHeight = 84f;
            CreateText(emptyRow.transform, "EmptyLbl", "No ranked players on the leaderboard yet — complete an online match!", 21, FontStyles.Italic, new Color(0.82f, 0.92f, 0.95f), Vector2.zero, new Vector2(830f, 60f));
            spawnedLeaderboardRows.Add(emptyRow);
            return;
        }

        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        foreach (LeaderboardEntryDto entry in entries)
        {
            SpawnLeaderboardRow(entry, selfId);
        }
    }

    private void RefreshLeaderboardSelfBanner()
    {
        if (leaderboardSelfBannerCard == null) return;

        LeaderboardEntryDto selfEntry = latestLeaderboard?.LocalPlayerEntry;
        UserDto localUser = subscribedClient?.User;

        if (IsCurrentUserGuest() && localUser != null)
        {
            if (leaderboardSelfRankLabel != null) leaderboardSelfRankLabel.text = "—";
            if (leaderboardSelfNameTierLabel != null)
            {
                leaderboardSelfNameTierLabel.text = $"{localUser.Login} <color=#F7C948>[Guest]</color>\n<size=19><color=#9FC5D0>Incognito • Excluded from Leaderboard</color></size>";
            }
            if (leaderboardSelfStatsLabel != null)
            {
                leaderboardSelfStatsLabel.text = "<b>Unranked</b>\n<size=18><color=#F7C948>Create account to earn Elo</color></size>";
            }
            ApplyCircularAvatar(leaderboardSelfAvatarImg, leaderboardSelfAvatarInitials, $"lb_self_{localUser.Id}", null, localUser.Login);
            return;
        }

        if (selfEntry != null)
        {
            string tierHex = string.IsNullOrWhiteSpace(selfEntry.TierColorHex) ? selfEntry.Tier.GetBadgeColorHex() : selfEntry.TierColorHex;
            string tierName = string.IsNullOrWhiteSpace(selfEntry.TierName) ? selfEntry.Tier.GetDisplayName() : selfEntry.TierName;
            string accStr = selfEntry.TotalMoves > 0 ? $"{selfEntry.AccuracyPercent:0.#}%" : "—";

            if (leaderboardSelfRankLabel != null) leaderboardSelfRankLabel.text = $"#{selfEntry.Rank}";
            if (leaderboardSelfNameTierLabel != null)
            {
                leaderboardSelfNameTierLabel.text = $"{selfEntry.Username} (You)\n<size=20><color={tierHex}>[{tierName}]</color>  •  Rank #{selfEntry.Rank} of {Math.Max(1, latestLeaderboard.TotalRankedPlayers)}</size>";
            }
            if (leaderboardSelfStatsLabel != null)
            {
                leaderboardSelfStatsLabel.text = $"<b>#{selfEntry.Rank} • {selfEntry.Elo} Elo</b>\n<size=19><color=#CBE6EE>{selfEntry.Wins}/{selfEntry.Losses}  •  Acc {accStr}  •  {selfEntry.WinAssists} Ast</color></size>";
            }
            ApplyCircularAvatar(leaderboardSelfAvatarImg, leaderboardSelfAvatarInitials, $"lb_self_{selfEntry.UserId}", selfEntry.AvatarBase64, selfEntry.Username);
        }
        else if (localUser != null)
        {
            int elo = ResolveDisplayElo(localUser);
            RoatanRankTierInfo info = RoatanRankTierHelper.GetInfoForElo(elo);
            string accStr = localUser.TotalMoves > 0 ? $"{localUser.AccuracyPercent:0.#}%" : "—";
            if (leaderboardSelfRankLabel != null) leaderboardSelfRankLabel.text = "#—";
            if (leaderboardSelfNameTierLabel != null)
            {
                leaderboardSelfNameTierLabel.text = $"{localUser.Login} (You)\n<size=20><color={info.BadgeColorHex}>[{info.DisplayName}]</color>  •  Your Ranking</size>";
            }
            if (leaderboardSelfStatsLabel != null)
            {
                leaderboardSelfStatsLabel.text = $"<b>{elo} Elo</b>  •  {localUser.Wins}/{localUser.Losses}\n<size=19><color=#CBE6EE>Acc {accStr}  •  {localUser.WinAssists} Ast</color></size>";
            }
            ApplyCircularAvatar(leaderboardSelfAvatarImg, leaderboardSelfAvatarInitials, $"lb_self_{localUser.Id}", localUser.AvatarBase64, localUser.Login);
        }
    }

    private void SpawnLeaderboardRow(LeaderboardEntryDto entry, long selfId)
    {
        bool isSelf = entry.UserId == selfId;
        Color bg = isSelf
            ? new Color(0.10f, 0.34f, 0.32f, 0.98f)
            : new Color(0.07f, 0.20f, 0.27f, 0.96f);

        GameObject row = CreateCard(leaderboardListContent, $"LB_{entry.Rank}_{entry.UserId}", bg, Vector2.zero, new Vector2(900f, 98f));
        row.AddComponent<LayoutElement>().preferredHeight = 98f;
        CreateOutline(row.transform, isSelf ? new Color(0.95f, 0.74f, 0.24f, 0.75f) : new Color(0.24f, 0.42f, 0.54f, 0.35f));

        Color rankColor = entry.Rank == 1
            ? RoatanVisualAssets.BrightGold
            : (entry.Rank == 2
                ? new Color(0.86f, 0.90f, 0.94f)
                : (entry.Rank == 3 ? new Color(0.88f, 0.58f, 0.28f) : Color.white));
        CreateText(row.transform, "RankNum", $"#{entry.Rank}", 27, FontStyles.Bold, rankColor, new Vector2(-416f, 0f), new Vector2(74f, 48f));

        GameObject avObj = new GameObject("Avatar");
        avObj.transform.SetParent(row.transform, false);
        RectTransform avRect = avObj.AddComponent<RectTransform>();
        avRect.anchoredPosition = new Vector2(-338f, 0f);
        avRect.sizeDelta = new Vector2(64f, 64f);
        Image avImg = avObj.AddComponent<Image>();
        avImg.raycastTarget = false;
        CreateCircleRing(avObj.transform, isSelf ? RoatanVisualAssets.BrightGold : new Color(0.32f, 0.60f, 0.68f, 0.75f), 5f);
        TMP_Text avInit = CreateText(avObj.transform, "Init", "?", 22, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(54f, 42f));
        avInit.raycastTarget = false;
        ApplyCircularAvatar(avImg, avInit, $"lb_{entry.UserId}", entry.AvatarBase64, entry.Username);

        string tierHex = string.IsNullOrWhiteSpace(entry.TierColorHex) ? entry.Tier.GetBadgeColorHex() : entry.TierColorHex;
        string tierName = string.IsNullOrWhiteSpace(entry.TierName) ? entry.Tier.GetDisplayName() : entry.TierName;
        string youTag = isSelf ? " <color=#F7C948>(You)</color>" : string.Empty;

        TMP_Text nameTier = CreateText(row.transform, "NameTier", $"{entry.Username}{youTag}\n<size=19><color={tierHex}>[{tierName}]</color></size>", 23, FontStyles.Bold, Color.white, new Vector2(-128f, 0f), new Vector2(342f, 76f));
        nameTier.alignment = TextAlignmentOptions.MidlineLeft;

        CreateText(row.transform, "EloVal", entry.Elo.ToString(), 26, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(106f, 0f), new Vector2(102f, 44f));
        CreateText(row.transform, "WLVal", $"{entry.Wins}/{entry.Losses}", 22, FontStyles.Bold, Color.white, new Vector2(214f, 0f), new Vector2(100f, 44f));
        string accStr = entry.TotalMoves > 0 ? $"{entry.AccuracyPercent:0}%" : "—";
        CreateText(row.transform, "AccVal", accStr, 22, FontStyles.Bold, new Color(0.68f, 0.94f, 0.80f), new Vector2(318f, 0f), new Vector2(100f, 44f));
        CreateText(row.transform, "AstVal", entry.WinAssists.ToString(), 22, FontStyles.Bold, new Color(0.68f, 0.88f, 0.96f), new Vector2(410f, 0f), new Vector2(78f, 44f));

        if (!isSelf)
        {
            LeaderboardEntryDto capturedEntry = entry;
            Button rowBtn = row.AddComponent<Button>();
            rowBtn.transition = Selectable.Transition.ColorTint;
            rowBtn.onClick.AddListener(() =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                PlayerPresenceDto presence = latestRoster.FirstOrDefault(p => p.UserId == capturedEntry.UserId);
                OpenPlayerActionModal(new PlayerActionProfileData
                {
                    UserId = capturedEntry.UserId,
                    Username = capturedEntry.Username,
                    AvatarBase64 = capturedEntry.AvatarBase64,
                    Elo = ResolveDisplayElo(capturedEntry.Elo),
                    Wins = capturedEntry.Wins,
                    Losses = capturedEntry.Losses,
                    WinAssists = capturedEntry.WinAssists,
                    TotalMoves = capturedEntry.TotalMoves,
                    OptimalMoves = capturedEntry.OptimalMoves,
                    AverageTurnSeconds = capturedEntry.AverageTurnSeconds,
                    IsOnline = presence != null && presence.IsOnline,
                    TeamId = capturedEntry.TeamId ?? presence?.TeamId,
                    TeamTag = !string.IsNullOrWhiteSpace(capturedEntry.TeamTag) ? capturedEntry.TeamTag : presence?.TeamTag
                });
            });
        }

        spawnedLeaderboardRows.Add(row);
    }

    // ==================== TEAM LEADERBOARD & TEAM CHALLENGES ====================

    private void SelectLeaderboardSubTab(bool showTeams)
    {
        if (showTeams &&
            !CheckOnlineFeatureOrShowPremium(
                RoatanRemoteConfigManager.FeatureTeamsCrews,
                "Teams & Crews",
                "Crew Leaderboards & Teams require Roatán Domino Premium."))
        {
            return;
        }

        leaderboardShowingTeams = showTeams;
        if (lbPlayersSubViewObj != null) lbPlayersSubViewObj.SetActive(!showTeams);
        if (lbTeamsSubViewObj != null) lbTeamsSubViewObj.SetActive(showTeams);

        Color inactive = new Color(0.14f, 0.22f, 0.28f, 1f);
        if (lbPlayersSubTabImg != null) lbPlayersSubTabImg.color = !showTeams ? RoatanVisualAssets.IslandGold : inactive;
        if (lbTeamsSubTabImg != null) lbTeamsSubTabImg.color = showTeams ? RoatanVisualAssets.PalmGreen : inactive;
        if (lbPlayersSubTabLabel != null) lbPlayersSubTabLabel.color = !showTeams ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
        if (lbTeamsSubTabLabel != null) lbTeamsSubTabLabel.color = Color.white;

        if (showTeams)
        {
            RefreshTeamLeaderboardUI();
            if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
            {
                RequestTeamLeaderboard();
            }
        }
        else
        {
            RefreshLeaderboardUI();
            if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
            {
                RequestLeaderboard();
            }
        }
    }

    private void OnGetTeamLeaderboardResponse(ResponseObjectDto<TeamLeaderboardDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        latestTeamLeaderboard = dto.Object;
        RefreshTeamLeaderboardUI();
    }

    private void RefreshTeamLeaderboardUI()
    {
        RefreshTeamLeaderboardSelfBanner();

        if (teamLeaderboardListContent == null) return;
        foreach (GameObject row in spawnedTeamLeaderboardRows) Destroy(row);
        spawnedTeamLeaderboardRows.Clear();

        List<TeamLeaderboardEntryDto> entries = latestTeamLeaderboard?.Entries;
        if (entries == null || entries.Count == 0)
        {
            GameObject emptyRow = CreateCard(teamLeaderboardListContent, "EmptyTeamLeaderboardRow", new Color(0.08f, 0.21f, 0.27f, 0.7f), Vector2.zero, new Vector2(870f, 84f));
            emptyRow.AddComponent<LayoutElement>().preferredHeight = 84f;
            CreateText(emptyRow.transform, "EmptyLbl", "No teams on the leaderboard yet — create a crew in the Teams tab!", 20, FontStyles.Italic, new Color(0.82f, 0.92f, 0.95f), Vector2.zero, new Vector2(830f, 60f));
            spawnedTeamLeaderboardRows.Add(emptyRow);
            return;
        }

        long myTeamId = myTeamDetails?.TeamInfo != null ? myTeamDetails.TeamInfo.Id : -1;
        bool canChallengeOthers = myTeamDetails?.TeamInfo != null &&
                                  (myTeamDetails.MyRole == TeamRole.Captain || myTeamDetails.MyRole == TeamRole.ViceCaptain);

        foreach (TeamLeaderboardEntryDto entry in entries)
        {
            SpawnTeamLeaderboardRow(entry, myTeamId, canChallengeOthers);
        }
    }

    private void RefreshTeamLeaderboardSelfBanner()
    {
        if (teamLeaderboardSelfCard == null) return;

        TeamLeaderboardEntryDto mine = latestTeamLeaderboard?.MyTeamEntry;
        if (IsCurrentUserGuest())
        {
            if (teamLeaderboardSelfRankLabel != null) teamLeaderboardSelfRankLabel.text = "—";
            if (teamLeaderboardSelfNameTierLabel != null)
            {
                teamLeaderboardSelfNameTierLabel.text = "Guest Mode is incognito — Create an account to join Teams and climb the Crew Leaderboard!";
            }
            if (teamLeaderboardSelfStatsLabel != null) teamLeaderboardSelfStatsLabel.text = "Guest";
            return;
        }
        if (mine != null)
        {
            string tierHex = string.IsNullOrWhiteSpace(mine.TierColorHex) ? mine.TeamRankTier.GetBadgeColorHex() : mine.TierColorHex;
            string tierName = string.IsNullOrWhiteSpace(mine.TierName) ? mine.TeamRankTier.GetDisplayName() : mine.TierName;
            if (teamLeaderboardSelfRankLabel != null) teamLeaderboardSelfRankLabel.text = $"#{mine.Rank}";
            if (teamLeaderboardSelfNameTierLabel != null)
            {
                teamLeaderboardSelfNameTierLabel.text = $"[{mine.Tag}] {mine.Name} <color=#F7C948>(Your Team)</color>\n<size=16><color={tierHex}>[{tierName}]</color>  •  Rank #{mine.Rank} of {Math.Max(1, latestTeamLeaderboard.TotalTeams)}</size>";
            }
            if (teamLeaderboardSelfStatsLabel != null)
            {
                teamLeaderboardSelfStatsLabel.text = $"<b>{mine.TeamElo}</b> Elo  •  {mine.TeamWins}/{mine.TeamLosses}\n<size=15><color=#CBE6EE>Squad Avg: {mine.AverageMemberElo}  •  {mine.MemberCount}/{mine.MaxMembers}</color></size>";
            }
        }
        else if (myTeamDetails?.TeamInfo != null)
        {
            TeamInfoDto info = myTeamDetails.TeamInfo;
            RoatanRankTierInfo tInfo = RoatanRankTierHelper.GetInfoForElo(info.TeamElo);
            if (teamLeaderboardSelfRankLabel != null) teamLeaderboardSelfRankLabel.text = "#—";
            if (teamLeaderboardSelfNameTierLabel != null)
            {
                teamLeaderboardSelfNameTierLabel.text = $"[{info.Tag}] {info.Name} <color=#F7C948>(Your Team)</color>\n<size=16><color={tInfo.BadgeColorHex}>[{tInfo.DisplayName}]</color>  •  Captain: {info.CaptainUsername}</size>";
            }
            if (teamLeaderboardSelfStatsLabel != null)
            {
                teamLeaderboardSelfStatsLabel.text = $"<b>{info.TeamElo}</b> Elo  •  {info.TeamWins}/{info.TeamLosses}\n<size=16><color=#CBE6EE>{info.MemberCount}/{info.MaxMembers} Members</color></size>";
            }
        }
        else
        {
            if (teamLeaderboardSelfRankLabel != null) teamLeaderboardSelfRankLabel.text = "#—";
            if (teamLeaderboardSelfNameTierLabel != null)
            {
                teamLeaderboardSelfNameTierLabel.text = "Not in a Team Yet\n<size=16><color=#B8DCE6>Create or join a crew in the Teams tab to compete!</color></size>";
            }
            if (teamLeaderboardSelfStatsLabel != null) teamLeaderboardSelfStatsLabel.text = string.Empty;
        }
    }

    private void SpawnTeamLeaderboardRow(TeamLeaderboardEntryDto entry, long myTeamId, bool canChallengeOthers)
    {
        TeamLeaderboardEntryDto captured = entry;
        bool isMyTeam = myTeamId > 0 && entry.TeamId == myTeamId;
        Color bg = isMyTeam
            ? new Color(0.10f, 0.34f, 0.32f, 0.98f)
            : new Color(0.07f, 0.20f, 0.27f, 0.96f);

        GameObject row = CreateCard(teamLeaderboardListContent, $"TLB_{entry.Rank}_{entry.TeamId}", bg, Vector2.zero, new Vector2(900f, 106f));
        row.AddComponent<LayoutElement>().preferredHeight = 106f;
        CreateOutline(row.transform, isMyTeam ? new Color(0.95f, 0.74f, 0.24f, 0.75f) : new Color(0.24f, 0.42f, 0.54f, 0.35f));

        Color rankColor = entry.Rank == 1
            ? RoatanVisualAssets.BrightGold
            : (entry.Rank == 2
                ? new Color(0.86f, 0.90f, 0.94f)
                : (entry.Rank == 3 ? new Color(0.88f, 0.58f, 0.28f) : Color.white));
        CreateText(row.transform, "RankNum", $"#{entry.Rank}", 26, FontStyles.Bold, rankColor, new Vector2(-416f, 0f), new Vector2(68f, 48f));

        string tierHex = string.IsNullOrWhiteSpace(entry.TierColorHex) ? entry.TeamRankTier.GetBadgeColorHex() : entry.TierColorHex;
        string tierName = string.IsNullOrWhiteSpace(entry.TierName) ? entry.TeamRankTier.GetDisplayName() : entry.TierName;
        string myTag = isMyTeam ? " <color=#F7C948>(You)</color>" : string.Empty;

        TMP_Text nameTier = CreateText(
            row.transform,
            "TeamNameTier",
            $"[{entry.Tag}] {entry.Name}{myTag}\n<size=18><color={tierHex}>[{tierName}]</color>  •  Avg: {entry.AverageMemberElo}  •  Capt: {entry.CaptainUsername}</size>",
            23,
            FontStyles.Bold,
            Color.white,
            new Vector2(-180f, 0f),
            new Vector2(376f, 80f));
        nameTier.alignment = TextAlignmentOptions.MidlineLeft;

        CreateText(row.transform, "EloVal", entry.TeamElo.ToString(), 25, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(60f, 0f), new Vector2(92f, 44f));
        CreateText(row.transform, "WLVal", $"{entry.TeamWins}/{entry.TeamLosses}", 21, FontStyles.Bold, Color.white, new Vector2(154f, 0f), new Vector2(88f, 44f));
        CreateText(row.transform, "CrewVal", $"{entry.MemberCount}/{entry.MaxMembers}", 21, FontStyles.Bold, new Color(0.74f, 0.92f, 0.96f), new Vector2(242f, 0f), new Vector2(80f, 44f));

        if (canChallengeOthers && !isMyTeam)
        {
            CreatePillButton(row.transform, "BtnChallengeTeam", "Challenge", RoatanVisualAssets.SunsetCoral, new Vector2(368f, 0f), new Vector2(156f, 62f), 21, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                OpenChallengeTeamModal(captured);
            });
        }
        else if (isMyTeam)
        {
            CreateText(row.transform, "YourCrewLbl", "YOUR CREW", 18, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(368f, 0f), new Vector2(156f, 40f));
        }

        spawnedTeamLeaderboardRows.Add(row);
    }

    private void OpenChallengeTeamModal(TeamLeaderboardEntryDto targetTeam)
    {
        if (targetTeam == null || challengeTeamModal == null) return;
        challengeTargetTeam = targetTeam;
        challengeSelectedMode = MatchFormat.SIX_LOV;
        challengeSelectedVariant = TableStyle.DRAW;

        string tierBadge = RoatanRankTierHelper.FormatRichBadge(targetTeam.TeamElo);
        if (challengeTeamModalTitle != null)
        {
            challengeTeamModalTitle.text = $"[{targetTeam.Tag}] {targetTeam.Name}  •  {tierBadge}";
        }
        RefreshChallengeModalButtons();
        challengeTeamModal.transform.SetAsLastSibling();
        challengeTeamModal.SetActive(true);
    }

    private void RefreshChallengeModalButtons()
    {
        Color inactive = new Color(0.14f, 0.22f, 0.28f, 1f);
        if (challengeModeSixLovImg != null)
        {
            bool active = challengeSelectedMode == MatchFormat.SIX_LOV;
            challengeModeSixLovImg.color = active ? RoatanVisualAssets.IslandGold : inactive;
            TMP_Text lbl = challengeModeSixLovImg.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.color = active ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
        }
        if (challengeModeTwoBestImg != null)
        {
            bool active = challengeSelectedMode == MatchFormat.TWO_BEST;
            challengeModeTwoBestImg.color = active ? RoatanVisualAssets.IslandGold : inactive;
            TMP_Text lbl = challengeModeTwoBestImg.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.color = active ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
        }
        if (challengeVariantDrawImg != null)
        {
            challengeVariantDrawImg.color = challengeSelectedVariant == TableStyle.DRAW ? RoatanVisualAssets.BrightLagoon : inactive;
        }
        if (challengeVariantBlockImg != null)
        {
            challengeVariantBlockImg.color = challengeSelectedVariant == TableStyle.BLOCK ? RoatanVisualAssets.BrightLagoon : inactive;
        }
    }

    private void SubmitTeamChallenge()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (challengeTargetTeam == null || !EnsureConnectedForRequest()) return;

        long targetId = challengeTargetTeam.TeamId;
        challengeTeamModal.SetActive(false);

        if (currentLobby != null)
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveLobbyFrame());
            currentLobby = null;
        }

        subscribedClient.AddToSendQueue(MessageFrameBuilder.SendTeamChallengeFrame(new SendTeamChallengeDto
        {
            TargetTeamId = targetId,
            GameMode = challengeSelectedMode,
            Variant = challengeSelectedVariant
        }));
        SetFeedback($"Sending challenge to [{challengeTargetTeam.Tag}] {challengeTargetTeam.Name}...", RoatanVisualAssets.IslandGold);
        challengeTargetTeam = null;
    }

    private void OnSendTeamChallengeResponse(ResponseObjectDto<TeamChallengeActionResponseDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            string err = FormatFriendlyError(dto, "Could not send team challenge.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        TeamChallengeDto ch = dto.Object.Challenge;
        if (dto.Object.Table != null)
        {
            currentLobby = dto.Object.Table;
            localReady = false;
            InLobby.SetOfflineLobby(currentLobby);
            ShowSubView(lobbyView);
            RefreshLobbyView();
            RequestPlayerRoster();
        }

        string msg = !string.IsNullOrWhiteSpace(ch?.Message)
            ? ch.Message
            : $"Challenge sent to [{ch?.TargetTeamTag}] {ch?.TargetTeamName}!";
        SetFeedback(msg, RoatanVisualAssets.PalmGreen);
    }

    private void OnRespondTeamChallengeResponse(ResponseObjectDto<TeamChallengeActionResponseDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            string err = FormatFriendlyError(dto, "Could not respond to team challenge.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        TeamChallengeDto ch = dto.Object.Challenge;
        if (dto.Object.Table != null)
        {
            currentLobby = dto.Object.Table;
            localReady = false;
            InLobby.SetOfflineLobby(currentLobby);
            ShowSubView(lobbyView);
            RefreshLobbyView();
            RequestPlayerRoster();
            RequestOpenTeamChallenges();
            SetFeedback($"Joined Team Challenge vs [{ch?.ChallengerTeamTag}] {ch?.ChallengerTeamName}!", RoatanVisualAssets.PalmGreen);
        }
        else
        {
            string msg = !string.IsNullOrWhiteSpace(ch?.Message) ? ch.Message : "Team challenge declined.";
            SetFeedback(msg, RoatanVisualAssets.IslandGold);
            RequestOpenTeamChallenges();
        }
    }

    private void OnGetOpenTeamChallengesResponse(ResponseObjectDto<OpenTeamChallengesDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        latestOpenChallenges = dto.Object;
        if (activeHubTab == HubBrowserTab.Teams)
        {
            RefreshTeamsTabUI();
        }
    }

    private void OnPostOpenTeamChallengeResponse(ResponseObjectDto<TeamChallengeDto> dto)
    {
        if (dto == null || !dto.OkResult)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not post open challenge."), RoatanVisualAssets.SunsetCoral);
            return;
        }
        SetFeedback("Open challenge posted to the Challenge Board!", RoatanVisualAssets.PalmGreen);
        RequestOpenTeamChallenges();
    }

    private void OnCancelOpenTeamChallengeResponse(ResponseObjectDto<TeamChallengeDto> dto)
    {
        if (dto == null || !dto.OkResult)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not cancel open challenge."), RoatanVisualAssets.SunsetCoral);
            return;
        }
        SetFeedback("Open challenge cancelled.", RoatanVisualAssets.IslandGold);
        RequestOpenTeamChallenges();
    }

    private void OnRequestAcceptTeamChallengeResponse(ResponseObjectDto<TeamChallengeDto> dto)
    {
        if (dto == null || !dto.OkResult)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not ask leaders."), RoatanVisualAssets.SunsetCoral);
            return;
        }
        SetFeedback("Asked your Captain & Vice-Captains to accept this challenge!", RoatanVisualAssets.PalmGreen);
        RequestOpenTeamChallenges();
    }

    private void OnAcceptOpenTeamChallengeResponse(ResponseObjectDto<TeamChallengeActionResponseDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not accept open challenge."), RoatanVisualAssets.SunsetCoral);
            RequestOpenTeamChallenges();
            return;
        }

        TeamChallengeDto ch = dto.Object.Challenge;
        if (dto.Object.Table != null)
        {
            currentLobby = dto.Object.Table;
            localReady = false;
            InLobby.SetOfflineLobby(currentLobby);
            ShowSubView(lobbyView);
            RefreshLobbyView();
            RequestPlayerRoster();
        }
        RequestOpenTeamChallenges();
        SetFeedback($"Accepted [{ch?.ChallengerTeamTag}] {ch?.ChallengerTeamName}'s challenge — 24h play window started!", RoatanVisualAssets.PalmGreen);
    }

    private void OnTeamChallengeNotification(TeamChallengeDto notification)
    {
        if (notification == null) return;

        // Teammate "Ask Leaders" endorsement notification for an Open Board Challenge
        if (notification.IsOpenBoardChallenge && notification.Status == TeamChallengeStatus.Pending)
        {
            if (!string.IsNullOrWhiteSpace(notification.Message))
            {
                SetFeedback(notification.Message, RoatanVisualAssets.IslandGold);
            }
            if (isSignedIn && Networking.Instance != null && Networking.Instance.IsConnected)
            {
                RequestOpenTeamChallenges();
            }
            return;
        }

        if (notification.Status == TeamChallengeStatus.Declined)
        {
            string declinedMsg = !string.IsNullOrWhiteSpace(notification.Message)
                ? notification.Message
                : $"[{notification.TargetTeamTag}] {notification.TargetTeamName} declined your team challenge.";
            SetFeedback(declinedMsg, RoatanVisualAssets.SunsetCoral);
            if (currentLobby != null && currentLobby.Id == notification.TableId)
            {
                currentLobby = null;
                ShowSubView(hubView);
                RequestLobbiesList();
            }
            return;
        }

        // If already seated at this challenge table and it was accepted, just toast!
        if (notification.Status == TeamChallengeStatus.Accepted && currentLobby != null && currentLobby.Id == notification.TableId)
        {
            SetFeedback($"[{notification.TargetTeamTag}] {notification.TargetTeamName} accepted the challenge!", RoatanVisualAssets.PalmGreen);
            return;
        }

        if (incomingTeamChallengeModal == null) return;

        pendingTeamChallenge = notification;
        string modeStr = notification.GameMode == MatchFormat.TWO_BEST ? "Two-Best (1v1)" : "Six-Lov (2v2)";
        string varStr = notification.Variant == TableStyle.BLOCK ? "Block (Cerrado)" : "Draw";

        if (notification.Status == TeamChallengeStatus.Pending)
        {
            if (incomingTeamChallengeTitle != null) incomingTeamChallengeTitle.text = "INCOMING TEAM CHALLENGE!";
            if (incomingTeamChallengeBody != null)
            {
                incomingTeamChallengeBody.text =
                    $"<b>[{notification.ChallengerTeamTag}] {notification.ChallengerTeamName}</b> ({notification.ChallengerTeamElo} Elo)\n" +
                    $"challenged your crew to a <b>{modeStr} • {varStr}</b> match!\n\n" +
                    $"<size=19><color=#F7C948>Accept to enter the Team Challenge table immediately.</color></size>";
            }
            if (incomingTeamChallengeAcceptLabel != null) incomingTeamChallengeAcceptLabel.text = "Accept & Join Table";
            if (incomingTeamChallengeDeclineLabel != null) incomingTeamChallengeDeclineLabel.text = "Decline";
        }
        else if (notification.Status == TeamChallengeStatus.Accepted)
        {
            if (incomingTeamChallengeTitle != null) incomingTeamChallengeTitle.text = "CREW MATCH LIVE!";
            if (incomingTeamChallengeBody != null)
            {
                incomingTeamChallengeBody.text =
                    $"<b>[{notification.ChallengerTeamTag}] {notification.ChallengerTeamName}</b> vs <b>[{notification.TargetTeamTag}] {notification.TargetTeamName}</b>\n" +
                    $"Mode: <b>{modeStr} • {varStr}</b>\n\n" +
                    $"<size=19><color=#4BE38D>Your team's open seat is waiting — tap below to join!</color></size>";
            }
            if (incomingTeamChallengeAcceptLabel != null) incomingTeamChallengeAcceptLabel.text = "Join Team Table";
            if (incomingTeamChallengeDeclineLabel != null) incomingTeamChallengeDeclineLabel.text = "Dismiss";
        }

        incomingTeamChallengeModal.transform.SetAsLastSibling();
        incomingTeamChallengeModal.SetActive(true);
    }

    // ==================== LIVE MATCH SPECTATING ====================

    private void OnJoinAsSpectatorResponse(ResponseObjectDto<SpectatorMatchSnapshotDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            string err = FormatFriendlyError(dto, "Unable to spectate that match.");
            SetFeedback(err, RoatanVisualAssets.SunsetCoral);
            return;
        }

        SpectatorMatchSnapshotDto snap = dto.Object;
        isSpectatingMatch = true;
        spectatingGameId = snap.GameId;
        activeOnlineBoardTableStyle = snap.RoatanTableStyle;
        spectatingMatchTitle = !string.IsNullOrWhiteSpace(snap.MatchTitle) ? snap.MatchTitle : $"Live Match #{snap.GameId}";
        liveSpectatorCount = Math.Max(1, snap.SpectatorCount);
        spectatingPlayers.Clear();
        if (snap.Players != null) spectatingPlayers.AddRange(snap.Players);

        CancelOnlineShuffle();
        ClearOnlineBoardVisuals();
        onlineHand.Clear();
        onlinePossibleMoves = null;
        onlineSelectedDomino = null;
        onlineTurnTimerActive = false;
        onlineIsBotControlled = false;
        if (onlineTimerBadgeObj != null) onlineTimerBadgeObj.SetActive(false);
        if (onlineDrawBtn != null) onlineDrawBtn.gameObject.SetActive(false);
        if (onlineEndOverlay != null) onlineEndOverlay.SetActive(false);
        RefreshOnlineTakeoverIndicators();

        ShowSubView(onlineGameView);
        SyncOnlineBoardFromSnapshot(snap.BoardMoves, null, isRejoin: true);
        RebuildOnlineHandUI();
        RefreshOnlineSpectatorHUD();

        if (snap.NumberOfDominoPerPlayer != null)
        {
            OnOnlineCountsUpdated(new NumberOfDominoPerPlayerDto { NumberOfDomino = snap.NumberOfDominoPerPlayer });
        }

        string activeName = spectatingPlayers.FirstOrDefault(p => p.Id == snap.CurrentTurnPlayerId)?.Name ?? "Player";
        onlineMatchStatus.text = $"SPECTATING LIVE  •  {activeName}'s turn  •  Hand #{Math.Max(1, snap.HandNumber)}";
        SetFeedback($"Watching {spectatingMatchTitle} live!", RoatanVisualAssets.BrightLagoon);
    }

    private void OnLeaveSpectatorResponse(ResponseDto dto)
    {
        isSpectatingMatch = false;
        spectatingGameId = 0;
        liveSpectatorCount = 0;
        spectatingPlayers.Clear();
        RefreshOnlineSpectatorHUD();
        ShowSubView(hubView);
        RequestLobbiesList();
    }

    private void OnSpectatorCountUpdated(SpectatorCountUpdateDto dto)
    {
        if (dto == null) return;
        bool matchesCurrent = (isSpectatingMatch && dto.GameId == spectatingGameId) ||
                              (!isSpectatingMatch && ((activeOnlineMatchId > 0 && dto.GameId == activeOnlineMatchId) ||
                                                      (currentLobby != null && currentLobby.Id == dto.GameId)));
        if (!matchesCurrent) return;

        liveSpectatorCount = Math.Max(0, dto.SpectatorCount);
        RefreshOnlineSpectatorHUD();
    }

    private void LeaveSpectatingMatch()
    {
        RoatanSoundFX.Instance?.PlayTap();
        int gameIdToLeave = spectatingGameId;
        isSpectatingMatch = false;
        spectatingGameId = 0;
        liveSpectatorCount = 0;
        spectatingPlayers.Clear();
        RefreshOnlineSpectatorHUD();

        if (EnsureConnectedForRequest())
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.LeaveSpectatorFrame(new LeaveSpectatorDto { GameId = gameIdToLeave }));
        }
        ShowSubView(hubView);
        RequestLobbiesList();
    }

    private void RefreshOnlineSpectatorHUD()
    {
        if (onlineSpectatorBadgeObj != null)
        {
            bool showBadge = isSpectatingMatch || liveSpectatorCount > 0;
            onlineSpectatorBadgeObj.SetActive(showBadge);
            if (onlineSpectatorBadgeLabel != null)
            {
                onlineSpectatorBadgeLabel.text = $"Watching: {liveSpectatorCount}";
            }
        }
        if (onlineLeaveSpectateBtn != null)
        {
            onlineLeaveSpectateBtn.gameObject.SetActive(isSpectatingMatch);
        }
        RefreshOnlineTopLeftNavButton();
    }

    // ==================== PLAYER ACTION CARD & DIRECT CHALLENGES ====================

    private void OpenPlayerActionModal(PlayerActionProfileData target)
    {
        if (target == null || playerActionModal == null) return;
        selectedActionPlayer = target;

        ApplyCircularAvatar(playerActionAvatarImg, playerActionAvatarInitials, $"act_{target.UserId}", target.AvatarBase64, target.Username);
        string tierBadge = RoatanRankTierHelper.FormatRichBadge(ResolveDisplayElo(target.Elo));
        string teamTagStr = !string.IsNullOrWhiteSpace(target.TeamTag) ? $"  <color=#F7C948>[{target.TeamTag}]</color>" : string.Empty;
        string onlineStr = target.IsOnline ? "<color=#4BE38D>● Online</color>" : "<color=#8FA6B0>● Offline</color>";

        if (playerActionNameTierLabel != null)
        {
            playerActionNameTierLabel.text = $"{target.Username}{teamTagStr}\n<size=20>{tierBadge}  •  {onlineStr}</size>";
        }

        if (playerActionStatsLabel != null)
        {
            double acc = RoatanRankTierHelper.CalculateAccuracyPercent(target.OptimalMoves, target.TotalMoves);
            string accStr = target.TotalMoves > 0 ? $"{acc:0.#}%" : "—";
            string speedStr = target.AverageTurnSeconds > 0.01 ? $"{target.AverageTurnSeconds:0.0}s" : "—";
            playerActionStatsLabel.text =
                $"Wins / Losses: <b>{target.Wins} - {target.Losses}</b>  •  Win Assists: <b>{target.WinAssists}</b>\n" +
                $"Accuracy: <b>{accStr}</b>  •  Avg Speed: <b>{speedStr}</b>";
        }

        if (playerActionChallengeBtn != null)
        {
            playerActionChallengeBtn.interactable = target.IsOnline;
            TMP_Text chLbl = playerActionChallengeBtn.GetComponentInChildren<TMP_Text>();
            if (chLbl != null)
            {
                chLbl.text = target.IsOnline ? "Challenge Player (1v1)" : "Player Offline (Cannot Challenge)";
            }
        }

        if (playerActionInviteTeamBtn != null)
        {
            bool senderCanInvite = myTeamDetails?.TeamInfo != null &&
                                   myTeamDetails.TeamInfo.MemberCount < TeamInfoDto.DefaultMaxMembers &&
                                   !target.TeamId.HasValue;
            playerActionInviteTeamBtn.gameObject.SetActive(senderCanInvite);
        }

        playerActionModal.transform.SetAsLastSibling();
        playerActionModal.SetActive(true);
    }

    private void OpenDirectChallengeModal(PlayerActionProfileData target)
    {
        if (target == null || directChallengeModal == null) return;
        selectedActionPlayer = target;
        directChallengeMode = MatchFormat.TWO_BEST;
        directChallengeVariant = TableStyle.DRAW;

        if (directChallengeModalTitle != null)
        {
            string badge = RoatanRankTierHelper.FormatRichBadge(ResolveDisplayElo(target.Elo));
            directChallengeModalTitle.text = $"{target.Username}  •  {badge}";
        }
        RefreshDirectChallengeModalButtons();
        directChallengeModal.transform.SetAsLastSibling();
        directChallengeModal.SetActive(true);
    }

    private void RefreshDirectChallengeModalButtons()
    {
        Color inactive = new Color(0.14f, 0.22f, 0.28f, 1f);
        if (directChallengeTwoBestImg != null)
        {
            bool active = directChallengeMode == MatchFormat.TWO_BEST;
            directChallengeTwoBestImg.color = active ? RoatanVisualAssets.IslandGold : inactive;
            TMP_Text lbl = directChallengeTwoBestImg.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.color = active ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
        }
        if (directChallengeCutThroatImg != null)
        {
            bool active = directChallengeMode == MatchFormat.CUT_THROAT;
            directChallengeCutThroatImg.color = active ? RoatanVisualAssets.IslandGold : inactive;
            TMP_Text lbl = directChallengeCutThroatImg.GetComponentInChildren<TMP_Text>();
            if (lbl != null) lbl.color = active ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
        }
        if (directChallengeDrawImg != null)
        {
            directChallengeDrawImg.color = directChallengeVariant == TableStyle.DRAW ? RoatanVisualAssets.BrightLagoon : inactive;
        }
        if (directChallengeBlockImg != null)
        {
            directChallengeBlockImg.color = directChallengeVariant == TableStyle.BLOCK ? RoatanVisualAssets.BrightLagoon : inactive;
        }
    }

    private void SubmitDirectChallenge()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (selectedActionPlayer == null || !EnsureConnectedForRequest()) return;

        long targetId = selectedActionPlayer.UserId;
        string targetName = selectedActionPlayer.Username;
        directChallengeModal.SetActive(false);

        subscribedClient.AddToSendQueue(MessageFrameBuilder.SendDirectChallengeFrame(new SendDirectChallengeDto
        {
            TargetUserId = targetId,
            GameMode = directChallengeMode,
            Variant = directChallengeVariant
        }));
        SetFeedback($"Sent 1v1 challenge to {targetName}!", RoatanVisualAssets.IslandGold);
    }

    private void OnSendDirectChallengeResponse(ResponseObjectDto<DirectChallengeActionResponseDto> dto)
    {
        if (dto == null || !dto.OkResult)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not send challenge."), RoatanVisualAssets.SunsetCoral);
            return;
        }
        string targetName = dto.Object?.Challenge?.TargetUsername ?? "player";
        SetFeedback($"Challenge sent to {targetName} — waiting for response...", RoatanVisualAssets.PalmGreen);
    }

    private void OnRespondDirectChallengeResponse(ResponseObjectDto<DirectChallengeActionResponseDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not respond to challenge."), RoatanVisualAssets.SunsetCoral);
            return;
        }

        if (dto.Object.MatchSnapshot != null)
        {
            ApplyGameStateSnapshot(dto.Object.MatchSnapshot, isRejoin: false);
            return;
        }

        if (dto.Object.Table != null)
        {
            currentLobby = dto.Object.Table;
            localReady = false;
            InLobby.SetOfflineLobby(currentLobby);
            ShowSubView(lobbyView);
            RefreshLobbyView();
            RequestPlayerRoster();
            SetFeedback($"Joined 1v1 challenge table vs {dto.Object.Challenge?.ChallengerUsername}!", RoatanVisualAssets.PalmGreen);
        }
        else
        {
            SetFeedback("Challenge ignored.", RoatanVisualAssets.IslandGold);
        }
    }

    private void OnDirectChallengeNotification(DirectChallengeDto notification)
    {
        if (notification == null) return;

        if (notification.Status == DirectChallengeStatus.Accepted)
        {
            if (notification.GameId.HasValue && notification.GameId.Value > 0)
            {
                activeOnlineMatchId = notification.GameId.Value;
                ClearFeedback();
                if (onlineGameView == null || !onlineGameView.activeSelf)
                {
                    EnterOnlineMatchTable();
                }
                return;
            }

            SetFeedback($"{notification.TargetUsername} accepted your 1v1 challenge!", RoatanVisualAssets.PalmGreen);
            if (currentLobby != null && notification.TableId.HasValue && currentLobby.Id == notification.TableId.Value)
            {
                ShowSubView(lobbyView);
                RefreshLobbyView();
            }
            return;
        }

        if (notification.Status == DirectChallengeStatus.Ignored)
        {
            SetFeedback($"{notification.TargetUsername} ignored your 1v1 challenge.", RoatanVisualAssets.SunsetCoral);
            return;
        }

        if (incomingDirectChallengeModal == null) return;
        pendingDirectChallenge = notification;
        string modeStr = notification.GameMode == MatchFormat.CUT_THROAT ? "Cut-Throat (1v1)" : "Two-Best (1v1)";
        string varStr = notification.Variant == TableStyle.BLOCK ? "Block (Cerrado)" : "Draw";
        string rankBadge = RoatanRankTierHelper.FormatRichBadge(ResolveDisplayElo(notification.ChallengerElo));

        if (incomingDirectChallengeBody != null)
        {
            incomingDirectChallengeBody.text =
                $"<b>{notification.ChallengerUsername}</b>  {rankBadge}\n" +
                $"challenged you to a <b>{modeStr} • {varStr}</b> match!\n\n" +
                $"<size=19><color=#4BE38D>Tap Accept to jump straight into a private 2-seat table.</color></size>";
        }

        incomingDirectChallengeModal.transform.SetAsLastSibling();
        incomingDirectChallengeModal.SetActive(true);
    }

    // ==================== TEAM CHAT & DIRECT MESSAGING ====================

    private void SelectChatChannel(bool showDirectMessages)
    {
        chatShowingDirectMessages = showDirectMessages;
        if (chatShowingDirectMessages)
        {
            EnsureActiveDmPartnerForViewing(preferUnreadPartner: true);
        }
        ClearCurrentChatChannelUnread();
        RefreshChatTabUI();
    }

    private void OnOnlineJoinChat(ChatDto chat)
    {
        if (chat == null) return;
        if (string.Equals(chat.Name, "Game", StringComparison.OrdinalIgnoreCase) || activeOnlineGameChatId <= 0)
        {
            activeOnlineGameChatId = chat.Id;
        }
    }

    private void OnOnlineReceiveGameChat(ReceiveChatMessageDto msg)
    {
        if (msg == null || string.IsNullOrWhiteSpace(msg.Message)) return;
        if (onlineGameView == null || !onlineGameView.activeSelf || onlineTableTalkUI == null) return;

        string localLogin = subscribedClient?.User?.Login;
        if (!string.IsNullOrWhiteSpace(localLogin) && string.Equals(msg.Sender, localLogin, StringComparison.OrdinalIgnoreCase))
        {
            return; // Local player's speech bubble was already rendered immediately on tap
        }

        if (!RoatanQuickEmotes.IsAllowedQuickEmote(msg.Message))
        {
            return;
        }

        // Respect MuteOpponentTableTalk privacy setting for incoming opponent Table Talk popups
        if (RoatanGameSettings.MuteOpponentTableTalk)
        {
            bool isPartner = IsOnlinePartnerSender(msg.Sender);
            if (!isPartner)
            {
                return;
            }
        }

        RoatanSoundFX.Instance?.PlayEmoteCallout();
        onlineTableTalkUI.ShowSpeechBubble(0, string.IsNullOrWhiteSpace(msg.Sender) ? "Player" : msg.Sender, msg.Message.Trim(), new Vector2(0f, 520f));
    }

    private bool IsOnlinePartnerSender(string senderName)
    {
        if (string.IsNullOrWhiteSpace(senderName) || currentLobby?.Players == null || subscribedClient?.User == null) return false;
        bool is2v2 = currentLobby.MaxNumberOfPlayer == 4 &&
                     (currentLobby.MatchFormat == MatchFormat.SIX_LOV || currentLobby.MatchFormat == MatchFormat.TWO_BEST);
        if (!is2v2) return false;

        int mySeat = -1;
        int senderSeat = -1;
        for (int i = 0; i < currentLobby.Players.Count; i++)
        {
            PlayerDto p = currentLobby.Players[i];
            int seat = p.SeatIndex >= 0 ? p.SeatIndex : i;
            if (p.Id == subscribedClient.User.Id) mySeat = seat;
            if (string.Equals(p.Name, senderName, StringComparison.OrdinalIgnoreCase)) senderSeat = seat;
        }
        return mySeat >= 0 && senderSeat >= 0 && mySeat != senderSeat && (mySeat % 2) == (senderSeat % 2);
    }

    private bool IsUserOnMyTeam(long userId)
    {
        if (userId <= 0 || myTeamDetails?.Members == null) return false;
        return myTeamDetails.Members.Any(m => m.UserId == userId);
    }

    private void OpenDirectMessageThread(long partnerUserId, string partnerUsername)
    {
        if (partnerUserId <= 0) return;
        if (RoatanGameSettings.DirectMessagesTeammatesOnly && !IsUserOnMyTeam(partnerUserId))
        {
            SetFeedback("Direct Messages are set to Teammates Only in Settings.", RoatanVisualAssets.IslandGold);
            return;
        }
        activeDmPartnerUserId = partnerUserId;
        activeDmPartnerUsername = string.IsNullOrWhiteSpace(partnerUsername) ? $"Player {partnerUserId}" : partnerUsername;
        dmPartnerNamesByUserId[partnerUserId] = activeDmPartnerUsername;
        if (!dmThreadsByUserId.ContainsKey(partnerUserId))
        {
            dmThreadsByUserId[partnerUserId] = new List<ChatMessageDto>();
        }

        chatShowingDirectMessages = true;
        unreadDmCountByUserId[partnerUserId] = 0;
        ShowSubView(hubView);
        SelectHubBrowserTab(HubBrowserTab.Chat, autoSelectUnreadDm: false);
        if (EnsureConnectedForRequest())
        {
            subscribedClient.AddToSendQueue(MessageFrameBuilder.GetChatHistoryFrame(new GetChatHistoryDto
            {
                ChannelType = SocialChatChannelType.Direct,
                OtherUserId = partnerUserId,
                Limit = 60
            }));
        }
    }

    private void SubmitSocialChatMessage()
    {
        RoatanSoundFX.Instance?.PlayTap();
        if (chatComposeInput == null || !EnsureConnectedForRequest()) return;
        string body = chatComposeInput.text.Trim();
        if (string.IsNullOrEmpty(body)) return;

        if (!chatShowingDirectMessages)
        {
            if (myTeamDetails?.TeamInfo == null)
            {
                SetFeedback("Join or create a team first to use Team Chat.", RoatanVisualAssets.SunsetCoral);
                return;
            }
            chatComposeInput.text = string.Empty;
            subscribedClient.AddToSendQueue(MessageFrameBuilder.SendSocialChatMessageFrame(new ChatMessageDto
            {
                ChannelType = SocialChatChannelType.Team,
                TeamId = myTeamDetails.TeamInfo.Id,
                Body = body
            }));
        }
        else
        {
            if (activeDmPartnerUserId <= 0)
            {
                SetFeedback("Select a player above (or tap Send Message on any player) first.", RoatanVisualAssets.SunsetCoral);
                return;
            }
            chatComposeInput.text = string.Empty;
            subscribedClient.AddToSendQueue(MessageFrameBuilder.SendSocialChatMessageFrame(new ChatMessageDto
            {
                ChannelType = SocialChatChannelType.Direct,
                RecipientUserId = activeDmPartnerUserId,
                Body = body
            }));
        }
    }

    private void OnSendSocialChatMessageResponse(ResponseObjectDto<ChatMessageDto> dto)
    {
        if (dto == null) return;
        if (!dto.OkResult)
        {
            SetFeedback(FormatFriendlyError(dto, "Could not send message."), RoatanVisualAssets.SunsetCoral);
            return;
        }
        if (dto.Object != null)
        {
            AppendChatMessageIfNew(dto.Object, countAsUnread: false);
            if (activeHubTab == HubBrowserTab.Chat)
            {
                RefreshChatTabUI();
            }
        }
    }

    private void OnGetChatHistoryResponse(ResponseObjectDto<ChatHistoryDto> dto)
    {
        if (dto == null || !dto.OkResult || dto.Object == null) return;
        if (dto.Object.Messages != null)
        {
            foreach (ChatMessageDto msg in dto.Object.Messages)
            {
                AppendChatMessageIfNew(msg, countAsUnread: false);
            }
        }
        UpdateChatTabUnreadBadges();
        if (activeHubTab == HubBrowserTab.Chat)
        {
            RefreshChatTabUI();
        }
    }

    private void OnChatMessageReceived(ChatMessageDto msg)
    {
        if (msg == null) return;
        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        bool isFromMe = msg.SenderUserId == selfId;
        if (!isFromMe && msg.ChannelType == SocialChatChannelType.Direct &&
            RoatanGameSettings.DirectMessagesTeammatesOnly && !IsUserOnMyTeam(msg.SenderUserId))
        {
            return;
        }
        bool isOnlineHubVisible = onlineRoot != null && onlineRoot.activeSelf && hubView != null && hubView.activeSelf;
        bool isViewingNow = isOnlineHubVisible && activeHubTab == HubBrowserTab.Chat &&
                            ((msg.ChannelType == SocialChatChannelType.Team && !chatShowingDirectMessages) ||
                             (msg.ChannelType == SocialChatChannelType.Direct && chatShowingDirectMessages &&
                              msg.SenderUserId == activeDmPartnerUserId));

        AppendChatMessageIfNew(msg, countAsUnread: !isFromMe && !isViewingNow);
        UpdateChatTabUnreadBadges();
        if (activeHubTab == HubBrowserTab.Chat)
        {
            RefreshChatTabUI();
        }
    }

    private void AppendChatMessageIfNew(ChatMessageDto msg, bool countAsUnread)
    {
        if (msg == null) return;
        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;

        if (msg.ChannelType == SocialChatChannelType.Team)
        {
            if (teamChatMessages.Any(m => m.MessageId > 0 && m.MessageId == msg.MessageId)) return;
            teamChatMessages.Add(msg);
            if (countAsUnread) unreadTeamChatCount++;
        }
        else
        {
            long partnerId = msg.SenderUserId == selfId ? (msg.RecipientUserId ?? 0) : msg.SenderUserId;
            if (partnerId <= 0) return;

            string partnerName = msg.SenderUserId == selfId
                ? (msg.RecipientUsername ?? $"Player {partnerId}")
                : (msg.SenderUsername ?? $"Player {partnerId}");
            dmPartnerNamesByUserId[partnerId] = partnerName;

            if (!dmThreadsByUserId.TryGetValue(partnerId, out List<ChatMessageDto> thread))
            {
                thread = new List<ChatMessageDto>();
                dmThreadsByUserId[partnerId] = thread;
            }
            if (thread.Any(m => m.MessageId > 0 && m.MessageId == msg.MessageId)) return;
            thread.Add(msg);

            if (countAsUnread)
            {
                unreadDmCountByUserId[partnerId] = unreadDmCountByUserId.TryGetValue(partnerId, out int prev) ? prev + 1 : 1;
            }
        }
    }

    private int GetTotalUnreadDmCount()
    {
        int total = 0;
        foreach (KeyValuePair<long, int> kv in unreadDmCountByUserId)
        {
            if (kv.Value > 0) total += kv.Value;
        }
        return total;
    }

    private void EnsureActiveDmPartnerForViewing(bool preferUnreadPartner)
    {
        int currentPartnerUnread = activeDmPartnerUserId > 0 &&
            unreadDmCountByUserId.TryGetValue(activeDmPartnerUserId, out int curUnread) ? curUnread : 0;

        if (activeDmPartnerUserId <= 0 || (preferUnreadPartner && currentPartnerUnread <= 0))
        {
            foreach (KeyValuePair<long, int> kv in unreadDmCountByUserId)
            {
                if (kv.Value > 0)
                {
                    activeDmPartnerUserId = kv.Key;
                    activeDmPartnerUsername = dmPartnerNamesByUserId.TryGetValue(kv.Key, out string name) && !string.IsNullOrWhiteSpace(name)
                        ? name
                        : $"Player {kv.Key}";
                    return;
                }
            }
        }
    }

    private void ClearCurrentChatChannelUnread()
    {
        if (!chatShowingDirectMessages)
        {
            unreadTeamChatCount = 0;
        }
        else
        {
            // Clear Direct Messages unread indicator as soon as the Direct Messages sub-tab is opened
            unreadDmCountByUserId.Clear();
        }
        UpdateChatTabUnreadBadges();
    }

    private void UpdateChatTabUnreadBadges()
    {
        int totalDmUnread = GetTotalUnreadDmCount();
        bool hasTeamUnread = unreadTeamChatCount > 0;
        bool hasDmUnread = totalDmUnread > 0;
        bool hasAnyUnread = hasTeamUnread || hasDmUnread;

        if (hubChatTabLabel != null)
        {
            hubChatTabLabel.text = "Chat";
        }
        if (hubChatBellBadgeObj != null)
        {
            // Colored bell icon remains visible until all unread messages in both Team & Direct channels have been viewed
            hubChatBellBadgeObj.SetActive(hasAnyUnread);
            if (!hasAnyUnread)
            {
                hubChatBellBadgeObj.transform.localScale = Vector3.one;
                if (hubChatBellIconImg != null)
                {
                    hubChatBellIconImg.rectTransform.localRotation = Quaternion.identity;
                    hubChatBellIconImg.color = RoatanVisualAssets.NotificationGold;
                }
            }
        }
        if (chatTeamSubTabLabel != null)
        {
            chatTeamSubTabLabel.text = "Team Chat";
        }
        if (chatTeamUnreadBadgeObj != null)
        {
            chatTeamUnreadBadgeObj.SetActive(hasTeamUnread);
            if (!hasTeamUnread)
            {
                chatTeamUnreadBadgeObj.transform.localScale = Vector3.one;
            }
        }
        if (chatDmSubTabLabel != null)
        {
            chatDmSubTabLabel.text = "Direct Messages";
        }
        if (chatDmUnreadBadgeObj != null)
        {
            chatDmUnreadBadgeObj.SetActive(hasDmUnread);
            if (!hasDmUnread)
            {
                chatDmUnreadBadgeObj.transform.localScale = Vector3.one;
            }
        }
    }

    private void RefreshChatTabUI()
    {
        Color inactive = RoatanVisualAssets.InactiveSlate;
        if (chatTeamSubTabImg != null) chatTeamSubTabImg.color = !chatShowingDirectMessages ? RoatanVisualAssets.VibrantGreen : inactive;
        if (chatDmSubTabImg != null) chatDmSubTabImg.color = chatShowingDirectMessages ? RoatanVisualAssets.BrightLagoon : inactive;
        if (chatDmPartnersStripObj != null) chatDmPartnersStripObj.SetActive(chatShowingDirectMessages);
        UpdateChatTabUnreadBadges();

        if (chatShowingDirectMessages)
        {
            RefreshDmPartnersStripUI();
            if (chatActiveChannelHeader != null)
            {
                chatActiveChannelHeader.text = activeDmPartnerUserId > 0
                    ? $"DIRECT MESSAGE  •  {activeDmPartnerUsername}"
                    : "DIRECT MESSAGES — Tap a player below or tap Send Message on any player";
            }
        }
        else
        {
            if (chatActiveChannelHeader != null)
            {
                chatActiveChannelHeader.text = myTeamDetails?.TeamInfo != null
                    ? $"TEAM CHAT  •  [{myTeamDetails.TeamInfo.Tag}] {myTeamDetails.TeamInfo.Name}"
                    : "TEAM CHAT — Join or create a team to chat with your crew";
            }
        }

        if (chatMessagesListContent == null) return;
        foreach (GameObject go in spawnedChatMessageRows) Destroy(go);
        spawnedChatMessageRows.Clear();

        List<ChatMessageDto> messages = !chatShowingDirectMessages
            ? teamChatMessages
            : (activeDmPartnerUserId > 0 && dmThreadsByUserId.TryGetValue(activeDmPartnerUserId, out List<ChatMessageDto> dmList)
                ? dmList
                : new List<ChatMessageDto>());

        if (messages.Count == 0)
        {
            GameObject emptyCard = CreateCard(chatMessagesListContent, "EmptyChatRow", new Color(0.07f, 0.19f, 0.25f, 0.78f), Vector2.zero, new Vector2(890f, 88f));
            emptyCard.AddComponent<LayoutElement>().preferredHeight = 88f;
            string emptyMsg = !chatShowingDirectMessages
                ? (myTeamDetails?.TeamInfo != null ? "No team messages yet — say hello to your crew!" : "Join or create a team in the Teams tab to unlock Team Chat.")
                : (activeDmPartnerUserId > 0 ? $"No messages with {activeDmPartnerUsername} yet — start the conversation!" : "Select a player chip above to open a Direct Message thread.");
            CreateText(emptyCard.transform, "EmptyLbl", emptyMsg, 22, FontStyles.Italic, new Color(0.84f, 0.94f, 0.97f), Vector2.zero, new Vector2(840f, 60f));
            spawnedChatMessageRows.Add(emptyCard);
            return;
        }

        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        foreach (ChatMessageDto msg in messages)
        {
            bool isMine = msg.SenderUserId == selfId;
            // High-contrast incoming (left-aligned slate w/ gold border) vs outgoing (right-aligned rich emerald) speech bubbles
            GameObject rowContainer = new GameObject($"ChatMsg_{msg.MessageId}");
            rowContainer.transform.SetParent(chatMessagesListContent, false);
            RectTransform rcRect = rowContainer.AddComponent<RectTransform>();
            rcRect.sizeDelta = new Vector2(890f, 108f);
            rowContainer.AddComponent<LayoutElement>().preferredHeight = 108f;

            Color bubbleBg = isMine
                ? new Color(0.14f, 0.42f, 0.30f, 0.98f)
                : new Color(0.09f, 0.19f, 0.28f, 0.98f);
            float bubbleW = 680f;
            float bubbleX = isMine ? 100f : -100f;
            GameObject bubble = CreateCard(rowContainer.transform, "Bubble", bubbleBg, new Vector2(bubbleX, 0f), new Vector2(bubbleW, 102f));
            CreateOutline(bubble.transform, isMine ? new Color(0.32f, 0.76f, 0.52f, 0.65f) : new Color(0.95f, 0.74f, 0.24f, 0.65f));

            string senderTag = isMine ? "<color=#F7C948>You</color>" : $"<color=#F7C948>{msg.SenderUsername}</color>";
            string timeStr = msg.SentUtc.ToLocalTime().ToString("HH:mm");
            TMP_Text headerTxt = CreateText(bubble.transform, "Sender", $"{senderTag}   <size=18><color=#A9CBD6>{timeStr}</color></size>", 21, FontStyles.Bold, Color.white, new Vector2(0f, 24f), new Vector2(bubbleW - 36f, 32f));
            headerTxt.alignment = isMine ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;

            TMP_Text bodyTxt = CreateText(bubble.transform, "Body", msg.Body ?? string.Empty, 25, FontStyles.Normal, Color.white, new Vector2(0f, -18f), new Vector2(bubbleW - 36f, 44f));
            bodyTxt.alignment = isMine ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;

            spawnedChatMessageRows.Add(rowContainer);
        }
    }

    private void RefreshDmPartnersStripUI()
    {
        if (chatDmPartnersContent == null) return;
        foreach (GameObject chip in spawnedChatPartnerChips) Destroy(chip);
        spawnedChatPartnerChips.Clear();

        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        Dictionary<long, string> partners = new Dictionary<long, string>(dmPartnerNamesByUserId);

        if (myTeamDetails?.Members != null)
        {
            foreach (TeamMemberDto m in myTeamDetails.Members)
            {
                if (m.UserId != selfId && !partners.ContainsKey(m.UserId))
                {
                    partners[m.UserId] = m.Username;
                }
            }
        }
        foreach (PlayerPresenceDto p in latestRoster)
        {
            if (p.UserId != selfId && p.IsOnline && !partners.ContainsKey(p.UserId))
            {
                partners[p.UserId] = p.Username;
            }
        }

        List<KeyValuePair<long, string>> orderedPartners = partners
            .OrderByDescending(kv => unreadDmCountByUserId.TryGetValue(kv.Key, out int u) && u > 0 ? 2 : (kv.Key == activeDmPartnerUserId ? 1 : 0))
            .ToList();

        if (activeDmPartnerUserId <= 0 && orderedPartners.Count > 0)
        {
            KeyValuePair<long, string> first = orderedPartners[0];
            activeDmPartnerUserId = first.Key;
            activeDmPartnerUsername = first.Value;
            bool isViewingDmNow = onlineRoot != null && onlineRoot.activeSelf &&
                                  hubView != null && hubView.activeSelf &&
                                  activeHubTab == HubBrowserTab.Chat && chatShowingDirectMessages;
            if (isViewingDmNow && unreadDmCountByUserId.TryGetValue(activeDmPartnerUserId, out int firstUnread) && firstUnread > 0)
            {
                unreadDmCountByUserId[activeDmPartnerUserId] = 0;
                UpdateChatTabUnreadBadges();
            }
        }

        foreach (KeyValuePair<long, string> kv in orderedPartners.Take(6))
        {
            long partnerId = kv.Key;
            string partnerName = kv.Value;
            int unread = unreadDmCountByUserId.TryGetValue(partnerId, out int u) ? u : 0;
            bool selected = partnerId == activeDmPartnerUserId;
            string label = unread > 0 ? $"{partnerName} ({unread})" : partnerName;
            Color bg = selected
                ? RoatanVisualAssets.IslandGold
                : (unread > 0 ? new Color(0.56f, 0.21f, 0.18f, 1f) : new Color(0.12f, 0.25f, 0.32f, 1f));

            Button chipBtn = CreatePillButton(chatDmPartnersContent, $"DmChip_{partnerId}", label, bg, Vector2.zero, new Vector2(182f, 48f), 20, () =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                OpenDirectMessageThread(partnerId, partnerName);
            });
            chipBtn.gameObject.AddComponent<LayoutElement>().preferredWidth = 182f;
            if (selected)
            {
                TMP_Text lbl = chipBtn.GetComponentInChildren<TMP_Text>();
                if (lbl != null) lbl.color = new Color(0.06f, 0.10f, 0.14f, 1f);
            }
            else if (unread > 0)
            {
                CreateExclamationBadge(chipBtn.transform, "UnreadDmChipBadge", RoatanVisualAssets.NotificationCoral, new Vector2(1f, 1f), new Vector2(-4f, -4f), 24f);
            }
            spawnedChatPartnerChips.Add(chipBtn.gameObject);
        }
    }

    private void RefreshPlayersRosterUI()
    {
        if (playersRosterContent == null) return;
        foreach (GameObject row in spawnedRosterRows) Destroy(row);
        spawnedRosterRows.Clear();

        if (latestRoster.Count == 0)
        {
            GameObject emptyRow = CreateCard(playersRosterContent, "EmptyPlayersRow", new Color(0.08f, 0.21f, 0.27f, 0.78f), Vector2.zero, new Vector2(900f, 96f));
            emptyRow.AddComponent<LayoutElement>().preferredHeight = 96f;
            CreateText(emptyRow.transform, "EmptyLbl", "No registered players found yet.", 25, FontStyles.Italic, new Color(0.84f, 0.94f, 0.97f), Vector2.zero, new Vector2(850f, 64f));
            spawnedRosterRows.Add(emptyRow);
            return;
        }

        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        foreach (PlayerPresenceDto player in latestRoster)
        {
            SpawnRosterRow(playersRosterContent, spawnedRosterRows, player, selfId);
        }
    }

    private bool IsPlayerSeatedInCurrentLobby(long userId)
    {
        if (currentLobby == null || userId <= 0) return false;
        if (currentLobby.Players != null && currentLobby.Players.Any(p => p != null && p.Id == userId))
        {
            return true;
        }
        if (currentLobby.Seats != null && currentLobby.Seats.Any(s => s != null && s.IsOccupied && s.Player != null && s.Player.Id == userId))
        {
            return true;
        }
        return false;
    }

    private void RefreshInvitePlayersModalUI()
    {
        if (invitePlayersListContent == null) return;
        foreach (GameObject row in spawnedInviteModalRows) Destroy(row);
        spawnedInviteModalRows.Clear();

        long selfId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        List<PlayerPresenceDto> invitable = latestRoster
            .Where(p => p != null && p.UserId != selfId && !IsPlayerSeatedInCurrentLobby(p.UserId))
            .ToList();
        if (invitable.Count == 0)
        {
            GameObject emptyRow = CreateCard(invitePlayersListContent, "NoInvitableRow", new Color(0.08f, 0.21f, 0.27f, 0.78f), Vector2.zero, new Vector2(800f, 92f));
            emptyRow.AddComponent<LayoutElement>().preferredHeight = 92f;
            string emptyMsg = latestRoster.Any(p => p != null && p.UserId != selfId)
                ? "All online players are already seated at this table."
                : "No other players registered yet.";
            CreateText(emptyRow.transform, "EmptyLbl", emptyMsg, 24, FontStyles.Italic, new Color(0.84f, 0.94f, 0.97f), Vector2.zero, new Vector2(760f, 60f));
            spawnedInviteModalRows.Add(emptyRow);
            return;
        }

        foreach (PlayerPresenceDto player in invitable)
        {
            SpawnRosterRow(invitePlayersListContent, spawnedInviteModalRows, player, selfId);
        }
    }

    private void SpawnRosterRow(RectTransform parent, List<GameObject> bucket, PlayerPresenceDto player, long selfId)
    {
        PlayerPresenceDto captured = player;
        Color bg = player.IsOnline
            ? new Color(0.07f, 0.22f, 0.29f, 0.97f)
            : new Color(0.06f, 0.13f, 0.19f, 0.86f);

        GameObject row = CreateCard(parent, $"Roster_{player.UserId}", bg, Vector2.zero, new Vector2(900f, 114f));
        row.AddComponent<LayoutElement>().preferredHeight = 114f;
        CreateOutline(row.transform, player.IsOnline ? new Color(0.24f, 0.54f, 0.62f, 0.45f) : new Color(0.24f, 0.30f, 0.36f, 0.30f));

        Color dotColor = player.IsOnline ? new Color(0.22f, 0.90f, 0.50f, 1f) : new Color(0.48f, 0.54f, 0.60f, 1f);
        CreateIcon(row.transform, "StatusDot", RoatanVisualAssets.CircleSprite, dotColor, new Vector2(-416f, 0f), new Vector2(20f, 20f));

        // Enlarged Circular Player Avatar Thumbnail with Rim
        GameObject avObj = new GameObject("Avatar");
        avObj.transform.SetParent(row.transform, false);
        RectTransform avRect = avObj.AddComponent<RectTransform>();
        avRect.anchoredPosition = new Vector2(-354f, 0f);
        avRect.sizeDelta = new Vector2(72f, 72f);
        Image avImg = avObj.AddComponent<Image>();
        avImg.raycastTarget = false;
        CreateCircleRing(avObj.transform, player.IsOnline ? RoatanVisualAssets.BrightGold : new Color(0.42f, 0.50f, 0.58f, 0.65f), 6f);
        TMP_Text avInit = CreateText(avObj.transform, "Init", "?", 25, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(60f, 44f));
        avInit.raycastTarget = false;
        ApplyCircularAvatar(avImg, avInit, $"roster_{player.UserId}", player.AvatarBase64, player.Username);

        string youSuffix = player.UserId == selfId ? " (You)" : string.Empty;
        string rosterRankBadge = player.IsGuest
            ? "<color=#F7C948>[Guest]</color>"
            : RoatanRankTierHelper.FormatRichBadge(ResolveDisplayElo(player.Elo));
        CreateText(row.transform, "PName", $"{player.Username}{youSuffix}  <size=21>{rosterRankBadge}</size>", 25, FontStyles.Bold, player.IsOnline ? Color.white : new Color(0.72f, 0.78f, 0.82f), new Vector2(-60f, 20f), new Vector2(490f, 40f)).alignment = TextAlignmentOptions.MidlineLeft;

        string statusText = player.IsOnline
            ? (string.IsNullOrWhiteSpace(player.TableName) ? player.Status : $"{player.Status} • {player.TableName}")
            : "Offline";
        Color statusColor = !player.IsOnline
            ? new Color(0.58f, 0.65f, 0.70f)
            : (player.Status == "Available" ? new Color(0.32f, 0.92f, 0.58f) : RoatanVisualAssets.BrightGold);
        CreateText(row.transform, "PStatus", statusText, 21, FontStyles.Bold, statusColor, new Vector2(-60f, -22f), new Vector2(490f, 34f)).alignment = TextAlignmentOptions.MidlineLeft;

        if (player.UserId != selfId)
        {
            Button rowBtn = row.AddComponent<Button>();
            rowBtn.transition = Selectable.Transition.ColorTint;
            rowBtn.onClick.AddListener(() =>
            {
                RoatanSoundFX.Instance?.PlayTap();
                OpenPlayerActionModal(new PlayerActionProfileData
                {
                    UserId = captured.UserId,
                    Username = captured.Username,
                    AvatarBase64 = captured.AvatarBase64,
                    Elo = ResolveDisplayElo(captured.Elo),
                    Wins = captured.Wins,
                    Losses = captured.Losses,
                    WinAssists = captured.WinAssists,
                    TotalMoves = captured.TotalMoves,
                    OptimalMoves = captured.OptimalMoves,
                    AverageTurnSeconds = captured.AverageTurnSeconds,
                    IsOnline = captured.IsOnline,
                    TeamId = captured.TeamId,
                    TeamTag = captured.TeamTag
                });
            });
        }

        if (player.IsOnline && player.UserId != selfId)
        {
            bool alreadySeatedHere = IsPlayerSeatedInCurrentLobby(player.UserId);
            bool canInviteNow = !alreadySeatedHere && currentLobby != null && currentLobby.Players.Count < currentLobby.MaxNumberOfPlayer;
            string btnText = alreadySeatedHere ? "Seated" : "Invite";
            Color btnColor = canInviteNow
                ? RoatanVisualAssets.VibrantGreen
                : (alreadySeatedHere ? new Color(0.14f, 0.28f, 0.34f, 0.92f) : new Color(0.18f, 0.28f, 0.34f, 0.85f));
            Button invBtn = CreatePillButton(row.transform, "BtnInvite", btnText, btnColor, new Vector2(318f, 0f), new Vector2(186f, 66f), 24, () =>
            {
                RequestInvitePlayer(captured);
            });
            invBtn.interactable = canInviteNow;
        }

        bucket.Add(row);
    }

    private void RefreshConnectionBadge()
    {
        if (connectionBadgeText == null) return;
        bool connected = Networking.Instance != null && Networking.Instance.IsConnected && !Networking.Instance.IsOfflineMode;
        if (isConnecting)
        {
            connectionBadgeText.text = $"● {RoatanLocalization.T("connecting")}";
            connectionBadgeBg.color = new Color(0.55f, 0.42f, 0.10f, 0.96f);
        }
        else if (connected)
        {
            connectionBadgeText.text = $"● {RoatanLocalization.T("server_connected")}";
            connectionBadgeBg.color = new Color(0.08f, 0.34f, 0.22f, 0.96f);
        }
        else
        {
            connectionBadgeText.text = "● Disconnected";
            connectionBadgeBg.color = new Color(0.60f, 0.18f, 0.16f, 0.96f);
        }
    }

    private void RefreshCreateLobbySelections()
    {
        foreach (KeyValuePair<TableStyle, Image> kv in createTableStyleBtns)
        {
            kv.Value.color = kv.Key == createTableStyle ? RoatanVisualAssets.BrightLagoon : new Color(0.14f, 0.22f, 0.28f, 1f);
        }

        foreach (KeyValuePair<RoatanTableStyle, Image> kv in createBoardTableStyleBtns)
        {
            bool active = kv.Key == createBoardTableStyle;
            kv.Value.color = active ? RoatanVisualAssets.BrightGold : new Color(0.14f, 0.22f, 0.28f, 1f);
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = active ? new Color(0.06f, 0.09f, 0.13f, 1f) : Color.white;
            }
        }

        foreach (KeyValuePair<MatchFormat, Image> kv in createMatchFormatBtns)
        {
            bool active = kv.Key == createMatchFormat;
            kv.Value.color = active ? RoatanVisualAssets.IslandGold : new Color(0.14f, 0.22f, 0.28f, 1f);
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = active ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
            }
        }

        bool isSixLov = createMatchFormat == MatchFormat.SIX_LOV;
        if (createOneOnePlayoffBtn != null)
        {
            createOneOnePlayoffBtn.gameObject.SetActive(isSixLov);
            if (createOneOnePlayoffImg != null)
            {
                createOneOnePlayoffImg.color = createOneOnePlayoff ? RoatanVisualAssets.PalmGreen : new Color(0.14f, 0.22f, 0.28f, 1f);
            }
            if (createOneOnePlayoffLabel != null)
            {
                createOneOnePlayoffLabel.text = createOneOnePlayoff
                    ? "4P (2v2 Partners)  •  1-1 Playoff: ON"
                    : "4P (2v2 Partners)  •  1-1 Playoff: OFF";
            }
        }

        if (isSixLov)
        {
            createLobbyMaxPlayers = 4;
            foreach (KeyValuePair<int, GameObject> kv in createMaxPlayerObjs) kv.Value.SetActive(false);
        }
        else if (createMatchFormat == MatchFormat.TWO_BEST)
        {
            if (createLobbyMaxPlayers == 3) createLobbyMaxPlayers = 2;
            if (createMaxPlayerObjs.ContainsKey(2)) createMaxPlayerObjs[2].SetActive(true);
            if (createMaxPlayerObjs.ContainsKey(3)) createMaxPlayerObjs[3].SetActive(false);
            if (createMaxPlayerObjs.ContainsKey(4)) createMaxPlayerObjs[4].SetActive(true);
        }
        else
        {
            foreach (KeyValuePair<int, GameObject> kv in createMaxPlayerObjs) kv.Value.SetActive(true);
        }

        foreach (KeyValuePair<int, Image> kv in createMaxPlayerBtns)
        {
            kv.Value.color = kv.Key == createLobbyMaxPlayers ? RoatanVisualAssets.BrightLagoon : new Color(0.14f, 0.22f, 0.28f, 1f);
        }

        if (createTurnTimerValueLabel != null)
        {
            createTurnTimerValueLabel.text = RoatanGameSettings.FormatTurnTimer(createTurnTimerSeconds);
        }
        if (createAutoSkipValueLabel != null)
        {
            createAutoSkipValueLabel.text = RoatanGameSettings.FormatAutoSkipCompact(createAutoSkipSeconds);
        }
    }

    private bool IsOnlineFeatureAccessible(string featureKey)
    {
        RoatanRemoteConfigManager cfg = RoatanRemoteConfigManager.Instance;
        return cfg == null || cfg.CanAccessFeature(featureKey, out _);
    }

    private bool CheckOnlineFeatureOrShowPremium(string featureKey, string fallbackLabel, string defaultMessage)
    {
        RoatanRemoteConfigManager cfg = RoatanRemoteConfigManager.Instance;
        if (cfg == null) return true;
        if (cfg.CanAccessFeature(featureKey, out bool requiresPremium))
        {
            return true;
        }

        if (requiresPremium)
        {
            string label = cfg.GetFeatureLabel(featureKey, fallbackLabel);
            RoatanMobileApp.Instance?.ShowGoPremiumModal(label, defaultMessage);
        }
        return false;
    }

    private void RefreshOnlineLiveOpsGates()
    {
        RoatanRemoteConfigManager cfg = RoatanRemoteConfigManager.Instance;

        // 1. Teams & Crews
        bool teamsEnabled = cfg == null || cfg.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureTeamsCrews);
        bool teamsRequiresPremium = false;
        bool teamsAccessible = cfg == null || cfg.CanAccessFeature(RoatanRemoteConfigManager.FeatureTeamsCrews, out teamsRequiresPremium);

        if (hubTeamsTabObj != null) hubTeamsTabObj.SetActive(teamsEnabled);
        if (hubTeamsProBadgeObj != null) hubTeamsProBadgeObj.SetActive(teamsEnabled && !teamsAccessible && teamsRequiresPremium);
        if (lbTeamsSubTabObj != null) lbTeamsSubTabObj.SetActive(teamsEnabled);
        if (lbTeamsProBadgeObj != null) lbTeamsProBadgeObj.SetActive(teamsEnabled && !teamsAccessible && teamsRequiresPremium);
        if ((!teamsEnabled || !teamsAccessible) && activeHubTab == HubBrowserTab.Teams)
        {
            SelectHubBrowserTab(HubBrowserTab.Tables);
        }
        if ((!teamsEnabled || !teamsAccessible) && leaderboardShowingTeams)
        {
            SelectLeaderboardSubTab(showTeams: false);
        }

        // 2. Custom Private Tables
        bool customTablesEnabled = cfg == null || cfg.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureCustomPrivateTables);
        bool customTablesRequiresPremium = false;
        bool customTablesAccessible = cfg == null || cfg.CanAccessFeature(RoatanRemoteConfigManager.FeatureCustomPrivateTables, out customTablesRequiresPremium);

        if (createTableCardObj != null) createTableCardObj.SetActive(customTablesEnabled);
        bool showCustomPro = customTablesEnabled && !customTablesAccessible && customTablesRequiresPremium;
        if (createTableProBadgeObj != null) createTableProBadgeObj.SetActive(showCustomPro);
        if (joinCodeProBadgeObj != null) joinCodeProBadgeObj.SetActive(showCustomPro);

        // 3. Vertical Table Style (Create Table & Lobby)
        bool verticalEnabled = cfg == null || cfg.IsFeatureEnabled(RoatanRemoteConfigManager.FeatureVerticalTableStyle);
        bool verticalRequiresPremium = false;
        bool verticalAccessible = cfg == null || cfg.CanAccessFeature(RoatanRemoteConfigManager.FeatureVerticalTableStyle, out verticalRequiresPremium);
        bool showVerticalPro = verticalEnabled && !verticalAccessible && verticalRequiresPremium;

        if (createVerticalStyleBtnObj != null) createVerticalStyleBtnObj.SetActive(verticalEnabled);
        if (createVerticalStyleProBadgeObj != null) createVerticalStyleProBadgeObj.SetActive(showVerticalPro);
        if (lobbyTableStyleBtnRefs.TryGetValue(RoatanTableStyle.Vertical, out Button lobbyVertBtn) && lobbyVertBtn != null)
        {
            lobbyVertBtn.gameObject.SetActive(verticalEnabled);
        }
        if (lobbyVerticalStyleProBadgeObj != null) lobbyVerticalStyleProBadgeObj.SetActive(showVerticalPro);

        if ((!verticalEnabled || !verticalAccessible) && createBoardTableStyle == RoatanTableStyle.Vertical)
        {
            createBoardTableStyle = RoatanTableStyle.Horizontal;
            RefreshCreateLobbySelections();
        }
    }

    private GameObject CreateOnlineGoldProBadge(Transform parent, Vector2 anchoredPos)
    {
        GameObject pill = CreateCard(parent, "OnlineProBadge", RoatanVisualAssets.OrientationGold, anchoredPos, new Vector2(82f, 30f));
        Image pillImg = pill.GetComponent<Image>();
        pillImg.raycastTarget = false;
        CreateOutline(pill.transform, new Color(0.05f, 0.13f, 0.22f, 0.95f));
        CreateIcon(pill.transform, "ProLock", RoatanVisualAssets.IconLockSprite, new Color(0.05f, 0.13f, 0.22f, 1f), new Vector2(-21f, 0f), new Vector2(16f, 16f));
        TMP_Text txt = CreateText(pill.transform, "ProTxt", "PRO", 15, FontStyles.Bold, new Color(0.05f, 0.13f, 0.22f, 1f), new Vector2(10f, 0f), new Vector2(56f, 26f));
        txt.raycastTarget = false;
        return pill;
    }

    private static string FormatLobbyRulesBadge(
        MatchFormat? format,
        TableStyle? style,
        bool? oneOnePlayoff,
        int? turnTimerSeconds = null,
        int? autoSkipSeconds = null,
        BotSpeedMode? botSpeedMode = null,
        RoatanTableStyle? boardTableStyle = null)
    {
        string fmtStr = !format.HasValue ? "Classic"
            : (format.Value == MatchFormat.SIX_LOV ? "Six-Lov (2v2)"
            : (format.Value == MatchFormat.TWO_BEST ? "Two-Best" : "Cut-Throat (FFA)"));
        string styleStr = !style.HasValue ? "Draw"
            : (style.Value == TableStyle.BLOCK ? "Block (Cerrado)" : "Classic Draw");
        string layoutStr = $"  •  {RoatanGameSettings.FormatTableStyleLabel(boardTableStyle ?? RoatanTableStyle.Horizontal)}";
        string playoffStr = (format == MatchFormat.SIX_LOV && oneOnePlayoff == true) ? "  •  1-1 Playoff" : "";
        string timingStr = string.Empty;
        if (turnTimerSeconds.HasValue || autoSkipSeconds.HasValue)
        {
            int effTurn = MatchTimingConfig.NormalizeOnlineTurnTimer(turnTimerSeconds);
            int effSkip = MatchTimingConfig.NormalizeAutoSkipSeconds(autoSkipSeconds);
            timingStr = $"  •  Turn {effTurn}s / Skip {RoatanGameSettings.FormatAutoSkipCompact(effSkip)}";
        }
        return $"{fmtStr}  •  {styleStr}{layoutStr}{playoffStr}{timingStr}";
    }

    private bool IsLocalPlayerTableHost()
    {
        if (currentLobby == null || subscribedClient?.User == null) return false;
        long myId = subscribedClient.User.Id;
        if (currentLobby.Creator != null && currentLobby.Creator.Id == myId) return true;
        if (currentLobby.IsHouseTable && (currentLobby.Creator == null || currentLobby.Creator.Id == 0))
        {
            PlayerDto firstHuman = currentLobby.Players?.FirstOrDefault(p => !p.IsBot);
            return firstHuman != null && firstHuman.Id == myId;
        }
        return false;
    }

    private void RefreshLobbyView()
    {
        if (currentLobby == null) return;
        lobbyTitleLabel.text = currentLobby.Name;
        string codePart = !string.IsNullOrEmpty(currentLobby.Code) ? $"  •  Code: {currentLobby.Code}" : "";
        string deadlinePart = currentLobby.PlayDeadlineUtc.HasValue ? $"  •  {FormatPlayWindowRemaining(currentLobby.PlayDeadlineUtc)}" : "";
        string humansOnlyPart = currentLobby.IsTeamChallenge && currentLobby.RequireFullHumanSquad ? "  •  Humans Only" : "";
        string rulesBadge = FormatLobbyRulesBadge(
            currentLobby.MatchFormat,
            currentLobby.TableStyle,
            currentLobby.OneOnePlayoff,
            currentLobby.TurnTimerSeconds,
            currentLobby.AutoSkipSeconds,
            currentLobby.BotSpeedMode,
            currentLobby.RoatanTableStyle);
        int seatedCount = currentLobby.Players != null ? currentLobby.Players.Count : 0;
        lobbyInfoLabel.text = $"{rulesBadge}{humansOnlyPart}\nSeated: {seatedCount}/{currentLobby.MaxNumberOfPlayer}{codePart}{deadlinePart}";

        bool isHost = IsLocalPlayerTableHost();
        bool botsAllowed = !(currentLobby.IsTeamChallenge && currentLobby.RequireFullHumanSquad);
        bool isTeam2v2 = currentLobby.MaxNumberOfPlayer == 4 &&
                         (currentLobby.MatchFormat == MatchFormat.SIX_LOV || currentLobby.MatchFormat == MatchFormat.TWO_BEST);

        if (tableFeltLabel != null)
        {
            if (currentLobby.IsTeamChallenge)
            {
                string teamALabel = string.IsNullOrWhiteSpace(currentLobby.TeamAName) ? "Team A" : currentLobby.TeamAName;
                string teamBLabel = string.IsNullOrWhiteSpace(currentLobby.TeamBName) ? "Team B" : currentLobby.TeamBName;
                tableFeltLabel.text = $"TEAM CHALLENGE\n<size=17><color=#F7C948>{teamALabel}\nvs\n{teamBLabel}</color></size>";
            }
            else
            {
                string layoutHint = currentLobby.MaxNumberOfPlayer == 2
                    ? "1v1 Head-to-Head"
                    : (isTeam2v2 ? "2v2 Partners\n(Across = Padna)" : $"{currentLobby.MaxNumberOfPlayer}P Free-For-All");
                tableFeltLabel.text = $"ROATAN TABLE\n<size=19><color=#F7C948>{layoutHint}</color></size>";
            }
        }

        // Build seat list from server Seats or fall back to Players list
        List<LobbySeatDto> seats = new List<LobbySeatDto>();
        if (currentLobby.Seats != null && currentLobby.Seats.Count == currentLobby.MaxNumberOfPlayer)
        {
            seats.AddRange(currentLobby.Seats.OrderBy(s => s.SeatIndex));
        }
        else
        {
            for (int i = 0; i < currentLobby.MaxNumberOfPlayer; i++)
            {
                PlayerDto occupant = currentLobby.Players != null && i < currentLobby.Players.Count ? currentLobby.Players[i] : null;
                seats.Add(new LobbySeatDto
                {
                    SeatIndex = i,
                    IsOccupied = occupant != null,
                    IsBot = occupant != null && occupant.IsBot,
                    BotDifficulty = occupant?.BotDifficulty,
                    Player = occupant
                });
            }
        }

        long localUserId = subscribedClient?.User != null ? subscribedClient.User.Id : -1;
        int localSeatIndex = -1;
        foreach (LobbySeatDto s in seats)
        {
            if (s.IsOccupied && !s.IsBot && s.Player != null && s.Player.Id == localUserId)
            {
                localSeatIndex = s.SeatIndex;
                localReady = s.IsReady;
                break;
            }
        }

        RefreshLobbyTableStyleBar(isHost);

        foreach (GameObject go in spawnedSeatCards) Destroy(go);
        spawnedSeatCards.Clear();

        // Enlarged 4-seat cross layout positions around the visual domino table diagram
        Vector2[] positions2P = { new Vector2(0f, -218f), new Vector2(0f, 218f) };
        Vector2[] positions4P = { new Vector2(0f, -222f), new Vector2(318f, 0f), new Vector2(0f, 222f), new Vector2(-318f, 0f) };
        Vector2[] seatPositions = currentLobby.MaxNumberOfPlayer == 2 ? positions2P : positions4P;

        for (int i = 0; i < seats.Count && i < seatPositions.Length; i++)
        {
            LobbySeatDto seat = seats[i];
            int capturedSeatIdx = seat.SeatIndex;
            bool isTopOrBottom = currentLobby.MaxNumberOfPlayer == 2 || i == 0 || i == 2;
            Vector2 cardSize = isTopOrBottom ? new Vector2(364f, 174f) : new Vector2(264f, 206f);

            string roleLabel;
            if (currentLobby.IsTeamChallenge)
            {
                bool isTeamASeat = (seat.SeatIndex % 2) == 0;
                string crewName = isTeamASeat
                    ? (!string.IsNullOrWhiteSpace(currentLobby.TeamAName) ? currentLobby.TeamAName : "Team A")
                    : (!string.IsNullOrWhiteSpace(currentLobby.TeamBName) ? currentLobby.TeamBName : "Team B");
                roleLabel = seat.SeatIndex == localSeatIndex
                    ? $"{crewName} (You)"
                    : $"{crewName} • Seat {seat.SeatIndex + 1}";
            }
            else if (seat.SeatIndex == localSeatIndex)
            {
                roleLabel = $"Seat {seat.SeatIndex + 1}: You";
            }
            else if (isTeam2v2 && localSeatIndex >= 0 && ((seat.SeatIndex % 2) == (localSeatIndex % 2)))
            {
                roleLabel = $"Seat {seat.SeatIndex + 1}: Padna";
            }
            else if (isTeam2v2 && localSeatIndex < 0 && seat.SeatIndex == 2)
            {
                roleLabel = $"Seat {seat.SeatIndex + 1}: Padna";
            }
            else
            {
                roleLabel = $"Seat {seat.SeatIndex + 1}: Opponent";
            }

            Color seatBg;
            if (seat.SeatIndex == localSeatIndex)
            {
                seatBg = new Color(0.09f, 0.34f, 0.28f, 0.98f);
            }
            else if (seat.IsOccupied && seat.IsBot)
            {
                seatBg = new Color(0.14f, 0.23f, 0.33f, 0.97f);
            }
            else if (seat.IsOccupied)
            {
                seatBg = new Color(0.09f, 0.24f, 0.33f, 0.97f);
            }
            else
            {
                seatBg = new Color(0.04f, 0.12f, 0.19f, 0.94f);
            }

            GameObject seatCard = CreateCard(tableDiagramRoot, $"SeatCard_{seat.SeatIndex}", seatBg, seatPositions[i], cardSize);
            CreateOutline(seatCard.transform, seat.SeatIndex == localSeatIndex
                ? new Color(0.95f, 0.74f, 0.24f, 0.85f)
                : (seat.IsOccupied ? new Color(0.30f, 0.62f, 0.68f, 0.55f) : new Color(0.32f, 0.46f, 0.56f, 0.40f)));
            CreateText(seatCard.transform, "Role", roleLabel, 20, FontStyles.Bold, RoatanVisualAssets.BrightGold, new Vector2(0f, cardSize.y * 0.5f - 24f), new Vector2(cardSize.x - 16f, 30f));

            if (seat.IsOccupied && seat.Player != null)
            {
                string guestSuffix = seat.Player.IsGuest ? " <color=#F7C948>[Guest]</color>" : string.Empty;
                string occupantTitle = seat.IsBot
                    ? $"{seat.Player.Name}"
                    : (seat.Player.Id == localUserId ? $"{seat.Player.Name}{guestSuffix} (You)" : $"{seat.Player.Name}{guestSuffix}");
                string seatRankBadge = seat.Player.IsGuest
                    ? "<color=#F7C948>Guest</color>"
                    : RoatanRankTierHelper.FormatRichBadge(ResolveDisplayElo(seat.Player.Elo));
                string subLine = seat.IsBot
                    ? "Bot • <color=#4BE38D>READY ✓</color>"
                    : (seat.IsReady ? $"{seatRankBadge} • <color=#4BE38D>READY ✓</color>" : $"{seatRankBadge} • <color=#FF9E64>NOT READY</color>");

                // Circular seat avatar thumbnail with crisp gold/green rim
                GameObject seatAvObj = new GameObject("SeatAvatar");
                seatAvObj.transform.SetParent(seatCard.transform, false);
                RectTransform seatAvRect = seatAvObj.AddComponent<RectTransform>();
                float avSize = isTopOrBottom ? 62f : 52f;
                float avX = -cardSize.x * 0.5f + avSize * 0.5f + 14f;
                float avY = seat.IsBot && isHost ? 6f : -6f;
                seatAvRect.anchoredPosition = new Vector2(avX, avY);
                seatAvRect.sizeDelta = new Vector2(avSize, avSize);
                Image seatAvImg = seatAvObj.AddComponent<Image>();
                seatAvImg.raycastTarget = false;
                CreateCircleRing(seatAvObj.transform, (seat.IsBot || seat.IsReady) ? new Color(0.30f, 0.90f, 0.56f, 0.95f) : RoatanVisualAssets.BrightGold, 5f);
                TMP_Text seatAvInit = CreateText(seatAvObj.transform, "Init", "?", isTopOrBottom ? 23 : 19, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(avSize - 6f, avSize - 10f));
                seatAvInit.raycastTarget = false;
                ApplyCircularAvatar(seatAvImg, seatAvInit, $"seat_{seat.Player.Id}", seat.Player.AvatarBase64, seat.Player.Name);

                float textLeftPad = avSize + 26f;
                float textW = cardSize.x - textLeftPad - 12f;
                float textX = textLeftPad * 0.5f - 4f;
                TMP_Text occNameTxt = CreateText(seatCard.transform, "OccName", occupantTitle, isTopOrBottom ? 23 : 20, FontStyles.Bold, Color.white, new Vector2(textX, avY + 14f), new Vector2(textW, 34f));
                occNameTxt.alignment = TextAlignmentOptions.MidlineLeft;
                TMP_Text occSubTxt = CreateText(seatCard.transform, "OccSub", subLine, isTopOrBottom ? 18 : 16, FontStyles.Bold, seat.IsReady ? new Color(0.45f, 0.95f, 0.65f) : new Color(0.84f, 0.94f, 0.98f), new Vector2(textX, avY - 16f), new Vector2(textW, 28f));
                occSubTxt.alignment = TextAlignmentOptions.MidlineLeft;

                if (seat.IsBot && isHost)
                {
                    CreatePillButton(seatCard.transform, "BtnRemoveBot", "Remove Bot", RoatanVisualAssets.SunsetCoral, new Vector2(0f, -cardSize.y * 0.5f + 28f), new Vector2(cardSize.x - 32f, 44f), 19, () =>
                    {
                        RequestRemoveBot(capturedSeatIdx);
                    });
                }
            }
            else
            {
                // Dashed Circular Ring on Open Seats
                float ringSize = isTopOrBottom ? 62f : 68f;
                float ringY = isTopOrBottom ? 12f : 18f;
                CreateIcon(seatCard.transform, "OpenSeatDashedRing", RoatanVisualAssets.DashedCircleSprite, new Color(0.75f, 0.88f, 0.94f, 0.62f), new Vector2(0f, ringY), new Vector2(ringSize, ringSize));
                CreateText(seatCard.transform, "EmptyLbl", "Open Seat", 19, FontStyles.Bold, new Color(0.74f, 0.86f, 0.92f), new Vector2(0f, ringY), new Vector2(cardSize.x - 20f, 28f));

                if (isHost && botsAllowed)
                {
                    float btnW = isTopOrBottom ? 158f : 118f;
                    float offsetX = isTopOrBottom ? 84f : 62f;
                    CreatePillButton(seatCard.transform, "BtnSwitchSeat", "Switch", RoatanVisualAssets.BrightLagoon, new Vector2(-offsetX, -cardSize.y * 0.5f + 34f), new Vector2(btnW, 50f), 19, () =>
                    {
                        RequestSwitchSeat(capturedSeatIdx);
                    });
                    CreatePillButton(seatCard.transform, "BtnAddBot", "+ Bot", RoatanVisualAssets.VibrantGreen, new Vector2(offsetX, -cardSize.y * 0.5f + 34f), new Vector2(btnW, 50f), 19, () =>
                    {
                        RequestAddBot(capturedSeatIdx);
                    });
                }
                else
                {
                    CreatePillButton(seatCard.transform, "BtnSwitchSeat", "Switch Seat", RoatanVisualAssets.BrightLagoon, new Vector2(0f, -cardSize.y * 0.5f + 34f), new Vector2(cardSize.x - 34f, 50f), 20, () =>
                    {
                        RequestSwitchSeat(capturedSeatIdx);
                    });
                }
            }

            spawnedSeatCards.Add(seatCard);
        }

        // Enforce Minimum 2 Real Human Players AND Mandatory Ready Gate for All Seated Humans
        List<LobbySeatDto> humanSeats = seats.Where(s => s.IsOccupied && !s.IsBot && s.Player != null).ToList();
        int humanCount = humanSeats.Count;
        int readyHumanCount = humanSeats.Count(s => s.IsReady);
        List<string> unreadyNames = humanSeats.Where(s => !s.IsReady).Select(s => s.Player.Name).ToList();
        bool hasEnoughHumans = humanCount >= 2;
        bool allFilled = seatedCount >= currentLobby.MaxNumberOfPlayer;
        bool allHumansReady = hasEnoughHumans && unreadyNames.Count == 0;
        bool canLaunchNow = allFilled && allHumansReady;

        if (lobbyTimerLabel != null)
        {
            if (!hasEnoughHumans)
            {
                lobbyTimerLabel.text = $"Need at least 2 real players to start online ({humanCount}/2 humans seated) — use Offline Mode for solo vs bots";
                lobbyTimerLabel.color = RoatanVisualAssets.IslandGold;
            }
            else if (!allFilled)
            {
                lobbyTimerLabel.text = "Tap an open seat to switch, add bots, or Ready up!";
                lobbyTimerLabel.color = Color.white;
            }
            else if (!allHumansReady)
            {
                lobbyTimerLabel.text = !localReady
                    ? "HIT READY TO START! Tap Ready below to launch."
                    : $"Waiting on Ready: {string.Join(", ", unreadyNames)}";
                lobbyTimerLabel.color = RoatanVisualAssets.IslandGold;
            }
            else
            {
                lobbyTimerLabel.text = isHost
                    ? "All players READY — tap Start Match!"
                    : "All players READY — starting match...";
                lobbyTimerLabel.color = new Color(0.45f, 0.95f, 0.65f);
            }
        }

        // Show prominent "Hit Ready to Start!" banner and pulse Ready button when local player is unready at a ready-to-launch table
        bool localNeedsReadyPrompt = localSeatIndex >= 0 && !localReady && hasEnoughHumans && (allFilled || readyHumanCount > 0);
        if (localNeedsReadyPrompt)
        {
            ActivateReadyPromptBanner("HIT READY TO START!\nThe table is waiting on you — tap READY now!", playAudio: allFilled);
        }
        else if (localReady || !hasEnoughHumans)
        {
            ClearReadyPromptBanner();
        }

        // Host Start Match Button vs Ready Button layout
        if (startMatchBtn != null)
        {
            startMatchBtn.gameObject.SetActive(isHost);
            // Allow host to tap when seats are full with 2+ humans even if someone is unready so it sends a Ready Prompt
            startMatchBtn.interactable = allFilled && hasEnoughHumans;
            if (startMatchBtnImg != null)
            {
                startMatchBtnImg.color = canLaunchNow
                    ? RoatanVisualAssets.PalmGreen
                    : (allFilled && hasEnoughHumans ? RoatanVisualAssets.IslandGold : new Color(0.22f, 0.30f, 0.34f, 0.90f));
            }
            if (startMatchBtnLabel != null)
            {
                if (!hasEnoughHumans)
                {
                    startMatchBtnLabel.text = $"Need 2+ Humans ({humanCount}/2)";
                }
                else if (!allFilled)
                {
                    startMatchBtnLabel.text = $"Fill Seats ({seatedCount}/{currentLobby.MaxNumberOfPlayer})";
                }
                else if (!allHumansReady)
                {
                    startMatchBtnLabel.text = $"Prompt Ready ({readyHumanCount}/{humanCount})";
                }
                else
                {
                    startMatchBtnLabel.text = "Start Match";
                }
            }
        }

        if (readyBtnObj != null)
        {
            RectTransform rr = readyBtnObj.GetComponent<RectTransform>();
            rr.anchoredPosition = isHost ? new Vector2(224f, -498f) : new Vector2(0f, -498f);
            rr.sizeDelta = isHost ? new Vector2(436f, 98f) : new Vector2(886f, 98f);
        }

        RefreshLobbyReadyButton();
    }

    private TMP_Text CreateFieldTitle(Transform parent, string name, string title, Vector2 pos)
    {
        TMP_Text lbl = CreateText(parent, name, title, 28, FontStyles.Bold, RoatanVisualAssets.BrightGold, pos, new Vector2(880f, 38f));
        lbl.alignment = TextAlignmentOptions.MidlineLeft;
        return lbl;
    }

    private GameObject CreateVerticalScrollList(Transform parent, string name, Vector2 offsetMin, Vector2 offsetMax, out RectTransform contentRect)
    {
        GameObject scrollObj = new GameObject(name);
        scrollObj.transform.SetParent(parent, false);
        RectTransform srRect = scrollObj.AddComponent<RectTransform>();
        srRect.anchorMin = Vector2.zero;
        srRect.anchorMax = Vector2.one;
        srRect.offsetMin = offsetMin;
        srRect.offsetMax = offsetMax;
        scrollObj.AddComponent<RectMask2D>();
        ScrollRect sr = scrollObj.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.vertical = true;

        GameObject contentObj = new GameObject("Content");
        contentObj.transform.SetParent(scrollObj.transform, false);
        contentRect = contentObj.AddComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        VerticalLayoutGroup vlg = contentObj.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 14f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        ContentSizeFitter csf = contentObj.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.content = contentRect;
        sr.viewport = srRect;
        return scrollObj;
    }

    private void RefreshLobbyReadyButton()
    {
        if (readyBtnLabel == null) return;
        readyBtnLabel.text = localReady ? RoatanLocalization.T("not_ready") : RoatanLocalization.T("ready");
        readyBtnImg.color = localReady ? RoatanVisualAssets.BrightGold : RoatanVisualAssets.VibrantGreen;
        readyBtnLabel.color = localReady ? new Color(0.06f, 0.10f, 0.14f, 1f) : Color.white;
        if (readyToggleSwitchImg != null)
        {
            readyToggleSwitchImg.sprite = localReady ? RoatanVisualAssets.IconToggleOnSprite : RoatanVisualAssets.IconToggleOffSprite;
        }
    }

    private void RefreshLocalizedTexts()
    {
        if (titleLabel != null) titleLabel.text = RoatanLocalization.T("online_title");
        RefreshOnlineTopLeftNavButton();
        if (connectBtnLabel != null) connectBtnLabel.text = RoatanLocalization.T("connect_retry");
        if (signInTabLabel != null) signInTabLabel.text = RoatanLocalization.T("sign_in");
        if (signInSubmitLabel != null) signInSubmitLabel.text = RoatanLocalization.T("sign_in");
        if (registerTabLabel != null) registerTabLabel.text = RoatanLocalization.T("create_account");
        if (registerSubmitLabel != null) registerSubmitLabel.text = RoatanLocalization.T("create_account");
        if (signOutBtnLabel != null) signOutBtnLabel.text = RoatanLocalization.T("sign_out");
        RefreshQuickRankedButtonForAccountType();
        if (createLobbyBtnLabel != null) createLobbyBtnLabel.text = RoatanLocalization.T("create_lobby");
        if (joinCodeBtnLabel != null) joinCodeBtnLabel.text = RoatanLocalization.T("join_code");
        if (refreshLobbiesBtnLabel != null) refreshLobbiesBtnLabel.text = "Refresh";
        if (leaveLobbyBtnLabel != null) leaveLobbyBtnLabel.text = RoatanLocalization.T("leave_lobby");
        RefreshLobbyReadyButton();
        RefreshConnectionBadge();
        RefreshOnlineSettingsHud();
    }

    private void SetFeedback(string msg, Color color)
    {
        if (feedbackToast == null) return;
        // Suppress footer toast during live gameplay so stale "Starting match..." text never lingers
        if (onlineGameView != null && onlineGameView.activeSelf)
        {
            feedbackToast.text = string.Empty;
            if (onlineToastCardObj != null) onlineToastCardObj.SetActive(false);
            return;
        }
        if (onlineToastCardObj != null) onlineToastCardObj.SetActive(true);
        feedbackToast.text = msg;
        feedbackToast.color = color;
        if (onlineToastIconImg != null)
        {
            onlineToastIconImg.color = color;
        }
    }

    private void ClearFeedback()
    {
        if (feedbackToast == null) return;
        feedbackToast.text = string.Empty;
        if (onlineToastCardObj != null) onlineToastCardObj.SetActive(false);
    }

    // ==================== SERVER ENDPOINT & URL NORMALIZATION ====================

    public static string GetLocalhostServerUrl()
    {
        return Application.platform == RuntimePlatform.Android
            ? "http://10.0.2.2:5000"
            : "http://localhost:5000";
    }

    public static string GetPresetUrl(RoatanServerPreset preset)
    {
        switch (preset)
        {
            case RoatanServerPreset.Production:
                return ProductionServerUrl;
            case RoatanServerPreset.CustomTunnel:
                return PlayerPrefs.GetString(PrefCustomServerUrlKey, string.Empty).Trim();
            case RoatanServerPreset.Localhost:
            default:
                return GetLocalhostServerUrl();
        }
    }

    public static RoatanServerPreset GetSavedPreset()
    {
        int raw = PlayerPrefs.GetInt(PrefServerPresetKey, (int)RoatanServerPreset.Localhost);
        if (raw < 0 || raw > 2) return RoatanServerPreset.Localhost;
        return (RoatanServerPreset)raw;
    }

    public static string GetSavedServerUrl()
    {
        string saved = PlayerPrefs.GetString(PrefServerUrlKey, string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(saved))
        {
            return saved;
        }

        // Graceful fallback if only legacy host/port PlayerPrefs existed
        if (PlayerPrefs.HasKey(PrefHostKey))
        {
            string legacyHost = PlayerPrefs.GetString(PrefHostKey, GetDefaultHost()).Trim();
            int legacyPort = PlayerPrefs.GetInt(PrefPortKey, 5000);
            if (!string.IsNullOrWhiteSpace(legacyHost))
            {
                return legacyHost.Contains("://")
                    ? legacyHost
                    : $"http://{legacyHost}:{(legacyPort > 0 ? legacyPort : 5000)}";
            }
        }

        RoatanServerPreset preset = GetSavedPreset();
        string presetUrl = GetPresetUrl(preset);
        return string.IsNullOrWhiteSpace(presetUrl) ? GetLocalhostServerUrl() : presetUrl;
    }

    public static RoatanServerPreset DetectPresetForUrl(string rawUrl, RoatanServerPreset fallback)
    {
        string normalized = NormalizeDisplayUrl(rawUrl);
        if (string.Equals(normalized, NormalizeDisplayUrl(ProductionServerUrl), StringComparison.OrdinalIgnoreCase))
        {
            return RoatanServerPreset.Production;
        }

        if (string.Equals(normalized, NormalizeDisplayUrl(GetLocalhostServerUrl()), StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "http://localhost:5000", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "http://127.0.0.1:5000", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "http://10.0.2.2:5000", StringComparison.OrdinalIgnoreCase))
        {
            return RoatanServerPreset.Localhost;
        }

        return string.IsNullOrWhiteSpace(rawUrl) ? fallback : RoatanServerPreset.CustomTunnel;
    }

    public static void SaveServerEndpoint(RoatanServerPreset preset, string rawUrl)
    {
        string trimmed = string.IsNullOrWhiteSpace(rawUrl) ? GetPresetUrl(preset) : rawUrl.Trim();
        string displayUrl = NormalizeDisplayUrl(trimmed);

        PlayerPrefs.SetInt(PrefServerPresetKey, (int)preset);
        PlayerPrefs.SetString(PrefServerUrlKey, displayUrl);
        if (preset == RoatanServerPreset.CustomTunnel && !string.IsNullOrWhiteSpace(displayUrl))
        {
            PlayerPrefs.SetString(PrefCustomServerUrlKey, displayUrl);
        }

        if (TryResolveServerEndpoint(displayUrl, out Uri wsUri, out _, out bool isTcp, out string tcpHost, out int tcpPort, out _, out _))
        {
            PlayerPrefs.SetString(PrefHostKey, isTcp ? tcpHost : wsUri.Host);
            PlayerPrefs.SetInt(PrefPortKey, isTcp ? tcpPort : wsUri.Port);
        }

        PlayerPrefs.Save();
        if (Networking.Instance != null && !string.IsNullOrWhiteSpace(displayUrl))
        {
            Networking.Instance.SetConfiguredServerUrl(displayUrl);
        }
        ServerEndpointChanged?.Invoke();
    }

    public static string NormalizeDisplayUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return GetLocalhostServerUrl();
        }

        string candidate = rawUrl.Trim().TrimEnd('/');
        if (!candidate.Contains("://"))
        {
            bool local = IsLocalOrLanHost(candidate);
            candidate = (local ? "http://" : "https://") + candidate;
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri parsed))
        {
            return rawUrl.Trim().TrimEnd('/');
        }

        UriBuilder ub = new UriBuilder(parsed);
        if ((string.Equals(ub.Scheme, "https", StringComparison.OrdinalIgnoreCase) || string.Equals(ub.Scheme, "wss", StringComparison.OrdinalIgnoreCase)) && ub.Port == 443)
        {
            ub.Port = -1;
        }
        else if ((string.Equals(ub.Scheme, "http", StringComparison.OrdinalIgnoreCase) || string.Equals(ub.Scheme, "ws", StringComparison.OrdinalIgnoreCase)) && ub.Port == 80)
        {
            ub.Port = -1;
        }
        else if (IsLocalOrLanHost(ub.Host) && parsed.IsDefaultPort && !rawUrl.Contains(":"))
        {
            ub.Port = 5000;
        }

        string path = ub.Path?.TrimEnd('/') ?? string.Empty;
        ub.Path = string.IsNullOrEmpty(path) ? string.Empty : path;
        return ub.Uri.ToString().TrimEnd('/');
    }

    /// <summary>
    /// Normalizes any https://, wss://, http://, ws://, bare domain (e.g. Cloudflare Tunnel),
    /// or legacy tcp:// endpoint into a ready-to-connect WebSocket URI or TCP target.
    /// </summary>
    public static bool TryResolveServerEndpoint(
        string rawUrl,
        out Uri wsUri,
        out string normalizedDisplayUrl,
        out bool isLegacyTcp,
        out string tcpHost,
        out int tcpPort,
        out bool tcpUseSsl,
        out string errorMessage)
    {
        wsUri = null;
        normalizedDisplayUrl = string.Empty;
        isLegacyTcp = false;
        tcpHost = string.Empty;
        tcpPort = 0;
        tcpUseSsl = false;
        errorMessage = string.Empty;

        string trimmed = string.IsNullOrWhiteSpace(rawUrl) ? GetLocalhostServerUrl() : rawUrl.Trim();
        trimmed = trimmed.TrimEnd('/');

        // Explicit legacy TCP scheme (tcp://host:port or tcps://host:port)
        if (trimmed.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("tcps://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri tcpUri) || string.IsNullOrWhiteSpace(tcpUri.Host))
            {
                errorMessage = "Malformed TCP endpoint.";
                return false;
            }

            isLegacyTcp = true;
            tcpHost = tcpUri.Host;
            tcpPort = tcpUri.Port > 0 ? tcpUri.Port : 10000;
            tcpUseSsl = trimmed.StartsWith("tcps://", StringComparison.OrdinalIgnoreCase);
            normalizedDisplayUrl = $"{(tcpUseSsl ? "tcps" : "tcp")}://{tcpHost}:{tcpPort}";
            return true;
        }

        string withScheme = trimmed;
        bool hadExplicitPort = false;
        if (!withScheme.Contains("://"))
        {
            hadExplicitPort = withScheme.Contains(":");
            bool local = IsLocalOrLanHost(withScheme);
            withScheme = (local ? "http://" : "https://") + withScheme;
        }
        else
        {
            int schemeEnd = withScheme.IndexOf("://", StringComparison.Ordinal) + 3;
            string authority = withScheme.Substring(schemeEnd);
            int slashIdx = authority.IndexOf('/');
            if (slashIdx >= 0) authority = authority.Substring(0, slashIdx);
            hadExplicitPort = authority.Contains(":");
        }

        if (!Uri.TryCreate(withScheme, UriKind.Absolute, out Uri parsed) || string.IsNullOrWhiteSpace(parsed.Host))
        {
            errorMessage = "Enter a valid https://, wss://, or http:// URL.";
            return false;
        }

        string lowerScheme = parsed.Scheme.ToLowerInvariant();
        if (lowerScheme != "https" && lowerScheme != "http" && lowerScheme != "wss" && lowerScheme != "ws")
        {
            errorMessage = $"Unsupported scheme '{parsed.Scheme}'. Use https:// or wss://.";
            return false;
        }

        bool isSecure = lowerScheme == "https" || lowerScheme == "wss";
        string wsScheme = isSecure ? "wss" : "ws";

        UriBuilder wsBuilder = new UriBuilder(parsed)
        {
            Scheme = wsScheme
        };

        // Strip redundant default ports (:443 for wss, :80 for ws); default local hosts without port to :5000
        if (isSecure && (parsed.IsDefaultPort || wsBuilder.Port == 443 || wsBuilder.Port == 80))
        {
            wsBuilder.Port = -1;
        }
        else if (!isSecure && !hadExplicitPort && IsLocalOrLanHost(parsed.Host))
        {
            wsBuilder.Port = 5000;
        }
        else if (!isSecure && (parsed.IsDefaultPort || wsBuilder.Port == 80))
        {
            wsBuilder.Port = -1;
        }

        string cleanPath = (wsBuilder.Path ?? string.Empty).TrimEnd('/');
        if (string.IsNullOrEmpty(cleanPath))
        {
            wsBuilder.Path = "/ws";
        }
        else
        {
            wsBuilder.Path = cleanPath;
        }

        wsUri = wsBuilder.Uri;

        UriBuilder displayBuilder = new UriBuilder(wsUri)
        {
            Scheme = lowerScheme == "ws" || lowerScheme == "wss" ? lowerScheme : (isSecure ? "https" : "http"),
            Path = string.Equals(cleanPath, "/ws", StringComparison.OrdinalIgnoreCase) ? string.Empty : cleanPath
        };
        if ((isSecure && displayBuilder.Port == 443) || (!isSecure && displayBuilder.Port == 80))
        {
            displayBuilder.Port = -1;
        }
        normalizedDisplayUrl = displayBuilder.Uri.ToString().TrimEnd('/');
        return true;
    }

    private static bool IsLocalOrLanHost(string hostOrAuthority)
    {
        if (string.IsNullOrWhiteSpace(hostOrAuthority)) return true;
        string hostOnly = hostOrAuthority.Trim();
        int slashIdx = hostOnly.IndexOf('/');
        if (slashIdx >= 0) hostOnly = hostOnly.Substring(0, slashIdx);
        int colonIdx = hostOnly.IndexOf(':');
        if (colonIdx >= 0) hostOnly = hostOnly.Substring(0, colonIdx);

        if (string.Equals(hostOnly, "localhost", StringComparison.OrdinalIgnoreCase) ||
            hostOnly == "127.0.0.1" ||
            hostOnly == "10.0.2.2")
        {
            return true;
        }

        return hostOnly.StartsWith("192.168.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("10.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.16.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.17.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.18.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.19.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.2", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.30.", StringComparison.Ordinal) ||
               hostOnly.StartsWith("172.31.", StringComparison.Ordinal);
    }

    private void SelectServerPresetInAuthView(RoatanServerPreset preset)
    {
        activeServerPreset = preset;
        string targetUrl = GetPresetUrl(preset);

        if (serverUrlInput != null)
        {
            suppressServerInputEvents = true;
            serverUrlInput.text = targetUrl;
            suppressServerInputEvents = false;
        }

        if (!string.IsNullOrWhiteSpace(targetUrl))
        {
            SaveServerEndpoint(preset, targetUrl);
        }
        else
        {
            PlayerPrefs.SetInt(PrefServerPresetKey, (int)preset);
            PlayerPrefs.Save();
            RefreshServerPresetVisuals();
            UpdateServerEndpointPreview(targetUrl);
        }
    }

    private void OnAuthServerUrlChanged(string newText)
    {
        if (suppressServerInputEvents) return;
        activeServerPreset = DetectPresetForUrl(newText, RoatanServerPreset.CustomTunnel);
        RefreshServerPresetVisuals();
        UpdateServerEndpointPreview(newText);
    }

    private void SyncServerEndpointFieldsFromPrefs()
    {
        activeServerPreset = GetSavedPreset();
        string savedUrl = GetSavedServerUrl();
        if (serverUrlInput != null)
        {
            suppressServerInputEvents = true;
            serverUrlInput.text = savedUrl;
            suppressServerInputEvents = false;
        }
        RefreshServerPresetVisuals();
        UpdateServerEndpointPreview(savedUrl);
    }

    private void RefreshServerPresetVisuals()
    {
        foreach (KeyValuePair<RoatanServerPreset, Image> kv in serverPresetBtns)
        {
            if (kv.Value == null) continue;
            bool selected = kv.Key == activeServerPreset;
            kv.Value.color = selected ? RoatanVisualAssets.IslandGold : new Color(0.14f, 0.22f, 0.28f, 1f);
            TMP_Text lbl = kv.Value.GetComponentInChildren<TMP_Text>();
            if (lbl != null)
            {
                lbl.color = selected ? new Color(0.08f, 0.10f, 0.12f, 1f) : Color.white;
            }
        }
    }

    private void UpdateServerEndpointPreview(string rawUrl)
    {
        if (serverEndpointPreviewLabel == null) return;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            serverEndpointPreviewLabel.text = "Paste your Cloudflare Tunnel URL (e.g. https://random-words.trycloudflare.com)";
            serverEndpointPreviewLabel.color = new Color(0.75f, 0.90f, 0.94f);
            return;
        }

        if (TryResolveServerEndpoint(rawUrl, out Uri wsUri, out _, out bool isTcp, out string tcpHost, out int tcpPort, out bool tcpSsl, out string err))
        {
            serverEndpointPreviewLabel.text = isTcp
                ? $"Endpoint: {(tcpSsl ? "tcps" : "tcp")}://{tcpHost}:{tcpPort}"
                : $"WebSocket: {wsUri}";
            serverEndpointPreviewLabel.color = new Color(0.68f, 0.95f, 0.80f);
        }
        else
        {
            serverEndpointPreviewLabel.text = err;
            serverEndpointPreviewLabel.color = RoatanVisualAssets.SunsetCoral;
        }
    }

    private static string GetDefaultHost()
    {
        return Application.platform == RuntimePlatform.Android ? "10.0.2.2" : "127.0.0.1";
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
            obj.AddComponent<Image>().color = color;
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
            TMP_Text txt = CreateText(obj.transform, "Label", label, fontSize, FontStyles.Bold, Color.white, Vector2.zero, size - new Vector2(18f, 10f));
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

    private static Image CreateCircleRing(Transform parent, Color color, float expandPx = 6f)
    {
        GameObject ringObj = new GameObject("CircleRing");
        ringObj.transform.SetParent(parent, false);
        RectTransform rect = ringObj.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-expandPx * 0.5f, -expandPx * 0.5f);
        rect.offsetMax = new Vector2(expandPx * 0.5f, expandPx * 0.5f);
        Image img = ringObj.AddComponent<Image>();
        img.sprite = RoatanVisualAssets.CircleOutlineSprite;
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
        CreateCircleRing(obj.transform, new Color(0.95f, 0.74f, 0.24f, 0.85f), 2f);

        Button btn = obj.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);
        TMP_Text txt = CreateText(obj.transform, "Label", label, fontSize, FontStyles.Bold, Color.white, Vector2.zero, new Vector2(diameter, diameter));
        txt.raycastTarget = false;
        return btn;
    }

    private Button CreateNavTabButton(
        Transform parent,
        string name,
        string label,
        Sprite iconSprite,
        Color bgColor,
        Vector2 pos,
        Vector2 size,
        int fontSize,
        UnityEngine.Events.UnityAction onClick,
        out Image bgImg,
        out Image iconImg,
        out TMP_Text labelTxt)
    {
        Button btn = CreatePillButton(parent, name, "", bgColor, pos, size, fontSize, onClick);
        CreateOutline(btn.transform, new Color(0.28f, 0.46f, 0.58f, 0.45f));
        bgImg = btn.GetComponent<Image>();
        iconImg = CreateIcon(btn.transform, "TabIcon", iconSprite, RoatanVisualAssets.IslandGold, new Vector2(0f, 16f), new Vector2(30f, 30f));
        labelTxt = CreateText(btn.transform, "TabLabel", label, fontSize, FontStyles.Bold, Color.white, new Vector2(0f, -18f), new Vector2(size.x - 10f, 30f));
        labelTxt.enableWordWrapping = false;
        labelTxt.raycastTarget = false;
        return btn;
    }

    private TMP_InputField CreateIconInputField(Transform parent, string name, string placeholder, string initialValue, Vector2 pos, Vector2 size, Sprite leadingIcon, bool isPassword = false)
    {
        TMP_InputField input = CreateInputField(parent, name, placeholder, initialValue, pos, size, isPassword);
        CreateOutline(input.transform, new Color(0.28f, 0.44f, 0.56f, 0.50f));
        if (leadingIcon != null)
        {
            CreateIcon(input.transform, "LeadingIcon", leadingIcon, new Color(0.62f, 0.72f, 0.80f, 0.90f), new Vector2(-size.x * 0.5f + 38f, 0f), new Vector2(34f, 34f));
            if (input.textViewport != null)
            {
                input.textViewport.offsetMin = new Vector2(72f, 8f);
            }
        }
        return input;
    }

    private GameObject CreateChatBellBadge(Transform parent, out Image glowImg, out Image bellIconImg)
    {
        GameObject root = new GameObject("ChatUnreadBellBadge");
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.AddComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(1f, 1f);
        rootRect.anchorMax = new Vector2(1f, 1f);
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.anchoredPosition = new Vector2(-6f, -2f);
        rootRect.sizeDelta = new Vector2(42f, 42f);

        // Soft pulsing outer coral/gold highlight ring
        GameObject glowObj = new GameObject("GlowRing");
        glowObj.transform.SetParent(root.transform, false);
        RectTransform glowRect = glowObj.AddComponent<RectTransform>();
        glowRect.anchoredPosition = Vector2.zero;
        glowRect.sizeDelta = new Vector2(44f, 44f);
        glowImg = glowObj.AddComponent<Image>();
        glowImg.sprite = RoatanVisualAssets.CircleSprite;
        glowImg.color = RoatanVisualAssets.NotificationCoral;
        glowImg.raycastTarget = false;

        // Crisp dark slate disc for high contrast against both inactive slate and active lagoon tabs
        GameObject discObj = new GameObject("BackingDisc");
        discObj.transform.SetParent(root.transform, false);
        RectTransform discRect = discObj.AddComponent<RectTransform>();
        discRect.anchoredPosition = Vector2.zero;
        discRect.sizeDelta = new Vector2(36f, 36f);
        Image discImg = discObj.AddComponent<Image>();
        discImg.sprite = RoatanVisualAssets.CircleSprite;
        discImg.color = new Color(0.06f, 0.12f, 0.18f, 0.98f);
        discImg.raycastTarget = false;

        // Colored gold/amber bell icon (#FFB800)
        GameObject bellObj = new GameObject("BellIcon");
        bellObj.transform.SetParent(root.transform, false);
        RectTransform bellRect = bellObj.AddComponent<RectTransform>();
        bellRect.anchoredPosition = Vector2.zero;
        bellRect.sizeDelta = new Vector2(28f, 28f);
        bellIconImg = bellObj.AddComponent<Image>();
        bellIconImg.sprite = RoatanVisualAssets.NotificationBellSprite;
        bellIconImg.color = RoatanVisualAssets.NotificationGold;
        bellIconImg.raycastTarget = false;

        return root;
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

        // Dark outer outline for clean separation on active/inactive buttons
        Image outlineImg = root.AddComponent<Image>();
        outlineImg.sprite = RoatanVisualAssets.CircleSprite;
        outlineImg.color = new Color(0.05f, 0.11f, 0.16f, 0.96f);
        outlineImg.raycastTarget = false;

        // Inner vivid coral-red (#FF5252) or gold (#FFB800) circle
        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(root.transform, false);
        RectTransform fillRect = fillObj.AddComponent<RectTransform>();
        fillRect.anchoredPosition = Vector2.zero;
        fillRect.sizeDelta = new Vector2(diameter - 4f, diameter - 4f);
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.sprite = RoatanVisualAssets.CircleSprite;
        fillImg.color = badgeColor;
        fillImg.raycastTarget = false;

        // Crisp procedural vector exclamation icon (!)
        bool isBrightBg = badgeColor.g > 0.6f;
        CreateIcon(fillObj.transform, "BangIcon", RoatanVisualAssets.IconExclamationSprite, isBrightBg ? new Color(0.07f, 0.10f, 0.14f, 1f) : Color.white, Vector2.zero, new Vector2(diameter * 0.64f, diameter * 0.64f));

        return root;
    }

    private TMP_InputField CreateInputField(Transform parent, string name, string placeholder, string initialValue, Vector2 pos, Vector2 size, bool isPassword = false)
    {
        GameObject obj = CreateCard(parent, name, new Color(0.04f, 0.11f, 0.16f, 1f), pos, size);

        GameObject textArea = new GameObject("TextArea");
        textArea.transform.SetParent(obj.transform, false);
        RectTransform taRect = textArea.AddComponent<RectTransform>();
        taRect.anchorMin = Vector2.zero;
        taRect.anchorMax = Vector2.one;
        taRect.offsetMin = new Vector2(22f, 8f);
        taRect.offsetMax = new Vector2(-22f, -8f);
        textArea.AddComponent<RectMask2D>();

        TMP_Text ph = CreateText(textArea.transform, "Placeholder", placeholder, 26, FontStyles.Italic, new Color(0.55f, 0.68f, 0.74f, 0.85f), Vector2.zero, Vector2.zero);
        RectTransform phRect = ph.GetComponent<RectTransform>();
        phRect.anchorMin = Vector2.zero;
        phRect.anchorMax = Vector2.one;
        phRect.offsetMin = Vector2.zero;
        phRect.offsetMax = Vector2.zero;
        ph.alignment = TextAlignmentOptions.MidlineLeft;

        TMP_Text txt = CreateText(textArea.transform, "Text", "", 27, FontStyles.Normal, Color.white, Vector2.zero, Vector2.zero);
        RectTransform tRect = txt.GetComponent<RectTransform>();
        tRect.anchorMin = Vector2.zero;
        tRect.anchorMax = Vector2.one;
        tRect.offsetMin = Vector2.zero;
        tRect.offsetMax = Vector2.zero;
        txt.alignment = TextAlignmentOptions.MidlineLeft;

        TMP_InputField input = obj.AddComponent<TMP_InputField>();
        input.textViewport = taRect;
        input.textComponent = txt;
        input.placeholder = ph;
        input.contentType = isPassword ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
        input.text = initialValue;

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
        if (uiFont != null) tmp.font = uiFont;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableWordWrapping = true;
        return tmp;
    }
}
