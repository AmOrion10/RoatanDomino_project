using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Enums;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class EndGameDto
    {
        [JsonProperty(PropertyName = "n")]
        public bool NormalFinish { get; set; }

        [JsonProperty(PropertyName = "r")]
        public List<PlayerRankingsDto> Rankings { get; set; }

        [JsonProperty(PropertyName = "brk", NullValueHandling = NullValueHandling.Ignore)]
        public bool? BreakTriggered { get; set; }

        [JsonProperty(PropertyName = "mo", NullValueHandling = NullValueHandling.Ignore)]
        public bool? MatchOver { get; set; }

        [JsonProperty(PropertyName = "act", NullValueHandling = NullValueHandling.Ignore)]
        public List<PostHandAction> AvailableActions { get; set; }

        [JsonProperty(PropertyName = "key", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsKeyWin { get; set; }

        [JsonProperty(PropertyName = "pts", NullValueHandling = NullValueHandling.Ignore)]
        public int? PointsAwarded { get; set; }

        [JsonProperty(PropertyName = "elo", NullValueHandling = NullValueHandling.Ignore)]
        public MatchEloBreakdownDto EloBreakdown { get; set; }

        [JsonProperty(PropertyName = "fr", NullValueHandling = NullValueHandling.Ignore)]
        public string ForfeitReason { get; set; }

        [JsonProperty(PropertyName = "wt", NullValueHandling = NullValueHandling.Ignore)]
        public int? WinningTeamId { get; set; }

        [JsonProperty(PropertyName = "hn", NullValueHandling = NullValueHandling.Ignore)]
        public int? HandNumber { get; set; }

        [JsonProperty(PropertyName = "tw", NullValueHandling = NullValueHandling.Ignore)]
        public int? TargetWins { get; set; }

        [JsonProperty(PropertyName = "dr", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsDraw { get; set; }

        [JsonProperty(PropertyName = "t2", NullValueHandling = NullValueHandling.Ignore)]
        public bool? IsTeam2v2 { get; set; }

        [JsonProperty(PropertyName = "wid", NullValueHandling = NullValueHandling.Ignore)]
        public long? WinnerPlayerId { get; set; }

        [JsonProperty(PropertyName = "ts", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<int, int> TeamScores { get; set; }

        [JsonProperty(PropertyName = "ps", NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<long, int> PlayerScores { get; set; }
    }
}
