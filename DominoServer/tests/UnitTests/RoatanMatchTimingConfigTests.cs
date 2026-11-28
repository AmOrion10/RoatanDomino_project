using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Commands.Lobby;
using Application.Messages.Queries.Chat;
using Application.Messages.Queries.Game;

using CommonTests.Fixtures;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;

using Infrastructure.Services;
using Infrastructure.Services.Managers;
using Infrastructure.Services.ServerUpdate;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace UnitTests;

public class RoatanMatchTimingConfigTests
{
    private static ClientMock CreateLoggedInClient(int clientId, long userId, string username)
    {
        return new ClientMock
        {
            Id = clientId,
            IsLoggedIn = true,
            User = new User($"{username.ToLowerInvariant()}@test.com", username)
            {
                Id = userId,
                Score = 1000
            }
        };
    }

    private static LobbyManager CreateLobbyManager()
    {
        return new LobbyManager(new TimerManager(), new CodeGenerator(new RandomGenerator()), new ChatManager());
    }

    [Fact]
    public void CreateLobby_WithOmittedTimingFields_PreservesBackwardCompatibleDefaults()
    {
        LobbyManager lobbyManager = CreateLobbyManager();
        ClientMock host = CreateLoggedInClient(1, 501, "LegacyHost");
        ClientMock guest = CreateLoggedInClient(2, 502, "LegacyGuest");

        // Older clients do not send TurnTimerSeconds, AutoSkipSeconds, or BotSpeedMode
        Lobby lobby = lobbyManager.CreateLobby(
            host,
            maxNumberOfPlayer: 2,
            lobbyPublic: true,
            name: "Legacy Table",
            tableStyle: TableStyle.BLOCK,
            matchFormat: MatchFormat.TWO_BEST);
        lobbyManager.AddPlayerToLobby(guest, lobby.Id);

        Assert.Null(lobby.TurnTimerSeconds);
        Assert.Null(lobby.AutoSkipSeconds);
        Assert.Null(lobby.BotSpeedMode);
        Assert.Equal(10, lobby.EffectiveTurnTimerSeconds);
        Assert.Equal(5, lobby.EffectiveAutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Natural, lobby.EffectiveBotSpeedMode);

        LobbyDto dto = DtoBuilder.GetLobbyDtoObject(lobby);
        Assert.Equal(10, dto.TurnTimerSeconds);
        Assert.Equal(5, dto.AutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Natural, dto.BotSpeedMode);

        GameManager gameManager = new(new ChatManager());
        gameManager.CreateGameFromLobby(lobby, seed: 101);
        Game game = gameManager.GetById(lobby.Id)!;

        Assert.Equal(10, game.TurnTimerSeconds);
        Assert.Equal(5, game.AutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Natural, game.BotSpeedMode);
    }

    [Fact]
    public async Task CreateLobbyCommand_AppliesAndNormalizesCustomTimingAndBotSpeed()
    {
        LobbyManager lobbyManager = CreateLobbyManager();
        CreateLobbyCommandHandler handler = new(lobbyManager);
        ClientMock host = CreateLoggedInClient(1, 601, "CustomHost");
        ClientMock guest = CreateLoggedInClient(2, 602, "CustomGuest");

        Lobby lobby = await handler.Handle(new CreateLobbyCommand
        {
            Creator = host,
            MaxNumberOfPlayer = 2,
            LobbyPublic = true,
            Name = "Fast Table",
            TableStyle = TableStyle.BLOCK,
            MatchFormat = MatchFormat.TWO_BEST,
            TurnTimerSeconds = 35,
            AutoSkipSeconds = 0,
            BotSpeedMode = BotSpeedMode.Fast
        }, CancellationToken.None);

        lobbyManager.AddPlayerToLobby(guest, lobby.Id);

        Assert.Equal(35, lobby.EffectiveTurnTimerSeconds);
        Assert.Equal(0, lobby.EffectiveAutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Fast, lobby.EffectiveBotSpeedMode);

        // Verify LobbyDto, LobbyInfoDto, and RejoinMatchSnapshotDto all propagate custom timing config
        LobbyDto lobbyDto = DtoBuilder.GetLobbyDtoObject(lobby);
        Assert.Equal(35, lobbyDto.TurnTimerSeconds);
        Assert.Equal(0, lobbyDto.AutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Fast, lobbyDto.BotSpeedMode);

        LobbyInfoDto infoDto = DtoBuilder.GetLobbiesInfoDto(lobbyManager.GetAllPublicLobbies()).Object.Lobbies.Single();
        Assert.Equal(35, infoDto.TurnTimerSeconds);
        Assert.Equal(0, infoDto.AutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Fast, infoDto.BotSpeedMode);

        GameManager gameManager = new(new ChatManager());
        gameManager.CreateGameFromLobby(lobby, seed: 202);
        Game game = gameManager.GetById(lobby.Id)!;
        game.DistributeDominoes();
        game.PlaceFirstDomino();
        game.NextTurn();

        Assert.Equal(35, game.TurnTimerSeconds);
        Assert.Equal(0, game.AutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Fast, game.BotSpeedMode);

        RejoinMatchSnapshotDto snap = DtoBuilder.GetMatchStateSnapshotDto(game, game.Players[0], Guid.Empty);
        Assert.Equal(35, snap.TurnTimerSeconds);
        Assert.Equal(0, snap.AutoSkipSeconds);
        Assert.Equal(BotSpeedMode.Fast, snap.BotSpeedMode);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(3, 5)]
    [InlineData(17, 15)]
    [InlineData(18, 20)]
    [InlineData(95, 60)]
    public void OnlineTurnTimer_ClampsAndSnapsToFiveSecondSteps(int requested, int expected)
    {
        Assert.Equal(expected, MatchTimingConfig.NormalizeOnlineTurnTimer(requested));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(7, 5)]
    [InlineData(8, 10)]
    [InlineData(45, 30)]
    public void AutoSkipTimer_ClampsAndSnapsToFiveSecondSteps(int requested, int expected)
    {
        Assert.Equal(expected, MatchTimingConfig.NormalizeAutoSkipSeconds(requested));
    }

    [Fact]
    public void GameActiveTurnTimeout_RespectsCustomTurnTimerAndAutoSkip()
    {
        GamePlayer p1 = new(new User("a@test.com", "Alice") { Id = 1 });
        GamePlayer p2 = new(new User("b@test.com", "Bob") { Id = 2 });

        Game game = new(
            id: 42,
            players: [p1, p2],
            mode: GameMode.UnRanked,
            tableStyle: TableStyle.BLOCK,
            matchFormat: MatchFormat.TWO_BEST,
            seed: 9,
            turnTimerSeconds: 45,
            autoSkipSeconds: 15,
            botSpeedMode: BotSpeedMode.Relaxed);

        p1.Hand.Add(new Domino(6, 6));
        p1.Hand.Add(new Domino(1, 2));
        p2.Hand.Add(new Domino(6, 5)); // Playable on [6|6]
        p2.Hand.Add(new Domino(0, 0));

        game.PlaceFirstDomino(); // p1 poses [6|6]
        game.NextTurn();         // p2's turn -> has legal move [6|5]

        Assert.False(game.IsCurrentPlayerAutoPassTurn());
        Assert.Equal(45.0, game.GetActiveTurnTimeoutSeconds());
        Assert.Equal(45, game.GetActiveTurnDurationSeconds());

        // Remove playable tile from p2 so p2 is blocked -> uses custom AutoSkipSeconds (15s)
        p2.Hand.RemoveAll(d => d.Side1 == 6 || d.Side2 == 6);
        Assert.True(game.IsCurrentPlayerAutoPassTurn());
        Assert.Equal(15.0, game.GetActiveTurnTimeoutSeconds());
        Assert.Equal(15, game.GetActiveTurnDurationSeconds());
    }

    [Theory]
    [InlineData(BotSpeedMode.Fast, 0.5, 0.9)]
    [InlineData(BotSpeedMode.Natural, 1.1, 2.2)]
    [InlineData(BotSpeedMode.Relaxed, 2.2, 3.5)]
    public void BotSpeedMode_ThinkDelayRespectsTierBoundsAndForcedMovePacing(BotSpeedMode mode, double expectedMin, double expectedMax)
    {
        GamePlayer human = new(new User("h@test.com", "Human") { Id = 1 });
        GamePlayer bot = new(new User("bot@test.com", "Bot") { Id = -1 }) { IsBotControlled = true, IsPermanentlyBot = true };

        Game game = new(
            id: 77,
            players: [human, bot],
            mode: GameMode.UnRanked,
            tableStyle: TableStyle.BLOCK,
            matchFormat: MatchFormat.TWO_BEST,
            seed: 12,
            botSpeedMode: mode);

        double forcedLow = game.GetBotTurnDelaySeconds(playableMoveCount: 1, unitRandom01: 0.0);
        double forcedHigh = game.GetBotTurnDelaySeconds(playableMoveCount: 1, unitRandom01: 1.0);
        double multiLow = game.GetBotTurnDelaySeconds(playableMoveCount: 4, unitRandom01: 0.0);
        double multiHigh = game.GetBotTurnDelaySeconds(playableMoveCount: 4, unitRandom01: 1.0);

        Assert.InRange(forcedLow, expectedMin, expectedMax);
        Assert.InRange(forcedHigh, expectedMin, expectedMax);
        Assert.InRange(multiLow, expectedMin, expectedMax);
        Assert.InRange(multiHigh, expectedMin, expectedMax);

        // Forced single-option moves play near the lower bound compared to multi-option turns
        Assert.True(forcedHigh < multiLow, $"Expected forced move max ({forcedHigh:F2}s) < multi-option min ({multiLow:F2}s) for {mode}");
    }

    [Fact]
    public async Task GameServerUpdater_ExecutesBotTurnsFasterInFastModeThanRelaxedMode()
    {
        LobbyManager lobbyManager = CreateLobbyManager();
        ChatManager chatManager = new();
        GameManager gameManager = new(chatManager);

        ClientMock host = CreateLoggedInClient(1, 701, "HostA");
        ClientMock guest = CreateLoggedInClient(2, 702, "GuestB");

        Lobby fastLobby = lobbyManager.CreateLobby(host, 4, true, "FastBotRoom",
            tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.SIX_LOV,
            turnTimerSeconds: 20, autoSkipSeconds: 5, botSpeedMode: BotSpeedMode.Fast);
        lobbyManager.AddPlayerToLobby(guest, fastLobby.Id);
        lobbyManager.AddBotToLobby(host, fastLobby.Id, 2, "Pro");
        lobbyManager.AddBotToLobby(host, fastLobby.Id, 3, "Pro");
        gameManager.CreateGameFromLobby(fastLobby, seed: 77);
        Game fastGame = gameManager.GetById(fastLobby.Id)!;

        ClientMock host2 = CreateLoggedInClient(3, 703, "HostC");
        ClientMock guest2 = CreateLoggedInClient(4, 704, "GuestD");
        Lobby relaxedLobby = lobbyManager.CreateLobby(host2, 4, true, "RelaxedBotRoom",
            tableStyle: TableStyle.BLOCK, matchFormat: MatchFormat.SIX_LOV,
            turnTimerSeconds: 20, autoSkipSeconds: 5, botSpeedMode: BotSpeedMode.Relaxed);
        lobbyManager.AddPlayerToLobby(guest2, relaxedLobby.Id);
        lobbyManager.AddBotToLobby(host2, relaxedLobby.Id, 2, "Pro");
        lobbyManager.AddBotToLobby(host2, relaxedLobby.Id, 3, "Pro");
        gameManager.CreateGameFromLobby(relaxedLobby, seed: 77);
        Game relaxedGame = gameManager.GetById(relaxedLobby.Id)!;

        // Deal and advance until a bot is active in both games (clear opening presentation window to isolate mid-game bot speed)
        fastGame.DistributeDominoes();
        fastGame.PlaceFirstDomino();
        fastGame.ClearOpeningPresentationWindow();
        while (!fastGame.PlayerPlaying.IsBotControlled) fastGame.NextTurn();
        gameManager.StartTimerPlayerTurn(fastGame.Id);

        relaxedGame.DistributeDominoes();
        relaxedGame.PlaceFirstDomino();
        relaxedGame.ClearOpeningPresentationWindow();
        while (!relaxedGame.PlayerPlaying.IsBotControlled) relaxedGame.NextTurn();
        gameManager.StartTimerPlayerTurn(relaxedGame.Id);

        long fastBotId = fastGame.PlayerPlaying.Id;
        long relaxedBotId = relaxedGame.PlayerPlaying.Id;

        ServiceCollection services = new();
        services.AddSingleton<IGameManager>(gameManager);
        services.AddSingleton<IChatManager>(chatManager);
        services.AddSingleton<IMessageDispatcher>(new InlineTestDispatcher(gameManager));
        ServiceProvider provider = services.BuildServiceProvider();

        GameServerUpdater updater = new(provider, NullLogger<GameServerUpdater>.Instance);

        // After 1.0s: Fast bot (0.5s-0.9s) MUST have played; Relaxed bot (2.2s-3.5s) MUST still be thinking!
        await updater.UpdateAsync(TimeSpan.FromSeconds(1.0));
        Assert.NotEqual(fastBotId, fastGame.PlayerPlaying.Id);
        Assert.Equal(relaxedBotId, relaxedGame.PlayerPlaying.Id);

        // After an additional 3.0s (total 4.0s > 3.5s max): Relaxed bot MUST now have played!
        await updater.UpdateAsync(TimeSpan.FromSeconds(3.0));
        Assert.NotEqual(relaxedBotId, relaxedGame.PlayerPlaying.Id);
    }

    private sealed class InlineTestDispatcher(IGameManager gameManager) : IMessageDispatcher
    {
        public Task<TResponse> Dispatch<TResponse>(ICommand<TResponse> command)
        {
            if (command is GameChangeTurnTimerCommand changeCmd)
            {
                Game g = gameManager.GetById(changeCmd.GameId)!;
                g.PlayerTurnTimer.HasStarted = false;
                if (changeCmd.TimerExpired) g.NextTurn();
                g.PlayerTurnTimer.Duration = g.GetActiveTurnDurationSeconds();
                return Task.FromResult((TResponse)(object)g);
            }
            if (command is UpdateBeforeGameTimerCommand || command is UpdateGeneralGameTimerCommand || command is UpdatePlayerTurnGameTimerCommand)
            {
                return Task.FromResult((TResponse)(object)new List<int>());
            }
            throw new NotSupportedException($"Unexpected command {command.GetType().Name}");
        }

        public Task<TResponse> Dispatch<TResponse>(IQuery<TResponse> query)
        {
            if (query is GetAllClientsForGameQuery)
            {
                return Task.FromResult((TResponse)(object)new List<IClient>());
            }
            if (query is GetPlayerTurnTimerQuery turnQ)
            {
                gameManager.StartTimerPlayerTurn(turnQ.GameId);
                return Task.FromResult((TResponse)(object)gameManager.GetPlayerTurnTimer(turnQ.GameId));
            }
            if (query is GameGetNumberOfDominoQuery domQ)
            {
                Game g = gameManager.GetById(domQ.GameId)!;
                return Task.FromResult((TResponse)(object)g.GetNumberOfDominoAllPlayer());
            }
            throw new NotSupportedException($"Unexpected query {query.GetType().Name}");
        }
    }
}
