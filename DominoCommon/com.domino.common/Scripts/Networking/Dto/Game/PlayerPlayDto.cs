using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class PlayerPlayDto
    {
        [JsonProperty(PropertyName = "a")]
        public PlayActionType PlayActionType { get; set; }

        [JsonProperty(PropertyName = "i")]
        public long IdUserPlayed { get; set; }

        [JsonProperty(PropertyName = "m")]
        public MoveDto Moves { get; set; }

        [JsonProperty(PropertyName = "sv", NullValueHandling = NullValueHandling.Ignore)]
        public long StateVersion { get; set; }

        [JsonProperty(PropertyName = "sl", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool IsSlam { get; set; }
    }
}
