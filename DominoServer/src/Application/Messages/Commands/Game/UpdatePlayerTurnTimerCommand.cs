using Application.Common;
using Application.Interfaces.Managers;

namespace Application.Messages.Commands.Game;

using Domain.Game;

public class UpdatePlayerTurnGameTimerCommand(int timeElapsed) : ICommand<List<int>>
{
    public int TimeElapsed { get; set; } = timeElapsed;
}

public class UpdatePlayerTurnGameTimerCommandHandler(IGameManager gameManager) : ICommandHandler<UpdatePlayerTurnGameTimerCommand, List<int>>
{
    public Task<List<int>> Handle(UpdatePlayerTurnGameTimerCommand request, CancellationToken cancellationToken)
    {
        List<int> gameIdWithTimerExpired = [];
        List<Game> games = gameManager.GetGamesWithPlayerTurnTimerStarted();

        foreach (Game game in games)
        {
            // Pause the active player's turn timer while they are disconnected inside their 60-second rejoin grace window
            if (!game.IsLegacyDrawAdvance && game.IsCurrentPlayerTurnPausedForReconnect())
            {
                continue;
            }

            // Pause the opening turn countdown while the round's shuffle & deal presentation window is active
            if (!game.IsLegacyDrawAdvance && game.IsInOpeningPresentationWindow)
            {
                continue;
            }

            // Precise sub-second bot turns are driven by GameServerUpdater.CheckForPreciseBotAndInstantSkipTurns
            // unless BotTurnDelayRemainingSeconds was already satisfied or Duration reaches 0
            if (!game.IsLegacyDrawAdvance && game.Players.Count > 0 && game.PlayerPlaying.IsBotControlled && game.BotTurnDelayRemainingSeconds > 0.0)
            {
                continue;
            }

            int newTimerDuration = game.PlayerTurnTimer.Duration - request.TimeElapsed;
            if (newTimerDuration <= 0)
            {
                gameIdWithTimerExpired.Add(game.Id);
            }
            gameManager.UpdatePlayerTurnTimer(game.Id, Math.Max(newTimerDuration, 0));
        }

        return Task.FromResult(gameIdWithTimerExpired);
    }
}
