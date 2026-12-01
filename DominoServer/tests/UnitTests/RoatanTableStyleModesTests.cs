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

        // Grow Branch 1 (+X, Right end) alone -> hits 5-cell (~2.5-tile) single-arm cap after 2 HorizontalRight tiles,
        // bridges VerticalDown x2 and breaks HorizontalLeft on the 3rd tile of the turn with ~3.0x row spacing.
        int[] hChainPips = [6, 1, 2, 3, 4, 5, 0, 2];
        List<GameMove> hBranch1Moves = [];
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
            hBranch1Moves.Add(branch1Move);
        }

        // Expect: HorizontalRight x2 -> VerticalDown x2 (2-tile bridge) -> HorizontalLeft on 3rd bridge tile (row 33)
        Assert.Equal(Orientation.HorizontalRight, hBranch1Moves[0].Orientation);
        Assert.Equal(Orientation.HorizontalRight, hBranch1Moves[1].Orientation);
        Assert.Equal(Orientation.VerticalDown, hBranch1Moves[2].Orientation);
        Assert.Equal(Orientation.VerticalDown, hBranch1Moves[3].Orientation);
        Assert.Equal(Orientation.HorizontalLeft, hBranch1Moves[4].Orientation);
        Assert.Equal(33, hBranch1Moves[4].Row);
        double hRowSpacingTileWidths = (hBranch1Moves[4].Row - 30) * 65.0 / 62.0;
        Assert.InRange(hRowSpacingTileWidths, 2.75, 3.50);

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

        // Grow Branch 1 (Up) alone -> hits single-arm center-spine cap (~5 tiles, 10 cells) after 5 VerticalUp tiles,
        // bridges HorizontalRight x2 and breaks VerticalDown on the 3rd tile of the turn with 1.25x-1.85x clear gap.
        int[] vChainPips = [6, 1, 2, 3, 4, 5, 0, 2, 4];
        List<GameMove> vBranch1Moves = [];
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
            vBranch1Moves.Add(branch1Move);
        }

        // Expect: VerticalUp x5 (single-arm center-spine cap ~5 tiles) -> HorizontalRight x2 -> VerticalDown on 3rd bridge tile (col 33)
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(Orientation.VerticalUp, vBranch1Moves[i].Orientation);
            Assert.Equal(30, vBranch1Moves[i].Col);
        }
        Assert.Equal(Orientation.HorizontalRight, vBranch1Moves[5].Orientation);
        Assert.Equal(Orientation.HorizontalRight, vBranch1Moves[6].Orientation);
        Assert.Equal(Orientation.VerticalDown, vBranch1Moves[7].Orientation);
        Assert.Equal(33, vBranch1Moves[7].Col);

        // Verify clear horizontal gap between Column 1 outer edge (30 + 1.0 with opening double) and Column 2 inner edge (33 - 0.5)
        double gridClearGap = (vBranch1Moves[7].Col - 0.5) - (30 + 1.0);
        Assert.InRange(gridClearGap, DominoPlacer.VerticalBridgeMinClearGapTileWidths, DominoPlacer.VerticalBridgeMaxClearGapTileWidths);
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

        // --- Branch 1 (+X -> VerticalDown -> HorizontalLeft) ---
        // Single-arm center-row cap (5 cells): opener double (1 cell) + 2 HorizontalRight tiles (4 cells) = 5 cells -> fold Down!
        GameMove h1 = PlayOnBranch(new Domino(6, 1), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h1.Orientation);
        Assert.Equal((30, 31), (h1.Row, h1.Col));

        GameMove h2 = PlayOnBranch(new Domino(1, 2), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h2.Orientation);
        Assert.Equal((30, 33), (h2.Row, h2.Col));

        // Entering HorizontalRight -> VerticalDown corner with double [2|2]:
        // Must orient HORIZONTAL (PerpendicularHorizontalFromTop), stepped 1 row DOWN and staggered 1 cell RIGHT
        // from outer half (30, 34) -> center (31, 35) so ONLY trailing left half (31, 34) touches (30, 34)
        // and non-matching half (30, 33) is never touched!
        GameMove cornerEnter = PlayOnBranch(new Domino(2, 2), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularHorizontalFromTop, cornerEnter.Orientation);
        Assert.Equal((31, 35), (cornerEnter.Row, cornerEnter.Col));
        Assert.Equal(2, grid.Grid[31][34]);
        Assert.Equal(2, grid.Grid[31][35]);
        Assert.Equal(2, grid.Grid[31][36]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[31][33]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[30][35]);

        // 2nd bridge tile [2|3] attaches vertically CENTERED on the corner double's bottom long face -> (32, 35) VerticalDown
        // Outer half lands at row 33 (1.50x clear gap over opener vertical double!)
        GameMove v2 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, v2.Orientation);
        Assert.Equal((32, 35), (v2.Row, v2.Col));

        // 3rd tile of the turn [3|3] breaks 90 degrees horizontally as a staggered vertical corner-turn exit double:
        // stepped 1 col LEFT and shifted 1 row DOWN from v2 outer half (33, 35) -> center (34, 34) PerpendicularVerticalFromRight
        // so ONLY trailing top half (33, 34) touches (33, 35), leaving (32, 34) empty beside v2's non-matching '2' half!
        GameMove cornerExit = PlayOnBranch(new Domino(3, 3), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularVerticalFromRight, cornerExit.Orientation);
        Assert.Equal((34, 34), (cornerExit.Row, cornerExit.Col));
        Assert.Equal(3, grid.Grid[33][34]);
        Assert.Equal(3, grid.Grid[34][34]);
        Assert.Equal(3, grid.Grid[35][34]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[32][34]);

        // Next tile [3|5] attaches horizontally CENTERED on the corner double's left long face -> (34, 33) HorizontalLeft
        GameMove rev1 = PlayOnBranch(new Domino(3, 5), branchSide: 1);
        Assert.Equal(Orientation.HorizontalLeft, rev1.Orientation);
        Assert.Equal((34, 33), (rev1.Row, rev1.Col));

        // --- Branch 0 (-X -> VerticalUp -> HorizontalRight) ---
        GameMove l1 = PlayOnBranch(new Domino(6, 0), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, l1.Orientation);
        Assert.Equal((30, 29), (l1.Row, l1.Col));

        GameMove l2 = PlayOnBranch(new Domino(0, 5), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, l2.Orientation);
        Assert.Equal((30, 27), (l2.Row, l2.Col));

        // Entering HorizontalLeft -> VerticalUp corner with double [5|5]:
        // Oriented HORIZONTAL (PerpendicularHorizontalFromBottom), stepped 1 row UP and staggered 1 col LEFT
        // from outer half (30, 26) -> center (29, 25) so ONLY trailing right half (29, 26) touches (30, 26)!
        GameMove leftCornerEnter = PlayOnBranch(new Domino(5, 5), branchSide: 0);
        Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, leftCornerEnter.Orientation);
        Assert.Equal((29, 25), (leftCornerEnter.Row, leftCornerEnter.Col));
        Assert.Equal(5, grid.Grid[29][24]);
        Assert.Equal(5, grid.Grid[29][25]);
        Assert.Equal(5, grid.Grid[29][26]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[29][27]);

        // 2nd bridge tile [5|1] attaches vertically UP CENTERED on the corner double's top long face -> (28, 25) VerticalUp
        GameMove leftV2 = PlayOnBranch(new Domino(5, 1), branchSide: 0);
        Assert.Equal(Orientation.VerticalUp, leftV2.Orientation);
        Assert.Equal((28, 25), (leftV2.Row, leftV2.Col));

        // 3rd tile [1|1] breaks 90 degrees back HorizontalRight as a staggered vertical corner-turn exit double:
        // stepped 1 col RIGHT and shifted 1 row UP from leftV2 outer half (27, 25) -> center (26, 26) PerpendicularVerticalFromLeft
        GameMove leftCornerExit = PlayOnBranch(new Domino(1, 1), branchSide: 0);
        Assert.Equal(Orientation.PerpendicularVerticalFromLeft, leftCornerExit.Orientation);
        Assert.Equal((26, 26), (leftCornerExit.Row, leftCornerExit.Col));
        Assert.Equal(1, grid.Grid[25][26]);
        Assert.Equal(1, grid.Grid[26][26]);
        Assert.Equal(1, grid.Grid[27][26]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[28][26]);

        // Next tile [1|4] attaches horizontally CENTERED on the corner double's right long face -> (26, 27) HorizontalRight
        GameMove leftRev1 = PlayOnBranch(new Domino(1, 4), branchSide: 0);
        Assert.Equal(Orientation.HorizontalRight, leftRev1.Orientation);
        Assert.Equal((26, 27), (leftRev1.Row, leftRev1.Col));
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
        // Single-arm center-spine cap (~5 tiles = 10 cells): opener double (1 cell) + 5 VerticalUp tiles (10 cells) = 11 cells -> fold!
        int[] upPips = [6, 1, 2, 3, 4, 2];
        for (int i = 0; i < 5; i++)
        {
            GameMove vMove = PlayOnBranch(new Domino(upPips[i], upPips[i + 1]), branchSide: 1);
            Assert.Equal(Orientation.VerticalUp, vMove.Orientation);
            Assert.Equal((29 - i * 2, 30), (vMove.Row, vMove.Col));
        }

        // Entering VerticalUp -> HorizontalRight corner with double [2|2] once ~5-tile single-arm cap is reached:
        // Must orient VERTICAL (PerpendicularVerticalFromLeft), stepped 1 col RIGHT and staggered 1 row UP
        // from outer half (20, 30) -> center (19, 31) so ONLY trailing bottom half (20, 31) touches (20, 30),
        // leaving (21, 31) empty beside the previous tile's non-matching '4' half!
        GameMove cornerEnter = PlayOnBranch(new Domino(2, 2), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularVerticalFromLeft, cornerEnter.Orientation);
        Assert.Equal((19, 31), (cornerEnter.Row, cornerEnter.Col));
        Assert.Equal(2, grid.Grid[18][31]);
        Assert.Equal(2, grid.Grid[19][31]);
        Assert.Equal(2, grid.Grid[20][31]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[21][31]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[19][30]);

        // 2nd bridge tile [2|3] attaches horizontally CENTERED on the corner double's right long face -> (19, 32) HorizontalRight
        // Outer half lands at col 33, achieving 1.50x tile-width clear gap (within 1.25x-1.85x)!
        GameMove h1 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, h1.Orientation);
        Assert.Equal((19, 32), (h1.Row, h1.Col));

        // 3rd tile of the turn [3|3] breaks 90 degrees vertically as a staggered horizontal corner-turn exit double:
        // stepped 1 row DOWN and shifted 1 col RIGHT from h1 outer half (19, 33) -> center (20, 34) PerpendicularHorizontalFromTop
        // so ONLY trailing left half (20, 33) touches (19, 33), leaving (20, 32) empty beside h1's non-matching '2' half!
        GameMove cornerExit = PlayOnBranch(new Domino(3, 3), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularHorizontalFromTop, cornerExit.Orientation);
        Assert.Equal((20, 34), (cornerExit.Row, cornerExit.Col));
        Assert.Equal(3, grid.Grid[20][33]);
        Assert.Equal(3, grid.Grid[20][34]);
        Assert.Equal(3, grid.Grid[20][35]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[20][32]);

        // Next tile [3|4] attaches vertically CENTERED on the corner double's bottom long face -> (21, 34) VerticalDown
        GameMove rev1 = PlayOnBranch(new Domino(3, 4), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, rev1.Orientation);
        Assert.Equal((21, 34), (rev1.Row, rev1.Col));

        // Verify staggered corner-turn exit double and Column 2 clear Column 1's outer edge cleanly
        double rightCornerInnerClearGap = (cornerExit.Col - 1.0) - (30 + 1.0);
        Assert.True(rightCornerInnerClearGap >= DominoPlacer.VerticalBridgeMinClearGapTileWidths);
        double rightBranchClearGap = (rev1.Col - 0.5) - (30 + 1.0);
        Assert.True(rightBranchClearGap >= DominoPlacer.VerticalBridgeMinClearGapTileWidths);

        // --- Branch 0 (VerticalDown -> HorizontalLeft -> VerticalUp) ---
        // Combined center spine already has 11 cells (row 20..30); 3 VerticalDown tiles reach 17 cells (>= 16 combined cap -> fold!)
        int[] downPips = [6, 0, 4, 5];
        for (int i = 0; i < 3; i++)
        {
            GameMove dMove = PlayOnBranch(new Domino(downPips[i], downPips[i + 1]), branchSide: 0);
            Assert.Equal(Orientation.VerticalDown, dMove.Orientation);
            Assert.Equal((31 + i * 2, 30), (dMove.Row, dMove.Col));
        }

        // Entering VerticalDown -> HorizontalLeft corner with double [5|5]:
        // Oriented VERTICAL (PerpendicularVerticalFromRight), stepped 1 col LEFT and staggered 1 row DOWN
        // from outer half (36, 30) -> center (37, 29) so ONLY trailing top half (36, 29) touches (36, 30)!
        GameMove downCornerEnter = PlayOnBranch(new Domino(5, 5), branchSide: 0);
        Assert.Equal(Orientation.PerpendicularVerticalFromRight, downCornerEnter.Orientation);
        Assert.Equal((37, 29), (downCornerEnter.Row, downCornerEnter.Col));
        Assert.Equal(5, grid.Grid[36][29]);
        Assert.Equal(5, grid.Grid[37][29]);
        Assert.Equal(5, grid.Grid[38][29]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[35][29]);

        // 2nd bridge tile [5|1] attaches horizontally CENTERED on the corner double's left long face -> (37, 28) HorizontalLeft
        GameMove downH1 = PlayOnBranch(new Domino(5, 1), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, downH1.Orientation);
        Assert.Equal((37, 28), (downH1.Row, downH1.Col));

        // 3rd tile [1|1] breaks 90 degrees back VerticalUp as a staggered horizontal corner-turn exit double:
        // stepped 1 row UP and shifted 1 col LEFT from downH1 outer half (37, 27) -> center (36, 26) PerpendicularHorizontalFromBottom
        GameMove downCornerExit = PlayOnBranch(new Domino(1, 1), branchSide: 0);
        Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, downCornerExit.Orientation);
        Assert.Equal((36, 26), (downCornerExit.Row, downCornerExit.Col));
        Assert.Equal(1, grid.Grid[36][25]);
        Assert.Equal(1, grid.Grid[36][26]);
        Assert.Equal(1, grid.Grid[36][27]);
        Assert.Equal(GameGridDto.EmptySpotValue, grid.Grid[36][28]);

        // Next tile [1|2] attaches vertically CENTERED on the corner double's top long face -> (35, 26) VerticalUp
        GameMove downRev1 = PlayOnBranch(new Domino(1, 2), branchSide: 0);
        Assert.Equal(Orientation.VerticalUp, downRev1.Orientation);
        Assert.Equal((35, 26), (downRev1.Row, downRev1.Col));

        double leftCornerInnerClearGap = (30 - 1.0) - (downCornerExit.Col + 1.0);
        Assert.True(leftCornerInnerClearGap >= DominoPlacer.VerticalBridgeMinClearGapTileWidths);
        double leftBranchClearGap = (30 - 1.0) - (downRev1.Col + 0.5);
        Assert.True(leftBranchClearGap >= DominoPlacer.VerticalBridgeMinClearGapTileWidths);
    }

    [Fact]
    public void VerticalTableStyle_EnforcesSixteenCellColumnCapWithPerpendicularDoubles_AndThirdTileVerticalBreak()
    {
        GameGridDto grid = new(60, 60);
        DominoPlacer placer = new(grid, RoatanTableStyle.Vertical);
        GamePlayer actor = new(new User("vcap@roatan.test", "VCap") { Id = 401 });

        // Opener [6|6] sits perpendicular horizontal at (30, 30) -> contributes 1 vertical cell (0.5 standard tile) and protrudes to col 31.0 / 29.0
        Domino opener = new(6, 6);
        actor.Hand.Add(opener);
        placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.PerpendicularHorizontalFromBottom, actor.Id));

        GameMove PlayOnBranch(Domino tile, int branchSide)
        {
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
            GameMove move = moves.First(m => m.BranchSide == branchSide);
            Assert.True(placer.PlaceDomino(actor, move));
            return move;
        }

        // Grow Branch 1 (VerticalUp) alone on the center spine with 3 standard vertical tiles (6 cells) + 3 mid-column perpendicular doubles (3 cells)
        // plus opener double (1 cell) = EXACTLY 10 cells (5.0 standard vertical tiles single-arm cap) -> next move MUST turn HorizontalRight!
        (int A, int B, bool IsDouble)[] spineSequence =
        [
            (6, 1, false), // span: 1 + 2 = 3
            (1, 1, true),  // span: 3 + 1 = 4 (perpendicular horizontal double)
            (1, 2, false), // span: 4 + 2 = 6
            (2, 2, true),  // span: 6 + 1 = 7 (perpendicular horizontal double)
            (2, 3, false), // span: 7 + 2 = 9
            (3, 3, true)   // span: 9 + 1 = 10 (5.0 standard vertical tiles single-arm cap reached!)
        ];

        List<GameMove> col1Moves = [];
        foreach ((int a, int b, bool isDouble) in spineSequence)
        {
            GameMove m = PlayOnBranch(new Domino(a, b), branchSide: 1);
            col1Moves.Add(m);
            Assert.Equal(30, m.Col);
            Assert.Equal(isDouble ? Orientation.PerpendicularHorizontalFromBottom : Orientation.VerticalUp, m.Orientation);
        }

        // Verify single-arm vertical span is 10 cells (row 30 down to row 21), and final tip is perpendicular double [3|3] at (21, 30);
        // MoveValidator prevents horizontal cap flush over a protruding double so next vertical tile [3|2] extends to row 19 before turning right!
        Assert.Equal(10, 30 - col1Moves[^1].Row + 1);
        GameMove clearDoubleTip = PlayOnBranch(new Domino(3, 2), branchSide: 1);
        Assert.Equal(Orientation.VerticalUp, clearDoubleTip.Orientation);
        Assert.Equal((20, 30), (clearDoubleTip.Row, clearDoubleTip.Col));

        // 2-tile horizontal bridge -> 3rd tile breaks 90 deg vertically into Column 2 at col 33!
        GameMove b1 = PlayOnBranch(new Domino(2, 4), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, b1.Orientation);
        Assert.Equal((18, 30), (b1.Row, b1.Col));

        GameMove b2 = PlayOnBranch(new Domino(4, 1), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, b2.Orientation);
        Assert.Equal((18, 32), (b2.Row, b2.Col));

        GameMove col2First = PlayOnBranch(new Domino(1, 5), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, col2First.Orientation);
        Assert.Equal((19, 33), (col2First.Row, col2First.Col));

        // Check BOTH grid tile-width clear gap and rendered pixel clear gap (OnlineGridCellSize=65, TileW=62, TileH=124)
        double col1OuterEdgeGrid = 30 + 1.0; // protruding perpendicular horizontal doubles
        double col2InnerEdgeGrid = col2First.Col - 0.5;
        double clearGapGridTileWidths = col2InnerEdgeGrid - col1OuterEdgeGrid;
        Assert.InRange(clearGapGridTileWidths, 1.25, 1.85);

        double col1OuterEdgePx = 62.0; // TileH * 0.5
        double col2InnerEdgePx = (col2First.Col - 30) * 65.0 - 31.0; // col offset * OnlineGridCellSize - TileW * 0.5
        double clearGapVisualTileWidths = (col2InnerEdgePx - col1OuterEdgePx) / 62.0;
        Assert.InRange(clearGapVisualTileWidths, 1.25, 1.85);

        // Verify folded Column 2 independently enforces the 16-cell (8 standard vertical tiles / 9 tiles with 1-2 doubles) cap and folds cleanly into Column 3!
        (int A, int B, bool IsDouble)[] col2Remainder =
        [
            (5, 5, true),  // span: 2 + 1 = 3 (protruding perpendicular horizontal double in Col 2!)
            (5, 3, false), // span: 3 + 2 = 5
            (3, 0, false), // span: 5 + 2 = 7
            (0, 4, false), // span: 7 + 2 = 9
            (4, 6, false), // span: 9 + 2 = 11
            (6, 3, false), // span: 11 + 2 = 13
            (3, 5, false), // span: 13 + 2 = 15
            (5, 1, false)  // span: 15 + 2 = 17 (>= 16 -> cap reached!)
        ];

        foreach ((int a, int b, bool isDouble) in col2Remainder)
        {
            GameMove m = PlayOnBranch(new Domino(a, b), branchSide: 1);
            Assert.Equal(33, m.Col);
            Assert.Equal(isDouble ? Orientation.PerpendicularHorizontalFromTop : Orientation.VerticalDown, m.Orientation);
        }

        // Next 2 moves bridge HorizontalRight, and the 3rd tile breaks VerticalUp into Column 3 at col 36!
        GameMove b2_1 = PlayOnBranch(new Domino(1, 3), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, b2_1.Orientation);
        GameMove b2_2 = PlayOnBranch(new Domino(3, 2), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, b2_2.Orientation);
        GameMove col3First = PlayOnBranch(new Domino(2, 6), branchSide: 1);
        Assert.Equal(Orientation.VerticalUp, col3First.Orientation);
        Assert.Equal(36, col3First.Col);

        double col2ToCol3ClearGapGrid = (col3First.Col - 0.5) - (33 + 1.0);
        Assert.InRange(col2ToCol3ClearGapGrid, 1.25, 1.85);
    }

    [Fact]
    public void VerticalTableStyle_SharedCenterSpineCap_AlternatingBothEnds_BreaksAtSixteenCellsAndThirdBridgeTile()
    {
        // --- CASE 1: Opening double [6|6] + 4 tiles Up + 4 tiles Down = 17 cells (9 tiles with 1 double) -> BOTH ends immediately turn horizontal ---
        {
            GameGridDto grid = new(60, 60);
            DominoPlacer placer = new(grid, RoatanTableStyle.Vertical);
            GamePlayer actor = new(new User("alt1@roatan.test", "Alt1") { Id = 501 });

            Domino opener = new(6, 6);
            actor.Hand.Add(opener);
            placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.PerpendicularHorizontalFromBottom, actor.Id));

            GameMove PlayOnBranch(Domino tile, int branchSide)
            {
                actor.Hand.Clear();
                actor.Hand.Add(tile);
                List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
                GameMove move = moves.First(m => m.BranchSide == branchSide);
                Assert.True(placer.PlaceDomino(actor, move));
                return move;
            }

            int[] upPips = [6, 1, 2, 3, 5];
            int[] downPips = [6, 0, 5, 2, 4];
            int minCenterRow = 30;
            int maxCenterRow = 30;

            for (int i = 0; i < 4; i++)
            {
                GameMove upMove = PlayOnBranch(new Domino(upPips[i], upPips[i + 1]), branchSide: 1);
                Assert.Equal(Orientation.VerticalUp, upMove.Orientation);
                Assert.Equal(30, upMove.Col);
                minCenterRow = Math.Min(minCenterRow, upMove.Row - 1);

                GameMove downMove = PlayOnBranch(new Domino(downPips[i], downPips[i + 1]), branchSide: 0);
                Assert.Equal(Orientation.VerticalDown, downMove.Orientation);
                Assert.Equal(30, downMove.Col);
                maxCenterRow = Math.Max(maxCenterRow, downMove.Row + 1);
            }

            // Combined center spine vertical span: 4 Up (8 cells) + opener double (1 cell) + 4 Down (8 cells) = 17 cells (>= 16.0x cap)!
            int combinedSpineCells = maxCenterRow - minCenterRow + 1;
            Assert.Equal(17, combinedSpineCells);

            // BOTH open ends MUST immediately turn 90 degrees horizontal on their very next move!
            GameMove upTurn1 = PlayOnBranch(new Domino(5, 3), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, upTurn1.Orientation);
            GameMove downTurn1 = PlayOnBranch(new Domino(4, 3), branchSide: 0);
            Assert.Equal(Orientation.HorizontalLeft, downTurn1.Orientation);

            // Standard 2-tile bridge ([H1] -> [H2]) -> 3rd tile IMMEDIATELY breaks 90 deg vertically with 1.25x-1.85x clear gap!
            GameMove upTurn2 = PlayOnBranch(new Domino(3, 1), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, upTurn2.Orientation);
            GameMove upCol2First = PlayOnBranch(new Domino(1, 0), branchSide: 1);
            Assert.Equal(Orientation.VerticalDown, upCol2First.Orientation);
            Assert.Equal(33, upCol2First.Col);
            Assert.InRange((upCol2First.Col - 0.5) - (30 + 1.0), 1.25, 1.85);

            GameMove downTurn2 = PlayOnBranch(new Domino(3, 2), branchSide: 0);
            Assert.Equal(Orientation.HorizontalLeft, downTurn2.Orientation);
            GameMove downCol2First = PlayOnBranch(new Domino(2, 0), branchSide: 0);
            Assert.Equal(Orientation.VerticalUp, downCol2First.Orientation);
            Assert.Equal(27, downCol2First.Col);
            Assert.InRange((30 - 1.0) - (downCol2First.Col + 0.5), 1.25, 1.85);

            // Folded right column independently allows 16 cells (7 more vertical tiles after col2First = 8 standard tiles) before folding again!
            int[] rightCol2Pips = [0, 6, 4, 2, 5, 1, 3, 2];
            for (int i = 0; i < 7; i++)
            {
                GameMove col2Move = PlayOnBranch(new Domino(rightCol2Pips[i], rightCol2Pips[i + 1]), branchSide: 1);
                Assert.Equal(Orientation.VerticalDown, col2Move.Orientation);
                Assert.Equal(33, col2Move.Col);
            }
            GameMove rightCol2Fold = PlayOnBranch(new Domino(2, 6), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, rightCol2Fold.Orientation);
        }

        // --- CASE 2: Opening non-double [6|1] -> 4 tiles Up + 3 tiles Down + opener (1) = EXACTLY 8 tiles (16 cells / 16.0x) -> BOTH ends immediately turn horizontal ---
        {
            GameGridDto grid = new(60, 60);
            DominoPlacer placer = new(grid, RoatanTableStyle.Vertical);
            GamePlayer actor = new(new User("alt2@roatan.test", "Alt2") { Id = 502 });

            Domino opener = new(6, 1);
            actor.Hand.Add(opener);
            placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.VerticalUp, actor.Id));

            GameMove PlayOnBranch(Domino tile, int branchSide)
            {
                actor.Hand.Clear();
                actor.Hand.Add(tile);
                List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
                GameMove move = moves.First(m => m.BranchSide == branchSide);
                Assert.True(placer.PlaceDomino(actor, move));
                return move;
            }

            // Branch 1 exposes Side2 = 1 (Up); Branch 0 exposes Side1 = 6 (Down)
            int[] upPips = [1, 2, 3, 4, 0];
            int[] downPips = [6, 5, 4, 2];
            int minCenterRow = 29;
            int maxCenterRow = 30;

            for (int i = 0; i < 3; i++)
            {
                GameMove upMove = PlayOnBranch(new Domino(upPips[i], upPips[i + 1]), branchSide: 1);
                Assert.Equal(Orientation.VerticalUp, upMove.Orientation);
                minCenterRow = Math.Min(minCenterRow, upMove.Row - 1);

                GameMove downMove = PlayOnBranch(new Domino(downPips[i], downPips[i + 1]), branchSide: 0);
                Assert.Equal(Orientation.VerticalDown, downMove.Orientation);
                maxCenterRow = Math.Max(maxCenterRow, downMove.Row + 1);
            }

            // 7th non-opener tile (4th Up tile) brings combined center spine to EXACTLY 16 cells (8 standard vertical tiles = 16.0x)!
            GameMove fourthUp = PlayOnBranch(new Domino(upPips[3], upPips[4]), branchSide: 1);
            Assert.Equal(Orientation.VerticalUp, fourthUp.Orientation);
            minCenterRow = Math.Min(minCenterRow, fourthUp.Row - 1);

            Assert.Equal(16, maxCenterRow - minCenterRow + 1);

            // BOTH open ends MUST immediately turn 90 degrees horizontal on their next move!
            GameMove downImmediateFold = PlayOnBranch(new Domino(2, 0), branchSide: 0);
            Assert.Equal(Orientation.HorizontalLeft, downImmediateFold.Orientation);
            GameMove upImmediateFold = PlayOnBranch(new Domino(0, 4), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, upImmediateFold.Orientation);
        }
    }

    [Fact]
    public void VerticalTableStyle_LopsidedCenterSpine_CapsSingleArmAtFiveTiles_AndMidBridgeDoubleBreaksOnFourthTile()
    {
        GameGridDto grid = new(60, 60);
        DominoPlacer placer = new(grid, RoatanTableStyle.Vertical);
        GamePlayer actor = new(new User("lop@roatan.test", "Lop") { Id = 503 });

        // Non-double opener [6|1] at (30, 30) occupies rows 29..30 (2 cells, no double yet)
        Domino opener = new(6, 1);
        actor.Hand.Add(opener);
        placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.VerticalUp, actor.Id));

        GameMove PlayOnBranch(Domino tile, int branchSide)
        {
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
            GameMove move = moves.First(m => m.BranchSide == branchSide);
            Assert.True(placer.PlaceDomino(actor, move));
            return move;
        }

        // Branch 1 (Up) plays a perpendicular double [1|1] plus 4 standard vertical tiles -> 2 + 1 + 8 = 11 cells (>= 10 single-arm cap)
        GameMove upDouble = PlayOnBranch(new Domino(1, 1), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularHorizontalFromBottom, upDouble.Orientation);
        int[] upPips = [1, 2, 3, 4, 0];
        for (int i = 0; i < 4; i++)
        {
            GameMove m = PlayOnBranch(new Domino(upPips[i], upPips[i + 1]), branchSide: 1);
            Assert.Equal(Orientation.VerticalUp, m.Orientation);
            Assert.Equal(30, m.Col);
        }

        // Branch 1 hits the 10-cell (~5-tile) single-arm cap and enters a horizontal bridge with a mid-bridge perpendicular vertical double:
        // [Horizontal 1] -> [Vertical Double] -> [Horizontal 3] -> 4th tile breaks 90 degrees vertically!
        GameMove upBridge1 = PlayOnBranch(new Domino(0, 5), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, upBridge1.Orientation);
        GameMove upBridgeDouble = PlayOnBranch(new Domino(5, 5), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularVerticalFromLeft, upBridgeDouble.Orientation);
        GameMove upBridge3 = PlayOnBranch(new Domino(5, 2), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, upBridge3.Orientation);
        GameMove upCol2First = PlayOnBranch(new Domino(2, 6), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, upCol2First.Orientation);
        Assert.True((upCol2First.Col - 0.5) - (30 + 1.0) >= DominoPlacer.VerticalBridgeMinClearGapTileWidths);

        // Now Branch 0 (Down) grows: center spine already has 11 cells, so 3 VerticalDown tiles reach 17 cells (>= 16 combined cap)
        int[] downPips = [6, 5, 2, 3];
        for (int i = 0; i < 3; i++)
        {
            GameMove m = PlayOnBranch(new Domino(downPips[i], downPips[i + 1]), branchSide: 0);
            Assert.Equal(Orientation.VerticalDown, m.Orientation);
            Assert.Equal(30, m.Col);
        }

        // Branch 0 immediately turns HorizontalLeft -> 2nd horizontal bridge tile -> 3rd tile breaks VerticalUp into col 27!
        GameMove downBridge1 = PlayOnBranch(new Domino(3, 1), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, downBridge1.Orientation);
        GameMove downBridge2 = PlayOnBranch(new Domino(1, 5), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, downBridge2.Orientation);
        GameMove downCol2 = PlayOnBranch(new Domino(5, 0), branchSide: 0);
        Assert.Equal(Orientation.VerticalUp, downCol2.Orientation);

        // Because Branch 1 placed perpendicular double [1|1] on the shared center spine (col 30 -> left outer edge 29.0),
        // Branch 0's folded left column MUST clear 29.0 by 1.25x-1.85x tile widths (lands at col 27)!
        Assert.Equal(27, downCol2.Col);
        double downClearGap = (30 - 1.0) - (downCol2.Col + 0.5);
        Assert.InRange(downClearGap, 1.25, 1.85);
    }

    [Fact]
    public void HorizontalTableStyle_SharedCenterRowCap_AlternatingBothEnds_BreaksAtEightToNineCellsAndThirdBridgeTile()
    {
        // --- CASE 1: Opening vertical double [6|6] + 2 tiles Right + 2 tiles Left = 9 cells (4 horizontal tiles + 1 double) ---
        {
            GameGridDto grid = new(60, 60);
            DominoPlacer placer = new(grid, RoatanTableStyle.Horizontal);
            GamePlayer actor = new(new User("halt1@roatan.test", "HAlt1") { Id = 601 });

            Domino opener = new(6, 6);
            actor.Hand.Add(opener);
            placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.PerpendicularVerticalFromLeft, actor.Id));

            GameMove PlayOnBranch(Domino tile, int branchSide)
            {
                actor.Hand.Clear();
                actor.Hand.Add(tile);
                List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
                GameMove move = moves.First(m => m.BranchSide == branchSide);
                Assert.True(placer.PlaceDomino(actor, move));
                return move;
            }

            int[] rightPips = [6, 1, 2];
            int[] leftPips = [6, 0, 5];
            int minCenterCol = 30;
            int maxCenterCol = 30;

            for (int i = 0; i < 2; i++)
            {
                GameMove rightMove = PlayOnBranch(new Domino(rightPips[i], rightPips[i + 1]), branchSide: 1);
                Assert.Equal(Orientation.HorizontalRight, rightMove.Orientation);
                Assert.Equal(30, rightMove.Row);
                maxCenterCol = Math.Max(maxCenterCol, rightMove.Col + 1);

                GameMove leftMove = PlayOnBranch(new Domino(leftPips[i], leftPips[i + 1]), branchSide: 0);
                Assert.Equal(Orientation.HorizontalLeft, leftMove.Orientation);
                Assert.Equal(30, leftMove.Row);
                minCenterCol = Math.Min(minCenterCol, leftMove.Col - 1);
            }

            // Combined center row horizontal span: 2 Left (4 cells) + opener double (1 cell) + 2 Right (4 cells) = 9 cells (~9.34x)!
            int combinedRowCells = maxCenterCol - minCenterCol + 1;
            Assert.Equal(9, combinedRowCells);

            // BOTH open ends MUST immediately turn 90 degrees vertically: Left end UP, Right end DOWN!
            GameMove rightTurn1 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
            Assert.Equal(Orientation.VerticalDown, rightTurn1.Orientation);
            GameMove leftTurn1 = PlayOnBranch(new Domino(5, 4), branchSide: 0);
            Assert.Equal(Orientation.VerticalUp, leftTurn1.Orientation);

            // Standard 2-tile vertical bridge ([V1] -> [V2]) -> 3rd tile IMMEDIATELY breaks 90 deg horizontally with ~3.0x row spacing!
            GameMove rightTurn2 = PlayOnBranch(new Domino(3, 1), branchSide: 1);
            Assert.Equal(Orientation.VerticalDown, rightTurn2.Orientation);
            GameMove rightRow2First = PlayOnBranch(new Domino(1, 0), branchSide: 1);
            Assert.Equal(Orientation.HorizontalLeft, rightRow2First.Orientation);
            Assert.Equal(33, rightRow2First.Row);
            Assert.InRange((rightRow2First.Row - 30) * 65.0 / 62.0, 2.75, 3.50);
            Assert.True((rightRow2First.Row - 0.5) - (30 + 1.0) >= DominoPlacer.HorizontalBridgeMinClearGapTileWidths);

            GameMove leftTurn2 = PlayOnBranch(new Domino(4, 2), branchSide: 0);
            Assert.Equal(Orientation.VerticalUp, leftTurn2.Orientation);
            GameMove leftRow2First = PlayOnBranch(new Domino(2, 0), branchSide: 0);
            Assert.Equal(Orientation.HorizontalRight, leftRow2First.Orientation);
            Assert.Equal(27, leftRow2First.Row);
            Assert.InRange((30 - leftRow2First.Row) * 65.0 / 62.0, 2.75, 3.50);
            Assert.True((30 - 1.0) - (leftRow2First.Row + 0.5) >= DominoPlacer.HorizontalBridgeMinClearGapTileWidths);

            // Folded Row 2 (Right arm going HorizontalLeft) independently caps at 8 cells (4 standard tiles total: row2First + 3 more) before folding Down again!
            int[] row2RemainderPips = [0, 6, 4, 3];
            for (int i = 0; i < 3; i++)
            {
                GameMove row2Move = PlayOnBranch(new Domino(row2RemainderPips[i], row2RemainderPips[i + 1]), branchSide: 1);
                Assert.Equal(Orientation.HorizontalLeft, row2Move.Orientation);
                Assert.Equal(33, row2Move.Row);
            }

            // Subsequent fold on Right arm turns Down -> V2 -> 3rd tile breaks HorizontalRight cleanly at row 36!
            GameMove rightFold2V1 = PlayOnBranch(new Domino(3, 5), branchSide: 1);
            Assert.Equal(Orientation.VerticalDown, rightFold2V1.Orientation);
            GameMove rightFold2V2 = PlayOnBranch(new Domino(5, 2), branchSide: 1);
            Assert.Equal(Orientation.VerticalDown, rightFold2V2.Orientation);
            GameMove rightRow3First = PlayOnBranch(new Domino(2, 4), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, rightRow3First.Orientation);
            Assert.Equal(36, rightRow3First.Row);
            Assert.InRange((rightRow3First.Row - 33) * 65.0 / 62.0, 2.75, 3.50);
        }

        // --- CASE 2: Opening non-double [6|1] -> 2 tiles Right + 1 tile Left + opener = EXACTLY 8 cells (4 standard horizontal tiles) -> BOTH ends immediately turn vertically ---
        {
            GameGridDto grid = new(60, 60);
            DominoPlacer placer = new(grid, RoatanTableStyle.Horizontal);
            GamePlayer actor = new(new User("halt2@roatan.test", "HAlt2") { Id = 602 });

            Domino opener = new(6, 1);
            actor.Hand.Add(opener);
            placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.HorizontalLeft, actor.Id));

            GameMove PlayOnBranch(Domino tile, int branchSide)
            {
                actor.Hand.Clear();
                actor.Hand.Add(tile);
                List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
                GameMove move = moves.First(m => m.BranchSide == branchSide);
                Assert.True(placer.PlaceDomino(actor, move));
                return move;
            }

            // Opener occupies cols 29..30: Branch 0 (Left) exposes Side1=6; Branch 1 (Right) exposes Side2=1
            GameMove r1 = PlayOnBranch(new Domino(1, 2), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, r1.Orientation);
            GameMove l1 = PlayOnBranch(new Domino(6, 5), branchSide: 0);
            Assert.Equal(Orientation.HorizontalLeft, l1.Orientation);
            GameMove r2 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
            Assert.Equal(Orientation.HorizontalRight, r2.Orientation);

            // Combined center row now spans cols 27..34 = EXACTLY 8 cells (4 standard horizontal tiles, ~8.29x online width)!
            Assert.Equal(8, (r2.Col + 1) - (l1.Col - 1) + 1);

            // BOTH open ends MUST immediately turn 90 degrees vertically on their next move!
            GameMove leftImmediateFold = PlayOnBranch(new Domino(5, 4), branchSide: 0);
            Assert.Equal(Orientation.VerticalUp, leftImmediateFold.Orientation);
            GameMove rightImmediateFold = PlayOnBranch(new Domino(3, 4), branchSide: 1);
            Assert.Equal(Orientation.VerticalDown, rightImmediateFold.Orientation);
        }
    }

    [Fact]
    public void HorizontalTableStyle_LopsidedCenterRow_CapsSingleArmAtFiveToSixCells_AndMidBridgeDoubleBreaksOnFourthTile()
    {
        GameGridDto grid = new(60, 60);
        DominoPlacer placer = new(grid, RoatanTableStyle.Horizontal);
        GamePlayer actor = new(new User("hlop@roatan.test", "HLop") { Id = 603 });

        // Non-double opener [6|1] at (30, 30) occupies cols 29..30 (2 cells, no double yet)
        Domino opener = new(6, 1);
        actor.Hand.Add(opener);
        placer.PlaceFirstDomino(actor, new GameMove(opener, 30, 30, Orientation.HorizontalLeft, actor.Id));

        GameMove PlayOnBranch(Domino tile, int branchSide)
        {
            actor.Hand.Clear();
            actor.Hand.Add(tile);
            List<GameMove> moves = placer.GetPlayerPossibleMoves(actor);
            GameMove move = moves.First(m => m.BranchSide == branchSide);
            Assert.True(placer.PlaceDomino(actor, move));
            return move;
        }

        // Branch 1 (Right) plays 2 standard horizontal tiles alone -> 2 + 4 = 6 cells (>= 5 single-arm cap, 3 horizontal tiles total)
        GameMove r1 = PlayOnBranch(new Domino(1, 2), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, r1.Orientation);
        GameMove r2 = PlayOnBranch(new Domino(2, 3), branchSide: 1);
        Assert.Equal(Orientation.HorizontalRight, r2.Orientation);

        // Branch 1 hits the 5-6 cell single-arm cap and enters a vertical bridge Down with a mid-bridge perpendicular horizontal double:
        // [Vertical 1] -> [Horizontal Double] -> [Vertical 3] -> 4th tile breaks 90 degrees horizontally!
        GameMove rightBridge1 = PlayOnBranch(new Domino(3, 5), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, rightBridge1.Orientation);
        GameMove rightBridgeDouble = PlayOnBranch(new Domino(5, 5), branchSide: 1);
        Assert.Equal(Orientation.PerpendicularHorizontalFromTop, rightBridgeDouble.Orientation);
        GameMove rightBridge3 = PlayOnBranch(new Domino(5, 4), branchSide: 1);
        Assert.Equal(Orientation.VerticalDown, rightBridge3.Orientation);
        GameMove rightRow2First = PlayOnBranch(new Domino(4, 0), branchSide: 1);
        Assert.Equal(Orientation.HorizontalLeft, rightRow2First.Orientation);
        Assert.Equal(34, rightRow2First.Row);
        Assert.True((rightRow2First.Row - 0.5) - (30 + 0.5) >= DominoPlacer.HorizontalBridgeMinClearGapTileWidths);

        // Now Branch 0 (Left) grows on the shared center row (already 6 cells wide):
        // places a perpendicular vertical double [6|6] (7 cells) + 1 standard horizontal tile (9 cells >= 8 combined cap!)
        GameMove leftDouble = PlayOnBranch(new Domino(6, 6), branchSide: 0);
        Assert.Equal(Orientation.PerpendicularVerticalFromRight, leftDouble.Orientation);
        GameMove leftStd = PlayOnBranch(new Domino(6, 4), branchSide: 0);
        Assert.Equal(Orientation.HorizontalLeft, leftStd.Orientation);

        // Branch 0 immediately turns VerticalUp -> 2nd vertical bridge tile -> 3rd tile breaks HorizontalRight at row 27,
        // cleanly clearing the perpendicular vertical double [6|6] on row 30!
        GameMove leftBridge1 = PlayOnBranch(new Domino(4, 1), branchSide: 0);
        Assert.Equal(Orientation.VerticalUp, leftBridge1.Orientation);
        GameMove leftBridge2 = PlayOnBranch(new Domino(1, 2), branchSide: 0);
        Assert.Equal(Orientation.VerticalUp, leftBridge2.Orientation);
        GameMove leftRow2First = PlayOnBranch(new Domino(2, 0), branchSide: 0);
        Assert.Equal(Orientation.HorizontalRight, leftRow2First.Orientation);
        Assert.Equal(27, leftRow2First.Row);
        Assert.InRange((30 - leftRow2First.Row) * 65.0 / 62.0, 2.75, 3.50);
        Assert.True((30 - 1.0) - (leftRow2First.Row + 0.5) >= DominoPlacer.HorizontalBridgeMinClearGapTileWidths);
    }
}
