using Application;
using Application.Common;
using Application.Exceptions;
using Application.Interfaces;
using Application.Interfaces.Repositories;
using Application.Messages.Commands.User;
using Application.Messages.Queries.Chat;

using Domain;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Infrastructure.ExtensionMethods;
using Infrastructure.Services.Managers;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Newtonsoft.Json;

namespace Infrastructure.Services.FrameHandlers;

public class LoggingFrameHandlers(
    IMessageDispatcher dispatcher,
    ClientDisconnectionManager disconnectionManager,
    ResetPasswordManager resetPasswordManager,
    SocialAuthService socialAuthService,
    PresenceService presenceService,
    IUserRepository userRepository,
    ILogger<LoggingFrameHandlers>? logger = null) : BaseFrameHandlers
{
    private readonly ILogger<LoggingFrameHandlers> log = logger ?? NullLogger<LoggingFrameHandlers>.Instance;

    public override void RegisterHandlers(IMessageFrameHandler handler)
    {
        handler.RegisterHandler(FrameCommandType.Registration, RegistrationCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.Connection, ConnexionCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.SocialAuth, SocialAuthCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.GuestLogin, GuestLoginCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.GetPlayerRoster, GetPlayerRosterCallback);
        handler.RegisterHandler(FrameCommandType.Disconnection, DeconnexionCallback);
        handler.RegisterHandler(FrameCommandType.DeleteAccount, DeleteAccountCallback);
        handler.RegisterHandler(FrameCommandType.ReadyConnected, ReadyConnectedCallback);
        handler.RegisterHandler(FrameCommandType.AskResetPassword, AskResetPasswordCallback, needToBeLoggedIn: false);
        handler.RegisterHandler(FrameCommandType.ResetPassword, ResetPasswordCallback, needToBeLoggedIn: false);
    }

    private async Task RegistrationCallback(MessageFrame frame, IClient client)
    {
        RegistrationDto? dto;
        try
        {
            dto = frame.GetObjectFromMessage<RegistrationDto>();
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            log.LogWarning(ex, "Manual registration rejected due to malformed payload: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.InvalidEmailFormat,
                "Invalid registration request. Please check your details and try again.");
            return;
        }

        if (dto is null)
        {
            log.LogWarning("Manual registration rejected due to empty payload: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.InvalidEmailFormat,
                "Invalid registration request. Please check your details and try again.");
            return;
        }

        string safeLogin = dto.Login?.Trim() ?? string.Empty;
        log.LogInformation("Manual registration requested: clientId={ClientId}, login={Login}", client.Id, safeLogin);

        try
        {
            await dispatcher.Dispatch(new CreateUserCommand
            {
                Login = dto.Login ?? string.Empty,
                Password = dto.Password ?? string.Empty,
                Email = dto.Email ?? string.Empty,
                Birthdate = dto.Birthdate ?? string.Empty
            });

            await SendOkToClient(client, frame.CommandType);
            log.LogInformation("Manual registration succeeded: clientId={ClientId}, login={Login}", client.Id, safeLogin);
        }
        catch (BaseApplicationException ex)
        {
            log.LogWarning(
                "Manual registration rejected: clientId={ClientId}, login={Login}, errorType={ErrorType}, reason={Reason}",
                client.Id,
                safeLogin,
                ex.ToErrorType(),
                ex.Message);
            await SendAuthFailureAsync(client, frame.CommandType, ex.ToErrorType(), ex.Message);
            return;
        }
        catch (DbUpdateException ex)
        {
            (ErrorTypes errType, string errMsg) = ClassifyRegistrationDatabaseError(ex);
            log.LogError(
                ex,
                "Manual registration database write failed: clientId={ClientId}, login={Login}, errorType={ErrorType}",
                client.Id,
                safeLogin,
                errType);
            await SendAuthFailureAsync(client, frame.CommandType, errType, errMsg);
            return;
        }
        catch (Exception ex)
        {
            log.LogError(
                ex,
                "Manual registration failed unexpectedly: clientId={ClientId}, login={Login}",
                client.Id,
                safeLogin);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.Unknown,
                "Unable to create account right now due to a server error. Please try again.");
            return;
        }

        await SafeBroadcastRosterAsync(client.Id);
    }

    private async Task ConnexionCallback(MessageFrame frame, IClient client)
    {
        LoggingDto? dto;
        try
        {
            dto = frame.GetObjectFromMessage<LoggingDto>();
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            log.LogWarning(ex, "Manual sign-in rejected due to malformed payload: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.WrongLoggingOrPassword,
                "Invalid sign-in request. Please enter your username or email and password.");
            return;
        }

        if (dto is null)
        {
            log.LogWarning("Manual sign-in rejected due to empty payload: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.WrongLoggingOrPassword,
                "Please enter your username or email and password.");
            return;
        }

        string safeIdentifier = dto.Login?.Trim() ?? string.Empty;
        log.LogInformation("Manual sign-in requested: clientId={ClientId}, identifier={Identifier}", client.Id, safeIdentifier);

        try
        {
            Tuple<User, Guid> userAndGuid = await dispatcher.Dispatch(new LoginUserCommand
            {
                Login = dto.Login ?? string.Empty,
                Password = dto.Password ?? string.Empty,
                Client = client
            });
            ResponseObjectDto<ConnectionResponseDto> response = DtoBuilder.GetConnectionResponseDto(userAndGuid);
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
            log.LogInformation(
                "Manual sign-in succeeded: clientId={ClientId}, userId={UserId}, login={Login}",
                client.Id,
                userAndGuid.Item1.Id,
                userAndGuid.Item1.Login);
        }
        catch (BaseApplicationException ex)
        {
            log.LogWarning(
                "Manual sign-in rejected: clientId={ClientId}, identifier={Identifier}, errorType={ErrorType}, reason={Reason}",
                client.Id,
                safeIdentifier,
                ex.ToErrorType(),
                ex.Message);
            await SendAuthFailureAsync(client, frame.CommandType, ex.ToErrorType(), ex.Message);
            return;
        }
        catch (Exception ex)
        {
            log.LogError(
                ex,
                "Manual sign-in failed unexpectedly: clientId={ClientId}, identifier={Identifier}",
                client.Id,
                safeIdentifier);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.Unknown,
                "Unable to sign in right now due to a server error. Please try again.");
            return;
        }

        await SafeBroadcastRosterAsync(client.Id);
    }

    private async Task SocialAuthCallback(MessageFrame frame, IClient client)
    {
        SocialAuthDto? dto;
        try
        {
            dto = frame.GetObjectFromMessage<SocialAuthDto>();
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            log.LogWarning(ex, "Social sign-in rejected due to malformed payload: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.WrongLoggingOrPassword,
                "Invalid social sign-in request. Please try again.");
            return;
        }

        if (dto is null)
        {
            log.LogWarning("Social sign-in rejected due to empty payload: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.WrongLoggingOrPassword,
                "Invalid social sign-in request. Please try again.");
            return;
        }

        try
        {
            Tuple<User, Guid> userAndGuid = await socialAuthService.SignInClientAsync(dto, client);
            ResponseObjectDto<ConnectionResponseDto> response = DtoBuilder.GetConnectionResponseDto(userAndGuid);
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
        }
        catch (BaseApplicationException ex)
        {
            log.LogWarning(
                "Social sign-in rejected: clientId={ClientId}, provider={Provider}, errorType={ErrorType}, reason={Reason}",
                client.Id,
                dto.Provider,
                ex.ToErrorType(),
                ex.Message);
            await SendAuthFailureAsync(client, frame.CommandType, ex.ToErrorType(), ex.Message);
            return;
        }
        catch (Exception ex)
        {
            log.LogError(
                ex,
                "Social sign-in failed unexpectedly: clientId={ClientId}, provider={Provider}",
                client.Id,
                dto.Provider);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.Unknown,
                "Social sign-in failed due to a server error. Please try again.");
            return;
        }

        await SafeBroadcastRosterAsync(client.Id);
    }

    private async Task GuestLoginCallback(MessageFrame frame, IClient client)
    {
        log.LogInformation("Guest sign-in requested: clientId={ClientId}", client.Id);

        try
        {
            Tuple<User, Guid> userAndGuid = await dispatcher.Dispatch(new GuestLoginCommand
            {
                Client = client
            });
            ResponseObjectDto<ConnectionResponseDto> response = DtoBuilder.GetConnectionResponseDto(userAndGuid);
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
            log.LogInformation(
                "Guest sign-in succeeded: clientId={ClientId}, guestId={GuestId}, login={Login}",
                client.Id,
                userAndGuid.Item1.Id,
                userAndGuid.Item1.Login);
        }
        catch (BaseApplicationException ex)
        {
            log.LogWarning(
                "Guest sign-in rejected: clientId={ClientId}, errorType={ErrorType}, reason={Reason}",
                client.Id,
                ex.ToErrorType(),
                ex.Message);
            await SendAuthFailureAsync(client, frame.CommandType, ex.ToErrorType(), ex.Message);
            return;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Guest sign-in failed unexpectedly: clientId={ClientId}", client.Id);
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.Unknown,
                "Unable to start Guest Mode right now. Please try again.");
            return;
        }

        await SafeBroadcastRosterAsync(client.Id);
    }

    private async Task SendAuthFailureAsync(IClient client, FrameCommandType commandType, ErrorTypes errorType, string message)
    {
        try
        {
            ResponseDto errorDto = ResponseDto.Error(errorType, message);
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(errorDto, commandType)));
        }
        catch (Exception sendEx)
        {
            log.LogWarning(
                sendEx,
                "Failed to send auth error response [{CommandType}] to client {ClientId}",
                commandType,
                client.Id);
        }
    }

    private async Task SafeBroadcastRosterAsync(int excludeClientId)
    {
        try
        {
            await presenceService.BroadcastRosterAsync(excludeClientId: excludeClientId);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Roster broadcast failed after auth action for client {ClientId}", excludeClientId);
        }
    }

    private static (ErrorTypes ErrorType, string Message) ClassifyRegistrationDatabaseError(DbUpdateException ex)
    {
        string details = (ex.InnerException?.Message ?? ex.Message) ?? string.Empty;
        if (details.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase) ||
            details.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase))
        {
            if (details.Contains("email", StringComparison.OrdinalIgnoreCase))
            {
                return (ErrorTypes.UserAlreadyExist, "An account with this email address already exists. Please sign in instead.");
            }
            if (details.Contains("login", StringComparison.OrdinalIgnoreCase))
            {
                return (ErrorTypes.UserAlreadyExist, "That username is already taken. Please choose another username.");
            }
            return (ErrorTypes.UserAlreadyExist, "An account with that email or username already exists.");
        }

        return (ErrorTypes.Unknown, "Unable to save your account right now. Please try again.");
    }

    private async Task GetPlayerRosterCallback(MessageFrame frame, IClient client)
    {
        PlayerRosterDto roster = await presenceService.BuildRosterAsync();
        ResponseObjectDto<PlayerRosterDto> response = new()
        {
            OkResult = true,
            Object = roster
        };
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(response, frame.CommandType)));
    }

    private async Task DeconnexionCallback(MessageFrame frame, IClient client)
    {
        DisconnectionResult result = await dispatcher.Dispatch(new LogoutUserCommand(client));
        NetworkFrame networkFrame = new([
            MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(result.GlobalChat)),
            MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType)
        ]);
        await client.SendAsync(networkFrame);
        await disconnectionManager.ProcessDisconnection(result);
    }

    private async Task DeleteAccountCallback(MessageFrame frame, IClient client)
    {
        if (client.User is not null && (client.User.IsGuest || User.IsGuestId(client.User.Id)))
        {
            await SendAuthFailureAsync(
                client,
                frame.CommandType,
                ErrorTypes.GuestActionNotAllowed,
                "Guest sessions are temporary and have no saved account to delete. Tap Exit Guest to end your session.");
            return;
        }

        long userId = client.User!.Id;
        DisconnectionResult result = await dispatcher.Dispatch(new LogoutUserCommand(client));
        await userRepository.DeleteUser(userId);
        client.User = null;

        NetworkFrame networkFrame = new([
            MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(result.GlobalChat)),
            MessageFrameBuilder.ResponseFrame(ResponseDto.Ok(), frame.CommandType)
        ]);
        await client.SendAsync(networkFrame);
        await disconnectionManager.ProcessDisconnection(result);
    }

    private async Task ReadyConnectedCallback(MessageFrame frame, IClient client)
    {
        Chat chat = await dispatcher.Dispatch(new GetGlobalChatQuery());
        await client.SendAsync(new NetworkFrame(MessageFrameBuilder.JoinChatFrame(DtoBuilder.GetChatDto(chat))));
    }

    private async Task AskResetPasswordCallback(MessageFrame frame, IClient client)
    {
        AskResetPasswordDto dto = frame.GetObjectFromMessage<AskResetPasswordDto>();
        AskResetPasswordResult result = await dispatcher.Dispatch(new AskResetPasswordCommand(dto.Email));
        await resetPasswordManager.Process(result);
        await SendOkToClient(client, frame.CommandType);
    }

    private async Task ResetPasswordCallback(MessageFrame frame, IClient client)
    {
        ResetPasswordDto dto = frame.GetObjectFromMessage<ResetPasswordDto>();
        await dispatcher.Dispatch(new ResetPasswordCommand(dto.Code, dto.Password, dto.Email));
        await SendOkToClient(client, frame.CommandType);
    }
}
