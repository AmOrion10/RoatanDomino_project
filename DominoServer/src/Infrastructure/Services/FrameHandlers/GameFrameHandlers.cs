using Application;
using Application.Common;
using Application.Exceptions;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Queries.Chat;
using Application.Messages.Queries.Game;
using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Infrastructure.Services.ServerUpdate;

using Timer = Domain.Timer;

namespace Infrastructure.Services.FrameHandlers;

public class GameFrameHandlers(
    IMessageDispatcher dispatcher,
    IGameManager gameManager,
    ITokenManager tokenManager,
    IChatManager chatManager,
    GameServerUpdater gameServerUpdater,
    IClientManager? clientManager = null,
    MatchAbandonmentService? abandonmentService = null) : BaseFrameHandlers
{
    public override void RegisterHandlers(IMessageFrameHandler handler)
    {
        handler.RegisterHandler(FrameCommandType.ReadyInGame, ReadyInGameCallback);
        handler.RegisterHandler(FrameCommandType.PlayerPlays, PlayerPlaysCallback);
        handler.RegisterHandler(FrameCommandType.LeaveGame, LeaveGameCallback);
        handler.RegisterHandler(FrameCommandType.CheckActiveMatch, CheckActiveMatchCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.RejoinMatch, RejoinMatchCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.AbandonMatch, AbandonMatchCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.JoinAsSpectator, JoinAsSpectatorCallback);
        handler.RegisterHandler(FrameCommandType.LeaveSpectator, LeaveSpectatorCallback);
        handler.RegisterHandler(FrameCommandType.SyncMatchState, SyncMatchStateCallback);
        handler.RegisterHandler(FrameCommandType.ConfirmPoserChoice, ConfirmPoserChoiceCallback);
    }

    private async Task ConfirmPoserChoiceCallback(MessageFrame frame, IClient client)
    {
        ConfirmPoserChoiceDto req = string.IsNullOrWhiteSpace(frame.Message)
            ? new ConfirmPoserChoiceDto()
            : frame.GetObjectFromMessage<ConfirmPoserChoiceDto>();

        long userId = client.User?.Id ?? 0;
        Game? game = gameManager.GetForClient(client);
        if (game is null && req.MatchId > 0 && userId > 0)
        {
            Game? byId = gameManager.GetById(req.MatchId);
            if (byId is not null && byId.Players.Any(p => p.Id == userId))
            {
                game = byId;
            }
        }

        if (game is null || userId <= 0)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "No active match found for pose choice."),
                FrameCommandType.ConfirmPoserChoice)));
            return;
        }

        long? confirmedPoserId;
        bool hasDealtTiles;
        lock (game)
        {
            confirmedPoserId = game.ConfirmPoserChoice(userId, req.Choice);
            hasDealtTiles = game.Players.Any(p => p.Hand.Count > 0);
        }

        if (!confirmedPoserId.HasValue)
        {
            List<MessageFrame> rejectFrames =
            [
                MessageFrameBuilder.ResponseFrame(
                    ResponseDto.Error(ErrorTypes.Unknown, "Pose choice is not currently awaiting your selection."),
                    FrameCommandType.ConfirmPoserChoice)
            ];
            GamePlayer? seated = game.Players.FirstOrDefault(p => p.Id == userId);
            if (seated is not null)
            {
                Guid authToken = tokenManager.GetTokenForClient(client);
                rejectFrames.Add(MessageFrameBuilder.SyncMatchStatePushFrame(
                    DtoBuilder.GetMatchStateSnapshotDto(game, seated, authToken)));
            }
            await client.SendAsync(new NetworkFrame(rejectFrames));
            return;
        }

        await SendOkToClient(client, FrameCommandType.ConfirmPoserChoice);

        if (hasDealtTiles)
        {
            await gameServerUpdater.StartOpeningTurnAfterPoserChoiceAsync(game.Id);
        }
    }

    private async Task SyncMatchStateCallback(MessageFrame frame, IClient client)
    {
        RejoinSessionRequestDto req = string.IsNullOrWhiteSpace(frame.Message)
            ? new RejoinSessionRequestDto()
            : frame.GetObjectFromMessage<RejoinSessionRequestDto>();

        long userId = client.User?.Id ?? 0;
        Game? game = gameManager.GetForClient(client);
        if (game is null && req.MatchId > 0 && userId > 0)
        {
            Game? byId = gameManager.GetById(req.MatchId);
            if (byId is not null && byId.Players.Any(p => p.Id == userId && !p.IsPermanentlyBot))
            {
                game = byId;
            }
        }

        if (game is null || userId <= 0)
        {
            ResponseObjectDto<RejoinMatchSnapshotDto> fail = new()
            {
                OkResult = false,
                ErrorType = ErrorTypes.Unknown,
                ErrorMessage = "No active match found for your account."
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(fail, FrameCommandType.SyncMatchState)));
            return;
        }

        GamePlayer? player = game.Players.FirstOrDefault(p => p.Id == userId && !p.IsPermanentlyBot);
        if (player is null)
        {
            ResponseObjectDto<RejoinMatchSnapshotDto> fail = new()
            {
                OkResult = false,
                ErrorType = ErrorTypes.Unknown,
                ErrorMessage = "You do not have an active player seat in this match."
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(fail, FrameCommandType.SyncMatchState)));
            return;
        }

        game.RemoveSpectator(userId);
        if (player.IsDisconnected && !game.IsMatchOver)
        {
            game.RejoinPlayerByUserId(userId);
        }

        // If the match is waiting between multi-round hands or hasn't dealt opening hand yet, deal immediately
        // so the sync snapshot always contains a real live hand and clients never hang on "Waiting for server to deal dominoes...".
        if (!game.IsLegacyDrawAdvance && game.IsAwaitingNextRound)
        {
            await gameServerUpdater.StartAndDealNextRoundAsync(game.Id);
        }
        else if (!game.IsLegacyDrawAdvance && !game.HasDealtOpeningHand)
        {
            foreach (GamePlayer seated in game.Players)
            {
                seated.IsReady = true;
            }
            await gameServerUpdater.StartAndDealGameAsync(game.Id, skipOpeningDelay: true);
        }

        Guid authToken = tokenManager.GetTokenForClient(client);
        ResponseObjectDto<RejoinMatchSnapshotDto> response = DtoBuilder.GetRejoinMatchSnapshotDto(game, player, authToken);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, FrameCommandType.SyncMatchState)));
    }

    private async Task JoinAsSpectatorCallback(MessageFrame frame, IClient client)
    {
        JoinSpectatorDto req = frame.GetObjectFromMessage<JoinSpectatorDto>();
        Game? game = gameManager.GetById(req.GameId);
        if (game is null || game.IsMatchOver)
        {
            ResponseObjectDto<SpectatorMatchSnapshotDto> fail = new()
            {
                OkResult = false,
                ErrorType = ErrorTypes.Unknown,
                ErrorMessage = "That match is no longer live."
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(fail, FrameCommandType.JoinAsSpectator)));
            return;
        }

        long userId = client.User?.Id ?? 0;
        if (game.Players.Any(p => p.Id == userId && !p.IsPermanentlyBot))
        {
            ResponseObjectDto<SpectatorMatchSnapshotDto> fail = new()
            {
                OkResult = false,
                ErrorType = ErrorTypes.Unknown,
                ErrorMessage = "You have an active seat in this match — tap PLAY to rejoin."
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(fail, FrameCommandType.JoinAsSpectator)));
            return;
        }

        // If previously spectating another game, notify that game's viewers/players too
        Game? previousGame = gameManager.GetSpectatedGameForUser(userId);
        gameManager.AddSpectator(game.Id, userId);

        SpectatorMatchSnapshotDto snapshot = DtoBuilder.GetSpectatorMatchSnapshotDto(game);
        ResponseObjectDto<SpectatorMatchSnapshotDto> response = new()
        {
            OkResult = true,
            Object = snapshot
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, FrameCommandType.JoinAsSpectator)));

        if (previousGame is not null && previousGame.Id != game.Id)
        {
            await BroadcastSpectatorCountAsync(previousGame);
        }
        await BroadcastSpectatorCountAsync(game);
    }

    private async Task LeaveSpectatorCallback(MessageFrame frame, IClient client)
    {
        LeaveSpectatorDto? req = string.IsNullOrWhiteSpace(frame.Message)
            ? null
            : frame.GetObjectFromMessage<LeaveSpectatorDto>();

        long userId = client.User?.Id ?? 0;
        List<Game> affected = [];
        if (req is not null && req.GameId > 0)
        {
            if (gameManager.RemoveSpectator(req.GameId, userId))
            {
                Game? g = gameManager.GetById(req.GameId);
                if (g is not null) affected.Add(g);
            }
        }
        else
        {
            affected = gameManager.RemoveSpectatorFromAllGames(userId);
        }

        await SendOkToClient(client, FrameCommandType.LeaveSpectator);

        foreach (Game g in affected)
        {
            await BroadcastSpectatorCountAsync(g);
        }
    }

    private List<IClient> GetSpectatorClients(Game game)
    {
        if (clientManager is null) return [];
        HashSet<long> specIds = game.GetSpectatorUserIds().ToHashSet();
        if (specIds.Count == 0) return [];
        return clientManager.GetAllLoggedInClients()
            .Where(c => c.User is not null && specIds.Contains(c.User.Id))
            .ToList();
    }

    private async Task BroadcastSpectatorCountAsync(Game game)
    {
        if (clientManager is null) return;
        HashSet<long> recipientIds = game.Players.Select(p => p.Id).Concat(game.GetSpectatorUserIds()).ToHashSet();
        if (recipientIds.Count == 0) return;

        NetworkFrame countFrame = new(MessageFrameBuilder.SpectatorCountUpdatedFrame(new SpectatorCountUpdateDto
        {
            GameId = game.Id,
            SpectatorCount = game.SpectatorCount
        }));

        foreach (IClient target in clientManager.GetAllLoggedInClients())
        {
            if (target.User is not null && recipientIds.Contains(target.User.Id))
            {
                try { await target.SendAsync(countFrame); } catch { }
            }
        }
    }

    private async Task CheckActiveMatchCallback(MessageFrame frame, IClient client)
    {
        RejoinSessionRequestDto req = string.IsNullOrWhiteSpace(frame.Message)
            ? new RejoinSessionRequestDto()
            : frame.GetObjectFromMessage<RejoinSessionRequestDto>();
        long effectivePlayerId = req.PlayerId > 0 ? req.PlayerId : (client.User?.Id ?? 0);
        string? token = !string.IsNullOrWhiteSpace(req.ReconnectToken)
            ? req.ReconnectToken
            : (client.IsLoggedIn && client.User is not null && client.User.Id == effectivePlayerId ? null : string.Empty);

        Game? game = gameManager.FindRejoinableGameForUser(effectivePlayerId, req.MatchId, token, out int remainingSeconds);
        ResponseObjectDto<ActiveMatchCheckResponseDto> response = DtoBuilder.GetActiveMatchCheckResponseDto(game, effectivePlayerId, remainingSeconds);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, FrameCommandType.CheckActiveMatch)));
    }

    private async Task RejoinMatchCallback(MessageFrame frame, IClient client)
    {
        RejoinSessionRequestDto req = string.IsNullOrWhiteSpace(frame.Message)
            ? new RejoinSessionRequestDto()
            : frame.GetObjectFromMessage<RejoinSessionRequestDto>();
        long effectivePlayerId = req.PlayerId > 0 ? req.PlayerId : (client.User?.Id ?? 0);
        bool authenticatedSameUser = client.IsLoggedIn && client.User is not null && client.User.Id == effectivePlayerId;
        bool hasToken = !string.IsNullOrWhiteSpace(req.ReconnectToken);

        Game? game = hasToken
            ? gameManager.FindRejoinableGame(req.MatchId, effectivePlayerId, req.ReconnectToken, out _)
            : (authenticatedSameUser ? gameManager.FindRejoinableGameForUser(effectivePlayerId, req.MatchId, null, out _) : null);

        bool rejoined = false;
        if (game is not null)
        {
            rejoined = hasToken
                ? game.RejoinPlayer(effectivePlayerId, req.ReconnectToken)
                : (authenticatedSameUser && game.RejoinPlayerByUserId(effectivePlayerId));
        }

        if (game is null || !rejoined)
        {
            ResponseObjectDto<RejoinMatchSnapshotDto> fail = new()
            {
                OkResult = false,
                ErrorType = ErrorTypes.Unknown
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(fail, FrameCommandType.RejoinMatch)));
            return;
        }

        GamePlayer player = game.Players.First(p => p.Id == effectivePlayerId);

        // Re-bind the player's socket to their original seat and preserve/issue a valid auth token
        Guid existingToken = authenticatedSameUser ? tokenManager.GetTokenForClient(client) : Guid.Empty;
        client.User = player;
        client.IsLoggedIn = true;
        Guid authToken;
        if (existingToken != Guid.Empty)
        {
            authToken = existingToken;
        }
        else
        {
            tokenManager.RemoveTokenForClientIfPresent(client);
            authToken = tokenManager.GenerateTokenForClient(client);
        }

        if (game.ChatId > 0)
        {
            try
            {
                chatManager.ClientJoinChat(client, game.ChatId);
            }
            catch
            {
                // Chat may already contain or not exist in unit/mock setups
            }
        }

        ResponseObjectDto<RejoinMatchSnapshotDto> snapshotResponse = DtoBuilder.GetRejoinMatchSnapshotDto(game, player, authToken);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(snapshotResponse, FrameCommandType.RejoinMatch)));
    }

    private async Task AbandonMatchCallback(MessageFrame frame, IClient client)
    {
        RejoinSessionRequestDto req = string.IsNullOrWhiteSpace(frame.Message)
            ? new RejoinSessionRequestDto()
            : frame.GetObjectFromMessage<RejoinSessionRequestDto>();
        long effectivePlayerId = req.PlayerId > 0 ? req.PlayerId : (client.User?.Id ?? 0);
        bool authenticatedSameUser = client.IsLoggedIn && client.User is not null && client.User.Id == effectivePlayerId;
        bool hasToken = !string.IsNullOrWhiteSpace(req.ReconnectToken);

        Game? game = hasToken
            ? gameManager.FindRejoinableGame(req.MatchId, effectivePlayerId, req.ReconnectToken, out _)
            : null;
        if (game is null && authenticatedSameUser)
        {
            game = gameManager.FindRejoinableGameForUser(effectivePlayerId, req.MatchId, null, out _)
                ?? gameManager.GetForClient(client);
        }

        Chat? leftGameChat = null;
        if (game is not null)
        {
            List<GamePlayer> snapshot = game.Players.ToList();
            bool abandoned = hasToken && game.AbandonDisconnectedSeat(effectivePlayerId, req.ReconnectToken);
            if (!abandoned && authenticatedSameUser)
            {
                abandoned = game.AbandonDisconnectedSeatByUserId(effectivePlayerId);
            }

            if (abandoned)
            {
                if (game.ChatId > 0)
                {
                    leftGameChat = chatManager.GetById(game.ChatId);
                    if (leftGameChat is not null)
                    {
                        try { chatManager.ClientLeaveChat(client, leftGameChat.Id); } catch { }
                    }
                }

                MatchForfeitResult? immediateForfeit = game.EvaluateImmediateForfeitAfterAbandon();
                if (immediateForfeit is not null)
                {
                    await gameServerUpdater.FinalizeForfeitedMatchAsync(game, immediateForfeit);
                }
                else
                {
                    if (abandonmentService is not null)
                    {
                        await abandonmentService.ApplyAbandonmentPenaltyAsync(
                            game,
                            effectivePlayerId,
                            snapshot,
                            awardOpponents: game.GetHumanSeats().Count <= 2);
                    }

                    if (game.AreAllHumanSeatsTimedOut())
                    {
                        gameManager.DeleteGame(game.Id);
                    }
                }
            }
        }

        List<MessageFrame> replyFrames = [];
        if (leftGameChat is not null)
        {
            replyFrames.Add(MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(leftGameChat)));
        }
        replyFrames.Add(MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), FrameCommandType.AbandonMatch));
        await client.SendAsync(new NetworkFrame(replyFrames));
    }

    private async Task ReadyInGameCallback(MessageFrame frame, IClient client)
    {
        int gameId = await dispatcher.Dispatch(new PlayerReadyInGameCommand(client));
        await SendOkToClient(client, FrameCommandType.ReadyInGame);

        Game? game = gameManager.GetById(gameId);
        if (game is not null && !game.IsLegacyDrawAdvance)
        {
            if (game.IsAwaitingNextRound)
            {
                await gameServerUpdater.StartAndDealNextRoundAsync(gameId);
                return;
            }

            if (game.HasDealtOpeningHand && client.User is not null)
            {
                GamePlayer? seatedPlayer = game.Players.FirstOrDefault(p => p.Id == client.User.Id);
                if (seatedPlayer is not null)
                {
                    game.RemoveSpectator(seatedPlayer.Id);
                    Guid authToken = tokenManager.GetTokenForClient(client);
                    RejoinMatchSnapshotDto snapshot = DtoBuilder.GetMatchStateSnapshotDto(game, seatedPlayer, authToken);
                    await client.SendAsync(new NetworkFrame(MessageFrameBuilder.SyncMatchStatePushFrame(snapshot)));
                }
                return;
            }

            if (!game.HasDealtOpeningHand)
            {
                await gameServerUpdater.StartAndDealGameAsync(gameId, skipOpeningDelay: true);
                return;
            }
        }

        Timer timer = await dispatcher.Dispatch(new GetStartTimerOfGameQuery(gameId));

        if (!timer.HasStarted) return;

        TimerDto timerDto = DtoBuilder.GetTimerDto(timer);
        List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(gameId));
        await BroadcastToClientsAsync(clientsInGame, new NetworkFrame(MessageFrameBuilder.GameStartingTimerFrame(timerDto)));
    }

    private async Task PlayerPlaysCallback(MessageFrame frame, IClient client)
    {
        Game game = await dispatcher.Dispatch(new GetGameForPlayerQuery(client));

        PlayerPlayDto dto = frame.GetObjectFromMessage<PlayerPlayDto>();

        GameAction gameAction;
        try
        {
            gameAction = await dispatcher.Dispatch(new NextGameActionCommand
            {
                GameId = game.Id,
                ActionType = dto.PlayActionType,
                Move = dto.PlayActionType == PlayActionType.PlaceDomino ? dto.Moves : null,
                IsSlam = dto.IsSlam || (dto.Moves?.IsSlam == true)
            });
        }
        catch (WrongPositionForDominoException ex) when (!game.IsLegacyDrawAdvance)
        {
            List<MessageFrame> rejectFrames =
            [
                MessageFrameBuilder.ResponseFrame(
                    ResponseDto.Error(ErrorTypes.WrongPositionForDomino, ex.Message),
                    FrameCommandType.PlayerPlays)
            ];
            if (client.User is not null)
            {
                GamePlayer? seated = game.Players.FirstOrDefault(p => p.Id == client.User.Id);
                if (seated is not null)
                {
                    Guid authToken = tokenManager.GetTokenForClient(client);
                    rejectFrames.Add(MessageFrameBuilder.SyncMatchStatePushFrame(
                        DtoBuilder.GetMatchStateSnapshotDto(game, seated, authToken)));
                }
            }
            await client.SendAsync(new NetworkFrame(rejectFrames));
            return;
        }

        if (dto.PlayActionType == PlayActionType.PlaceDomino && gameAction.PlacedDomino is not null)
        {
            dto.Moves = DtoBuilder.BuildMoveDto(gameAction.PlacedDomino);
            dto.IsSlam = gameAction.PlacedDomino.IsSlam;
        }
        dto.StateVersion = game.StateVersion;

        await SendOkToClient(client, FrameCommandType.PlayerPlays);

        List<IClient> clientsInGame = await dispatcher.Dispatch(new GetAllClientsForGameQuery(game.Id));

        if (dto.PlayActionType == PlayActionType.PlaceDomino)
        {
            await SendPlayerPlaceDomino(game.Id, dto, clientsInGame);
        }
        else if (dto.PlayActionType == PlayActionType.Draw || dto.PlayActionType == PlayActionType.Pass)
        {
            await SendPlayerDrawDomino(game.Id, gameAction, dto, clientsInGame);
        }

        if (gameAction.Type == GameActionType.EndGame)
        {
            await SendEndGame(game.Id, clientsInGame);
        }
        else if (game.PlayerPlaying.IsBotControlled)
        {
            // Bot turns execute automatically via GameServerUpdater on the short bot pacing timer
        }
        else if (gameAction.Type == GameActionType.NextPlayerBlocked)
        {
            while (gameAction.Type != GameActionType.EndGame && gameAction.Type != GameActionType.NextPlayerCanPlay)
            {
                await Task.Delay(2000);
                PlayActionType nextAction = game.CanDraw(game.PlayerPlaying.Id) || (game.IsLegacyDrawAdvance && !game.Stack.IsEmpty())
                    ? PlayActionType.Draw
                    : PlayActionType.Pass;
                PlayerPlayDto dtoNextPlayer = DtoBuilder.GetPlayerPlayDto(game.PlayerPlaying.Id, nextAction);
                gameAction = await dispatcher.Dispatch(new NextGameActionCommand
                {
                    ActionType = nextAction,
                    GameId = game.Id
                });
                await SendPlayerDrawDomino(game.Id, gameAction, dtoNextPlayer, clientsInGame);
            }
            if (gameAction.Type == GameActionType.EndGame)
            {
                await SendEndGame(game.Id, clientsInGame);
            }
            else if (gameAction.Type == GameActionType.NextPlayerCanPlay)
            {
                await SendPlayerPossibleMoves(clientsInGame);
            }
        }
        else if (gameAction.Type == GameActionType.NextPlayerCanPlay)
        {
            await SendPlayerPossibleMoves(clientsInGame);
        }
    }

    private async Task LeaveGameCallback(MessageFrame frame, IClient client)
    {
        Game? activeGameBeforeLeave = gameManager.GetForClient(client);
        List<GamePlayer>? rosterSnapshot = activeGameBeforeLeave?.Players.ToList();
        long leavingUserId = client.User?.Id ?? 0;

        // Modern online match in progress: reserve seat in 60-second grace window without dropping seat or penalizing immediately
        if (activeGameBeforeLeave is not null &&
            !activeGameBeforeLeave.IsLegacyDrawAdvance &&
            !activeGameBeforeLeave.IsMatchOver &&
            leavingUserId > 0)
        {
            activeGameBeforeLeave.MarkPlayerDisconnected(leavingUserId);

            Chat? gameChat = activeGameBeforeLeave.ChatId > 0 ? chatManager.GetById(activeGameBeforeLeave.ChatId) : null;
            if (gameChat is not null)
            {
                try { chatManager.ClientLeaveChat(client, gameChat.Id); } catch { }
            }

            List<MessageFrame> replyFrames = [];
            if (gameChat is not null)
            {
                replyFrames.Add(MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(gameChat)));
            }
            replyFrames.Add(MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType));
            await client.SendAsync(new NetworkFrame(replyFrames));
            return;
        }

        if (activeGameBeforeLeave is not null && leavingUserId > 0 && abandonmentService is not null)
        {
            await abandonmentService.ApplyAbandonmentPenaltyAsync(activeGameBeforeLeave, leavingUserId, rosterSnapshot);
        }

        LeaveGameResult result = await dispatcher.Dispatch(new LeaveGameCommand(client));

        NetworkFrame nframe = new([
            MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(result.Chat)),
            MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType)
        ]);
        await client.SendAsync(nframe);

        if (result.Game is null) // The game has been deleted
        {
            NetworkFrame networkFrame = new([
                MessageFrameBuilder.EndGameFrame(DtoBuilder.GetEndGameDto(false)),
                MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(result.Chat))
            ]);
            foreach (IClient clientInGame in result.ClientsInGame)
            {
                await clientInGame.SendAsync(networkFrame);
            }
        }
        else
        {
            NetworkFrame networkFrame = new(MessageFrameBuilder.PlayerLeftGameFrame(DtoBuilder.GetPlayerDto(client.User!)));
            foreach (IClient clientInGame in result.ClientsInGame)
            {
                await clientInGame.SendAsync(networkFrame);
            }
        }
    }

    private async Task SendPlayerPlaceDomino(int gameId, PlayerPlayDto dto, List<IClient> clientsInGame)
    {
        Game game = await dispatcher.Dispatch(new GameChangeTurnTimerCommand(gameId, timerExpired: false));

        Timer timerPerTurn = await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(gameId));

        Dictionary<long, int> numberOfDomino = await dispatcher.Dispatch(new GameGetNumberOfDominoQuery(game.Id));
        NumberOfDominoPerPlayerDto dtoNumberDomino = DtoBuilder.GetNumberOfDominoPerPlayerDto(numberOfDomino);

        NetworkFrame publicPlaceFrame = new([
            MessageFrameBuilder.PlayerPlaysFrame(dto),
            MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
            MessageFrameBuilder.NumberOfDominoPerPlayerFrame(dtoNumberDomino)
        ]);

        await BroadcastToClientsAsync(clientsInGame.Concat(GetSpectatorClients(game)), publicPlaceFrame);
    }

    private static Task BroadcastToClientsAsync(IEnumerable<IClient> targets, NetworkFrame frame)
    {
        List<Task> tasks = [];
        foreach (IClient target in targets)
        {
            tasks.Add(SafeSendAsync(target, frame));
        }
        return Task.WhenAll(tasks);
    }

    private static async Task SafeSendAsync(IClient client, NetworkFrame frame)
    {
        try
        {
            await client.SendAsync(frame);
        }
        catch
        {
        }
    }

    private async Task SendPlayerDrawDomino(int gameId, GameAction gameAction, PlayerPlayDto dto, List<IClient> clientsInGame)
    {
        PlayerPlayDto dtoPlayerPlaying = DtoBuilder.CopyPlayerPlayDto(dto);
        Game game = await dispatcher.Dispatch(new GameChangeTurnTimerCommand(gameId, timerExpired: false));

        Timer timerPerTurn = await dispatcher.Dispatch(new GetPlayerTurnTimerQuery(gameId));

        if (gameAction.DrawDomino is not null)
        {
            dtoPlayerPlaying.Moves = new MoveDto
            {
                Domino = new DominoDto
                {
                    Side1 = gameAction.DrawDomino!.Side1,
                    Side2 = gameAction.DrawDomino!.Side2
                }
            };
            Dictionary<long, int> numberOfDomino = await dispatcher.Dispatch(new GameGetNumberOfDominoQuery(game.Id));
            NumberOfDominoPerPlayerDto dtoNumberDomino = DtoBuilder.GetNumberOfDominoPerPlayerDto(numberOfDomino);

            NetworkFrame publicDrawFrame = new([
                MessageFrameBuilder.PlayerPlaysFrame(dto),
                MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
                MessageFrameBuilder.NumberOfDominoPerPlayerFrame(dtoNumberDomino)
            ]);

            List<Task> drawTasks = [];
            foreach (IClient clientInGame in clientsInGame)
            {
                if (clientInGame.User!.Id == dto.IdUserPlayed)
                {
                    drawTasks.Add(SafeSendAsync(clientInGame, new NetworkFrame([
                        MessageFrameBuilder.PlayerPlaysFrame(dtoPlayerPlaying),
                        MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
                        MessageFrameBuilder.NumberOfDominoPerPlayerFrame(dtoNumberDomino)
                    ])));
                }
                else
                {
                    drawTasks.Add(SafeSendAsync(clientInGame, publicDrawFrame));
                }
            }

            // Spectators ONLY receive the concealed draw frame (no drawn domino face!)
            foreach (IClient spectator in GetSpectatorClients(game))
            {
                drawTasks.Add(SafeSendAsync(spectator, publicDrawFrame));
            }
            await Task.WhenAll(drawTasks);
        }
        else
        {
            Dictionary<long, int> numberOfDomino = await dispatcher.Dispatch(new GameGetNumberOfDominoQuery(game.Id));
            NumberOfDominoPerPlayerDto dtoNumberDomino = DtoBuilder.GetNumberOfDominoPerPlayerDto(numberOfDomino);

            NetworkFrame passFrame = new([
                MessageFrameBuilder.ChangePlayerTurnFrame(DtoBuilder.GetPlayerTurnDto(game, DtoBuilder.GetTimerDto(timerPerTurn))),
                MessageFrameBuilder.NumberOfDominoPerPlayerFrame(dtoNumberDomino)
            ]);

            await BroadcastToClientsAsync(clientsInGame.Concat(GetSpectatorClients(game)), passFrame);
        }
    }

    private async Task SendPlayerPossibleMoves(List<IClient> clientsInGame)
    {
        if (clientsInGame.Count == 0) return;
        Game game = await dispatcher.Dispatch(new GetGameForPlayerQuery(clientsInGame[0]));
        IClient? activeClient = clientsInGame.FirstOrDefault(c => c.User!.Id == game.PlayerPlaying.Id);
        if (activeClient is null) return;
        PossibleMovesDto possibleMovesdto = DtoBuilder.GetPlayerPossibleMovesDto(game);
        await activeClient.SendAsync(new NetworkFrame(MessageFrameBuilder.PossibleMovesFrame(possibleMovesdto)));
    }

    private async Task SendEndGame(int gameId, List<IClient> clientsInGame)
    {
        Game? existingGame = gameManager.GetById(gameId);
        if (existingGame is not null && !existingGame.IsMatchCompletedForEndGame)
        {
            existingGame.PlayerTurnTimer.HasStarted = false;
            existingGame.PlayerTurnTimer.Duration = 0;
            existingGame.BotTurnDelayRemainingSeconds = 0.0;

            EndGameDto roundEndDto = DtoBuilder.GetEndGameDto(true, existingGame);
            NetworkFrame roundEndFrame = new(MessageFrameBuilder.EndGameFrame(roundEndDto));
            await BroadcastToClientsAsync(clientsInGame.Concat(GetSpectatorClients(existingGame)), roundEndFrame);
            return;
        }

        if (existingGame is not null && !existingGame.IsLegacyDrawAdvance && existingGame.IsMatchOver)
        {
            MatchForfeitResult? pairForfeit = existingGame.EvaluateFullPairAbsentAtMatchEnd();
            if (pairForfeit is not null && abandonmentService is not null)
            {
                await abandonmentService.ApplyMatchForfeitOutcomeAsync(existingGame, pairForfeit);
            }
        }

        Game game = await dispatcher.Dispatch(new GameEndingCommand(gameId));
        Chat chat = await dispatcher.Dispatch(new GetChatQuery(game.ChatId));
        List<MessageFrame> endFrames =
        [
            MessageFrameBuilder.EndGameFrame(DtoBuilder.GetEndGameDto(true, game)),
            MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(chat))
        ];
        if (game.LastMatchEloBreakdown is not null)
        {
            endFrames.Add(MessageFrameBuilder.MatchEloBreakdownFrame(game.LastMatchEloBreakdown));
        }

        NetworkFrame networkFrame = new(endFrames);
        foreach (IClient clientInGame in clientsInGame)
        {
            await SafeSendAsync(clientInGame, networkFrame);
        }

        NetworkFrame spectatorEndFrame = new(MessageFrameBuilder.EndGameFrame(DtoBuilder.GetEndGameDto(true, game)));
        foreach (IClient spectator in GetSpectatorClients(game))
        {
            await SafeSendAsync(spectator, spectatorEndFrame);
        }
        await dispatcher.Dispatch(new SaveGameCommand(gameId));
    }
}