using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;

namespace Domain.Game;

public class Game
{
    private const int NumberOfRows = 60;
    private const int NumberOfCols = 60;

    private const double PercentageOfLevelBettedRanked = 0.01;
    private const int FlatBet = 10;

    public const double ChoosePoserTimeoutSeconds = 25.0;
    public const double AutoPassTimeoutSeconds = 5.0;
    public const double TurnActionTimeoutSeconds = 10.0;
    public const int BotTakeoverStrikeLimit = 3;
    public const double BotTakeoverDelaySeconds = 1.2;
    public const double DisconnectGraceWindowSeconds = 60.0;
    public const double OpeningPresentationDelaySeconds = 3.5;
    public const int OpeningPresentationDelayMs = 3500;
    public const double NextRoundAutoAdvanceSeconds = 8.0;

    public int Id { get; }
    public int LobbyId { get; set; }
    public string MatchTitle { get; set; } = "Roatan Match";
    public List<GamePlayer> Players { get; }
    public GamePlayer PlayerPlaying => Players[currentPlayerIndex];
    public Timer StartTimer { get; set; } = new();
    public Timer GeneralTimer { get; set; } = new();
    public Timer PlayerTurnTimer { get; set; } = new();
    public DominoStack Stack { get; }
    public GameMove LastGameMove => placer.MoveHistory.LastMove();
    public MoveRecorder MoveHistory => placer.MoveHistory;
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public GameMode Mode { get; set; }
    public TableStyle TableStyle { get; }
    public RoatanTableStyle RoatanTableStyle { get; }
    public MatchFormat MatchFormat { get; }
    public bool OneOnePlayoff { get; }
    public int TurnTimerSeconds { get; }
    public int AutoSkipSeconds { get; }
    public BotSpeedMode BotSpeedMode { get; }
    public double ActiveBotTurnDelaySeconds { get; private set; }
    public double BotTurnDelayRemainingSeconds { get; set; }
    public TurnDirection TurnDirection { get; set; }
    public bool IsTeam2v2 { get; }
    public bool IsLegacyDrawAdvance { get; }
    public int TargetHandWins => MatchFormat == MatchFormat.TWO_BEST ? 2 : 6;

    public MatchPhase Phase { get; private set; } = MatchPhase.PLAYING;
    public int HandNumber { get; private set; }
    public int ConsecutivePasses { get; private set; }
    public bool IsBreakResetPending { get; private set; } = true;
    public long? CurrentHandPoserId { get; private set; }
    public long? LastHandPoserId { get; private set; }
    public bool LastHandWasDraw { get; private set; }
    public long? LastHandWinnerId { get; private set; }
    public HandResolution? LastHandResolution { get; private set; }

    public Dictionary<int, int> TeamScores { get; } = [];
    public Dictionary<long, int> PlayerScores { get; } = [];
    public bool IsMatchOver { get; private set; }
    public GamePlayer? MatchWinner { get; private set; }
    public int MatchWinningTeamId { get; private set; } = -1;
    public List<long> CutThroatedPlayerIds { get; } = [];

    // "Call Your Padna" (CHOOSE_POSER) state
    public long? PoserChooserId { get; private set; }
    public long? PartnerCandidateId { get; private set; }
    public long? ConfirmedPoserId { get; private set; }
    public double ChoosePoserRemainingSeconds { get; private set; }
    public bool CanPoserPlayAnyTile { get; private set; }
    public bool HasDealtForChoosePoser { get; private set; }
    public bool PartnerHandsHiddenDuringChoosePoser => Phase == MatchPhase.CHOOSE_POSER;

    public int TotalBet { get; set; }
    public int ChatId { get; set; }
    public bool HasDealtOpeningHand { get; set; }
    public bool IsOnlineMatch { get; set; } = true;
    public bool IsTeamChallenge { get; set; }
    public long? TeamChallengeId { get; set; }
    public long? TeamAId { get; set; }
    public string? TeamAName { get; set; }
    public string? TeamATag { get; set; }
    public long? TeamBId { get; set; }
    public string? TeamBName { get; set; }
    public string? TeamBTag { get; set; }
    public DateTime CurrentTurnStartedUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? RoundStartTimestampUtc { get; private set; }
    public double OpeningPresentationRemainingSeconds { get; private set; }
    public bool IsInOpeningPresentationWindow => !IsLegacyDrawAdvance && OpeningPresentationRemainingSeconds > 0.0;
    public double NextRoundAutoAdvanceRemainingSeconds { get; private set; }
    public bool IsAwaitingNextRound =>
        !IsLegacyDrawAdvance &&
        !IsMatchOver &&
        (Phase == MatchPhase.HAND_OVER || (Phase == MatchPhase.CHOOSE_POSER && !HasDealtForChoosePoser)) &&
        (LastHandResolution is null || (!LastHandResolution.MatchOver && !LastHandResolution.BreakTriggered));
    public bool IsMatchCompletedForEndGame =>
        IsLegacyDrawAdvance ||
        IsMatchOver ||
        LastHandResolution is null ||
        LastHandResolution.MatchOver ||
        LastHandResolution.BreakTriggered;
    public bool EloAppliedForCurrentMatch { get; set; }
    public bool TeamChallengeAbandonmentApplied { get; set; }
    public HashSet<long> PenalizedAbandonerIds { get; } = [];
    public HashSet<long> ForfeitWinCreditedPlayerIds { get; } = [];
    public MatchEloBreakdownDto? LastMatchEloBreakdown { get; set; }
    public double? SingleHumanGraceRemainingSeconds { get; private set; }
    public Dictionary<int, double> PairAbandonmentGraceRemainingSeconds { get; } = [];
    public MatchForfeitResult? ForfeitOutcome { get; private set; }

    private long stateVersion;
    public long StateVersion => Interlocked.Read(ref stateVersion);
    public long BumpStateVersion() => Interlocked.Increment(ref stateVersion);
    public (int Left, int Right)? GetOpenEnds() => placer.GetOpenEnds();
    public BotTableMemory BotMemory { get; } = new();

    private readonly HashSet<long> spectatorUserIds = [];

    public int SpectatorCount
    {
        get
        {
            lock (spectatorUserIds)
            {
                return spectatorUserIds.Count;
            }
        }
    }

    public bool AddSpectator(long userId)
    {
        if (userId <= 0) return false;
        if (Players.Any(p => p.Id == userId && !p.IsPermanentlyBot)) return false;
        lock (spectatorUserIds)
        {
            return spectatorUserIds.Add(userId);
        }
    }

    public bool RemoveSpectator(long userId)
    {
        lock (spectatorUserIds)
        {
            return spectatorUserIds.Remove(userId);
        }
    }

    public bool HasSpectator(long userId)
    {
        lock (spectatorUserIds)
        {
            return spectatorUserIds.Contains(userId);
        }
    }

    public List<long> GetSpectatorUserIds()
    {
        lock (spectatorUserIds)
        {
            return spectatorUserIds.ToList();
        }
    }

    private GameGridDto gridDto = new(NumberOfRows, NumberOfCols);
    private DominoPlacer placer;
    private readonly Random botTimingRng;
    private int currentPlayerIndex;
    private bool currentHandScored;
    private bool lastDominoOutWasKey;
    private long? lastSetupPlayerId;
    private (int End1, int End2)? lastOpenEndsAfterMove;
    public List<GamePlayer> Classement { get; } = [];

    /// <summary>
    /// Backward-compatible constructor for existing production lobbies and tests.
    /// Defaults to DRAW table style, CUT_THROAT match format, and counter-clockwise turns.
    /// </summary>
    public Game(int id, List<GamePlayer> players, GameMode mode, int? seed = null)
        : this(id, players, mode, TableStyle.DRAW, MatchFormat.CUT_THROAT, seed, isTeam2v2: false, turnDirection: TurnDirection.CounterClockwise, isLegacyDrawAdvance: true, oneOnePlayoff: false)
    {
    }

    public Game(
        int id,
        List<GamePlayer> players,
        GameMode mode,
        TableStyle tableStyle,
        MatchFormat matchFormat = MatchFormat.CUT_THROAT,
        int? seed = null,
        bool isTeam2v2 = false,
        TurnDirection turnDirection = TurnDirection.CounterClockwise,
        bool isLegacyDrawAdvance = false,
        bool oneOnePlayoff = false,
        int? turnTimerSeconds = null,
        int? autoSkipSeconds = null,
        BotSpeedMode? botSpeedMode = null,
        RoatanTableStyle roatanTableStyle = RoatanTableStyle.Horizontal)
    {
        Stack = new DominoStack(seed);
        botTimingRng = seed.HasValue ? new Random(seed.Value ^ 0x5A3C19) : new Random();
        Id = id;
        Players = players;
        RoatanTableStyle = Enum.IsDefined(typeof(RoatanTableStyle), roatanTableStyle)
            ? roatanTableStyle
            : RoatanTableStyle.Horizontal;
        placer = new DominoPlacer(gridDto, RoatanTableStyle);
        Mode = mode;
        TableStyle = tableStyle;
        MatchFormat = matchFormat;
        OneOnePlayoff = oneOnePlayoff;
        TurnTimerSeconds = MatchTimingConfig.NormalizeOnlineTurnTimer(turnTimerSeconds, (int)TurnActionTimeoutSeconds);
        AutoSkipSeconds = MatchTimingConfig.NormalizeAutoSkipSeconds(autoSkipSeconds, (int)AutoPassTimeoutSeconds);
        BotSpeedMode = MatchTimingConfig.NormalizeBotSpeed(botSpeedMode, MatchTimingConfig.DefaultOnlineBotSpeedMode);
        TurnDirection = turnDirection;
        IsLegacyDrawAdvance = isLegacyDrawAdvance;

        IsTeam2v2 = matchFormat switch
        {
            MatchFormat.SIX_LOV => players.Count == 4,
            MatchFormat.CUT_THROAT => false,
            MatchFormat.TWO_BEST => players.Count == 4 || (isTeam2v2 && players.Count == 4),
            _ => isTeam2v2 && players.Count == 4
        };

        AssignDefaultTeamsAndScores();
    }

    private void AssignDefaultTeamsAndScores()
    {
        TeamScores.Clear();
        PlayerScores.Clear();

        if (IsTeam2v2)
        {
            TeamScores[0] = 0;
            TeamScores[1] = 0;
        }

        for (int i = 0; i < Players.Count; i++)
        {
            if (Players[i].Id > 0 && !Players[i].IsPermanentlyBot)
            {
                Players[i].IsHumanSeat = true;
            }
            Players[i].TeamId = IsTeam2v2 ? (i % 2) : i;
            Players[i].MatchScore = 0;
            if (string.IsNullOrEmpty(Players[i].ReconnectToken))
            {
                Players[i].ReconnectToken = Guid.NewGuid().ToString("N");
            }
            PlayerScores[Players[i].Id] = 0;
        }
    }

    public GamePlayer? GetPartner(GamePlayer player)
    {
        if (!IsTeam2v2 || Players.Count != 4) return null;
        int idx = Players.IndexOf(player);
        if (idx < 0) return null;
        return Players[(idx + 2) % 4];
    }

    public static int GetTilesPerPlayer(int playerCount, TableStyle tableStyle)
    {
        return (playerCount, tableStyle) switch
        {
            (2, TableStyle.BLOCK) => 7,
            (2, TableStyle.DRAW) => 7,
            (3, TableStyle.BLOCK) => 9,
            (3, TableStyle.DRAW) => 7,
            (4, TableStyle.BLOCK) => 7,
            (4, TableStyle.DRAW) => 6,
            _ => 7
        };
    }

    public static List<PostHandAction> GetPostHandActions(bool breakTriggered, bool matchOver)
    {
        if (breakTriggered || matchOver)
        {
            return [PostHandAction.Rematch, PostHandAction.NewMatch, PostHandAction.Leave];
        }

        return [PostHandAction.NextRound, PostHandAction.Leave];
    }

    public void TriggerBreakReset()
    {
        IsBreakResetPending = true;
        ConfirmedPoserId = null;
        PoserChooserId = null;
        PartnerCandidateId = null;
        ChoosePoserRemainingSeconds = 0.0;
        HasDealtForChoosePoser = false;
        CanPoserPlayAnyTile = false;
    }

    /// <summary>
    /// Resets all match scores to 0 and immediately starts a new [6|6] opening hand with the same players.
    /// Used by the post-Break (Game Bruk) "Rematch" action.
    /// </summary>
    public void StartRematchAfterBreak(int? seed = null)
    {
        if (IsTeam2v2)
        {
            TeamScores[0] = 0;
            TeamScores[1] = 0;
        }

        foreach (GamePlayer player in Players)
        {
            player.MatchScore = 0;
            player.ResetMatchTelemetry();
            PlayerScores[player.Id] = 0;
        }

        IsMatchOver = false;
        MatchWinner = null;
        MatchWinningTeamId = -1;
        EloAppliedForCurrentMatch = false;
        LastMatchEloBreakdown = null;
        ForfeitOutcome = null;
        SingleHumanGraceRemainingSeconds = null;
        PairAbandonmentGraceRemainingSeconds.Clear();
        ForfeitWinCreditedPlayerIds.Clear();
        CutThroatedPlayerIds.Clear();
        LastHandWasDraw = false;
        LastHandWinnerId = null;
        LastHandPoserId = null;
        CurrentHandPoserId = null;
        TriggerBreakReset();

        gridDto = new GameGridDto(NumberOfRows, NumberOfCols);
        placer = new DominoPlacer(gridDto, RoatanTableStyle);
        Stack.Reset(seed);
        DistributeDominoes();
        PlaceFirstDomino();
    }

    /// <summary>
    /// Resets the board and deck to deal a new hand inside the same match while keeping match scores.
    /// When <paramref name="preserveChoosePoser"/> is true and the game is awaiting Call Your Padna,
    /// deals the new round's tiles first while keeping <see cref="MatchPhase.CHOOSE_POSER"/> active
    /// and starting the 25-second pose-choice timer before any tile can be placed.
    /// </summary>
    public void PrepareNextHand(int? seed = null, bool preserveChoosePoser = false)
    {
        bool keepChoosePoser = preserveChoosePoser &&
                               Phase == MatchPhase.CHOOSE_POSER &&
                               PoserChooserId.HasValue &&
                               PartnerCandidateId.HasValue;

        if (!keepChoosePoser && Phase == MatchPhase.CHOOSE_POSER && PoserChooserId.HasValue)
        {
            // Default to Pose Myself if starting next hand while CHOOSE_POSER wasn't explicitly answered
            ConfirmPoserChoice(PoserChooserId.Value, PoserChoice.POSE_MYSELF);
        }

        NextRoundAutoAdvanceRemainingSeconds = 0.0;
        gridDto = new GameGridDto(NumberOfRows, NumberOfCols);
        placer = new DominoPlacer(gridDto, RoatanTableStyle);
        Stack.Reset(seed);
        DistributeDominoes(preserveChoosePoser: keepChoosePoser);
    }

    public void DistributeDominoes(bool preserveChoosePoser = false)
    {
        StartTime = DateTime.Now;
        HandNumber++;
        ConsecutivePasses = 0;
        currentHandScored = false;
        lastDominoOutWasKey = false;
        LastHandResolution = null;
        NextRoundAutoAdvanceRemainingSeconds = 0.0;
        BotMemory.ResetForRound();

        // 3-player BLOCK removes [0|0] -> 27 tiles total (9 dealt to each player, 0 boneyard)
        if (Players.Count == 3 && TableStyle == TableStyle.BLOCK)
        {
            Stack.Remove(0, 0);
        }

        int tilesPerPlayer = GetTilesPerPlayer(Players.Count, TableStyle);

        foreach (GamePlayer player in Players)
        {
            player.Hand.Clear();
            for (int i = 0; i < tilesPerPlayer; i++)
            {
                Domino? domino = Stack.Draw();
                if (domino is null) break;
                player.Hand.Add(domino);
            }
        }

        // 2-player BLOCK: remaining 14 tiles are placed face-down in a locked/inactive pile (no drawing allowed)
        if (TableStyle == TableStyle.BLOCK && Stack.TotalRemainingTiles() > 0)
        {
            Stack.LockRemainingPile();
        }

        if (preserveChoosePoser && PoserChooserId.HasValue)
        {
            Phase = MatchPhase.CHOOSE_POSER;
            HasDealtForChoosePoser = true;
            CanPoserPlayAnyTile = true;
            ConfirmedPoserId = null;
            ChoosePoserRemainingSeconds = ChoosePoserTimeoutSeconds;
            int chooserIdx = Players.FindIndex(p => p.Id == PoserChooserId.Value);
            if (chooserIdx >= 0)
            {
                currentPlayerIndex = chooserIdx;
            }
            CurrentTurnStartedUtc = DateTime.UtcNow;
            BeginOpeningPresentationWindow();
            BumpStateVersion();
            return;
        }

        HasDealtForChoosePoser = false;
        Phase = MatchPhase.AWAITING_POSE;

        // Immediately align CurrentPlayer / PlayerTurn to the resolved opening poser ([6|6] / highest double / highest tile)
        // so whether a human or bot opens, PlayerPlaying and turn timers target the exact poser right after dealing.
        SyncOpeningPoserToCurrentPlayer();
        BeginOpeningPresentationWindow();
        BumpStateVersion();
    }

    public void BeginOpeningPresentationWindow(double? delaySeconds = null)
    {
        if (IsLegacyDrawAdvance)
        {
            RoundStartTimestampUtc = null;
            OpeningPresentationRemainingSeconds = 0.0;
            return;
        }

        double duration = Math.Max(0.0, delaySeconds ?? OpeningPresentationDelaySeconds);
        RoundStartTimestampUtc = DateTime.UtcNow;
        OpeningPresentationRemainingSeconds = duration;
    }

    public bool TickOpeningPresentationWindow(double deltaSeconds)
    {
        if (!IsInOpeningPresentationWindow)
        {
            return false;
        }

        double step = Math.Max(0.0, deltaSeconds);
        OpeningPresentationRemainingSeconds = Math.Max(0.0, OpeningPresentationRemainingSeconds - step);
        if (OpeningPresentationRemainingSeconds <= 0.0)
        {
            CurrentTurnStartedUtc = DateTime.UtcNow;
            return true;
        }

        return false;
    }

    public void ClearOpeningPresentationWindow()
    {
        OpeningPresentationRemainingSeconds = 0.0;
    }

    public void BeginNextRoundAutoAdvance(double? delaySeconds = null)
    {
        if (!IsAwaitingNextRound)
        {
            NextRoundAutoAdvanceRemainingSeconds = 0.0;
            return;
        }

        NextRoundAutoAdvanceRemainingSeconds = Math.Max(0.0, delaySeconds ?? NextRoundAutoAdvanceSeconds);
    }

    public bool TickNextRoundAutoAdvance(double deltaSeconds)
    {
        if (!IsAwaitingNextRound || NextRoundAutoAdvanceRemainingSeconds <= 0.0)
        {
            return false;
        }

        NextRoundAutoAdvanceRemainingSeconds = Math.Max(0.0, NextRoundAutoAdvanceRemainingSeconds - Math.Max(0.0, deltaSeconds));
        return NextRoundAutoAdvanceRemainingSeconds <= 0.0;
    }

    public int GetDealPresentationRemainingMs(DateTime? utcNow = null)
    {
        if (!IsInOpeningPresentationWindow)
        {
            return 0;
        }

        double remainingSeconds = OpeningPresentationRemainingSeconds;
        if (RoundStartTimestampUtc.HasValue)
        {
            DateTime now = utcNow ?? DateTime.UtcNow;
            double wallClockRemaining = Math.Max(0.0, OpeningPresentationDelaySeconds - Math.Max(0.0, (now - RoundStartTimestampUtc.Value).TotalSeconds));
            remainingSeconds = Math.Min(remainingSeconds, wallClockRemaining);
        }

        return Math.Max(0, (int)Math.Round(remainingSeconds * 1000.0, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Resolves the opening poser for the current hand and aligns <see cref="PlayerPlaying"/> and
    /// <see cref="CurrentHandPoserId"/> to that player while the hand is awaiting the opening pose.
    /// </summary>
    public GamePlayer? SyncOpeningPoserToCurrentPlayer()
    {
        if (Players.Count == 0 || !Players.Any(p => p.Hand.Count > 0))
        {
            return null;
        }

        (GamePlayer poser, _) = ResolveOpeningPoser();
        int poserIdx = Players.FindIndex(p => p.Id == poser.Id);
        if (poserIdx >= 0)
        {
            currentPlayerIndex = poserIdx;
            CurrentHandPoserId = poser.Id;
            CurrentTurnStartedUtc = DateTime.UtcNow;
        }
        return poser;
    }

    public (GamePlayer Poser, Domino OpeningDomino) ResolveOpeningPoser()
    {
        if (!IsBreakResetPending && ConfirmedPoserId.HasValue)
        {
            GamePlayer? confirmed = Players.FirstOrDefault(p => p.Id == ConfirmedPoserId.Value);
            if (confirmed is not null && confirmed.Hand.Count > 0)
            {
                return (confirmed, FindBestOpeningTileInHand(confirmed));
            }
        }

        if (!IsBreakResetPending && LastHandWasDraw && LastHandPoserId.HasValue)
        {
            GamePlayer? samePoser = Players.FirstOrDefault(p => p.Id == LastHandPoserId.Value);
            if (samePoser is not null && samePoser.Hand.Count > 0)
            {
                return (samePoser, FindBestOpeningTileInHand(samePoser));
            }
        }

        if (!IsBreakResetPending && !LastHandWasDraw && LastHandWinnerId.HasValue)
        {
            GamePlayer? priorWinner = Players.FirstOrDefault(p => p.Id == LastHandWinnerId.Value);
            if (priorWinner is not null && priorWinner.Hand.Count > 0)
            {
                return (priorWinner, FindBestOpeningTileInHand(priorWinner));
            }
        }

        // Hand 1 or Break reset: [6|6] holder -> highest double [5|5]..[0|0] -> highest pip sum (tie-breaker: highest single end)
        (GamePlayer? playerWithDouble, Domino? highestDouble) = FindPlayerWithHighestDouble();
        if (playerWithDouble is not null && highestDouble is not null)
        {
            return (playerWithDouble, highestDouble);
        }

        (GamePlayer? playerWithHighTile, Domino? highestTile) = FindPlayerWithHighestPipTile();
        if (playerWithHighTile is not null && highestTile is not null)
        {
            return (playerWithHighTile, highestTile);
        }

        throw new InvalidOperationException("Cannot resolve opening poser when all hands are empty.");
    }

    public void PlaceFirstDomino()
    {
        (GamePlayer poser, Domino openingDomino) = ResolveOpeningPoser();
        ApplyOpeningDomino(poser, openingDomino);
    }

    /// <summary>
    /// Allows the confirmed Poser to pose a chosen domino from their hand.
    /// On Hand 1 / post-Break, only the required [6|6] (or fallback) tile is permitted.
    /// On subsequent free-pose hands (including after CHOOSE_POSER), any tile in the Poser's hand is permitted.
    /// </summary>
    public bool PlaceOpeningDomino(long playerId, Domino chosenDomino, bool isSlam = false)
    {
        if (Phase != MatchPhase.AWAITING_POSE || MoveHistory.MoveHistory.Count > 0)
        {
            return false;
        }

        (GamePlayer poser, Domino requiredOrSuggested) = ResolveOpeningPoser();
        if (poser.Id != playerId)
        {
            return false;
        }

        Domino? inHand = poser.Hand.FirstOrDefault(d =>
            (d.Side1 == chosenDomino.Side1 && d.Side2 == chosenDomino.Side2) ||
            (d.Side1 == chosenDomino.Side2 && d.Side2 == chosenDomino.Side1));
        if (inHand is null)
        {
            return false;
        }

        bool mustPlayRequiredTile = IsBreakResetPending || HandNumber <= 1 && !CanPoserPlayAnyTile;
        if (mustPlayRequiredTile)
        {
            bool matchesRequired =
                (inHand.Side1 == requiredOrSuggested.Side1 && inHand.Side2 == requiredOrSuggested.Side2) ||
                (inHand.Side1 == requiredOrSuggested.Side2 && inHand.Side2 == requiredOrSuggested.Side1);
            if (!matchesRequired)
            {
                return false;
            }
        }

        ApplyOpeningDomino(poser, inHand, isSlam: isSlam);
        ClearOpeningPresentationWindow();
        poser.RecordManualAction();
        return true;
    }

    private void ApplyOpeningDomino(GamePlayer poser, Domino openingDomino, bool isSlam = false)
    {
        bool isDouble = openingDomino.Side1 == openingDomino.Side2;
        Orientation orientation = RoatanTableStyle == RoatanTableStyle.Vertical
            ? (isDouble ? Orientation.PerpendicularHorizontalFromBottom : Orientation.VerticalUp)
            : (isDouble ? Orientation.PerpendicularVerticalFromLeft : Orientation.HorizontalLeft);

        GameMove move = new(openingDomino, NumberOfRows / 2, NumberOfCols / 2, orientation, poser.Id, isSlam: isSlam);
        placer.PlaceFirstDomino(poser, move);

        currentPlayerIndex = Players.FindIndex(p => p.Id == poser.Id);
        CurrentHandPoserId = poser.Id;
        LastHandPoserId = poser.Id;
        IsBreakResetPending = false;
        CanPoserPlayAnyTile = false;
        HasDealtForChoosePoser = false;
        ConfirmedPoserId = null;
        PoserChooserId = null;
        PartnerCandidateId = null;
        ConsecutivePasses = 0;
        Phase = MatchPhase.PLAYING;
        CurrentTurnStartedUtc = DateTime.UtcNow;
        lastSetupPlayerId = poser.Id;
        lastOpenEndsAfterMove = placer.GetOpenEnds();
        BotMemory.RecordOpeningPose(poser.Id, openingDomino);
        BumpStateVersion();
    }

    public long? ConfirmPoserChoice(long chooserId, PoserChoice choice)
    {
        if (Phase != MatchPhase.CHOOSE_POSER || !PoserChooserId.HasValue || chooserId != PoserChooserId.Value)
        {
            return null;
        }

        ConfirmedPoserId = choice == PoserChoice.PASS_TO_PADNA && PartnerCandidateId.HasValue
            ? PartnerCandidateId.Value
            : PoserChooserId.Value;

        CanPoserPlayAnyTile = true;
        HasDealtForChoosePoser = false;
        ChoosePoserRemainingSeconds = 0;
        Phase = MatchPhase.AWAITING_POSE;
        if (Players.Any(p => p.Hand.Count > 0))
        {
            SyncOpeningPoserToCurrentPlayer();
            BumpStateVersion();
        }
        return ConfirmedPoserId;
    }

    /// <summary>
    /// Advances the 25-second CHOOSE_POSER countdown. Defaults to POSE_MYSELF upon expiration.
    /// Returns true when the timer expires and auto-confirms the chooser.
    /// </summary>
    public bool TickChoosePoserTimer(double deltaSeconds)
    {
        if (Phase != MatchPhase.CHOOSE_POSER)
        {
            return false;
        }

        ChoosePoserRemainingSeconds = Math.Max(0.0, ChoosePoserRemainingSeconds - Math.Max(0.0, deltaSeconds));
        if (ChoosePoserRemainingSeconds <= 0.0 && PoserChooserId.HasValue)
        {
            ConfirmPoserChoice(PoserChooserId.Value, PoserChoice.POSE_MYSELF);
            return true;
        }

        return false;
    }

    public bool PlaceDomino(GameMove move, bool isAutomated = false)
    {
        if (move.PlayerId == PlayerPlaying.Id)
        {
            (int End1, int End2)? openEndsBefore = placer.GetOpenEnds();
            List<GameMove> legalMovesBefore = placer.GetPlayerPossibleMoves(PlayerPlaying);
            bool isOptimalMove = EvaluateMoveOptimality(move, legalMovesBefore);

            GameMove placedMove = new(move.Domino, move.Row, move.Col, move.Orientation, move.PlayerId, isSlam: move.IsSlam);
            bool placed = placer.PlaceDomino(PlayerPlaying, placedMove);
            if (placed)
            {
                move.InnerPip = placedMove.InnerPip;
                move.OuterPip = placedMove.OuterPip;
                move.BranchSide = placedMove.BranchSide;
                ConsecutivePasses = 0;
                lastDominoOutWasKey = PlayerPlaying.Hand.Count == 0 && IsNaturalKeyWin(move.Domino, openEndsBefore);

                // Track per-match accuracy & turn speed telemetry
                PlayerPlaying.MatchMovesCount++;
                if (isOptimalMove)
                {
                    PlayerPlaying.MatchOptimalMovesCount++;
                }

                double maxTrackedTurn = Math.Max(1.0, TurnTimerSeconds);
                double elapsedSeconds = isAutomated
                    ? maxTrackedTurn
                    : Math.Clamp((DateTime.UtcNow - CurrentTurnStartedUtc).TotalSeconds, 0.2, maxTrackedTurn);
                PlayerPlaying.MatchTotalTurnSeconds += elapsedSeconds;
                PlayerPlaying.MatchTimedTurns++;

                // Track Six-Lov / 2v2 partner setup plays (Win Assists)
                if (IsTeam2v2 && lastSetupPlayerId.HasValue && lastSetupPlayerId.Value != PlayerPlaying.Id)
                {
                    GamePlayer? partner = GetPartner(PlayerPlaying);
                    if (partner is not null && partner.Id == lastSetupPlayerId.Value && lastOpenEndsAfterMove.HasValue)
                    {
                        bool usedPartnerSetupSuit =
                            move.Domino.Side1 == lastOpenEndsAfterMove.Value.End1 ||
                            move.Domino.Side2 == lastOpenEndsAfterMove.Value.End1 ||
                            move.Domino.Side1 == lastOpenEndsAfterMove.Value.End2 ||
                            move.Domino.Side2 == lastOpenEndsAfterMove.Value.End2;
                        if (usedPartnerSetupSuit && (PlayerPlaying.Hand.Count == 0 || lastDominoOutWasKey))
                        {
                            partner.MatchWinAssists++;
                        }
                    }
                }

                lastSetupPlayerId = PlayerPlaying.Id;
                lastOpenEndsAfterMove = placer.GetOpenEnds();
                BotMemory.RecordPlay(PlayerPlaying.Id, placedMove, hadAlternativeMoves: legalMovesBefore.Count > 1);

                if (!isAutomated)
                {
                    ClearOpeningPresentationWindow();
                    PlayerPlaying.RecordManualAction();
                }
                BumpStateVersion();
            }
            return placed;
        }
        return false;
    }

    private static bool EvaluateMoveOptimality(GameMove chosenMove, List<GameMove> legalMoves)
    {
        if (legalMoves.Count <= 1) return true;
        if (chosenMove.Domino.IsDouble()) return true;

        int maxPipSum = legalMoves.Max(m => m.Domino.SumOfSides());
        bool hadPlayableDouble = legalMoves.Any(m => m.Domino.IsDouble());
        if (hadPlayableDouble && chosenMove.Domino.SumOfSides() < maxPipSum - 2)
        {
            return false;
        }

        return chosenMove.Domino.SumOfSides() >= maxPipSum - 2;
    }

    /// <summary>
    /// Evaluates the Roatan "Key / Capicu" (+2 wins) rule on Domino Out:
    /// 1. Non-double tile [A|B] (A != B).
    /// 2. Both open playable ends before placement matched {A, B}.
    /// 3. Zero remaining tiles containing suit A or suit B exist off-board (hands, boneyard, or locked pile).
    /// </summary>
    private bool IsNaturalKeyWin(Domino winningTile, (int End1, int End2)? openEndsBefore)
    {
        if (!openEndsBefore.HasValue) return false;
        int a = winningTile.Side1;
        int b = winningTile.Side2;
        if (a == b) return false; // Doubles never count as Key/Capicu

        (int e1, int e2) = openEndsBefore.Value;
        bool matchesBothEnds = (e1 == a && e2 == b) || (e1 == b && e2 == a);
        if (!matchesBothEnds) return false;

        // Verify both suits A and B are completely exhausted from all remaining hands, boneyard, and locked pile
        foreach (GamePlayer p in Players)
        {
            if (p.Hand.Any(d => d.Side1 == a || d.Side2 == a || d.Side1 == b || d.Side2 == b))
            {
                return false;
            }
        }

        if (Stack.HasAnyRemainingTileWithSuit(a) || Stack.HasAnyRemainingTileWithSuit(b))
        {
            return false;
        }

        return true;
    }

    public bool CanDraw(long idUser)
    {
        if (Phase == MatchPhase.CHOOSE_POSER) return false;
        if (Phase == MatchPhase.AWAITING_POSE && MoveHistory.MoveHistory.Count == 0) return false;
        if (TableStyle != TableStyle.DRAW) return false;
        if (idUser != PlayerPlaying.Id) return false;
        if (Stack.IsEmpty()) return false;
        return placer.GetPlayerPossibleMoves(PlayerPlaying).Count == 0;
    }

    public bool CanPass(long idUser)
    {
        if (Phase == MatchPhase.CHOOSE_POSER) return false;
        if (Phase == MatchPhase.AWAITING_POSE && MoveHistory.MoveHistory.Count == 0) return false;
        if (idUser != PlayerPlaying.Id) return false;
        if (placer.GetPlayerPossibleMoves(PlayerPlaying).Count > 0) return false;

        if (TableStyle == TableStyle.DRAW && !Stack.IsEmpty())
        {
            return false;
        }

        return true;
    }

    public Domino? Draw(long idUser, bool isAutomated = false)
    {
        if (TableStyle == TableStyle.BLOCK || Stack.IsLocked)
        {
            return null;
        }

        if (idUser == PlayerPlaying.Id)
        {
            (int Left, int Right)? openEndsBeforeDraw = placer.GetOpenEnds();
            Domino? domino = Stack.Draw();
            if (domino is not null)
            {
                PlayerPlaying.AddDominoToHand(domino);
                BotMemory.RecordDraw(idUser, openEndsBeforeDraw);
                if (!isAutomated)
                {
                    ClearOpeningPresentationWindow();
                    PlayerPlaying.RecordManualAction();
                }
                BumpStateVersion();
                return domino;
            }
        }
        return null;
    }

    public bool PassTurn(long idUser, bool isAutomated = false)
    {
        if (!CanPass(idUser))
        {
            return false;
        }

        if (!isAutomated && PlayerPlaying.IsBotControlled)
        {
            PlayerPlaying.ReclaimManualControl();
        }

        BotMemory.RecordPass(idUser, placer.GetOpenEnds());
        PlayerPlaying.MatchForcedPasses++;
        ConsecutivePasses++;
        NextTurn();
        return true;
    }

    public bool IsCurrentPlayerAutoPassTurn()
    {
        return Players.Count > 0 && CanPass(PlayerPlaying.Id);
    }

    public double GetBotTurnDelaySeconds(int playableMoveCount, double? unitRandom01 = null)
    {
        double roll = unitRandom01.HasValue ? unitRandom01.Value : botTimingRng.NextDouble();
        return MatchTimingConfig.ComputeBotThinkDelaySeconds(BotSpeedMode, playableMoveCount, roll);
    }

    public double GetActiveTurnTimeoutSeconds()
    {
        return IsCurrentPlayerAutoPassTurn() ? AutoSkipSeconds : TurnTimerSeconds;
    }

    public int GetActiveTurnDurationSeconds()
    {
        if (Players.Count > 0 && PlayerPlaying.IsBotControlled)
        {
            int playableCount = Phase == MatchPhase.AWAITING_POSE && MoveHistory.MoveHistory.Count == 0
                ? 1
                : GetPlayerPossibleMoves(PlayerPlaying).Count;
            ActiveBotTurnDelaySeconds = GetBotTurnDelaySeconds(playableCount);
            BotTurnDelayRemainingSeconds = ActiveBotTurnDelaySeconds;
            return Math.Max(1, (int)Math.Round(ActiveBotTurnDelaySeconds, MidpointRounding.AwayFromZero));
        }

        ActiveBotTurnDelaySeconds = 0.0;
        BotTurnDelayRemainingSeconds = 0.0;
        return Math.Max(0, (int)GetActiveTurnTimeoutSeconds());
    }

    /// <summary>
    /// Executes the 5-second auto-pass when the active player has zero valid moves (and empty boneyard in DRAW).
    /// Explicitly does NOT increment ConsecutiveAutoPlays.
    /// </summary>
    public bool ExecuteAutoPassOnTimeout(long playerId)
    {
        if (Players.Count == 0 || playerId != PlayerPlaying.Id || !CanPass(playerId))
        {
            return false;
        }

        return PassTurn(playerId, isAutomated: true);
    }

    /// <summary>
    /// Executes the 10-second turn timeout auto-play: performs any required boneyard draws in DRAW mode,
    /// plays a valid tile, increments ConsecutiveAutoPlays (+1), and triggers 3-strike bot takeover at 3.
    /// If the player already had no valid moves and could not draw, performs auto-pass without any AFK strike.
    /// </summary>
    public (bool PlayedTile, bool Passed, List<Domino> DrawnDominoes, GameMove? PlacedMove, bool TriggeredBotTakeover) ExecuteTimeoutAutoPlay(long playerId)
    {
        List<Domino> drawn = [];
        if (Players.Count == 0 || playerId != PlayerPlaying.Id)
        {
            return (false, false, drawn, null, false);
        }

        GamePlayer actingPlayer = PlayerPlaying;

        // If awaiting opening pose (board empty), automatically place the resolved opening domino ([6|6] or highest)
        if (Phase == MatchPhase.AWAITING_POSE && MoveHistory.MoveHistory.Count == 0)
        {
            PlaceFirstDomino();
            GameMove openingMove = LastGameMove;
            NextTurn();
            bool tookOverOnPose = actingPlayer.RecordTimeoutAutoPlay(BotTakeoverStrikeLimit);
            return (true, false, drawn, openingMove, tookOverOnPose);
        }

        // No valid move and cannot draw -> 5s auto-pass, NEVER increments AFK strikes
        if (CanPass(playerId))
        {
            bool autoPassed = ExecuteAutoPassOnTimeout(playerId);
            return (false, autoPassed, drawn, null, false);
        }

        while (CanDraw(playerId))
        {
            Domino? tile = Draw(playerId, isAutomated: true);
            if (tile is null) break;
            drawn.Add(tile);
        }

        List<GameMove> possibleMoves = GetPlayerPossibleMoves(actingPlayer);
        if (possibleMoves.Count > 0)
        {
            GameMove chosen = ChooseOnlineBotMove(actingPlayer, possibleMoves);
            PlaceDomino(chosen, isAutomated: true);
            NextTurn();
            bool tookOver = actingPlayer.RecordTimeoutAutoPlay(BotTakeoverStrikeLimit);
            return (true, false, drawn, chosen, tookOver);
        }

        bool passed = PassTurn(playerId, isAutomated: true);
        bool takeoverAfterDraw = actingPlayer.RecordTimeoutAutoPlay(BotTakeoverStrikeLimit);
        return (false, passed, drawn, null, takeoverAfterDraw);
    }

    /// <summary>
    /// Executes a turn automatically for a seat currently under 3-strike bot takeover (IsBotControlled == true)
    /// or a permanent online bot seat, including automatically posing [6|6] / opening tile when in AWAITING_POSE.
    /// Keeps IsBotControlled == true until a human explicitly reclaims control.
    /// </summary>
    public (bool PlayedTile, bool Passed, List<Domino> DrawnDominoes, GameMove? PlacedMove) ExecuteBotTakeoverTurn(long playerId)
    {
        List<Domino> drawn = [];
        if (Players.Count == 0 || playerId != PlayerPlaying.Id || !PlayerPlaying.IsBotControlled)
        {
            return (false, false, drawn, null);
        }

        GamePlayer actingPlayer = PlayerPlaying;

        // Opening pose when a bot holds [6|6] (or highest double/tile to open)
        if (Phase == MatchPhase.AWAITING_POSE && MoveHistory.MoveHistory.Count == 0)
        {
            PlaceFirstDomino();
            GameMove openingMove = LastGameMove;
            NextTurn();
            return (true, false, drawn, openingMove);
        }

        while (CanDraw(playerId))
        {
            Domino? tile = Draw(playerId, isAutomated: true);
            if (tile is null) break;
            drawn.Add(tile);
        }

        List<GameMove> possibleMoves = GetPlayerPossibleMoves(actingPlayer);
        if (possibleMoves.Count > 0)
        {
            GameMove chosen = ChooseOnlineBotMove(actingPlayer, possibleMoves);
            PlaceDomino(chosen, isAutomated: true);
            NextTurn();
            return (true, false, drawn, chosen);
        }

        bool passed = PassTurn(playerId, isAutomated: true);
        return (false, passed, drawn, null);
    }

    public bool ReclaimManualControl(long playerId)
    {
        GamePlayer? player = Players.FirstOrDefault(p => p.Id == playerId);
        if (player is null || player.IsPermanentlyBot) return false;
        player.ReclaimManualControl();
        return true;
    }

    public List<GamePlayer> GetHumanSeats()
    {
        return Players.Where(p => p.IsHumanSeat && p.Id > 0).ToList();
    }

    public List<GamePlayer> GetConnectedHumanPlayers()
    {
        return Players.Where(p => p.IsHumanSeat && p.Id > 0 && !p.IsDisconnected && !p.IsPermanentlyBot).ToList();
    }

    public List<GamePlayer> GetRejoinableDisconnectedHumanPlayers()
    {
        return Players.Where(p => p.IsHumanSeat && p.Id > 0 && p.IsDisconnected && !p.IsPermanentlyBot && p.DisconnectGraceRemainingSeconds > 0.0).ToList();
    }

    public bool IsCurrentPlayerTurnPausedForReconnect()
    {
        return !IsMatchOver &&
               Players.Count > 0 &&
               PlayerPlaying.IsHumanSeat &&
               PlayerPlaying.IsDisconnected &&
               !PlayerPlaying.IsPermanentlyBot &&
               PlayerPlaying.DisconnectGraceRemainingSeconds > 0.0;
    }

    /// <summary>
    /// Marks a player's seat as Disconnected and starts the 60-second rejoin grace window
    /// without aborting the match or removing the seat.
    /// </summary>
    public bool MarkPlayerDisconnected(long playerId)
    {
        if (IsMatchOver) return false;
        GamePlayer? player = Players.FirstOrDefault(p => p.Id == playerId);
        if (player is null || player.IsPermanentlyBot) return false;

        if (string.IsNullOrEmpty(player.ReconnectToken))
        {
            player.ReconnectToken = Guid.NewGuid().ToString("N");
        }

        player.MarkDisconnected(DisconnectGraceWindowSeconds);
        RefreshDisconnectForfeitTimers();
        BumpStateVersion();
        return true;
    }

    private void RefreshDisconnectForfeitTimers()
    {
        if (!IsOnlineMatch || IsMatchOver) return;

        List<GamePlayer> allHumans = GetHumanSeats();
        List<GamePlayer> connectedHumans = GetConnectedHumanPlayers();

        if (allHumans.Count >= 2 && connectedHumans.Count == 1)
        {
            if (!SingleHumanGraceRemainingSeconds.HasValue)
            {
                SingleHumanGraceRemainingSeconds = DisconnectGraceWindowSeconds;
            }
        }
        else if (connectedHumans.Count >= 2)
        {
            SingleHumanGraceRemainingSeconds = null;
        }

        if (IsTeam2v2 && Players.Count == 4)
        {
            for (int teamId = 0; teamId <= 1; teamId++)
            {
                List<GamePlayer> teamHumans = Players.Where(p => p.TeamId == teamId && p.IsHumanSeat && p.Id > 0).ToList();
                if (teamHumans.Count == 2 && teamHumans.All(p => p.IsDisconnected || p.IsPermanentlyBot))
                {
                    if (!PairAbandonmentGraceRemainingSeconds.ContainsKey(teamId))
                    {
                        PairAbandonmentGraceRemainingSeconds[teamId] = DisconnectGraceWindowSeconds;
                    }
                }
                else
                {
                    PairAbandonmentGraceRemainingSeconds.Remove(teamId);
                }
            }
        }
    }

    private void ClearResolvedForfeitTimersAfterRejoin()
    {
        if (GetConnectedHumanPlayers().Count >= 2)
        {
            SingleHumanGraceRemainingSeconds = null;
        }

        if (IsTeam2v2 && Players.Count == 4)
        {
            foreach (int teamId in PairAbandonmentGraceRemainingSeconds.Keys.ToList())
            {
                bool anyConnected = Players.Any(p => p.TeamId == teamId && p.IsHumanSeat && p.Id > 0 && !p.IsDisconnected && !p.IsPermanentlyBot);
                if (anyConnected)
                {
                    PairAbandonmentGraceRemainingSeconds.Remove(teamId);
                }
            }
        }
    }

    /// <summary>
    /// Advances disconnect grace timers for all disconnected seats.
    /// Seats reaching 0s are permanently converted to bots for the remainder of the match.
    /// </summary>
    public (List<long> PermanentlyConvertedPlayerIds, bool ShouldCloseRoom) TickDisconnectGraceTimers(double deltaSeconds)
    {
        (List<long> converted, bool shouldClose, _) = TickDisconnectGraceTimersWithForfeit(deltaSeconds);
        return (converted, shouldClose);
    }

    /// <summary>
    /// Advances 60-second seat disconnect timers, 1-human minimum countdown, and 2v2 full-pair abandonment countdown.
    /// Returns converted seat IDs, whether the room has 0 humans left and should close, and any match-ending forfeit outcome.
    /// </summary>
    public (List<long> PermanentlyConvertedPlayerIds, bool ShouldCloseRoom, MatchForfeitResult? ForfeitResult) TickDisconnectGraceTimersWithForfeit(double deltaSeconds)
    {
        List<long> converted = [];
        if (IsMatchOver)
        {
            return (converted, false, null);
        }

        double step = Math.Max(0.0, deltaSeconds);

        foreach (GamePlayer player in Players)
        {
            if (!player.IsDisconnected || player.IsPermanentlyBot) continue;

            player.DisconnectGraceRemainingSeconds = Math.Max(0.0, player.DisconnectGraceRemainingSeconds - step);
            if (player.DisconnectGraceRemainingSeconds <= 0.0)
            {
                player.ConvertToPermanentBot();
                converted.Add(player.Id);
            }
        }

        if (SingleHumanGraceRemainingSeconds.HasValue)
        {
            if (GetConnectedHumanPlayers().Count >= 2)
            {
                SingleHumanGraceRemainingSeconds = null;
            }
            else
            {
                SingleHumanGraceRemainingSeconds = Math.Max(0.0, SingleHumanGraceRemainingSeconds.Value - step);
            }
        }

        foreach (int teamId in PairAbandonmentGraceRemainingSeconds.Keys.ToList())
        {
            bool anyConnected = Players.Any(p => p.TeamId == teamId && p.IsHumanSeat && p.Id > 0 && !p.IsDisconnected && !p.IsPermanentlyBot);
            if (anyConnected)
            {
                PairAbandonmentGraceRemainingSeconds.Remove(teamId);
            }
            else
            {
                PairAbandonmentGraceRemainingSeconds[teamId] = Math.Max(0.0, PairAbandonmentGraceRemainingSeconds[teamId] - step);
            }
        }

        if (AreAllHumanSeatsTimedOut())
        {
            return (converted, true, null);
        }

        MatchForfeitResult? forfeit = EvaluateDisconnectForfeit(matchConcluding: false);
        return (converted, false, forfeit);
    }

    /// <summary>
    /// Evaluates whether an explicit abandonment immediately triggers a Full-Pair Abandonment or Insufficient-Humans forfeit.
    /// </summary>
    public MatchForfeitResult? EvaluateImmediateForfeitAfterAbandon()
    {
        if (IsMatchOver || AreAllHumanSeatsTimedOut()) return null;
        return EvaluateDisconnectForfeit(matchConcluding: false);
    }

    /// <summary>
    /// If a 2v2 match concludes while BOTH partners of a pair are still disconnected/absent,
    /// automatically forfeits the absent pair and awards the opposing team the full match win and points.
    /// </summary>
    public MatchForfeitResult? EvaluateFullPairAbsentAtMatchEnd()
    {
        if (ForfeitOutcome is not null) return ForfeitOutcome;
        return EvaluateDisconnectForfeit(matchConcluding: true);
    }

    private MatchForfeitResult? EvaluateDisconnectForfeit(bool matchConcluding)
    {
        if (!IsOnlineMatch) return null;

        // 1. 2v2 / Paired Match Full-Pair Abandonment Rule (4-player 2v2 where a pair has 2 human partners)
        if (IsTeam2v2 && Players.Count == 4)
        {
            for (int absentTeamId = 0; absentTeamId <= 1; absentTeamId++)
            {
                List<GamePlayer> absentPair = Players.Where(p => p.TeamId == absentTeamId && p.IsHumanSeat && p.Id > 0).ToList();
                if (absentPair.Count != 2) continue;

                bool bothAbsent = absentPair.All(p => p.IsDisconnected || p.IsPermanentlyBot);
                if (!bothAbsent) continue;

                int opposingTeamId = absentTeamId == 0 ? 1 : 0;
                List<GamePlayer> opposingHumans = Players.Where(p => p.TeamId == opposingTeamId && p.IsHumanSeat && p.Id > 0 && !p.IsDisconnected && !p.IsPermanentlyBot).ToList();
                if (opposingHumans.Count == 0) continue;

                bool pairGraceExpired =
                    absentPair.All(p => p.IsPermanentlyBot) ||
                    (PairAbandonmentGraceRemainingSeconds.TryGetValue(absentTeamId, out double pairRem) && pairRem <= 0.0);

                if (matchConcluding || pairGraceExpired)
                {
                    foreach (GamePlayer p in absentPair)
                    {
                        if (!p.IsPermanentlyBot) p.ConvertToPermanentBot();
                    }

                    return ApplyForfeitWin(
                        MatchForfeitReason.FullPairAbandoned,
                        opposingTeamId,
                        opposingHumans,
                        absentPair,
                        "Opposing pair abandoned the match — forfeit victory awarded!");
                }
            }
        }

        if (matchConcluding || IsMatchOver) return null;

        // 2. Minimum 2 Real Humans Rule (All Online Matches)
        List<GamePlayer> allHumanSeats = GetHumanSeats();
        List<GamePlayer> connectedHumans = GetConnectedHumanPlayers();
        List<GamePlayer> rejoinableHumans = GetRejoinableDisconnectedHumanPlayers();

        if (allHumanSeats.Count >= 2 && connectedHumans.Count == 1)
        {
            bool graceExpired =
                rejoinableHumans.Count == 0 ||
                (SingleHumanGraceRemainingSeconds.HasValue && SingleHumanGraceRemainingSeconds.Value <= 0.0);

            if (graceExpired)
            {
                GamePlayer soleWinner = connectedHumans[0];
                List<GamePlayer> forfeiters = allHumanSeats
                    .Where(p => p.Id != soleWinner.Id && (p.IsDisconnected || p.IsPermanentlyBot))
                    .ToList();

                foreach (GamePlayer p in forfeiters)
                {
                    if (!p.IsPermanentlyBot) p.ConvertToPermanentBot();
                }

                return ApplyForfeitWin(
                    MatchForfeitReason.InsufficientHumans,
                    soleWinner.TeamId,
                    [soleWinner],
                    forfeiters,
                    "Opponent disconnected for over 60 seconds — win awarded to remaining player!");
            }
        }

        return null;
    }

    private MatchForfeitResult ApplyForfeitWin(
        MatchForfeitReason reason,
        int winningTeamId,
        List<GamePlayer> winningHumans,
        List<GamePlayer> forfeitingHumans,
        string reasonMessage)
    {
        GamePlayer primaryWinner = winningHumans[0];
        int fullMatchPoints = TargetHandWins;

        if (IsTeam2v2)
        {
            TeamScores[winningTeamId] = fullMatchPoints;
            SyncTeamScoresToPlayers();
        }
        else
        {
            PlayerScores[primaryWinner.Id] = fullMatchPoints;
            primaryWinner.MatchScore = fullMatchPoints;
        }

        IsMatchOver = true;
        MatchWinner = primaryWinner;
        MatchWinningTeamId = winningTeamId;
        Phase = MatchPhase.MATCH_OVER;
        EndTime = DateTime.Now;
        GeneralTimer.HasStarted = false;
        PlayerTurnTimer.HasStarted = false;
        SingleHumanGraceRemainingSeconds = null;
        PairAbandonmentGraceRemainingSeconds.Clear();

        HashSet<long> winnerIdSet = winningHumans.Select(w => w.Id).ToHashSet();
        Classement.Clear();
        foreach (GamePlayer p in Players.OrderByDescending(p => winnerIdSet.Contains(p.Id) || (IsTeam2v2 && p.TeamId == winningTeamId) ? 1 : 0)
            .ThenBy(p => p.IsPermanentlyBot ? 1 : 0)
            .ThenBy(p => p.HandPipSum()))
        {
            Classement.Add(p);
        }

        LastHandResolution = new HandResolution
        {
            IsOver = true,
            WasBlocked = false,
            IsDraw = false,
            Winner = primaryWinner,
            WinningTeamId = winningTeamId,
            PointsAwarded = fullMatchPoints,
            IsKeyWin = false,
            BreakTriggered = false,
            MatchOver = true,
            MatchWinner = primaryWinner,
            MatchWinningTeamId = winningTeamId,
            AvailablePostHandActions = GetPostHandActions(breakTriggered: false, matchOver: true),
            IndividualPipCounts = Players.ToDictionary(p => p.Id, p => p.HandPipSum()),
            TeamScoresSnapshot = new Dictionary<int, int>(TeamScores),
            PlayerScoresSnapshot = new Dictionary<long, int>(PlayerScores),
            ForfeitReason = reasonMessage
        };
        currentHandScored = true;

        ForfeitOutcome = new MatchForfeitResult
        {
            Reason = reason,
            ReasonMessage = reasonMessage,
            WinningTeamId = winningTeamId,
            WinningPlayer = primaryWinner,
            WinningPlayerIds = winningHumans.Select(w => w.Id).ToList(),
            ForfeitingPlayerIds = forfeitingHumans.Select(f => f.Id).ToList(),
            PointsAwarded = fullMatchPoints
        };

        BumpStateVersion();
        return ForfeitOutcome;
    }

    public bool AreAllHumanSeatsTimedOut()
    {
        return Players.Count > 0 && Players.All(p => p.IsPermanentlyBot);
    }

    public bool CanPlayerRejoin(long playerId, string reconnectToken, out int remainingGraceSeconds)
    {
        remainingGraceSeconds = 0;
        if (IsMatchOver || string.IsNullOrWhiteSpace(reconnectToken))
        {
            return false;
        }

        GamePlayer? player = Players.FirstOrDefault(p => p.Id == playerId);
        if (player is null || player.IsPermanentlyBot)
        {
            return false;
        }

        if (!string.Equals(player.ReconnectToken, reconnectToken, StringComparison.Ordinal))
        {
            return false;
        }

        if (player.IsDisconnected)
        {
            if (player.DisconnectGraceRemainingSeconds <= 0.0)
            {
                return false;
            }
            remainingGraceSeconds = (int)Math.Ceiling(player.DisconnectGraceRemainingSeconds);
            return true;
        }

        remainingGraceSeconds = (int)DisconnectGraceWindowSeconds;
        return true;
    }

    public bool CanPlayerRejoinByUserId(long playerId, out int remainingGraceSeconds)
    {
        remainingGraceSeconds = 0;
        if (IsMatchOver || playerId <= 0)
        {
            return false;
        }

        GamePlayer? player = Players.FirstOrDefault(p => p.Id == playerId);
        if (player is null || !player.IsHumanSeat || player.IsPermanentlyBot)
        {
            return false;
        }

        if (player.IsDisconnected)
        {
            if (player.DisconnectGraceRemainingSeconds <= 0.0)
            {
                return false;
            }
            remainingGraceSeconds = (int)Math.Ceiling(player.DisconnectGraceRemainingSeconds);
            return true;
        }

        remainingGraceSeconds = (int)DisconnectGraceWindowSeconds;
        return true;
    }

    public bool RejoinPlayer(long playerId, string reconnectToken)
    {
        if (!CanPlayerRejoin(playerId, reconnectToken, out _))
        {
            return false;
        }

        GamePlayer player = Players.First(p => p.Id == playerId);
        player.RestoreFromReconnect();
        RemoveSpectator(playerId);
        ClearResolvedForfeitTimersAfterRejoin();
        BumpStateVersion();
        return true;
    }

    public bool RejoinPlayerByUserId(long playerId)
    {
        if (!CanPlayerRejoinByUserId(playerId, out _))
        {
            return false;
        }

        GamePlayer player = Players.First(p => p.Id == playerId);
        player.RestoreFromReconnect();
        RemoveSpectator(playerId);
        ClearResolvedForfeitTimersAfterRejoin();
        BumpStateVersion();
        return true;
    }

    public bool AbandonDisconnectedSeat(long playerId, string reconnectToken)
    {
        GamePlayer? player = Players.FirstOrDefault(p => p.Id == playerId);
        if (player is null || !string.Equals(player.ReconnectToken, reconnectToken, StringComparison.Ordinal))
        {
            return false;
        }

        player.ConvertToPermanentBot();
        RefreshDisconnectForfeitTimers();
        BumpStateVersion();
        return true;
    }

    public bool AbandonDisconnectedSeatByUserId(long playerId)
    {
        GamePlayer? player = Players.FirstOrDefault(p => p.Id == playerId && p.IsHumanSeat);
        if (player is null || player.IsPermanentlyBot)
        {
            return false;
        }

        player.ConvertToPermanentBot();
        RefreshDisconnectForfeitTimers();
        BumpStateVersion();
        return true;
    }

    /// <summary>
    /// Selects a move using the competitive, partner-aware ("padna") Expert bot AI.
    /// All Online &amp; Ranked bots are locked to Expert/Competitive decision logic automatically.
    /// </summary>
    public GameMove ChooseOnlineBotMove(GamePlayer bot, List<GameMove> moves)
    {
        return OnlineBotAI.ChooseCompetitiveMove(this, bot, moves);
    }

    private (GamePlayer? player, Domino? domino) FindPlayerWithHighestDouble()
    {
        GamePlayer? bestPlayer = null;
        Domino? bestDomino = null;
        int bestDoubleValue = -1;

        foreach (GamePlayer player in Players)
        {
            foreach (Domino domino in player.Hand)
            {
                if (domino.Side1 != domino.Side2) continue;

                if (domino.Side1 > bestDoubleValue)
                {
                    bestDoubleValue = domino.Side1;
                    bestDomino = domino;
                    bestPlayer = player;
                }
            }
        }

        return (bestPlayer, bestDomino);
    }

    private (GamePlayer? player, Domino? domino) FindPlayerWithHighestPipTile()
    {
        GamePlayer? bestPlayer = null;
        Domino? bestDomino = null;
        int bestSum = -1;
        int bestMaxEnd = -1;

        foreach (GamePlayer player in Players)
        {
            foreach (Domino domino in player.Hand)
            {
                int sum = domino.SumOfSides();
                int maxEnd = Math.Max(domino.Side1, domino.Side2);

                if (sum > bestSum || (sum == bestSum && maxEnd > bestMaxEnd))
                {
                    bestSum = sum;
                    bestMaxEnd = maxEnd;
                    bestDomino = domino;
                    bestPlayer = player;
                }
            }
        }

        return (bestPlayer, bestDomino);
    }

    private static Domino FindBestOpeningTileInHand(GamePlayer player)
    {
        Domino? bestDouble = player.Hand
            .Where(d => d.Side1 == d.Side2)
            .OrderByDescending(d => d.Side1)
            .FirstOrDefault();

        if (bestDouble is not null) return bestDouble;

        return player.Hand
            .OrderByDescending(d => d.SumOfSides())
            .ThenByDescending(d => Math.Max(d.Side1, d.Side2))
            .First();
    }

    public List<GameMove> GetPlayerPossibleMoves(GamePlayer player)
    {
        if (Phase == MatchPhase.CHOOSE_POSER)
        {
            return [];
        }

        if (!IsLegacyDrawAdvance && Phase == MatchPhase.AWAITING_POSE && MoveHistory.MoveHistory.Count == 0 && Players.Count > 0)
        {
            if (player.Hand.Count == 0) return [];
            (GamePlayer poser, Domino requiredOrSuggested) = ResolveOpeningPoser();
            if (poser.Id != player.Id)
            {
                return [];
            }

            bool mustPlayRequiredTile = IsBreakResetPending || (HandNumber <= 1 && !CanPoserPlayAnyTile);
            List<GameMove> openingMoves = [];
            foreach (Domino d in player.Hand)
            {
                if (mustPlayRequiredTile)
                {
                    bool matchesRequired =
                        (d.Side1 == requiredOrSuggested.Side1 && d.Side2 == requiredOrSuggested.Side2) ||
                        (d.Side1 == requiredOrSuggested.Side2 && d.Side2 == requiredOrSuggested.Side1);
                    if (!matchesRequired) continue;
                }

                bool isDouble = d.Side1 == d.Side2;
                Orientation orientation = RoatanTableStyle == RoatanTableStyle.Vertical
                    ? (isDouble ? Orientation.PerpendicularHorizontalFromBottom : Orientation.VerticalUp)
                    : (isDouble ? Orientation.PerpendicularVerticalFromLeft : Orientation.HorizontalLeft);
                openingMoves.Add(new GameMove(d, NumberOfRows / 2, NumberOfCols / 2, orientation, player.Id, d.Side1, d.Side2, 0));
            }
            return openingMoves;
        }

        return placer.GetPlayerPossibleMoves(player);
    }

    public Dictionary<long, int> GetNumberOfDominoAllPlayer()
    {
        Dictionary<long, int> numberOfDomino = [];
        foreach (GamePlayer player in Players)
        {
            numberOfDomino.Add(player.Id, player.Hand.Count);
        }
        return numberOfDomino;
    }

    public bool CheckEndGame()
    {
        if (currentHandScored && LastHandResolution is not null)
        {
            return LastHandResolution.IsOver;
        }

        HandResolution raw = ResolveHandEnd();
        UpdateClassement();
        if (!raw.IsOver)
        {
            return false;
        }

        HandResolution finalResolution = ApplyMatchFormatResolution(raw);
        foreach (GamePlayer player in Players)
        {
            int doublesLeft = player.Hand.Count(d => d.IsDouble());
            if (doublesLeft > 0)
            {
                player.MatchTrappedDoubles += doublesLeft;
            }
        }
        if (IsTeam2v2 && !finalResolution.IsDraw && finalResolution.Winner is not null)
        {
            GamePlayer? partner = GetPartner(finalResolution.Winner);
            if (partner is not null && partner.MatchMovesCount > 0 && partner.MatchWinAssists == 0)
            {
                partner.MatchWinAssists++;
            }
        }
        currentHandScored = true;
        LastHandResolution = finalResolution;
        ClearOpeningPresentationWindow();
        if (!IsLegacyDrawAdvance && !finalResolution.MatchOver && !finalResolution.BreakTriggered)
        {
            BeginNextRoundAutoAdvance();
        }
        else
        {
            NextRoundAutoAdvanceRemainingSeconds = 0.0;
        }
        EndTime = DateTime.Now;
        return true;
    }

    public HandResolution ResolveHandEnd()
    {
        Dictionary<long, int> individualPips = Players.ToDictionary(p => p.Id, p => p.HandPipSum());

        GamePlayer? dominoOutWinner = Players.FirstOrDefault(CheckWin);
        if (dominoOutWinner is not null)
        {
            int winnerTeam = GetEffectiveTeamId(dominoOutWinner);
            int points = Players
                .Where(p => GetEffectiveTeamId(p) != winnerTeam)
                .Sum(p => p.HandPipSum());

            return new HandResolution
            {
                IsOver = true,
                WasBlocked = false,
                IsDraw = false,
                Winner = dominoOutWinner,
                WinningTeamId = winnerTeam,
                PointsAwarded = lastDominoOutWasKey ? 2 : 1,
                IsKeyWin = lastDominoOutWasKey,
                BreakTriggered = false,
                NextPoserId = dominoOutWinner.Id,
                IndividualPipCounts = individualPips
            };
        }

        if (GameBlocked())
        {
            int lowestIndividualPips = individualPips.Values.Min();
            List<GamePlayer> lowestPlayers = Players
                .Where(p => individualPips[p.Id] == lowestIndividualPips)
                .ToList();

            List<int> distinctLowestTeams = lowestPlayers
                .Select(GetEffectiveTeamId)
                .Distinct()
                .ToList();

            // Tie rule: if two opposing players tie for lowest individual pip total -> Draw
            if (distinctLowestTeams.Count > 1)
            {
                return new HandResolution
                {
                    IsOver = true,
                    WasBlocked = true,
                    IsDraw = true,
                    Winner = null,
                    WinningTeamId = -1,
                    PointsAwarded = 0,
                    BreakTriggered = false,
                    NextPoserId = CurrentHandPoserId ?? LastHandPoserId,
                    IndividualPipCounts = individualPips
                };
            }

            GamePlayer blockWinner = lowestPlayers[0];
            int winningTeam = distinctLowestTeams[0];
            int points = Players
                .Where(p => GetEffectiveTeamId(p) != winningTeam)
                .Sum(p => p.HandPipSum());

            return new HandResolution
            {
                IsOver = true,
                WasBlocked = true,
                IsDraw = false,
                Winner = blockWinner,
                WinningTeamId = winningTeam,
                PointsAwarded = points,
                BreakTriggered = false,
                NextPoserId = blockWinner.Id,
                IndividualPipCounts = individualPips
            };
        }

        return new HandResolution
        {
            IsOver = false,
            IndividualPipCounts = individualPips
        };
    }

    private HandResolution ApplyMatchFormatResolution(HandResolution raw)
    {
        if (raw.IsDraw)
        {
            LastHandWasDraw = true;
            ConfirmedPoserId = CurrentHandPoserId ?? LastHandPoserId;
            CanPoserPlayAnyTile = true;
            Phase = MatchPhase.HAND_OVER;

            return new HandResolution
            {
                IsOver = true,
                WasBlocked = raw.WasBlocked,
                IsDraw = true,
                Winner = null,
                WinningTeamId = -1,
                PointsAwarded = 0,
                BreakTriggered = false,
                MatchOver = false,
                RequiresChoosePoser = false,
                NextPoserId = ConfirmedPoserId,
                CanPoserPlayAnyTile = true,
                AvailablePostHandActions = GetPostHandActions(breakTriggered: false, matchOver: false),
                IndividualPipCounts = raw.IndividualPipCounts,
                TeamScoresSnapshot = new Dictionary<int, int>(TeamScores),
                PlayerScoresSnapshot = new Dictionary<long, int>(PlayerScores)
            };
        }

        GamePlayer winner = raw.Winner!;
        int winningTeam = raw.WinningTeamId;
        bool isKeyWin = raw.IsKeyWin;
        int winAward = isKeyWin ? 2 : 1;
        LastHandWasDraw = false;
        LastHandWinnerId = winner.Id;

        bool breakTriggered = false;
        bool matchOver = false;
        bool requiresChoosePoser = false;
        long? poserChooserId = null;
        long? partnerId = null;
        long? nextPoserId = winner.Id;
        bool canPlayAnyTile = true;
        int awardedPoints = winAward;
        List<long> cutThroated = [];

        if (MatchFormat == MatchFormat.SIX_LOV && IsTeam2v2)
        {
            int oppTeam = winningTeam == 0 ? 1 : 0;
            int winScore = TeamScores[winningTeam];
            int oppScore = TeamScores[oppTeam];

            if (OneOnePlayoff)
            {
                if (winScore == 0 && oppScore == 1)
                {
                    TeamScores[winningTeam] = 1;
                    TeamScores[oppTeam] = 1;
                    awardedPoints = 1;
                }
                else if (winScore == 1 && oppScore == 1)
                {
                    TeamScores[winningTeam] = Math.Min(6, 1 + winAward);
                    TeamScores[oppTeam] = 0;
                }
                else if (oppScore >= 2 && oppScore <= 5)
                {
                    TeamScores[0] = 0;
                    TeamScores[1] = 0;
                    breakTriggered = true;
                    awardedPoints = 0;
                }
                else
                {
                    TeamScores[winningTeam] = Math.Min(6, winScore + winAward);
                }
            }
            else
            {
                if (oppScore >= 1 && oppScore <= 5)
                {
                    TeamScores[0] = 0;
                    TeamScores[1] = 0;
                    breakTriggered = true;
                    awardedPoints = 0;
                }
                else
                {
                    TeamScores[winningTeam] = Math.Min(6, winScore + winAward);
                }
            }

            SyncTeamScoresToPlayers();

            if (breakTriggered)
            {
                TriggerBreakReset();
                nextPoserId = null;
                canPlayAnyTile = false;
                Phase = MatchPhase.HAND_OVER;
            }
            else if (TeamScores[winningTeam] >= 6)
            {
                matchOver = true;
                IsMatchOver = true;
                MatchWinner = winner;
                MatchWinningTeamId = winningTeam;
                Phase = MatchPhase.MATCH_OVER;
            }
            else
            {
                EnterChoosePoserPhase(winner);
                requiresChoosePoser = true;
                poserChooserId = PoserChooserId;
                partnerId = PartnerCandidateId;
                nextPoserId = null;
                canPlayAnyTile = true;
            }
        }
        else if (MatchFormat == MatchFormat.TWO_BEST)
        {
            if (IsTeam2v2)
            {
                TeamScores[winningTeam] = Math.Min(2, TeamScores[winningTeam] + winAward);
                SyncTeamScoresToPlayers();

                if (TeamScores[winningTeam] >= 2)
                {
                    matchOver = true;
                    IsMatchOver = true;
                    MatchWinner = winner;
                    MatchWinningTeamId = winningTeam;
                    Phase = MatchPhase.MATCH_OVER;
                }
                else
                {
                    EnterChoosePoserPhase(winner);
                    requiresChoosePoser = true;
                    poserChooserId = PoserChooserId;
                    partnerId = PartnerCandidateId;
                    nextPoserId = null;
                    canPlayAnyTile = true;
                }
            }
            else
            {
                PlayerScores[winner.Id] = Math.Min(2, PlayerScores[winner.Id] + winAward);
                winner.MatchScore = PlayerScores[winner.Id];

                if (PlayerScores[winner.Id] >= 2)
                {
                    matchOver = true;
                    IsMatchOver = true;
                    MatchWinner = winner;
                    MatchWinningTeamId = winningTeam;
                    Phase = MatchPhase.MATCH_OVER;
                }
                else
                {
                    ConfirmedPoserId = winner.Id;
                    CanPoserPlayAnyTile = true;
                    nextPoserId = winner.Id;
                    canPlayAnyTile = true;
                    Phase = MatchPhase.HAND_OVER;
                }
            }
        }
        else // CUT_THROAT (Free-For-All: 2, 3, or 4 players)
        {
            bool everyoneHasScoredAfterWin = Players.All(p => p.Id == winner.Id || PlayerScores[p.Id] >= 1);
            int nextScore = Math.Min(6, PlayerScores[winner.Id] + winAward);

            if (everyoneHasScoredAfterWin && nextScore < 6)
            {
                // Cut-Throat Break: every player now has at least 1 win -> reset all to 0 and force [6|6]/fallback
                foreach (GamePlayer p in Players)
                {
                    PlayerScores[p.Id] = 0;
                    p.MatchScore = 0;
                }
                breakTriggered = true;
                awardedPoints = 0;
                TriggerBreakReset();
                nextPoserId = null;
                canPlayAnyTile = false;
                Phase = MatchPhase.HAND_OVER;
            }
            else
            {
                PlayerScores[winner.Id] = nextScore;
                winner.MatchScore = nextScore;

                if (PlayerScores[winner.Id] >= 6)
                {
                    matchOver = true;
                    IsMatchOver = true;
                    MatchWinner = winner;
                    MatchWinningTeamId = winningTeam;
                    CutThroatedPlayerIds.Clear();
                    foreach (GamePlayer p in Players)
                    {
                        if (PlayerScores[p.Id] == 0)
                        {
                            CutThroatedPlayerIds.Add(p.Id);
                            cutThroated.Add(p.Id);
                        }
                    }
                    Phase = MatchPhase.MATCH_OVER;
                }
                else
                {
                    ConfirmedPoserId = winner.Id;
                    CanPoserPlayAnyTile = true;
                    nextPoserId = winner.Id;
                    canPlayAnyTile = true;
                    Phase = MatchPhase.HAND_OVER;
                }
            }
        }

        return new HandResolution
        {
            IsOver = true,
            WasBlocked = raw.WasBlocked,
            IsDraw = false,
            Winner = winner,
            WinningTeamId = winningTeam,
            PointsAwarded = awardedPoints,
            IsKeyWin = isKeyWin,
            BreakTriggered = breakTriggered,
            MatchOver = matchOver,
            MatchWinner = matchOver ? winner : null,
            MatchWinningTeamId = matchOver ? winningTeam : -1,
            RequiresChoosePoser = requiresChoosePoser,
            PoserChooserId = poserChooserId,
            PartnerCandidateId = partnerId,
            NextPoserId = nextPoserId,
            CanPoserPlayAnyTile = canPlayAnyTile,
            CutThroatedPlayerIds = cutThroated,
            AvailablePostHandActions = GetPostHandActions(breakTriggered, matchOver),
            IndividualPipCounts = raw.IndividualPipCounts,
            TeamScoresSnapshot = new Dictionary<int, int>(TeamScores),
            PlayerScoresSnapshot = new Dictionary<long, int>(PlayerScores)
        };
    }

    private void EnterChoosePoserPhase(GamePlayer handWinner)
    {
        GamePlayer? partner = GetPartner(handWinner);
        PoserChooserId = handWinner.Id;
        PartnerCandidateId = partner?.Id;
        ConfirmedPoserId = null;
        HasDealtForChoosePoser = false;
        CanPoserPlayAnyTile = true;
        ChoosePoserRemainingSeconds = ChoosePoserTimeoutSeconds;
        Phase = MatchPhase.CHOOSE_POSER;
    }

    private void SyncTeamScoresToPlayers()
    {
        foreach (GamePlayer p in Players)
        {
            int team = GetEffectiveTeamId(p);
            int score = TeamScores.TryGetValue(team, out int val) ? val : 0;
            p.MatchScore = score;
            PlayerScores[p.Id] = score;
        }
    }

    private int GetEffectiveTeamId(GamePlayer player)
    {
        if (player.TeamId >= 0) return player.TeamId;
        int idx = Players.IndexOf(player);
        return IsTeam2v2 ? (idx % 2) : idx;
    }

    private static bool CheckWin(GamePlayer player)
    {
        return player.Hand.Count == 0;
    }

    private bool GameBlocked()
    {
        if (!Stack.IsEmpty())
        {
            return false;
        }

        if (ConsecutivePasses >= Players.Count)
        {
            return true;
        }

        foreach (GamePlayer player in Players)
        {
            if (placer.GetPlayerPossibleMoves(player).Count != 0)
            {
                return false;
            }
        }
        return true;
    }

    public void NextTurn()
    {
        if (Players.Count == 0) return;

        if (TurnDirection == TurnDirection.Clockwise)
        {
            currentPlayerIndex = (currentPlayerIndex + 1) % Players.Count;
        }
        else
        {
            currentPlayerIndex = (currentPlayerIndex - 1 + Players.Count) % Players.Count;
        }
        CurrentTurnStartedUtc = DateTime.UtcNow;
        BumpStateVersion();
    }

    public GamePlayer PeekNextPlayer()
    {
        int nextIdx = TurnDirection == TurnDirection.Clockwise
            ? (currentPlayerIndex + 1) % Players.Count
            : (currentPlayerIndex - 1 + Players.Count) % Players.Count;
        return Players[nextIdx];
    }

    public void UpdateClassement()
    {
        Classement.Clear();

        IOrderedEnumerable<GamePlayer> orderedPlayers = Players
            .OrderBy(player => player.HandPipSum())
            .ThenBy(player => player.Hand.Count);

        foreach (GamePlayer player in orderedPlayers)
        {
            Classement.Add(player);
        }
    }

    public void CalculateTotalBet()
    {
        foreach (GamePlayer player in Players)
        {
            int playerBet = FlatBet;
            if (player.Score - (int)(player.Score * PercentageOfLevelBettedRanked) + FlatBet >= 100)
            {
                playerBet = (int)(player.Score * PercentageOfLevelBettedRanked) + FlatBet;
            }
            TotalBet += playerBet;
            player.Bet = playerBet;
        }
    }

    public void DistributeScore()
    {
        int sum = 0;
        for (int i = 1; i < Players.Count + 1; i++)
        {
            sum += i;
        }

        foreach (GamePlayer player in Players)
        {
            if (Classement.IndexOf(player) <= Players.Count)
            {
                double share = Players.Count - Classement.IndexOf(player);
                player.Gain = (int)(share / sum * TotalBet);
            }
        }
    }

    public bool PlayerLeave(GamePlayer player)
    {
        bool res = false;
        GamePlayer playerPlaying = Players[currentPlayerIndex];
        Players.Remove(player);
        if (playerPlaying.Id == player.Id)
        {
            NextTurn();
            res = true;
        }
        currentPlayerIndex = Players.IndexOf(playerPlaying);
        foreach (Domino domino in player.Hand)
        {
            Stack.Add(domino);
        }
        return res;
    }

    // Need for test only
    public void DisplayGrid() // Temp: print in the console
    {
        Console.WriteLine("Current State of the Grid:");
        for (int i = 0; i < gridDto.Grid.Count; i++)
        {
            for (int j = 0; j < gridDto.Grid[i].Count; j++)
            {
                if (gridDto.Grid[i][j] != GameGridDto.EmptySpotValue)
                    Console.Write($"{gridDto.Grid[i][j]} |"); // Temp: print in the console
                else
                    Console.Write("  |"); // Temp: print in the console
            }
            Console.WriteLine();
        }
    }
}
