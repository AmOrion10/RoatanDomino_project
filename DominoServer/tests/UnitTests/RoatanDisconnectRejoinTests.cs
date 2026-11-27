using Application;
using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Commands.User;
using Application.Messages.Queries.Game;

using CommonTests.Fixtures;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Infrastructure;
using Infrastructure.Database;
using Infrastructure.Database.Entities;
using Infrastructure.Services;
using Infrastructure.Services.FrameHandlers;
using Infrastructure.Services.Managers;
using Infrastructure.Services.ServerUpdate;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace UnitTests;

public class RoatanDisconnectRejoinTests
{
    private static List<GamePlayer> CreatePlayers(int count)
    {
        List<GamePlayer> players = [];
        for (int i = 1; i <= count; i++)
        {
            players.Add(new GamePlayer(new User(string.Empty, $"Player{i}"))
            {
                Id = i,
                Score = 1000,
                Elo = 1000
            });
        }
        return players;
    }

    private static ServiceProvider BuildServerProvider(string dbName)
    {
        ServiceCollection services = [];
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = $"InMemory:{dbName}-{Guid.NewGuid():N}"
            })
            .Build();
        services.AddLogging();
        services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        services.AddInfrastructure(config);
        services.AddApplication();
        return services.BuildServiceProvider();
    }

    private static async Task<ClientMock> SeedAndConnectClientAsync(
        ApplicationDbContext db,
        IClientManager clientManager,
        ITokenManager tokenManager,
        int clientId,
        string username,
        int elo = 1000)
    {
        UserEntity entity = new()
        {
            Login = username,
            Email = $"{username.ToLowerInvariant()}@roatan.test",
            Password = "Password1!",
            Birthdate = new DateOnly(1995, 5, 1),
            DateSignup = DateTime.UtcNow,
            Elo = elo
        };
        db.Users.Add(entity);
        await db.SaveChangesAsync();

        ClientMock client = new(clientId)
        {
            IsLoggedIn = true,
            User = entity.ToDomainEntity()
        };
        clientManager.HandleNewClient(client);
        tokenManager.GenerateTokenForClient(client);
        return client;
    }

    [Fact]
    public void SocketDrop_MarksSeatDisconnectedWith60sGraceWindow_WithoutAbortingMatch()
    {
        List<GamePlayer> players = CreatePlayers(4);
        Game game = new(501, players, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 42);
        game.DistributeDominoes();
        game.PlaceFirstDomino();

        string token = players[0].ReconnectToken;
        Assert.False(string.IsNullOrWhiteSpace(token));

        bool marked = game.MarkPlayerDisconnected(players[0].Id);
        Assert.True(marked);
        Assert.Equal(4, game.Players.Count); // Seat NOT removed
        Assert.False(game.IsMatchOver);       // Match NOT aborted
        Assert.True(players[0].IsDisconnected);
        Assert.False(players[0].IsPermanentlyBot);
        Assert.Equal(60.0, players[0].DisconnectGraceRemainingSeconds);

        // Rejoinable within 60s grace window
        Assert.True(game.CanPlayerRejoin(players[0].Id, token, out int remSec));
        Assert.Equal(60, remSec);
        Assert.True(game.CanPlayerRejoinByUserId(players[0].Id, out int remById));
        Assert.Equal(60, remById);
    }

    [Fact]
    public void DisconnectedSeat_StillPlaysViaTurnTimeoutAndBotTakeover_ZeroFreeze()
    {
        List<GamePlayer> players = CreatePlayers(2);
        Game game = new(502, players, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.TWO_BEST, seed: 10);
        game.DistributeDominoes();

        players[0].Hand.Clear();
        players[1].Hand.Clear();
        players[0].Hand.Add(new Domino(6, 6));
        players[0].Hand.Add(new Domino(5, 4));
        players[1].Hand.Add(new Domino(6, 5));
        players[1].Hand.Add(new Domino(4, 3));

        game.PlaceFirstDomino(); // Player 1 poses [6|6]
        game.NextTurn();         // Player 2 turn

        // Player 2 drops internet during their turn
        Assert.True(game.MarkPlayerDisconnected(players[1].Id));
        Assert.True(players[1].IsDisconnected);
        Assert.True(game.IsCurrentPlayerTurnPausedForReconnect());

        // Direct auto-play helper still works cleanly without freezing
        var autoResult = game.ExecuteTimeoutAutoPlay(players[1].Id);
        Assert.True(autoResult.PlayedTile);
        Assert.Equal(players[0].Id, game.PlayerPlaying.Id);
        Assert.Equal(1, players[1].ConsecutiveAutoPlays);
    }

    [Fact]
    public void RejoinWithin60Seconds_RestoresControl_ClearsDisconnectedAndBotFlags_AndBuildsFullSnapshot()
    {
        List<GamePlayer> players = CreatePlayers(4);
        Game game = new(503, players, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 77, oneOnePlayoff: true)
        {
            LobbyId = 900,
            MatchTitle = "West End Six-Lov"
        };
        game.DistributeDominoes();
        game.PlaceFirstDomino();

        GamePlayer target = players[0];
        string token = target.ReconnectToken;

        // Player drops and stays away for 25 seconds (35s remaining out of 60s)
        game.MarkPlayerDisconnected(target.Id);
        target.IsBotControlled = true;
        target.ConsecutiveAutoPlays = 3;

        var tick = game.TickDisconnectGraceTimers(25.0);
        Assert.Empty(tick.PermanentlyConvertedPlayerIds);
        Assert.False(tick.ShouldCloseRoom);

        // CheckActiveMatch sees 35s remaining
        Assert.True(game.CanPlayerRejoin(target.Id, token, out int remSec));
        Assert.Equal(35, remSec);

        // Wrong token rejected
        Assert.False(game.CanPlayerRejoin(target.Id, "bad-token", out _));
        Assert.False(game.RejoinPlayer(target.Id, "bad-token"));

        // Valid RejoinMatch clears Disconnected & IsBotControlled & strikes
        Assert.True(game.RejoinPlayer(target.Id, token));
        Assert.False(target.IsDisconnected);
        Assert.False(target.IsBotControlled);
        Assert.Equal(0, target.ConsecutiveAutoPlays);

        // Full live board snapshot includes board tiles, hand, format, table style, scores, current turn
        var snapshotResp = DtoBuilder.GetRejoinMatchSnapshotDto(game, target, Guid.NewGuid());
        Assert.True(snapshotResp.OkResult);
        RejoinMatchSnapshotDto snap = snapshotResp.Object;
        Assert.Equal(503, snap.MatchId);
        Assert.Equal(900, snap.LobbyId);
        Assert.Equal(MatchFormat.SIX_LOV, snap.MatchFormat);
        Assert.Equal(TableStyle.BLOCK, snap.TableStyle);
        Assert.True(snap.OneOnePlayoff);
        Assert.NotEmpty(snap.BoardMoves);
        Assert.Equal(target.Hand.Count, snap.Hand.Count);
        Assert.Equal(game.PlayerPlaying.Id, snap.CurrentTurnPlayerId);
        Assert.Equal(4, snap.Players.Count);
    }

    [Fact]
    public void GraceTimerExpiry_ClosesRoomWhenAllHumansTimeout_AndKeepsMatchAliveWhenTwoHumansRemain()
    {
        // 3-human match: P1 times out after 60s -> P2 & P3 still active (2 humans >= 2), match stays live!
        List<GamePlayer> players = CreatePlayers(3);
        Game game = new(504, players, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.CUT_THROAT, seed: 88);
        game.DistributeDominoes();
        game.PlaceFirstDomino();

        string p1Token = players[0].ReconnectToken;
        game.MarkPlayerDisconnected(players[0].Id);
        var tick1 = game.TickDisconnectGraceTimersWithForfeit(60.0);
        Assert.Contains(players[0].Id, tick1.PermanentlyConvertedPlayerIds);
        Assert.False(tick1.ShouldCloseRoom);
        Assert.Null(tick1.ForfeitResult);
        Assert.False(game.IsMatchOver);
        Assert.True(players[0].IsPermanentlyBot);
        Assert.False(game.CanPlayerRejoin(players[0].Id, p1Token, out _));
        Assert.False(game.ReclaimManualControl(players[0].Id));

        // Now BOTH remaining humans disconnect and time out -> 0 humans left -> room closes!
        game.MarkPlayerDisconnected(players[1].Id);
        game.MarkPlayerDisconnected(players[2].Id);
        var tick2 = game.TickDisconnectGraceTimersWithForfeit(60.0);
        Assert.True(tick2.ShouldCloseRoom);
        Assert.True(game.AreAllHumanSeatsTimedOut());
    }

    [Fact]
    public void AbandonDisconnectedSeat_ImmediatelyConvertsSeatToPermanentBot()
    {
        List<GamePlayer> players = CreatePlayers(3);
        Game game = new(505, players, GameMode.UnRanked, TableStyle.DRAW, MatchFormat.CUT_THROAT, seed: 99);
        game.DistributeDominoes();
        game.PlaceFirstDomino();

        string token = players[0].ReconnectToken;
        game.MarkPlayerDisconnected(players[0].Id);

        Assert.True(game.AbandonDisconnectedSeat(players[0].Id, token));
        Assert.True(players[0].IsPermanentlyBot);
        Assert.True(players[0].IsBotControlled);
        Assert.False(game.CanPlayerRejoin(players[0].Id, token, out _));
        Assert.False(game.AreAllHumanSeatsTimedOut());
    }

    [Fact]
    public async Task MandatoryReadyGate_RefusesStartAndEmitsTargetedReadyPrompt_UntilAllSeatedHumansReadyUp()
    {
        using ServiceProvider provider = BuildServerProvider(nameof(MandatoryReadyGate_RefusesStartAndEmitsTargetedReadyPrompt_UntilAllSeatedHumansReadyUp));
        ILobbyManager lobbyManager = provider.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = provider.GetRequiredService<IGameManager>();
        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();
        IMessageFrameHandler frameHandler = provider.GetRequiredService<IMessageFrameHandler>();

        using IServiceScope scope = provider.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        ClientMock host = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 1, "ReadyHost");
        ClientMock guest = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 2, "UnreadyGuest");

        LobbyFrameHandlers lobbyHandlers = scope.ServiceProvider.GetRequiredService<LobbyFrameHandlers>();
        lobbyHandlers.RegisterHandlers(frameHandler);

        Lobby table = lobbyManager.CreateLobby(host, 2, true, "Ready Gate Table", tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(guest, table.Id);
        Assert.True(table.IsFull());

        // Host clicks Ready, Guest is still IsReady == false -> countdown MUST NOT start, Guest gets targeted LobbyReadyPrompt
        host.FramesSended.Clear();
        guest.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyLobbyFrame(), host);

        Assert.False(table.Timer.HasStarted);
        Assert.Equal(ITimerManager.LobbyTimerCanceled, table.Timer.Duration);
        Assert.Contains(guest.FramesSended.SelectMany(nf => nf.Frames), f =>
            f.CommandType == FrameCommandType.LobbyReadyPrompt &&
            f.GetObjectFromMessage<LobbyReadyPromptDto>().UnreadyPlayerIds.Contains(guest.User!.Id));
        Assert.DoesNotContain(host.FramesSended.SelectMany(nf => nf.Frames), f => f.CommandType == FrameCommandType.LobbyReadyPrompt);

        // Host attempts StartTableMatch while Guest has IsReady == false -> REFUSED, room stays in lobby, Guest prompted again
        host.FramesSended.Clear();
        guest.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), host);

        ResponseDto startFail = host.FramesSended
            .SelectMany(nf => nf.Frames)
            .Where(f => f.SubCommandType == FrameCommandType.StartTableMatch)
            .Select(f => f.GetObjectFromMessage<ResponseDto>())
            .Last();
        Assert.False(startFail.OkResult);
        Assert.Contains("UnreadyGuest", startFail.ErrorMessage);
        Assert.Null(gameManager.GetById(table.Id));
        Assert.NotNull(lobbyManager.GetLobbyById(table.Id));

        LobbyDto tableState = host.FramesSended
            .SelectMany(nf => nf.Frames)
            .Where(f => f.CommandType == FrameCommandType.TableStateUpdated)
            .Select(f => f.GetObjectFromMessage<LobbyDto>())
            .Last();
        Assert.False(tableState.AllHumansReady);
        Assert.Contains(guest.User!.Id, tableState.UnreadyHumanIds);
        Assert.Contains("UnreadyGuest", tableState.UnreadyHumanNames);

        MessageFrame? promptFrame = guest.FramesSended.SelectMany(nf => nf.Frames).FirstOrDefault(f => f.CommandType == FrameCommandType.LobbyReadyPrompt);
        Assert.NotNull(promptFrame);
        Assert.Contains("Hit Ready to Start!", promptFrame!.GetObjectFromMessage<LobbyReadyPromptDto>().Message);

        // Guest clicks Ready -> countdown starts; then Guest un-readies -> countdown cancels IMMEDIATELY!
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyLobbyFrame(), guest);
        Assert.True(table.Timer.HasStarted);
        Assert.Equal(ITimerManager.LobbyTimerAllReady, table.Timer.Duration);

        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyLobbyFrame(), guest); // Un-ready!
        Assert.False(table.Timer.HasStarted);
        Assert.Equal(ITimerManager.LobbyTimerCanceled, table.Timer.Duration);

        // Guest clicks Ready again -> all seated humans ready -> StartTableMatch succeeds!
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyLobbyFrame(), guest);
        host.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), host);

        ResponseDto startOk = host.FramesSended
            .SelectMany(nf => nf.Frames)
            .Where(f => f.SubCommandType == FrameCommandType.StartTableMatch)
            .Select(f => f.GetObjectFromMessage<ResponseDto>())
            .Last();
        Assert.True(startOk.OkResult);
        Assert.NotNull(gameManager.GetById(table.Id));
    }

    [Fact]
    public async Task DisconnectedHumanWithin60s_SeesCanRejoinPlay_PausesTurn_RestoresExactSeatAndHand_AndAvoidsPenalty()
    {
        using ServiceProvider provider = BuildServerProvider(nameof(DisconnectedHumanWithin60s_SeesCanRejoinPlay_PausesTurn_RestoresExactSeatAndHand_AndAvoidsPenalty));
        ILobbyManager lobbyManager = provider.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = provider.GetRequiredService<IGameManager>();
        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();
        IMessageFrameHandler frameHandler = provider.GetRequiredService<IMessageFrameHandler>();

        using IServiceScope scope = provider.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();
        ClientMock p1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 10, "StayHuman", elo: 1100);
        ClientMock p2 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 11, "DropHuman", elo: 1050);

        LobbyFrameHandlers lobbyHandlers = scope.ServiceProvider.GetRequiredService<LobbyFrameHandlers>();
        GameFrameHandlers gameHandlers = scope.ServiceProvider.GetRequiredService<GameFrameHandlers>();
        lobbyHandlers.RegisterHandlers(frameHandler);
        gameHandlers.RegisterHandlers(frameHandler);

        Lobby table = lobbyManager.CreateLobby(p1, 2, true, "Rejoin 60s Match", tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(p2, table.Id);
        gameManager.CreateGameFromLobby(table, seed: 42);
        lobbyManager.DeleteLobby(table.Id);

        Game game = gameManager.GetById(table.Id)!;
        game.DistributeDominoes();
        game.PlaceFirstDomino();
        if (game.PlayerPlaying.Id != p2.User!.Id) game.NextTurn();
        gameManager.StartTimerPlayerTurn(game.Id);
        int turnDurationBeforeDisconnect = game.PlayerTurnTimer.Duration;
        List<(int, int)> originalP2Hand = game.Players.First(p => p.Id == p2.User!.Id).Hand.Select(d => (d.Side1, d.Side2)).ToList();

        // Player 2 accidentally leaves / disconnects -> seat held in 60s grace window, NO -15 Elo penalty
        await frameHandler.HandleAsync(MessageFrameBuilder.LeaveGameFrame(), p2);

        GamePlayer p2Seat = game.Players.First(p => p.Id == p2.User!.Id);
        Assert.True(p2Seat.IsDisconnected);
        Assert.Equal(60.0, p2Seat.DisconnectGraceRemainingSeconds);
        Assert.Equal(1050, (await db.Users.FirstAsync(u => u.Id == p2.User.Id)).Elo);
        Assert.Equal(0, (await db.Users.FirstAsync(u => u.Id == p2.User.Id)).AbandonedMatches);

        // Turn timer MUST pause while P2 is disconnected inside the 60s window
        List<int> expiredTurns = await dispatcher.Dispatch(new UpdatePlayerTurnGameTimerCommand(10));
        Assert.Empty(expiredTurns);
        Assert.Equal(turnDurationBeforeDisconnect, game.PlayerTurnTimer.Duration);

        // Advance 25 seconds (35s remaining inside 60s window)
        GameServerUpdater updater = scope.ServiceProvider.GetRequiredService<GameServerUpdater>();
        await updater.ProcessDisconnectGraceTimersAsync(25.0);

        // Lobby / active match payload MUST flag CanRejoin = true (PLAY) with RejoinSecondsRemaining = 35 for P2,
        // and CanRejoin = false (SPECTATE) for an unrelated viewer!
        p2.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.GetAllLobbyFrame(), p2);
        LobbiesInfoDto p2Lobbies = p2.FramesSended
            .SelectMany(nf => nf.Frames)
            .First(f => f.SubCommandType == FrameCommandType.GetAllLobbies)
            .GetObjectFromMessage<ResponseObjectDto<LobbiesInfoDto>>().Object;
        LobbyInfoDto p2LiveMatch = p2Lobbies.Lobbies.Single(l => l.Id == game.Id);
        Assert.True(p2LiveMatch.IsInProgress);
        Assert.True(p2LiveMatch.CanRejoin);
        Assert.Equal(35, p2LiveMatch.RejoinSecondsRemaining);

        // P2 clicks PLAY (authenticated RejoinMatch without needing saved token) -> reclaims exact seat, hand, and turn state!
        p2.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.RejoinMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = game.Id,
            PlayerId = p2.User.Id
        }), p2);

        ResponseObjectDto<RejoinMatchSnapshotDto> rejoinResp = p2.FramesSended
            .SelectMany(nf => nf.Frames)
            .First(f => f.SubCommandType == FrameCommandType.RejoinMatch)
            .GetObjectFromMessage<ResponseObjectDto<RejoinMatchSnapshotDto>>();
        Assert.True(rejoinResp.OkResult);
        Assert.Equal(game.Id, rejoinResp.Object.MatchId);
        Assert.Equal(p2.User.Id, rejoinResp.Object.PlayerId);
        Assert.Equal(p2.User.Id, rejoinResp.Object.CurrentTurnPlayerId);
        Assert.Equal(originalP2Hand, rejoinResp.Object.Hand.Select(d => (d.Side1, d.Side2)).ToList());
        Assert.False(p2Seat.IsDisconnected);
        Assert.Equal(0.0, p2Seat.DisconnectGraceRemainingSeconds);
        Assert.Null(game.SingleHumanGraceRemainingSeconds);

        // Zero abandonment penalty applied!
        UserEntity p2DbAfter = await db.Users.FirstAsync(u => u.Id == p2.User.Id);
        Assert.Equal(1050, p2DbAfter.Elo);
        Assert.Equal(0, p2DbAfter.AbandonedMatches);
    }

    [Fact]
    public async Task SingleRemainingHuman_AutoStopsMatchAfter60s_AwardsWinAndEloToRemainingHuman_AndPenalizesLeaver()
    {
        using ServiceProvider provider = BuildServerProvider(nameof(SingleRemainingHuman_AutoStopsMatchAfter60s_AwardsWinAndEloToRemainingHuman_AndPenalizesLeaver));
        ILobbyManager lobbyManager = provider.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = provider.GetRequiredService<IGameManager>();
        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();

        using IServiceScope scope = provider.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        GameServerUpdater updater = scope.ServiceProvider.GetRequiredService<GameServerUpdater>();

        ClientMock winnerClient = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 20, "SoleSurvivor", elo: 1200);
        ClientMock leaverClient = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 21, "DisconnectedFoe", elo: 1200);

        Lobby table = lobbyManager.CreateLobby(winnerClient, 2, true, "1v1 Grace Forfeit", tableStyle: TableStyle.DRAW, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(leaverClient, table.Id);
        gameManager.CreateGameFromLobby(table, seed: 123);
        lobbyManager.DeleteLobby(table.Id);

        Game game = gameManager.GetById(table.Id)!;
        game.DistributeDominoes();
        game.PlaceFirstDomino();

        // Leaver disconnects -> only 1 real human (SoleSurvivor) remains
        Assert.True(game.MarkPlayerDisconnected(leaverClient.User!.Id));
        Assert.Equal(60.0, game.SingleHumanGraceRemainingSeconds);

        // After 59s, match is STILL running (grace window not yet expired)
        await updater.ProcessDisconnectGraceTimersAsync(59.0);
        Assert.False(game.IsMatchOver);
        Assert.NotNull(gameManager.GetById(game.Id));

        // 1 more second (total 60s) -> match immediately stops, SoleSurvivor wins + gains Elo/stats, leaver gets -15 Elo + AbandonedMatches=1!
        winnerClient.FramesSended.Clear();
        await updater.ProcessDisconnectGraceTimersAsync(1.0);

        Assert.True(game.IsMatchOver);
        Assert.Equal(winnerClient.User!.Id, game.MatchWinner!.Id);
        Assert.Equal(MatchForfeitReason.InsufficientHumans, game.ForfeitOutcome!.Reason);
        Assert.Null(gameManager.GetById(game.Id)); // Match removed from active games

        // Verify EndGame + MatchEloBreakdown sent to remaining human
        List<MessageFrame> winnerFrames = winnerClient.FramesSended.SelectMany(nf => nf.Frames).ToList();
        EndGameDto endDto = winnerFrames.First(f => f.CommandType == FrameCommandType.EndGame).GetObjectFromMessage<EndGameDto>();
        Assert.True(endDto.NormalFinish);
        Assert.True(endDto.MatchOver);
        Assert.Equal(winnerClient.User.Id, endDto.Rankings[0].Id);
        Assert.False(string.IsNullOrWhiteSpace(endDto.ForfeitReason));
        Assert.Contains(winnerFrames, f => f.CommandType == FrameCommandType.MatchEloBreakdown);

        // Verify persisted DB Elo, Wins/Losses, and Leaderboard activity credit (query via AsNoTracking to bypass test scope tracking cache)
        UserEntity winnerDb = await db.Users.AsNoTracking().FirstAsync(u => u.Id == winnerClient.User.Id);
        UserEntity leaverDb = await db.Users.AsNoTracking().FirstAsync(u => u.Id == leaverClient.User.Id);
        Assert.Equal(1215, winnerDb.Elo);
        Assert.Equal(1, winnerDb.Wins);
        Assert.Equal(1, winnerDb.OnlineMatchesLast7Days);
        Assert.NotNull(winnerDb.LastOnlineMatchUtc);

        Assert.Equal(1185, leaverDb.Elo);
        Assert.Equal(1, leaverDb.Losses);
        Assert.Equal(1, leaverDb.AbandonedMatches);
    }

    [Fact]
    public async Task SixLov2v2_FullPairAbandonment_ForfeitsAfter60s_AwardsFullMatchPointsWinAndEloToOpposingPair()
    {
        using ServiceProvider provider = BuildServerProvider(nameof(SixLov2v2_FullPairAbandonment_ForfeitsAfter60s_AwardsFullMatchPointsWinAndEloToOpposingPair));
        ILobbyManager lobbyManager = provider.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = provider.GetRequiredService<IGameManager>();
        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();

        using IServiceScope scope = provider.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        GameServerUpdater updater = scope.ServiceProvider.GetRequiredService<GameServerUpdater>();

        // 4 real humans in Six-Lov 2v2: Team 0 = (Seat 0: TeamA1, Seat 2: TeamA2); Team 1 = (Seat 1: TeamB1, Seat 3: TeamB2)
        ClientMock teamA1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 30, "TeamA1", elo: 1000);
        ClientMock teamB1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 31, "TeamB1", elo: 1000);
        ClientMock teamA2 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 32, "TeamA2", elo: 1000);
        ClientMock teamB2 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 33, "TeamB2", elo: 1000);

        Lobby table = lobbyManager.CreateLobby(teamA1, 4, true, "Six-Lov Pair Forfeit", tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.SIX_LOV);
        lobbyManager.AddPlayerToLobby(teamB1, table.Id);
        lobbyManager.AddPlayerToLobby(teamA2, table.Id);
        lobbyManager.AddPlayerToLobby(teamB2, table.Id);
        gameManager.CreateGameFromLobby(table, seed: 55);
        lobbyManager.DeleteLobby(table.Id);

        Game game = gameManager.GetById(table.Id)!;
        Assert.True(game.IsTeam2v2);
        Assert.Equal(MatchFormat.SIX_LOV, game.MatchFormat);
        game.DistributeDominoes();
        game.PlaceFirstDomino();

        // Both partners of Team 1 (TeamB1 & TeamB2) disconnect!
        Assert.True(game.MarkPlayerDisconnected(teamB1.User!.Id));
        Assert.True(game.MarkPlayerDisconnected(teamB2.User!.Id));
        Assert.True(game.PairAbandonmentGraceRemainingSeconds.ContainsKey(1));

        // After 30s, grace window is still running so at least one partner can still rejoin
        await updater.ProcessDisconnectGraceTimersAsync(30.0);
        Assert.False(game.IsMatchOver);

        // After full 60s with NEITHER partner rejoining -> automatic forfeit! Team 0 awarded full 6 match points, win, and Elo!
        teamA1.FramesSended.Clear();
        teamA2.FramesSended.Clear();
        await updater.ProcessDisconnectGraceTimersAsync(30.0);

        Assert.True(game.IsMatchOver);
        Assert.Equal(0, game.MatchWinningTeamId);
        Assert.Equal(6, game.TeamScores[0]); // Full Six-Lov match points (6)!
        Assert.Equal(MatchForfeitReason.FullPairAbandoned, game.ForfeitOutcome!.Reason);
        Assert.Equal(6, game.ForfeitOutcome.PointsAwarded);
        Assert.Null(gameManager.GetById(game.Id));

        // Both opposing partners receive EndGameFrame + MatchEloBreakdownFrame
        foreach (ClientMock winner in new[] { teamA1, teamA2 })
        {
            List<MessageFrame> frames = winner.FramesSended.SelectMany(nf => nf.Frames).ToList();
            EndGameDto endDto = frames.First(f => f.CommandType == FrameCommandType.EndGame).GetObjectFromMessage<EndGameDto>();
            Assert.True(endDto.NormalFinish);
            Assert.True(endDto.MatchOver);
            Assert.Equal(0, endDto.WinningTeamId);
            Assert.Equal(6, endDto.PointsAwarded);
            Assert.Contains(frames, f => f.CommandType == FrameCommandType.MatchEloBreakdown);
        }

        // Verify persisted DB stats: Team 0 gets +15 Elo & 1 Win each (NOT double-credited!); Team 1 gets -15 Elo & 1 Abandoned each!
        UserEntity a1Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == teamA1.User!.Id);
        UserEntity a2Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == teamA2.User!.Id);
        UserEntity b1Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == teamB1.User!.Id);
        UserEntity b2Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == teamB2.User!.Id);

        Assert.Equal(1015, a1Db.Elo);
        Assert.Equal(1, a1Db.Wins);
        Assert.Equal(1015, a2Db.Elo);
        Assert.Equal(1, a2Db.Wins);

        Assert.Equal(985, b1Db.Elo);
        Assert.Equal(1, b1Db.Losses);
        Assert.Equal(1, b1Db.AbandonedMatches);
        Assert.Equal(985, b2Db.Elo);
        Assert.Equal(1, b2Db.Losses);
        Assert.Equal(1, b2Db.AbandonedMatches);
    }

    [Fact]
    public void SixLov2v2_FullPairAbandonment_CancelsWhenOnePartnerRejoinsWithin60s_AndForfeitsIfMatchEndsBeforeRejoin()
    {
        // Case A: Partner rejoins within 60s -> forfeit cancelled, match continues!
        List<GamePlayer> playersA = CreatePlayers(4);
        Game gameA = new(601, playersA, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 11);
        gameA.DistributeDominoes();
        gameA.PlaceFirstDomino();

        gameA.MarkPlayerDisconnected(playersA[1].Id); // Team 1 partner 1
        gameA.MarkPlayerDisconnected(playersA[3].Id); // Team 1 partner 2
        Assert.True(gameA.PairAbandonmentGraceRemainingSeconds.ContainsKey(1));

        gameA.TickDisconnectGraceTimersWithForfeit(35.0);
        Assert.False(gameA.IsMatchOver);

        // Partner 2 rejoins at 35s -> pair abandonment cleared!
        Assert.True(gameA.RejoinPlayerByUserId(playersA[3].Id));
        Assert.False(gameA.PairAbandonmentGraceRemainingSeconds.ContainsKey(1));

        // Even after Partner 1's 60s expires (25s later), Team 1 still has Partner 2 active -> match continues!
        var tickAfterRejoin = gameA.TickDisconnectGraceTimersWithForfeit(30.0);
        Assert.Null(tickAfterRejoin.ForfeitResult);
        Assert.False(gameA.IsMatchOver);
        Assert.True(playersA[1].IsPermanentlyBot);

        // Case B: Match concludes before 60s expires while BOTH partners of Team 1 are still disconnected -> automatic forfeit!
        List<GamePlayer> playersB = CreatePlayers(4);
        Game gameB = new(602, playersB, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.SIX_LOV, seed: 12);
        gameB.DistributeDominoes();
        gameB.PlaceFirstDomino();

        gameB.MarkPlayerDisconnected(playersB[1].Id);
        gameB.MarkPlayerDisconnected(playersB[3].Id);
        gameB.TickDisconnectGraceTimersWithForfeit(20.0);
        Assert.False(gameB.IsMatchOver);

        MatchForfeitResult? endForfeit = gameB.EvaluateFullPairAbsentAtMatchEnd();
        Assert.NotNull(endForfeit);
        Assert.Equal(MatchForfeitReason.FullPairAbandoned, endForfeit!.Reason);
        Assert.Equal(0, endForfeit.WinningTeamId);
        Assert.Equal(6, endForfeit.PointsAwarded);
        Assert.Equal(6, gameB.TeamScores[0]);
        Assert.True(gameB.IsMatchOver);
    }

    [Fact]
    public async Task LiveInMatch_AbandonMatchFrame_1v1ForfeitsImmediately_And2v2ConvertsSeatAndClearsLobbyPresence()
    {
        using ServiceProvider provider = BuildServerProvider(nameof(LiveInMatch_AbandonMatchFrame_1v1ForfeitsImmediately_And2v2ConvertsSeatAndClearsLobbyPresence));
        ILobbyManager lobbyManager = provider.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = provider.GetRequiredService<IGameManager>();
        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();
        IMessageFrameHandler frameHandler = provider.GetRequiredService<IMessageFrameHandler>();

        using IServiceScope scope = provider.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        GameFrameHandlers gameHandlers = scope.ServiceProvider.GetRequiredService<GameFrameHandlers>();
        gameHandlers.RegisterHandlers(frameHandler);

        // --- Case 1: Live 1v1 explicit AbandonMatch immediately forfeits and awards win ---
        ClientMock stay1v1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 50, "Stay1v1", elo: 1200);
        ClientMock quit1v1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 51, "Quit1v1", elo: 1200);

        Lobby table1v1 = lobbyManager.CreateLobby(stay1v1, 2, true, "Live 1v1 Abandon", tableStyle: TableStyle.DRAW, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(quit1v1, table1v1.Id);
        gameManager.CreateGameFromLobby(table1v1, seed: 77);
        lobbyManager.DeleteLobby(table1v1.Id);

        Game game1v1 = gameManager.GetById(table1v1.Id)!;
        game1v1.DistributeDominoes();
        game1v1.PlaceFirstDomino();

        stay1v1.FramesSended.Clear();
        quit1v1.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.AbandonMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = game1v1.Id,
            LobbyId = game1v1.LobbyId,
            PlayerId = quit1v1.User!.Id
        }), quit1v1);

        Assert.True(game1v1.IsMatchOver);
        Assert.Equal(MatchForfeitReason.InsufficientHumans, game1v1.ForfeitOutcome!.Reason);
        Assert.Null(gameManager.GetById(game1v1.Id));
        Assert.Null(gameManager.GetForClient(quit1v1));
        Assert.Contains(quit1v1.FramesSended.SelectMany(nf => nf.Frames), f => f.SubCommandType == FrameCommandType.AbandonMatch);
        Assert.Contains(stay1v1.FramesSended.SelectMany(nf => nf.Frames), f => f.CommandType == FrameCommandType.EndGame);

        UserEntity stay1v1Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == stay1v1.User!.Id);
        UserEntity quit1v1Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == quit1v1.User.Id);
        Assert.Equal(1215, stay1v1Db.Elo);
        Assert.Equal(1, stay1v1Db.Wins);
        Assert.Equal(1185, quit1v1Db.Elo);
        Assert.Equal(1, quit1v1Db.AbandonedMatches);

        // --- Case 2: Live 2v2 explicit AbandonMatch converts seat to bot, stops broadcasting to abandoner, and allows lobby return ---
        ClientMock a1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 60, "PairA1", elo: 1200);
        ClientMock b1 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 61, "PairB1", elo: 1200);
        ClientMock a2 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 62, "PairA2", elo: 1200);
        ClientMock b2 = await SeedAndConnectClientAsync(db, clientManager, tokenManager, 63, "PairB2", elo: 1200);

        Lobby table2v2 = lobbyManager.CreateLobby(a1, 4, true, "Live 2v2 Abandon", tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.SIX_LOV);
        lobbyManager.AddPlayerToLobby(b1, table2v2.Id);
        lobbyManager.AddPlayerToLobby(a2, table2v2.Id);
        lobbyManager.AddPlayerToLobby(b2, table2v2.Id);
        gameManager.CreateGameFromLobby(table2v2, seed: 88);
        lobbyManager.DeleteLobby(table2v2.Id);

        Game game2v2 = gameManager.GetById(table2v2.Id)!;
        game2v2.DistributeDominoes();
        game2v2.PlaceFirstDomino();

        b1.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.AbandonMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = game2v2.Id,
            LobbyId = game2v2.LobbyId,
            PlayerId = b1.User!.Id
        }), b1);

        Assert.False(game2v2.IsMatchOver);
        Assert.True(game2v2.Players.First(p => p.Id == b1.User.Id).IsPermanentlyBot);
        Assert.False(game2v2.CanPlayerRejoinByUserId(b1.User.Id, out _));
        Assert.Null(gameManager.GetForClient(b1));

        List<IClient> activeClients = await dispatcher.Dispatch(new GetAllClientsForGameQuery(game2v2.Id));
        Assert.DoesNotContain(activeClients, c => c.User!.Id == b1.User.Id);
        Assert.Equal(3, activeClients.Count);

        UserEntity b1Db = await db.Users.AsNoTracking().FirstAsync(u => u.Id == b1.User.Id);
        Assert.Equal(1185, b1Db.Elo);
        Assert.Equal(1, b1Db.AbandonedMatches);

        // Partner b2 also abandons -> Full-Pair Abandonment triggers immediate 6-0 forfeit victory for Pair A!
        await frameHandler.HandleAsync(MessageFrameBuilder.AbandonMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = game2v2.Id,
            LobbyId = game2v2.LobbyId,
            PlayerId = b2.User!.Id
        }), b2);

        Assert.True(game2v2.IsMatchOver);
        Assert.Equal(MatchForfeitReason.FullPairAbandoned, game2v2.ForfeitOutcome!.Reason);
        Assert.Equal(6, game2v2.ForfeitOutcome.PointsAwarded);
        Assert.Null(gameManager.GetById(game2v2.Id));
    }
}
