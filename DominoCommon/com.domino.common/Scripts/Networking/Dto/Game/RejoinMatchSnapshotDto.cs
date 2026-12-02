using System;
using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;

using Newtonsoft.Json;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.Game
{
    public class RejoinMatchSnapshotDto
    {
        [JsonProperty(PropertyName = "mid")]
        public int MatchId { get; set; }

        [JsonProperty(PropertyName = "lid")]
        public int LobbyId { get; set; }

        [JsonProperty(PropertyName = "pid")]
        public long PlayerId { get; set; }

        [JsonProperty(PropertyName = "tok")]
        public string ReconnectToken { get; set; }

        [JsonProperty(PropertyName = "atok")]
        public string AuthToken { get; set; }

        [JsonProperty(PropertyName = "usr")]
        public UserDto User { get; set; }

        [JsonProperty(PropertyName = "ttl")]
        public string MatchTitle { get; set; }

        [JsonProperty(PropertyName = "mf")]
        public MatchFormat MatchFormat { get; set; }

        [JsonProperty(PropertyName = "ts")]
        public TableStyle TableStyle { get; set; }

        [JsonProperty(PropertyName = "oop")]
        public bool OneOnePlayoff { get; set; }

        [JsonProperty(PropertyName = "tts", NullValueHandling = NullValueHandling.Ignore)]
        public int? TurnTimerSeconds { get; set; }

        [JsonProperty(PropertyName = "ass", NullValueHandling = NullValueHandling.Ignore)]
        public int? AutoSkipSeconds { get; set; }

        [JsonProperty(PropertyName = "bsm", NullValueHandling = NullValueHandling.Ignore)]
        public BotSpeedMode? BotSpeedMode { get; set; }

        [JsonProperty(PropertyName = "hn")]
        public int HandNumber { get; set; }

        [JsonProperty(PropertyName = "turn")]
        public long CurrentTurnPlayerId { get; set; }

        [JsonProperty(PropertyName = "tt")]
        public TimerDto TurnTimer { get; set; }

        [JsonProperty(PropertyName = "ap")]
        public bool IsAutoPassTurn { get; set; }

        [JsonProperty(PropertyName = "bm")]
        public List<MoveDto> BoardMoves { get; set; } = new List<MoveDto>();

        [JsonProperty(PropertyName = "h")]
        public List<DominoDto> Hand { get; set; } = new List<DominoDto>();

        [JsonProperty(PropertyName = "pm")]
        public PossibleMovesDto PossibleMoves { get; set; }

        [JsonProperty(PropertyName = "nd")]
        public Dictionary<long, int> NumberOfDominoPerPlayer { get; set; } = new Dictionary<long, int>();

        [JsonProperty(PropertyName = "tsm")]
        public Dictionary<int, int> TeamScores { get; set; } = new Dictionary<int, int>();

        [JsonProperty(PropertyName = "ps")]
        public Dictionary<long, int> PlayerScores { get; set; } = new Dictionary<long, int>();

        [JsonProperty(PropertyName = "pl")]
        public List<PlayerDto> Players { get; set; } = new List<PlayerDto>();

        [JsonProperty(PropertyName = "sv", NullValueHandling = NullValueHandling.Ignore)]
        public long StateVersion { get; set; }

        [JsonProperty(PropertyName = "ol", NullValueHandling = NullValueHandling.Ignore)]
        public int? OpenEndLeft { get; set; }

        [JsonProperty(PropertyName = "or", NullValueHandling = NullValueHandling.Ignore)]
        public int? OpenEndRight { get; set; }

        [JsonProperty(PropertyName = "sc", NullValueHandling = NullValueHandling.Ignore)]
        public int SpectatorCount { get; set; }

        [JsonProperty(PropertyName = "dpr", NullValueHandling = NullValueHandling.Ignore)]
        public int DealPresentationRemainingMs { get; set; }

        [JsonProperty(PropertyName = "pd", NullValueHandling = NullValueHandling.Ignore)]
        public int PresentationDelayMs { get; set; }

        [JsonProperty(PropertyName = "rst", NullValueHandling = NullValueHandling.Ignore)]
        public DateTime? RoundStartTimestampUtc { get; set; }

        [JsonProperty(PropertyName = "rts", NullValueHandling = NullValueHandling.Ignore)]
        public RoatanTableStyle RoatanTableStyle { get; set; } = RoatanTableStyle.Horizontal;

        [JsonProperty(PropertyName = "ph", NullValueHandling = NullValueHandling.Ignore)]
        public MatchPhase? MatchPhase { get; set; }

        [JsonProperty(PropertyName = "pcid", NullValueHandling = NullValueHandling.Ignore)]
        public long? PoserChooserId { get; set; }

        [JsonProperty(PropertyName = "ppid", NullValueHandling = NullValueHandling.Ignore)]
        public long? PartnerCandidateId { get; set; }

        [JsonProperty(PropertyName = "pcsec", NullValueHandling = NullValueHandling.Ignore)]
        public double? ChoosePoserRemainingSeconds { get; set; }

        [JsonProperty(PropertyName = "pcd", NullValueHandling = NullValueHandling.Ignore)]
        public bool? HasDealtForChoosePoser { get; set; }
    }
}
