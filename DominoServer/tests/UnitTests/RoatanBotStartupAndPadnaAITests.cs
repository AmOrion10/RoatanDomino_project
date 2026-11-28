using Application;
using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Queries.Game;

using CommonTests.Fixtures;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Infrastructure;
using Infrastructure.Services;
using Infrastructure.Services.FrameHandlers;
using Infrastructure.Services.Managers;
using Infrastructure.Services.ServerUpdate;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace UnitTests;

public class RoatanBotStartupAndPadnaAITests
{
    private sealed class RecordingClient(int id, long userId, string login) : IClient
    {
        public int Id { get; } = id;
        public bool IsLoggedIn { get; set; } = true;
        public User? User { get; set; } = new User($"{login.ToLowerInvariant()}@roatan.test", login)
        {
            Id = userId,
            Score = 1200,
            Elo = 1200
        };
        public List<MessageFrame> SentFrames { get; } = [];

        public bool IsConnected() => true;
        public void CloseConnection() { }
        public Task<NetworkFrame> ReceiveAsync() => Task.FromResult(new NetworkFrame([]));

        public Task SendAsync(NetworkFrame frame)
        {
            if (frame.Frames is not null)
            {
                lock (SentFrames)
                {
                    SentFrames.AddRange(frame.Frames);
                }
            }
            return Task.CompletedTask;
        }
    }

    private static ServiceProvider BuildLiveServerProvider(string dbName)
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["ConnectionStrings:Default"] = $"InMemory:{dbName}"
            })
            .Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddApplication();
        services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        services.AddInfrastructure(config);
        services.AddSingleton<IClientManager, ClientManagerMock>();
        return services.BuildServiceProvider();
    }

    private static List<GamePlayer> Create2v2PlayersWithBots()
    {
        GamePlayer seat0 = new(new User("h1@roatan.test", "HumanSouth") { Id = 101 }) { IsHumanSeat = true };
        GamePlayer seat1 = new(new User("b1@roatan.test", "BotEast") { Id = -1001 }) { IsHumanSeat = false, IsBotControlled = true, IsPermanentlyBot = true, IsReady = true, BotDifficulty = "Expert" };
        GamePlayer seat2 = new(new User("b2@roatan.test", "BotNorthPadna") { Id = -1002 }) { IsHumanSeat = false, IsBotControlled = true, IsPermanentlyBot = true, IsReady = true, BotDifficulty = "Novice" }; // Deliberately tagged Novice to verify online Expert lock!
        GamePlayer seat3 = new(new User("h2@roatan.test", "HumanWest") { Id = 102 }) { IsHumanSeat = true };
        return [seat0, seat1, seat2, seat3];
    }

    // ==================== 1. BOT HOLDING [6|6] OPENING POSE & STARTUP ====================

    [Theory]
    [InlineData(MatchFormat.SIX_LOV, BotSpeedMode.Fast)]
    [InlineData(MatchFormat.CUT_THROAT, BotSpeedMode.Natural)]
    public async Task TwoHumanTwoBotMatch_WhenBotHoldsDoubleSix_GameServerUpdaterAutomaticallyExecutesOpeningPoseAndAdvancesTurn(
        MatchFormat format,
        BotSpeedMode speedMode)
    {
        using ServiceProvider sp = BuildLiveServerProvider($"{nameof(TwoHumanTwoBotMatch_WhenBotHoldsDoubleSix_GameServerUpdaterAutomaticallyExecutesOpeningPoseAndAdvancesTurn)}_{format}_{speedMode}");
        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        GameServerUpdater updater = sp.GetRequiredService<GameServerUpdater>();

        RecordingClient humanA = new(1, 2001, "HostHuman");
        RecordingClient humanB = new(2, 2002, "FriendHuman");
        clientManager.HandleNewClient(humanA);
        clientManager.HandleNewClient(humanB);

        // Seat 0: HumanA, Seat 1: Bot1, Seat 2: HumanB (Partner in 2v2), Seat 3: Bot2
        Lobby lobby = lobbyManager.CreateLobby(
            humanA,
            maxNumberOfPlayer: 4,
            lobbyPublic: true,
            name: $"Bot Pose Test {format}",
            tableStyle: TableStyle.BLOCK,
            matchFormat: format,
            botSpeedMode: speedMode);
        lobbyManager.AddPlayerToLobby(humanB, lobby.Id);
        Assert.True(lobbyManager.SwitchSeat(humanB, lobby.Id, 2));
        Assert.NotNull(lobbyManager.AddBotToLobby(humanA, lobby.Id, 1, "Expert"));
        Assert.NotNull(lobbyManager.AddBotToLobby(humanA, lobby.Id, 3, "Expert"));

        gameManager.CreateGameFromLobby(lobby, seed: 123);
        Game game = gameManager.GetById(lobby.Id)!;
        lobbyManager.DeleteLobby(lobby.Id);

        // Deal hands and guarantee Bot at Seat 1 holds [6|6] (while in AWAITING_POSE, NO prior human move!)
        game.DistributeDominoes();
        GamePlayer botPoser = game.Players[1];
        Assert.True(botPoser.IsBotControlled);
        Assert.True(botPoser.IsPermanentlyBot);

        // Swap [6|6] into Bot1's hand cleanly if another seat received it
        GamePlayer currentSixSixHolder = game.Players.First(p => p.Hand.Any(d => d.Side1 == 6 && d.Side2 == 6));
        if (currentSixSixHolder.Id != botPoser.Id)
        {
            Domino sixSix = currentSixSixHolder.Hand.First(d => d.Side1 == 6 && d.Side2 == 6);
            Domino botTile = botPoser.Hand[0];
            currentSixSixHolder.Hand.Remove(sixSix);
            botPoser.Hand.Remove(botTile);
            currentSixSixHolder.Hand.Add(botTile);
            botPoser.Hand.Add(sixSix);
        }

        // Sync opening poser -> PlayerPlaying MUST immediately be the bot holding [6|6], Phase == AWAITING_POSE
        GamePlayer? syncedPoser = game.SyncOpeningPoserToCurrentPlayer();
        Assert.NotNull(syncedPoser);
        Assert.Equal(botPoser.Id, syncedPoser!.Id);
        Assert.Equal(botPoser.Id, game.PlayerPlaying.Id);
        Assert.Equal(MatchPhase.AWAITING_POSE, game.Phase);
        Assert.Empty(game.MoveHistory.MoveHistory);
        Assert.False(game.PlayerTurnTimer.HasStarted); // Deliberately NOT started yet during presentation window!
        Assert.True(game.IsInOpeningPresentationWindow);
        Assert.True(game.RoundStartTimestampUtc.HasValue);

        // Verify round-start DTOs expose the opening presentation window for clients
        HandDto handDto = DtoBuilder.GetHandDto(game, game.Players[0]);
        RejoinMatchSnapshotDto initialSnap = DtoBuilder.GetMatchStateSnapshotDto(game, game.Players[0], Guid.Empty);
        Assert.Equal(Game.OpeningPresentationDelayMs, handDto.PresentationDelayMs);
        Assert.True(handDto.DealPresentationRemainingMs > 3000 && handDto.DealPresentationRemainingMs <= Game.OpeningPresentationDelayMs);
        Assert.Equal(Game.OpeningPresentationDelayMs, initialSnap.PresentationDelayMs);
        Assert.True(initialSnap.DealPresentationRemainingMs > 3000 && initialSnap.DealPresentationRemainingMs <= Game.OpeningPresentationDelayMs);
        Assert.NotNull(initialSnap.RoundStartTimestampUtc);

        // Expected next player after Seat 1 in CounterClockwise turn order is Seat 0 (HumanA)
        long expectedNextPlayerId = game.PeekNextPlayer().Id;
        Assert.Equal(humanA.User!.Id, expectedNextPlayerId);

        humanA.SentFrames.Clear();
        humanB.SentFrames.Clear();

        // Step 1: Throughout the 3.5s Opening Presentation Window, GameServerUpdater MUST hold Bot1's opening pose
        // and MUST NOT start the turn countdown prematurely!
        await updater.UpdateAsync(TimeSpan.FromSeconds(0.1));
        Assert.True(game.IsInOpeningPresentationWindow);
        Assert.False(game.PlayerTurnTimer.HasStarted);
        Assert.Equal(botPoser.Id, game.PlayerPlaying.Id);
        Assert.Empty(game.MoveHistory.MoveHistory);

        await updater.UpdateAsync(TimeSpan.FromSeconds(3.3)); // Total 3.4s < 3.5s presentation window
        Assert.True(game.IsInOpeningPresentationWindow);
        Assert.Equal(MatchPhase.AWAITING_POSE, game.Phase);
        Assert.Empty(game.MoveHistory.MoveHistory);
        Assert.False(game.PlayerTurnTimer.HasStarted);
        Assert.InRange(game.GetDealPresentationRemainingMs(), 50, 150);

        // Step 2: Once the 3.5s presentation window elapses, GameServerUpdater MUST execute Bot1's [6|6] opening pose IMMEDIATELY!
        await updater.UpdateAsync(TimeSpan.FromSeconds(0.15));

        Assert.False(game.IsInOpeningPresentationWindow);
        Assert.Equal(0, game.GetDealPresentationRemainingMs());
        Assert.Equal(MatchPhase.PLAYING, game.Phase);
        Assert.Single(game.MoveHistory.MoveHistory);
        GameMove openingMove = game.LastGameMove;
        Assert.Equal(botPoser.Id, openingMove.PlayerId);
        Assert.Equal(6, openingMove.Domino.Side1);
        Assert.Equal(6, openingMove.Domino.Side2);
        Assert.Equal(6, botPoser.Hand.Count); // 7 dealt - 1 posed = 6

        // Turn MUST have advanced cleanly to the next player (HumanA) and human clients notified!
        Assert.Equal(expectedNextPlayerId, game.PlayerPlaying.Id);
        Assert.True(game.PlayerTurnTimer.HasStarted);

        Assert.Contains(humanA.SentFrames, f =>
            f.CommandType == FrameCommandType.PlayerPlays &&
            f.GetObjectFromMessage<PlayerPlayDto>().PlayActionType == PlayActionType.PlaceDomino &&
            f.GetObjectFromMessage<PlayerPlayDto>().IdUserPlayed == botPoser.Id &&
            f.GetObjectFromMessage<PlayerPlayDto>().Moves?.Domino?.Side1 == 6 &&
            f.GetObjectFromMessage<PlayerPlayDto>().Moves?.Domino?.Side2 == 6);
        Assert.Contains(humanA.SentFrames, f =>
            f.CommandType == FrameCommandType.ChangePlayerTurn &&
            f.GetObjectFromMessage<PlayerTurnDto>().IdUserPlaying == expectedNextPlayerId);
        Assert.Contains(humanA.SentFrames, f => f.CommandType == FrameCommandType.PossibleMoves);
        Assert.Contains(humanB.SentFrames, f => f.CommandType == FrameCommandType.PlayerPlays);
    }

    [Fact]
    public async Task OpeningPresentationWindow_HoldsHumanTurnCountdown_ReportsRemainingMsToLateClients_AndReArmsOnNextRound()
    {
        using ServiceProvider sp = BuildLiveServerProvider(nameof(OpeningPresentationWindow_HoldsHumanTurnCountdown_ReportsRemainingMsToLateClients_AndReArmsOnNextRound));
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();
        GameServerUpdater updater = sp.GetRequiredService<GameServerUpdater>();

        RecordingClient humanA = new(31, 4001, "HumanAlpha");
        RecordingClient humanB = new(32, 4002, "HumanBeta");
        clientManager.HandleNewClient(humanA);
        clientManager.HandleNewClient(humanB);

        Lobby lobby = lobbyManager.CreateLobby(
            humanA,
            maxNumberOfPlayer: 2,
            lobbyPublic: true,
            name: "Presentation Window Test",
            tableStyle: TableStyle.BLOCK,
            matchFormat: MatchFormat.TWO_BEST,
            turnTimerSeconds: 10);
        lobbyManager.AddPlayerToLobby(humanB, lobby.Id);
        gameManager.CreateGameFromLobby(lobby, seed: 55);
        Game game = gameManager.GetById(lobby.Id)!;
        lobbyManager.DeleteLobby(lobby.Id);

        game.DistributeDominoes();
        gameManager.StartTimerPlayerTurn(game.Id);
        int initialDuration = game.PlayerTurnTimer.Duration;
        Assert.Equal(10, initialDuration);
        Assert.True(game.IsInOpeningPresentationWindow);

        // Turn timer MUST NOT tick down while presentation window is still active
        List<int> expiredDuringPresentation = await dispatcher.Dispatch(new UpdatePlayerTurnGameTimerCommand(3));
        Assert.Empty(expiredDuringPresentation);
        Assert.Equal(initialDuration, game.PlayerTurnTimer.Duration);

        // Advance 2.0s into the 3.5s window -> late-arriving client snapshot MUST see ~1500ms remaining (not 3500ms, not 0ms)
        await updater.UpdateAsync(TimeSpan.FromSeconds(2.0));
        Assert.True(game.IsInOpeningPresentationWindow);
        RejoinMatchSnapshotDto lateSnap = DtoBuilder.GetMatchStateSnapshotDto(game, game.Players[0], Guid.Empty);
        Assert.Equal(Game.OpeningPresentationDelayMs, lateSnap.PresentationDelayMs);
        Assert.InRange(lateSnap.DealPresentationRemainingMs, 1400, 1550);
        Assert.Equal(initialDuration, game.PlayerTurnTimer.Duration);

        // Advance past the remaining 1.5s -> window expires and human turn countdown now ticks normally
        await updater.UpdateAsync(TimeSpan.FromSeconds(1.6));
        Assert.False(game.IsInOpeningPresentationWindow);
        Assert.Equal(0, DtoBuilder.GetMatchStateSnapshotDto(game, game.Players[0], Guid.Empty).DealPresentationRemainingMs);

        await dispatcher.Dispatch(new UpdatePlayerTurnGameTimerCommand(2));
        Assert.Equal(initialDuration - 2, game.PlayerTurnTimer.Duration);

        // Starting a new round via PrepareNextHand() MUST re-arm the full 3.5s opening presentation window
        game.PrepareNextHand(seed: 56);
        Assert.True(game.IsInOpeningPresentationWindow);
        RejoinMatchSnapshotDto nextRoundSnap = DtoBuilder.GetMatchStateSnapshotDto(game, game.Players[0], Guid.Empty);
        Assert.Equal(2, nextRoundSnap.HandNumber);
        Assert.InRange(nextRoundSnap.DealPresentationRemainingMs, 3300, Game.OpeningPresentationDelayMs);
    }

    [Theory]
    [InlineData(MatchFormat.SIX_LOV)]
    [InlineData(MatchFormat.CUT_THROAT)]
    public async Task TwoHumanTwoBotMatch_StartTableMatchFlow_StartsReliablyWhetherHumanOrBotHoldsDoubleSix(MatchFormat format)
    {
        using ServiceProvider sp = BuildLiveServerProvider($"{nameof(TwoHumanTwoBotMatch_StartTableMatchFlow_StartsReliablyWhetherHumanOrBotHoldsDoubleSix)}_{format}");
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        GameServerUpdater updater = sp.GetRequiredService<GameServerUpdater>();
        LobbyFrameHandlers lobbyHandlers = scope.ServiceProvider.GetRequiredService<LobbyFrameHandlers>();

        MessageFrameHandler frameHandler = new(NullLogger<MessageFrameHandler>.Instance);
        lobbyHandlers.RegisterHandlers(frameHandler);

        RecordingClient humanA = new(11, 3001, "RoatanHost");
        RecordingClient humanB = new(12, 3002, "RoatanGuest");
        clientManager.HandleNewClient(humanA);
        clientManager.HandleNewClient(humanB);

        Lobby lobby = lobbyManager.CreateLobby(
            humanA,
            maxNumberOfPlayer: 4,
            lobbyPublic: true,
            name: $"Launch {format}",
            tableStyle: TableStyle.DRAW,
            matchFormat: format,
            botSpeedMode: BotSpeedMode.Fast);
        lobbyManager.AddPlayerToLobby(humanB, lobby.Id);
        Assert.NotNull(lobbyManager.AddBotToLobby(humanA, lobby.Id, 2, "Expert"));
        Assert.NotNull(lobbyManager.AddBotToLobby(humanA, lobby.Id, 3, "Expert"));

        lobbyManager.ReadyPlayerStateChange(humanA, lobby.Id);
        lobbyManager.ReadyPlayerStateChange(humanB, lobby.Id);

        humanA.SentFrames.Clear();
        humanB.SentFrames.Clear();

        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), humanA);

        Game? game = gameManager.GetForClient(humanA);
        Assert.NotNull(game);
        Assert.True(game!.HasDealtOpeningHand);
        Assert.Equal(MatchPhase.PLAYING, game.Phase);
        Assert.Single(game.MoveHistory.MoveHistory);
        Assert.True(game.PlayerTurnTimer.HasStarted);
        Assert.True(game.IsInOpeningPresentationWindow);

        // Verify initial SyncMatchStatePush and DominoDistribution carry the 3.5s opening presentation window
        RejoinMatchSnapshotDto startSnap = humanA.SentFrames
            .Last(f => f.CommandType == FrameCommandType.SyncMatchState)
            .GetObjectFromMessage<RejoinMatchSnapshotDto>();
        Assert.Equal(Game.OpeningPresentationDelayMs, startSnap.PresentationDelayMs);
        Assert.True(startSnap.DealPresentationRemainingMs > 2500);
        Assert.NotNull(startSnap.RoundStartTimestampUtc);

        // Hold any follow-up bot turn while the 3.5s presentation window is still active
        long initialTurnPlayerId = game.PlayerPlaying.Id;
        await updater.UpdateAsync(TimeSpan.FromSeconds(1.0));
        Assert.True(game.IsInOpeningPresentationWindow);
        Assert.Equal(initialTurnPlayerId, game.PlayerPlaying.Id);

        // Finish the presentation window cleanly
        await updater.UpdateAsync(TimeSpan.FromSeconds(Game.OpeningPresentationDelaySeconds));
        Assert.False(game.IsInOpeningPresentationWindow);

        // If the turn immediately following the opening pose belongs to a bot, GameServerUpdater MUST advance it at Relaxed pacing without any human input!
        Assert.Equal(BotSpeedMode.Relaxed, game.BotSpeedMode);
        int safetySteps = 0;
        while (game.PlayerPlaying.IsBotControlled && safetySteps < 4)
        {
            long activeBotId = game.PlayerPlaying.Id;
            await updater.UpdateAsync(TimeSpan.FromSeconds(3.6));
            Assert.NotEqual(activeBotId, game.PlayerPlaying.Id);
            safetySteps++;
        }

        // Control reaches a human seat cleanly (with valid PossibleMoves / turn notification)
        Assert.False(game.PlayerPlaying.IsBotControlled);
        Assert.Contains(humanA.SentFrames, f => f.CommandType == FrameCommandType.DominoDistribution);
        Assert.Contains(humanB.SentFrames, f => f.CommandType == FrameCommandType.DominoDistribution);
        Assert.Contains(humanA.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);
        Assert.Contains(humanB.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);
    }

    // ==================== 2. COMPETITIVE PARTNER-AWARE ("PADNA") BOT AI ====================

    [Fact]
    public void Competitive2v2Bot_ProtectsPartnersRecentlyPlayedEnd_EvenWhenLegacyDifficultyWasNovice()
    {
        List<GamePlayer> players = Create2v2PlayersWithBots();
        Game game = new(301, players, GameMode.Ranked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 5, isTeam2v2: true);
        while (!game.Stack.IsEmpty()) game.Stack.Draw();

        // Seat 0 (HumanSouth) and Seat 2 (BotNorthPadna, tagged Novice) are Team 0 (Partners!)
        // Seat 1 (BotEast) and Seat 3 (HumanWest) are Team 1 (Opponents)
        GamePlayer partner = players[0];
        GamePlayer botEast = players[1];
        GamePlayer botPadna = players[2];
        GamePlayer oppWest = players[3];

        partner.Hand.AddRange([new Domino(3, 3), new Domino(3, 5), new Domino(5, 6), new Domino(5, 0)]);
        oppWest.Hand.AddRange([new Domino(3, 4), new Domino(2, 4), new Domino(0, 1)]);
        botPadna.Hand.AddRange([new Domino(5, 2), new Domino(3, 1), new Domino(1, 0), new Domino(2, 6)]);
        botEast.Hand.AddRange([new Domino(4, 6), new Domino(0, 2), new Domino(1, 4)]);

        // Opening pose: Partner (Seat 0) poses [3|3] -> ends (3, 3)
        game.PlaceFirstDomino();
        Assert.Equal(partner.Id, game.PlayerPlaying.Id);

        // Advance counter-clockwise: Seat 0 -> Seat 3 (OppWest) -> Seat 2 (BotPadna) -> Seat 1 (BotEast) -> Seat 0 (Partner)
        game.NextTurn(); // Seat 3 (OppWest)
        Assert.Equal(oppWest.Id, game.PlayerPlaying.Id);
        // OppWest plays [3|4] on branch 1 -> ends (3, 4)
        GameMove oppMove = game.GetPlayerPossibleMoves(oppWest).First(m => m.Domino.Side1 == 3 && m.Domino.Side2 == 4);
        Assert.True(game.PlaceDomino(oppMove));
        game.NextTurn(); // Seat 2 (BotPadna)
        game.NextTurn(); // Seat 1 (BotEast)
        game.NextTurn(); // Seat 0 (Partner)

        // Partner plays [3|5] on the 3 end -> board ends are now (5, 4)! Partner signaled strong 5s!
        GameMove partnerMove = game.GetPlayerPossibleMoves(partner).First(m => m.Domino.Side1 == 3 && m.Domino.Side2 == 5);
        Assert.True(game.PlaceDomino(partnerMove));
        game.NextTurn(); // Seat 3 (OppWest)
        // OppWest plays [2|4] on the 4 end -> board ends are now (5, 2)!
        GameMove oppMove2 = game.GetPlayerPossibleMoves(oppWest).First(m => m.Domino.Side1 == 2 && m.Domino.Side2 == 4);
        Assert.True(game.PlaceDomino(oppMove2));
        game.NextTurn(); // Seat 2 (BotPadna)'s turn!

        // Reset BotPadna's hand to a crisp tactical choice on board ends (5, 2):
        // Option A: [5|6] (11 pips!) -> KILLS Partner's freshly played 5 end!
        // Option B: [2|1] (3 pips)   -> Plays on Opponent's 2 end and KEEPS Partner's 5 end alive!
        botPadna.Hand.Clear();
        botPadna.Hand.AddRange([new Domino(5, 6), new Domino(2, 1), new Domino(1, 0)]);

        List<GameMove> legalMoves = game.GetPlayerPossibleMoves(botPadna);
        GameMove chosen = game.ChooseOnlineBotMove(botPadna, legalMoves);

        // Competitive partner-aware bot MUST protect Partner's 5 end by playing [2|1] instead of greedily dumping [5|6]!
        Assert.Equal(2, chosen.Domino.Side1);
        Assert.Equal(1, chosen.Domino.Side2);
        Assert.Equal(2, chosen.InnerPip);
    }

    [Fact]
    public void Competitive2v2Bot_RescuesPartnerFromKnownVoidEnd_InsteadOfLeavingPartnerDoubleVoid()
    {
        List<GamePlayer> players = Create2v2PlayersWithBots();
        Game game = new(302, players, GameMode.Ranked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 8, isTeam2v2: true);
        while (!game.Stack.IsEmpty()) game.Stack.Draw();

        GamePlayer partner = players[0];
        GamePlayer botEast = players[1];
        GamePlayer botPadna = players[2];
        GamePlayer oppWest = players[3];

        partner.Hand.AddRange([new Domino(1, 2), new Domino(1, 3), new Domino(2, 3)]); // Void on 6 and 4!
        oppWest.Hand.AddRange([new Domino(6, 6), new Domino(6, 4), new Domino(0, 5)]);
        botPadna.Hand.AddRange([new Domino(4, 1), new Domino(6, 4), new Domino(1, 5)]);
        botEast.Hand.AddRange([new Domino(0, 3), new Domino(2, 5)]);

        // OppWest poses [6|6]
        game.PlaceFirstDomino();
        game.NextTurn(); // Seat 2 (BotPadna)
        game.NextTurn(); // Seat 1 (BotEast)
        game.NextTurn(); // Seat 0 (Partner) -> Partner cannot match 6 -> PASSES! (Bot records Partner void on 6)
        Assert.True(game.PassTurn(partner.Id));
        Assert.True(game.BotMemory.IsKnownVoid(partner.Id, 6));

        // Now Seat 3 (OppWest) plays [6|4] -> board ends are (6, 4)
        GameMove oppSixFour = game.GetPlayerPossibleMoves(oppWest).First(m => m.Domino.Side1 == 6 && m.Domino.Side2 == 4);
        Assert.True(game.PlaceDomino(oppSixFour));
        game.NextTurn(); // Seat 2 (BotPadna)
        game.NextTurn(); // Seat 1 (BotEast)
        game.NextTurn(); // Seat 0 (Partner) -> Partner cannot match (6, 4) -> PASSES! (Bot records Partner void on 6 & 4!)
        Assert.True(game.PassTurn(partner.Id));
        Assert.True(game.BotMemory.IsKnownVoid(partner.Id, 4));

        // Skip back to BotPadna (Seat 2) on ends (6, 4):
        game.NextTurn(); // Seat 2 (BotPadna)
        Assert.Equal(botPadna.Id, game.PlayerPlaying.Id);

        // Give BotPadna two choices on (6, 4):
        // Option A: [6|4] (10 pips) -> leaves (4, 4) or (6, 6): BOTH ends are Partner's known voids!
        // Option B: [4|1] (5 pips)  -> covers void 4 and opens 1 (rescuing Partner!)
        botPadna.Hand.Clear();
        botPadna.Hand.AddRange([new Domino(6, 4), new Domino(4, 1), new Domino(1, 5)]);

        GameMove chosen = game.ChooseOnlineBotMove(botPadna, game.GetPlayerPossibleMoves(botPadna));

        Assert.Equal(4, chosen.Domino.Side1);
        Assert.Equal(1, chosen.Domino.Side2);
        Assert.Equal(1, chosen.OuterPip);
    }

    [Fact]
    public void Competitive2v2Bot_AvoidsSelfLosingBoardLock_AndTakesWinningBoardLock()
    {
        // Scenario A: Locking the board when bot's team holds HEAVY pips -> MUST AVOID LOCK!
        List<GamePlayer> losingPlayers = Create2v2PlayersWithBots();
        Game losingGame = BuildNearlyLocked2v2Game(
            losingPlayers,
            botExtraTiles: [new Domino(6, 5), new Domino(6, 4), new Domino(5, 4)], // 30 pips!
            partnerTileCount: 3,
            oppTileCountEach: 1);

        GamePlayer losingBot = losingPlayers[2];
        GameMove chosenAvoidLock = losingGame.ChooseOnlineBotMove(losingBot, losingGame.GetPlayerPossibleMoves(losingBot));

        // Playing [2|4] on branch 1 (InnerPip=4, OuterPip=2) would make ends (2, 2) with all 7 twos exhausted -> LOCKS board!
        // Bot MUST refuse that self-losing lock (either opening (4, 4) on branch 0 or playing [4|5] to open 5).
        Assert.False(
            chosenAvoidLock.BranchSide == 1 && chosenAvoidLock.OuterPip == 2,
            $"Heavy-pip bot should avoid locking the board to (2, 2), but chose {chosenAvoidLock}");

        // Scenario B: Locking the board when bot's team holds VERY LOW pips -> MUST TAKE WINNING LOCK!
        List<GamePlayer> winningPlayers = Create2v2PlayersWithBots();
        Game winningGame = BuildNearlyLocked2v2Game(
            winningPlayers,
            botExtraTiles: [new Domino(0, 1)], // Only 1 pip left!
            partnerTileCount: 1,
            oppTileCountEach: 4);

        GamePlayer winningBot = winningPlayers[2];
        GameMove chosenTakeLock = winningGame.ChooseOnlineBotMove(winningBot, winningGame.GetPlayerPossibleMoves(winningBot));

        // Locking with [2|4] on branch 1 (OuterPip=2 -> ends 2-2) when holding only 1 pip against 4-tile opponents wins Cerrado!
        Assert.Equal(2, chosenTakeLock.Domino.Side1);
        Assert.Equal(4, chosenTakeLock.Domino.Side2);
        Assert.Equal(1, chosenTakeLock.BranchSide);
        Assert.Equal(2, chosenTakeLock.OuterPip);
    }

    /// <summary>
    /// Builds a clean 2v2 BLOCK board with empty boneyard where 6 of the 7 "2" tiles are already played,
    /// board ends are (2, 4), and Seat 2 (Bot) holds [2|4] (locks the board to 2-2!) and [4|5] (keeps board open).
    /// </summary>
    private static Game BuildNearlyLocked2v2Game(
        List<GamePlayer> players,
        List<Domino> botExtraTiles,
        int partnerTileCount,
        int oppTileCountEach)
    {
        Game game = new(303, players, GameMode.Ranked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 11, isTeam2v2: true);
        while (!game.Stack.IsEmpty()) game.Stack.Draw();

        // Play a valid chain containing 6 of the 7 "2" tiles:
        // [2|2] -> [2|0] -> [0|1] -> [1|2] -> [2|3] -> [3|5] -> [5|2] -> [2|6] -> [6|4]
        // That leaves open ends: Left = 2 (from [2|2] untouched? Wait: let's chain cleanly on branch 1 so branch 0 stays 2 and branch 1 ends at 4!)
        // Wait: Place [2|2] (ends: 2, 2), then on branch 1 play:
        // [2|0] -> [0|1] -> [1|2] -> [2|3] -> [3|5] -> [5|2] -> [2|6] -> [6|4]
        // Count of "2" tiles on board: [2|2], [2|0], [1|2], [2|3], [5|2], [2|6] = 6 tiles!
        // Open ends: branch 0 = 2, branch 1 = 4!
        // The 7th "2" tile is [2|4] held by Seat 2 (bot)!
        Domino[] setupSequence =
        [
            new(2, 2),
            new(0, 2),
            new(0, 1),
            new(1, 2),
            new(2, 3),
            new(3, 5),
            new(2, 5),
            new(2, 6),
            new(4, 6)
        ];

        // Put opening [2|2] in Seat 0 and pose it
        players[0].Hand.Add(setupSequence[0]);
        game.PlaceFirstDomino(); // Seat 0 poses [2|2], open ends (2, 2)

        // Play remaining 8 tiles sequentially along branch 1 so branch 0 stays 2 and branch 1 ends on 4
        for (int i = 1; i < setupSequence.Length; i++)
        {
            game.NextTurn();
            GamePlayer cur = game.PlayerPlaying;
            cur.Hand.Add(setupSequence[i]);
            GameMove moveOnBranch1 = game.GetPlayerPossibleMoves(cur)
                .First(m => m.BranchSide == 1 && m.Domino.Side1 == setupSequence[i].Side1 && m.Domino.Side2 == setupSequence[i].Side2);
            Assert.True(game.PlaceDomino(moveOnBranch1));
        }

        // Advance turn to Seat 2 (Bot)
        while (game.PlayerPlaying.Id != players[2].Id)
        {
            game.NextTurn();
        }

        // Clear all hands and populate exact target hands (none containing 2 except bot's [2|4])
        foreach (GamePlayer p in players) p.Hand.Clear();

        Domino[] fillerPool =
        [
            new(0, 0), new(1, 1), new(3, 3), new(4, 4), new(5, 5), new(6, 6),
            new(0, 3), new(0, 4), new(0, 5), new(0, 6), new(1, 3), new(1, 4), new(1, 5), new(1, 6), new(3, 4), new(3, 6)
        ];
        int poolIdx = 0;

        for (int i = 0; i < partnerTileCount; i++) players[0].Hand.Add(fillerPool[poolIdx++]);
        for (int i = 0; i < oppTileCountEach; i++) players[1].Hand.Add(fillerPool[poolIdx++]);
        for (int i = 0; i < oppTileCountEach; i++) players[3].Hand.Add(fillerPool[poolIdx++]);

        // Bot (Seat 2) holds locking move [2|4], non-locking move [4|5], plus extra tiles
        players[2].Hand.Add(new Domino(2, 4));
        players[2].Hand.Add(new Domino(4, 5));
        players[2].Hand.AddRange(botExtraTiles);

        (int Left, int Right)? ends = game.GetOpenEnds();
        Assert.NotNull(ends);
        Assert.Equal(2, ends!.Value.Left);
        Assert.Equal(4, ends.Value.Right);

        return game;
    }
}
