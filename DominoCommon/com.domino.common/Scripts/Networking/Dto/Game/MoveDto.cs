using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class MoveDto
    {
        [JsonProperty(PropertyName = "d")]
        public DominoDto Domino { get; set; }

        [JsonProperty(PropertyName = "r")]
        public int Row { get; set; }

        [JsonProperty(PropertyName = "c")]
        public int Col { get; set; }

        [JsonProperty(PropertyName = "o")]
        public Orientation Orientation { get; set; }

        [JsonProperty(PropertyName = "p")]
        public long PlayerId { get; set; }

        [JsonProperty(PropertyName = "ip", NullValueHandling = NullValueHandling.Ignore)]
        public int? InnerPip { get; set; }

        [JsonProperty(PropertyName = "op", NullValueHandling = NullValueHandling.Ignore)]
        public int? OuterPip { get; set; }

        [JsonProperty(PropertyName = "bs", NullValueHandling = NullValueHandling.Ignore)]
        public int? BranchSide { get; set; }

        [JsonProperty(PropertyName = "sl", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool IsSlam { get; set; }
    }
}
