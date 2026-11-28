using System;

namespace DominoCommon.com.domino.common.Scripts.Enums
{
    public enum BotSpeedMode
    {
        Fast = 0,
        Natural = 1,
        Relaxed = 2
    }

    public static class MatchTimingConfig
    {
        public const int DefaultServerTurnTimerSeconds = 10;
        public const int DefaultClientTurnTimerSeconds = 15;
        public const int DefaultAutoSkipSeconds = 5;
        public const int TimerStepSeconds = 5;
        public const int MinOfflineTurnTimerSeconds = 0;
        public const int MinOnlineTurnTimerSeconds = 5;
        public const int MaxTurnTimerSeconds = 60;
        public const int MinAutoSkipSeconds = 0;
        public const int MaxAutoSkipSeconds = 30;
        public const BotSpeedMode DefaultBotSpeedMode = BotSpeedMode.Natural;
        public const BotSpeedMode DefaultOnlineBotSpeedMode = BotSpeedMode.Relaxed;

        public static int NormalizeOfflineTurnTimer(int? seconds, int fallback = DefaultClientTurnTimerSeconds)
        {
            if (!seconds.HasValue) return SnapToStep(fallback, MinOfflineTurnTimerSeconds, MaxTurnTimerSeconds, TimerStepSeconds);
            return SnapToStep(seconds.Value, MinOfflineTurnTimerSeconds, MaxTurnTimerSeconds, TimerStepSeconds);
        }

        public static int NormalizeOnlineTurnTimer(int? seconds, int fallback = DefaultServerTurnTimerSeconds)
        {
            if (!seconds.HasValue) return SnapToStep(fallback, MinOnlineTurnTimerSeconds, MaxTurnTimerSeconds, TimerStepSeconds);
            return SnapToStep(seconds.Value, MinOnlineTurnTimerSeconds, MaxTurnTimerSeconds, TimerStepSeconds);
        }

        public static int NormalizeAutoSkipSeconds(int? seconds, int fallback = DefaultAutoSkipSeconds)
        {
            if (!seconds.HasValue) return SnapToStep(fallback, MinAutoSkipSeconds, MaxAutoSkipSeconds, TimerStepSeconds);
            return SnapToStep(seconds.Value, MinAutoSkipSeconds, MaxAutoSkipSeconds, TimerStepSeconds);
        }

        public static BotSpeedMode NormalizeBotSpeed(BotSpeedMode? mode, BotSpeedMode fallback = DefaultBotSpeedMode)
        {
            if (!mode.HasValue) return fallback;
            switch (mode.Value)
            {
                case BotSpeedMode.Fast:
                case BotSpeedMode.Natural:
                case BotSpeedMode.Relaxed:
                    return mode.Value;
                default:
                    return fallback;
            }
        }

        public static void GetBotDelayBounds(BotSpeedMode mode, out double minSeconds, out double maxSeconds)
        {
            switch (mode)
            {
                case BotSpeedMode.Fast:
                    minSeconds = 0.5;
                    maxSeconds = 0.9;
                    break;
                case BotSpeedMode.Relaxed:
                    minSeconds = 2.2;
                    maxSeconds = 3.5;
                    break;
                case BotSpeedMode.Natural:
                default:
                    minSeconds = 1.1;
                    maxSeconds = 2.2;
                    break;
            }
        }

        /// <summary>
        /// Computes a natural human-like bot think delay within the selected tier's bounds:
        /// forced single-option moves (playableCount &lt;= 1) stay near the lower bound,
        /// while multi-option turns scale smoothly across the range with jitter.
        /// </summary>
        public static double ComputeBotThinkDelaySeconds(BotSpeedMode mode, int playableCount, double unitRandom01)
        {
            GetBotDelayBounds(mode, out double minSec, out double maxSec);
            double span = maxSec - minSec;
            double r = unitRandom01 < 0.0 ? 0.0 : (unitRandom01 > 1.0 ? 1.0 : unitRandom01);

            if (playableCount <= 1)
            {
                return minSec + span * (0.05 + 0.18 * r);
            }

            int extraChoices = playableCount - 2;
            if (extraChoices > 4) extraChoices = 4;
            double baseFraction = 0.25 + extraChoices * 0.08;
            double fraction = baseFraction + r * (1.0 - baseFraction);
            if (fraction > 1.0) fraction = 1.0;
            return minSec + span * fraction;
        }

        public static int SnapToStep(int value, int min, int max, int step)
        {
            if (value <= min) return min;
            if (value >= max) return max;
            int offset = value - min;
            int snapped = min + ((int)Math.Round((double)offset / step) * step);
            if (snapped < min) return min;
            if (snapped > max) return max;
            return snapped;
        }
    }
}
