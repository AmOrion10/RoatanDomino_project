using System;
using System.Collections.Generic;

namespace DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps
{
    [Serializable]
    public class LiveOpsConfigDto
    {
        public int ConfigVersion { get; set; } = 1;
        public string UpdatedAtUtc { get; set; } = string.Empty;
        public MaintenanceConfigDto Maintenance { get; set; } = new MaintenanceConfigDto();
        public AppVersionOverrideDto AppVersion { get; set; } = new AppVersionOverrideDto();
        public Dictionary<string, FeatureFlagDto> Features { get; set; } = new Dictionary<string, FeatureFlagDto>();
        public List<ThemeCatalogItemDto> Themes { get; set; } = new List<ThemeCatalogItemDto>();
        public Dictionary<string, bool> MenuVisibility { get; set; } = new Dictionary<string, bool>();
        public GameplayTuningDto GameplayTuning { get; set; } = new GameplayTuningDto();

        public static LiveOpsConfigDto CreateDefault()
        {
            return new LiveOpsConfigDto
            {
                ConfigVersion = 1,
                UpdatedAtUtc = DateTime.UtcNow.ToString("O"),
                Maintenance = new MaintenanceConfigDto
                {
                    IsEnabled = false,
                    Message = "Roatan Domino is undergoing scheduled maintenance. Please check back shortly.",
                    AllowAdmins = true
                },
                AppVersion = new AppVersionOverrideDto
                {
                    MinRequiredVersion = string.Empty,
                    LatestVersion = string.Empty,
                    StoreUrl = string.Empty,
                    ForceUpdateMessage = string.Empty
                },
                Features = new Dictionary<string, FeatureFlagDto>
                {
                    {
                        "sandbox_studio",
                        new FeatureFlagDto
                        {
                            Enabled = true,
                            RequiresPremium = false,
                            Label = "Domino Sandbox Studio"
                        }
                    },
                    {
                        "pro_bot_difficulty",
                        new FeatureFlagDto
                        {
                            Enabled = true,
                            RequiresPremium = false,
                            Label = "Pro Bot Difficulty"
                        }
                    },
                    {
                        "vertical_table_style",
                        new FeatureFlagDto
                        {
                            Enabled = true,
                            RequiresPremium = false,
                            Label = "Vertical Table Style"
                        }
                    },
                    {
                        "teams_crews",
                        new FeatureFlagDto
                        {
                            Enabled = true,
                            RequiresPremium = false,
                            Label = "Teams & Crews"
                        }
                    },
                    {
                        "spectate_live",
                        new FeatureFlagDto
                        {
                            Enabled = true,
                            RequiresPremium = false,
                            Label = "Spectate Live Matches"
                        }
                    },
                    {
                        "custom_private_tables",
                        new FeatureFlagDto
                        {
                            Enabled = true,
                            RequiresPremium = false,
                            Label = "Custom Private Tables"
                        }
                    }
                },
                Themes = new List<ThemeCatalogItemDto>
                {
                    new ThemeCatalogItemDto
                    {
                        ThemeId = "classic_roatan",
                        DisplayName = "Classic Roatan",
                        Enabled = true,
                        RequiresPremium = false,
                        UnlockedByDefault = true,
                        PriceCoins = 0,
                        PriceUsd = 0m
                    },
                    new ThemeCatalogItemDto
                    {
                        ThemeId = "mahogany_gold",
                        DisplayName = "Mahogany & Gold",
                        Enabled = true,
                        RequiresPremium = true,
                        UnlockedByDefault = false,
                        PriceCoins = 2500,
                        PriceUsd = 2.99m
                    },
                    new ThemeCatalogItemDto
                    {
                        ThemeId = "caribbean_night",
                        DisplayName = "Caribbean Night",
                        Enabled = true,
                        RequiresPremium = true,
                        UnlockedByDefault = false,
                        PriceCoins = 3500,
                        PriceUsd = 3.99m
                    },
                    new ThemeCatalogItemDto
                    {
                        ThemeId = "obsidian_bones",
                        DisplayName = "Obsidian Bones",
                        Enabled = true,
                        RequiresPremium = true,
                        UnlockedByDefault = false,
                        PriceCoins = 5000,
                        PriceUsd = 4.99m
                    }
                },
                MenuVisibility = new Dictionary<string, bool>
                {
                    { "show_sandbox_menu", true },
                    { "show_themes_settings", true },
                    { "show_table_style_setting", true },
                    { "show_social_privacy_settings", true }
                },
                GameplayTuning = new GameplayTuningDto
                {
                    DefaultTurnTimerSeconds = 10,
                    DefaultAutoSkipSeconds = 5,
                    PadnaPoseTimerSeconds = 25,
                    AbandonmentEloPenalty = 15
                }
            };
        }
    }

    [Serializable]
    public class MaintenanceConfigDto
    {
        public bool IsEnabled { get; set; }
        public string Message { get; set; } = string.Empty;
        public bool AllowAdmins { get; set; } = true;
    }

    [Serializable]
    public class AppVersionOverrideDto
    {
        public string MinRequiredVersion { get; set; } = string.Empty;
        public string LatestVersion { get; set; } = string.Empty;
        public string StoreUrl { get; set; } = string.Empty;
        public string ForceUpdateMessage { get; set; } = string.Empty;
    }

    [Serializable]
    public class FeatureFlagDto
    {
        public bool Enabled { get; set; } = true;
        public bool RequiresPremium { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    [Serializable]
    public class ThemeCatalogItemDto
    {
        public string ThemeId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public bool RequiresPremium { get; set; }
        public bool UnlockedByDefault { get; set; }
        public int PriceCoins { get; set; }
        public decimal PriceUsd { get; set; }
    }

    [Serializable]
    public class GameplayTuningDto
    {
        public int DefaultTurnTimerSeconds { get; set; } = 10;
        public int DefaultAutoSkipSeconds { get; set; } = 5;
        public int PadnaPoseTimerSeconds { get; set; } = 25;
        public int AbandonmentEloPenalty { get; set; } = 15;
    }
}
