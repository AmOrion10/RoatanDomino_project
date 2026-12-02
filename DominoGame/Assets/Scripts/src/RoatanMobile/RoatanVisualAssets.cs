using System;
using System.Collections.Generic;

using DominoCommon.com.domino.common.Scripts.Networking.Dto.LiveOps;

using UnityEngine;

public static class RoatanVisualAssets
{
    private static bool initialized;

    public static Sprite RoundedCardSprite { get; private set; }
    public static Sprite RoundedOutlineSprite { get; private set; }
    public static Sprite CircleSprite { get; private set; }
    public static Sprite TableSurfaceSprite { get; private set; }
    public static Sprite WoodFrameSprite { get; private set; }
    public static Sprite DominoBackSprite { get; private set; }
    public static Sprite GlowSlotSprite { get; private set; }
    public static Sprite OrientationCardFrameSprite { get; private set; }
    public static Sprite OrientationCardGlowSprite { get; private set; }
    public static Sprite OrientationPillSprite { get; private set; }
    public static Sprite OpenEndBeaconSprite { get; private set; }
    public static Sprite ShockwaveRingSprite { get; private set; }
    public static Sprite RoatanIslandMapSprite { get; private set; }
    public static Sprite SunsetReefGlowSprite { get; private set; }
    public static Sprite CoconutPalmSprite { get; private set; }
    public static Sprite NotificationBellSprite { get; private set; }

    // Procedural Vector UI Icon Library (96x96 crisp SDF sprites)
    public static Sprite IconPlaySprite { get; private set; }
    public static Sprite IconSlidersSprite { get; private set; }
    public static Sprite IconGlobeSprite { get; private set; }
    public static Sprite IconMenuSprite { get; private set; }
    public static Sprite IconTrophySprite { get; private set; }
    public static Sprite IconBellSprite => NotificationBellSprite;
    public static Sprite IconExclamationSprite { get; private set; }
    public static Sprite IconEyeSprite { get; private set; }
    public static Sprite IconClockSprite { get; private set; }
    public static Sprite IconPeopleSprite { get; private set; }
    public static Sprite IconShieldSprite { get; private set; }
    public static Sprite IconChatSprite { get; private set; }
    public static Sprite IconRefreshSprite { get; private set; }
    public static Sprite IconDoorExitSprite { get; private set; }
    public static Sprite IconToggleOnSprite { get; private set; }
    public static Sprite IconToggleOffSprite { get; private set; }
    public static Sprite IconBroadcastSprite { get; private set; }
    public static Sprite IconHouseTableSprite { get; private set; }
    public static Sprite IconGridTableSprite { get; private set; }
    public static Sprite IconUserSprite { get; private set; }
    public static Sprite IconLockSprite { get; private set; }
    public static Sprite IconCameraSprite { get; private set; }
    public static Sprite IconTrashSprite { get; private set; }
    public static Sprite IconPaperPlaneSprite { get; private set; }
    public static Sprite IconCheckSprite { get; private set; }
    public static Sprite IconBackChevronSprite { get; private set; }
    public static Sprite IconDominoMiniSprite { get; private set; }
    public static Sprite DashedCircleSprite { get; private set; }
    public static Sprite CircleOutlineSprite { get; private set; }
    public static Sprite IconGoogleSprite { get; private set; }
    public static Sprite IconFacebookSprite { get; private set; }
    public static Sprite IconDownloadUpdateSprite { get; private set; }
    public static Sprite IconGearSprite { get; private set; }
    public static Sprite IconUndoSprite { get; private set; }
    public static Sprite IconRedoSprite { get; private set; }
    public static Sprite IconRecenterSprite { get; private set; }
    public static Sprite IconGridLinesSprite { get; private set; }
    public static Sprite IconLabelAaSprite { get; private set; }
    public static Sprite IconRotateCwSprite { get; private set; }
    public static Sprite IconScaleSprite { get; private set; }
    public static Sprite IconFlipSprite { get; private set; }
    public static Sprite IconDuplicateSprite { get; private set; }
    public static Sprite IconUnlockSprite { get; private set; }
    public static Sprite IconBringFrontSprite { get; private set; }
    public static Sprite IconSendBackSprite { get; private set; }
    public static Sprite RotationWheelDialSprite { get; private set; }
    public static Sprite IconMultiSelectSprite { get; private set; }
    public static Sprite IconMagnetSprite { get; private set; }
    public static Sprite IconGhostHudSprite { get; private set; }
    public static Sprite IconSaveLoadSprite { get; private set; }
    public static Sprite SandboxGridTileSprite { get; private set; }

    public static RoatanThemeDefinition ActiveTheme { get; private set; } = RoatanThemeCatalog.ClassicRoatan;
    public static event Action<RoatanThemeDefinition> ThemeApplied;

    private static readonly Dictionary<string, Sprite> DominoFaceCache = new Dictionary<string, Sprite>();
    private static readonly Dictionary<string, Sprite> TableSurfaceThemeCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Sprite> WoodFrameThemeCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Sprite> DominoBackThemeCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

    public static readonly Color DeepOceanTeal = new Color(0.03f, 0.28f, 0.34f, 1f);
    public static readonly Color CaribbeanTurquoise = new Color(0.06f, 0.48f, 0.51f, 1f);
    public static readonly Color BrightLagoon = new Color(0.10f, 0.65f, 0.68f, 1f);
    public static readonly Color WarmTeak = new Color(0.36f, 0.20f, 0.10f, 1f);
    public static readonly Color RichMahogany = new Color(0.24f, 0.13f, 0.06f, 1f);
    public static readonly Color IslandGold = new Color(0.95f, 0.74f, 0.24f, 1f);
    public static readonly Color BrightGold = new Color(0.98f, 0.76f, 0.16f, 1f);
    public static readonly Color AmberHighlight = new Color(0.95f, 0.62f, 0.12f, 1f);
    public static readonly Color SunsetCoral = new Color(0.91f, 0.38f, 0.28f, 1f);
    public static readonly Color NotificationGold = new Color(1f, 0.722f, 0f, 1f);     // #FFB800
    public static readonly Color NotificationCoral = new Color(1f, 0.322f, 0.322f, 1f); // #FF5252
    public static readonly Color PalmGreen = new Color(0.14f, 0.66f, 0.39f, 1f);
    public static readonly Color VibrantGreen = new Color(0.15f, 0.68f, 0.35f, 1f);
    public static readonly Color IvoryTile = new Color(0.98f, 0.96f, 0.91f, 1f);
    public static readonly Color DarkSlate = new Color(0.08f, 0.13f, 0.19f, 0.95f);
    public static readonly Color DeepNavyCard = new Color(0.055f, 0.118f, 0.204f, 0.97f);
    public static readonly Color DeepNavyField = new Color(0.039f, 0.086f, 0.149f, 1f);
    public static readonly Color DarkTealButton = new Color(0.067f, 0.267f, 0.345f, 1f);
    public static readonly Color InactiveSlate = new Color(0.10f, 0.18f, 0.26f, 1f);
    public static readonly Color OrientationCardNavy = new Color(13f / 255f, 34f / 255f, 56f / 255f, 0.97f); // #0D2238
    public static readonly Color OrientationGold = new Color(232f / 255f, 185f / 255f, 49f / 255f, 1f);      // #E8B931

    public static void EnsureInitialized()
    {
        if (initialized && RoundedCardSprite != null && IconPlaySprite != null && OrientationCardFrameSprite != null && IconUndoSprite != null && IconScaleSprite != null && RotationWheelDialSprite != null && IconMultiSelectSprite != null && IconSaveLoadSprite != null) return;
        initialized = true;

        RoundedCardSprite = CreateRoundedRectSprite(96, 96, 22, Color.white, new Color(0.90f, 0.90f, 0.90f, 1f), 22);
        RoundedOutlineSprite = CreateRoundedOutlineSprite(96, 96, 22, 6, Color.white);
        CircleSprite = CreateCircleSprite(96, Color.white);
        CircleOutlineSprite = CreateCircleOutlineSprite(128, 7f, Color.white);
        DashedCircleSprite = CreateDashedCircleSprite(128, 5.5f, 16, Color.white);
        TableSurfaceSprite = CreateTropicalTableSprite(512, 768);
        WoodFrameSprite = CreateWoodStripSprite(128, 128);
        DominoBackSprite = CreateDominoBackSprite(128, 256);
        GlowSlotSprite = CreateGlowSlotSprite(128, 256);
        OrientationCardFrameSprite = CreateGoldFramedNavyCardSprite(128, 128, 24, 5, 28);
        OrientationCardGlowSprite = CreateRoundedOuterGlowSprite(128, 128, 28, 18, 36);
        OrientationPillSprite = CreateGoldFramedNavyCardSprite(128, 64, 24, 4, 26);
        OpenEndBeaconSprite = CreateOpenEndBeaconSprite(128);
        ShockwaveRingSprite = CreateShockwaveRingSprite(192);
        RoatanIslandMapSprite = LoadOrCreateRoatanIslandMapSprite();
        SunsetReefGlowSprite = CreateSunsetReefGlowSprite(512, 256);
        CoconutPalmSprite = CreateCoconutPalmSprite(256, 256);
        NotificationBellSprite = CreateNotificationBellSprite(96);

        // Procedural Vector UI Icons
        IconPlaySprite = CreatePlayIconSprite(96);
        IconSlidersSprite = CreateSlidersIconSprite(96);
        IconGlobeSprite = CreateGlobeIconSprite(96);
        IconMenuSprite = CreateMenuIconSprite(96);
        IconTrophySprite = CreateTrophyIconSprite(96);
        IconExclamationSprite = CreateExclamationIconSprite(96);
        IconEyeSprite = CreateEyeIconSprite(96);
        IconClockSprite = CreateClockIconSprite(96);
        IconPeopleSprite = CreatePeopleIconSprite(96);
        IconShieldSprite = CreateShieldIconSprite(96);
        IconChatSprite = CreateChatIconSprite(96);
        IconRefreshSprite = CreateRefreshIconSprite(96);
        IconDoorExitSprite = CreateDoorExitIconSprite(96);
        IconToggleOnSprite = CreateToggleSwitchSprite(128, 64, isOn: true);
        IconToggleOffSprite = CreateToggleSwitchSprite(128, 64, isOn: false);
        IconBroadcastSprite = CreateBroadcastIconSprite(96);
        IconHouseTableSprite = CreateHouseTableIconSprite(96);
        IconGridTableSprite = CreateGridTableIconSprite(96);
        IconUserSprite = CreateUserIconSprite(96);
        IconLockSprite = CreateLockIconSprite(96);
        IconCameraSprite = CreateCameraIconSprite(96);
        IconTrashSprite = CreateTrashIconSprite(96);
        IconPaperPlaneSprite = CreatePaperPlaneIconSprite(96);
        IconCheckSprite = CreateCheckIconSprite(96);
        IconBackChevronSprite = CreateBackChevronIconSprite(96);
        IconDominoMiniSprite = CreateDominoMiniIconSprite(96);
        IconGoogleSprite = CreateGoogleIconSprite(96);
        IconFacebookSprite = CreateFacebookIconSprite(96);
        IconDownloadUpdateSprite = CreateDownloadUpdateIconSprite(96);
        IconGearSprite = CreateGearIconSprite(96);
        IconUndoSprite = CreateUndoRedoIconSprite(96, mirrorHorizontal: false);
        IconRedoSprite = CreateUndoRedoIconSprite(96, mirrorHorizontal: true);
        IconRecenterSprite = CreateRecenterIconSprite(96);
        IconGridLinesSprite = CreateGridLinesIconSprite(96);
        IconLabelAaSprite = CreateLabelAaIconSprite(96);
        IconRotateCwSprite = CreateRotateCwIconSprite(96);
        IconScaleSprite = CreateScaleIconSprite(96);
        IconFlipSprite = CreateFlipIconSprite(96);
        IconDuplicateSprite = CreateDuplicateIconSprite(96);
        IconUnlockSprite = CreateUnlockIconSprite(96);
        IconBringFrontSprite = CreateBringFrontIconSprite(96);
        IconSendBackSprite = CreateSendBackIconSprite(96);
        RotationWheelDialSprite = CreateRotationWheelDialSprite(256);
        IconMultiSelectSprite = CreateMultiSelectIconSprite(96);
        IconMagnetSprite = CreateMagnetIconSprite(96);
        IconGhostHudSprite = CreateGhostHudIconSprite(96);
        IconSaveLoadSprite = CreateSaveLoadIconSprite(96);
        SandboxGridTileSprite = CreateSandboxGridTileSprite(64);
        ActiveTheme = RoatanThemeCatalog.GetUnlockedOrDefault(RoatanGameSettings.SelectedThemeId);
        TableSurfaceSprite = GetOrCreateThemeTableSprite(ActiveTheme);
        WoodFrameSprite = GetOrCreateThemeWoodSprite(ActiveTheme);
        DominoBackSprite = GetOrCreateThemeDominoBackSprite(ActiveTheme);
    }

    public static void ApplyTheme(string themeId)
    {
        EnsureInitialized();
        RoatanThemeDefinition resolved = RoatanThemeCatalog.GetUnlockedOrDefault(themeId);
        ActiveTheme = resolved;
        TableSurfaceSprite = GetOrCreateThemeTableSprite(resolved);
        WoodFrameSprite = GetOrCreateThemeWoodSprite(resolved);
        DominoBackSprite = GetOrCreateThemeDominoBackSprite(resolved);
        ThemeApplied?.Invoke(resolved);
    }

    public static Sprite GetDominoSprite(int topPip, int bottomPip)
    {
        EnsureInitialized();
        RoatanThemeDefinition theme = ActiveTheme ?? RoatanThemeCatalog.ClassicRoatan;
        string key = $"{theme.Id}_{topPip}_{bottomPip}";
        if (DominoFaceCache.TryGetValue(key, out Sprite cached) && cached != null)
        {
            return cached;
        }

        Sprite created = CreateDominoFaceSprite(128, 256, topPip, bottomPip, theme);
        DominoFaceCache[key] = created;
        return created;
    }

    private static Sprite GetOrCreateThemeTableSprite(RoatanThemeDefinition theme)
    {
        RoatanThemeDefinition resolved = theme ?? RoatanThemeCatalog.ClassicRoatan;
        if (TableSurfaceThemeCache.TryGetValue(resolved.Id, out Sprite cached) && cached != null)
        {
            return cached;
        }

        Sprite created = CreateTropicalTableSprite(512, 768, resolved);
        TableSurfaceThemeCache[resolved.Id] = created;
        return created;
    }

    private static Sprite GetOrCreateThemeWoodSprite(RoatanThemeDefinition theme)
    {
        RoatanThemeDefinition resolved = theme ?? RoatanThemeCatalog.ClassicRoatan;
        if (WoodFrameThemeCache.TryGetValue(resolved.Id, out Sprite cached) && cached != null)
        {
            return cached;
        }

        Sprite created = CreateWoodStripSprite(128, 128, resolved);
        WoodFrameThemeCache[resolved.Id] = created;
        return created;
    }

    private static Sprite GetOrCreateThemeDominoBackSprite(RoatanThemeDefinition theme)
    {
        RoatanThemeDefinition resolved = theme ?? RoatanThemeCatalog.ClassicRoatan;
        if (DominoBackThemeCache.TryGetValue(resolved.Id, out Sprite cached) && cached != null)
        {
            return cached;
        }

        Sprite created = CreateDominoBackSprite(128, 256, resolved);
        DominoBackThemeCache[resolved.Id] = created;
        return created;
    }

    private static Sprite CreateRoundedRectSprite(int w, int h, int radius, Color topColor, Color bottomColor, int borderSlice)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            float t = (float)y / (h - 1);
            Color baseCol = Color.Lerp(bottomColor, topColor, t);

            for (int x = 0; x < w; x++)
            {
                float alpha = RoundedRectAlpha(x, y, w, h, radius);
                pixels[y * w + x] = new Color(baseCol.r, baseCol.g, baseCol.b, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(borderSlice, borderSlice, borderSlice, borderSlice));
    }

    private static Sprite CreateRoundedOutlineSprite(int w, int h, int radius, int thickness, Color color)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float outer = RoundedRectAlpha(x, y, w, h, radius);
                float inner = RoundedRectAlpha(x - thickness, y - thickness, w - thickness * 2, h - thickness * 2, Mathf.Max(2, radius - thickness));
                float a = Mathf.Clamp01(outer - inner);
                pixels[y * w + x] = new Color(color.r, color.g, color.b, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }

    private static Sprite CreateCircleSprite(int size, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float c = (size - 1) * 0.5f;
        float r = c - 1.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                float alpha = Mathf.Clamp01(r - dist + 1f);
                pixels[y * size + x] = new Color(color.r, color.g, color.b, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateShockwaveRingSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float c = (size - 1) * 0.5f;
        float maxR = c - 2f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / maxR;
                if (dist > 1f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                // Crisp outer shockwave ring + softer inner dust ripple
                float outerRing = Mathf.Exp(-Mathf.Pow((dist - 0.84f) / 0.11f, 2f));
                float innerRipple = Mathf.Exp(-Mathf.Pow((dist - 0.52f) / 0.18f, 2f)) * 0.42f;
                float alpha = Mathf.Clamp01(outerRing * 0.92f + innerRipple);
                pixels[y * size + x] = new Color(1f, 0.96f, 0.84f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateTropicalTableSprite(int w, int h, RoatanThemeDefinition theme = null)
    {
        RoatanThemeDefinition t = theme ?? RoatanThemeCatalog.ClassicRoatan;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        Color centerCol = t.TableCenterColor;
        Color edgeCol = t.TableEdgeColor;
        Color woodOuter = t.WoodOuterColor;
        Color woodInner = t.WoodInnerColor;
        Color goldTrim = t.AccentGoldColor;

        int woodBorder = 22;
        int trimWidth = 3;

        for (int y = 0; y < h; y++)
        {
            float ny = ((float)y / (h - 1)) * 2f - 1f;
            for (int x = 0; x < w; x++)
            {
                float nx = ((float)x / (w - 1)) * 2f - 1f;
                int distEdge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));

                if (distEdge < woodBorder)
                {
                    float grain = Mathf.PerlinNoise(x * 0.06f, y * 0.22f);
                    Color wc = Color.Lerp(woodInner, woodOuter, grain);
                    pixels[y * w + x] = wc;
                }
                else if (distEdge < woodBorder + trimWidth)
                {
                    pixels[y * w + x] = goldTrim;
                }
                else
                {
                    float radial = Mathf.Clamp01(Mathf.Sqrt(nx * nx * 0.85f + ny * ny * 0.65f));
                    Color col = Color.Lerp(centerCol, edgeCol, radial * radial);
                    // Subtle woven felt + soft ocean caustics
                    float wave = Mathf.PerlinNoise(x * 0.025f, y * 0.025f) * 0.045f;
                    float grain = ((x + y) % 2 == 0 ? 0.008f : -0.008f);
                    col.r = Mathf.Clamp01(col.r + wave + grain);
                    col.g = Mathf.Clamp01(col.g + wave * 1.15f + grain);
                    col.b = Mathf.Clamp01(col.b + wave * 1.10f + grain);
                    pixels[y * w + x] = col;
                }
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateWoodStripSprite(int w, int h, RoatanThemeDefinition theme = null)
    {
        RoatanThemeDefinition t = theme ?? RoatanThemeCatalog.ClassicRoatan;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float g = Mathf.PerlinNoise(x * 0.04f, y * 0.25f);
                Color col = Color.Lerp(t.WoodInnerColor, t.WoodOuterColor, g);
                if (y >= h - 4) col = t.AccentGoldColor;
                pixels[y * w + x] = col;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateDominoBackSprite(int w, int h, RoatanThemeDefinition theme = null)
    {
        RoatanThemeDefinition t = theme ?? RoatanThemeCatalog.ClassicRoatan;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];
        int radius = 18;
        Color trimCol = t.AccentGoldColor;
        Color fillCol = Color.Lerp(t.CardBgColor, t.TableEdgeColor, 0.35f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float a = RoundedRectAlpha(x, y, w, h, radius);
                bool inBorder = x < 8 || x >= w - 8 || y < 8 || y >= h - 8;
                Color baseCol = inBorder ? trimCol : fillCol;
                pixels[y * w + x] = new Color(baseCol.r, baseCol.g, baseCol.b, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateGlowSlotSprite(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];
        int radius = 18;
        int thickness = 8;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float outer = RoundedRectAlpha(x, y, w, h, radius);
                float inner = RoundedRectAlpha(x - thickness, y - thickness, w - thickness * 2, h - thickness * 2, radius - thickness);
                float edge = Mathf.Clamp01(outer - inner);
                float fill = inner * 0.28f;
                float a = Mathf.Clamp01(edge + fill);
                pixels[y * w + x] = new Color(1f, 0.85f, 0.28f, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>
    /// Creates a crisp 9-sliced dark-navy (#0D2238) rounded card or pill framed with a bright
    /// glowing gold (#E8B931) border and subtle inner bevel sheen.
    /// </summary>
    private static Sprite CreateGoldFramedNavyCardSprite(int w, int h, int radius, int borderThickness, int sliceBorder)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        Color navyTop = new Color(18f / 255f, 46f / 255f, 74f / 255f, 0.98f);
        Color navyBottom = new Color(10f / 255f, 27f / 255f, 46f / 255f, 0.98f);
        Color goldBright = new Color(248f / 255f, 208f / 255f, 82f / 255f, 1f);
        Color goldBase = OrientationGold; // #E8B931

        int innerRadius = Mathf.Max(4, radius - borderThickness);

        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1);
            Color fillCol = Color.Lerp(navyBottom, navyTop, ny);
            Color borderCol = Color.Lerp(goldBase, goldBright, Mathf.Clamp01(ny * 0.85f + 0.15f));

            for (int x = 0; x < w; x++)
            {
                float outer = RoundedRectAlpha(x, y, w, h, radius);
                if (outer <= 0.001f)
                {
                    pixels[y * w + x] = Color.clear;
                    continue;
                }

                float inner = RoundedRectAlpha(
                    x - borderThickness,
                    y - borderThickness,
                    w - borderThickness * 2,
                    h - borderThickness * 2,
                    innerRadius);

                float innerRim = RoundedRectAlpha(
                    x - (borderThickness + 2),
                    y - (borderThickness + 2),
                    w - (borderThickness + 2) * 2,
                    h - (borderThickness + 2) * 2,
                    Mathf.Max(2, innerRadius - 2));
                float rimSheen = Mathf.Clamp01(inner - innerRim) * 0.22f;

                Color interior = Color.Lerp(fillCol, goldBright, rimSheen);
                Color col = Color.Lerp(borderCol, interior, inner);
                float alpha = outer * Mathf.Lerp(1f, fillCol.a, inner);
                pixels[y * w + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        int s = Mathf.Min(sliceBorder, Mathf.Min(w, h) / 2 - 2);
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(s, s, s, s));
    }

    /// <summary>
    /// Creates a soft 9-sliced rounded outer glow halo intended to be tinted with #E8B931 behind preview cards.
    /// </summary>
    private static Sprite CreateRoundedOuterGlowSprite(int w, int h, int innerRadius, int glowSpread, int sliceBorder)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        float halfW = w * 0.5f;
        float halfH = h * 0.5f;
        float boxHalfW = halfW - glowSpread;
        float boxHalfH = halfH - glowSpread;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float px = Mathf.Abs(x - (halfW - 0.5f)) - (boxHalfW - innerRadius);
                float py = Mathf.Abs(y - (halfH - 0.5f)) - (boxHalfH - innerRadius);
                float signedDist = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f))
                                   + Mathf.Min(Mathf.Max(px, py), 0f) - innerRadius;

                float alpha;
                if (signedDist <= 0f)
                {
                    alpha = 0.42f;
                }
                else
                {
                    float norm = Mathf.Clamp01(1f - signedDist / glowSpread);
                    alpha = norm * norm * 0.85f;
                }

                pixels[y * w + x] = new Color(1f, 0.95f, 0.72f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        int s = Mathf.Min(sliceBorder, Mathf.Min(w, h) / 2 - 2);
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(s, s, s, s));
    }

    /// <summary>
    /// Creates a crisp non-overlapping circular gold open-end target beacon (replaces overlapping + crosshairs).
    /// </summary>
    private static Sprite CreateOpenEndBeaconSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        float c = (size - 1) * 0.5f;
        float maxR = c - 1f;
        Color navyCore = OrientationCardNavy;
        Color goldRing = OrientationGold;
        Color goldBright = new Color(1f, 0.92f, 0.55f, 1f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / maxR;
                if (dist > 1.02f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float outerGlow = dist > 0.66f
                    ? Mathf.Pow(Mathf.Clamp01(1f - (dist - 0.66f) / 0.34f), 2.1f) * 0.62f
                    : 0f;
                float ringMask = Mathf.Clamp01((0.72f - dist) * 24f) * Mathf.Clamp01((dist - 0.52f) * 24f);
                float discMask = Mathf.Clamp01((0.54f - dist) * 24f);
                float centerDot = Mathf.Clamp01((0.24f - dist) * 26f);

                Color col = goldRing;
                float alpha = outerGlow;

                if (discMask > 0.001f)
                {
                    Color coreCol = Color.Lerp(new Color(navyCore.r, navyCore.g, navyCore.b, 0.88f), goldBright, centerDot);
                    col = Color.Lerp(col, coreCol, discMask);
                    alpha = Mathf.Max(alpha, discMask * Mathf.Lerp(0.88f, 1f, centerDot));
                }

                if (ringMask > 0.001f)
                {
                    col = Color.Lerp(col, goldBright, ringMask * 0.85f);
                    alpha = Mathf.Max(alpha, ringMask);
                }

                pixels[y * size + x] = new Color(col.r, col.g, col.b, Mathf.Clamp01(alpha));
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateDominoFaceSprite(int w, int h, int topPip, int bottomPip, RoatanThemeDefinition theme = null)
    {
        RoatanThemeDefinition active = theme ?? RoatanThemeCatalog.ClassicRoatan;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        int radius = 18;
        Color baseFace = active.TileFaceColor;
        float luminance = baseFace.r * 0.299f + baseFace.g * 0.587f + baseFace.b * 0.114f;
        bool isDarkBone = luminance < 0.38f;

        Color faceTop = isDarkBone
            ? Color.Lerp(baseFace, new Color(0.28f, 0.30f, 0.35f, 1f), 0.30f)
            : Color.Lerp(baseFace, Color.white, 0.25f);
        Color faceBottom = isDarkBone
            ? Color.Lerp(baseFace, Color.black, 0.28f)
            : Color.Lerp(baseFace, new Color(0.84f, 0.80f, 0.72f, 1f), 0.35f);
        Color borderCol = isDarkBone
            ? Color.Lerp(active.AccentGoldColor, new Color(0.68f, 0.54f, 0.22f, 1f), 0.35f)
            : Color.Lerp(new Color(0.73f, 0.68f, 0.58f, 1f), active.AccentGoldColor, 0.22f);
        Color dividerCol = isDarkBone
            ? new Color(active.AccentGoldColor.r, active.AccentGoldColor.g, active.AccentGoldColor.b, 0.92f)
            : new Color(0.22f, 0.20f, 0.18f, 0.85f);

        // Fill tile body with subtle bevel
        for (int y = 0; y < h; y++)
        {
            float t = (float)y / (h - 1);
            Color fill = Color.Lerp(faceBottom, faceTop, t);

            for (int x = 0; x < w; x++)
            {
                float outer = RoundedRectAlpha(x, y, w, h, radius);
                if (outer <= 0.001f)
                {
                    pixels[y * w + x] = Color.clear;
                    continue;
                }

                float inner = RoundedRectAlpha(x - 4, y - 4, w - 8, h - 8, radius - 4);
                Color c = Color.Lerp(borderCol, fill, inner);

                // Center horizontal divider bar
                if (Mathf.Abs(y - h / 2) <= 2 && x >= 14 && x <= w - 14)
                {
                    c = Color.Lerp(c, dividerCol, 0.9f);
                }

                pixels[y * w + x] = new Color(c.r, c.g, c.b, outer);
            }
        }

        // Draw crisp pips (note: Texture2D y=0 is bottom, y=h-1 is top)
        DrawPipsOnHalf(pixels, w, h, topPip, isTopHalf: true, isDarkBone: isDarkBone, accentGold: active.AccentGoldColor);
        DrawPipsOnHalf(pixels, w, h, bottomPip, isTopHalf: false, isDarkBone: isDarkBone, accentGold: active.AccentGoldColor);

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static void DrawPipsOnHalf(Color[] pixels, int w, int h, int count, bool isTopHalf, bool isDarkBone, Color accentGold)
    {
        if (count <= 0) return;

        Color pipColor = GetPipColor(count, isDarkBone, accentGold);
        float halfH = h * 0.5f;
        float centerY = isTopHalf ? halfH * 1.5f : halfH * 0.5f;
        float centerX = w * 0.5f;
        float dx = w * 0.26f;
        float dy = halfH * 0.27f;
        float pipRadius = w * 0.105f;

        List<Vector2> pts = new List<Vector2>();
        switch (count)
        {
            case 1:
                pts.Add(new Vector2(centerX, centerY));
                break;
            case 2:
                pts.Add(new Vector2(centerX - dx, centerY + dy));
                pts.Add(new Vector2(centerX + dx, centerY - dy));
                break;
            case 3:
                pts.Add(new Vector2(centerX - dx, centerY + dy));
                pts.Add(new Vector2(centerX, centerY));
                pts.Add(new Vector2(centerX + dx, centerY - dy));
                break;
            case 4:
                pts.Add(new Vector2(centerX - dx, centerY + dy));
                pts.Add(new Vector2(centerX + dx, centerY + dy));
                pts.Add(new Vector2(centerX - dx, centerY - dy));
                pts.Add(new Vector2(centerX + dx, centerY - dy));
                break;
            case 5:
                pts.Add(new Vector2(centerX - dx, centerY + dy));
                pts.Add(new Vector2(centerX + dx, centerY + dy));
                pts.Add(new Vector2(centerX, centerY));
                pts.Add(new Vector2(centerX - dx, centerY - dy));
                pts.Add(new Vector2(centerX + dx, centerY - dy));
                break;
            case 6:
                pts.Add(new Vector2(centerX - dx, centerY + dy));
                pts.Add(new Vector2(centerX + dx, centerY + dy));
                pts.Add(new Vector2(centerX - dx, centerY));
                pts.Add(new Vector2(centerX + dx, centerY));
                pts.Add(new Vector2(centerX - dx, centerY - dy));
                pts.Add(new Vector2(centerX + dx, centerY - dy));
                break;
        }

        foreach (Vector2 p in pts)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(p.x - pipRadius - 2));
            int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(p.x + pipRadius + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(p.y - pipRadius - 2));
            int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(p.y + pipRadius + 2));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), p);
                    float a = Mathf.Clamp01(pipRadius - dist + 0.8f);
                    if (a > 0f)
                    {
                        Color existing = pixels[y * w + x];
                        pixels[y * w + x] = Color.Lerp(existing, new Color(pipColor.r, pipColor.g, pipColor.b, existing.a), a);
                    }
                }
            }
        }
    }

    private static Color GetPipColor(int count, bool isDarkBone = false, Color? accentGold = null)
    {
        if (isDarkBone)
        {
            Color gold = accentGold ?? new Color(0.96f, 0.78f, 0.30f, 1f);
            switch (count)
            {
                case 1: return new Color(0.36f, 0.84f, 1.00f, 1f); // Luminous cyan
                case 2: return new Color(0.34f, 0.92f, 0.62f, 1f); // Emerald mint
                case 3: return new Color(1.00f, 0.44f, 0.42f, 1f); // Coral ruby
                case 4: return new Color(1.00f, 0.70f, 0.34f, 1f); // Amber gold
                case 5: return new Color(0.96f, 0.94f, 0.88f, 1f); // Warm ivory
                case 6: return gold;                               // Burnished gold
                default: return gold;
            }
        }

        // Classic color-coded high-contrast pips (super easy to scan on phones like Jogatina!)
        switch (count)
        {
            case 1: return new Color(0.14f, 0.36f, 0.72f, 1f); // Deep ocean blue
            case 2: return new Color(0.10f, 0.52f, 0.28f, 1f); // Palm green
            case 3: return new Color(0.76f, 0.17f, 0.17f, 1f); // Hibiscus red
            case 4: return new Color(0.52f, 0.22f, 0.08f, 1f); // Warm mahogany
            case 5: return new Color(0.14f, 0.14f, 0.16f, 1f); // Classic charcoal
            case 6: return new Color(0.11f, 0.11f, 0.13f, 1f); // Bold jet black
            default: return Color.black;
        }
    }

    private static float RoundedRectAlpha(float x, float y, float w, float h, float r)
    {
        if (w <= 0 || h <= 0) return 0f;
        float halfW = w * 0.5f;
        float halfH = h * 0.5f;
        float px = Mathf.Abs(x - (halfW - 0.5f)) - (halfW - r);
        float py = Mathf.Abs(y - (halfH - 0.5f)) - (halfH - r);
        float dist = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f)) + Mathf.Min(Mathf.Max(px, py), 0f) - r;
        return Mathf.Clamp01(0.5f - dist);
    }

    private static Sprite LoadOrCreateRoatanIslandMapSprite()
    {
        Sprite loaded = Resources.Load<Sprite>("Images/roatan_islandmap");
        if (loaded != null)
        {
            return loaded;
        }

        Texture2D tex = Resources.Load<Texture2D>("Images/roatan_islandmap");
        if (tex != null)
        {
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        // Procedural fallback silhouette resembling Roatan + Morat & Barbareta cays
        const int w = 512;
        const int h = 192;
        Texture2D fallback = new Texture2D(w, h, TextureFormat.RGBA32, false);
        fallback.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1);
            for (int x = 0; x < w; x++)
            {
                float nx = (float)x / (w - 1);
                float alpha = 0f;

                // Main Roatan island arc (SW West End -> NE Oak Ridge / Camp Bay)
                if (nx >= 0.03f && nx <= 0.83f)
                {
                    float u = (nx - 0.03f) / 0.80f;
                    float spineY = 0.14f + 0.72f * Mathf.Sin(u * Mathf.PI * 0.62f) + 0.04f * Mathf.Sin(u * 14f);
                    float halfThick = (0.04f + 0.095f * Mathf.Sin(u * Mathf.PI)) * (0.85f + 0.15f * Mathf.Cos(u * 18f));
                    float d = Mathf.Abs(ny - spineY);
                    alpha = Mathf.Max(alpha, Mathf.Clamp01((halfThick - d) * 32f));
                }

                // Morat & Barbareta cays at the eastern tip
                float dMorat = Vector2.Distance(new Vector2((nx - 0.875f) * 2.5f, ny - 0.80f), Vector2.zero);
                alpha = Mathf.Max(alpha, Mathf.Clamp01((0.038f - dMorat) * 40f));

                float dBarbareta = Vector2.Distance(new Vector2((nx - 0.945f) * 1.4f, (ny - 0.86f) * 1.8f), Vector2.zero);
                alpha = Mathf.Max(alpha, Mathf.Clamp01((0.068f - dBarbareta) * 35f));

                pixels[y * w + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        fallback.SetPixels(pixels);
        fallback.Apply();
        return Sprite.Create(fallback, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateSunsetReefGlowSprite(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];

        Color warmGold = new Color(0.97f, 0.77f, 0.28f, 1f);
        Color reefTeal = new Color(0.10f, 0.74f, 0.72f, 1f);

        for (int y = 0; y < h; y++)
        {
            float ny = (float)y / (h - 1);
            for (int x = 0; x < w; x++)
            {
                float nx = (float)x / (w - 1);

                // Warm golden sunset halo slightly above center
                float dxG = (nx - 0.50f) * 1.45f;
                float dyG = (ny - 0.58f) * 1.65f;
                float distG = Mathf.Sqrt(dxG * dxG + dyG * dyG);
                float goldGlow = Mathf.Pow(Mathf.Clamp01(1f - distG * 1.35f), 2.1f) * 0.42f;

                // Broad Caribbean reef-turquoise elliptical glow across the island span
                float dxT = (nx - 0.50f) * 1.08f;
                float dyT = (ny - 0.48f) * 1.60f;
                float distT = Mathf.Sqrt(dxT * dxT + dyT * dyT);
                float tealGlow = Mathf.Pow(Mathf.Clamp01(1f - distT * 1.12f), 1.75f) * 0.48f;

                float totalA = Mathf.Clamp01(goldGlow + tealGlow);
                Color c = totalA > 0.001f
                    ? Color.Lerp(reefTeal, warmGold, goldGlow / (goldGlow + tealGlow + 0.0001f))
                    : Color.clear;

                pixels[y * w + x] = new Color(c.r, c.g, c.b, totalA);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateCoconutPalmSprite(int w, int h)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float[] alphaBuf = new float[w * h];

        // 1. Curved tapering palm trunk (quadratic Bezier from bottom-left-center curving right to crown)
        Vector2 p0 = new Vector2(w * 0.42f, h * 0.02f);
        Vector2 p1 = new Vector2(w * 0.40f, h * 0.46f);
        Vector2 p2 = new Vector2(w * 0.56f, h * 0.72f);

        const int trunkSteps = 90;
        for (int s = 0; s <= trunkSteps; s++)
        {
            float t = s / (float)trunkSteps;
            float inv = 1f - t;
            Vector2 pt = inv * inv * p0 + 2f * inv * t * p1 + t * t * p2;
            float radius = Mathf.Lerp(10.5f, 4.2f, t);
            StampSoftDisc(alphaBuf, w, h, pt, radius);
        }

        // 2. Three small coconuts clustered directly under the crown
        StampSoftDisc(alphaBuf, w, h, p2 + new Vector2(-6f, -6f), 5.8f);
        StampSoftDisc(alphaBuf, w, h, p2 + new Vector2(5f, -7f), 5.6f);
        StampSoftDisc(alphaBuf, w, h, p2 + new Vector2(0f, -11f), 5.4f);

        // 3. Seven arched, drooping tropical palm fronds with serrated hanging leaflets
        float[] frondAnglesDeg = { 165f, 138f, 108f, 75f, 44f, 14f, -16f };
        float[] frondLengths = { 86f, 94f, 84f, 76f, 88f, 92f, 78f };
        float[] frondDroop = { 46f, 34f, 22f, 20f, 32f, 44f, 48f };

        for (int f = 0; f < frondAnglesDeg.Length; f++)
        {
            float rad = frondAnglesDeg[f] * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            Vector2 end = p2 + dir * frondLengths[f] + new Vector2(0f, -frondDroop[f]);
            Vector2 ctrl = p2 + dir * (frondLengths[f] * 0.55f) + new Vector2(0f, frondDroop[f] * 0.35f);

            const int steps = 42;
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                float inv = 1f - t;
                Vector2 spine = inv * inv * p2 + 2f * inv * t * ctrl + t * t * end;
                float spineWidth = Mathf.Lerp(3.6f, 1.4f, t);
                StampSoftDisc(alphaBuf, w, h, spine, spineWidth);

                // Hanging serrated palm leaflets along frond body
                if (s > 3 && s < steps - 1 && (s % 2 == 0))
                {
                    float leafLen = Mathf.Sin(t * Mathf.PI) * 20f;
                    Vector2 leafDir = new Vector2(dir.x * 0.25f, -1f).normalized;
                    for (int k = 1; k <= 5; k++)
                    {
                        float lt = k / 5f;
                        Vector2 lpt = spine + leafDir * (leafLen * lt);
                        StampSoftDisc(alphaBuf, w, h, lpt, Mathf.Lerp(2.5f, 0.9f, lt));
                    }
                }
            }
        }

        Color[] pixels = new Color[w * h];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color(1f, 1f, 1f, Mathf.Clamp01(alphaBuf[i]));
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateNotificationBellSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        float aa = 1.6f / size;

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                float alpha = 0f;

                // 1. Top hanger knob at crown of bell
                float dKnob = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.5f, 0.87f));
                alpha = Mathf.Max(alpha, Mathf.Clamp01((0.068f - dKnob) / aa + 0.5f));

                // 2. Upper rounded bell dome
                if (ny >= 0.56f)
                {
                    float ex = (nx - 0.5f) / 0.24f;
                    float ey = (ny - 0.56f) / 0.27f;
                    float dDome = (Mathf.Sqrt(ex * ex + ey * ey) - 1f) * 0.255f;
                    alpha = Mathf.Max(alpha, Mathf.Clamp01(-dDome / aa + 0.5f));
                }

                // 3. Smoothly flared bell body waist between dome and rim
                if (ny >= 0.27f && ny <= 0.58f)
                {
                    float t = Mathf.Clamp01((0.56f - ny) / 0.29f);
                    float halfW = 0.24f + 0.125f * t * t;
                    float dx = Mathf.Abs(nx - 0.5f) - halfW;
                    float dy = Mathf.Max(0.27f - ny, ny - 0.57f);
                    float dBody = Mathf.Max(dx, dy);
                    alpha = Mathf.Max(alpha, Mathf.Clamp01(-dBody / aa + 0.5f));
                }

                // 4. Rounded flared bottom lip / rim capsule
                float lipClampedX = Mathf.Clamp(nx, 0.14f, 0.86f);
                float dLip = Vector2.Distance(new Vector2(nx, ny), new Vector2(lipClampedX, 0.27f));
                alpha = Mathf.Max(alpha, Mathf.Clamp01((0.048f - dLip) / aa + 0.5f));

                // 5. Clapper bead cleanly separated below the bell rim
                float dClapper = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.5f, 0.135f));
                alpha = Mathf.Max(alpha, Mathf.Clamp01((0.072f - dClapper) / aa + 0.5f));

                // Subtle vertical sheen so tinting with gold/coral looks rich and dimensional
                float shade = Mathf.Lerp(0.88f, 1.0f, Mathf.Clamp01((ny - 0.12f) / 0.78f));
                pixels[y * size + x] = new Color(shade, shade, shade, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static void StampSoftDisc(float[] alphaBuf, int w, int h, Vector2 center, float radius)
    {
        int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - radius - 1.5f));
        int maxX = Mathf.Min(w - 1, Mathf.CeilToInt(center.x + radius + 1.5f));
        int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - radius - 1.5f));
        int maxY = Mathf.Min(h - 1, Mathf.CeilToInt(center.y + radius + 1.5f));

        for (int y = minY; y <= maxY; y++)
        {
            int row = y * w;
            for (int x = minX; x <= maxX; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center);
                float a = Mathf.Clamp01(radius - d + 0.9f);
                if (a > alphaBuf[row + x])
                {
                    alphaBuf[row + x] = a;
                }
            }
        }
    }

    // ==================== PROCEDURAL VECTOR ICON LIBRARY ====================

    private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 pa = p - a;
        Vector2 ba = b - a;
        float denom = Vector2.Dot(ba, ba);
        float h = denom > 0.00001f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / denom) : 0f;
        return (pa - ba * h).magnitude;
    }

    private static float SdRoundedBox(Vector2 p, Vector2 halfSize, float radius)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x) - halfSize.x + radius, Mathf.Abs(p.y) - halfSize.y + radius);
        float outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude;
        float inside = Mathf.Min(Mathf.Max(q.x, q.y), 0f);
        return outside + inside - radius;
    }

    private static float SdTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
        Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
        Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Mathf.Max(0.00001f, Vector2.Dot(e0, e0)));
        Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Mathf.Max(0.00001f, Vector2.Dot(e1, e1)));
        Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Mathf.Max(0.00001f, Vector2.Dot(e2, e2)));
        float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
        Vector2 d0 = new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x));
        Vector2 d1 = new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x));
        Vector2 d2 = new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x));
        float minSq = Mathf.Min(d0.x, Mathf.Min(d1.x, d2.x));
        float minSign = Mathf.Min(d0.y, Mathf.Min(d1.y, d2.y));
        return -Mathf.Sqrt(minSq) * Mathf.Sign(minSign);
    }

    private static float AaMask(float signedDist, float aa)
    {
        return Mathf.Clamp01(0.5f - signedDist / aa);
    }

    private static Sprite BuildMonochromeIcon(int size, Func<Vector2, float, float> alphaFunc)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float aa = 1.6f / size;

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                float a = Mathf.Clamp01(alphaFunc(new Vector2(nx, ny), aa));
                float shade = Mathf.Lerp(0.90f, 1.0f, ny);
                pixels[y * size + x] = new Color(shade, shade, shade, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateCircleOutlineSprite(int size, float thicknessPx, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float c = (size - 1) * 0.5f;
        float outerR = c - 1.5f;
        float innerR = outerR - thicknessPx;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                float outer = Mathf.Clamp01(outerR - dist + 0.8f);
                float inner = Mathf.Clamp01(innerR - dist + 0.8f);
                float a = Mathf.Clamp01(outer - inner);
                pixels[y * size + x] = new Color(color.r, color.g, color.b, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateDashedCircleSprite(int size, float thicknessPx, int dashCount, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float c = (size - 1) * 0.5f;
        float midR = c - thicknessPx * 0.5f - 2f;
        float halfT = thicknessPx * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 v = new Vector2(x - c, y - c);
                float dist = v.magnitude;
                float ringA = Mathf.Clamp01(halfT - Mathf.Abs(dist - midR) + 0.9f);
                if (ringA <= 0.001f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float angle = Mathf.Atan2(v.y, v.x);
                if (angle < 0f) angle += Mathf.PI * 2f;
                float seg = (angle / (Mathf.PI * 2f)) * dashCount;
                float frac = seg - Mathf.Floor(seg);
                float dashA = Mathf.Clamp01((0.58f - frac) * 14f) * Mathf.Clamp01(frac * 14f);
                pixels[y * size + x] = new Color(color.r, color.g, color.b, ringA * dashA);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreatePlayIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float d = SdTriangle(p, new Vector2(0.28f, 0.17f), new Vector2(0.82f, 0.50f), new Vector2(0.28f, 0.83f)) - 0.035f;
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateSlidersIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float a = 0f;
            float[] ys = { 0.74f, 0.50f, 0.26f };
            float[] knobs = { 0.34f, 0.68f, 0.42f };
            for (int i = 0; i < 3; i++)
            {
                float dLine = SdSegment(p, new Vector2(0.14f, ys[i]), new Vector2(0.86f, ys[i])) - 0.032f;
                float dKnob = Vector2.Distance(p, new Vector2(knobs[i], ys[i])) - 0.095f;
                float dHole = Vector2.Distance(p, new Vector2(knobs[i], ys[i])) - 0.042f;
                float track = Mathf.Min(dLine, dKnob);
                float rowA = AaMask(track, aa) * (1f - AaMask(dHole, aa) * 0.75f);
                a = Mathf.Max(a, rowA);
            }
            return a;
        });
    }

    private static Sprite CreateGlobeIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float r = 0.38f;
            float stroke = 0.034f;
            float dist = c.magnitude;
            float insideMask = AaMask(dist - (r + stroke * 0.6f), aa);

            float outerRing = AaMask(Mathf.Abs(dist - r) - stroke, aa);
            float eq = AaMask(Mathf.Abs(c.y) - stroke * 0.82f, aa) * insideMask;
            float latTop = AaMask(Mathf.Abs(c.y - 0.185f) - stroke * 0.72f, aa) * insideMask;
            float latBot = AaMask(Mathf.Abs(c.y + 0.185f) - stroke * 0.72f, aa) * insideMask;
            float vert = AaMask(Mathf.Abs(c.x) - stroke * 0.78f, aa) * insideMask;

            // Meridian ellipse
            float ex = c.x / 0.195f;
            float ey = c.y / r;
            float ellDist = Mathf.Abs(Mathf.Sqrt(ex * ex + ey * ey) - 1f) * 0.24f;
            float merid = AaMask(ellDist - stroke * 0.80f, aa) * insideMask;

            return Mathf.Max(outerRing, Mathf.Max(eq, Mathf.Max(latTop, Mathf.Max(latBot, Mathf.Max(vert, merid)))));
        });
    }

    private static Sprite CreateMenuIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float a = 0f;
            float[] ys = { 0.73f, 0.50f, 0.27f };
            for (int i = 0; i < 3; i++)
            {
                float d = SdSegment(p, new Vector2(0.16f, ys[i]), new Vector2(0.84f, ys[i])) - 0.056f;
                a = Mathf.Max(a, AaMask(d, aa));
            }
            return a;
        });
    }

    private static Sprite CreateTrophyIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float a = 0f;

            // Cup bowl (tapered upper goblet)
            if (p.y >= 0.42f && p.y <= 0.86f)
            {
                float t = (p.y - 0.42f) / 0.44f;
                float halfW = Mathf.Lerp(0.13f, 0.26f, Mathf.Sqrt(t));
                float dBowl = Mathf.Max(Mathf.Abs(c.x) - halfW, Mathf.Max(0.42f - p.y, p.y - 0.86f));
                a = Mathf.Max(a, AaMask(dBowl, aa));
            }
            // Round cup bottom
            a = Mathf.Max(a, AaMask(Vector2.Distance(p, new Vector2(0.5f, 0.46f)) - 0.14f, aa));

            // Left & right handles (hollow loops)
            Vector2 lh = new Vector2(0.24f, 0.68f);
            Vector2 rh = new Vector2(0.76f, 0.68f);
            float dLeftH = Mathf.Abs(Vector2.Distance(p, lh) - 0.11f) - 0.032f;
            float dRightH = Mathf.Abs(Vector2.Distance(p, rh) - 0.11f) - 0.032f;
            if (p.x <= 0.30f) a = Mathf.Max(a, AaMask(dLeftH, aa));
            if (p.x >= 0.70f) a = Mathf.Max(a, AaMask(dRightH, aa));

            // Stem & pedestal base
            float dStem = SdRoundedBox(p - new Vector2(0.5f, 0.30f), new Vector2(0.055f, 0.12f), 0.015f);
            float dBase1 = SdRoundedBox(p - new Vector2(0.5f, 0.19f), new Vector2(0.18f, 0.045f), 0.02f);
            float dBase2 = SdRoundedBox(p - new Vector2(0.5f, 0.13f), new Vector2(0.24f, 0.042f), 0.02f);
            a = Mathf.Max(a, AaMask(dStem, aa));
            a = Mathf.Max(a, AaMask(dBase1, aa));
            a = Mathf.Max(a, AaMask(dBase2, aa));
            return a;
        });
    }

    private static Sprite CreateExclamationIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float dBar = SdSegment(p, new Vector2(0.5f, 0.82f), new Vector2(0.5f, 0.40f)) - 0.088f;
            float dDot = Vector2.Distance(p, new Vector2(0.5f, 0.20f)) - 0.095f;
            return Mathf.Max(AaMask(dBar, aa), AaMask(dDot, aa));
        });
    }

    private static Sprite CreateEyeIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float dx = Mathf.Abs(c.x);
            if (dx > 0.44f) return 0f;
            float archY = 0.25f * Mathf.Cos((dx / 0.44f) * Mathf.PI * 0.5f);
            float dAlmond = Mathf.Abs(c.y) - archY;
            float outerStroke = AaMask(Mathf.Abs(dAlmond) - 0.045f, aa) * AaMask(dx - 0.41f, aa);
            float irisRing = AaMask(Mathf.Abs(c.magnitude - 0.145f) - 0.036f, aa);
            float pupil = AaMask(c.magnitude - 0.072f, aa);
            return Mathf.Max(outerStroke, Mathf.Max(irisRing, pupil));
        });
    }

    private static Sprite CreateClockIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 center = new Vector2(0.5f, 0.46f);
            float r = 0.34f;
            float dRing = Mathf.Abs(Vector2.Distance(p, center) - r) - 0.044f;
            float dCrown = SdSegment(p, new Vector2(0.41f, 0.88f), new Vector2(0.59f, 0.88f)) - 0.038f;
            float dStem = SdSegment(p, new Vector2(0.5f, 0.80f), new Vector2(0.5f, 0.88f)) - 0.036f;
            float dHand1 = SdSegment(p, center, center + new Vector2(0f, 0.20f)) - 0.038f;
            float dHand2 = SdSegment(p, center, center + new Vector2(0.15f, -0.06f)) - 0.038f;
            float dDot = Vector2.Distance(p, center) - 0.048f;
            float d = Mathf.Min(dRing, Mathf.Min(dCrown, Mathf.Min(dStem, Mathf.Min(dHand1, Mathf.Min(dHand2, dDot)))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreatePeopleIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Left person (primary)
            float h1 = Vector2.Distance(p, new Vector2(0.36f, 0.67f)) - 0.135f;
            Vector2 b1 = new Vector2((p.x - 0.36f) / 0.25f, (p.y - 0.24f) / 0.23f);
            float s1 = (b1.magnitude - 1f) * 0.24f;
            float body1 = p.y >= 0.20f ? s1 : SdRoundedBox(p - new Vector2(0.36f, 0.24f), new Vector2(0.25f, 0.07f), 0.04f);

            // Right person (secondary, slightly tucked behind)
            float h2 = Vector2.Distance(p, new Vector2(0.67f, 0.62f)) - 0.112f;
            Vector2 b2 = new Vector2((p.x - 0.67f) / 0.21f, (p.y - 0.24f) / 0.19f);
            float s2 = (b2.magnitude - 1f) * 0.20f;
            float body2 = p.y >= 0.20f ? s2 : SdRoundedBox(p - new Vector2(0.67f, 0.24f), new Vector2(0.21f, 0.06f), 0.04f);

            float a = Mathf.Max(AaMask(h1, aa), AaMask(body1, aa));
            a = Mathf.Max(a, Mathf.Max(AaMask(h2, aa), AaMask(body2, aa)));
            return a;
        });
    }

    private static Sprite CreateShieldIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float dx = Mathf.Abs(p.x - 0.5f);
            if (p.y < 0.12f || p.y > 0.88f) return 0f;
            float topArch = 0.86f - 0.05f * (dx / 0.34f);
            float halfW;
            if (p.y >= 0.48f)
            {
                halfW = 0.33f;
            }
            else
            {
                float t = Mathf.Clamp01((p.y - 0.14f) / 0.34f);
                halfW = 0.33f * Mathf.Sqrt(t);
            }
            float d = Mathf.Max(dx - halfW, Mathf.Max(0.14f - p.y, p.y - topArch));
            float outer = AaMask(d, aa);
            // Inner chevron/crest highlight cutout
            float innerChev = Mathf.Min(
                SdSegment(p, new Vector2(0.36f, 0.54f), new Vector2(0.50f, 0.40f)) - 0.032f,
                SdSegment(p, new Vector2(0.50f, 0.40f), new Vector2(0.64f, 0.54f)) - 0.032f);
            return Mathf.Clamp01(outer * (1f - AaMask(innerChev, aa) * 0.55f));
        });
    }

    private static Sprite CreateChatIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float dBox = SdRoundedBox(p - new Vector2(0.50f, 0.56f), new Vector2(0.37f, 0.27f), 0.12f);
            float dTail = SdTriangle(p, new Vector2(0.24f, 0.32f), new Vector2(0.42f, 0.32f), new Vector2(0.20f, 0.14f));
            float bubble = AaMask(Mathf.Min(dBox, dTail), aa);
            // Three subtle dots inside the bubble
            float dots = 0f;
            dots = Mathf.Max(dots, AaMask(Vector2.Distance(p, new Vector2(0.35f, 0.56f)) - 0.045f, aa));
            dots = Mathf.Max(dots, AaMask(Vector2.Distance(p, new Vector2(0.50f, 0.56f)) - 0.045f, aa));
            dots = Mathf.Max(dots, AaMask(Vector2.Distance(p, new Vector2(0.65f, 0.56f)) - 0.045f, aa));
            return Mathf.Clamp01(bubble * (1f - dots * 0.72f));
        });
    }

    private static Sprite CreateRefreshIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float dist = c.magnitude;
            float angle = Mathf.Atan2(c.y, c.x) * Mathf.Rad2Deg;
            if (angle < 0f) angle += 360f;

            // Two symmetric arcs (25..165 deg and 205..345 deg)
            bool inTopArc = angle >= 25f && angle <= 165f;
            bool inBotArc = angle >= 205f && angle <= 345f;
            float ringA = (inTopArc || inBotArc) ? AaMask(Mathf.Abs(dist - 0.30f) - 0.046f, aa) : 0f;

            // Arrowheads at top-right (25 deg) and bottom-left (205 deg)
            float arrow1 = AaMask(SdTriangle(p, new Vector2(0.77f, 0.62f), new Vector2(0.84f, 0.78f), new Vector2(0.65f, 0.72f)), aa);
            float arrow2 = AaMask(SdTriangle(p, new Vector2(0.23f, 0.38f), new Vector2(0.16f, 0.22f), new Vector2(0.35f, 0.28f)), aa);
            return Mathf.Max(ringA, Mathf.Max(arrow1, arrow2));
        });
    }

    private static Sprite CreateDoorExitIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Left door frame (C-shape)
            float dTop = SdSegment(p, new Vector2(0.18f, 0.82f), new Vector2(0.52f, 0.82f)) - 0.042f;
            float dLeft = SdSegment(p, new Vector2(0.18f, 0.18f), new Vector2(0.18f, 0.82f)) - 0.042f;
            float dBot = SdSegment(p, new Vector2(0.18f, 0.18f), new Vector2(0.52f, 0.18f)) - 0.042f;
            float dRightTop = SdSegment(p, new Vector2(0.52f, 0.68f), new Vector2(0.52f, 0.82f)) - 0.042f;
            float dRightBot = SdSegment(p, new Vector2(0.52f, 0.18f), new Vector2(0.52f, 0.32f)) - 0.042f;

            // Outgoing right arrow
            float dShaft = SdSegment(p, new Vector2(0.40f, 0.50f), new Vector2(0.78f, 0.50f)) - 0.046f;
            float dHead = SdTriangle(p, new Vector2(0.68f, 0.68f), new Vector2(0.88f, 0.50f), new Vector2(0.68f, 0.32f));

            float d = Mathf.Min(dTop, Mathf.Min(dLeft, Mathf.Min(dBot, Mathf.Min(dRightTop, Mathf.Min(dRightBot, Mathf.Min(dShaft, dHead))))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateToggleSwitchSprite(int w, int h, bool isOn)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[w * h];
        float radius = h * 0.46f;
        Vector2 knobCenter = new Vector2(isOn ? w - h * 0.5f : h * 0.5f, h * 0.5f);
        float knobR = h * 0.37f;

        Color trackCol = isOn ? new Color(0.15f, 0.72f, 0.42f, 1f) : new Color(0.24f, 0.31f, 0.40f, 1f);
        Color borderCol = isOn ? new Color(0.98f, 0.82f, 0.34f, 0.90f) : new Color(0.52f, 0.62f, 0.72f, 0.55f);
        Color knobTop = isOn ? new Color(1f, 0.99f, 0.94f, 1f) : new Color(0.84f, 0.86f, 0.88f, 1f);
        Color knobBot = isOn ? new Color(0.92f, 0.88f, 0.74f, 1f) : new Color(0.64f, 0.68f, 0.72f, 1f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float outer = RoundedRectAlpha(x, y, w, h, radius);
                if (outer <= 0.001f)
                {
                    pixels[y * w + x] = Color.clear;
                    continue;
                }
                float inner = RoundedRectAlpha(x - 3, y - 3, w - 6, h - 6, radius - 3);
                Color col = Color.Lerp(borderCol, trackCol, inner);

                float dKnob = Vector2.Distance(new Vector2(x, y), knobCenter);
                float knobA = Mathf.Clamp01(knobR - dKnob + 0.9f);
                if (knobA > 0f)
                {
                    float kt = Mathf.Clamp01((y - (knobCenter.y - knobR)) / (knobR * 2f));
                    Color kCol = Color.Lerp(knobBot, knobTop, kt);
                    col = Color.Lerp(col, kCol, knobA);
                }
                pixels[y * w + x] = new Color(col.r, col.g, col.b, outer);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateBroadcastIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float dist = c.magnitude;
            float a = AaMask(dist - 0.11f, aa);

            // Symmetric left/right broadcast waves (within +/- 45 deg of horizontal axis)
            float horizCos = dist > 0.001f ? Mathf.Abs(c.x) / dist : 0f;
            if (horizCos > 0.62f)
            {
                float wave1 = AaMask(Mathf.Abs(dist - 0.24f) - 0.036f, aa);
                float wave2 = AaMask(Mathf.Abs(dist - 0.37f) - 0.036f, aa);
                float edgeSoft = Mathf.Clamp01((horizCos - 0.62f) * 12f);
                a = Mathf.Max(a, Mathf.Max(wave1, wave2) * edgeSoft);
            }
            return a;
        });
    }

    private static Sprite CreateHouseTableIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Pitched roof
            float dRoof = SdTriangle(p, new Vector2(0.11f, 0.52f), new Vector2(0.50f, 0.88f), new Vector2(0.89f, 0.52f));
            // House body
            float dBody = SdRoundedBox(p - new Vector2(0.50f, 0.34f), new Vector2(0.28f, 0.20f), 0.03f);
            // Cutout door
            float dDoor = SdRoundedBox(p - new Vector2(0.50f, 0.25f), new Vector2(0.085f, 0.12f), 0.02f);
            float outer = AaMask(Mathf.Min(dRoof, dBody), aa);
            return Mathf.Clamp01(outer * (1f - AaMask(dDoor, aa) * 0.85f));
        });
    }

    private static Sprite CreateGridTableIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float a = 0f;
            Vector2[] centers =
            {
                new Vector2(0.32f, 0.68f),
                new Vector2(0.68f, 0.68f),
                new Vector2(0.32f, 0.32f),
                new Vector2(0.68f, 0.32f)
            };
            for (int i = 0; i < centers.Length; i++)
            {
                float d = SdRoundedBox(p - centers[i], new Vector2(0.145f, 0.145f), 0.04f);
                a = Mathf.Max(a, AaMask(d, aa));
            }
            return a;
        });
    }

    private static Sprite CreateUserIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float dHead = Vector2.Distance(p, new Vector2(0.50f, 0.68f)) - 0.165f;
            Vector2 s = new Vector2((p.x - 0.50f) / 0.33f, (p.y - 0.18f) / 0.27f);
            float dShoulders = (s.magnitude - 1f) * 0.30f;
            float bodyA = p.y >= 0.14f ? AaMask(dShoulders, aa) : 0f;
            return Mathf.Max(AaMask(dHead, aa), bodyA);
        });
    }

    private static Sprite CreateLockIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Padlock body
            float dBody = SdRoundedBox(p - new Vector2(0.50f, 0.35f), new Vector2(0.29f, 0.22f), 0.06f);
            // U-shaped shackle arch
            Vector2 archCenter = new Vector2(0.50f, 0.63f);
            float archA = p.y >= 0.63f ? AaMask(Mathf.Abs(Vector2.Distance(p, archCenter) - 0.17f) - 0.044f, aa) : 0f;
            float leftLeg = AaMask(SdSegment(p, new Vector2(0.33f, 0.50f), new Vector2(0.33f, 0.63f)) - 0.044f, aa);
            float rightLeg = AaMask(SdSegment(p, new Vector2(0.67f, 0.50f), new Vector2(0.67f, 0.63f)) - 0.044f, aa);
            // Keyhole cutout
            float dKey = Mathf.Min(
                Vector2.Distance(p, new Vector2(0.50f, 0.38f)) - 0.048f,
                SdSegment(p, new Vector2(0.50f, 0.38f), new Vector2(0.50f, 0.26f)) - 0.028f);
            float solid = Mathf.Max(AaMask(dBody, aa), Mathf.Max(archA, Mathf.Max(leftLeg, rightLeg)));
            return Mathf.Clamp01(solid * (1f - AaMask(dKey, aa) * 0.85f));
        });
    }

    private static Sprite CreateCameraIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float dBody = SdRoundedBox(p - new Vector2(0.50f, 0.44f), new Vector2(0.38f, 0.26f), 0.08f);
            float dTop = SdRoundedBox(p - new Vector2(0.50f, 0.72f), new Vector2(0.16f, 0.075f), 0.03f);
            float bodyA = AaMask(Mathf.Min(dBody, dTop), aa);
            float lensRing = AaMask(Mathf.Abs(Vector2.Distance(p, new Vector2(0.50f, 0.44f)) - 0.135f) - 0.036f, aa);
            float lensHole = AaMask(Vector2.Distance(p, new Vector2(0.50f, 0.44f)) - 0.17f, aa);
            float innerDot = AaMask(Vector2.Distance(p, new Vector2(0.50f, 0.44f)) - 0.068f, aa);
            return Mathf.Clamp01(Mathf.Max(bodyA * (1f - lensHole * 0.85f), Mathf.Max(lensRing, innerDot)));
        });
    }

    private static Sprite CreateTrashIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float dLid = SdRoundedBox(p - new Vector2(0.50f, 0.74f), new Vector2(0.34f, 0.048f), 0.025f);
            float dHandle = SdRoundedBox(p - new Vector2(0.50f, 0.82f), new Vector2(0.13f, 0.042f), 0.02f);
            float dCan = SdRoundedBox(p - new Vector2(0.50f, 0.40f), new Vector2(0.26f, 0.27f), 0.05f);
            float solid = AaMask(Mathf.Min(dLid, Mathf.Min(dHandle, dCan)), aa);
            float s1 = AaMask(SdSegment(p, new Vector2(0.39f, 0.24f), new Vector2(0.39f, 0.56f)) - 0.026f, aa);
            float s2 = AaMask(SdSegment(p, new Vector2(0.50f, 0.24f), new Vector2(0.50f, 0.56f)) - 0.026f, aa);
            float s3 = AaMask(SdSegment(p, new Vector2(0.61f, 0.24f), new Vector2(0.61f, 0.56f)) - 0.026f, aa);
            return Mathf.Clamp01(solid * (1f - Mathf.Max(s1, Mathf.Max(s2, s3)) * 0.78f));
        });
    }

    private static Sprite CreatePaperPlaneIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float tTop = SdTriangle(p, new Vector2(0.12f, 0.54f), new Vector2(0.88f, 0.84f), new Vector2(0.45f, 0.46f));
            float tBot = SdTriangle(p, new Vector2(0.45f, 0.46f), new Vector2(0.88f, 0.84f), new Vector2(0.60f, 0.16f));
            float crease = SdSegment(p, new Vector2(0.44f, 0.46f), new Vector2(0.82f, 0.78f)) - 0.022f;
            float plane = AaMask(Mathf.Min(tTop, tBot), aa);
            return Mathf.Clamp01(plane * (1f - AaMask(crease, aa) * 0.45f));
        });
    }

    private static Sprite CreateCheckIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float d1 = SdSegment(p, new Vector2(0.20f, 0.49f), new Vector2(0.42f, 0.26f)) - 0.068f;
            float d2 = SdSegment(p, new Vector2(0.42f, 0.26f), new Vector2(0.82f, 0.74f)) - 0.068f;
            return AaMask(Mathf.Min(d1, d2), aa);
        });
    }

    private static Sprite CreateBackChevronIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float d1 = SdSegment(p, new Vector2(0.64f, 0.80f), new Vector2(0.32f, 0.50f)) - 0.062f;
            float d2 = SdSegment(p, new Vector2(0.32f, 0.50f), new Vector2(0.64f, 0.20f)) - 0.062f;
            return AaMask(Mathf.Min(d1, d2), aa);
        });
    }

    private static Sprite CreateDominoMiniIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Tilted mini domino tile (rotated 28 degrees)
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float rad = -26f * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            Vector2 q = new Vector2(c.x * cos - c.y * sin, c.x * sin + c.y * cos);

            float dBody = SdRoundedBox(q, new Vector2(0.21f, 0.39f), 0.06f);
            float bodyA = AaMask(dBody, aa);
            float divider = AaMask(SdSegment(q, new Vector2(-0.14f, 0f), new Vector2(0.14f, 0f)) - 0.022f, aa);
            float p1 = AaMask(Vector2.Distance(q, new Vector2(0f, 0.19f)) - 0.052f, aa);
            float p2 = AaMask(Vector2.Distance(q, new Vector2(-0.075f, -0.14f)) - 0.044f, aa);
            float p3 = AaMask(Vector2.Distance(q, new Vector2(0.075f, -0.24f)) - 0.044f, aa);
            float cutouts = Mathf.Max(divider, Mathf.Max(p1, Mathf.Max(p2, p3)));
            return Mathf.Clamp01(bodyA * (1f - cutouts * 0.85f));
        });
    }

    private static Sprite CreateGoogleIconSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        float aa = 1.6f / size;

        Color gRed = new Color(0.918f, 0.263f, 0.208f, 1f);
        Color gYellow = new Color(0.984f, 0.737f, 0.020f, 1f);
        Color gGreen = new Color(0.204f, 0.659f, 0.325f, 1f);
        Color gBlue = new Color(0.259f, 0.522f, 0.957f, 1f);

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                Vector2 c = new Vector2(nx - 0.5f, ny - 0.5f);
                float dist = c.magnitude;
                float angle = Mathf.Atan2(c.y, c.x) * Mathf.Rad2Deg;
                if (angle < 0f) angle += 360f;

                bool inOpenGap = angle > 2f && angle < 42f;
                float ringA = !inOpenGap ? AaMask(Mathf.Abs(dist - 0.31f) - 0.092f, aa) : 0f;
                float barA = AaMask(SdRoundedBox(new Vector2(nx - 0.66f, ny - 0.50f), new Vector2(0.18f, 0.088f), 0.02f), aa)
                           * AaMask(dist - 0.405f, aa);

                float alpha = Mathf.Max(ringA, barA);
                if (alpha <= 0.001f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                Color col;
                if (barA >= ringA || angle >= 312f || angle <= 8f) col = gBlue;
                else if (angle >= 42f && angle < 145f) col = gRed;
                else if (angle >= 145f && angle < 218f) col = gYellow;
                else col = gGreen;

                pixels[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateFacebookIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Clean bold lowercase 'f' silhouette
            float stem = SdSegment(p, new Vector2(0.53f, 0.14f), new Vector2(0.53f, 0.68f)) - 0.072f;
            float arch = p.y >= 0.66f && p.x >= 0.50f
                ? Mathf.Abs(Vector2.Distance(p, new Vector2(0.67f, 0.66f)) - 0.14f) - 0.068f
                : 1f;
            float topTip = SdSegment(p, new Vector2(0.67f, 0.80f), new Vector2(0.75f, 0.80f)) - 0.064f;
            float crossBar = SdSegment(p, new Vector2(0.34f, 0.53f), new Vector2(0.72f, 0.53f)) - 0.064f;
            float d = Mathf.Min(stem, Mathf.Min(arch, Mathf.Min(topTip, crossBar)));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateDownloadUpdateIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Downward arrow shaft + arrowhead
            float shaft = SdSegment(p, new Vector2(0.50f, 0.84f), new Vector2(0.50f, 0.42f)) - 0.062f;
            float head = SdTriangle(p, new Vector2(0.28f, 0.50f), new Vector2(0.72f, 0.50f), new Vector2(0.50f, 0.28f));

            // Bottom download tray (U-bracket)
            float trayBase = SdSegment(p, new Vector2(0.18f, 0.18f), new Vector2(0.82f, 0.18f)) - 0.052f;
            float trayLeft = SdSegment(p, new Vector2(0.18f, 0.18f), new Vector2(0.18f, 0.34f)) - 0.052f;
            float trayRight = SdSegment(p, new Vector2(0.82f, 0.18f), new Vector2(0.82f, 0.34f)) - 0.052f;

            float d = Mathf.Min(shaft, Mathf.Min(head, Mathf.Min(trayBase, Mathf.Min(trayLeft, trayRight))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateGearIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.5f, 0.5f);
            float dist = c.magnitude;
            float angle = Mathf.Atan2(c.y, c.x);

            // Outer toothed wheel (8 bold teeth)
            float teethWave = Mathf.Cos(angle * 8f);
            float outerR = 0.34f + Mathf.Clamp01(teethWave * 2.2f) * 0.085f;
            float wheel = AaMask(dist - outerR, aa);

            // Inner cutout ring
            float hole = AaMask(dist - 0.145f, aa);
            return Mathf.Clamp01(wheel * (1f - hole));
        });
    }

    private static Sprite CreateUndoRedoIconSprite(int size, bool mirrorHorizontal)
    {
        return BuildMonochromeIcon(size, (rawP, aa) =>
        {
            Vector2 p = mirrorHorizontal ? new Vector2(1f - rawP.x, rawP.y) : rawP;
            // Curved return shaft: top bar going left + semicircular right loop + lower return bar
            float stroke = 0.052f;
            float dTopBar = SdSegment(p, new Vector2(0.32f, 0.66f), new Vector2(0.58f, 0.66f)) - stroke;
            float dBotBar = SdSegment(p, new Vector2(0.36f, 0.28f), new Vector2(0.58f, 0.28f)) - stroke;

            // Semicircular right-side arc centered at (0.58, 0.47) with radius 0.19
            Vector2 arcCenter = new Vector2(0.58f, 0.47f);
            float dArc = p.x >= 0.56f
                ? Mathf.Abs(Vector2.Distance(p, arcCenter) - 0.19f) - stroke
                : 1f;

            // Left-pointing arrowhead at (0.16, 0.66)
            float dHead = SdTriangle(
                p,
                new Vector2(0.14f, 0.66f),
                new Vector2(0.38f, 0.84f),
                new Vector2(0.38f, 0.48f));

            float d = Mathf.Min(dTopBar, Mathf.Min(dBotBar, Mathf.Min(dArc, dHead)));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateRecenterIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float s = 0.044f;
            // Four crisp framing corner brackets
            float tl = Mathf.Min(
                SdSegment(p, new Vector2(0.18f, 0.82f), new Vector2(0.38f, 0.82f)) - s,
                SdSegment(p, new Vector2(0.18f, 0.82f), new Vector2(0.18f, 0.62f)) - s);
            float tr = Mathf.Min(
                SdSegment(p, new Vector2(0.82f, 0.82f), new Vector2(0.62f, 0.82f)) - s,
                SdSegment(p, new Vector2(0.82f, 0.82f), new Vector2(0.82f, 0.62f)) - s);
            float bl = Mathf.Min(
                SdSegment(p, new Vector2(0.18f, 0.18f), new Vector2(0.38f, 0.18f)) - s,
                SdSegment(p, new Vector2(0.18f, 0.18f), new Vector2(0.18f, 0.38f)) - s);
            float br = Mathf.Min(
                SdSegment(p, new Vector2(0.82f, 0.18f), new Vector2(0.62f, 0.18f)) - s,
                SdSegment(p, new Vector2(0.82f, 0.18f), new Vector2(0.82f, 0.38f)) - s);

            // Center target ring + center dot
            float distCenter = Vector2.Distance(p, new Vector2(0.50f, 0.50f));
            float ring = Mathf.Abs(distCenter - 0.17f) - 0.036f;
            float dot = distCenter - 0.068f;

            float d = Mathf.Min(tl, Mathf.Min(tr, Mathf.Min(bl, Mathf.Min(br, Mathf.Min(ring, dot)))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateGridLinesIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float stroke = 0.034f;
            float outerStroke = 0.040f;
            // Outer rounded frame
            float outerBox = Mathf.Abs(SdRoundedBox(p - new Vector2(0.50f, 0.50f), new Vector2(0.34f, 0.34f), 0.06f)) - outerStroke;
            // Two interior vertical lines & two interior horizontal lines (3x3 alignment grid)
            float v1 = SdSegment(p, new Vector2(0.39f, 0.18f), new Vector2(0.39f, 0.82f)) - stroke;
            float v2 = SdSegment(p, new Vector2(0.61f, 0.18f), new Vector2(0.61f, 0.82f)) - stroke;
            float h1 = SdSegment(p, new Vector2(0.18f, 0.39f), new Vector2(0.82f, 0.39f)) - stroke;
            float h2 = SdSegment(p, new Vector2(0.18f, 0.61f), new Vector2(0.82f, 0.61f)) - stroke;

            float d = Mathf.Min(outerBox, Mathf.Min(v1, Mathf.Min(v2, Mathf.Min(h1, h2))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateLabelAaIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float s = 0.042f;
            // Capital 'A' on left
            float aLeft = SdSegment(p, new Vector2(0.14f, 0.24f), new Vector2(0.32f, 0.78f)) - s;
            float aRight = SdSegment(p, new Vector2(0.32f, 0.78f), new Vector2(0.50f, 0.24f)) - s;
            float aBar = SdSegment(p, new Vector2(0.21f, 0.42f), new Vector2(0.43f, 0.42f)) - 0.036f;

            // Lowercase 'a' on right (bowl + right stem + top arch)
            float stem = SdSegment(p, new Vector2(0.82f, 0.24f), new Vector2(0.82f, 0.54f)) - 0.040f;
            float topArch = p.y >= 0.50f
                ? Mathf.Abs(Vector2.Distance(p, new Vector2(0.71f, 0.50f)) - 0.11f) - 0.038f
                : 1f;
            float bowlCenterDist = Vector2.Distance(new Vector2((p.x - 0.70f) * 0.92f, p.y - 0.34f), Vector2.zero);
            float bowl = Mathf.Abs(bowlCenterDist - 0.11f) - 0.036f;

            float d = Mathf.Min(aLeft, Mathf.Min(aRight, Mathf.Min(aBar, Mathf.Min(stem, Mathf.Min(topArch, bowl)))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateRotateCwIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            Vector2 c = p - new Vector2(0.50f, 0.50f);
            float dist = c.magnitude;
            float angle = Mathf.Atan2(c.y, c.x) * Mathf.Rad2Deg;
            if (angle < 0f) angle += 360f;

            // 270-degree circular arc leaving a gap near upper-right (15..90 deg)
            bool inArc = angle >= 65f || angle <= 15f;
            float ring = inArc ? Mathf.Abs(dist - 0.29f) - 0.048f : 1f;
            // Clockwise arrowhead pointing down-right at top-right of arc
            float head = SdTriangle(
                p,
                new Vector2(0.84f, 0.52f),
                new Vector2(0.64f, 0.74f),
                new Vector2(0.58f, 0.48f));
            return AaMask(Mathf.Min(ring, head), aa);
        });
    }

    private static Sprite CreateSandboxGridTileSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Repeat;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool isMajorEdge = x < 2 || y < 2;
                bool isCrossTick = (x < 6 && y < 6);
                float alpha = isCrossTick ? 0.55f : (isMajorEdge ? 0.28f : 0f);
                pixels[y * size + x] = alpha > 0f ? new Color(1f, 1f, 1f, alpha) : Color.clear;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateScaleIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float s = 0.044f;
            // Diagonal two-headed expand arrow (bottom-left to top-right)
            float shaft = SdSegment(p, new Vector2(0.24f, 0.24f), new Vector2(0.76f, 0.76f)) - s;
            // Top-right corner bracket arrowhead
            float trH = SdSegment(p, new Vector2(0.54f, 0.80f), new Vector2(0.80f, 0.80f)) - s;
            float trV = SdSegment(p, new Vector2(0.80f, 0.80f), new Vector2(0.80f, 0.54f)) - s;
            // Bottom-left corner bracket arrowhead
            float blH = SdSegment(p, new Vector2(0.20f, 0.20f), new Vector2(0.46f, 0.20f)) - s;
            float blV = SdSegment(p, new Vector2(0.20f, 0.20f), new Vector2(0.20f, 0.46f)) - s;
            float d = Mathf.Min(shaft, Mathf.Min(trH, Mathf.Min(trV, Mathf.Min(blH, blV))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateFlipIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Center vertical mirror axis (dashed line)
            float axis = Mathf.Min(
                SdSegment(p, new Vector2(0.50f, 0.16f), new Vector2(0.50f, 0.34f)) - 0.028f,
                Mathf.Min(
                    SdSegment(p, new Vector2(0.50f, 0.43f), new Vector2(0.50f, 0.57f)) - 0.028f,
                    SdSegment(p, new Vector2(0.50f, 0.66f), new Vector2(0.50f, 0.84f)) - 0.028f));

            // Left solid flipped half-triangle
            float leftTri = SdTriangle(p, new Vector2(0.16f, 0.24f), new Vector2(0.41f, 0.76f), new Vector2(0.41f, 0.24f));
            // Right outlined mirrored half-triangle
            float r1 = SdSegment(p, new Vector2(0.59f, 0.76f), new Vector2(0.84f, 0.24f)) - 0.036f;
            float r2 = SdSegment(p, new Vector2(0.84f, 0.24f), new Vector2(0.59f, 0.24f)) - 0.036f;
            float r3 = SdSegment(p, new Vector2(0.59f, 0.24f), new Vector2(0.59f, 0.76f)) - 0.036f;
            float rightOutline = Mathf.Min(r1, Mathf.Min(r2, r3));

            return AaMask(Mathf.Min(axis, Mathf.Min(leftTri, rightOutline)), aa);
        });
    }

    private static Sprite CreateDuplicateIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Back offset rounded card (outlined)
            float backOuter = SdRoundedBox(p - new Vector2(0.39f, 0.61f), new Vector2(0.24f, 0.26f), 0.06f);
            float backStroke = Mathf.Abs(backOuter) - 0.038f;
            // Front offset rounded card (solid with subtle inner hollow)
            float frontBox = SdRoundedBox(p - new Vector2(0.61f, 0.39f), new Vector2(0.24f, 0.26f), 0.06f);
            float frontMask = AaMask(frontBox, aa);
            float frontCut = AaMask(SdRoundedBox(p - new Vector2(0.61f, 0.39f), new Vector2(0.15f, 0.17f), 0.03f), aa);
            float frontRing = Mathf.Clamp01(frontMask * (1f - frontCut * 0.68f));
            // Hide back stroke behind front card
            float backA = AaMask(backStroke, aa) * (1f - AaMask(frontBox - 0.04f, aa));
            // Plus sign inside front card
            float plusH = SdSegment(p, new Vector2(0.53f, 0.39f), new Vector2(0.69f, 0.39f)) - 0.030f;
            float plusV = SdSegment(p, new Vector2(0.61f, 0.31f), new Vector2(0.61f, 0.47f)) - 0.030f;
            float plusA = AaMask(Mathf.Min(plusH, plusV), aa);
            return Mathf.Clamp01(Mathf.Max(backA, Mathf.Max(frontRing, plusA)));
        });
    }

    private static Sprite CreateUnlockIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Padlock body (matches IconLockSprite proportions)
            float dBody = SdRoundedBox(p - new Vector2(0.50f, 0.35f), new Vector2(0.29f, 0.22f), 0.06f);
            // Open shackle shifted right so left leg is clearly lifted/open
            Vector2 archCenter = new Vector2(0.60f, 0.65f);
            float archA = p.y >= 0.65f ? AaMask(Mathf.Abs(Vector2.Distance(p, archCenter) - 0.16f) - 0.044f, aa) : 0f;
            float rightLeg = AaMask(SdSegment(p, new Vector2(0.76f, 0.56f), new Vector2(0.76f, 0.65f)) - 0.044f, aa);
            float leftLeg = AaMask(SdSegment(p, new Vector2(0.44f, 0.50f), new Vector2(0.44f, 0.65f)) - 0.044f, aa);
            // Keyhole cutout
            float dKey = Mathf.Min(
                Vector2.Distance(p, new Vector2(0.50f, 0.38f)) - 0.048f,
                SdSegment(p, new Vector2(0.50f, 0.38f), new Vector2(0.50f, 0.26f)) - 0.028f);
            float solid = Mathf.Max(AaMask(dBody, aa), Mathf.Max(archA, Mathf.Max(leftLeg, rightLeg)));
            return Mathf.Clamp01(solid * (1f - AaMask(dKey, aa) * 0.85f));
        });
    }

    private static Sprite CreateBringFrontIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Back square (lower-left, outlined)
            float backBox = Mathf.Abs(SdRoundedBox(p - new Vector2(0.36f, 0.36f), new Vector2(0.21f, 0.21f), 0.04f)) - 0.036f;
            // Front square (upper-right, bold solid)
            float frontBox = SdRoundedBox(p - new Vector2(0.60f, 0.60f), new Vector2(0.23f, 0.23f), 0.05f);
            float backA = AaMask(backBox, aa) * (1f - AaMask(frontBox - 0.04f, aa));
            float frontA = AaMask(frontBox, aa);
            // Small upward chevron cutout inside front square
            float c1 = SdSegment(p, new Vector2(0.51f, 0.56f), new Vector2(0.60f, 0.66f)) - 0.032f;
            float c2 = SdSegment(p, new Vector2(0.60f, 0.66f), new Vector2(0.69f, 0.56f)) - 0.032f;
            float chevCut = AaMask(Mathf.Min(c1, c2), aa);
            return Mathf.Clamp01(Mathf.Max(backA, frontA * (1f - chevCut * 0.85f)));
        });
    }

    private static Sprite CreateSendBackIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Front square (upper-left, outlined)
            float frontBox = Mathf.Abs(SdRoundedBox(p - new Vector2(0.38f, 0.62f), new Vector2(0.21f, 0.21f), 0.04f)) - 0.036f;
            // Back/bottom square (lower-right, solid with downward chevron cutout)
            float backBox = SdRoundedBox(p - new Vector2(0.62f, 0.38f), new Vector2(0.23f, 0.23f), 0.05f);
            float frontA = AaMask(frontBox, aa);
            float backA = AaMask(backBox, aa) * (1f - AaMask(SdRoundedBox(p - new Vector2(0.38f, 0.62f), new Vector2(0.23f, 0.23f), 0.04f), aa));
            float c1 = SdSegment(p, new Vector2(0.53f, 0.42f), new Vector2(0.62f, 0.32f)) - 0.032f;
            float c2 = SdSegment(p, new Vector2(0.62f, 0.32f), new Vector2(0.71f, 0.42f)) - 0.032f;
            float chevCut = AaMask(Mathf.Min(c1, c2), aa);
            return Mathf.Clamp01(Mathf.Max(frontA, backA * (1f - chevCut * 0.85f)));
        });
    }

    /// <summary>
    /// Creates a crisp circular dark-navy (#0D2238) and gold (#E8B931) rotation dial
    /// with 72 compass tick marks (major every 45 deg, medium every 15 deg, fine every 5 deg)
    /// and a 12-o'clock reference marker.
    /// </summary>
    private static Sprite CreateRotationWheelDialSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        float c = (size - 1) * 0.5f;
        float maxR = c - 2f;
        float aa = 1.35f / maxR;

        Color navyCore = new Color(13f / 255f, 34f / 255f, 56f / 255f, 0.96f);
        Color navyTrack = new Color(9f / 255f, 24f / 255f, 42f / 255f, 0.98f);
        Color gold = OrientationGold; // #E8B931
        Color goldBright = new Color(1f, 0.89f, 0.48f, 1f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 v = new Vector2((x - c) / maxR, (y - c) / maxR);
                float r = v.magnitude;
                if (r > 1.02f)
                {
                    pixels[y * size + x] = Color.clear;
                    continue;
                }

                float outerDisc = AaMask(r - 0.99f, aa);
                float outerGoldRing = AaMask(Mathf.Abs(r - 0.96f) - 0.028f, aa);
                float trackBand = AaMask(r - 0.93f, aa) * (1f - AaMask(r - 0.66f, aa));
                float innerGoldRing = AaMask(Mathf.Abs(r - 0.65f) - 0.018f, aa);
                float innerDisc = AaMask(r - 0.64f, aa);

                // Compass angle in [0, 360) with 0 deg at 12 o'clock
                float deg = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
                if (deg < 0f) deg += 360f;

                // 72 tick marks (every 5 degrees)
                float nearest5 = Mathf.Round(deg / 5f) * 5f;
                int tickIdx = Mathf.RoundToInt(nearest5) % 360;
                float angDistDeg = Mathf.Abs(Mathf.DeltaAngle(deg, nearest5));
                float arcPxDist = (angDistDeg * Mathf.Deg2Rad) * r;

                bool isCardinal = (tickIdx % 90) == 0;
                bool isMajor45 = (tickIdx % 45) == 0;
                bool isMed15 = (tickIdx % 15) == 0;

                float tickInnerR = isCardinal ? 0.72f : (isMajor45 ? 0.76f : (isMed15 ? 0.81f : 0.855f));
                float tickOuterR = 0.92f;
                float tickHalfW = isCardinal ? 0.017f : (isMajor45 ? 0.013f : (isMed15 ? 0.010f : 0.007f));
                float tickAlpha = 0f;
                if (r >= tickInnerR && r <= tickOuterR)
                {
                    float radialFade = AaMask(tickInnerR - r, aa) * AaMask(r - tickOuterR, aa);
                    tickAlpha = AaMask(arcPxDist - tickHalfW, aa) * radialFade * (isMajor45 ? 0.95f : (isMed15 ? 0.65f : 0.36f));
                }

                Color col = Color.Lerp(navyTrack, navyCore, innerDisc);
                float alpha = outerDisc * Mathf.Lerp(navyTrack.a, navyCore.a, innerDisc);

                // Subtle ring groove highlight
                if (trackBand > 0.001f)
                {
                    col = Color.Lerp(col, new Color(0.11f, 0.25f, 0.40f, 1f), trackBand * 0.22f);
                }

                // Apply tick marks
                if (tickAlpha > 0.001f)
                {
                    Color tickCol = isCardinal ? goldBright : gold;
                    col = Color.Lerp(col, tickCol, tickAlpha);
                    alpha = Mathf.Max(alpha, tickAlpha);
                }

                // Apply outer & inner gold rings
                float rings = Mathf.Max(outerGoldRing, innerGoldRing * 0.75f);
                if (rings > 0.001f)
                {
                    col = Color.Lerp(col, gold, rings);
                    alpha = Mathf.Max(alpha, rings);
                }

                pixels[y * size + x] = new Color(col.r, col.g, col.b, Mathf.Clamp01(alpha));
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite CreateMultiSelectIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            float s = 0.036f;
            // Four crisp corner handles
            float c1 = SdRoundedBox(p - new Vector2(0.20f, 0.80f), new Vector2(0.065f, 0.065f), 0.02f);
            float c2 = SdRoundedBox(p - new Vector2(0.80f, 0.80f), new Vector2(0.065f, 0.065f), 0.02f);
            float c3 = SdRoundedBox(p - new Vector2(0.20f, 0.20f), new Vector2(0.065f, 0.065f), 0.02f);
            float c4 = SdRoundedBox(p - new Vector2(0.80f, 0.20f), new Vector2(0.065f, 0.065f), 0.02f);

            // Dashed edges between corners (top, bottom, left, right)
            float dTop = Mathf.Min(
                SdSegment(p, new Vector2(0.35f, 0.80f), new Vector2(0.45f, 0.80f)) - s,
                SdSegment(p, new Vector2(0.55f, 0.80f), new Vector2(0.65f, 0.80f)) - s);
            float dBot = Mathf.Min(
                SdSegment(p, new Vector2(0.35f, 0.20f), new Vector2(0.45f, 0.20f)) - s,
                SdSegment(p, new Vector2(0.55f, 0.20f), new Vector2(0.65f, 0.20f)) - s);
            float dLeft = Mathf.Min(
                SdSegment(p, new Vector2(0.20f, 0.35f), new Vector2(0.20f, 0.45f)) - s,
                SdSegment(p, new Vector2(0.20f, 0.55f), new Vector2(0.20f, 0.65f)) - s);
            float dRight = Mathf.Min(
                SdSegment(p, new Vector2(0.80f, 0.35f), new Vector2(0.80f, 0.45f)) - s,
                SdSegment(p, new Vector2(0.80f, 0.55f), new Vector2(0.80f, 0.65f)) - s);

            // Subtle inner check/selection dots representing multi-items
            float inner1 = SdRoundedBox(p - new Vector2(0.41f, 0.56f), new Vector2(0.07f, 0.11f), 0.025f);
            float inner2 = SdRoundedBox(p - new Vector2(0.60f, 0.44f), new Vector2(0.07f, 0.11f), 0.025f);

            float corners = Mathf.Min(c1, Mathf.Min(c2, Mathf.Min(c3, c4)));
            float dashes = Mathf.Min(dTop, Mathf.Min(dBot, Mathf.Min(dLeft, dRight)));
            float inners = Mathf.Min(inner1, inner2);
            return Mathf.Max(AaMask(Mathf.Min(corners, dashes), aa), AaMask(inners, aa) * 0.72f);
        });
    }

    private static Sprite CreateMagnetIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Horseshoe U-magnet opening upward (y >= 0.48 legs, y < 0.48 semicircular bend)
            Vector2 bendCenter = new Vector2(0.50f, 0.46f);
            float legStroke = 0.082f;

            float dArc = p.y <= 0.46f
                ? Mathf.Abs(Vector2.Distance(p, bendCenter) - 0.25f) - legStroke
                : 1f;
            float dLeftLeg = SdSegment(p, new Vector2(0.25f, 0.46f), new Vector2(0.25f, 0.76f)) - legStroke;
            float dRightLeg = SdSegment(p, new Vector2(0.75f, 0.46f), new Vector2(0.75f, 0.76f)) - legStroke;

            float body = AaMask(Mathf.Min(dArc, Mathf.Min(dLeftLeg, dRightLeg)), aa);

            // Crisp horizontal pole band cutouts near top of each leg
            float bandL = AaMask(SdSegment(p, new Vector2(0.15f, 0.66f), new Vector2(0.35f, 0.66f)) - 0.026f, aa);
            float bandR = AaMask(SdSegment(p, new Vector2(0.65f, 0.66f), new Vector2(0.85f, 0.66f)) - 0.026f, aa);

            return Mathf.Clamp01(body * (1f - Mathf.Max(bandL, bandR) * 0.85f));
        });
    }

    private static Sprite CreateGhostHudIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Phone wireframe bezel
            float outerFrame = Mathf.Abs(SdRoundedBox(p - new Vector2(0.50f, 0.50f), new Vector2(0.30f, 0.40f), 0.07f)) - 0.032f;
            // Top score bar wireframe
            float topBar = SdRoundedBox(p - new Vector2(0.50f, 0.79f), new Vector2(0.22f, 0.036f), 0.015f);
            // Opponent flank badges
            float oppL = SdRoundedBox(p - new Vector2(0.31f, 0.63f), new Vector2(0.055f, 0.032f), 0.012f);
            float oppR = SdRoundedBox(p - new Vector2(0.69f, 0.63f), new Vector2(0.055f, 0.032f), 0.012f);
            // Bottom hand rack wireframe
            float bottomRack = SdRoundedBox(p - new Vector2(0.50f, 0.21f), new Vector2(0.22f, 0.065f), 0.02f);

            float d = Mathf.Min(outerFrame, Mathf.Min(topBar, Mathf.Min(oppL, Mathf.Min(oppR, bottomRack))));
            return AaMask(d, aa);
        });
    }

    private static Sprite CreateSaveLoadIconSprite(int size)
    {
        return BuildMonochromeIcon(size, (p, aa) =>
        {
            // Classic crisp diskette outline with chamfered top-right corner
            float outer = SdRoundedBox(p - new Vector2(0.50f, 0.50f), new Vector2(0.34f, 0.34f), 0.05f);
            float chamferCut = (p.x + p.y) - 1.54f; // trims top-right corner cleanly
            float body = AaMask(Mathf.Max(outer, chamferCut), aa);

            // Top metal shutter cutout
            float topShutter = AaMask(SdRoundedBox(p - new Vector2(0.46f, 0.72f), new Vector2(0.16f, 0.09f), 0.02f), aa);
            // Bottom label pocket cutout
            float botLabel = AaMask(SdRoundedBox(p - new Vector2(0.50f, 0.31f), new Vector2(0.21f, 0.12f), 0.025f), aa);
            // Tiny shutter notch
            float notch = AaMask(SdRoundedBox(p - new Vector2(0.54f, 0.72f), new Vector2(0.035f, 0.055f), 0.01f), aa);

            float cutouts = Mathf.Max(topShutter * (1f - notch), botLabel);
            return Mathf.Clamp01(body * (1f - cutouts * 0.82f));
        });
    }
}

public sealed class RoatanThemeDefinition
{
    public string Id { get; }
    public string DisplayName { get; }
    public string Subtitle { get; }
    public bool IsUnlocked { get; }
    public string BadgeText { get; }
    public Color TableCenterColor { get; }
    public Color TableEdgeColor { get; }
    public Color WoodOuterColor { get; }
    public Color WoodInnerColor { get; }
    public Color AccentGoldColor { get; }
    public Color TileFaceColor { get; }
    public Color CardBgColor { get; }

    public RoatanThemeDefinition(
        string id,
        string displayName,
        string subtitle,
        bool isUnlocked,
        string badgeText,
        Color tableCenterColor,
        Color tableEdgeColor,
        Color woodOuterColor,
        Color woodInnerColor,
        Color accentGoldColor,
        Color tileFaceColor,
        Color cardBgColor)
    {
        Id = id;
        DisplayName = displayName;
        Subtitle = subtitle;
        IsUnlocked = isUnlocked;
        BadgeText = badgeText;
        TableCenterColor = tableCenterColor;
        TableEdgeColor = tableEdgeColor;
        WoodOuterColor = woodOuterColor;
        WoodInnerColor = woodInnerColor;
        AccentGoldColor = accentGoldColor;
        TileFaceColor = tileFaceColor;
        CardBgColor = cardBgColor;
    }
}

/// <summary>
/// Theme catalog foundation for Roatan Domino.
/// Classic Roatan is unlocked by default; premium swatches are registered here
/// so future VIP theme switching plugs directly into the palette system.
/// </summary>
public static class RoatanThemeCatalog
{
    public const string ClassicRoatanId = "classic_roatan";
    public const string MahoganyGoldId = "mahogany_gold";
    public const string CaribbeanNightId = "caribbean_night";
    public const string ObsidianBonesId = "obsidian_bones";

    public static readonly RoatanThemeDefinition ClassicRoatan = new RoatanThemeDefinition(
        id: ClassicRoatanId,
        displayName: "Classic Roatan",
        subtitle: "Classic Roatan Teal & Ivory",
        isUnlocked: true,
        badgeText: "ACTIVE",
        tableCenterColor: new Color(0.08f, 0.53f, 0.54f, 1f),
        tableEdgeColor: new Color(0.03f, 0.25f, 0.30f, 1f),
        woodOuterColor: new Color(0.36f, 0.20f, 0.10f, 1f),
        woodInnerColor: new Color(0.24f, 0.13f, 0.06f, 1f),
        accentGoldColor: new Color(0.98f, 0.76f, 0.16f, 1f),
        tileFaceColor: new Color(0.98f, 0.96f, 0.91f, 1f),
        cardBgColor: new Color(0.055f, 0.118f, 0.204f, 0.97f));

    public static readonly RoatanThemeDefinition MahoganyGold = new RoatanThemeDefinition(
        id: MahoganyGoldId,
        displayName: "Mahogany & Gold",
        subtitle: "Rich Mahogany & Burnished Gold",
        isUnlocked: false,
        badgeText: "VIP / COMING SOON",
        tableCenterColor: new Color(0.38f, 0.15f, 0.09f, 1f),
        tableEdgeColor: new Color(0.18f, 0.07f, 0.04f, 1f),
        woodOuterColor: new Color(0.56f, 0.34f, 0.12f, 1f),
        woodInnerColor: new Color(0.32f, 0.17f, 0.06f, 1f),
        accentGoldColor: new Color(1.00f, 0.82f, 0.28f, 1f),
        tileFaceColor: new Color(0.98f, 0.93f, 0.82f, 1f),
        cardBgColor: new Color(0.17f, 0.09f, 0.07f, 0.97f));

    public static readonly RoatanThemeDefinition CaribbeanNight = new RoatanThemeDefinition(
        id: CaribbeanNightId,
        displayName: "Caribbean Night",
        subtitle: "Midnight Reef & Lagoon Cyan",
        isUnlocked: false,
        badgeText: "VIP / COMING SOON",
        tableCenterColor: new Color(0.05f, 0.18f, 0.36f, 1f),
        tableEdgeColor: new Color(0.02f, 0.07f, 0.18f, 1f),
        woodOuterColor: new Color(0.10f, 0.24f, 0.38f, 1f),
        woodInnerColor: new Color(0.05f, 0.12f, 0.22f, 1f),
        accentGoldColor: new Color(0.24f, 0.88f, 0.96f, 1f),
        tileFaceColor: new Color(0.92f, 0.97f, 1.00f, 1f),
        cardBgColor: new Color(0.04f, 0.09f, 0.20f, 0.97f));

    public static readonly RoatanThemeDefinition ObsidianBones = new RoatanThemeDefinition(
        id: ObsidianBonesId,
        displayName: "Obsidian Bones",
        subtitle: "Obsidian Felt & Gold Bones",
        isUnlocked: false,
        badgeText: "VIP / COMING SOON",
        tableCenterColor: new Color(0.13f, 0.15f, 0.18f, 1f),
        tableEdgeColor: new Color(0.05f, 0.06f, 0.08f, 1f),
        woodOuterColor: new Color(0.24f, 0.24f, 0.26f, 1f),
        woodInnerColor: new Color(0.11f, 0.11f, 0.13f, 1f),
        accentGoldColor: new Color(0.96f, 0.78f, 0.30f, 1f),
        tileFaceColor: new Color(0.16f, 0.18f, 0.21f, 1f),
        cardBgColor: new Color(0.08f, 0.09f, 0.12f, 0.97f));

    public static readonly RoatanThemeDefinition[] Themes =
    {
        ClassicRoatan,
        MahoganyGold,
        CaribbeanNight,
        ObsidianBones
    };

    public static RoatanThemeDefinition FindById(string themeId)
    {
        if (string.IsNullOrWhiteSpace(themeId)) return null;
        for (int i = 0; i < Themes.Length; i++)
        {
            if (string.Equals(Themes[i].Id, themeId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Themes[i];
            }
        }
        return null;
    }

    public static bool IsThemeEnabled(string themeId)
    {
        return RoatanRemoteConfigManager.IsThemeEnabledStatic(themeId);
    }

    public static bool IsThemeUnlocked(string themeId)
    {
        return RoatanRemoteConfigManager.IsThemeUnlockedStatic(themeId, out _);
    }

    public static bool IsThemeUnlocked(string themeId, out ThemeCatalogItemDto liveItem)
    {
        return RoatanRemoteConfigManager.IsThemeUnlockedStatic(themeId, out liveItem);
    }

    public static string GetLiveDisplayName(RoatanThemeDefinition def)
    {
        if (def == null) return ClassicRoatan.DisplayName;
        ThemeCatalogItemDto live = RoatanRemoteConfigManager.GetThemeCatalogItemStatic(def.Id);
        return (live != null && !string.IsNullOrWhiteSpace(live.DisplayName))
            ? live.DisplayName.Trim()
            : def.DisplayName;
    }

    public static string GetLiveBadgeText(RoatanThemeDefinition def, string activeThemeId)
    {
        if (def == null) return "ACTIVE";
        bool unlocked = IsThemeUnlocked(def.Id, out ThemeCatalogItemDto live);
        if (live != null && !live.Enabled)
        {
            return "DISABLED";
        }
        if (unlocked && string.Equals(def.Id, activeThemeId, StringComparison.OrdinalIgnoreCase))
        {
            return "ACTIVE";
        }
        if (unlocked)
        {
            return "UNLOCKED";
        }
        return RoatanRemoteConfigManager.FormatThemeCompactBadgePrice(live);
    }

    public static RoatanThemeDefinition GetUnlockedOrDefault(string themeId)
    {
        RoatanThemeDefinition found = FindById(themeId);
        if (found != null && IsThemeUnlocked(found.Id))
        {
            return found;
        }

        if (IsThemeUnlocked(ClassicRoatanId))
        {
            return ClassicRoatan;
        }

        for (int i = 0; i < Themes.Length; i++)
        {
            if (IsThemeUnlocked(Themes[i].Id))
            {
                return Themes[i];
            }
        }

        return ClassicRoatan;
    }
}
