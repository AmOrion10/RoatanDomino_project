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
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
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

public class RoatanOnlineSyncAndChainOrientationTests
{
    private sealed class RecordingClient(int id, long userId, string login) : IClient
    {
        public int Id { get; } = id;
        public bool IsLoggedIn { get; set; } = true;
        public User? User { get; set; } = new User($"{login.ToLowerInvariant()}@roatan.test", login)
        {
            Id = userId,
            Elo = 1100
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

    private static ServiceProvider BuildLiveServerProvider()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["UseInMemoryDatabase"] = "true" })
            .Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddApplication();
        services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        services.AddInfrastructure(config);
        services.AddSingleton<IClientManager, ClientManagerMock>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task DirectChallenge1v1_AcceptImmediatelyDealsHands_ZeroSpectators_AndValidInnerOuterChainOrientation()
    {
        using ServiceProvider sp = BuildLiveServerProvider();
        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        DirectChallengeService dcService = sp.GetRequiredService<DirectChallengeService>();

        RecordingClient challenger = new(901, 5001, "RoatanAce");
        RecordingClient target = new(902, 5002, "IslandKing");
        clientManager.HandleNewClient(challenger);
        clientManager.HandleNewClient(target);

        DirectChallengeResult sent = await dcService.SendDirectChallengeAsync(challenger, new SendDirectChallengeDto
        {
            TargetUserId = target.User!.Id,
            GameMode = MatchFormat.TWO_BEST,
            Variant = TableStyle.DRAW
        });
        Assert.True(sent.Ok);
        long challengeId = sent.Data!.Challenge.ChallengeId;

        challenger.SentFrames.Clear();
        target.SentFrames.Clear();

        DirectChallengeResult accepted = await dcService.RespondDirectChallengeAsync(target, new RespondDirectChallengeDto
        {
            ChallengeId = challengeId,
            Accept = true
        });

        Assert.True(accepted.Ok);
        Assert.NotNull(accepted.Data);
        Assert.True(accepted.Data!.Challenge.GameId.HasValue && accepted.Data.Challenge.GameId.Value > 0);
        Assert.NotNull(accepted.Data.MatchSnapshot);

        int gameId = accepted.Data.Challenge.GameId!.Value;
        Game? game = gameManager.GetById(gameId);
        Assert.NotNull(game);
        Assert.True(game!.HasDealtOpeningHand);

        // Neither player is ever classified as a spectator
        Assert.Equal(0, game.SpectatorCount);
        Assert.False(game.HasSpectator(challenger.User!.Id));
        Assert.False(game.HasSpectator(target.User!.Id));

        // Responder's direct response snapshot has dealt hand, opening board move, valid open ends, and 0 spectators
        RejoinMatchSnapshotDto responderSnap = accepted.Data.MatchSnapshot!;
        Assert.Equal(gameId, responderSnap.MatchId);
        Assert.Equal(0, responderSnap.SpectatorCount);
        Assert.True(responderSnap.StateVersion > 0);
        Assert.True(responderSnap.Hand.Count is 6 or 7);
        Assert.Single(responderSnap.BoardMoves);
        Assert.True(responderSnap.OpenEndLeft.HasValue);
        Assert.True(responderSnap.OpenEndRight.HasValue);

        MoveDto openingMove = responderSnap.BoardMoves[0];
        Assert.True(openingMove.InnerPip.HasValue);
        Assert.True(openingMove.OuterPip.HasValue);
        Assert.Contains(openingMove.InnerPip!.Value, new[] { openingMove.Domino.Side1, openingMove.Domino.Side2 });
        Assert.Contains(openingMove.OuterPip!.Value, new[] { openingMove.Domino.Side1, openingMove.Domino.Side2 });

        // Both challenger AND target immediately received DominoDistribution + SyncMatchState push frames
        Assert.Contains(challenger.SentFrames, f => f.CommandType == FrameCommandType.DominoDistribution);
        Assert.Contains(challenger.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);
        Assert.Contains(target.SentFrames, f => f.CommandType == FrameCommandType.DominoDistribution);
        Assert.Contains(target.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);

        RejoinMatchSnapshotDto challengerPushSnap = challenger.SentFrames
            .Last(f => f.CommandType == FrameCommandType.SyncMatchState)
            .GetObjectFromMessage<RejoinMatchSnapshotDto>();
        Assert.Equal(gameId, challengerPushSnap.MatchId);
        Assert.Equal(0, challengerPushSnap.SpectatorCount);
        Assert.True(challengerPushSnap.Hand.Count is 6 or 7);
        Assert.Single(challengerPushSnap.BoardMoves);
    }

    [Fact]
    public async Task PlayDomino_RejectsNonMatchingTileWithErrorAndStateResync_AndValidChainGuaranteesInnerEqualsPrevOuter()
    {
        using ServiceProvider sp = BuildLiveServerProvider();
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        GameServerUpdater gameServerUpdater = sp.GetRequiredService<GameServerUpdater>();
        GameFrameHandlers gameHandlers = scope.ServiceProvider.GetRequiredService<GameFrameHandlers>();

        MessageFrameHandler frameHandler = new(NullLogger<MessageFrameHandler>.Instance);
        gameHandlers.RegisterHandlers(frameHandler);

        RecordingClient c1 = new(911, 6001, "AlphaPlayer");
        RecordingClient c2 = new(912, 6002, "BetaPlayer");
        clientManager.HandleNewClient(c1);
        clientManager.HandleNewClient(c2);

        Lobby lobby = lobbyManager.CreateLobby(c1, maxNumberOfPlayer: 2, lobbyPublic: false, name: "Chain Test", tableStyle: TableStyle.DRAW, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(c2, lobby.Id);
        gameManager.CreateGameFromLobby(lobby, seed: 42);
        Game game = gameManager.GetForClient(c1)!;
        lobbyManager.DeleteLobby(lobby.Id);

        await gameServerUpdater.StartAndDealGameAsync(game.Id, skipOpeningDelay: true);

        long versionAfterDeal = game.StateVersion;
        Assert.True(versionAfterDeal > 0);
        (int Left, int Right)? openEnds = game.GetOpenEnds();
        Assert.NotNull(openEnds);

        // Determine active player & give them an explicit invalid non-matching tile AND valid flipped tile
        GamePlayer activePlayer = game.PlayerPlaying;
        RecordingClient activeClient = activePlayer.Id == c1.User!.Id ? c1 : c2;

        // Pick a tile that does NOT contain either open end pip
        int forbiddenPipA = Enumerable.Range(0, 7).First(p => p != openEnds!.Value.Left && p != openEnds.Value.Right);
        int forbiddenPipB = Enumerable.Range(0, 7).Last(p => p != openEnds!.Value.Left && p != openEnds.Value.Right);
        Domino nonMatchingTile = new(forbiddenPipA, forbiddenPipB);
        activePlayer.Hand.Add(nonMatchingTile);

        // Find any currently open board slot from a real matching candidate
        Domino guaranteedMatchTile = new(forbiddenPipA, openEnds!.Value.Left); // Note: Side2 == Left open end (requires flip!)
        activePlayer.Hand.Add(guaranteedMatchTile);
        List<GameMove> legalMoves = game.GetPlayerPossibleMoves(activePlayer);
        GameMove validFlippedMove = legalMoves.First(m =>
            m.Domino.Side1 == guaranteedMatchTile.Side1 &&
            m.Domino.Side2 == guaranteedMatchTile.Side2 &&
            m.InnerPip == openEnds.Value.Left);

        // 1) Try placing the NON-MATCHING tile into that open slot -> MUST be rejected with WrongPositionForDomino + SyncMatchState resync!
        activeClient.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = activePlayer.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = nonMatchingTile.Side1, Side2 = nonMatchingTile.Side2 },
                Row = validFlippedMove.Row,
                Col = validFlippedMove.Col,
                Orientation = validFlippedMove.Orientation,
                PlayerId = activePlayer.Id
            }
        }), activeClient);

        MessageFrame rejectResponseFrame = activeClient.SentFrames.First(f =>
            f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.PlayerPlays);
        ResponseDto rejectResp = rejectResponseFrame.GetObjectFromMessage<ResponseDto>();
        Assert.False(rejectResp.OkResult);
        Assert.Equal(ErrorTypes.WrongPositionForDomino, rejectResp.ErrorType);
        Assert.Contains(activeClient.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);
        Assert.Single(game.MoveHistory.MoveHistory); // Board unchanged!

        // 2) Now play the VALID flipped tile (Side2 == openEnd) -> MUST succeed, set InnerPip == prevOpenEnd, OuterPip == Side1, bump StateVersion!
        c1.SentFrames.Clear();
        c2.SentFrames.Clear();
        int expectedPrevOpenEnd = openEnds.Value.Left;
        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = activePlayer.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = guaranteedMatchTile.Side1, Side2 = guaranteedMatchTile.Side2 },
                Row = validFlippedMove.Row,
                Col = validFlippedMove.Col,
                Orientation = validFlippedMove.Orientation,
                PlayerId = activePlayer.Id
            }
        }), activeClient);

        Assert.Equal(2, game.MoveHistory.MoveHistory.Count);
        GameMove recorded = game.LastGameMove;
        Assert.Equal(expectedPrevOpenEnd, recorded.InnerPip);
        Assert.Equal(forbiddenPipA, recorded.OuterPip);
        Assert.True(game.StateVersion > versionAfterDeal);

        // Both clients received broadcast PlayerPlays with server-verified InnerPip/OuterPip & monotonic StateVersion
        foreach (RecordingClient peer in new[] { c1, c2 })
        {
            PlayerPlayDto broadcast = peer.SentFrames
                .Last(f => f.CommandType == FrameCommandType.PlayerPlays)
                .GetObjectFromMessage<PlayerPlayDto>();
            Assert.NotNull(broadcast.Moves);
            Assert.Equal(expectedPrevOpenEnd, broadcast.Moves!.InnerPip);
            Assert.Equal(forbiddenPipA, broadcast.Moves.OuterPip);
            Assert.True(broadcast.StateVersion > versionAfterDeal);
        }

        // Verify next chain move on the newly exposed end (forbiddenPipA) also keeps InnerPip == previousOuterPip
        GamePlayer nextPlayer = game.PlayerPlaying;
        int nextOuterPip = (forbiddenPipA + 2) % 7;
        Domino followUpTile = new(nextOuterPip, forbiddenPipA); // Side2 == forbiddenPipA
        nextPlayer.Hand.Add(followUpTile);
        GameMove followUpMove = game.GetPlayerPossibleMoves(nextPlayer)
            .First(m => m.Domino.Side1 == followUpTile.Side1 && m.Domino.Side2 == followUpTile.Side2 && m.InnerPip == forbiddenPipA);

        long versionBeforeFollowUp = game.StateVersion;
        Assert.True(game.PlaceDomino(followUpMove));
        Assert.Equal(forbiddenPipA, followUpMove.InnerPip);
        Assert.Equal(nextOuterPip, followUpMove.OuterPip);
        Assert.Equal(recorded.OuterPip, followUpMove.InnerPip);
        Assert.True(game.StateVersion > versionBeforeFollowUp);
    }

    [Fact]
    public async Task SyncMatchStateAndIdempotentReadyInGame_AlwaysReturnDealtSnapshot_AndNeverHang()
    {
        using ServiceProvider sp = BuildLiveServerProvider();
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        LobbyFrameHandlers lobbyHandlers = scope.ServiceProvider.GetRequiredService<LobbyFrameHandlers>();
        GameFrameHandlers gameHandlers = scope.ServiceProvider.GetRequiredService<GameFrameHandlers>();

        MessageFrameHandler frameHandler = new(NullLogger<MessageFrameHandler>.Instance);
        lobbyHandlers.RegisterHandlers(frameHandler);
        gameHandlers.RegisterHandlers(frameHandler);

        RecordingClient host = new(921, 7001, "HostPlayer");
        RecordingClient guest = new(922, 7002, "GuestPlayer");
        clientManager.HandleNewClient(host);
        clientManager.HandleNewClient(guest);

        Lobby lobby = lobbyManager.CreateLobby(host, maxNumberOfPlayer: 2, lobbyPublic: true, name: "Instant Launch Table", tableStyle: TableStyle.DRAW, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(guest, lobby.Id);

        // Unready guest blocks start and triggers LobbyReadyPrompt
        lobbyManager.ReadyPlayerStateChange(host, lobby.Id);
        guest.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), host);
        Assert.Contains(guest.SentFrames, f => f.CommandType == FrameCommandType.LobbyReadyPrompt);
        Assert.Empty(gameManager.GetAllActiveGames());

        // Once guest clicks Ready, StartTableMatch IMMEDIATELY creates game, deals hands, and pushes SyncMatchState!
        lobbyManager.ReadyPlayerStateChange(guest, lobby.Id);
        host.SentFrames.Clear();
        guest.SentFrames.Clear();

        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), host);

        Game? game = gameManager.GetForClient(host);
        Assert.NotNull(game);
        Assert.True(game!.HasDealtOpeningHand);
        Assert.Equal(0, game.SpectatorCount);
        Assert.Contains(host.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);
        Assert.Contains(guest.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);

        // Sending ReadyInGame after deal is idempotent and pushes fresh SyncMatchState
        guest.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyInGameFrame(), guest);
        Assert.Contains(guest.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);

        // Explicit SyncMatchState request returns full snapshot with Hand + BoardMoves + OpenEnds
        host.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.SyncMatchStateRequestFrame(new RejoinSessionRequestDto
        {
            MatchId = game.Id,
            PlayerId = host.User!.Id
        }), host);

        MessageFrame syncRespFrame = host.SentFrames.First(f =>
            f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.SyncMatchState);
        ResponseObjectDto<RejoinMatchSnapshotDto> syncResp = syncRespFrame.GetObjectFromMessage<ResponseObjectDto<RejoinMatchSnapshotDto>>();
        Assert.True(syncResp.OkResult);
        Assert.NotNull(syncResp.Object);
        Assert.Equal(game.Id, syncResp.Object!.MatchId);
        Assert.True(syncResp.Object.Hand.Count is 6 or 7);
        Assert.Single(syncResp.Object.BoardMoves);
        Assert.Equal(0, syncResp.Object.SpectatorCount);
    }

    [Fact]
    public async Task PlayDomino_PropagatesIsSlamFlagToAllPlayersSpectatorsAndSnapshots_AndDefaultsFalse()
    {
        using ServiceProvider sp = BuildLiveServerProvider();
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        GameServerUpdater gameServerUpdater = sp.GetRequiredService<GameServerUpdater>();
        GameFrameHandlers gameHandlers = scope.ServiceProvider.GetRequiredService<GameFrameHandlers>();

        MessageFrameHandler frameHandler = new(NullLogger<MessageFrameHandler>.Instance);
        gameHandlers.RegisterHandlers(frameHandler);

        RecordingClient c1 = new(931, 8001, "SlammerOne");
        RecordingClient c2 = new(932, 8002, "OpponentTwo");
        RecordingClient spec = new(933, 8003, "TableWatcher");
        clientManager.HandleNewClient(c1);
        clientManager.HandleNewClient(c2);
        clientManager.HandleNewClient(spec);

        Lobby lobby = lobbyManager.CreateLobby(c1, maxNumberOfPlayer: 2, lobbyPublic: true, name: "Slam Sync Test", tableStyle: TableStyle.DRAW, matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(c2, lobby.Id);
        gameManager.CreateGameFromLobby(lobby, seed: 77);
        Game game = gameManager.GetForClient(c1)!;
        lobbyManager.DeleteLobby(lobby.Id);

        await gameServerUpdater.StartAndDealGameAsync(game.Id, skipOpeningDelay: true);
        game.ClearOpeningPresentationWindow();
        Assert.True(gameManager.AddSpectator(game.Id, spec.User!.Id));

        (int Left, int Right)? openEnds = game.GetOpenEnds();
        Assert.NotNull(openEnds);

        // 1) Active player plays a SLAMMED tile (IsSlam = true)
        GamePlayer firstActor = game.PlayerPlaying;
        RecordingClient firstClient = firstActor.Id == c1.User!.Id ? c1 : c2;
        Domino slamTile = new(openEnds!.Value.Left, (openEnds.Value.Left + 1) % 7);
        firstActor.Hand.Add(slamTile);
        GameMove slamLegal = game.GetPlayerPossibleMoves(firstActor)
            .First(m => m.Domino.Side1 == slamTile.Side1 && m.Domino.Side2 == slamTile.Side2);

        c1.SentFrames.Clear();
        c2.SentFrames.Clear();
        spec.SentFrames.Clear();

        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = firstActor.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            IsSlam = true,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = slamTile.Side1, Side2 = slamTile.Side2 },
                Row = slamLegal.Row,
                Col = slamLegal.Col,
                Orientation = slamLegal.Orientation,
                PlayerId = firstActor.Id,
                IsSlam = true
            }
        }), firstClient);

        Assert.True(game.LastGameMove.IsSlam);

        foreach (RecordingClient recipient in new[] { c1, c2, spec })
        {
            PlayerPlayDto broadcast = recipient.SentFrames
                .Last(f => f.CommandType == FrameCommandType.PlayerPlays)
                .GetObjectFromMessage<PlayerPlayDto>();
            Assert.True(broadcast.IsSlam);
            Assert.NotNull(broadcast.Moves);
            Assert.True(broadcast.Moves!.IsSlam);
        }

        // Verify snapshots preserve IsSlam = true on the slammed move and false on the opening move
        RejoinMatchSnapshotDto playerSnap = DtoBuilder.GetMatchStateSnapshotDto(game, firstActor, Guid.Empty);
        Assert.Equal(2, playerSnap.BoardMoves.Count);
        Assert.False(playerSnap.BoardMoves[0].IsSlam);
        Assert.True(playerSnap.BoardMoves[1].IsSlam);

        SpectatorMatchSnapshotDto specSnap = DtoBuilder.GetSpectatorMatchSnapshotDto(game);
        Assert.Equal(2, specSnap.BoardMoves.Count);
        Assert.True(specSnap.BoardMoves[1].IsSlam);

        // 2) Next player plays a normal tile (IsSlam omitted / false) -> MUST broadcast IsSlam = false
        GamePlayer secondActor = game.PlayerPlaying;
        RecordingClient secondClient = secondActor.Id == c1.User!.Id ? c1 : c2;
        (int Left2, int Right2)? openEnds2 = game.GetOpenEnds();
        Assert.NotNull(openEnds2);
        Domino normalTile = new(openEnds2!.Value.Right2, (openEnds2.Value.Right2 + 2) % 7);
        secondActor.Hand.Add(normalTile);
        GameMove normalLegal = game.GetPlayerPossibleMoves(secondActor)
            .First(m => m.Domino.Side1 == normalTile.Side1 && m.Domino.Side2 == normalTile.Side2);

        c1.SentFrames.Clear();
        c2.SentFrames.Clear();
        spec.SentFrames.Clear();

        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = secondActor.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = normalTile.Side1, Side2 = normalTile.Side2 },
                Row = normalLegal.Row,
                Col = normalLegal.Col,
                Orientation = normalLegal.Orientation,
                PlayerId = secondActor.Id
            }
        }), secondClient);

        Assert.False(game.LastGameMove.IsSlam);
        foreach (RecordingClient recipient in new[] { c1, c2, spec })
        {
            PlayerPlayDto broadcast = recipient.SentFrames
                .Last(f => f.CommandType == FrameCommandType.PlayerPlays)
                .GetObjectFromMessage<PlayerPlayDto>();
            Assert.False(broadcast.IsSlam);
            Assert.NotNull(broadcast.Moves);
            Assert.False(broadcast.Moves!.IsSlam);
        }
    }

    [Fact]
    public async Task SixLovMultiRound_Round1EndKeepsGameAlive_AndNextRoundDealsRound2ToAllSeatedPlayers()
    {
        using ServiceProvider sp = BuildLiveServerProvider();
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        IGameManager gameManager = sp.GetRequiredService<IGameManager>();
        GameServerUpdater gameServerUpdater = sp.GetRequiredService<GameServerUpdater>();
        GameFrameHandlers gameHandlers = scope.ServiceProvider.GetRequiredService<GameFrameHandlers>();

        MessageFrameHandler frameHandler = new(NullLogger<MessageFrameHandler>.Instance);
        gameHandlers.RegisterHandlers(frameHandler);

        RecordingClient p1 = new(941, 9001, "WestEnd");
        RecordingClient p2 = new(942, 9002, "CoxenHole");
        RecordingClient p3 = new(943, 9003, "FrenchHarbour");
        RecordingClient p4 = new(944, 9004, "SandyBay");
        foreach (RecordingClient c in new[] { p1, p2, p3, p4 })
        {
            clientManager.HandleNewClient(c);
        }

        Lobby lobby = lobbyManager.CreateLobby(p1, maxNumberOfPlayer: 4, lobbyPublic: true, name: "Six-Lov Championship", tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.SIX_LOV);
        lobbyManager.AddPlayerToLobby(p2, lobby.Id);
        lobbyManager.AddPlayerToLobby(p3, lobby.Id);
        lobbyManager.AddPlayerToLobby(p4, lobby.Id);
        gameManager.CreateGameFromLobby(lobby, seed: 123);
        Game game = gameManager.GetForClient(p1)!;
        lobbyManager.DeleteLobby(lobby.Id);

        await gameServerUpdater.StartAndDealGameAsync(game.Id, skipOpeningDelay: true);
        game.ClearOpeningPresentationWindow();
        Assert.Equal(1, game.HandNumber);

        // Engineer a clean Round 1 Domino Out for the active player
        GamePlayer activePlayer = game.PlayerPlaying;
        RecordingClient activeClient = new[] { p1, p2, p3, p4 }.First(c => c.User!.Id == activePlayer.Id);
        (int Left, int Right)? openEnds = game.GetOpenEnds();
        Assert.NotNull(openEnds);

        Domino winningTile = new(openEnds!.Value.Left, (openEnds.Value.Left + 1) % 7);
        activePlayer.Hand.Clear();
        activePlayer.Hand.Add(winningTile);
        GameMove winningMove = game.GetPlayerPossibleMoves(activePlayer).First();

        foreach (RecordingClient c in new[] { p1, p2, p3, p4 })
        {
            c.SentFrames.Clear();
        }

        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = activePlayer.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = winningTile.Side1, Side2 = winningTile.Side2 },
                Row = winningMove.Row,
                Col = winningMove.Col,
                Orientation = winningMove.Orientation,
                PlayerId = activePlayer.Id
            }
        }), activeClient);

        // 1) Round 1 finished -> Game MUST remain alive in GameManager, awaiting Round 2 (NOT deleted!)
        Assert.NotNull(gameManager.GetById(game.Id));
        Assert.False(game.IsMatchOver);
        Assert.True(game.IsAwaitingNextRound);
        Assert.Equal(1, game.TeamScores[activePlayer.TeamId]);

        foreach (RecordingClient peer in new[] { p1, p2, p3, p4 })
        {
            MessageFrame endFrame = peer.SentFrames.Last(f => f.CommandType == FrameCommandType.EndGame);
            EndGameDto endDto = endFrame.GetObjectFromMessage<EndGameDto>();
            Assert.False(endDto.MatchOver);
            Assert.False(endDto.BreakTriggered);
            Assert.Equal(1, endDto.HandNumber);
            Assert.Equal(6, endDto.TargetWins);
            Assert.True(endDto.IsTeam2v2);
            Assert.Equal(activePlayer.Id, endDto.WinnerPlayerId);
            Assert.Equal(activePlayer.TeamId, endDto.WinningTeamId);
            Assert.Equal(4, endDto.Rankings.Count);
            Assert.Contains(endDto.Rankings, r => r.Id == activePlayer.Id && r.RemainingTiles == 0 && r.RemainingPips == 0 && r.MatchScore == 1);
            // Must NOT send LeaveChat on a non-final hand
            Assert.DoesNotContain(peer.SentFrames, f => f.CommandType == FrameCommandType.LeaveChat);
        }

        // 2) Seated player taps "Next Round" (ReadyInGame) -> server cleanly deals Round 2 FIRST,
        //    then holds in post-deal CHOOSE_POSER (25s timer, table locked) until winner chooses!
        long versionBeforeRound2 = game.StateVersion;
        foreach (RecordingClient c in new[] { p1, p2, p3, p4 })
        {
            c.SentFrames.Clear();
        }

        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyInGameFrame(), p2);

        Assert.Equal(2, game.HandNumber);
        Assert.False(game.IsAwaitingNextRound);
        Assert.Equal(MatchPhase.CHOOSE_POSER, game.Phase);
        Assert.True(game.HasDealtForChoosePoser);
        Assert.Equal(25.0, game.ChoosePoserRemainingSeconds);
        Assert.Empty(game.MoveHistory.MoveHistory);
        Assert.True(game.IsInOpeningPresentationWindow);
        Assert.True(game.StateVersion > versionBeforeRound2);
        Assert.Equal(1, game.TeamScores[activePlayer.TeamId]); // Preserves Round 1 score!

        GamePlayer expectedPartner = game.GetPartner(activePlayer)!;
        foreach (RecordingClient peer in new[] { p1, p2, p3, p4 })
        {
            Assert.Contains(peer.SentFrames, f => f.CommandType == FrameCommandType.DominoDistribution);
            Assert.Contains(peer.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);

            HandDto handDto = peer.SentFrames
                .Last(f => f.CommandType == FrameCommandType.DominoDistribution)
                .GetObjectFromMessage<HandDto>();
            Assert.Equal(2, handDto.HandNumber);
            Assert.Equal(7, handDto.Dominoes.Count);
            Assert.True(handDto.DealPresentationRemainingMs > 0);

            RejoinMatchSnapshotDto pushSnap = peer.SentFrames
                .Last(f => f.CommandType == FrameCommandType.SyncMatchState)
                .GetObjectFromMessage<RejoinMatchSnapshotDto>();
            Assert.Equal(game.Id, pushSnap.MatchId);
            Assert.Equal(2, pushSnap.HandNumber);
            Assert.Empty(pushSnap.BoardMoves);
            Assert.Equal(7, pushSnap.Hand.Count);
            Assert.Equal(MatchPhase.CHOOSE_POSER, pushSnap.MatchPhase);
            Assert.True(pushSnap.HasDealtForChoosePoser);
            Assert.Equal(activePlayer.Id, pushSnap.PoserChooserId);
            Assert.Equal(expectedPartner.Id, pushSnap.PartnerCandidateId);
            Assert.Equal(25.0, pushSnap.ChoosePoserRemainingSeconds);
            Assert.Null(pushSnap.PossibleMoves);
            Assert.True(pushSnap.DealPresentationRemainingMs > 0);
            Assert.Equal(1, pushSnap.TeamScores[activePlayer.TeamId]);
        }

        // 2b) Tile placement MUST be locked during CHOOSE_POSER, and non-chooser cannot confirm poser choice
        RecordingClient nonChooserClient = new[] { p1, p2, p3, p4 }.First(c => c.User!.Id != activePlayer.Id);
        nonChooserClient.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ConfirmPoserChoiceFrame(new ConfirmPoserChoiceDto
        {
            MatchId = game.Id,
            Choice = PoserChoice.PASS_TO_PADNA
        }), nonChooserClient);
        Assert.Equal(MatchPhase.CHOOSE_POSER, game.Phase);

        activeClient.SentFrames.Clear();
        Domino lockedTile = activePlayer.Hand[0];
        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = activePlayer.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = lockedTile.Side1, Side2 = lockedTile.Side2 },
                Row = 30,
                Col = 30,
                Orientation = Orientation.HorizontalLeft,
                PlayerId = activePlayer.Id
            }
        }), activeClient);
        Assert.Empty(game.MoveHistory.MoveHistory);

        // 2c) Round 1 winner chooses PASS_TO_PADNA -> unlocks Turn 1 for partner with all 7 tiles legal!
        RecordingClient partnerClient = new[] { p1, p2, p3, p4 }.First(c => c.User!.Id == expectedPartner.Id);
        foreach (RecordingClient c in new[] { p1, p2, p3, p4 })
        {
            c.SentFrames.Clear();
        }
        await frameHandler.HandleAsync(MessageFrameBuilder.ConfirmPoserChoiceFrame(new ConfirmPoserChoiceDto
        {
            MatchId = game.Id,
            Choice = PoserChoice.PASS_TO_PADNA
        }), activeClient);

        Assert.Equal(MatchPhase.AWAITING_POSE, game.Phase);
        Assert.Equal(expectedPartner.Id, game.PlayerPlaying.Id);
        Assert.Contains(partnerClient.SentFrames, f => f.CommandType == FrameCommandType.PossibleMoves);
        PossibleMovesDto partnerOpeningMoves = partnerClient.SentFrames
            .Last(f => f.CommandType == FrameCommandType.PossibleMoves)
            .GetObjectFromMessage<PossibleMovesDto>();
        Assert.Equal(7, partnerOpeningMoves.Moves.Count);

        // Partner opens Turn 1 with any tile from their hand -> board transitions to PLAYING
        MoveDto chosenOpening = partnerOpeningMoves.Moves[0];
        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = expectedPartner.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = chosenOpening
        }), partnerClient);

        Assert.Equal(MatchPhase.PLAYING, game.Phase);
        Assert.Single(game.MoveHistory.MoveHistory);

        // 3) Finish Round 2 too, then verify GameServerUpdater auto-advances to Round 3 (CHOOSE_POSER)
        //    and auto-defaults to POSE_MYSELF after presentation window + 25s timer expiry!
        game.ClearOpeningPresentationWindow();
        GamePlayer r2Active = game.PlayerPlaying;
        RecordingClient r2Client = new[] { p1, p2, p3, p4 }.First(c => c.User!.Id == r2Active.Id);
        (int Left2, int Right2)? r2Ends = game.GetOpenEnds();
        Assert.NotNull(r2Ends);
        // Make same winning team win Round 2 so it's 2-0 (no Break)
        int nonWinningTeam = activePlayer.TeamId == 0 ? 1 : 0;
        if (r2Active.TeamId == nonWinningTeam)
        {
            game.NextTurn();
            r2Active = game.PlayerPlaying;
            r2Client = new[] { p1, p2, p3, p4 }.First(c => c.User!.Id == r2Active.Id);
        }
        Domino r2Tile = new(r2Ends!.Value.Left2, (r2Ends.Value.Left2 + 2) % 7);
        r2Active.Hand.Clear();
        r2Active.Hand.Add(r2Tile);
        GameMove r2Move = game.GetPlayerPossibleMoves(r2Active).First();

        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = r2Active.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = r2Tile.Side1, Side2 = r2Tile.Side2 },
                Row = r2Move.Row,
                Col = r2Move.Col,
                Orientation = r2Move.Orientation,
                PlayerId = r2Active.Id
            }
        }), r2Client);

        Assert.True(game.IsAwaitingNextRound);
        foreach (RecordingClient c in new[] { p1, p2, p3, p4 })
        {
            c.SentFrames.Clear();
        }

        await gameServerUpdater.UpdateAsync(TimeSpan.FromSeconds(Game.NextRoundAutoAdvanceSeconds + 0.5));

        Assert.Equal(3, game.HandNumber);
        Assert.False(game.IsAwaitingNextRound);
        Assert.Equal(MatchPhase.CHOOSE_POSER, game.Phase);
        Assert.True(game.HasDealtForChoosePoser);
        Assert.Equal(25.0, game.ChoosePoserRemainingSeconds);
        foreach (RecordingClient peer in new[] { p1, p2, p3, p4 })
        {
            Assert.Contains(peer.SentFrames, f => f.CommandType == FrameCommandType.DominoDistribution);
            Assert.Contains(peer.SentFrames, f => f.CommandType == FrameCommandType.SyncMatchState);
        }

        // Advance past opening deal presentation window -> timer stays at full 25s until deal finishes
        await gameServerUpdater.UpdateAsync(TimeSpan.FromSeconds(Game.OpeningPresentationDelaySeconds + 0.1));
        Assert.Equal(MatchPhase.CHOOSE_POSER, game.Phase);
        Assert.Equal(25.0, game.ChoosePoserRemainingSeconds);

        // Advance 25s -> auto-defaults to POSE_MYSELF for Round 2 winner and unlocks Turn 1!
        await gameServerUpdater.UpdateAsync(TimeSpan.FromSeconds(Game.ChoosePoserTimeoutSeconds));
        Assert.Equal(MatchPhase.AWAITING_POSE, game.Phase);
        Assert.Equal(r2Active.Id, game.PlayerPlaying.Id);
    }
}
