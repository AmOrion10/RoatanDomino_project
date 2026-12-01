using System;
using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Enums;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class HandDto
    {
        [JsonProperty(PropertyName = "d")]
        public List<DominoDto> Dominoes { get; set; } = new List<DominoDto>();

        [JsonProperty(PropertyName = "mid", NullValueHandling = NullValueHandling.Ignore)]
        public int? MatchId { get; set; }

        [JsonProperty(PropertyName = "lid", NullValueHandling = NullValueHandling.Ignore)]
        public int? LobbyId { get; set; }

        [JsonProperty(PropertyName = "rtok", NullValueHandling = NullValueHandling.Ignore)]
        public string ReconnectToken { get; set; }

        [JsonProperty(PropertyName = "sv", NullValueHandling = NullValueHandling.Ignore)]
        public long StateVersion { get; set; }

        [JsonProperty(PropertyName = "hn", NullValueHandling = NullValueHandling.Ignore)]
        public int HandNumber { get; set; }

        [JsonProperty(PropertyName = "dpr", NullValueHandling = NullValueHandling.Ignore)]
        public int DealPresentationRemainingMs { get; set; }

        [JsonProperty(PropertyName = "pd", NullValueHandling = NullValueHandling.Ignore)]
        public int PresentationDelayMs { get; set; }

        [JsonProperty(PropertyName = "rst", NullValueHandling = NullValueHandling.Ignore)]
        public DateTime? RoundStartTimestampUtc { get; set; }

        [JsonProperty(PropertyName = "rts", NullValueHandling = NullValueHandling.Ignore)]
        public RoatanTableStyle RoatanTableStyle { get; set; } = RoatanTableStyle.Horizontal;
    }
}
