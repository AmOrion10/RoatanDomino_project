using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

namespace Application.Interfaces;

public interface ILiveOpsConfigService
{
    Task<LiveOpsConfigDto> GetConfigAsync(CancellationToken cancellationToken = default);
    LiveOpsConfigDto? TryGetCachedConfig();
    Task<LiveOpsConfigDto> UpdateConfigAsync(LiveOpsConfigDto updatedConfig, string updatedBy = "admin", CancellationToken cancellationToken = default);
    void InvalidateCache();

    Task<PlayerEntitlementsDto> GetPlayerEntitlementsAsync(long userId, CancellationToken cancellationToken = default);
    Task<List<AdminPlayerSummaryDto>> SearchPlayersAsync(string? query, int limit = 50, CancellationToken cancellationToken = default);
    Task<PlayerEntitlementsDto?> UpdatePlayerEntitlementsAsync(long userId, UpdatePlayerEntitlementsDto dto, CancellationToken cancellationToken = default);
    Task<bool> BanPlayerAsync(long userId, AdminBanPlayerDto dto, CancellationToken cancellationToken = default);
    Task<bool> UnbanPlayerAsync(long userId, CancellationToken cancellationToken = default);
    Task<bool> IsPlayerBannedAsync(long userId, CancellationToken cancellationToken = default);
}
