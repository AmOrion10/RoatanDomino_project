using Application;
using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;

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
using Infrastructure.Services.ServerUpdate;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace UnitTests;

public class RoatanTableStyleModesTests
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
    public async Task CreateLobby_DefaultsToHorizontal_HostCanUpdatePreMatchAndBroadcasts_NonHostAndReadyHostRejected()
    {
        using ServiceProvider sp = BuildLiveServerProvider();
        using IServiceScope scope = sp.CreateScope();

        IClientManager clientManager = sp.GetRequiredService<IClientManager>();
        ILobbyManager lobbyManager = sp.GetRequiredService<ILobbyManager>();
        LobbyFrameHandlers lobbyHandlers = scope.ServiceProvider.GetRequiredService<LobbyFrameHandlers>();

        MessageFrameHandler frameHandler = new(NullLogger<MessageFrameHandler>.Instance);
        lobbyHandlers.RegisterHandlers(frameHandler);

        RecordingClient host = new(1101, 11001, "HostRoatan");
        RecordingClient guest = new(1102, 11002, "GuestBay");
        clientManager.HandleNewClient(host);
        clientManager.HandleNewClient(guest);

        // 1. Create lobby with RoatanTableStyle omitted -> defaults to Horizontal
        await frameHandler.HandleAsync(MessageFrameBuilder.CreateLobbyFrame(new CreateLobbyDto
        {
            Name = "Default Style Table",
            MaxNumberOfPlayer = 2,
            Public = true,
            TableStyle = TableStyle.BLOCK,
            MatchFormat = MatchFormat.TWO_BEST
        }), host);

        ResponseObjectDto<LobbyDto> createResp = host.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.CreationLobby)
            .GetObjectFromMessage<ResponseObjectDto<LobbyDto>>();
        Assert.True(createResp.OkResult);
        Assert.NotNull(createResp.Object);
        Assert.Equal(RoatanTableStyle.Horizontal, createResp.Object!.RoatanTableStyle);

        int lobbyId = createResp.Object.Id;
        lobbyManager.AddPlayerToLobby(guest, lobbyId);

        // 2. Non-host attempts to switch TableStyle -> rejected
        guest.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.UpdateLobbySettingsFrame(new LobbySettingsUpdateDto
        {
            LobbyId = lobbyId,
            TableStyle = RoatanTableStyle.Vertical
        }), guest);

        ResponseDto guestReject = guest.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.UpdateLobbySettings)
            .GetObjectFromMessage<ResponseDto>();
        Assert.False(guestReject.OkResult);
        Assert.Equal(RoatanTableStyle.Horizontal, lobbyManager.GetLobbyById(lobbyId)!.RoatanTableStyle);

        // 3. Host switches TableStyle to Vertical before hitting Ready -> succeeds and broadcasts TableStateUpdated to guest
        host.SentFrames.Clear();
        guest.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.UpdateLobbySettingsFrame(new LobbySettingsUpdateDto
        {
            LobbyId = lobbyId,
            TableStyle = RoatanTableStyle.Vertical
        }), host);

        ResponseObjectDto<LobbyDto> hostUpdateResp = host.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.UpdateLobbySettings)
            .GetObjectFromMessage<ResponseObjectDto<LobbyDto>>();
        Assert.True(hostUpdateResp.OkResult);
        Assert.Equal(RoatanTableStyle.Vertical, hostUpdateResp.Object!.RoatanTableStyle);

        LobbyDto guestBroadcast = guest.SentFrames
            .Last(f => f.CommandType == FrameCommandType.TableStateUpdated)
            .GetObjectFromMessage<LobbyDto>();
        Assert.Equal(RoatanTableStyle.Vertical, guestBroadcast.RoatanTableStyle);

        // Lobby listing also displays Vertical
        host.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.GetAllLobbyFrame(), host);
        ResponseObjectDto<LobbiesInfoDto> lobbiesResp = host.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.GetAllLobbies)
            .GetObjectFromMessage<ResponseObjectDto<LobbiesInfoDto>>();
        Assert.Contains(lobbiesResp.Object!.Lobbies, l => l.Id == lobbyId && l.RoatanTableStyle == RoatanTableStyle.Vertical);

        // 4. Once host hits Ready, further TableStyle edits are rejected until unready
        lobbyManager.ReadyPlayerStateChange(host, lobbyId);
        host.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.UpdateLobbySettingsFrame(new LobbySettingsUpdateDto
        {
            LobbyId = lobbyId,
            TableStyle = RoatanTableStyle.Horizontal
        }), host);

        ResponseDto readyReject = host.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.UpdateLobbySettings)
            .GetObjectFromMessage<ResponseDto>();
        Assert.False(readyReject.OkResult);
        Assert.Equal(RoatanTableStyle.Vertical, lobbyManager.GetLobbyById(lobbyId)!.RoatanTableStyle);
    }

    [Fact]
    public async Task VerticalTableStyle_LocksAtMatchStart_RejectsMidMatchChange_AndPersistsAcrossRoundsAndRejoinSnapshots()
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

        RecordingClient host = new(1201, 12001, "WestBayHost");
        RecordingClient guest = new(1202, 12002, "OakRidgeGuest");
        clientManager.HandleNewClient(host);
        clientManager.HandleNewClient(guest);

        // Host creates table directly with Vertical TableStyle
        await frameHandler.HandleAsync(MessageFrameBuilder.CreateLobbyFrame(new CreateLobbyDto
        {
            Name = "Vertical Two-Best",
            MaxNumberOfPlayer = 2,
            Public = true,
            TableStyle = TableStyle.BLOCK,
            MatchFormat = MatchFormat.TWO_BEST,
            RoatanTableStyle = RoatanTableStyle.Vertical
        }), host);

        ResponseObjectDto<LobbyDto> createResp = host.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.CreationLobby)
            .GetObjectFromMessage<ResponseObjectDto<LobbyDto>>();
        int lobbyId = createResp.Object!.Id;
        Assert.Equal(RoatanTableStyle.Vertical, createResp.Object.RoatanTableStyle);

        lobbyManager.AddPlayerToLobby(guest, lobbyId);
        lobbyManager.ReadyPlayerStateChange(host, lobbyId);
        lobbyManager.ReadyPlayerStateChange(guest, lobbyId);

        host.SentFrames.Clear();
        guest.SentFrames.Clear();

        // Launch match -> Round 1 starts with Vertical locked
        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), host);

        Game? game = gameManager.GetForClient(host);
        Assert.NotNull(game);
        Assert.Equal(RoatanTableStyle.Vertical, game!.RoatanTableStyle);
        Assert.Equal(1, game.HandNumber);

        // Opening pose in Vertical mode respects Option A: double -> Horizontal perpendicular; non-double -> VerticalUp
        GameMove r1Opener = game.MoveHistory.MoveHistory[0];
        if (r1Opener.Domino.IsDouble())
        {
            Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, r1Opener.Orientation);
        }
        else
        {
            Assert.Equal(Orientation.VerticalUp, r1Opener.Orientation);
        }

        // Initial DominoDistribution + SyncMatchState push both carry RoatanTableStyle = Vertical
        HandDto r1HandDto = host.SentFrames
            .Last(f => f.CommandType == FrameCommandType.DominoDistribution)
            .GetObjectFromMessage<HandDto>();
        Assert.Equal(RoatanTableStyle.Vertical, r1HandDto.RoatanTableStyle);

        RejoinMatchSnapshotDto r1Snap = host.SentFrames
            .Last(f => f.CommandType == FrameCommandType.SyncMatchState)
            .GetObjectFromMessage<RejoinMatchSnapshotDto>();
        Assert.Equal(RoatanTableStyle.Vertical, r1Snap.RoatanTableStyle);

        // Mid-match UpdateLobbySettings attempt MUST be rejected
        host.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.UpdateLobbySettingsFrame(new LobbySettingsUpdateDto
        {
            LobbyId = game.Id,
            TableStyle = RoatanTableStyle.Horizontal
        }), host);

        ResponseDto midMatchReject = host.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.UpdateLobbySettings)
            .GetObjectFromMessage<ResponseDto>();
        Assert.False(midMatchReject.OkResult);
        Assert.Equal(RoatanTableStyle.Vertical, game.RoatanTableStyle);

        // Finish Round 1 -> advance to Round 2 -> verify Vertical persists into Round 2!
        game.ClearOpeningPresentationWindow();
        GamePlayer activePlayer = game.PlayerPlaying;
        RecordingClient activeClient = activePlayer.Id == host.User!.Id ? host : guest;
        (int Left, int Right)? openEnds = game.GetOpenEnds();
        Assert.NotNull(openEnds);

        Domino winTile = new(openEnds!.Value.Left, (openEnds.Value.Left + 1) % 7);
        activePlayer.Hand.Clear();
        activePlayer.Hand.Add(winTile);
        GameMove winMove = game.GetPlayerPossibleMoves(activePlayer).First();

        await frameHandler.HandleAsync(MessageFrameBuilder.PlayerPlaysFrame(new PlayerPlayDto
        {
            IdUserPlayed = activePlayer.Id,
            PlayActionType = PlayActionType.PlaceDomino,
            Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = winTile.Side1, Side2 = winTile.Side2 },
                Row = winMove.Row,
                Col = winMove.Col,
                Orientation = winMove.Orientation,
                PlayerId = activePlayer.Id
            }
        }), activeClient);

        Assert.True(game.IsAwaitingNextRound);
        host.SentFrames.Clear();
        guest.SentFrames.Clear();

        // Trigger Round 2 via ReadyInGame
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyInGameFrame(), guest);
        Assert.Equal(2, game.HandNumber);
        Assert.Equal(RoatanTableStyle.Vertical, game.RoatanTableStyle);

        GameMove r2Opener = game.MoveHistory.MoveHistory[0];
        if (r2Opener.Domino.IsDouble())
        {
            Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, r2Opener.Orientation);
        }
        else
        {
            Assert.Equal(Orientation.VerticalUp, r2Opener.Orientation);
        }

        RejoinMatchSnapshotDto r2PushSnap = guest.SentFrames
            .Last(f => f.CommandType == FrameCommandType.SyncMatchState)
            .GetObjectFromMessage<RejoinMatchSnapshotDto>();
        Assert.Equal(2, r2PushSnap.HandNumber);
        Assert.Equal(RoatanTableStyle.Vertical, r2PushSnap.RoatanTableStyle);

        // Mid-match disconnect & rejoin snapshot preserves Vertical TableStyle
        GamePlayer guestSeat = game.Players.First(p => p.Id == guest.User!.Id);
        Assert.True(game.MarkPlayerDisconnected(guestSeat.Id));

        guest.SentFrames.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.RejoinMatchFrame(new RejoinSessionRequestDto
        {
            MatchId = game.Id,
            PlayerId = guestSeat.Id,
            ReconnectToken = guestSeat.ReconnectToken
        }), guest);

        ResponseObjectDto<RejoinMatchSnapshotDto> rejoinResp = guest.SentFrames
            .First(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.RejoinMatch)
            .GetObjectFromMessage<ResponseObjectDto<RejoinMatchSnapshotDto>>();
        Assert.True(rejoinResp.OkResult);
        Assert.NotNull(rejoinResp.Object);
        Assert.Equal(2, rejoinResp.Object!.HandNumber);
        Assert.Equal(RoatanTableStyle.Vertical, rejoinResp.Object.RoatanTableStyle);
    }

    [Fact]
    public void DeterministicServerSerpentineLayout_HorizontalAndVertical_FollowOpeningDoublePerpendicularAndTwoStepFolds()
    {
        // --- 1. HORIZONTAL TABLE STYLE ---
        List<GamePlayer> hPlayers =
        [
            new GamePlayer(new User("h1@roatan.test", "H1") { Id = 1 }),
            new GamePlayer(new User("h2@roatan.test", "H2") { Id = 2 })
        ];
        Game hGame = new(1, hPlayers, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.TWO_BEST, seed: 10, roatanTableStyle: RoatanTableStyle.Horizontal);

        // Force opening double [6|6] -> MUST sit perpendicular vertical (PerpendicularVerticalFromLeft)
        hPlayers[0].Hand.Add(new Domino(6, 6));
        hPlayers[1].Hand.Add(new Domino(6, 1));
        hGame.PlaceFirstDomino();
        Assert.Equal(Orientation.PerpendicularVerticalFromLeft, hGame.MoveHistory.MoveHistory[0].Orientation);

        // Grow Branch 1 (+X) across 6 tiles -> must grow HorizontalRight, fold 2 steps VerticalUp, and reverse HorizontalLeft
        int[] hChainPips = [6, 1, 2, 3, 4, 5, 0, 2];
        List<Orientation> hBranch1Orientations = [];
        for (int i = 0; i < hChainPips.Length - 1; i++)
        {
            hGame.NextTurn();
            GamePlayer actor = hGame.PlayerPlaying;
            Domino tile = new(hChainPips[i], hChainPips[i + 1]);
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = hGame.GetPlayerPossibleMoves(actor);
            // Each open end yields strictly 1 deterministic orientation (no horizontal/vertical ambiguity)
            Assert.Equal(moves.Select(m => (m.Row, m.Col)).Distinct().Count(), moves.Count);
            GameMove branch1Move = moves.First(m => m.BranchSide == 1);
            Assert.True(hGame.PlaceDomino(branch1Move));
            hBranch1Orientations.Add(branch1Move.Orientation);
        }

        // Expect: HorizontalRight x2 -> VerticalUp x2 (2-step fold) -> HorizontalLeft (reversed!)
        Assert.Equal(Orientation.HorizontalRight, hBranch1Orientations[0]);
        Assert.Equal(Orientation.HorizontalRight, hBranch1Orientations[1]);
        Assert.Equal(Orientation.VerticalUp, hBranch1Orientations[2]);
        Assert.Equal(Orientation.VerticalUp, hBranch1Orientations[3]);
        Assert.Equal(Orientation.HorizontalLeft, hBranch1Orientations[4]);

        // --- 2. VERTICAL TABLE STYLE ---
        List<GamePlayer> vPlayers =
        [
            new GamePlayer(new User("v1@roatan.test", "V1") { Id = 11 }),
            new GamePlayer(new User("v2@roatan.test", "V2") { Id = 12 })
        ];
        Game vGame = new(2, vPlayers, GameMode.UnRanked, TableStyle.BLOCK, MatchFormat.TWO_BEST, seed: 20, roatanTableStyle: RoatanTableStyle.Vertical);

        // Force opening double [6|6] -> MUST sit perpendicular horizontal (PerpendicularHorizontalFromBottom)
        vPlayers[0].Hand.Add(new Domino(6, 6));
        vPlayers[1].Hand.Add(new Domino(6, 1));
        vGame.PlaceFirstDomino();
        Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, vGame.MoveHistory.MoveHistory[0].Orientation);

        // Grow Branch 1 (Up) across 6 tiles -> must grow VerticalUp, fold 2 steps HorizontalRight, and reverse VerticalDown
        int[] vChainPips = [6, 1, 2, 3, 4, 5, 0, 2];
        List<Orientation> vBranch1Orientations = [];
        for (int i = 0; i < vChainPips.Length - 1; i++)
        {
            vGame.NextTurn();
            GamePlayer actor = vGame.PlayerPlaying;
            Domino tile = new(vChainPips[i], vChainPips[i + 1]);
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = vGame.GetPlayerPossibleMoves(actor);
            // Each open end yields strictly 1 deterministic orientation
            Assert.Equal(moves.Select(m => (m.Row, m.Col)).Distinct().Count(), moves.Count);
            GameMove branch1Move = moves.First(m => m.BranchSide == 1);
            Assert.True(vGame.PlaceDomino(branch1Move));
            vBranch1Orientations.Add(branch1Move.Orientation);
        }

        // Expect: VerticalUp x2 -> HorizontalRight x2 (2-step fold) -> VerticalDown (reversed!)
        Assert.Equal(Orientation.VerticalUp, vBranch1Orientations[0]);
        Assert.Equal(Orientation.VerticalUp, vBranch1Orientations[1]);
        Assert.Equal(Orientation.HorizontalRight, vBranch1Orientations[2]);
        Assert.Equal(Orientation.HorizontalRight, vBranch1Orientations[3]);
        Assert.Equal(Orientation.VerticalDown, vBranch1Orientations[4]);
    }

    [Fact]
    public void CornerTurnDoubleHinge_HorizontalTableStyle_BothBranchesAndEnterExitTurns()
    {
        GameGridDto grid = new(60, 60);
        DominoPlacer placer = new(grid, RoatanTableStyle.Horizontal);
        GamePlayer actor = new(new User("ch1@roatan.test", "CH1") { Id = 201 });

        // Opener [6|6] -> straight-run perpendicular vertical at (30, 30)
        Domino opener = new(6, 6);
        actor.Hand.Add(opener);
        placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.PerpendicularVerticalFromLeft, actor.Id));
        Assert.Equal(Orientation.PerpendicularVerticalFromLeft, placer.MoveHistory.MoveHistory[0].Orientation);

        GameMove PlayOnBranch(Domino tile, int branchSide)
        {
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
            GameMove move = moves.First(m => m.BranchSide == branchSide);
            Assert.True(placer.PlaceDomino(actor, move));
            return move;
        }

        // --- Branch 1 (+X -> VerticalUp -> HorizontalLeft) ---
        // Straight horizontal run to right margin
        GameMove h1 = PlayOnBranch(new Domino(6, 1), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h1.Orientation);
        Assert.Equal((30, 31), (h1.Row, h1.Col));

        GameMove h2 = PlayOnBranch(new Domino(1, 2), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h2.Orientation);
        Assert.Equal((30, 33), (h2.Row, h2.Col));

        // Entering Horizontal -> Vertical corner with double [2|2]:
        // Must orient HORIZONTAL (parallel to incoming row), stepped 1 row UP flush with outer half (30, 34) -> (29, 34) HorizontalLeft
        GameMove cornerEnter = PlayOnBranch(new Domino(2, 2), branchSide: 1);
        Assert.Equal(Orientation.HorizontalLeft, cornerEnter.Orientation);
        Assert.Equal((29, 34), (cornerEnter.Row, cornerEnter.Col));
        Assert.Equal(2, grid.Grid[29][34]);
        Assert.Equal(2, grid.Grid[29][33]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[30][35]);

        // Next tile [2|3] attaches vertically flush against opposite (top) long face of corner double -> (28, 34) VerticalUp
        GameMove v1 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
        Assert.Equal(Orientation.VerticalUp, v1.Orientation);
        Assert.Equal((28, 34), (v1.Row, v1.Col));

        // Mid-run vertical double [3|3] stays PERPENDICULAR (Horizontal across straight vertical run)
        GameMove midVertDouble = PlayOnBranch(new Domino(3, 3), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, midVertDouble.Orientation);
        Assert.Equal((26, 34), (midVertDouble.Row, midVertDouble.Col));

        // Second vertical step [3|4] completes the 2-step vertical fold -> (25, 34) VerticalUp (outer half at (24, 34))
        GameMove v2 = PlayOnBranch(new Domino(3, 4), branchSide: 1);
        Assert.Equal(Orientation.VerticalUp, v2.Orientation);
        Assert.Equal((25, 34), (v2.Row, v2.Col));

        // Exiting Vertical -> Horizontal corner with double [4|4]:
        // Must orient VERTICAL (parallel to incoming column), stepped 1 col LEFT flush with outer half (24, 34) -> (24, 33) VerticalDown
        GameMove cornerExit = PlayOnBranch(new Domino(4, 4), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, cornerExit.Orientation);
        Assert.Equal((24, 33), (cornerExit.Row, cornerExit.Col));
        Assert.Equal(4, grid.Grid[24][33]);
        Assert.Equal(4, grid.Grid[25][33]);

        // Next tile [4|5] attaches horizontally flush against opposite (left) long face -> (24, 32) HorizontalLeft
        GameMove rev1 = PlayOnBranch(new Domino(4, 5), branchSide: 1);
        Assert.Equal(Orientation.HorizontalLeft, rev1.Orientation);
        Assert.Equal((24, 32), (rev1.Row, rev1.Col));

        // --- Branch 0 (-X -> VerticalDown) ---
        GameMove l1 = PlayOnBranch(new Domino(6, 0), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, l1.Orientation);
        Assert.Equal((30, 29), (l1.Row, l1.Col));

        GameMove l2 = PlayOnBranch(new Domino(0, 5), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, l2.Orientation);
        Assert.Equal((30, 27), (l2.Row, l2.Col));

        // Entering HorizontalLeft -> VerticalDown corner with double [5|5]:
        // Oriented HORIZONTAL (HorizontalRight), stepped 1 row DOWN flush with outer half (30, 26) -> (31, 26)
        GameMove leftCornerEnter = PlayOnBranch(new Domino(5, 5), branchSide: 0);
        Assert.Equal(Orientation.HorizontalRight, leftCornerEnter.Orientation);
        Assert.Equal((31, 26), (leftCornerEnter.Row, leftCornerEnter.Col));
        Assert.Equal(5, grid.Grid[31][26]);
        Assert.Equal(5, grid.Grid[31][27]);

        // Next tile [5|1] attaches vertically down flush against opposite (bottom) long face -> (32, 26) VerticalDown
        GameMove leftV1 = PlayOnBranch(new Domino(5, 1), branchSide: 0);
        Assert.Equal(Orientation.VerticalDown, leftV1.Orientation);
        Assert.Equal((32, 26), (leftV1.Row, leftV1.Col));
    }

    [Fact]
    public void CornerTurnDoubleHinge_VerticalTableStyle_BothBranchesAndEnterExitTurns()
    {
        GameGridDto grid = new(60, 60);
        DominoPlacer placer = new(grid, RoatanTableStyle.Vertical);
        GamePlayer actor = new(new User("cv1@roatan.test", "CV1") { Id = 301 });

        // Opener [6|6] -> straight-run perpendicular horizontal at (30, 30)
        Domino opener = new(6, 6);
        actor.Hand.Add(opener);
        placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.PerpendicularHorizontalFromBottom, actor.Id));
        Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, placer.MoveHistory.MoveHistory[0].Orientation);

        GameMove PlayOnBranch(Domino tile, int branchSide)
        {
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
            GameMove move = moves.First(m => m.BranchSide == branchSide);
            Assert.True(placer.PlaceDomino(actor, move));
            return move;
        }

        // --- Branch 1 (VerticalUp -> HorizontalRight -> VerticalDown) ---
        GameMove v1 = PlayOnBranch(new Domino(6, 1), branchSide: 1);
        Assert.Equal(Orientation.VerticalUp, v1.Orientation);
        Assert.Equal((29, 30), (v1.Row, v1.Col));

        GameMove v2 = PlayOnBranch(new Domino(1, 2), branchSide: 1);
        Assert.Equal(Orientation.VerticalUp, v2.Orientation);
        Assert.Equal((27, 30), (v2.Row, v2.Col));

        // Entering VerticalUp -> HorizontalRight corner with double [2|2]:
        // Must orient VERTICAL (VerticalDown, parallel to incoming column), stepped 1 col RIGHT flush with outer half (26, 30) -> (26, 31)
        GameMove cornerEnter = PlayOnBranch(new Domino(2, 2), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, cornerEnter.Orientation);
        Assert.Equal((26, 31), (cornerEnter.Row, cornerEnter.Col));
        Assert.Equal(2, grid.Grid[26][31]);
        Assert.Equal(2, grid.Grid[27][31]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[25][30]);

        // Next tile [2|3] attaches horizontally flush against opposite (right) long face -> (26, 32) HorizontalRight
        GameMove h1 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h1.Orientation);
        Assert.Equal((26, 32), (h1.Row, h1.Col));

        // Mid-run horizontal double [3|3] stays PERPENDICULAR (Vertical across straight horizontal run)
        GameMove midHorizDouble = PlayOnBranch(new Domino(3, 3), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularVerticalFromLeft, midHorizDouble.Orientation);
        Assert.Equal((26, 34), (midHorizDouble.Row, midHorizDouble.Col));

        // Second horizontal fold tile [3|4] completes the 2-step horizontal fold -> (26, 35) HorizontalRight (outer half at (26, 36))
        GameMove h2 = PlayOnBranch(new Domino(3, 4), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h2.Orientation);
        Assert.Equal((26, 35), (h2.Row, h2.Col));

        // Exiting HorizontalRight -> VerticalDown corner with double [4|4]:
        // Must orient HORIZONTAL (HorizontalLeft, parallel to incoming row), stepped 1 row DOWN flush with outer half (26, 36) -> (27, 36)
        GameMove cornerExit = PlayOnBranch(new Domino(4, 4), branchSide: 1);
        Assert.Equal(Orientation.HorizontalLeft, cornerExit.Orientation);
        Assert.Equal((27, 36), (cornerExit.Row, cornerExit.Col));
        Assert.Equal(4, grid.Grid[27][36]);
        Assert.Equal(4, grid.Grid[27][35]);

        // Next tile [4|5] attaches vertically flush against opposite (bottom) long face -> (28, 36) VerticalDown
        GameMove rev1 = PlayOnBranch(new Domino(4, 5), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, rev1.Orientation);
        Assert.Equal((28, 36), (rev1.Row, rev1.Col));

        // --- Branch 0 (VerticalDown -> HorizontalLeft) ---
        GameMove d1 = PlayOnBranch(new Domino(6, 0), branchSide: 0);
        Assert.Equal(Orientation.VerticalDown, d1.Orientation);
        Assert.Equal((31, 30), (d1.Row, d1.Col));

        GameMove d2 = PlayOnBranch(new Domino(0, 5), branchSide: 0);
        Assert.Equal(Orientation.VerticalDown, d2.Orientation);
        Assert.Equal((33, 30), (d2.Row, d2.Col));

        // Entering VerticalDown -> HorizontalLeft corner with double [5|5]:
        // Oriented VERTICAL (VerticalUp), stepped 1 col LEFT flush with outer half (34, 30) -> (34, 29)
        GameMove downCornerEnter = PlayOnBranch(new Domino(5, 5), branchSide: 0);
        Assert.Equal(Orientation.VerticalUp, downCornerEnter.Orientation);
        Assert.Equal((34, 29), (downCornerEnter.Row, downCornerEnter.Col));
        Assert.Equal(5, grid.Grid[34][29]);
        Assert.Equal(5, grid.Grid[33][29]);

        // Next tile [5|1] attaches horizontally flush against opposite (left) long face -> (34, 28) HorizontalLeft
        GameMove downH1 = PlayOnBranch(new Domino(5, 1), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, downH1.Orientation);
        Assert.Equal((34, 28), (downH1.Row, downH1.Col));
    }
}
