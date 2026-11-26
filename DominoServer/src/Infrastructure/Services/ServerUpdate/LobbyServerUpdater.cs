using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Messages.Commands.Game;
using Application.Messages.Commands.Lobby;
using Application.Messages.Queries.Chat;
using Application.Messages.Queries.Lobby;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.NetworkFrame;

using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure.Services.ServerUpdate;

public class LobbyServerUpdater(IServiceProvider serviceProvider, ISeedGenerator seedGenerator)
{
    private TimeSpan timeElapsedForLobby;

    public async Task UpdateAsync(TimeSpan deltaTime)
    {
        timeElapsedForLobby += deltaTime;

        await CheckForTimerInLobbies();
    }

    private async Task CheckForTimerInLobbies()
    {
        if (timeElapsedForLobby.TotalSeconds < 1)
        {
            return;
        }

        IServiceScope scope = serviceProvider.CreateScope();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        List<int> lobbiesWithTimerExpired = await dispatcher.Dispatch(new UpdateLobbyTimerCommand((int)timeElapsedForLobby.TotalSeconds));

        timeElapsedForLobby -= new TimeSpan(0, 0, (int)timeElapsedForLobby.TotalSeconds);

        foreach (int lobbyId in lobbiesWithTimerExpired)
        {
            List<IClient> clients = await dispatcher.Dispatch(new GetAllClientsForLobbyQuery(lobbyId));
            Lobby lobby = await dispatcher.Dispatch(new GetLobbyQuery(lobbyId));

            // Defense-in-depth: NEVER launch an online match unless >= 2 real humans are seated and EVERY seated human has IsReady == true
            if (!lobby.AreAllSeatedHumansReady())
            {
                lobby.Timer.HasStarted = false;
                lobby.Timer.Duration = ITimerManager.LobbyTimerCanceled;

                List<LobbyPlayer> unreadyHumans = lobby.GetUnreadyHumanPlayers();
                LobbyDto updatedTable = DtoBuilder.GetLobbyDtoObject(lobby);
                NetworkFrame stateUpdateFrame = new([
                    MessageFrameBuilder.LobbyTimerUpdatedFrame(DtoBuilder.GetTimerDto(lobby.Timer)),
                    MessageFrameBuilder.TableStateUpdatedFrame(updatedTable)
                ]);
                foreach (IClient clientInLobby in clients)
                {
                    await clientInLobby.SendAsync(stateUpdateFrame);
                }

                if (lobby.GetHumanPlayers().Count >= 2 && unreadyHumans.Count > 0)
                {
                    List<long> unreadyIds = unreadyHumans.Select(p => p.Id).ToList();
                    List<string> unreadyNames = unreadyHumans.Select(p => p.Login).ToList();
                    LobbyReadyPromptDto prompt = new()
                    {
                        LobbyId = lobby.Id,
                        UnreadyPlayerIds = unreadyIds,
                        UnreadyPlayerNames = unreadyNames,
                        RequestedByPlayerId = lobby.Creator.Id,
                        RequestedByName = lobby.Creator.Login,
                        Message = $"Hit Ready to Start! Waiting on: {string.Join(", ", unreadyNames)}"
                    };
                    NetworkFrame promptFrame = new(MessageFrameBuilder.LobbyReadyPromptFrame(prompt));
                    HashSet<long> targetIds = unreadyIds.ToHashSet();
                    foreach (IClient clientInLobby in clients)
                    {
                        if (clientInLobby.User is not null && targetIds.Contains(clientInLobby.User.Id))
                        {
                            await clientInLobby.SendAsync(promptFrame);
                        }
                    }
                }
                continue;
            }

            Chat chat = await dispatcher.Dispatch(new GetChatQuery(lobby.ChatId));

            await dispatcher.Dispatch(new CreateGameCommand(lobbyId, seedGenerator.GetNewSeed()));
            await dispatcher.Dispatch(new DeleteLobbyCommand(lobbyId));

            NetworkFrame frame = new([
                MessageFrameBuilder.LeaveChatFrame(DtoBuilder.GetChatDto(chat)),
                MessageFrameBuilder.LobbyTimerExpiredFrame()
            ]);
            await Task.WhenAll(clients.Select(async clientInLobby =>
            {
                try { await clientInLobby.SendAsync(frame); } catch { }
            }));

            IGameManager? gameManager = scope.ServiceProvider.GetService<IGameManager>();
            GameServerUpdater? gameServerUpdater = scope.ServiceProvider.GetService<GameServerUpdater>();
            Game? createdGame = gameManager?.GetAllActiveGames().FirstOrDefault(g => g.LobbyId == lobbyId);
            if (createdGame is not null && !createdGame.IsLegacyDrawAdvance && gameServerUpdater is not null)
            {
                foreach (GamePlayer seated in createdGame.Players)
                {
                    seated.IsReady = true;
                    createdGame.RemoveSpectator(seated.Id);
                }
                await gameServerUpdater.StartAndDealGameAsync(createdGame.Id, skipOpeningDelay: true);
            }
        }
    }
}
