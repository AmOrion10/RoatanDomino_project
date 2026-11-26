using Application.Interfaces.Managers;

using Domain;

namespace Infrastructure.Services.Managers;

public class TimerManager : ITimerManager
{
    public void UpdateTimerInLobby(Lobby lobby)
    {
        List<LobbyPlayer> humans = lobby.GetHumanPlayers();
        bool allSeatedHumansReady = humans.Count >= 2 && humans.All(p => p.IsReady);

        // Online tables require at least 2 real human players AND EVERY seated human to have IsReady == true
        // before any start countdown can run. If anyone leaves, joins unready, or un-readies, cancel immediately.
        if (!allSeatedHumansReady)
        {
            lobby.Timer.Duration = ITimerManager.LobbyTimerCanceled;
            lobby.Timer.HasStarted = false;
            return;
        }

        int totalReadyIncludingBots = lobby.PlayersInLobby.Count(p => p.IsReady);
        if (totalReadyIncludingBots >= lobby.MaxNumberOfPlayer)
        {
            if (!lobby.Timer.HasStarted || lobby.Timer.Duration > ITimerManager.LobbyTimerAllReady)
            {
                lobby.Timer.Duration = ITimerManager.LobbyTimerAllReady;
                lobby.Timer.HasStarted = true;
            }
        }
        else if (!lobby.Timer.HasStarted)
        {
            lobby.Timer.Duration = ITimerManager.LobbyTimerAtLeastOneReady;
            lobby.Timer.HasStarted = true;
        }
    }
}
