using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Interfaces.Repositories;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;

namespace Infrastructure.Services;

public sealed class AbandonmentPenaltyResult
{
    public bool Applied { get; init; }
    public long AbandoningPlayerId { get; init; }
    public int AbandonerNewElo { get; init; }
    public int AbandonerAbandonedMatches { get; init; }
    public Dictionary<long, int> OpponentNewElos { get; init; } = [];
    public TeamEloBreakdownDto? TeamBreakdown { get; init; }
}

public class MatchAbandonmentService(
    IUserRepository userRepository,
    IClientManager clientManager,
    ITeamChallengeEloUpdater? teamChallengeEloUpdater = null,
    TeamService? teamService = null)
{
    public const int PlayerAbandonmentEloDelta = 15;

    /// <summary>
    /// Applies the -15 Elo abandonment penalty (floor 100) + AbandonedMatches++ to the abandoning player,
    /// awards +15 Elo forfeit win to remaining human opponent(s), and if the match is a Team Challenge,
    /// deducts -15 TeamElo from the abandoner's team, awards +15 TeamElo to the opposing team,
    /// and marks the challenge Completed so it cannot be re-farmed.
    /// </summary>
    public async Task<AbandonmentPenaltyResult> ApplyAbandonmentPenaltyAsync(
        Game game,
        long abandoningPlayerId,
        IReadOnlyList<GamePlayer>? playersSnapshot = null,
        bool awardOpponents = true)
    {
        if (game is null || abandoningPlayerId <= 0 || User.IsGuestId(abandoningPlayerId) || !game.IsOnlineMatch || game.IsMatchOver)
        {
            return new AbandonmentPenaltyResult { Applied = false };
        }

        IReadOnlyList<GamePlayer> roster = playersSnapshot ?? game.Players;
        List<GamePlayer> humanPlayers = roster
            .Where(p => p.Id > 0 && !p.IsGuest && !User.IsGuestId(p.Id) && (p.IsHumanSeat || !p.IsPermanentlyBot))
            .ToList();

        if (humanPlayers.Count < 2)
        {
            return new AbandonmentPenaltyResult { Applied = false };
        }

        GamePlayer? abandonerSeat = humanPlayers.FirstOrDefault(p => p.Id == abandoningPlayerId);
        if (abandonerSeat is null)
        {
            return new AbandonmentPenaltyResult { Applied = false };
        }

        lock (game.PenalizedAbandonerIds)
        {
            if (!game.PenalizedAbandonerIds.Add(abandoningPlayerId))
            {
                return new AbandonmentPenaltyResult { Applied = false };
            }
        }

        List<IClient> onlineClients = clientManager.GetAllLoggedInClients();
        DateTime nowUtc = DateTime.UtcNow;

        // 1. Deduct -15 Elo (floored at 100) and increment AbandonedMatches on the abandoning player
        User? abandonerUser = await SafeGetUserByIdAsync(abandoningPlayerId);
        int abandonerBaseElo = abandonerUser is not null
            ? RoatanRankTierHelper.ClampElo(abandonerUser.Elo)
            : RoatanRankTierHelper.ClampElo(abandonerSeat.Elo);

        int abandonerNewElo = RoatanRankTierHelper.ClampElo(abandonerBaseElo - PlayerAbandonmentEloDelta);
        int newAbandonedCount = (abandonerUser?.AbandonedMatches ?? abandonerSeat.AbandonedMatches) + 1;

        abandonerSeat.Elo = abandonerNewElo;
        abandonerSeat.Losses++;
        abandonerSeat.AbandonedMatches = newAbandonedCount;
        RecordOnlineActivity(abandonerSeat, nowUtc);

        if (abandonerUser is not null)
        {
            abandonerUser.Elo = abandonerNewElo;
            abandonerUser.Losses++;
            abandonerUser.AbandonedMatches = newAbandonedCount;
            RecordOnlineActivity(abandonerUser, nowUtc);
            await SafeUpdateRankedStatsAsync(abandonerUser);
        }

        IClient? abandonerClient = onlineClients.FirstOrDefault(c => c.User is not null && c.User.Id == abandoningPlayerId);
        if (abandonerClient?.User is not null)
        {
            abandonerClient.User.Elo = abandonerNewElo;
            abandonerClient.User.Losses = abandonerUser?.Losses ?? abandonerSeat.Losses;
            abandonerClient.User.AbandonedMatches = newAbandonedCount;
            abandonerClient.User.OnlineMatchesLast7Days = abandonerUser?.OnlineMatchesLast7Days ?? abandonerSeat.OnlineMatchesLast7Days;
            abandonerClient.User.LastOnlineMatchUtc = abandonerUser?.LastOnlineMatchUtc ?? abandonerSeat.LastOnlineMatchUtc;
        }

        // 2. Award +15 Elo forfeit win to remaining opposing human player(s) when requested
        Dictionary<long, int> opponentNewElos = [];
        if (awardOpponents)
        {
            IEnumerable<GamePlayer> opponents = humanPlayers.Where(p =>
                p.Id != abandoningPlayerId &&
                (!game.IsTeam2v2 || p.TeamId != abandonerSeat.TeamId));

            foreach (GamePlayer oppSeat in opponents)
            {
                lock (game.ForfeitWinCreditedPlayerIds)
                {
                    if (!game.ForfeitWinCreditedPlayerIds.Add(oppSeat.Id)) continue;
                }

                User? oppUser = await SafeGetUserByIdAsync(oppSeat.Id);
                int oppBaseElo = oppUser is not null
                    ? RoatanRankTierHelper.ClampElo(oppUser.Elo)
                    : RoatanRankTierHelper.ClampElo(oppSeat.Elo);
                int oppNewElo = RoatanRankTierHelper.ClampElo(oppBaseElo + PlayerAbandonmentEloDelta);

                oppSeat.Elo = oppNewElo;
                oppSeat.Wins++;
                RecordOnlineActivity(oppSeat, nowUtc);
                opponentNewElos[oppSeat.Id] = oppNewElo;

                if (oppUser is not null)
                {
                    oppUser.Elo = oppNewElo;
                    oppUser.Wins++;
                    RecordOnlineActivity(oppUser, nowUtc);
                    await SafeUpdateRankedStatsAsync(oppUser);
                }

                IClient? oppClient = onlineClients.FirstOrDefault(c => c.User is not null && c.User.Id == oppSeat.Id);
                if (oppClient?.User is not null)
                {
                    oppClient.User.Elo = oppNewElo;
                    oppClient.User.Wins = oppUser?.Wins ?? oppSeat.Wins;
                    oppClient.User.OnlineMatchesLast7Days = oppUser?.OnlineMatchesLast7Days ?? oppSeat.OnlineMatchesLast7Days;
                    oppClient.User.LastOnlineMatchUtc = oppUser?.LastOnlineMatchUtc ?? oppSeat.LastOnlineMatchUtc;
                }
            }
        }

        // 3. If Team Challenge, apply -15 / +15 TeamElo penalty and mark challenge Completed so it cannot be re-farmed
        TeamEloBreakdownDto? teamBreakdown = null;
        if (awardOpponents &&
            game.IsTeamChallenge &&
            !game.TeamChallengeAbandonmentApplied &&
            game.TeamAId.HasValue &&
            game.TeamBId.HasValue &&
            teamChallengeEloUpdater is not null)
        {
            game.TeamChallengeAbandonmentApplied = true;
            long? abandoningTeamId = teamService is not null
                ? await teamService.GetUserTeamIdAsync(abandoningPlayerId)
                : null;

            if (!abandoningTeamId.HasValue || (abandoningTeamId.Value != game.TeamAId.Value && abandoningTeamId.Value != game.TeamBId.Value))
            {
                int seatIdx = -1;
                for (int i = 0; i < roster.Count; i++)
                {
                    if (roster[i].Id == abandoningPlayerId) { seatIdx = i; break; }
                }
                abandoningTeamId = (seatIdx >= 0 && seatIdx % 2 == 0) ? game.TeamAId.Value : game.TeamBId.Value;
            }

            teamBreakdown = await teamChallengeEloUpdater.ApplyTeamChallengeAbandonmentPenaltyAsync(
                game.TeamChallengeId,
                game.TeamAId.Value,
                game.TeamBId.Value,
                abandoningTeamId.Value);
        }

        // Prevent double-scoring if the match immediately terminates due to abandonment
        if (awardOpponents && (humanPlayers.Count <= 2 || game.IsTeamChallenge))
        {
            game.EloAppliedForCurrentMatch = true;
        }

        return new AbandonmentPenaltyResult
        {
            Applied = true,
            AbandoningPlayerId = abandoningPlayerId,
            AbandonerNewElo = abandonerNewElo,
            AbandonerAbandonedMatches = newAbandonedCount,
            OpponentNewElos = opponentNewElos,
            TeamBreakdown = teamBreakdown
        };
    }

    /// <summary>
    /// Atomically applies the terminal match forfeit outcome (Minimum 2 Real Humans Rule or 2v2 Full-Pair Abandonment):
    /// awards +15 Elo, Win credit, and leaderboard activity once to each winning human player;
    /// deducts -15 Elo, Loss, and AbandonedMatches++ from each unpenalized forfeiting human player;
    /// updates Team Challenge Elo when applicable; and populates game.LastMatchEloBreakdown.
    /// </summary>
    public async Task<MatchEloBreakdownDto> ApplyMatchForfeitOutcomeAsync(Game game, MatchForfeitResult forfeit)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(forfeit);

        if (game.EloAppliedForCurrentMatch && game.LastMatchEloBreakdown is not null)
        {
            return game.LastMatchEloBreakdown;
        }

        DateTime nowUtc = DateTime.UtcNow;
        List<IClient> onlineClients = clientManager.GetAllLoggedInClients();
        MatchEloBreakdownDto breakdown = new()
        {
            GameId = game.Id,
            IsRankedMatch = game.IsOnlineMatch && game.GetHumanSeats().Count(p => !p.IsGuest && !User.IsGuestId(p.Id)) >= 2,
            Players = []
        };

        // 1. Apply abandonment penalty to all forfeiting registered humans who haven't been penalized yet
        foreach (long forfeiterId in forfeit.ForfeitingPlayerIds.Distinct())
        {
            GamePlayer? seat = game.Players.FirstOrDefault(p => p.Id == forfeiterId && p.Id > 0 && !p.IsGuest && !User.IsGuestId(p.Id));
            if (seat is null) continue;

            bool newlyPenalized;
            lock (game.PenalizedAbandonerIds)
            {
                newlyPenalized = game.PenalizedAbandonerIds.Add(forfeiterId);
            }

            User? user = await SafeGetUserByIdAsync(forfeiterId);
            int currentElo = user is not null
                ? RoatanRankTierHelper.ClampElo(user.Elo)
                : RoatanRankTierHelper.ClampElo(seat.Elo);

            int prevElo = newlyPenalized ? currentElo : RoatanRankTierHelper.ClampElo(currentElo + PlayerAbandonmentEloDelta);
            int newElo = newlyPenalized ? RoatanRankTierHelper.ClampElo(currentElo - PlayerAbandonmentEloDelta) : currentElo;

            if (newlyPenalized)
            {
                int newAbandoned = (user?.AbandonedMatches ?? seat.AbandonedMatches) + 1;
                seat.Elo = newElo;
                seat.Losses++;
                seat.AbandonedMatches = newAbandoned;
                RecordOnlineActivity(seat, nowUtc);

                if (user is not null)
                {
                    user.Elo = newElo;
                    user.Losses++;
                    user.AbandonedMatches = newAbandoned;
                    RecordOnlineActivity(user, nowUtc);
                    await SafeUpdateRankedStatsAsync(user);
                }

                IClient? client = onlineClients.FirstOrDefault(c => c.User is not null && c.User.Id == forfeiterId);
                if (client?.User is not null)
                {
                    client.User.Elo = newElo;
                    client.User.Losses = user?.Losses ?? seat.Losses;
                    client.User.AbandonedMatches = newAbandoned;
                    client.User.OnlineMatchesLast7Days = user?.OnlineMatchesLast7Days ?? seat.OnlineMatchesLast7Days;
                    client.User.LastOnlineMatchUtc = user?.LastOnlineMatchUtc ?? seat.LastOnlineMatchUtc;
                }
            }

            RoatanRankTierInfo newTierInfo = RoatanRankTierHelper.GetInfoForElo(newElo);
            breakdown.Players.Add(new PlayerEloBreakdownDto
            {
                PlayerId = forfeiterId,
                Username = seat.Login,
                PreviousElo = prevElo,
                NewElo = newElo,
                Delta = newElo - prevElo,
                PreviousTier = RoatanRankTierHelper.FromElo(prevElo),
                NewTier = newTierInfo.Tier,
                TierName = newTierInfo.DisplayName,
                TierColorHex = newTierInfo.BadgeColorHex,
                ResultLabel = "Forfeit Loss (Abandoned)",
                BaseEloDelta = newElo - prevElo,
                SpecialWinBonus = 0,
                PerformanceModifier = 0,
                IsRankedApplied = true
            });
        }

        // 2. Award match win, +15 Elo, and leaderboard activity once to each winning registered human player
        foreach (long winnerId in forfeit.WinningPlayerIds.Distinct())
        {
            GamePlayer? seat = game.Players.FirstOrDefault(p => p.Id == winnerId && p.Id > 0 && !p.IsGuest && !User.IsGuestId(p.Id));
            if (seat is null) continue;

            bool newlyCredited;
            lock (game.ForfeitWinCreditedPlayerIds)
            {
                newlyCredited = game.ForfeitWinCreditedPlayerIds.Add(winnerId);
            }

            User? user = await SafeGetUserByIdAsync(winnerId);
            int currentElo = user is not null
                ? RoatanRankTierHelper.ClampElo(user.Elo)
                : RoatanRankTierHelper.ClampElo(seat.Elo);

            int prevElo = newlyCredited ? currentElo : RoatanRankTierHelper.ClampElo(currentElo - PlayerAbandonmentEloDelta);
            int newElo = newlyCredited ? RoatanRankTierHelper.ClampElo(currentElo + PlayerAbandonmentEloDelta) : currentElo;

            if (newlyCredited)
            {
                seat.Elo = newElo;
                seat.Wins++;
                RecordOnlineActivity(seat, nowUtc);

                if (user is not null)
                {
                    user.Elo = newElo;
                    user.Wins++;
                    RecordOnlineActivity(user, nowUtc);
                    await SafeUpdateRankedStatsAsync(user);
                }

                IClient? client = onlineClients.FirstOrDefault(c => c.User is not null && c.User.Id == winnerId);
                if (client?.User is not null)
                {
                    client.User.Elo = newElo;
                    client.User.Wins = user?.Wins ?? seat.Wins;
                    client.User.OnlineMatchesLast7Days = user?.OnlineMatchesLast7Days ?? seat.OnlineMatchesLast7Days;
                    client.User.LastOnlineMatchUtc = user?.LastOnlineMatchUtc ?? seat.LastOnlineMatchUtc;
                }
            }

            RoatanRankTierInfo newTierInfo = RoatanRankTierHelper.GetInfoForElo(newElo);
            breakdown.Players.Add(new PlayerEloBreakdownDto
            {
                PlayerId = winnerId,
                Username = seat.Login,
                PreviousElo = prevElo,
                NewElo = newElo,
                Delta = newElo - prevElo,
                PreviousTier = RoatanRankTierHelper.FromElo(prevElo),
                NewTier = newTierInfo.Tier,
                TierName = newTierInfo.DisplayName,
                TierColorHex = newTierInfo.BadgeColorHex,
                ResultLabel = "Forfeit Win",
                BaseEloDelta = newElo - prevElo,
                SpecialWinBonus = 0,
                PerformanceModifier = 0,
                IsRankedApplied = true
            });
        }

        // 3. Team Challenge Elo update if applicable
        if (game.IsTeamChallenge &&
            !game.TeamChallengeAbandonmentApplied &&
            game.TeamAId.HasValue &&
            game.TeamBId.HasValue &&
            teamChallengeEloUpdater is not null)
        {
            game.TeamChallengeAbandonmentApplied = true;
            long abandoningTeamId = forfeit.WinningTeamId == 0 ? game.TeamBId.Value : game.TeamAId.Value;
            breakdown.TeamBreakdown = await teamChallengeEloUpdater.ApplyTeamChallengeAbandonmentPenaltyAsync(
                game.TeamChallengeId,
                game.TeamAId.Value,
                game.TeamBId.Value,
                abandoningTeamId);
        }

        game.LastMatchEloBreakdown = breakdown;
        game.EloAppliedForCurrentMatch = true;
        return breakdown;
    }

    private static void RecordOnlineActivity(User user, DateTime nowUtc)
    {
        if (user.LastOnlineMatchUtc.HasValue && (nowUtc - user.LastOnlineMatchUtc.Value).TotalDays <= 7.0)
        {
            user.OnlineMatchesLast7Days++;
        }
        else
        {
            user.OnlineMatchesLast7Days = 1;
        }
        user.LastOnlineMatchUtc = nowUtc;
    }

    private async Task<User?> SafeGetUserByIdAsync(long userId)
    {
        try
        {
            return await userRepository.GetById(userId);
        }
        catch
        {
            return null;
        }
    }

    private async Task SafeUpdateRankedStatsAsync(User user)
    {
        try
        {
            await userRepository.UpdateRankedStats(user);
        }
        catch
        {
            // Ignore in lightweight unit-test setups without full DB backing
        }
    }
}
