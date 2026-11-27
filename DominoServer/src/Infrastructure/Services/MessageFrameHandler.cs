using Application.Exceptions;
using Application.Exceptions.Connection;
using Application.Interfaces;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Infrastructure.Exceptions;
using Infrastructure.ExtensionMethods;

using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

public class MessageFrameHandler(ILogger<MessageFrameHandler> logger) : IMessageFrameHandler
{
    private readonly Dictionary<FrameCommandType, Func<MessageFrame, IClient, Task>> handlers = [];
    private readonly Dictionary<FrameCommandType, bool> commandTypesNeedToBeLoggedIn = [];

    public void RegisterHandler(FrameCommandType commandType, Func<MessageFrame, IClient, Task> handler, bool needToBeLoggedIn = true)
    {
        if (!handlers.TryAdd(commandType, handler) || !commandTypesNeedToBeLoggedIn.TryAdd(commandType, needToBeLoggedIn))
        {
            throw new CommandTypeAlreadyHandleException($"The command type {commandType} has already an handler");
        }
    }

    public async Task HandleAsync(MessageFrame frame, IClient client)
    {
        if (!handlers.TryGetValue(frame.CommandType, out Func<MessageFrame, IClient, Task>? handler))
        {
            throw new CommandTypeNotHandledException($"The command type {frame.CommandType} doesn't have an handler");
        }

        try
        {
            if (commandTypesNeedToBeLoggedIn[frame.CommandType] && !client.IsLoggedIn)
            {
                throw new ClientNotLoggedInException($"Client is not logged in for the command type {frame.CommandType}");
            }

            string loggedPayload = IsSensitiveCommand(frame.CommandType) ? "[redacted]" : frame.Message;
            logger.LogInformation("Receiving [{CommandType}] from client {ClientId}: {Payload}", frame.CommandType, client.Id, loggedPayload);
            await handler(frame, client);
        }
        catch (BaseApplicationException exception)
        {
            logger.LogWarning(
                "Application error handling [{CommandType}] for client {ClientId}: errorType={ErrorType}, message={Message}",
                frame.CommandType,
                client.Id,
                exception.ToErrorType(),
                exception.Message);
            await SendErrorToClient(client, exception.ToErrorType(), exception.Message, frame.CommandType);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Unhandled server exception handling [{CommandType}] for client {ClientId}",
                frame.CommandType,
                client.Id);
            await SendErrorToClient(
                client,
                ErrorTypes.Unknown,
                "A server error occurred while processing your request. Please try again.",
                frame.CommandType);
        }
    }

    private static bool IsSensitiveCommand(FrameCommandType commandType)
    {
        return commandType is FrameCommandType.Registration
            or FrameCommandType.Connection
            or FrameCommandType.SocialAuth
            or FrameCommandType.UpdatePassword
            or FrameCommandType.ResetPassword;
    }

    private async Task SendErrorToClient(IClient client, ErrorTypes errorType, string? errorMessage, FrameCommandType sendedCommandType)
    {
        try
        {
            ResponseDto dto = new()
            {
                OkResult = false,
                ErrorType = errorType,
                ErrorMessage = string.IsNullOrWhiteSpace(errorMessage)
                    ? "Request failed. Please try again."
                    : errorMessage
            };
            await client.SendAsync(new NetworkFrame(MessageFrameBuilder.ResponseFrame(dto, sendedCommandType)));
        }
        catch (Exception sendEx)
        {
            logger.LogWarning(
                sendEx,
                "Failed to send error response for [{CommandType}] to client {ClientId}",
                sendedCommandType,
                client.Id);
        }
    }
}
