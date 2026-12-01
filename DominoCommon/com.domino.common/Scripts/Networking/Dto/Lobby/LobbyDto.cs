using System;
using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Enums;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby
{
    public class LobbyDto
    {
        [JsonProperty(PropertyName = "i")]
        public int Id { get; set; }

        [JsonProperty(PropertyName = "c")]
        public PlayerDto Creator { get; set; }

        [JsonProperty(PropertyName = "p")]
        public List<PlayerDto> Players { get; set; } = new List<PlayerDto>();

        [JsonProperty(PropertyName = "n")]
        public string Name { get; set; }

        [JsonProperty(PropertyName = "m")]
        public int MaxNumberOfPlayer { get; set; }

        [JsonProperty(PropertyName = "ip")]
        public bool IsPublic { get; set; }

        [JsonProperty(PropertyName = "r")]
        public bool Ranked { get; set; }

        [JsonProperty(PropertyName = "co")]
        public string Code { get; set; } // Can be null

        [JsonProperty(PropertyName = "ts", NullValueHandling = NullValueHandling.Ignore)]
        public TableStyle? TableStyle { get; set; }

        [JsonProperty(PropertyName = "mf", NullValueHandling = NullValueHandling.Ignore)]
        public MatchFormat? MatchFormat { get; set; }

        [JsonProperty(PropertyName = "oop", NullValueHandling = NullValueHandling.Ignore)]
        public bool? OneOnePlayoff { get; set; }

        [JsonProperty(PropertyName = "tts", NullValueHandling = NullValueHandling.Ignore)]
        public int? TurnTimerSeconds { get; set; }

        [JsonProperty(PropertyName = "ass", NullValueHandling = NullValueHandling.Ignore)]
        public int? AutoSkipSeconds { get; set; }

        [JsonProperty(PropertyName = "bsm", NullValueHandling = NullValueHandling.Ignore)]
        public BotSpeedMode? BotSpeedMode { get; set; }

        [JsonProperty(PropertyName = "s", NullValueHandling = NullValueHandling.Ignore)]
        public List<LobbySeatDto> Seats { get; set; } = new List<LobbySeatDto>();

        [JsonProperty(PropertyName = "ht", NullValueHandling = NullValueHandling.Ignore)]
        public bool IsHouseTable { get; set; }

        [JsonProperty(PropertyName = "tc", NullValueHandling = NullValueHandling.Ignore)]
        public bool IsTeamChallenge { get; set; }

        [JsonProperty(PropertyName = "tai", NullValueHandling = NullValueHandling.Ignore)]
        public long? TeamAId { get; set; }

        [JsonProperty(PropertyName = "tan", NullValueHandling = NullValueHandling.Ignore)]
        public string TeamAName { get; set; }

        [JsonProperty(PropertyName = "tbi", NullValueHandling = NullValueHandling.Ignore)]
        public long? TeamBId { get; set; }

        [JsonProperty(PropertyName = "tbn", NullValueHandling = NullValueHandling.Ignore)]
        public string TeamBName { get; set; }

        [JsonProperty(PropertyName = "inpg", NullValueHandling = NullValueHandling.Ignore)]
        public bool IsInProgress { get; set; }

        [JsonProperty(PropertyName = "sc", NullValueHandling = NullValueHandling.Ignore)]
        public int SpectatorCount { get; set; }

        [JsonProperty(PropertyName = "rfh", NullValueHandling = NullValueHandling.Ignore)]
        public bool RequireFullHumanSquad { get; set; }

        [JsonProperty(PropertyName = "pdl", NullValueHandling = NullValueHandling.Ignore)]
        public DateTime? PlayDeadlineUtc { get; set; }

        [JsonProperty(PropertyName = "ahr", NullValueHandling = NullValueHandling.Ignore)]
        public bool AllHumansReady { get; set; }

        [JsonProperty(PropertyName = "uhi", NullValueHandling = NullValueHandling.Ignore)]
        public List<long> UnreadyHumanIds { get; set; } = new List<long>();

        [JsonProperty(PropertyName = "uhn", NullValueHandling = NullValueHandling.Ignore)]
        public List<string> UnreadyHumanNames { get; set; } = new List<string>();

        [JsonProperty(PropertyName = "sv", NullValueHandling = NullValueHandling.Ignore)]
        public long StateVersion { get; set; }

        [JsonProperty(PropertyName = "rts", NullValueHandling = NullValueHandling.Ignore)]
        public RoatanTableStyle RoatanTableStyle { get; set; } = RoatanTableStyle.Horizontal;
    }
}
