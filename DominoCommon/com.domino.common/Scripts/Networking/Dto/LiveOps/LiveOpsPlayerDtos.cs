using System;
using System.Collections.Generic;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps
{
    [Serializable]
    public class PlayerEntitlementsDto
    {
        public long UserId { get; set; }
        public bool IsPremium { get; set; }
        public List<string> UnlockedThemes { get; set; } = new List<string>();
        public bool IsBanned { get; set; }
        public string BanReason { get; set; }
    }

    [Serializable]
    public class PlayerConfigResponseDto
    {
        public LiveOpsConfigDto Config { get; set; } = new LiveOpsConfigDto();
        public PlayerEntitlementsDto Entitlements { get; set; } = new PlayerEntitlementsDto();
    }

    [Serializable]
    public class UpdatePlayerEntitlementsDto
    {
        public bool IsPremium { get; set; }
        public List<string> UnlockedThemes { get; set; } = new List<string>();
    }

    [Serializable]
    public class AdminBanPlayerDto
    {
        public string Reason { get; set; } = string.Empty;
        public int? DurationHours { get; set; }
    }

    [Serializable]
    public class AdminPlayerSummaryDto
    {
        public long Id { get; set; }
        public string Login { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public int Elo { get; set; }
        public int Wins { get; set; }
        public int Losses { get; set; }
        public bool IsPremium { get; set; }
        public List<string> UnlockedThemes { get; set; } = new List<string>();
        public bool IsBanned { get; set; }
        public string BanReason { get; set; }
        public string BanExpiresAtUtc { get; set; }
    }
}
