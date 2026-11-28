using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Interfaces.Repositories;
using Application.Messages.Commands.User;
using Application.Messages.Queries.Lobby;
using Application.Messages.Queries.User;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

namespace Infrastructure.Services.FrameHandlers;

public class ProfileFrameHandlers(
    IMessageDispatcher dispatcher,
    IUserRepository userRepository,
    ILobbyManager lobbyManager,
    PresenceService presenceService,
    LeaderboardService leaderboardService) : BaseFrameHandlers
{
    public override void RegisterHandlers(IMessageFrameHandler handler)
    {
        handler.RegisterHandler(FrameCommandType.GetInfoProfile, GetInfoProfileCallback);
        handler.RegisterHandler(FrameCommandType.UpdateProfile, UpdateProfileCallback);
        handler.RegisterHandler(FrameCommandType.UpdatePassword, UpdatePasswordCallback);
        handler.RegisterHandler(FrameCommandType.GetOtherUserInfo, GetOtherUserInfoCallback);
        handler.RegisterHandler(FrameCommandType.GetAllHistoryGames, GetAllHistoryGamesCallback);
        handler.RegisterHandler(FrameCommandType.GetHistoryGame, GetHistoryGameCallback);
        handler.RegisterHandler(FrameCommandType.UpdateProfileAvatar, UpdateProfileAvatarCallback);
        handler.RegisterHandler(FrameCommandType.GetLeaderboard, GetLeaderboardCallback);
    }

    private static bool IsGuestClient(IClient client)
        => client.User is not null && (client.User.IsGuest || User.IsGuestId(client.User.Id));

    private async Task GetLeaderboardCallback(MessageFrame frame, IClient client)
    {
        long? userId = client.User is not null && client.User.Id > 0 && !IsGuestClient(client) ? client.User.Id : null;
        LeaderboardDto leaderboard = await leaderboardService.BuildLeaderboardAsync(userId, limit: 100);
        ResponseObjectDto<LeaderboardDto> response = new()
        {
            OkResult = true,
            Object = leaderboard
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task GetInfoProfileCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            ResponseObjectDto<InfoProfileDto> guestResponse = DtoBuilder.GetInfoProfileDto(client.User!);
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(guestResponse, frame.CommandType)));
            return;
        }
        User user = await dispatcher.Dispatch(new GetUserInfoQuery(client));
        ResponseObjectDto<InfoProfileDto> response = DtoBuilder.GetInfoProfileDto(user);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task UpdateProfileCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to save your profile!"),
                frame.CommandType)));
            return;
        }
        UpdateProfileDto dto = frame.GetObjectFromMessage<UpdateProfileDto>();
        await dispatcher.Dispatch(new UpdateUserInfoCommand
        {
            Login = dto.Login,
            Birthdate = dto.Birthdate,
            Nationality = string.IsNullOrWhiteSpace(dto.Nationality) ? null : dto.Nationality,
            Client = client
        });

        User user = await dispatcher.Dispatch(new GetUserInfoQuery(client));
        ResponseObjectDto<InfoProfileDto> response = DtoBuilder.GetInfoProfileDto(user);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, FrameCommandType.GetInfoProfile)));
    }

    private async Task UpdateProfileAvatarCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to customize your avatar!"),
                frame.CommandType)));
            return;
        }
        UpdateProfileAvatarDto dto = frame.GetObjectFromMessage<UpdateProfileAvatarDto>();
        User updated = await userRepository.UpdateAvatar(client.User!.Id, dto.AvatarBase64, dto.AvatarUrl);
        client.User = updated;

        // Sync avatar on any active lobby seat for this player
        Lobby? activeLobby = lobbyManager.GetLobbyForClient(client);
        if (activeLobby is not null)
        {
            LobbyPlayer? seatPlayer = activeLobby.PlayersInLobby.FirstOrDefault(p => !p.IsBot && p.Id == updated.Id);
            if (seatPlayer is not null)
            {
                seatPlayer.AvatarBase64 = updated.AvatarBase64;
                seatPlayer.AvatarUrl = updated.AvatarUrl;
            }
            if (activeLobby.Creator.Id == updated.Id)
            {
                activeLobby.Creator.AvatarBase64 = updated.AvatarBase64;
                activeLobby.Creator.AvatarUrl = updated.AvatarUrl;
            }
        }

        ResponseObjectDto<UserDto> response = new()
        {
            OkResult = true,
            Object = DtoBuilder.GetUserDto(updated)
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));

        if (activeLobby is not null)
        {
            List<IClient> clientsInLobby = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(activeLobby.Id));
            NetworkFrame tableFrame = new(MessageFrameBuilder.TableStateUpdatedFrame(DtoBuilder.GetLobbyDtoObject(activeLobby)));
            foreach (IClient c in clientsInLobby)
            {
                await c.SendAsync(tableFrame);
            }
        }

        await presenceService.BroadcastRosterAsync();
    }

    private async Task UpdatePasswordCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(
                ResponseDto.Error(ErrorTypes.GuestActionNotAllowed, "Guest Mode is incognito — Create an account to manage account settings!"),
                frame.CommandType)));
            return;
        }
        PasswordChangeDto dto = frame.GetObjectFromMessage<PasswordChangeDto>();
        await dispatcher.Dispatch(new UpdateUserPasswordCommand
        {
            ActualPassword = dto.ActualPassword,
            NewPassword = dto.NewPassword,
            Client = client
        });
        await SendOkToClient(client, frame.CommandType);
    }

    private async Task GetOtherUserInfoCallback(MessageFrame frame, IClient client)
    {
        GetOtherUserInfoDto dto = frame.GetObjectFromMessage<GetOtherUserInfoDto>();
        User user = await dispatcher.Dispatch(new GetUserInfoByLoginQuery(dto.Login));
        ResponseObjectDto<OtherUserInfoDto> response = DtoBuilder.GetOtherUserInfoDto(user);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task GetAllHistoryGamesCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            ResponseObjectDto<AllHistoryGamesDto> emptyHistory = DtoBuilder.GetAllHistoryGamesDto([]);
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(emptyHistory, frame.CommandType)));
            return;
        }
        List<HistoryGame> historyGames = await dispatcher.Dispatch(new GetAllHistoryGamesQuery(client));
        ResponseObjectDto<AllHistoryGamesDto> response = DtoBuilder.GetAllHistoryGamesDto(historyGames);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task GetHistoryGameCallback(MessageFrame frame, IClient client)
    {
        GetHistoryGameDto dto = frame.GetObjectFromMessage<GetHistoryGameDto>();
        HistoryGame historyGame = await dispatcher.Dispatch(new GetHistoryGameQuery(dto.Id));
        ResponseObjectDto<HistoryGameDto> response = DtoBuilder.GetHistoryGameDto(historyGame);
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }
}
