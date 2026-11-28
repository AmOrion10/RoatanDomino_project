using Application.Interfaces;

using Domain;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Teams;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

namespace Infrastructure.Services.FrameHandlers;

public class TeamFrameHandlers(TeamService teamService) : BaseFrameHandlers
{
    public override void RegisterHandlers(IMessageFrameHandler handler)
    {
        handler.RegisterHandler(FrameCommandType.GetTeams, GetTeamsCallback);
        handler.RegisterHandler(FrameCommandType.GetMyTeam, GetMyTeamCallback);
        handler.RegisterHandler(FrameCommandType.CreateTeam, CreateTeamCallback);
        handler.RegisterHandler(FrameCommandType.UpdateTeamSettings, UpdateTeamSettingsCallback);
        handler.RegisterHandler(FrameCommandType.JoinOrRequestTeam, JoinOrRequestTeamCallback);
        handler.RegisterHandler(FrameCommandType.RespondTeamJoinRequest, RespondTeamJoinRequestCallback);
        handler.RegisterHandler(FrameCommandType.InviteToTeam, InviteToTeamCallback);
        handler.RegisterHandler(FrameCommandType.RespondTeamInvite, RespondTeamInviteCallback);
        handler.RegisterHandler(FrameCommandType.PromoteOrDemoteMember, PromoteOrDemoteMemberCallback);
        handler.RegisterHandler(FrameCommandType.KickTeamMember, KickTeamMemberCallback);
        handler.RegisterHandler(FrameCommandType.LeaveTeam, LeaveTeamCallback);
        handler.RegisterHandler(FrameCommandType.GetTeamLeaderboard, GetTeamLeaderboardCallback);
        handler.RegisterHandler(FrameCommandType.SendTeamChallenge, SendTeamChallengeCallback);
        handler.RegisterHandler(FrameCommandType.RespondTeamChallenge, RespondTeamChallengeCallback);
        handler.RegisterHandler(FrameCommandType.GetOpenTeamChallenges, GetOpenTeamChallengesCallback);
        handler.RegisterHandler(FrameCommandType.PostOpenTeamChallenge, PostOpenTeamChallengeCallback);
        handler.RegisterHandler(FrameCommandType.CancelOpenTeamChallenge, CancelOpenTeamChallengeCallback);
        handler.RegisterHandler(FrameCommandType.RequestAcceptTeamChallenge, RequestAcceptTeamChallengeCallback);
        handler.RegisterHandler(FrameCommandType.AcceptOpenTeamChallenge, AcceptOpenTeamChallengeCallback);
    }

    private const string GuestTeamsBlockedMessage = "Guest Mode is incognito — Create an account to save stats, earn Elo, and join Teams!";

    private static bool IsGuestClient(IClient client)
        => client.User is not null && (client.User.IsGuest || User.IsGuestId(client.User.Id));

    private static Task SendGuestTeamBlockedAsync<T>(IClient client, FrameCommandType commandType, string? message = null)
    {
        ResponseObjectDto<T> errorResponse = new()
        {
            OkResult = false,
            ErrorType = ErrorTypes.GuestActionNotAllowed,
            ErrorMessage = message ?? GuestTeamsBlockedMessage
        };
        return client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(errorResponse, commandType)));
    }

    private async Task GetOpenTeamChallengesCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            ResponseObjectDto<OpenTeamChallengesDto> emptyResponse = new()
            {
                OkResult = true,
                Object = new OpenTeamChallengesDto()
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(emptyResponse, frame.CommandType)));
            return;
        }
        OpenTeamChallengesDto dto = await teamService.GetOpenTeamChallengesAsync(client.User!.Id);
        ResponseObjectDto<OpenTeamChallengesDto> response = new()
        {
            OkResult = true,
            Object = dto
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task PostOpenTeamChallengeCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<TeamChallengeDto>(client, frame.CommandType);
            return;
        }
        PostOpenTeamChallengeDto dto = frame.GetObjectFromMessage<PostOpenTeamChallengeDto>();
        TeamActionResult<TeamChallengeDto> result = await teamService.PostOpenTeamChallengeAsync(client, dto);
        await SendGenericTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task CancelOpenTeamChallengeCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<TeamChallengeDto>(client, frame.CommandType);
            return;
        }
        CancelOpenTeamChallengeDto dto = frame.GetObjectFromMessage<CancelOpenTeamChallengeDto>();
        TeamActionResult<TeamChallengeDto> result = await teamService.CancelOpenTeamChallengeAsync(client.User!.Id, dto.ChallengeId);
        await SendGenericTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task RequestAcceptTeamChallengeCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<TeamChallengeDto>(client, frame.CommandType);
            return;
        }
        RequestAcceptTeamChallengeDto dto = frame.GetObjectFromMessage<RequestAcceptTeamChallengeDto>();
        TeamActionResult<TeamChallengeDto> result = await teamService.RequestAcceptTeamChallengeAsync(client.User!.Id, dto.ChallengeId);
        await SendGenericTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task AcceptOpenTeamChallengeCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<TeamChallengeActionResponseDto>(client, frame.CommandType);
            return;
        }
        AcceptOpenTeamChallengeDto dto = frame.GetObjectFromMessage<AcceptOpenTeamChallengeDto>();
        TeamActionResult<TeamChallengeActionResponseDto> result = await teamService.AcceptOpenTeamChallengeAsync(client, dto.ChallengeId);
        await SendGenericTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task GetTeamLeaderboardCallback(MessageFrame frame, IClient client)
    {
        long? userId = client.User is not null && client.User.Id > 0 && !IsGuestClient(client) ? client.User.Id : null;
        TeamLeaderboardDto leaderboard = await teamService.GetTeamLeaderboardAsync(userId, limit: 100);
        ResponseObjectDto<TeamLeaderboardDto> response = new()
        {
            OkResult = true,
            Object = leaderboard
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task SendTeamChallengeCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<TeamChallengeActionResponseDto>(client, frame.CommandType);
            return;
        }
        SendTeamChallengeDto dto = frame.GetObjectFromMessage<SendTeamChallengeDto>();
        TeamActionResult<TeamChallengeActionResponseDto> result = await teamService.SendTeamChallengeAsync(client, dto);
        await SendGenericTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task RespondTeamChallengeCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<TeamChallengeActionResponseDto>(client, frame.CommandType);
            return;
        }
        RespondTeamChallengeDto dto = frame.GetObjectFromMessage<RespondTeamChallengeDto>();
        TeamActionResult<TeamChallengeActionResponseDto> result = await teamService.RespondTeamChallengeAsync(client, dto);
        await SendGenericTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task GetTeamsCallback(MessageFrame frame, IClient client)
    {
        GetTeamsRequestDto? req = string.IsNullOrWhiteSpace(frame.Message)
            ? null
            : frame.GetObjectFromMessage<GetTeamsRequestDto>();

        TeamsListDto result = await teamService.GetTeamsAsync(client.User!.Id, req?.SearchQuery);
        ResponseObjectDto<TeamsListDto> response = new()
        {
            OkResult = true,
            Object = result
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task GetMyTeamCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            ResponseObjectDto<MyTeamDetailsDto> emptyResponse = new()
            {
                OkResult = true,
                Object = new MyTeamDetailsDto
                {
                    TeamInfo = null,
                    MyRole = null,
                    Members = [],
                    PendingRequests = [],
                    PendingInvites = []
                }
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(emptyResponse, frame.CommandType)));
            return;
        }

        MyTeamDetailsDto details = await teamService.GetMyTeamAsync(client.User!.Id);
        ResponseObjectDto<MyTeamDetailsDto> response = new()
        {
            OkResult = true,
            Object = details
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task CreateTeamCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        CreateTeamDto dto = frame.GetObjectFromMessage<CreateTeamDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.CreateTeamAsync(client.User!.Id, dto);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task UpdateTeamSettingsCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        UpdateTeamSettingsDto dto = frame.GetObjectFromMessage<UpdateTeamSettingsDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.UpdateTeamSettingsAsync(client.User!.Id, dto);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task JoinOrRequestTeamCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        JoinOrRequestTeamDto dto = frame.GetObjectFromMessage<JoinOrRequestTeamDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.JoinOrRequestTeamAsync(client.User!.Id, dto.TeamId);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task RespondTeamJoinRequestCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        RespondTeamJoinRequestDto dto = frame.GetObjectFromMessage<RespondTeamJoinRequestDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.RespondTeamJoinRequestAsync(client.User!.Id, dto.RequestId, dto.Approve);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task InviteToTeamCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        InviteToTeamDto dto = frame.GetObjectFromMessage<InviteToTeamDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.InviteToTeamAsync(client.User!.Id, dto);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task RespondTeamInviteCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        RespondTeamInviteDto dto = frame.GetObjectFromMessage<RespondTeamInviteDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.RespondTeamInviteAsync(client.User!.Id, dto.InviteId, dto.Accept);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task PromoteOrDemoteMemberCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        PromoteOrDemoteMemberDto dto = frame.GetObjectFromMessage<PromoteOrDemoteMemberDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.PromoteOrDemoteMemberAsync(client.User!.Id, dto.TargetUserId, dto.NewRole);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task KickTeamMemberCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        KickTeamMemberDto dto = frame.GetObjectFromMessage<KickTeamMemberDto>();
        TeamActionResult<MyTeamDetailsDto> result = await teamService.KickTeamMemberAsync(client.User!.Id, dto.TargetUserId);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private async Task LeaveTeamCallback(MessageFrame frame, IClient client)
    {
        if (IsGuestClient(client))
        {
            await SendGuestTeamBlockedAsync<MyTeamDetailsDto>(client, frame.CommandType);
            return;
        }
        TeamActionResult<MyTeamDetailsDto> result = await teamService.LeaveTeamAsync(client.User!.Id);
        await SendTeamResultAsync(client, frame.CommandType, result);
    }

    private static async Task SendTeamResultAsync(
        IClient client,
        FrameCommandType commandType,
        TeamActionResult<MyTeamDetailsDto> result)
    {
        await SendGenericTeamResultAsync(client, commandType, result);
    }

    private static async Task SendGenericTeamResultAsync<T>(
        IClient client,
        FrameCommandType commandType,
        TeamActionResult<T> result)
    {
        if (result.Ok && result.Data is not null)
        {
            ResponseObjectDto<T> okResponse = new()
            {
                OkResult = true,
                Object = result.Data
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(okResponse, commandType)));
            return;
        }

        ResponseObjectDto<T> errorResponse = new()
        {
            OkResult = false,
            ErrorType = ErrorTypes.Unknown,
            ErrorMessage = result.ErrorMessage ?? "Team action failed."
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(errorResponse, commandType)));
    }
}
