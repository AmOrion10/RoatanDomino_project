using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Queries.Chat;
using Application.Messages.Queries.Game;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Timer = Domain.Timer;

namespace Infrastructure.Services.ServerUpdate;

public class GameServerUpdater(IServiceProvider serviceProvider, ILogger<GameServerUpdater> logger)
{
    private TimeSpan timeElapsedBeforeGame;
    private TimeSpan timeElapsedGeneralGame;
    private TimeSpan timeElapsedTurnPerPlayer;
    private TimeSpan timeElapsedDisconnectGrace;

    public async Task UpdateAsync(TimeSpan deltaTime)
    {
        timeElapsedBeforeGame += deltaTime;
        timeElapsedGeneralGame += deltaTime;
        timeElapsedTurnPerPlayer += deltaTime;
        timeElapsedDisconnectGrace += deltaTime;

        await CheckForTimerBeforeStart();
        await CheckForGeneralTimerInGames();
        await CheckForPlayerTurnTimer();
        HashSet<int> newlyStartedNextRounds = await CheckForNextRoundAutoAdvance(deltaTime);
        await CheckForChoosePoserTimers(deltaTime, newlyStartedNextRounds);
        await CheckForPreciseBotAndInstantSkipTurns(deltaTime);
        await CheckForDisconnectGraceTimers();
    }

    private async Task CheckForChoosePoserTimers(TimeSpan deltaTime, HashSet<int>? skipGameIds = null)
    {
        double dt = Math.Max(0.0, deltaTime.TotalSeconds);
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        List<int> expiredGames = [];

        foreach (Game game in gameManager.GetAllActiveGames())
        {
            if (skipGameIds is not null && skipGameIds.Contains(game.Id)) continue;
            if (game.IsLegacyDrawAdvance || game.IsMatchOver) continue;
            if (game.Phase != DominoCommon.com.domino.common.Scripts.Enums.MatchPhase.CHOOSE_POSER || !game.HasDealtForChoosePoser)
            {
                continue;
            }

            // Wait until the post-deal shuffle/deal presentation window elapses before ticking the 25s poser countdown
            if (game.IsInOpeningPresentationWindow)
            {
                game.TickOpeningPresentationWindow(dt);
                continue;
            }

            if (game.TickChoosePoserTimer(dt))
            {
                expiredGames.Add(game.Id);
            }
        }

        foreach (int gameId in expiredGames)
        {
            logger.LogInformation("Game {gameId}: Call Your Padna 25s timer expired; auto-selecting Pose Myself", gameId);
            await StartOpeningTurnAfterPoserChoiceAsync(gameId);
        }
    }

    private async Task<HashSet<int>> CheckForNextRoundAutoAdvance(TimeSpan deltaTime)
    {
        double dt = Math.Max(0.0, deltaTime.TotalSeconds);
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        List<int> readyForNextRound = [];

        foreach (Game game in gameManager.GetAllActiveGames())
        {
            if (!game.IsAwaitingNextRound) continue;
            if (game.TickNextRoundAutoAdvance(dt))
            {
                readyForNextRound.Add(game.Id);
            }
        }

        HashSet<int> startedGames = [];
        foreach (int gameId in readyForNextRound)
        {
            logger.LogInformation("Game {gameId}: Auto-advancing to next round", gameId);
            if (await StartAndDealNextRoundAsync(gameId))
            {
                startedGames.Add(gameId);
            }
        }

        return startedGames;
    }

    private async Task CheckForPreciseBotAndInstantSkipTurns(TimeSpan deltaTime)
    {
        double dt = Math.Max(0.0, deltaTime.TotalSeconds);
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        List<Game> activeGames = gameManager.GetAllActiveGames();

        List<Game> readyToExecute = [];
        foreach (Game game in activeGames)
        {
            if (game.IsLegacyDrawAdvance || game.IsMatchOver || game.Players.Count == 0) continue;
            if (game.Phase != DominoCommon.com.domino.common.Scripts.Enums.MatchPhase.PLAYING &&
                game.Phase != DominoCommon.com.domino.common.Scripts.Enums.MatchPhase.AWAITING_POSE)
            {
                continue;
            }
            if (game.IsCurrentPlayerTurnPausedForReconnect()) continue;

            // If a round has been dealt and is awaiting the opening pose, ensure CurrentPlayer aligns with the [6|6] / highest-tile poser
            bool hasDealtTiles = game.Players.Any(p => p.Hand.Count > 0);
            if (!hasDealtTiles) continue;

            bool isAwaitingOpeningPose =
                game.Phase == DominoCommon.com.domino.common.Scripts.Enums.MatchPhase.AWAITING_POSE &&
                game.MoveHistory.MoveHistory.Count == 0;

            if (isAwaitingOpeningPose)
            {
                game.SyncOpeningPoserToCurrentPlayer();
            }

            // Hold opening turn countdowns & bot actions until the round's opening presentation window (shuffle & deal) elapses
            if (game.IsInOpeningPresentationWindow)
            {
                bool justElapsed = game.TickOpeningPresentationWindow(dt);
                if (!justElapsed)
                {
                    continue;
                }

                // Presentation window just elapsed: execute an opening bot's [6|6] pose immediately
                if (isAwaitingOpeningPose && game.PlayerPlaying.IsBotControlled)
                {
                    game.PlayerTurnTimer.HasStarted = false;
                    game.PlayerTurnTimer.Duration = 0;
                    game.BotTurnDelayRemainingSeconds = 0.0;
                    readyToExecute.Add(game);
                    continue;
                }

                // Otherwise arm the active player's turn timer cleanly now that dealing has completed
                if (!game.PlayerTurnTimer.HasStarted)
                {
                    gameManager.StartTimerPlayerTurn(game.Id);
                }
                continue;
            }

            if (game.PlayerPlaying.IsBotControlled)
            {
                // Auto-arm PlayerTurnTimer for a bot turn (including opening pose [6|6]) so bots NEVER stall waiting for a prior human move
                if (!game.PlayerTurnTimer.HasStarted)
                {
                    gameManager.StartTimerPlayerTurn(game.Id);
                }

                if (game.BotTurnDelayRemainingSeconds <= 0.0 && game.PlayerTurnTimer.Duration > 0)
                {
                    game.BotTurnDelayRemainingSeconds = game.ActiveBotTurnDelaySeconds > 0.0
                        ? game.ActiveBotTurnDelaySeconds
                        : game.PlayerTurnTimer.Duration;
                }

                game.BotTurnDelayRemainingSeconds = Math.Max(0.0, game.BotTurnDelayRemainingSeconds - dt);
                if (game.BotTurnDelayRemainingSeconds <= 0.0)
                {
                    game.PlayerTurnTimer.HasStarted = false;
                    game.PlayerTurnTimer.Duration = 0;
                    readyToExecute.Add(game);
                }
            }
            else if (game.PlayerTurnTimer.HasStarted && game.IsCurrentPlayerAutoPassTurn() && game.AutoSkipSeconds == 0 && game.PlayerTurnTimer.Duration <= 0)
            {
                game.PlayerTurnTimer.HasStarted = false;
                game.PlayerTurnTimer.Duration = 0;
                readyToExecute.Add(game);
            }
        }

        if (readyToExecute.Count == 0) return;

        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();
        IClientManager? cm = scope.ServiceProvider.GetService<IClientManager>();
        foreach (Game game in readyToExecute)
        {
            List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(game.Id));
            long previousPlayerId = game.PlayerPlaying.Id;
            await HandleRoatanTurnTimerExpired(dispatcher, game, clientsInGame, previousPlayerId, cm);
        }
    }
    
    private async Task CheckForTimerBeforeStart()
    {
        if (timeElapsedBeforeGame.TotalSeconds < 1)
        {
            return;
        }

        using IServiceScope scope = serviceProvider.CreateScope();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        List<int> gamesWithTimerExpired = await dispatcher.Dispatch(new UpdateBeforeGameTimerCommand((int)timeElapsedBeforeGame.TotalSeconds));

        timeElapsedBeforeGame -= new TimeSpan(0, 0, (int)timeElapsedBeforeGame.TotalSeconds);

        foreach (int gameId in gamesWithTimerExpired)
        {
            logger.LogInformation("Game {gameId} has timer expired", gameId);
            await StartAndDealGameAsync(gameId, skipOpeningDelay: false);
        }
    }

    public async Task StartAndDealGameAsync(int gameId, bool skipOpeningDelay = false)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        Game? targetGame = gameManager.GetById(gameId);
        if (targetGame is null) return;

        lock (targetGame)
        {
            if (targetGame.HasDealtOpeningHand) return;
            targetGame.HasDealtOpeningHand = true;
            targetGame.StartTimer.HasStarted = false;
            targetGame.StartTimer.Duration = 0;
            foreach (GamePlayer seated in targetGame.Players)
            {
                targetGame.RemoveSpectator(seated.Id);
            }
        }

        List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(gameId));
        Game game = await dispatcher.Dispatch(new GameStartingCommand(gameId));
        Chat chat = await dispatcher.Dispatch(new ClientsInGameJoinChatCommand(game.Id));
        await SendHandsToPlayers(clientsInGame, game);

        if (!skipOpeningDelay)
        {
            await Task.Delay(1000);
        }

        game = await dispatcher.Dispatch(new GamePlaceFirstDominoCommand(gameId));

        Timer generalTimer = await dispatcher.Dispatch(new GetGeneralTimerOfGameQuery(gameId));
        Timer timerPerTurn = await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(gameId));
        ITokenManager? tokenManager = scope.ServiceProvider.GetService<ITokenManager>();

        List<MessageFrame> baseFrames =
        [
            MessageFrameBuilder.JoinChatFrame(DtoBuilder.GetChatDto(chat)),
            MessageFrameBuilder.GameGeneralTimerFrame(DtoBuilder.GetTimerDto(generalTimer)),
            MessageFrameBuilder.PlayerPlaysFrame(DtoBuilder.GetPlayerPlayPlaceDominoDto(game)),
            MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
            MessageFrameBuilder.NumberOfDominoPerPlayerFrame(DtoBuilder.GetNumberOfDominoPerPlayerDto(game.GetNumberOfDominoAllPlayer()))
        ];

        List<Task> sendTasks = [];
        foreach (IClient clientInGame in clientsInGame)
        {
            List<MessageFrame> clientFrames = [.. baseFrames];
            if (!game.IsLegacyDrawAdvance && clientInGame.User is not null)
            {
                GamePlayer? seatedPlayer = game.Players.FirstOrDefault(p => p.Id == clientInGame.User.Id);
                if (seatedPlayer is not null)
                {
                    Guid authToken = tokenManager is not null ? tokenManager.GetTokenForClient(clientInGame) : Guid.Empty;
                    RejoinMatchSnapshotDto snapshot = DtoBuilder.GetMatchStateSnapshotDto(game, seatedPlayer, authToken);
                    clientFrames.Add(MessageFrameBuilder.SyncMatchStatePushFrame(snapshot));
                }
            }

            if (clientInGame.User is not null && clientInGame.User.Id == game.PlayerPlaying.Id)
            {
                clientFrames.Add(MessageFrameBuilder.PossibleMovesFrame(DtoBuilder.GetPlayerPossibleMovesDto(game)));
            }

            sendTasks.Add(SafeSendAsync(clientInGame, new NetworkFrame(clientFrames)));
        }

        await Task.WhenAll(sendTasks);
    }

    public async Task<bool> StartAndDealNextRoundAsync(int gameId)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        Game? targetGame = gameManager.GetById(gameId);
        if (targetGame is null) return false;

        bool enterPostDealChoosePoser = false;
        lock (targetGame)
        {
            if (targetGame.IsLegacyDrawAdvance || targetGame.IsMatchOver || !targetGame.IsAwaitingNextRound)
            {
                return false;
            }

            enterPostDealChoosePoser =
                targetGame.Phase == DominoCommon.com.domino.common.Scripts.Enums.MatchPhase.CHOOSE_POSER &&
                !targetGame.HasDealtForChoosePoser &&
                targetGame.PoserChooserId.HasValue &&
                targetGame.PartnerCandidateId.HasValue &&
                targetGame.Players.Any(p => p.Id == targetGame.PoserChooserId.Value && !p.IsBotControlled && !p.IsDisconnected);

            targetGame.PrepareNextHand(preserveChoosePoser: enterPostDealChoosePoser);
            targetGame.PlayerTurnTimer.HasStarted = false;
            targetGame.PlayerTurnTimer.Duration = 0;
            targetGame.BotTurnDelayRemainingSeconds = 0.0;
            foreach (GamePlayer seated in targetGame.Players)
            {
                targetGame.RemoveSpectator(seated.Id);
            }
        }

        List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(gameId));
        await SendHandsToPlayers(clientsInGame, targetGame);

        if (enterPostDealChoosePoser)
        {
            if (!targetGame.GeneralTimer.HasStarted)
            {
                await dispatcher.Dispatch(new GetGeneralTimerOfGameQuery(gameId));
            }
            ITokenManager? chooseTokenManager = scope.ServiceProvider.GetService<ITokenManager>();
            IClientManager? chooseClientManager = scope.ServiceProvider.GetService<IClientManager>();
            MessageFrame countFrame = MessageFrameBuilder.NumberOfDominoPerPlayerFrame(
                DtoBuilder.GetNumberOfDominoPerPlayerDto(targetGame.GetNumberOfDominoAllPlayer()));

            List<Task> chooseSendTasks = [];
            foreach (IClient clientInGame in clientsInGame)
            {
                List<MessageFrame> clientFrames = [countFrame];
                if (clientInGame.User is not null)
                {
                    GamePlayer? seatedPlayer = targetGame.Players.FirstOrDefault(p => p.Id == clientInGame.User.Id);
                    if (seatedPlayer is not null)
                    {
                        Guid authToken = chooseTokenManager is not null ? chooseTokenManager.GetTokenForClient(clientInGame) : Guid.Empty;
                        RejoinMatchSnapshotDto snapshot = DtoBuilder.GetMatchStateSnapshotDto(targetGame, seatedPlayer, authToken);
                        clientFrames.Add(MessageFrameBuilder.SyncMatchStatePushFrame(snapshot));
                    }
                }
                chooseSendTasks.Add(SafeSendAsync(clientInGame, new NetworkFrame(clientFrames)));
            }

            if (chooseClientManager is not null)
            {
                HashSet<long> specIds = targetGame.GetSpectatorUserIds().ToHashSet();
                if (specIds.Count > 0)
                {
                    NetworkFrame spectatorFrame = new(countFrame);
                    foreach (IClient spectator in chooseClientManager.GetAllLoggedInClients().Where(c => c.User is not null && specIds.Contains(c.User.Id)))
                    {
                        chooseSendTasks.Add(SafeSendAsync(spectator, spectatorFrame));
                    }
                }
            }

            await Task.WhenAll(chooseSendTasks);
            return true;
        }

        Game game = await dispatcher.Dispatch(new GamePlaceFirstDominoCommand(gameId));

        if (!game.GeneralTimer.HasStarted)
        {
            await dispatcher.Dispatch(new GetGeneralTimerOfGameQuery(gameId));
        }
        Timer timerPerTurn = await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(gameId));
        ITokenManager? tokenManager = scope.ServiceProvider.GetService<ITokenManager>();
        IClientManager? clientManager = scope.ServiceProvider.GetService<IClientManager>();

        List<MessageFrame> baseFrames =
        [
            MessageFrameBuilder.PlayerPlaysFrame(DtoBuilder.GetPlayerPlayPlaceDominoDto(game)),
            MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
            MessageFrameBuilder.NumberOfDominoPerPlayerFrame(DtoBuilder.GetNumberOfDominoPerPlayerDto(game.GetNumberOfDominoAllPlayer()))
        ];

        List<Task> sendTasks = [];
        foreach (IClient clientInGame in clientsInGame)
        {
            List<MessageFrame> clientFrames = [.. baseFrames];
            if (clientInGame.User is not null)
            {
                GamePlayer? seatedPlayer = game.Players.FirstOrDefault(p => p.Id == clientInGame.User.Id);
                if (seatedPlayer is not null)
                {
                    Guid authToken = tokenManager is not null ? tokenManager.GetTokenForClient(clientInGame) : Guid.Empty;
                    RejoinMatchSnapshotDto snapshot = DtoBuilder.GetMatchStateSnapshotDto(game, seatedPlayer, authToken);
                    clientFrames.Add(MessageFrameBuilder.SyncMatchStatePushFrame(snapshot));
                }

                if (clientInGame.User.Id == game.PlayerPlaying.Id)
                {
                    clientFrames.Add(MessageFrameBuilder.PossibleMovesFrame(DtoBuilder.GetPlayerPossibleMovesDto(game)));
                }
            }

            sendTasks.Add(SafeSendAsync(clientInGame, new NetworkFrame(clientFrames)));
        }

        if (clientManager is not null)
        {
            HashSet<long> specIds = game.GetSpectatorUserIds().ToHashSet();
            if (specIds.Count > 0)
            {
                NetworkFrame spectatorFrame = new(baseFrames);
                foreach (IClient spectator in clientManager.GetAllLoggedInClients().Where(c => c.User is not null && specIds.Contains(c.User.Id)))
                {
                    sendTasks.Add(SafeSendAsync(spectator, spectatorFrame));
                }
            }
        }

        await Task.WhenAll(sendTasks);
        return true;
    }

    /// <summary>
    /// Unlocks Turn 1 immediately after Call Your Padna poser choice is confirmed (or 25s timer expires),
    /// starting the turn timer and broadcasting Turn 1 opening moves to the chosen poser (winner or partner).
    /// </summary>
    public async Task<bool> StartOpeningTurnAfterPoserChoiceAsync(int gameId)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        Game? game = gameManager.GetById(gameId);
        if (game is null || game.IsLegacyDrawAdvance || game.IsMatchOver)
        {
            return false;
        }

        lock (game)
        {
            if (game.Phase != DominoCommon.com.domino.common.Scripts.Enums.MatchPhase.AWAITING_POSE ||
                game.MoveHistory.MoveHistory.Count > 0 ||
                !game.Players.Any(p => p.Hand.Count > 0))
            {
                return false;
            }

            game.ClearOpeningPresentationWindow();
            game.SyncOpeningPoserToCurrentPlayer();
            game.BumpStateVersion();
        }

        if (!game.GeneralTimer.HasStarted)
        {
            await dispatcher.Dispatch(new GetGeneralTimerOfGameQuery(gameId));
        }

        gameManager.StartTimerPlayerTurn(game.Id);
        Timer timerPerTurn = await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(gameId));
        ITokenManager? tokenManager = scope.ServiceProvider.GetService<ITokenManager>();
        IClientManager? clientManager = scope.ServiceProvider.GetService<IClientManager>();
        List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(gameId));

        List<MessageFrame> baseFrames =
        [
            MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
            MessageFrameBuilder.NumberOfDominoPerPlayerFrame(DtoBuilder.GetNumberOfDominoPerPlayerDto(game.GetNumberOfDominoAllPlayer()))
        ];

        List<Task> sendTasks = [];
        foreach (IClient clientInGame in clientsInGame)
        {
            List<MessageFrame> clientFrames = [.. baseFrames];
            if (clientInGame.User is not null)
            {
                GamePlayer? seatedPlayer = game.Players.FirstOrDefault(p => p.Id == clientInGame.User.Id);
                if (seatedPlayer is not null)
                {
                    Guid authToken = tokenManager is not null ? tokenManager.GetTokenForClient(clientInGame) : Guid.Empty;
                    RejoinMatchSnapshotDto snapshot = DtoBuilder.GetMatchStateSnapshotDto(game, seatedPlayer, authToken);
                    clientFrames.Add(MessageFrameBuilder.SyncMatchStatePushFrame(snapshot));
                }

                if (clientInGame.User.Id == game.PlayerPlaying.Id)
                {
                    clientFrames.Add(MessageFrameBuilder.PossibleMovesFrame(DtoBuilder.GetPlayerPossibleMovesDto(game)));
                }
            }

            sendTasks.Add(SafeSendAsync(clientInGame, new NetworkFrame(clientFrames)));
        }

        if (clientManager is not null)
        {
            HashSet<long> specIds = game.GetSpectatorUserIds().ToHashSet();
            if (specIds.Count > 0)
            {
                NetworkFrame spectatorFrame = new(baseFrames);
                foreach (IClient spectator in clientManager.GetAllLoggedInClients().Where(c => c.User is not null && specIds.Contains(c.User.Id)))
                {
                    sendTasks.Add(SafeSendAsync(spectator, spectatorFrame));
                }
            }
        }

        await Task.WhenAll(sendTasks);
        return true;
    }

    private static async Task SafeSendAsync(IClient client, NetworkFrame frame)
    {
        try
        {
            await client.SendAsync(frame);
        }
        catch
        {
            // Disconnected sockets are handled by the disconnect grace pipeline
        }
    }

    private async Task CheckForGeneralTimerInGames()
    {
        if (timeElapsedGeneralGame.TotalSeconds < 1)
        {
            return;
        }

        IServiceScope scope = serviceProvider.CreateScope();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        List<int> gamesWithTimerExpired = await dispatcher.Dispatch(new UpdateGeneralGameTimerCommand((int)timeElapsedGeneralGame.TotalSeconds));

        timeElapsedGeneralGame -= new TimeSpan(0, 0, (int)timeElapsedGeneralGame.TotalSeconds);

        foreach (int gameId in gamesWithTimerExpired)
        {
            logger.LogInformation("Game {gameId} has general timer expired", gameId);
            IGameManager gm = scope.ServiceProvider.GetRequiredService<IGameManager>();
            Game? expiringGame = gm.GetById(gameId);
            if (expiringGame is not null && !expiringGame.IsLegacyDrawAdvance)
            {
                MatchForfeitResult? pairForfeit = expiringGame.EvaluateFullPairAbsentAtMatchEnd();
                if (pairForfeit is not null)
                {
                    await FinalizeForfeitedMatchAsync(expiringGame, pairForfeit);
                    continue;
                }
            }

            List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(gameId));
            Game game = await dispatcher.Dispatch(new GameEndingCommand(gameId));
            Chat chat = await dispatcher.Dispatch(new GetChatQuery(game.ChatId));

            List<MessageFrame> expiredEndFrames =
            [
                MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(chat)),
                MessageFrameBuilder.EndGameFrame(DtoBuilder.GetEndGameDto(true, game))
            ];
            if (game.LastMatchEloBreakdown is not null)
            {
                expiredEndFrames.Add(MessageFrameBuilder.MatchEloBreakdownFrame(game.LastMatchEloBreakdown));
            }
            NetworkFrame frame = new(expiredEndFrames);
            foreach (IClient clientInGame in clientsInGame)
            {
                await clientInGame.SendAsync(frame);
            }

            await dispatcher.Dispatch(new SaveGameCommand(game.Id));
        }
    }

    private async Task CheckForPlayerTurnTimer()
    {
        if (timeElapsedTurnPerPlayer.TotalSeconds < 1)
        {
            return;
        }

        IServiceScope scope = serviceProvider.CreateScope();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        List<int> gamesWithTimerExpired = await dispatcher.Dispatch(new UpdatePlayerTurnGameTimerCommand((int)timeElapsedTurnPerPlayer.TotalSeconds));

        timeElapsedTurnPerPlayer -= new TimeSpan(0, 0, (int)timeElapsedTurnPerPlayer.TotalSeconds);

        foreach (int gameId in gamesWithTimerExpired)
        {
            logger.LogInformation("Game {gameId} has player timer expired", gameId);
            List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(gameId));
            IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
            Game? game = gameManager.GetById(gameId);
            if (game is null) continue;

            long previousPlayerId = game.PlayerPlaying.Id;

            if (!game.IsLegacyDrawAdvance)
            {
                IClientManager? cm = scope.ServiceProvider.GetService<IClientManager>();
                await HandleRoatanTurnTimerExpired(dispatcher, game, clientsInGame, previousPlayerId, cm);
                continue;
            }

            if (clientsInGame.Count == 0) continue;

            Domino? domino = await dispatcher.Dispatch(new GetDominoFromStackQuery(gameId));
            PlayerPlayDto drawDto = new();
            PlayerPlayDto drawForPlayerDto = new();
            if (domino is not null)
            {
                drawDto = new PlayerPlayDto
                {
                    PlayActionType = PlayActionType.Draw,
                    IdUserPlayed = game.PlayerPlaying.Id,
                };
                drawForPlayerDto = DtoBuilder.CopyPlayerPlayDto(drawDto);
                drawForPlayerDto.Moves = new MoveDto
                {
                    Domino = new DominoDto
                    {
                        Side1 = domino.Side1,
                        Side2 = domino.Side2
                    },
                    PlayerId = game.PlayerPlaying.Id,
                };
            }

            game = await dispatcher.Dispatch(new GameChangeTurnTimerCommand(gameId, timerExpired: true));

            Timer timerPerTurn = await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(gameId));

            Dictionary<long, int> numberOfDomino = await dispatcher.Dispatch(new GameGetNumberOfDominoQuery(game.Id));

            foreach (IClient clientInGame in clientsInGame)
            {
                if (clientInGame.User!.Id == previousPlayerId)
                {
                    await clientInGame.SendAsync(new NetworkFrame([
                            MessageFrameBuilder.PlayerPlaysFrame(drawForPlayerDto),
                            MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game.PlayerPlaying.Id, DtoBuilder.GetTimerDto(timerPerTurn))),
                            MessageFrameBuilder.NumberOfDominoPerPlayerFrame(DtoBuilder.GetNumberOfDominoPerPlayerDto(numberOfDomino))
                    ]));
                }
                else
                {
                    await clientInGame.SendAsync(new NetworkFrame([
                            MessageFrameBuilder.PlayerPlaysFrame(drawDto),
                            MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game.PlayerPlaying.Id, DtoBuilder.GetTimerDto(timerPerTurn))),
                            MessageFrameBuilder.NumberOfDominoPerPlayerFrame(DtoBuilder.GetNumberOfDominoPerPlayerDto(numberOfDomino))
                    ]));
                }
                if (clientInGame.User!.Id == game.PlayerPlaying.Id)
                {
                    await clientInGame.SendAsync(new NetworkFrame(MessageFrameBuilder.PossibleMovesFrame(DtoBuilder.GetPlayerPossibleMovesDto(game))));
                }
            }
        }
    }

    private async Task HandleRoatanTurnTimerExpired(
        IMessageDispatcher dispatcher,
        Game game,
        List<IClient> clientsInGame,
        long previousPlayerId,
        IClientManager? clientManager = null)
    {
        List<Domino> drawnDominoes;
        GameMove? placedMove = null;
        bool playedTile = false;
        bool passed = false;

        if (game.PlayerPlaying.IsBotControlled)
        {
            (playedTile, passed, drawnDominoes, placedMove) = game.ExecuteBotTakeoverTurn(previousPlayerId);
        }
        else if (game.IsCurrentPlayerAutoPassTurn())
        {
            passed = game.ExecuteAutoPassOnTimeout(previousPlayerId);
            drawnDominoes = [];
        }
        else
        {
            (playedTile, passed, drawnDominoes, placedMove, _) = game.ExecuteTimeoutAutoPlay(previousPlayerId);
        }

        List<IClient> spectators = [];
        if (clientManager is not null)
        {
            HashSet<long> specIds = game.GetSpectatorUserIds().ToHashSet();
            if (specIds.Count > 0)
            {
                spectators = clientManager.GetAllLoggedInClients()
                    .Where(c => c.User is not null && specIds.Contains(c.User.Id))
                    .ToList();
            }
        }

        // Send any auto-drawn dominoes first (spectators only receive concealed publicDraw!)
        foreach (Domino drawn in drawnDominoes)
        {
            PlayerPlayDto publicDraw = new()
            {
                PlayActionType = PlayActionType.Draw,
                IdUserPlayed = previousPlayerId,
                StateVersion = game.StateVersion
            };
            PlayerPlayDto privateDraw = DtoBuilder.CopyPlayerPlayDto(publicDraw);
            privateDraw.Moves = new MoveDto
            {
                Domino = new DominoDto { Side1 = drawn.Side1, Side2 = drawn.Side2 },
                PlayerId = previousPlayerId
            };

            List<Task> drawSends = [];
            foreach (IClient clientInGame in clientsInGame)
            {
                PlayerPlayDto payload = clientInGame.User!.Id == previousPlayerId ? privateDraw : publicDraw;
                drawSends.Add(SafeSendAsync(clientInGame, new NetworkFrame(MessageFrameBuilder.PlayerPlaysFrame(payload))));
            }
            NetworkFrame spectatorDrawFrame = new(MessageFrameBuilder.PlayerPlaysFrame(publicDraw));
            foreach (IClient spectator in spectators)
            {
                drawSends.Add(SafeSendAsync(spectator, spectatorDrawFrame));
            }
            await Task.WhenAll(drawSends);
        }

        bool handEnded = game.CheckEndGame();
        game = await dispatcher.Dispatch(new GameChangeTurnTimerCommand(game.Id, timerExpired: false));
        Timer timerPerTurn = handEnded
            ? game.PlayerTurnTimer
            : await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(game.Id));
        Dictionary<long, int> numberOfDomino = await dispatcher.Dispatch(new GameGetNumberOfDominoQuery(game.Id));

        PlayerPlayDto? actionDto = null;
        if (playedTile && placedMove is not null)
        {
            actionDto = new PlayerPlayDto
            {
                IdUserPlayed = previousPlayerId,
                PlayActionType = PlayActionType.PlaceDomino,
                Moves = DtoBuilder.BuildMoveDto(placedMove),
                StateVersion = game.StateVersion
            };
        }
        else if (passed)
        {
            actionDto = new PlayerPlayDto
            {
                IdUserPlayed = previousPlayerId,
                PlayActionType = PlayActionType.Pass,
                StateVersion = game.StateVersion
            };
        }

        List<MessageFrame> publicTurnFrames = [];
        if (actionDto is not null)
        {
            publicTurnFrames.Add(MessageFrameBuilder.PlayerPlaysFrame(actionDto));
        }
        publicTurnFrames.Add(MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))));
        publicTurnFrames.Add(MessageFrameBuilder.NumberOfDominoPerPlayerFrame(DtoBuilder.GetNumberOfDominoPerPlayerDto(numberOfDomino)));
        NetworkFrame publicTurnNetworkFrame = new(publicTurnFrames);

        List<Task> turnSends = [];
        foreach (IClient clientInGame in clientsInGame)
        {
            if (!handEnded && clientInGame.User!.Id == game.PlayerPlaying.Id)
            {
                List<MessageFrame> activeFrames = [.. publicTurnFrames, MessageFrameBuilder.PossibleMovesFrame(DtoBuilder.GetPlayerPossibleMovesDto(game))];
                turnSends.Add(SafeSendAsync(clientInGame, new NetworkFrame(activeFrames)));
            }
            else
            {
                turnSends.Add(SafeSendAsync(clientInGame, publicTurnNetworkFrame));
            }
        }

        foreach (IClient spectator in spectators)
        {
            turnSends.Add(SafeSendAsync(spectator, publicTurnNetworkFrame));
        }
        await Task.WhenAll(turnSends);

        if (handEnded)
        {
            if (!game.IsMatchCompletedForEndGame)
            {
                game.PlayerTurnTimer.HasStarted = false;
                game.PlayerTurnTimer.Duration = 0;
                game.BotTurnDelayRemainingSeconds = 0.0;

                EndGameDto roundEndDto = DtoBuilder.GetEndGameDto(true, game);
                NetworkFrame roundEndFrame = new(MessageFrameBuilder.EndGameFrame(roundEndDto));
                List<Task> endSends = [];
                foreach (IClient clientInGame in clientsInGame)
                {
                    endSends.Add(SafeSendAsync(clientInGame, roundEndFrame));
                }
                foreach (IClient spectator in spectators)
                {
                    endSends.Add(SafeSendAsync(spectator, roundEndFrame));
                }
                await Task.WhenAll(endSends);
                return;
            }

            if (game.IsMatchOver)
            {
                MatchForfeitResult? pairForfeit = game.EvaluateFullPairAbsentAtMatchEnd();
                if (pairForfeit is not null)
                {
                    await FinalizeForfeitedMatchAsync(game, pairForfeit);
                    return;
                }
            }

            Game endedGame = await dispatcher.Dispatch(new GameEndingCommand(game.Id));
            Chat chat = await dispatcher.Dispatch(new GetChatQuery(endedGame.ChatId));
            List<MessageFrame> endFrames =
            [
                MessageFrameBuilder.EndGameFrame(DtoBuilder.GetEndGameDto(true, endedGame)),
                MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(chat))
            ];
            if (endedGame.LastMatchEloBreakdown is not null)
            {
                endFrames.Add(MessageFrameBuilder.MatchEloBreakdownFrame(endedGame.LastMatchEloBreakdown));
            }
            NetworkFrame endFrame = new(endFrames);
            foreach (IClient clientInGame in clientsInGame)
            {
                await SafeSendAsync(clientInGame, endFrame);
            }
            NetworkFrame specEndFrame = new(MessageFrameBuilder.EndGameFrame(DtoBuilder.GetEndGameDto(true, endedGame)));
            foreach (IClient spectator in spectators)
            {
                await SafeSendAsync(spectator, specEndFrame);
            }
            await dispatcher.Dispatch(new SaveGameCommand(endedGame.Id));
        }
    }

    private async Task CheckForDisconnectGraceTimers()
    {
        if (timeElapsedDisconnectGrace.TotalSeconds < 1)
        {
            return;
        }

        int wholeSeconds = (int)timeElapsedDisconnectGrace.TotalSeconds;
        timeElapsedDisconnectGrace -= new TimeSpan(0, 0, wholeSeconds);

        await ProcessDisconnectGraceTimersAsync(wholeSeconds);
    }

    public async Task ProcessDisconnectGraceTimersAsync(double deltaSeconds)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        MatchAbandonmentService? abandonmentService = scope.ServiceProvider.GetService<MatchAbandonmentService>();

        foreach (Game game in gameManager.GetAllActiveGames())
        {
            (List<long> convertedIds, bool shouldCloseRoom, MatchForfeitResult? forfeitResult) = game.TickDisconnectGraceTimersWithForfeit(deltaSeconds);

            if (forfeitResult is not null)
            {
                logger.LogInformation("Game {gameId}: Triggered disconnect forfeit ({reason}); ending match and awarding win", game.Id, forfeitResult.Reason);
                await FinalizeForfeitedMatchAsync(game, forfeitResult);
                continue;
            }

            foreach (long playerId in convertedIds)
            {
                logger.LogInformation("Game {gameId}: Player {playerId} exceeded 60s disconnect grace window and was permanently converted to a bot", game.Id, playerId);
                if (abandonmentService is not null)
                {
                    await abandonmentService.ApplyAbandonmentPenaltyAsync(game, playerId, awardOpponents: false);
                }
            }

            if (shouldCloseRoom)
            {
                logger.LogInformation("Game {gameId}: All human players timed out; closing room", game.Id);
                gameManager.DeleteGame(game.Id);
            }
        }
    }

    public async Task FinalizeForfeitedMatchAsync(Game game, MatchForfeitResult forfeitResult)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        IGameManager gameManager = scope.ServiceProvider.GetRequiredService<IGameManager>();
        MatchAbandonmentService? abandonmentService = scope.ServiceProvider.GetService<MatchAbandonmentService>();
        IClientManager? clientManager = scope.ServiceProvider.GetService<IClientManager>();
        IChatManager? chatManager = scope.ServiceProvider.GetService<IChatManager>();
        PresenceService? presenceService = scope.ServiceProvider.GetService<PresenceService>();

        if (abandonmentService is not null)
        {
            await abandonmentService.ApplyMatchForfeitOutcomeAsync(game, forfeitResult);
        }

        Chat? chat = chatManager is not null && game.ChatId > 0 ? chatManager.GetById(game.ChatId) : null;
        EndGameDto endDto = DtoBuilder.GetEndGameDto(true, game);

        List<MessageFrame> endFrames = [MessageFrameBuilder.EndGameFrame(endDto)];
        if (chat is not null)
        {
            endFrames.Add(MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(chat)));
        }
        if (game.LastMatchEloBreakdown is not null)
        {
            endFrames.Add(MessageFrameBuilder.MatchEloBreakdownFrame(game.LastMatchEloBreakdown));
        }
        NetworkFrame playerEndFrame = new(endFrames);
        NetworkFrame spectatorEndFrame = new(MessageFrameBuilder.EndGameFrame(endDto));

        if (clientManager is not null)
        {
            HashSet<long> activePlayerIds = game.Players
                .Where(p => p.IsHumanSeat && p.Id > 0 && !p.IsDisconnected && !p.IsPermanentlyBot)
                .Select(p => p.Id)
                .ToHashSet();
            HashSet<long> spectatorIds = game.GetSpectatorUserIds().ToHashSet();

            foreach (IClient client in clientManager.GetAllLoggedInClients())
            {
                if (client.User is null) continue;
                if (activePlayerIds.Contains(client.User.Id))
                {
                    if (chat is not null && chatManager is not null)
                    {
                        try { chatManager.ClientLeaveChat(client, chat.Id); } catch { }
                    }
                    try { await client.SendAsync(playerEndFrame); } catch { }
                }
                else if (spectatorIds.Contains(client.User.Id))
                {
                    try { await client.SendAsync(spectatorEndFrame); } catch { }
                }
            }
        }

        if (gameManager.GetById(game.Id) is not null)
        {
            gameManager.DeleteGame(game.Id);
        }

        if (presenceService is not null)
        {
            try { await presenceService.BroadcastRosterAsync(); } catch { }
        }
    }

    private static async Task SendHandsToPlayers(List<IClient> clientsInGame, Game game)
    {
        List<Task> tasks = [];
        foreach (GamePlayer player in game.Players)
        {
            IClient? clientForPlayer = clientsInGame.FirstOrDefault(c => c.User!.Id == player.Id);
            if (clientForPlayer is not null)
            {
                tasks.Add(SafeSendAsync(clientForPlayer, new NetworkFrame(MessageFrameBuilder.DominoDistributionFrame(DtoBuilder.GetHandDto(game, player)))));
            }
        }
        await Task.WhenAll(tasks);
    }
}
