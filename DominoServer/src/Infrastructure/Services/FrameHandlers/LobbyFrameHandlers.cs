using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Commands.Lobby;
using Application.Messages.Queries.Chat;
using Application.Messages.Queries.Lobby;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Infrastructure.Services.ServerUpdate;

namespace Infrastructure.Services.FrameHandlers;

public class LobbyFrameHandlers(
    IMessageDispatcher dispatcher,
    ILobbyManager lobbyManager,
    IClientManager clientManager,
    ISeedGenerator seedGenerator,
    PresenceService presenceService,
    TeamService teamService,
    IGameManager? gameManager = null,
    GameServerUpdater? gameServerUpdater = null) : BaseFrameHandlers
{
    public override void RegisterHandlers(IMessageFrameHandler handler)
    {
        handler.RegisterHandler(FrameCommandType.CreationLobby, CreateLobbyCallback);
        handler.RegisterHandler(FrameCommandType.JoinLobby, JoinLobbyCallback);
        handler.RegisterHandler(FrameCommandType.LeaveLobby, LeaveLobbyCallback);
        handler.RegisterHandler(FrameCommandType.GetAllLobbies, GetAllLobbiesCallback);
        handler.RegisterHandler(FrameCommandType.GetLobbiesWithName, GetLobbiesWithNameCallback);
        handler.RegisterHandler(FrameCommandType.ReadyLobbyStateChanged, ReadyLobbyStateChangeCallback);
        handler.RegisterHandler(FrameCommandType.JoinRanked, JoinRankedCallback);
        handler.RegisterHandler(FrameCommandType.JoinLobbyWithCode, JoinLobbyWithCodeCallback);
        handler.RegisterHandler(FrameCommandType.SwitchTableSeat, SwitchTableSeatCallback);
        handler.RegisterHandler(FrameCommandType.AddTableBot, AddTableBotCallback);
        handler.RegisterHandler(FrameCommandType.RemoveTableBot, RemoveTableBotCallback);
        handler.RegisterHandler(FrameCommandType.StartTableMatch, StartTableMatchCallback);
        handler.RegisterHandler(FrameCommandType.SendTableInvite, SendTableInviteCallback);
        handler.RegisterHandler(FrameCommandType.UpdateLobbySettings, UpdateLobbySettingsCallback);
    }

    private async Task CreateLobbyCallback(MessageFrame frame, IClient client)
    {
        CreateLobbyDto dto = frame.GetObjectFromMessage<CreateLobbyDto>();
        Lobby lobby = await dispatcher.Dispatch(new CreateLobbyCommand
        {
            Creator = client,
            LobbyPublic = dto.Public,
            MaxNumberOfPlayer = dto.MaxNumberOfPlayer,
            Name = dto.Name,
            TableStyle = dto.TableStyle,
            MatchFormat = dto.MatchFormat,
            OneOnePlayoff = dto.OneOnePlayoff,
            TurnTimerSeconds = dto.TurnTimerSeconds,
            AutoSkipSeconds = dto.AutoSkipSeconds,
            BotSpeedMode = dto.BotSpeedMode.HasValue ? DominoCommon.com.domino.common.Scripts.Enums.MatchTimingConfig.DefaultOnlineBotSpeedMode : null,
            RoatanTableStyle = dto.RoatanTableStyle
        });
        ResponseObjectDto<LobbyDto> response = DtoBuilder.GetLobbyDto(lobby);
        Chat chat = await dispatcher.Dispatch(new GetChatQuery(lobby.ChatId));
        await client.SendAsync(new NetworkFrame([
            MessageFrameBuilder.ResponseFrame(response, frame.CommandType),
            MessageFrameBuilder.JoinChatFrame(DtoBuilder.GetChatDto(chat))
        ]));
        await presenceService.BroadcastRosterAsync(excludeClientId: client.Id);
    }

    private static bool IsGuestClient(IClient client)
        => client.User is not null && (client.User.IsGuest || User.IsGuestId(client.User.Id));

    private async Task JoinLobbyCallback(MessageFrame frame, IClient client)
    {
        JoinLobbyDto dto = frame.GetObjectFromMessage<JoinLobbyDto>();
        Lobby? target = lobbyManager.GetLobbyById(dto.LobbyIdToJoin);
        if (target is not null && IsGuestClient(client))
        {
            if (target.Ranked)
            {
                await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                    ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to join Ranked matches!"),
                    frame.CommandType)));
                return;
            }
            if (target.IsTeamChallenge)
            {
                await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                    ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to join Teams and Team Challenges!"),
                    frame.CommandType)));
                return;
            }
        }
        Lobby lobby;
        if (target is not null && target.IsTeamChallenge)
        {
            long? userTeamId = await teamService.GetUserTeamIdAsync(client.User!.Id);
            lobbyManager.AddPlayerToTeamChallengeLobby(client, target.Id, userTeamId);
            await teamService.MarkTeamCheckedInAsync(target.TeamChallengeId, userTeamId);
            lobby = target;
        }
        else
        {
            lobby = await dispatcher.Dispatch(new JoinLobbyCommand(client, dto.LobbyIdToJoin));
        }
        await SendLobbyToClientAndInformOtherClientsInLobby(client, lobby);
        await presenceService.BroadcastRosterAsync(excludeClientId: client.Id);
    }

    private async Task JoinLobbyWithCodeCallback(MessageFrame frame, IClient client)
    {
        LobbyCodeDto dto = frame.GetObjectFromMessage<LobbyCodeDto>();
        Lobby? target = lobbyManager.GetLobbyByCode(dto.Code);
        if (target is not null && IsGuestClient(client))
        {
            if (target.Ranked)
            {
                await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                    ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to join Ranked matches!"),
                    frame.CommandType)));
                return;
            }
            if (target.IsTeamChallenge)
            {
                await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                    ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to join Teams and Team Challenges!"),
                    frame.CommandType)));
                return;
            }
        }
        Lobby lobby;
        if (target is not null && target.IsTeamChallenge)
        {
            long? userTeamId = await teamService.GetUserTeamIdAsync(client.User!.Id);
            lobbyManager.AddPlayerToTeamChallengeLobby(client, target.Id, userTeamId);
            await teamService.MarkTeamCheckedInAsync(target.TeamChallengeId, userTeamId);
            lobby = target;
        }
        else
        {
            lobby = await dispatcher.Dispatch(new JoinLobbyWithCodeCommand(client, dto.Code));
        }
        await SendLobbyToClientAndInformOtherClientsInLobby(client, lobby);
        await presenceService.BroadcastRosterAsync(excludeClientId: client.Id);
    }

    private async Task LeaveLobbyCallback(MessageFrame frame, IClient client)
    {
        (Lobby? lobby, Chat? item2) = await dispatcher.Dispatch(new LeaveLobbyCommand(client));
        NetworkFrame networkFrame = new([
            MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType),
            MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(item2))
        ]);
        await client.SendAsync(networkFrame);
        await presenceService.BroadcastRosterAsync(excludeClientId: client.Id);

        if (lobby is null) return; // The lobby has been deleted

        PlayerDto playerLeftDto = DtoBuilder.GetPlayerDto(client.User!);
        PlayerDto newPlayerCreator = DtoBuilder.GetPlayerDto(lobby.Creator);
        TimerDto timerDto = DtoBuilder.GetTimerDto(lobby.Timer);
        LobbyDto updatedTable = DtoBuilder.GetLobbyDtoObject(lobby);
        List<IClient> clients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
        NetworkFrame networkFrameToSend = new([
            MessageFrameBuilder.PlayerLeftLobbyFrame(playerLeftDto),
            MessageFrameBuilder.LobbyCreatorChangedFrame(newPlayerCreator),
            MessageFrameBuilder.LobbyTimerUpdatedFrame(timerDto),
            MessageFrameBuilder.TableStateUpdatedFrame(updatedTable)
        ]);

        foreach (IClient clientInLobby in clients)
        {
            if (clientInLobby.Id == client.Id) continue; // We do not send to the user who left the lobby
            await clientInLobby.SendAsync(networkFrameToSend);
        }
    }

    private async Task GetAllLobbiesCallback(MessageFrame frame, IClient client)
    {
        List<Lobby> lobbies = await dispatcher.Dispatch(new GetAllLobbiesQuery());
        List<Domain.Game.Game>? activeGames = gameManager?.GetAllActiveGames();
        ResponseObjectDto<LobbiesInfoDto> response = DtoBuilder.GetLobbiesInfoDto(lobbies, activeGames, client.User?.Id);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task GetLobbiesWithNameCallback(MessageFrame frame, IClient client)
    {
        LobbyNameDto dto = frame.GetObjectFromMessage<LobbyNameDto>();
        List<Lobby> lobbies = await dispatcher.Dispatch(new GetLobbiesWithNameQuery(dto.Name));
        List<Domain.Game.Game>? activeGames = gameManager?.GetAllActiveGames()
            .Where(g => (g.MatchTitle ?? string.Empty).Contains(dto.Name ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            .ToList();
        ResponseObjectDto<LobbiesInfoDto> response = DtoBuilder.GetLobbiesInfoDto(lobbies, activeGames, client.User?.Id);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task ReadyLobbyStateChangeCallback(MessageFrame frame, IClient client)
    {
        Lobby lobby = await dispatcher.Dispatch(new ReadyStateChangeCommand(client));
        PlayerReadyDto playerReadyDto = DtoBuilder.GetPlayerReadyDto(client.User!, lobby);
        TimerDto timerDto = DtoBuilder.GetTimerDto(lobby.Timer);
        LobbyDto updatedTable = DtoBuilder.GetLobbyDtoObject(lobby);
        List<IClient> clients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));

        await client.SendAsync(new NetworkFrame([
            MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType),
            MessageFrameBuilder.PlayerReadyChangedFrame(playerReadyDto),
            MessageFrameBuilder.LobbyTimerUpdatedFrame(timerDto),
            MessageFrameBuilder.TableStateUpdatedFrame(updatedTable)
        ]));

        NetworkFrame readyBroadcast = new([
            MessageFrameBuilder.PlayerReadyChangedFrame(playerReadyDto),
            MessageFrameBuilder.LobbyTimerUpdatedFrame(timerDto),
            MessageFrameBuilder.TableStateUpdatedFrame(updatedTable)
        ]);
        await Task.WhenAll(clients.Where(c => c.Id != client.Id).Select(c => SafeSendLobbyAsync(c, readyBroadcast)));

        // If a human just clicked Ready and at least 2 humans are seated while other human(s) are still unready,
        // send a targeted ready prompt to the unready human(s).
        if (playerReadyDto.IsReady && lobby.GetHumanPlayers().Count >= 2 && lobby.GetUnreadyHumanPlayers().Count > 0)
        {
            await SendReadyPromptToUnreadyHumansAsync(lobby, clients, client.User!.Id, client.User.Login);
        }
    }

    private async Task JoinRankedCallback(MessageFrame frame, IClient client)
    {
        Lobby lobby = await dispatcher.Dispatch(new JoinRankedCommand(client));

        if (lobby.Creator.Id == client.User!.Id)
        {
            ResponseObjectDto<LobbyDto> response = DtoBuilder.GetLobbyDto(lobby);
            Chat chat = await dispatcher.Dispatch(new GetChatQuery(lobby.ChatId));
            await client.SendAsync(new NetworkFrame([
                MessageFrameBuilder.ResponseFrame(response, FrameCommandType.CreationLobby),
                MessageFrameBuilder.JoinChatFrame(DtoBuilder.GetChatDto(chat))
            ]));
        }
        else
        {
            await SendLobbyToClientAndInformOtherClientsInLobby(client, lobby);
        }
        await presenceService.BroadcastRosterAsync(excludeClientId: client.Id);
    }

    private async Task SwitchTableSeatCallback(MessageFrame frame, IClient client)
    {
        Lobby? lobby = lobbyManager.GetLobbyForClient(client);
        if (lobby is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.PlayerNotInALobby, "You are not currently seated at a table."),
                frame.CommandType)));
            return;
        }

        SwitchTableSeatDto dto = frame.GetObjectFromMessage<SwitchTableSeatDto>();
        if (!lobbyManager.SwitchSeat(client, lobby.Id, dto.TargetSeatIndex))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "That seat is already taken."),
                frame.CommandType)));
            return;
        }

        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(DtoBuilder.GetLobbyDto(lobby), frame.CommandType)));
        await BroadcastTableStateAsync(lobby, excludeClientId: client.Id);

        if (lobby.IsFull() && lobby.GetHumanPlayers().Count >= 2 && lobby.GetUnreadyHumanPlayers().Count > 0)
        {
            List<IClient> clientsInLobby = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
            await SendReadyPromptToUnreadyHumansAsync(lobby, clientsInLobby, client.User!.Id, client.User.Login);
        }
    }

    private async Task AddTableBotCallback(MessageFrame frame, IClient client)
    {
        Lobby? lobby = lobbyManager.GetLobbyForClient(client);
        if (lobby is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.PlayerNotInALobby, "You are not currently seated at a table."),
                frame.CommandType)));
            return;
        }

        if (!lobby.IsHost(client.User!.Id))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "Only the table host can add bots."),
                frame.CommandType)));
            return;
        }

        if (lobby.IsTeamChallenge && lobby.RequireFullHumanSquad)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "Bots are disabled for this competitive Team Challenge."),
                frame.CommandType)));
            return;
        }

        if (lobby.IsFull())
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.LobbyFull, $"This table is full ({lobby.PlayersInLobby.Count}/{lobby.MaxNumberOfPlayer} players)."),
                frame.CommandType)));
            return;
        }

        AddTableBotDto dto = frame.GetObjectFromMessage<AddTableBotDto>();
        // Online bots are always locked to the competitive partner-aware AI (ignore client difficulty overrides)
        LobbyPlayer? added = lobbyManager.AddBotToLobby(client, lobby.Id, dto.SeatIndex, "Expert");
        if (added is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "Could not add a bot to that seat."),
                frame.CommandType)));
            return;
        }

        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(DtoBuilder.GetLobbyDto(lobby), frame.CommandType)));
        await BroadcastTableStateAsync(lobby, excludeClientId: client.Id);

        if (lobby.IsFull() && lobby.GetHumanPlayers().Count >= 2 && lobby.GetUnreadyHumanPlayers().Count > 0)
        {
            List<IClient> clientsInLobby = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
            await SendReadyPromptToUnreadyHumansAsync(lobby, clientsInLobby, client.User!.Id, client.User.Login);
        }
    }

    private async Task RemoveTableBotCallback(MessageFrame frame, IClient client)
    {
        Lobby? lobby = lobbyManager.GetLobbyForClient(client);
        if (lobby is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.PlayerNotInALobby, "You are not currently seated at a table."),
                frame.CommandType)));
            return;
        }

        if (!lobby.IsHost(client.User!.Id))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "Only the table host can remove bots."),
                frame.CommandType)));
            return;
        }

        RemoveTableBotDto dto = frame.GetObjectFromMessage<RemoveTableBotDto>();
        if (!lobbyManager.RemoveBotFromLobby(client, lobby.Id, dto.SeatIndex))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "No bot found in that seat."),
                frame.CommandType)));
            return;
        }

        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(DtoBuilder.GetLobbyDto(lobby), frame.CommandType)));
        await BroadcastTableStateAsync(lobby, excludeClientId: client.Id);

        if (lobby.IsFull() && lobby.GetHumanPlayers().Count >= 2 && lobby.GetUnreadyHumanPlayers().Count > 0)
        {
            List<IClient> clientsInLobby = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
            await SendReadyPromptToUnreadyHumansAsync(lobby, clientsInLobby, client.User!.Id, client.User.Login);
        }
    }

    private async Task StartTableMatchCallback(MessageFrame frame, IClient client)
    {
        Lobby? lobby = lobbyManager.GetLobbyForClient(client);
        if (lobby is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.PlayerNotInALobby, "You are not currently seated at a table."),
                frame.CommandType)));
            return;
        }

        if (!lobby.IsHost(client.User!.Id))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "Only the table host can start the match."),
                frame.CommandType)));
            return;
        }

        int humanCount = lobby.GetHumanPlayers().Count;
        if (humanCount < 2)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, $"Need at least 2 real players to start online ({humanCount}/2 humans seated). Use Offline Mode to play solo against bots."),
                frame.CommandType)));
            return;
        }

        if (lobby.PlayersInLobby.Count < lobby.MaxNumberOfPlayer)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, $"Fill all {lobby.MaxNumberOfPlayer} seats (or add bots) before starting the match."),
                frame.CommandType)));
            return;
        }

        // Enforce mandatory Ready gate: EVERY seated real human player must have IsReady == true
        List<LobbyPlayer> unreadyHumans = lobby.GetUnreadyHumanPlayers();
        if (unreadyHumans.Count > 0)
        {
            lobby.Timer.HasStarted = false;
            lobby.Timer.Duration = ITimerManager.LobbyTimerCanceled;

            List<string> unreadyNames = unreadyHumans.Select(p => p.Login).ToList();
            string waitMsg = $"Hit Ready to Start! Waiting on: {string.Join(", ", unreadyNames)}";

            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, waitMsg),
                frame.CommandType)));

            List<IClient> seatedClients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
            NetworkFrame stateUpdateFrame = new([
                MessageFrameBuilder.LobbyTimerUpdatedFrame(DtoBuilder.GetTimerDto(lobby.Timer)),
                MessageFrameBuilder.TableStateUpdatedFrame(DtoBuilder.GetLobbyDtoObject(lobby))
            ]);
            foreach (IClient seatedClient in seatedClients)
            {
                await seatedClient.SendAsync(stateUpdateFrame);
            }

            await SendReadyPromptToUnreadyHumansAsync(lobby, seatedClients, client.User!.Id, client.User.Login);
            return;
        }

        List<IClient> clients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
        Chat chat = await dispatcher.Dispatch(new GetChatQuery(lobby.ChatId));

        // Create the live Game BEFORE notifying clients so their immediate ReadyInGame / SyncMatchState never races!
        await dispatcher.Dispatch(new CreateGameCommand(lobby.Id, seedGenerator.GetNewSeed()));
        await dispatcher.Dispatch(new DeleteLobbyCommand(lobby.Id));

        Game? createdGame = gameManager?.GetForClient(client)
            ?? gameManager?.GetAllActiveGames().FirstOrDefault(g => g.LobbyId == lobby.Id);

        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType)));

        NetworkFrame launchFrame = new([
            MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(chat)),
            MessageFrameBuilder.LobbyTimerExpiredFrame()
        ]);
        await Task.WhenAll(clients.Select(c => SafeSendLobbyAsync(c, launchFrame)));

        // Immediately deal opening hands & push full GameStateSnapshot so clients never hang on "Waiting for server to deal dominoes..."
        if (createdGame is not null && !createdGame.IsLegacyDrawAdvance && gameServerUpdater is not null)
        {
            foreach (GamePlayer seated in createdGame.Players)
            {
                seated.IsReady = true;
                createdGame.RemoveSpectator(seated.Id);
            }
            await gameServerUpdater.StartAndDealGameAsync(createdGame.Id, skipOpeningDelay: true);
        }

        await presenceService.BroadcastRosterAsync();
    }

    private static async Task SafeSendLobbyAsync(IClient client, NetworkFrame frame)
    {
        try
        {
            await client.SendAsync(frame);
        }
        catch
        {
        }
    }

    private async Task UpdateLobbySettingsCallback(MessageFrame frame, IClient client)
    {
        LobbySettingsUpdateDto dto = string.IsNullOrWhiteSpace(frame.Message)
            ? new LobbySettingsUpdateDto()
            : frame.GetObjectFromMessage<LobbySettingsUpdateDto>();

        Game? activeGame = gameManager?.GetForClient(client);
        if (activeGame is null && dto.LobbyId > 0 && client.User is not null)
        {
            Game? byId = gameManager?.GetById(dto.LobbyId);
            if (byId is not null && !byId.IsMatchOver && byId.Players.Any(p => p.Id == client.User.Id))
            {
                activeGame = byId;
            }
        }

        if (activeGame is not null && !activeGame.IsMatchOver)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, "Table Style is locked once the match has started."),
                frame.CommandType)));
            return;
        }

        Lobby? lobby = lobbyManager.GetLobbyForClient(client);
        if (lobby is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.PlayerNotInALobby, "Table Style can only be changed during pre-match table setup."),
                frame.CommandType)));
            return;
        }

        if (!lobbyManager.TryUpdateRoatanTableStyle(client, lobby.Id, dto.TableStyle, out string error))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.Unknown, error),
                frame.CommandType)));
            return;
        }

        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(DtoBuilder.GetLobbyDto(lobby), frame.CommandType)));
        await BroadcastTableStateAsync(lobby, excludeClientId: client.Id);
    }

    private async Task SendTableInviteCallback(MessageFrame frame, IClient client)
    {
        Lobby? lobby = lobbyManager.GetLobbyForClient(client);
        if (lobby is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.PlayerNotInALobby, "Join or create a table before inviting players."),
                frame.CommandType)));
            return;
        }

        if (lobby.IsFull())
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.LobbyFull, $"This table is full ({lobby.PlayersInLobby.Count}/{lobby.MaxNumberOfPlayer} players)."),
                frame.CommandType)));
            return;
        }

        TableInviteDto req = frame.GetObjectFromMessage<TableInviteDto>();
        IClient? targetClient = clientManager.GetAllLoggedInClients().FirstOrDefault(c =>
            c.User is not null &&
            ((req.TargetUserId > 0 && c.User.Id == req.TargetUserId) ||
             (!string.IsNullOrWhiteSpace(req.TargetUsername) && c.User.Login.Equals(req.TargetUsername, StringComparison.OrdinalIgnoreCase))));

        if (targetClient is null || targetClient.User is null)
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.UserNotFound, "That player is currently offline."),
                frame.CommandType)));
            return;
        }

        TableInviteDto invitePayload = new()
        {
            TargetUserId = targetClient.User.Id,
            TargetUsername = targetClient.User.Login,
            FromUserId = client.User!.Id,
            FromUsername = client.User.Login,
            TableId = lobby.Id,
            TableName = lobby.Name,
            TableCode = lobby.Code
        };

        await targetClient.SendAsync(new NetworkFrame(MessageFrameBuilder.TableInviteReceivedFrame(invitePayload)));
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType)));
    }

    private async Task BroadcastTableStateAsync(Lobby lobby, int? excludeClientId = null)
    {
        LobbyDto tableDto = DtoBuilder.GetLobbyDtoObject(lobby);
        NetworkFrame stateFrame = new(MessageFrameBuilder.TableStateUpdatedFrame(tableDto));
        List<IClient> clients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
        await Task.WhenAll(clients
            .Where(c => !excludeClientId.HasValue || c.Id != excludeClientId.Value)
            .Select(c => SafeSendLobbyAsync(c, stateFrame)));
    }

    private async Task SendReadyPromptToUnreadyHumansAsync(Lobby lobby, List<IClient> clientsInLobby, long requestedById, string requestedByName)
    {
        List<LobbyPlayer> unreadyHumans = lobby.GetUnreadyHumanPlayers();
        if (unreadyHumans.Count == 0) return;

        List<long> unreadyIds = unreadyHumans.Select(p => p.Id).ToList();
        List<string> unreadyNames = unreadyHumans.Select(p => p.Login).ToList();
        LobbyReadyPromptDto prompt = new()
        {
            LobbyId = lobby.Id,
            UnreadyPlayerIds = unreadyIds,
            UnreadyPlayerNames = unreadyNames,
            RequestedByPlayerId = requestedById,
            RequestedByName = requestedByName,
            Message = $"Hit Ready to Start! Waiting on: {string.Join(", ", unreadyNames)}"
        };

        NetworkFrame promptFrame = new(MessageFrameBuilder.LobbyReadyPromptFrame(prompt));
        HashSet<long> targetIds = unreadyIds.ToHashSet();
        foreach (IClient seatedClient in clientsInLobby)
        {
            if (seatedClient.User is not null && targetIds.Contains(seatedClient.User.Id))
            {
                await seatedClient.SendAsync(promptFrame);
            }
        }
    }

    private async Task SendLobbyToClientAndInformOtherClientsInLobby(IClient client, Lobby lobby)
    {
        PlayerDto playerDto = DtoBuilder.GetPlayerDto(client.User!);
        ResponseObjectDto<LobbyDto> response = DtoBuilder.GetLobbyDto(lobby);
        LobbyDto updatedTable = response.Object;
        Chat chat = await dispatcher.Dispatch(new GetChatQuery(lobby.ChatId));
        List<MessageFrame> messageFramesToClientWhoJoined = [
            MessageFrameBuilder.ResponseFrame(response, FrameCommandType.JoinLobby),
            MessageFrameBuilder.JoinChatFrame(DtoBuilder.GetChatDto(chat))
        ];
        List<MessageFrame> messageFramesToAllClientsExceptTheClientWhoJoined = [
            MessageFrameBuilder.PlayerJoinedLobbyFrame(playerDto),
            MessageFrameBuilder.TableStateUpdatedFrame(updatedTable)
        ];

        MessageFrame frameTimerUpdated = MessageFrameBuilder.LobbyTimerUpdatedFrame(DtoBuilder.GetTimerDto(lobby.Timer));
        if (lobby.Timer.HasStarted || lobby.Timer.Duration == ITimerManager.LobbyTimerCanceled)
        {
            messageFramesToClientWhoJoined.Add(frameTimerUpdated);
            messageFramesToAllClientsExceptTheClientWhoJoined.Add(frameTimerUpdated);
        }

        foreach (LobbyPlayer player in lobby.PlayersInLobby.Where(p => p.IsReady))
        {
            messageFramesToClientWhoJoined.Add(MessageFrameBuilder.PlayerReadyChangedFrame(DtoBuilder.GetPlayerReadyDto(player, lobby)));
        }

        await client.SendAsync(new NetworkFrame(messageFramesToClientWhoJoined));

        List<IClient> clients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobby.Id));
        foreach (IClient clientInLobby in clients)
        {
            if (clientInLobby.Id == client.Id) continue; // We do not send to the user who joined the lobby
            await clientInLobby.SendAsync(new NetworkFrame(messageFramesToAllClientsExceptTheClientWhoJoined));
        }

        if (lobby.GetHumanPlayers().Count >= 2 &&
            lobby.GetUnreadyHumanPlayers().Count > 0 &&
            (lobby.IsFull() || lobby.GetHumanPlayers().Any(p => p.IsReady)))
        {
            await SendReadyPromptToUnreadyHumansAsync(lobby, clients, lobby.Creator.Id, lobby.Creator.Login);
        }
    }
}
