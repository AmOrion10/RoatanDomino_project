using DominoCommon.com.domino.common.Scripts.Enums;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby
{
    public class LobbySettingsUpdateDto
    {
        [JsonProperty(PropertyName = "lid", NullValueHandling = NullValueHandling.Ignore)]
        public int LobbyId { get; set; }

        [JsonProperty(PropertyName = "rts")]
        public RoatanTableStyle TableStyle { get; set; } = RoatanTableStyle.Horizontal;
    }
}
