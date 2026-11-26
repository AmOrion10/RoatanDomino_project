using System.Collections.Generic;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby
{
    public class LobbyReadyPromptDto
    {
        [JsonProperty(PropertyName = "lid")]
        public int LobbyId { get; set; }

        [JsonProperty(PropertyName = "m")]
        public string Message { get; set; }

        [JsonProperty(PropertyName = "uids")]
        public List<long> UnreadyPlayerIds { get; set; } = new List<long>();

        [JsonProperty(PropertyName = "unames")]
        public List<string> UnreadyPlayerNames { get; set; } = new List<string>();

        [JsonProperty(PropertyName = "by")]
        public long RequestedByPlayerId { get; set; }

        [JsonProperty(PropertyName = "byn")]
        public string RequestedByName { get; set; }
    }
}
