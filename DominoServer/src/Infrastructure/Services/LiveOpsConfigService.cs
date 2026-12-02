using System.Text.Json;

using Application.Interfaces;

using Domain;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

using Infrastructure.Database;
using Infrastructure.Database.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Infrastructure.Services;

public class LiveOpsConfigService(
    IServiceScopeFactory scopeFactory,
    ILogger<LiveOpsConfigService>? logger = null) : ILiveOpsConfigService
{
    public static readonly DateTime PermanentBanEndUtc = new(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc);

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly ILogger<LiveOpsConfigService> log = logger ?? NullLogger<LiveOpsConfigService>.Instance;
    private readonly SemaphoreSlim cacheLock = new(1, 1);
    private LiveOpsConfigDto? cachedConfig;

    public LiveOpsConfigDto? TryGetCachedConfig()
    {
        LiveOpsConfigDto? snapshot = Volatile.Read(ref cachedConfig);
        return snapshot is null ? null : CloneConfig(snapshot);
    }

    public void InvalidateCache()
    {
        Volatile.Write(ref cachedConfig, null);
    }

    public async Task<LiveOpsConfigDto> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        LiveOpsConfigDto? fast = Volatile.Read(ref cachedConfig);
        if (fast is not null)
        {
            return CloneConfig(fast);
        }

        await cacheLock.WaitAsync(cancellationToken);
        try
        {
            if (cachedConfig is not null)
            {
                return CloneConfig(cachedConfig);
            }

            using IServiceScope scope = scopeFactory.CreateScope();
            ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            LiveOpsConfigEntity? entity = await db.LiveOpsConfigs
                .OrderByDescending(c => c.ConfigVersion)
                .ThenByDescending(c => c.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (entity is null)
            {
                LiveOpsConfigDto defaults = LiveOpsConfigDto.CreateDefault();
                entity = new LiveOpsConfigEntity
                {
                    ConfigVersion = defaults.ConfigVersion,
                    ConfigJson = SerializeConfig(defaults),
                    UpdatedAtUtc = DateTime.UtcNow,
                    UpdatedBy = "system"
                };
                await db.LiveOpsConfigs.AddAsync(entity, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);

                Volatile.Write(ref cachedConfig, defaults);
                return CloneConfig(defaults);
            }

            LiveOpsConfigDto loaded = DeserializeConfig(entity.ConfigJson, entity.ConfigVersion, entity.UpdatedAtUtc);
            Volatile.Write(ref cachedConfig, loaded);
            return CloneConfig(loaded);
        }
        finally
        {
            cacheLock.Release();
        }
    }

    public async Task<LiveOpsConfigDto> UpdateConfigAsync(
        LiveOpsConfigDto updatedConfig,
        string updatedBy = "admin",
        CancellationToken cancellationToken = default)
    {
        if (updatedConfig is null)
        {
            throw new ArgumentException("LiveOps config payload is required.");
        }

        LiveOpsConfigDto normalized = ValidateAndNormalizeConfig(updatedConfig);

        await cacheLock.WaitAsync(cancellationToken);
        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            LiveOpsConfigEntity? entity = await db.LiveOpsConfigs
                .OrderByDescending(c => c.ConfigVersion)
                .ThenByDescending(c => c.Id)
                .FirstOrDefaultAsync(cancellationToken);

            DateTime now = DateTime.UtcNow;
            int nextVersion = entity is null
                ? Math.Max(1, (cachedConfig?.ConfigVersion ?? 0) + 1)
                : Math.Max(entity.ConfigVersion, cachedConfig?.ConfigVersion ?? 0) + 1;

            normalized.ConfigVersion = nextVersion;
            normalized.UpdatedAtUtc = now.ToString("O");

            string json = SerializeConfig(normalized);
            string actor = string.IsNullOrWhiteSpace(updatedBy) ? "admin" : updatedBy.Trim();
            if (actor.Length > 128) actor = actor[..128];

            if (entity is null)
            {
                entity = new LiveOpsConfigEntity
                {
                    ConfigVersion = nextVersion,
                    ConfigJson = json,
                    UpdatedAtUtc = now,
                    UpdatedBy = actor
                };
                await db.LiveOpsConfigs.AddAsync(entity, cancellationToken);
            }
            else
            {
                entity.ConfigVersion = nextVersion;
                entity.ConfigJson = json;
                entity.UpdatedAtUtc = now;
                entity.UpdatedBy = actor;
            }

            await db.SaveChangesAsync(cancellationToken);
            Volatile.Write(ref cachedConfig, normalized);

            log.LogInformation("LiveOps config updated to version {Version} by {Actor}.", nextVersion, actor);
            return CloneConfig(normalized);
        }
        finally
        {
            cacheLock.Release();
        }
    }

    public async Task<PlayerEntitlementsDto> GetPlayerEntitlementsAsync(long userId, CancellationToken cancellationToken = default)
    {
        if (userId <= 0 || User.IsGuestId(userId))
        {
            return new PlayerEntitlementsDto
            {
                UserId = 0,
                IsPremium = false,
                UnlockedThemes = new List<string>(),
                IsBanned = false
            };
        }

        using IServiceScope scope = scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        UserEntity? user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return new PlayerEntitlementsDto
            {
                UserId = 0,
                IsPremium = false,
                UnlockedThemes = new List<string>(),
                IsBanned = false
            };
        }

        DateTime now = DateTime.UtcNow;
        BanEntity? activeBan = await db.Bans
            .AsNoTracking()
            .Where(b => b.UserId == userId && b.StartBan <= now && b.EndBan > now)
            .OrderByDescending(b => b.EndBan)
            .FirstOrDefaultAsync(cancellationToken);

        return new PlayerEntitlementsDto
        {
            UserId = user.Id,
            IsPremium = user.IsPremium,
            UnlockedThemes = ParseUnlockedItems(user.UnlockedItemsJson),
            IsBanned = activeBan is not null,
            BanReason = activeBan?.Reason
        };
    }

    public async Task<List<AdminPlayerSummaryDto>> SearchPlayersAsync(
        string? query,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        int cappedLimit = Math.Clamp(limit <= 0 ? 50 : limit, 1, 200);
        string? normalizedQuery = string.IsNullOrWhiteSpace(query) ? null : query.Trim().ToLowerInvariant();

        using IServiceScope scope = scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        IQueryable<UserEntity> usersQuery = db.Users.AsNoTracking();
        if (normalizedQuery is not null)
        {
            usersQuery = usersQuery.Where(u =>
                u.Login.ToLower().Contains(normalizedQuery) ||
                u.Email.ToLower().Contains(normalizedQuery));
        }

        List<UserEntity> users = await usersQuery
            .OrderBy(u => u.Id)
            .Take(cappedLimit)
            .ToListAsync(cancellationToken);

        if (users.Count == 0)
        {
            return new List<AdminPlayerSummaryDto>();
        }

        List<long> userIds = users.Select(u => u.Id).ToList();
        DateTime now = DateTime.UtcNow;
        List<BanEntity> activeBans = await db.Bans
            .AsNoTracking()
            .Where(b => userIds.Contains(b.UserId) && b.StartBan <= now && b.EndBan > now)
            .ToListAsync(cancellationToken);

        Dictionary<long, BanEntity> banByUserId = activeBans
            .GroupBy(b => b.UserId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.EndBan).First());

        return users.Select(u =>
        {
            banByUserId.TryGetValue(u.Id, out BanEntity? ban);
            int resolvedElo = u.Elo >= RoatanRankTierHelper.MinElo ? u.Elo : RoatanRankTierHelper.DefaultElo;
            return new AdminPlayerSummaryDto
            {
                Id = u.Id,
                Login = u.Login,
                Email = u.Email,
                Elo = resolvedElo,
                Wins = u.Wins,
                Losses = u.Losses,
                IsPremium = u.IsPremium,
                UnlockedThemes = ParseUnlockedItems(u.UnlockedItemsJson),
                IsBanned = ban is not null,
                BanReason = ban?.Reason,
                BanExpiresAtUtc = ban is null
                    ? null
                    : (ban.EndBan.Year >= 9999 ? null : DateTime.SpecifyKind(ban.EndBan, DateTimeKind.Utc).ToString("O"))
            };
        }).ToList();
    }

    public async Task<PlayerEntitlementsDto?> UpdatePlayerEntitlementsAsync(
        long userId,
        UpdatePlayerEntitlementsDto dto,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0 || dto is null)
        {
            return null;
        }

        using IServiceScope scope = scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        UserEntity? user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        List<string> normalizedThemes = NormalizeThemeList(dto.UnlockedThemes);
        user.IsPremium = dto.IsPremium;
        user.UnlockedItemsJson = JsonSerializer.Serialize(normalizedThemes, JsonOptions);

        await db.SaveChangesAsync(cancellationToken);

        DateTime now = DateTime.UtcNow;
        BanEntity? activeBan = await db.Bans
            .AsNoTracking()
            .Where(b => b.UserId == userId && b.StartBan <= now && b.EndBan > now)
            .OrderByDescending(b => b.EndBan)
            .FirstOrDefaultAsync(cancellationToken);

        log.LogInformation(
            "Updated entitlements for userId={UserId}: isPremium={IsPremium}, unlockedThemes={ThemeCount}.",
            userId,
            user.IsPremium,
            normalizedThemes.Count);

        return new PlayerEntitlementsDto
        {
            UserId = user.Id,
            IsPremium = user.IsPremium,
            UnlockedThemes = normalizedThemes,
            IsBanned = activeBan is not null,
            BanReason = activeBan?.Reason
        };
    }

    public async Task<bool> BanPlayerAsync(
        long userId,
        AdminBanPlayerDto dto,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return false;
        }

        if (dto?.DurationHours is not null && dto.DurationHours.Value <= 0)
        {
            throw new ArgumentException("DurationHours must be a positive number of hours, or null for a permanent ban.");
        }

        using IServiceScope scope = scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        bool exists = await db.Users.AnyAsync(u => u.Id == userId, cancellationToken);
        if (!exists)
        {
            return false;
        }

        DateTime now = DateTime.UtcNow;
        DateTime endUtc = dto?.DurationHours is > 0
            ? now.AddHours(dto.DurationHours.Value)
            : PermanentBanEndUtc;
        string reason = string.IsNullOrWhiteSpace(dto?.Reason)
            ? "Account suspended by administrator."
            : dto.Reason.Trim();

        BanEntity ban = new()
        {
            UserId = userId,
            StartBan = now,
            EndBan = endUtc,
            Reason = reason
        };

        await db.Bans.AddAsync(ban, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        log.LogWarning(
            "Banned userId={UserId} until {EndUtc} (reason={Reason}).",
            userId,
            endUtc,
            reason);

        return true;
    }

    public async Task<bool> UnbanPlayerAsync(long userId, CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return false;
        }

        using IServiceScope scope = scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        bool exists = await db.Users.AnyAsync(u => u.Id == userId, cancellationToken);
        if (!exists)
        {
            return false;
        }

        DateTime now = DateTime.UtcNow;
        List<BanEntity> activeBans = await db.Bans
            .Where(b => b.UserId == userId && b.EndBan > now)
            .ToListAsync(cancellationToken);

        if (activeBans.Count > 0)
        {
            DateTime revokedAt = now.AddSeconds(-1);
            foreach (BanEntity ban in activeBans)
            {
                ban.EndBan = revokedAt;
            }
            await db.SaveChangesAsync(cancellationToken);
            log.LogInformation("Revoked {Count} active ban(s) for userId={UserId}.", activeBans.Count, userId);
        }

        return true;
    }

    public async Task<bool> IsPlayerBannedAsync(long userId, CancellationToken cancellationToken = default)
    {
        if (userId <= 0 || User.IsGuestId(userId))
        {
            return false;
        }

        using IServiceScope scope = scopeFactory.CreateScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        DateTime now = DateTime.UtcNow;
        return await db.Bans.AnyAsync(b => b.UserId == userId && b.StartBan <= now && b.EndBan > now, cancellationToken);
    }

    public static string SerializeConfig(LiveOpsConfigDto config)
    {
        return JsonSerializer.Serialize(config, JsonOptions);
    }

    private static LiveOpsConfigDto DeserializeConfig(string? json, int entityVersion, DateTime entityUpdatedAtUtc)
    {
        LiveOpsConfigDto? parsed = null;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                parsed = JsonSerializer.Deserialize<LiveOpsConfigDto>(json, JsonOptions);
            }
            catch
            {
                parsed = null;
            }
        }

        LiveOpsConfigDto result = parsed ?? LiveOpsConfigDto.CreateDefault();
        result.ConfigVersion = Math.Max(1, entityVersion);
        if (string.IsNullOrWhiteSpace(result.UpdatedAtUtc))
        {
            result.UpdatedAtUtc = DateTime.SpecifyKind(entityUpdatedAtUtc, DateTimeKind.Utc).ToString("O");
        }

        EnsureNonNullSections(result);
        return result;
    }

    private static LiveOpsConfigDto ValidateAndNormalizeConfig(LiveOpsConfigDto input)
    {
        LiveOpsConfigDto copy = CloneConfig(input);
        EnsureNonNullSections(copy);

        if (copy.GameplayTuning.DefaultTurnTimerSeconds < 3 || copy.GameplayTuning.DefaultTurnTimerSeconds > 120)
        {
            throw new ArgumentException("GameplayTuning.DefaultTurnTimerSeconds must be between 3 and 120.");
        }

        if (copy.GameplayTuning.DefaultAutoSkipSeconds < 1 || copy.GameplayTuning.DefaultAutoSkipSeconds > 60)
        {
            throw new ArgumentException("GameplayTuning.DefaultAutoSkipSeconds must be between 1 and 60.");
        }

        if (copy.GameplayTuning.PadnaPoseTimerSeconds < 5 || copy.GameplayTuning.PadnaPoseTimerSeconds > 120)
        {
            throw new ArgumentException("GameplayTuning.PadnaPoseTimerSeconds must be between 5 and 120.");
        }

        if (copy.GameplayTuning.AbandonmentEloPenalty < 0 || copy.GameplayTuning.AbandonmentEloPenalty > 200)
        {
            throw new ArgumentException("GameplayTuning.AbandonmentEloPenalty must be between 0 and 200.");
        }

        Dictionary<string, FeatureFlagDto> cleanFeatures = new();
        foreach ((string key, FeatureFlagDto? flag) in copy.Features)
        {
            string trimmedKey = key?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedKey))
            {
                throw new ArgumentException("Feature flag keys must not be empty.");
            }
            cleanFeatures[trimmedKey] = flag ?? new FeatureFlagDto { Enabled = false, Label = trimmedKey };
            cleanFeatures[trimmedKey].Label = cleanFeatures[trimmedKey].Label?.Trim() ?? trimmedKey;
        }
        copy.Features = cleanFeatures;

        HashSet<string> seenThemes = new(StringComparer.OrdinalIgnoreCase);
        List<ThemeCatalogItemDto> cleanThemes = [];
        foreach (ThemeCatalogItemDto? theme in copy.Themes)
        {
            if (theme is null || string.IsNullOrWhiteSpace(theme.ThemeId))
            {
                throw new ArgumentException("Every theme in Themes must have a non-empty ThemeId.");
            }

            string trimmedId = theme.ThemeId.Trim();
            if (!seenThemes.Add(trimmedId))
            {
                throw new ArgumentException($"Duplicate ThemeId '{trimmedId}' in Themes.");
            }

            if (theme.PriceCoins < 0)
            {
                throw new ArgumentException($"Theme '{trimmedId}' cannot have negative PriceCoins.");
            }

            if (theme.PriceUsd < 0m)
            {
                throw new ArgumentException($"Theme '{trimmedId}' cannot have negative PriceUsd.");
            }

            cleanThemes.Add(new ThemeCatalogItemDto
            {
                ThemeId = trimmedId,
                DisplayName = string.IsNullOrWhiteSpace(theme.DisplayName) ? trimmedId : theme.DisplayName.Trim(),
                Enabled = theme.Enabled,
                RequiresPremium = theme.RequiresPremium,
                UnlockedByDefault = theme.UnlockedByDefault,
                PriceCoins = theme.PriceCoins,
                PriceUsd = theme.PriceUsd
            });
        }
        copy.Themes = cleanThemes;

        Dictionary<string, bool> cleanMenu = new();
        foreach ((string key, bool visible) in copy.MenuVisibility)
        {
            string trimmedKey = key?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedKey))
            {
                throw new ArgumentException("MenuVisibility keys must not be empty.");
            }
            cleanMenu[trimmedKey] = visible;
        }
        copy.MenuVisibility = cleanMenu;

        copy.Maintenance.Message = copy.Maintenance.Message?.Trim() ?? string.Empty;
        copy.AppVersion.MinRequiredVersion = copy.AppVersion.MinRequiredVersion?.Trim() ?? string.Empty;
        copy.AppVersion.LatestVersion = copy.AppVersion.LatestVersion?.Trim() ?? string.Empty;
        copy.AppVersion.StoreUrl = copy.AppVersion.StoreUrl?.Trim() ?? string.Empty;
        copy.AppVersion.ForceUpdateMessage = copy.AppVersion.ForceUpdateMessage?.Trim() ?? string.Empty;

        return copy;
    }

    private static void EnsureNonNullSections(LiveOpsConfigDto dto)
    {
        dto.Maintenance ??= new MaintenanceConfigDto();
        dto.AppVersion ??= new AppVersionOverrideDto();
        dto.Features ??= new Dictionary<string, FeatureFlagDto>();
        dto.Themes ??= new List<ThemeCatalogItemDto>();
        dto.MenuVisibility ??= new Dictionary<string, bool>();
        dto.GameplayTuning ??= new GameplayTuningDto();
    }

    private static LiveOpsConfigDto CloneConfig(LiveOpsConfigDto source)
    {
        string json = JsonSerializer.Serialize(source, JsonOptions);
        return JsonSerializer.Deserialize<LiveOpsConfigDto>(json, JsonOptions) ?? LiveOpsConfigDto.CreateDefault();
    }

    public static List<string> ParseUnlockedItems(string? unlockedItemsJson)
    {
        if (string.IsNullOrWhiteSpace(unlockedItemsJson))
        {
            return new List<string>();
        }

        try
        {
            List<string>? parsed = JsonSerializer.Deserialize<List<string>>(unlockedItemsJson, JsonOptions);
            return NormalizeThemeList(parsed);
        }
        catch
        {
            return new List<string>();
        }
    }

    private static List<string> NormalizeThemeList(IEnumerable<string>? rawThemes)
    {
        if (rawThemes is null)
        {
            return new List<string>();
        }

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        List<string> result = [];
        foreach (string? item in rawThemes)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }
            string trimmed = item.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }
        return result;
    }
}
