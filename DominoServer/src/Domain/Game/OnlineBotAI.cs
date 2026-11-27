using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;

namespace Domain.Game;

/// <summary>
/// Tracks public table signals observed during the current hand for competitive partner-aware ("padna") bot AI.
/// Uses ONLY public table information (played tiles, exposed open ends, passes, and draws) — never peeks at hidden hands.
/// </summary>
public sealed class BotTableMemory
{
    private readonly Dictionary<long, HashSet<int>> playerVoids = [];
    private readonly Dictionary<long, Dictionary<int, double>> playerSignaledStrength = [];
    private readonly Dictionary<long, PlayerLastPlaySignal> lastPlayByPlayer = [];
    private int moveCounter;

    public readonly record struct PlayerLastPlaySignal(int InnerPip, int OuterPip, int BranchSide, int MoveIndex, bool WasDouble);

    public void ResetForRound()
    {
        playerVoids.Clear();
        playerSignaledStrength.Clear();
        lastPlayByPlayer.Clear();
        moveCounter = 0;
    }

    public void RecordOpeningPose(long playerId, Domino openingDomino)
    {
        moveCounter++;
        // Posing a tile signals readiness/presence in its pip(s)
        AddStrength(playerId, openingDomino.Side1, openingDomino.IsDouble() ? 1.4 : 1.0);
        if (!openingDomino.IsDouble())
        {
            AddStrength(playerId, openingDomino.Side2, 1.0);
        }
        lastPlayByPlayer[playerId] = new PlayerLastPlaySignal(
            openingDomino.Side1,
            openingDomino.Side2,
            BranchSide: 0,
            MoveIndex: moveCounter,
            WasDouble: openingDomino.IsDouble());
    }

    public void RecordPlay(long playerId, GameMove move, bool hadAlternativeMoves)
    {
        moveCounter++;
        int innerPip = move.InnerPip ?? move.Domino.Side1;
        int outerPip = move.OuterPip ?? (move.Domino.Side1 == innerPip ? move.Domino.Side2 : move.Domino.Side1);
        int branchSide = move.BranchSide ?? 0;

        // Player demonstrably held innerPip (clear any stale void on innerPip after a draw)
        if (playerVoids.TryGetValue(playerId, out HashSet<int>? voids))
        {
            voids.Remove(innerPip);
        }

        // Exposing outerPip (especially when choosing among multiple moves or playing a double) signals strength in outerPip
        double signalWeight = move.Domino.IsDouble()
            ? 1.35
            : (hadAlternativeMoves ? 1.5 : 0.75);
        AddStrength(playerId, outerPip, signalWeight);

        lastPlayByPlayer[playerId] = new PlayerLastPlaySignal(
            innerPip,
            outerPip,
            branchSide,
            moveCounter,
            move.Domino.IsDouble());
    }

    public void RecordPass(long playerId, (int Left, int Right)? openEnds)
    {
        if (!openEnds.HasValue) return;

        if (!playerVoids.TryGetValue(playerId, out HashSet<int>? voids))
        {
            voids = [];
            playerVoids[playerId] = voids;
        }

        voids.Add(openEnds.Value.Left);
        voids.Add(openEnds.Value.Right);

        // Passing on a suit cancels any earlier perceived strength in those dead ends
        if (playerSignaledStrength.TryGetValue(playerId, out Dictionary<int, double>? strength))
        {
            strength.Remove(openEnds.Value.Left);
            strength.Remove(openEnds.Value.Right);
        }
    }

    public void RecordDraw(long playerId, (int Left, int Right)? openEndsBeforeDraw)
    {
        // Before drawing, the player had neither open end; after drawing they may have picked up a matching tile,
        // so clear stale voids until a subsequent pass confirms emptiness again.
        if (playerVoids.TryGetValue(playerId, out HashSet<int>? voids))
        {
            voids.Clear();
        }

        if (openEndsBeforeDraw.HasValue && playerSignaledStrength.TryGetValue(playerId, out Dictionary<int, double>? strength))
        {
            strength.Remove(openEndsBeforeDraw.Value.Left);
            strength.Remove(openEndsBeforeDraw.Value.Right);
        }
    }

    public IReadOnlyCollection<int> GetKnownVoids(long playerId)
    {
        return playerVoids.TryGetValue(playerId, out HashSet<int>? voids) ? voids : Array.Empty<int>();
    }

    public bool IsKnownVoid(long playerId, int pip)
    {
        return playerVoids.TryGetValue(playerId, out HashSet<int>? voids) && voids.Contains(pip);
    }

    public double GetSignaledStrength(long playerId, int pip)
    {
        return playerSignaledStrength.TryGetValue(playerId, out Dictionary<int, double>? strength) &&
               strength.TryGetValue(pip, out double val)
            ? val
            : 0.0;
    }

    public PlayerLastPlaySignal? GetLastPlay(long playerId)
    {
        return lastPlayByPlayer.TryGetValue(playerId, out PlayerLastPlaySignal signal) ? signal : null;
    }

    public int CurrentMoveCounter => moveCounter;

    private void AddStrength(long playerId, int pip, double amount)
    {
        if (pip < 0 || pip > 6) return;
        if (!playerSignaledStrength.TryGetValue(playerId, out Dictionary<int, double>? map))
        {
            map = [];
            playerSignaledStrength[playerId] = map;
        }
        map[pip] = Math.Min(4.0, map.GetValueOrDefault(pip) + amount);
    }
}

/// <summary>
/// Competitive, partner-aware ("padna") server-side domino AI locked to Expert/Competitive level for Online &amp; Ranked bots.
/// </summary>
public static class OnlineBotAI
{
    private const int TotalDoubleSixDeckPips = 168;
    private const int TotalDoubleSixDeckTiles = 28;
    private const double AverageDoubleSixTilePips = 6.0;

    public static GameMove ChooseCompetitiveMove(Game game, GamePlayer bot, List<GameMove> legalMoves)
    {
        if (legalMoves is null || legalMoves.Count == 0)
        {
            throw new ArgumentException("Legal moves cannot be empty.", nameof(legalMoves));
        }

        if (legalMoves.Count == 1)
        {
            return legalMoves[0];
        }

        (int Left, int Right)? openEnds = game.GetOpenEnds();
        if (!openEnds.HasValue)
        {
            return legalMoves
                .OrderByDescending(m => m.Domino.IsDouble() ? 1 : 0)
                .ThenByDescending(m => m.Domino.SumOfSides())
                .First();
        }

        int curEnd0 = openEnds.Value.Left;
        int curEnd1 = openEnds.Value.Right;

        // Precompute played tile counts per pip (each suit 0..6 appears on 7 tiles total in double-six)
        int[] playedPerPip = new int[7];
        int playedPipsTotal = 0;
        foreach (GameMove hist in game.MoveHistory.MoveHistory)
        {
            playedPipsTotal += hist.Domino.SumOfSides();
            playedPerPip[hist.Domino.Side1]++;
            if (!hist.Domino.IsDouble())
            {
                playedPerPip[hist.Domino.Side2]++;
            }
        }

        // Precompute bot's hand counts per pip & total pips
        int[] botHandPerPip = new int[7];
        int botHandPipTotal = 0;
        foreach (Domino tile in bot.Hand)
        {
            botHandPipTotal += tile.SumOfSides();
            botHandPerPip[tile.Side1]++;
            if (!tile.IsDouble())
            {
                botHandPerPip[tile.Side2]++;
            }
        }

        GamePlayer? partner = game.IsTeam2v2 ? game.GetPartner(bot) : null;
        GamePlayer nextPlayer = game.PeekNextPlayer();
        List<GamePlayer> opponents = game.Players
            .Where(p => p.Id != bot.Id && (partner is null || p.Id != partner.Id))
            .ToList();

        bool anyOpponentLow = opponents.Any(p => p.Hand.Count <= 2);
        double oppPressureMult = anyOpponentLow ? 1.55 : 1.0;

        BotTableMemory memory = game.BotMemory;
        BotTableMemory.PlayerLastPlaySignal? partnerLastPlay = partner is not null ? memory.GetLastPlay(partner.Id) : null;
        bool partnerPlayedRecently = partnerLastPlay.HasValue && (memory.CurrentMoveCounter - partnerLastPlay.Value.MoveIndex) <= 3;

        int totalOtherTiles = game.Players.Where(p => p.Id != bot.Id).Sum(p => p.Hand.Count) + game.Stack.TotalRemainingTiles();
        int totalAccountedTiles = game.MoveHistory.MoveHistory.Count + bot.Hand.Count + totalOtherTiles;

        GameMove bestMove = legalMoves[0];
        double bestScore = double.NegativeInfinity;

        foreach (GameMove move in legalMoves)
        {
            double score = ScoreCandidateMove(
                game,
                bot,
                move,
                curEnd0,
                curEnd1,
                playedPerPip,
                playedPipsTotal,
                botHandPerPip,
                botHandPipTotal,
                partner,
                partnerLastPlay,
                partnerPlayedRecently,
                nextPlayer,
                opponents,
                oppPressureMult,
                totalOtherTiles,
                totalAccountedTiles,
                memory);

            if (score > bestScore)
            {
                bestScore = score;
                bestMove = move;
            }
        }

        return bestMove;
    }

    private static double ScoreCandidateMove(
        Game game,
        GamePlayer bot,
        GameMove move,
        int curEnd0,
        int curEnd1,
        int[] playedPerPip,
        int playedPipsTotal,
        int[] botHandPerPip,
        int botHandPipTotal,
        GamePlayer? partner,
        BotTableMemory.PlayerLastPlaySignal? partnerLastPlay,
        bool partnerPlayedRecently,
        GamePlayer nextPlayer,
        List<GamePlayer> opponents,
        double oppPressureMult,
        int totalOtherTiles,
        int totalAccountedTiles,
        BotTableMemory memory)
    {
        Domino domino = move.Domino;
        int pipSum = domino.SumOfSides();
        bool isDouble = domino.IsDouble();

        int innerPip = move.InnerPip ?? (domino.Side1 == curEnd0 || domino.Side1 == curEnd1 ? domino.Side1 : domino.Side2);
        int outerPip = move.OuterPip ?? (domino.Side1 == innerPip ? domino.Side2 : domino.Side1);
        int branchSide = move.BranchSide ?? (innerPip == curEnd0 ? 0 : 1);
        int otherEnd = branchSide == 0 ? curEnd1 : curEnd0;

        // Remaining bot hand stats after playing this domino
        int botPipsAfter = botHandPipTotal - pipSum;
        int botTilesAfter = bot.Hand.Count - 1;

        int ownOuterAfter = CountPipRemaining(bot.Hand, domino, outerPip);
        int ownOtherAfter = outerPip == otherEnd ? ownOuterAfter : CountPipRemaining(bot.Hand, domino, otherEnd);
        int ownPlayableAfter = CountPlayableRemaining(bot.Hand, domino, outerPip, otherEnd);

        // Unseen tiles of outerPip and otherEnd outside board and outside bot's hand
        int unseenOuter = ComputeUnseenSuitCount(playedPerPip, botHandPerPip, domino, outerPip);
        int unseenOther = outerPip == otherEnd
            ? unseenOuter
            : ComputeUnseenSuitCount(playedPerPip, botHandPerPip, domino, otherEnd);

        double score = 0.0;

        // ==================== 1. IMMEDIATE DOMINO OUT & KEY / CAPICÚ ====================
        if (botTilesAfter == 0)
        {
            score += 1000.0;
            if (!isDouble && ((curEnd0 == domino.Side1 && curEnd1 == domino.Side2) || (curEnd0 == domino.Side2 && curEnd1 == domino.Side1)))
            {
                if (unseenOuter == 0 && unseenOther == 0)
                {
                    score += 200.0; // Natural Key / Capicú (+2 wins!)
                }
            }
            return score;
        }

        // ==================== 2. BOARD LOCK (TRANCANDO / CERRADO) EVALUATION ====================
        bool boardLocksImmediately = IsBoardLockedAfterMove(game, opponents, partner, outerPip, otherEnd, unseenOuter, unseenOther, ownPlayableAfter, memory);
        if (boardLocksImmediately)
        {
            bool teamFavoredToWinLock = IsBotTeamFavoredInLock(
                game,
                bot,
                partner,
                opponents,
                botPipsAfter,
                playedPipsTotal + pipSum,
                totalOtherTiles,
                totalAccountedTiles);

            // An immediate lock ends the hand right now — future-turn partner/opponent/continuity heuristics no longer apply.
            // Strongly avoid self-losing locks; decisively take winning locks when our team holds the lower pip count!
            return teamFavoredToWinLock
                ? (120.0 - botPipsAfter * 0.5)
                : (-150.0 - botPipsAfter * 0.5);
        }

        // ==================== 3. 2v2 PARTNER ("PADNA") PROTECTION & SUPPORT ====================
        if (partner is not null)
        {
            double partnerUrgency = partner.Hand.Count <= 2 ? 1.55 : (partner.Hand.Count <= 3 ? 1.2 : 1.0);

            // A) Protect the open end partner most recently played/set up
            if (partnerPlayedRecently && partnerLastPlay.HasValue)
            {
                int partnerEndPip = partnerLastPlay.Value.OuterPip;
                bool partnerEndStillOpenOnOther = otherEnd == partnerEndPip;
                bool killingPartnersEnd = innerPip == partnerEndPip && outerPip != partnerEndPip && !partnerEndStillOpenOnOther;

                if (killingPartnersEnd)
                {
                    // Avoid blocking/killing an open board end that partner recently played!
                    score -= 22.0 * partnerUrgency;
                }
                else if (partnerEndStillOpenOnOther || (innerPip == partnerEndPip && outerPip == partnerEndPip))
                {
                    // Preserved partner's open end!
                    score += 13.0 * partnerUrgency;
                }
            }

            // B) Prioritize leaving open pip values partner has signaled strength in
            double partnerOuterStrength = memory.GetSignaledStrength(partner.Id, outerPip);
            if (partnerOuterStrength > 0.0)
            {
                score += 9.5 * Math.Min(2.5, partnerOuterStrength) * partnerUrgency;
            }

            double partnerInnerStrength = memory.GetSignaledStrength(partner.Id, innerPip);
            if (partnerInnerStrength >= 1.0 && outerPip != innerPip && otherEnd != innerPip)
            {
                score -= 8.0 * Math.Min(2.0, partnerInnerStrength) * partnerUrgency;
            }

            // C) Respect partner's known voids (suits partner passed on)
            bool partnerVoidOnOuter = memory.IsKnownVoid(partner.Id, outerPip);
            bool partnerVoidOnOther = memory.IsKnownVoid(partner.Id, otherEnd);
            bool partnerVoidOnInner = memory.IsKnownVoid(partner.Id, innerPip);

            if (partnerVoidOnOuter && partnerVoidOnOther)
            {
                // Leaving BOTH open ends dead for our partner is disastrous unless we are about to go out solo
                score -= botTilesAfter <= 1 ? 4.0 : 24.0 * partnerUrgency;
            }
            else if (partnerVoidOnOuter)
            {
                score -= 8.5 * partnerUrgency;
            }

            // Rescue bonus: covering an end our partner previously passed on and opening a fresh playable suit!
            if (partnerVoidOnInner && !partnerVoidOnOuter)
            {
                score += 12.5 * partnerUrgency;
            }
        }

        // ==================== 4. OPPONENT PRESSURE & END CONTROL ====================
        foreach (GamePlayer opp in opponents)
        {
            bool isImmediateNext = opp.Id == nextPlayer.Id;
            bool oppVoidOuter = memory.IsKnownVoid(opp.Id, outerPip);
            bool oppVoidOther = memory.IsKnownVoid(opp.Id, otherEnd);

            if (oppVoidOuter)
            {
                score += (isImmediateNext ? 14.0 : 6.5) * oppPressureMult;
            }

            if (isImmediateNext && oppVoidOuter && oppVoidOther)
            {
                // Guaranteed forced pass or boneyard draw for the next opponent!
                score += 17.0 * oppPressureMult;
            }

            // Avoid feeding the immediate next opponent's signaled strong suit
            if (isImmediateNext)
            {
                double nextOppStrengthOuter = memory.GetSignaledStrength(opp.Id, outerPip);
                if (nextOppStrengthOuter > 0.0)
                {
                    score -= 6.0 * Math.Min(2.0, nextOppStrengthOuter) * oppPressureMult;
                }

                // Reward killing an end the immediate next opponent signaled strength in
                double nextOppStrengthInner = memory.GetSignaledStrength(opp.Id, innerPip);
                if (nextOppStrengthInner >= 1.0 && outerPip != innerPip)
                {
                    score += 6.5 * oppPressureMult;
                }
            }
        }

        // ==================== 5. HEAVY PIP DUMPING & DOUBLE CONTROL ====================
        // Shed heavy pips early when safe
        score += pipSum * 2.15;

        if (isDouble)
        {
            // High uncovered doubles are prime trapped-double liabilities; shed them proactively
            score += ownOuterAfter == 0
                ? (10.0 + domino.Side1 * 1.15)
                : (5.2 + domino.Side1 * 0.65);
        }
        else
        {
            // Avoid stranding an unplayed double in our own hand by spending its last cover tile
            bool skippedSelf = false;
            foreach (Domino remaining in bot.Hand)
            {
                if (!skippedSelf && remaining.Side1 == domino.Side1 && remaining.Side2 == domino.Side2)
                {
                    skippedSelf = true;
                    continue;
                }
                if (!remaining.IsDouble()) continue;
                int dblPip = remaining.Side1;
                if (domino.Side1 == dblPip || domino.Side2 == dblPip)
                {
                    int remainingCoverForDouble = CountPipRemaining(bot.Hand, domino, dblPip) - 1; // exclude the double itself
                    if (remainingCoverForDouble <= 0 && outerPip != dblPip && otherEnd != dblPip)
                    {
                        score -= 7.5 + dblPip * 0.85;
                    }
                }
            }
        }

        // ==================== 6. SELF-CONTINUITY, SUIT CONTROL & DIVERSITY ====================
        score += ownPlayableAfter * 3.1;
        score += ownOuterAfter * 2.0;

        if (ownPlayableAfter == 0)
        {
            // Leaving ourselves with zero follow-ups is risky (less severe if partner is at 1 tile and we just fed them)
            bool settingUpPartnerFinish = partner is not null && partner.Hand.Count == 1 && !memory.IsKnownVoid(partner.Id, outerPip);
            score -= settingUpPartnerFinish ? 2.5 : 9.5;
        }

        // Suit scarcity control: holding remaining tiles of an almost-exhausted suit lets us dictate the board
        if (unseenOuter <= 2 && ownOuterAfter > 0)
        {
            score += 4.5;
        }

        // Keep remaining pip diversity for flexibility
        score += CountDistinctPipsRemaining(bot.Hand, domino) * 1.15;

        // Slight tie-breaker preferring straight continuation orientations
        if (move.Orientation is Orientation.HorizontalLeft or Orientation.HorizontalRight or Orientation.PerpendicularVerticalFromLeft or Orientation.PerpendicularVerticalFromRight)
        {
            score += 0.05;
        }

        return score;
    }

    private static bool IsBoardLockedAfterMove(
        Game game,
        List<GamePlayer> opponents,
        GamePlayer? partner,
        int outerPip,
        int otherEnd,
        int unseenOuter,
        int unseenOther,
        int ownPlayableAfter,
        BotTableMemory memory)
    {
        if (!game.Stack.IsEmpty())
        {
            return false;
        }

        // Exact card-count lock: 0 tiles of outerPip and 0 tiles of otherEnd exist in ANY hand (including bot's)
        if (ownPlayableAfter == 0 && unseenOuter == 0 && unseenOther == 0)
        {
            return true;
        }

        // Void-inferred lock: bot has no plays on resulting ends AND every other player is known void on both ends
        if (ownPlayableAfter == 0)
        {
            bool allOppsVoid = opponents.All(o => memory.IsKnownVoid(o.Id, outerPip) && memory.IsKnownVoid(o.Id, otherEnd));
            bool partnerVoid = partner is null || (memory.IsKnownVoid(partner.Id, outerPip) && memory.IsKnownVoid(partner.Id, otherEnd));
            if (allOppsVoid && partnerVoid)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsBotTeamFavoredInLock(
        Game game,
        GamePlayer bot,
        GamePlayer? partner,
        List<GamePlayer> opponents,
        int botPipsAfter,
        int totalPlayedPipsAfterMove,
        int totalOtherTiles,
        int totalAccountedTiles)
    {
        // If all 28 tiles are accounted for (normal full-deck hand), use exact card-counting for unseen average pip!
        double avgUnseenPip;
        if (totalAccountedTiles == TotalDoubleSixDeckTiles && totalOtherTiles > 0)
        {
            int remainingUnseenPips = Math.Max(0, TotalDoubleSixDeckPips - totalPlayedPipsAfterMove - botPipsAfter);
            avgUnseenPip = (double)remainingUnseenPips / totalOtherTiles;
        }
        else
        {
            avgUnseenPip = AverageDoubleSixTilePips;
        }

        double partnerEstPips = partner is not null ? partner.Hand.Count * avgUnseenPip : 0.0;
        double botTeamEstPips = botPipsAfter + partnerEstPips;
        int oppTotalTiles = opponents.Sum(o => o.Hand.Count);
        double oppTeamEstPips = oppTotalTiles * avgUnseenPip;

        int minOppTiles = opponents.Count > 0 ? opponents.Min(o => o.Hand.Count) : 0;
        double minOppEstPips = minOppTiles * avgUnseenPip;

        if (game.IsTeam2v2 && partner is not null)
        {
            // In 2v2, team must hold lower estimated pip count AND either bot or partner has a competitive low hand
            bool teamLowerTotal = botTeamEstPips < oppTeamEstPips - 1.0;
            bool individualCompetitive = botPipsAfter <= minOppEstPips || partner.Hand.Count < minOppTiles;
            return teamLowerTotal && individualCompetitive;
        }

        // Cut-Throat / 1v1: bot's own remaining pips must clearly beat the lowest opponent estimate
        return botPipsAfter < minOppEstPips - 1.0;
    }

    private static int ComputeUnseenSuitCount(int[] playedPerPip, int[] botHandPerPip, Domino playedNow, int pip)
    {
        int onBoardBefore = playedPerPip[pip];
        int inBotHandBefore = botHandPerPip[pip];
        // Note: playedNow is already counted in botHandPerPip, so onBoardBefore + inBotHandBefore is total known tiles of this pip!
        return Math.Max(0, 7 - onBoardBefore - inBotHandBefore);
    }

    private static int CountPipRemaining(List<Domino> hand, Domino played, int pip)
    {
        int count = 0;
        bool skipped = false;
        foreach (Domino d in hand)
        {
            if (!skipped && d.Side1 == played.Side1 && d.Side2 == played.Side2)
            {
                skipped = true;
                continue;
            }
            if (d.Side1 == pip || d.Side2 == pip) count++;
        }
        return count;
    }

    private static int CountPlayableRemaining(List<Domino> hand, Domino played, int endA, int endB)
    {
        int count = 0;
        bool skipped = false;
        foreach (Domino d in hand)
        {
            if (!skipped && d.Side1 == played.Side1 && d.Side2 == played.Side2)
            {
                skipped = true;
                continue;
            }
            if (d.Side1 == endA || d.Side2 == endA || d.Side1 == endB || d.Side2 == endB)
            {
                count++;
            }
        }
        return count;
    }

    private static int CountDistinctPipsRemaining(List<Domino> hand, Domino played)
    {
        int mask = 0;
        bool skipped = false;
        foreach (Domino d in hand)
        {
            if (!skipped && d.Side1 == played.Side1 && d.Side2 == played.Side2)
            {
                skipped = true;
                continue;
            }
            mask |= 1 << d.Side1;
            mask |= 1 << d.Side2;
        }
        return System.Numerics.BitOperations.PopCount((uint)mask);
    }
}
