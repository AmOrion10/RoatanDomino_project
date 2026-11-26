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
}
