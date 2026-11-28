using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.User
{
    public class GuestLoginDto
    {
        [JsonProperty(PropertyName = "cv", NullValueHandling = NullValueHandling.Ignore)]
        public string ClientVersion { get; set; }
    }
}
