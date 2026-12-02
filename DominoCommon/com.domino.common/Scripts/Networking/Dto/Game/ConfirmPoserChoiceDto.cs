using DominoCommon.com.domino.common.Scripts.Enums;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class ConfirmPoserChoiceDto
    {
        [JsonProperty(PropertyName = "mid")]
        public int MatchId { get; set; }

        [JsonProperty(PropertyName = "ch")]
        public PoserChoice Choice { get; set; }
    }
}
