using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class PlayerRankingsDto
    {
        [JsonProperty(PropertyName = "i")]
        public long Id { get; set; }

        [JsonProperty(PropertyName = "r")]
        public int Rank { get; set; }

        [JsonProperty(PropertyName = "g")]
        public int Gain { get; set; }

        [JsonProperty(PropertyName = "nm", NullValueHandling = NullValueHandling.Ignore)]
        public string Name { get; set; }

        [JsonProperty(PropertyName = "tm", NullValueHandling = NullValueHandling.Ignore)]
        public int? TeamId { get; set; }

        [JsonProperty(PropertyName = "tc", NullValueHandling = NullValueHandling.Ignore)]
        public int? RemainingTiles { get; set; }

        [JsonProperty(PropertyName = "pp", NullValueHandling = NullValueHandling.Ignore)]
        public int? RemainingPips { get; set; }

        [JsonProperty(PropertyName = "sc", NullValueHandling = NullValueHandling.Ignore)]
        public int? MatchScore { get; set; }
    }
}
