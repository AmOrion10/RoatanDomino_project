using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Isolated table mode for Domino Sandbox Studio.
/// Dynamic frames all placed tiles automatically; Static renders fixed portrait table bounds.
/// </summary>
public enum SandboxTableMode
{
    Dynamic = 0,
    Static = 1
}

/// <summary>
/// Display unit mode for Domino Sandbox Studio Table Edge Rulers and Pocket Ruler.
/// Tiles measures in domino tile lengths (1.00x = 124 board units); GridUnits measures in raw board grid units.
/// </summary>
public enum SandboxRulerUnitMode
{
    Tiles = 0,
    GridUnits = 1
}

/// <summary>
/// Serializable state for the draggable, rotatable, resizable board-space Pocket Ruler.
/// Persists cleanly both via PlayerPrefs and inside SandboxLayoutSnapshot JSON without breaking older saves.
/// </summary>
[Serializable]
public class SandboxPocketRulerData
{
    public const string PrefVisibleKey = "RoatanSandbox_PocketRulerVisible";
    public const string PrefPosXKey = "RoatanSandbox_PocketRulerPosX";
    public const string PrefPosYKey = "RoatanSandbox_PocketRulerPosY";
    public const string PrefAngleKey = "RoatanSandbox_PocketRulerAngle";
    public const string PrefLengthTilesKey = "RoatanSandbox_PocketRulerLengthTiles";

    public const float MinLengthTiles = 2f;
    public const float MaxLengthTiles = 16f;
    public const float DefaultLengthTiles = 4f;
    public const float SnapIncrementTiles = 0.25f;

    public bool HasSavedState;
    public bool IsVisible;
    public Vector2 Position;
    public float AngleDegrees;
    public float LengthTiles = DefaultLengthTiles;

    public SandboxPocketRulerData()
    {
        HasSavedState = false;
        IsVisible = false;
        Position = new Vector2(-DefaultLengthTiles * 62f, 0f);
        AngleDegrees = 0f;
        LengthTiles = DefaultLengthTiles;
    }

    public void Sanitize()
    {
        AngleDegrees = SandboxTileData.NormalizeAngle(AngleDegrees);
        LengthTiles = Mathf.Clamp(
            LengthTiles > 0.1f ? LengthTiles : DefaultLengthTiles,
            MinLengthTiles,
            MaxLengthTiles);
        if (float.IsNaN(Position.x) || float.IsInfinity(Position.x)) Position.x = 0f;
        if (float.IsNaN(Position.y) || float.IsInfinity(Position.y)) Position.y = 0f;
    }

    public SandboxPocketRulerData Clone()
    {
        SandboxPocketRulerData copy = new SandboxPocketRulerData
        {
            HasSavedState = HasSavedState,
            IsVisible = IsVisible,
            Position = Position,
            AngleDegrees = AngleDegrees,
            LengthTiles = LengthTiles
        };
        copy.Sanitize();
        return copy;
    }

    public static SandboxPocketRulerData LoadFromPrefs()
    {
        float len = PlayerPrefs.GetFloat(PrefLengthTilesKey, DefaultLengthTiles);
        float defaultX = -Mathf.Clamp(len, MinLengthTiles, MaxLengthTiles) * 62f;
        SandboxPocketRulerData data = new SandboxPocketRulerData
        {
            HasSavedState = true,
            IsVisible = PlayerPrefs.GetInt(PrefVisibleKey, 0) == 1,
            Position = new Vector2(
                PlayerPrefs.GetFloat(PrefPosXKey, defaultX),
                PlayerPrefs.GetFloat(PrefPosYKey, 0f)),
            AngleDegrees = PlayerPrefs.GetFloat(PrefAngleKey, 0f),
            LengthTiles = len
        };
        data.Sanitize();
        return data;
    }

    public void SaveToPrefs()
    {
        Sanitize();
        PlayerPrefs.SetInt(PrefVisibleKey, IsVisible ? 1 : 0);
        PlayerPrefs.SetFloat(PrefPosXKey, Position.x);
        PlayerPrefs.SetFloat(PrefPosYKey, Position.y);
        PlayerPrefs.SetFloat(PrefAngleKey, AngleDegrees);
        PlayerPrefs.SetFloat(PrefLengthTilesKey, LengthTiles);
        PlayerPrefs.Save();
    }
}

/// <summary>
/// Serializable state snapshot of a single freely-placed domino tile inside Domino Sandbox Studio.
/// Completely decoupled from RoatanMatchEngine and online DTOs.
/// </summary>
[Serializable]
public class SandboxTileData
{
    public string Id;
    public int PipA;
    public int PipB;
    public Vector2 Position;
    public float AngleDegrees;
    public float Scale = 1f;
    public bool IsFaceDown;
    public bool IsLocked;
    public int ZOrder;

    public SandboxTileData()
    {
        Id = Guid.NewGuid().ToString("N");
        Scale = 1f;
    }

    public SandboxTileData(
        string id,
        int pipA,
        int pipB,
        Vector2 position,
        float angleDegrees = 0f,
        float scale = 1f,
        bool isFaceDown = false,
        bool isLocked = false,
        int zOrder = 0)
    {
        Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id;
        PipA = Mathf.Clamp(pipA, 0, 6);
        PipB = Mathf.Clamp(pipB, 0, 6);
        Position = position;
        AngleDegrees = NormalizeAngle(angleDegrees);
        Scale = scale > 0.05f ? scale : 1f;
        IsFaceDown = isFaceDown;
        IsLocked = isLocked;
        ZOrder = zOrder;
    }

    /// <summary>
    /// Canonical unordered pip pair key (e.g. "2_5") for Unique Deck availability tracking.
    /// </summary>
    public string CanonicalDeckKey => GetCanonicalDeckKey(PipA, PipB);

    public static string GetCanonicalDeckKey(int pipA, int pipB)
    {
        int low = Mathf.Min(pipA, pipB);
        int high = Mathf.Max(pipA, pipB);
        return $"{low}_{high}";
    }

    public static float NormalizeAngle(float degrees)
    {
        float a = degrees % 360f;
        if (a < 0f) a += 360f;
        return a;
    }

    public SandboxTileData Clone()
    {
        return new SandboxTileData
        {
            Id = Id,
            PipA = PipA,
            PipB = PipB,
            Position = Position,
            AngleDegrees = AngleDegrees,
            Scale = Scale,
            IsFaceDown = IsFaceDown,
            IsLocked = IsLocked,
            ZOrder = ZOrder
        };
    }
}

/// <summary>
/// Configuration for the isolated Sandbox Studio table, grid, global tile sizing,
/// spawner mode, and toolbar label preference.
/// </summary>
[Serializable]
public class SandboxTableConfig
{
    public const string PrefShowIconLabelsKey = "RoatanSandbox_ShowIconLabels";
    public const string PrefRotationSnapDegreesKey = "RoatanSandbox_RotationSnapDegrees";
    public const string PrefMagnetSnapKey = "RoatanSandbox_MagnetSnapEnabled";
    public const string PrefMagnetAutoMatchPipsKey = "RoatanSandbox_MagnetAutoMatchPips";
    public const string PrefShowMatchHudGhostKey = "RoatanSandbox_ShowMatchHudGhost";
    public const string PrefShowMetricsHudKey = "RoatanSandbox_ShowMetricsHud";
    public const string PrefShowEdgeRulersKey = "RoatanSandbox_ShowEdgeRulers";
    public const string PrefRulerUnitModeKey = "RoatanSandbox_RulerUnitMode";
    public const float MinGlobalTileScale = 0.5f;
    public const float MaxGlobalTileScale = 2.0f;
    public const float DefaultRotationSnapDegrees = 5f;
    public const float MinRotationSnapDegrees = 1f;
    public const float MaxRotationSnapDegrees = 180f;

    public static readonly Vector2 PresetSmall = new Vector2(6f, 10f);
    public static readonly Vector2 PresetMedium = new Vector2(8f, 14f);
    public static readonly Vector2 PresetLarge = new Vector2(10f, 16f);

    public SandboxTableMode Mode = SandboxTableMode.Dynamic;
    public Vector2 StaticSizeTileUnits = new Vector2(6f, 10f);
    public float GlobalTileScale = 1f;
    public bool ShowGrid = false;
    public bool ShowIconLabels = false;
    public bool InfiniteSpawner = false;
    public float RotationSnapDegrees = DefaultRotationSnapDegrees;
    public bool MagnetSnapEnabled = false;
    public bool MagnetAutoMatchPips = true;
    public bool ShowMatchHudGhost = false;
    public bool ShowMetricsHud = true;
    public bool ShowEdgeRulers = false;
    public SandboxRulerUnitMode RulerUnitMode = SandboxRulerUnitMode.Tiles;

    public SandboxTableConfig()
    {
        Mode = SandboxTableMode.Dynamic;
        StaticSizeTileUnits = PresetSmall;
        GlobalTileScale = 1f;
        ShowGrid = false;
        ShowIconLabels = false;
        InfiniteSpawner = false;
        RotationSnapDegrees = DefaultRotationSnapDegrees;
        MagnetSnapEnabled = false;
        MagnetAutoMatchPips = true;
        ShowMatchHudGhost = false;
        ShowMetricsHud = true;
        ShowEdgeRulers = false;
        RulerUnitMode = SandboxRulerUnitMode.Tiles;
    }

    public static SandboxTableConfig CreateDefaultWithPrefs()
    {
        return new SandboxTableConfig
        {
            Mode = SandboxTableMode.Dynamic,
            StaticSizeTileUnits = PresetSmall,
            GlobalTileScale = 1f,
            ShowGrid = false,
            ShowIconLabels = LoadShowIconLabelsPref(),
            InfiniteSpawner = false,
            RotationSnapDegrees = LoadRotationSnapDegreesPref(),
            MagnetSnapEnabled = LoadMagnetSnapPref(),
            MagnetAutoMatchPips = LoadMagnetAutoMatchPipsPref(),
            ShowMatchHudGhost = LoadShowMatchHudGhostPref(),
            ShowMetricsHud = LoadShowMetricsHudPref(),
            ShowEdgeRulers = LoadShowEdgeRulersPref(),
            RulerUnitMode = LoadRulerUnitModePref()
        };
    }

    public static bool LoadShowIconLabelsPref()
    {
        return PlayerPrefs.GetInt(PrefShowIconLabelsKey, 0) == 1;
    }

    public static void SaveShowIconLabelsPref(bool showLabels)
    {
        PlayerPrefs.SetInt(PrefShowIconLabelsKey, showLabels ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static float LoadRotationSnapDegreesPref()
    {
        float saved = PlayerPrefs.GetFloat(PrefRotationSnapDegreesKey, DefaultRotationSnapDegrees);
        return Mathf.Clamp(Mathf.Round(saved), MinRotationSnapDegrees, MaxRotationSnapDegrees);
    }

    public static void SaveRotationSnapDegreesPref(float degrees)
    {
        float clamped = Mathf.Clamp(Mathf.Round(degrees), MinRotationSnapDegrees, MaxRotationSnapDegrees);
        PlayerPrefs.SetFloat(PrefRotationSnapDegreesKey, clamped);
        PlayerPrefs.Save();
    }

    public static bool LoadMagnetSnapPref()
    {
        return PlayerPrefs.GetInt(PrefMagnetSnapKey, 0) == 1;
    }

    public static void SaveMagnetSnapPref(bool enabled)
    {
        PlayerPrefs.SetInt(PrefMagnetSnapKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static bool LoadMagnetAutoMatchPipsPref()
    {
        return PlayerPrefs.GetInt(PrefMagnetAutoMatchPipsKey, 1) == 1;
    }

    public static void SaveMagnetAutoMatchPipsPref(bool enabled)
    {
        PlayerPrefs.SetInt(PrefMagnetAutoMatchPipsKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static bool LoadShowMatchHudGhostPref()
    {
        return PlayerPrefs.GetInt(PrefShowMatchHudGhostKey, 0) == 1;
    }

    public static void SaveShowMatchHudGhostPref(bool show)
    {
        PlayerPrefs.SetInt(PrefShowMatchHudGhostKey, show ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static bool LoadShowMetricsHudPref()
    {
        return PlayerPrefs.GetInt(PrefShowMetricsHudKey, 1) == 1;
    }

    public static void SaveShowMetricsHudPref(bool show)
    {
        PlayerPrefs.SetInt(PrefShowMetricsHudKey, show ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static bool LoadShowEdgeRulersPref()
    {
        return PlayerPrefs.GetInt(PrefShowEdgeRulersKey, 0) == 1;
    }

    public static void SaveShowEdgeRulersPref(bool show)
    {
        PlayerPrefs.SetInt(PrefShowEdgeRulersKey, show ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static SandboxRulerUnitMode LoadRulerUnitModePref()
    {
        int raw = PlayerPrefs.GetInt(PrefRulerUnitModeKey, (int)SandboxRulerUnitMode.Tiles);
        return raw == (int)SandboxRulerUnitMode.GridUnits
            ? SandboxRulerUnitMode.GridUnits
            : SandboxRulerUnitMode.Tiles;
    }

    public static void SaveRulerUnitModePref(SandboxRulerUnitMode mode)
    {
        PlayerPrefs.SetInt(PrefRulerUnitModeKey, (int)mode);
        PlayerPrefs.Save();
    }

    public SandboxTableConfig Clone()
    {
        return new SandboxTableConfig
        {
            Mode = Mode,
            StaticSizeTileUnits = StaticSizeTileUnits,
            GlobalTileScale = Mathf.Clamp(GlobalTileScale, MinGlobalTileScale, MaxGlobalTileScale),
            ShowGrid = ShowGrid,
            ShowIconLabels = ShowIconLabels,
            InfiniteSpawner = InfiniteSpawner,
            RotationSnapDegrees = Mathf.Clamp(RotationSnapDegrees, MinRotationSnapDegrees, MaxRotationSnapDegrees),
            MagnetSnapEnabled = MagnetSnapEnabled,
            MagnetAutoMatchPips = MagnetAutoMatchPips,
            ShowMatchHudGhost = ShowMatchHudGhost,
            ShowMetricsHud = ShowMetricsHud,
            ShowEdgeRulers = ShowEdgeRulers,
            RulerUnitMode = RulerUnitMode
        };
    }

    public bool ValueEquals(SandboxTableConfig other)
    {
        if (other == null) return false;
        return Mode == other.Mode &&
               Mathf.Approximately(StaticSizeTileUnits.x, other.StaticSizeTileUnits.x) &&
               Mathf.Approximately(StaticSizeTileUnits.y, other.StaticSizeTileUnits.y) &&
               Mathf.Approximately(GlobalTileScale, other.GlobalTileScale) &&
               ShowGrid == other.ShowGrid &&
               ShowIconLabels == other.ShowIconLabels &&
               InfiniteSpawner == other.InfiniteSpawner &&
               Mathf.Approximately(RotationSnapDegrees, other.RotationSnapDegrees) &&
               MagnetSnapEnabled == other.MagnetSnapEnabled &&
               MagnetAutoMatchPips == other.MagnetAutoMatchPips &&
               ShowMatchHudGhost == other.ShowMatchHudGhost &&
               ShowMetricsHud == other.ShowMetricsHud &&
               ShowEdgeRulers == other.ShowEdgeRulers &&
               RulerUnitMode == other.RulerUnitMode;
    }
}

/// <summary>
/// Lightweight transform snapshot used by BulkTransformCommand for group move, rotate, and scale.
/// </summary>
[Serializable]
public struct SandboxTileTransformState
{
    public string TileId;
    public Vector2 Position;
    public float AngleDegrees;
    public float Scale;

    public SandboxTileTransformState(string tileId, Vector2 position, float angleDegrees, float scale)
    {
        TileId = tileId;
        Position = position;
        AngleDegrees = SandboxTileData.NormalizeAngle(angleDegrees);
        Scale = scale > 0.05f ? scale : 1f;
    }

    public static SandboxTileTransformState FromTile(SandboxTileData tile)
    {
        return new SandboxTileTransformState(tile.Id, tile.Position, tile.AngleDegrees, tile.Scale);
    }
}

/// <summary>
/// Shared color swatches and hex conversion utilities for Sandbox Studio text boxes and freehand drawing.
/// </summary>
public static class SandboxAnnotationPalette
{
    public const string GoldHex = "#E8B931";
    public const string WhiteHex = "#FFFFFF";
    public const string RedHex = "#E53935";
    public const string SkyBlueHex = "#29B6F6";
    public const string EmeraldHex = "#43A047";
    public const string DarkInkHex = "#0D2238";
    public const string BlackInkHex = "#111827";

    public static readonly string[] TextColorHexes =
    {
        GoldHex,
        WhiteHex,
        RedHex,
        SkyBlueHex,
        EmeraldHex,
        DarkInkHex
    };

    public static readonly string[] DrawColorHexes =
    {
        GoldHex,
        WhiteHex,
        RedHex,
        SkyBlueHex,
        EmeraldHex,
        BlackInkHex
    };

    public static Color ParseHex(string hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        string normalized = hex.Trim();
        if (!normalized.StartsWith("#", StringComparison.Ordinal))
        {
            normalized = "#" + normalized;
        }
        return ColorUtility.TryParseHtmlString(normalized, out Color parsed) ? parsed : fallback;
    }

    public static string NormalizeHex(string hex, string fallbackHex)
    {
        Color fallback = ParseHex(fallbackHex, Color.white);
        Color parsed = ParseHex(hex, fallback);
        return "#" + ColorUtility.ToHtmlStringRGB(parsed);
    }
}

/// <summary>
/// Serializable board-space text box annotation inside Domino Sandbox Studio.
/// </summary>
[Serializable]
public class SandboxTextBoxData
{
    public const float MinFontSize = 18f;
    public const float MaxFontSize = 96f;
    public const float DefaultFontSize = 36f;
    public const float FontSizeStep = 6f;

    public string Id;
    public string Text;
    public Vector2 Position;
    public float FontSize = DefaultFontSize;
    public string ColorHex = SandboxAnnotationPalette.GoldHex;
    public bool ShowBackgroundPill = true;
    public int ZOrder;

    public SandboxTextBoxData()
    {
        Id = Guid.NewGuid().ToString("N");
        Text = string.Empty;
        FontSize = DefaultFontSize;
        ColorHex = SandboxAnnotationPalette.GoldHex;
        ShowBackgroundPill = true;
    }

    public SandboxTextBoxData(
        string id,
        string text,
        Vector2 position,
        float fontSize = DefaultFontSize,
        string colorHex = SandboxAnnotationPalette.GoldHex,
        bool showBackgroundPill = true,
        int zOrder = 0)
    {
        Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id;
        Text = text ?? string.Empty;
        Position = position;
        FontSize = Mathf.Clamp(fontSize > 1f ? fontSize : DefaultFontSize, MinFontSize, MaxFontSize);
        ColorHex = SandboxAnnotationPalette.NormalizeHex(colorHex, SandboxAnnotationPalette.GoldHex);
        ShowBackgroundPill = showBackgroundPill;
        ZOrder = zOrder;
    }

    public Color GetColor()
    {
        return SandboxAnnotationPalette.ParseHex(ColorHex, new Color(232f / 255f, 185f / 255f, 49f / 255f, 1f));
    }

    public SandboxTextBoxData Clone()
    {
        return new SandboxTextBoxData
        {
            Id = Id,
            Text = Text ?? string.Empty,
            Position = Position,
            FontSize = Mathf.Clamp(FontSize > 1f ? FontSize : DefaultFontSize, MinFontSize, MaxFontSize),
            ColorHex = SandboxAnnotationPalette.NormalizeHex(ColorHex, SandboxAnnotationPalette.GoldHex),
            ShowBackgroundPill = ShowBackgroundPill,
            ZOrder = ZOrder
        };
    }

    public bool ValueEquals(SandboxTextBoxData other)
    {
        if (other == null) return false;
        return string.Equals(Id, other.Id, StringComparison.Ordinal) &&
               string.Equals(Text ?? string.Empty, other.Text ?? string.Empty, StringComparison.Ordinal) &&
               Mathf.Approximately(Position.x, other.Position.x) &&
               Mathf.Approximately(Position.y, other.Position.y) &&
               Mathf.Approximately(FontSize, other.FontSize) &&
               string.Equals(ColorHex, other.ColorHex, StringComparison.OrdinalIgnoreCase) &&
               ShowBackgroundPill == other.ShowBackgroundPill &&
               ZOrder == other.ZOrder;
    }
}

/// <summary>
/// Serializable freehand pen/pencil stroke in board-space coordinates inside Domino Sandbox Studio.
/// </summary>
[Serializable]
public class SandboxDrawStrokeData
{
    public const float MinThickness = 3f;
    public const float MaxThickness = 44f;
    public const float ThicknessStep = 2f;

    public const float PresetFineThickness = 5f;
    public const float PresetMediumThickness = 10f;
    public const float PresetBoldThickness = 18f;
    public const float PresetHeavyThickness = 30f;

    public string Id;
    public List<Vector2> Points = new List<Vector2>();
    public string ColorHex = SandboxAnnotationPalette.GoldHex;
    public float Thickness = PresetMediumThickness;
    public int ZOrder;

    public SandboxDrawStrokeData()
    {
        Id = Guid.NewGuid().ToString("N");
        Points = new List<Vector2>();
        ColorHex = SandboxAnnotationPalette.GoldHex;
        Thickness = PresetMediumThickness;
    }

    public SandboxDrawStrokeData(
        string id,
        IList<Vector2> points,
        string colorHex = SandboxAnnotationPalette.GoldHex,
        float thickness = PresetMediumThickness,
        int zOrder = 0)
    {
        Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id;
        Points = points != null ? new List<Vector2>(points) : new List<Vector2>();
        ColorHex = SandboxAnnotationPalette.NormalizeHex(colorHex, SandboxAnnotationPalette.GoldHex);
        Thickness = Mathf.Clamp(thickness > 0.5f ? thickness : PresetMediumThickness, MinThickness, MaxThickness);
        ZOrder = zOrder;
    }

    public Color GetColor()
    {
        return SandboxAnnotationPalette.ParseHex(ColorHex, new Color(232f / 255f, 185f / 255f, 49f / 255f, 1f));
    }

    public SandboxDrawStrokeData Clone()
    {
        return new SandboxDrawStrokeData
        {
            Id = Id,
            Points = Points != null ? new List<Vector2>(Points) : new List<Vector2>(),
            ColorHex = SandboxAnnotationPalette.NormalizeHex(ColorHex, SandboxAnnotationPalette.GoldHex),
            Thickness = Mathf.Clamp(Thickness > 0.5f ? Thickness : PresetMediumThickness, MinThickness, MaxThickness),
            ZOrder = ZOrder
        };
    }
}

/// <summary>
/// State mutation contract consumed by SandboxCommandStack commands so command history
/// stays strictly isolated and reversible.
/// </summary>
public interface ISandboxStateTarget
{
    void ApplyPlaceTile(SandboxTileData tile);
    void ApplyRemoveTile(string tileId);
    void ApplyMoveTile(string tileId, Vector2 position, float angleDegrees, int zOrder);
    void ApplyRotateTile(string tileId, float angleDegrees);
    void ApplyScaleTile(string tileId, float scale);
    void ApplyFlipTile(string tileId, bool isFaceDown);
    void ApplyLockTile(string tileId, bool isLocked);
    void ApplyReorderTile(string tileId, int zOrder);
    void ApplyBulkTransform(List<SandboxTileTransformState> states);
    void ApplyBulkPlaceTiles(List<SandboxTileData> tiles);
    void ApplyBulkRemoveTiles(List<string> tileIds);
    void ApplyClearTable();
    void ApplyRestoreTiles(List<SandboxTileData> tiles);
    void ApplyRestoreAll(List<SandboxTileData> tiles, List<SandboxTextBoxData> textBoxes, List<SandboxDrawStrokeData> drawStrokes);
    void ApplyTableConfig(SandboxTableConfig config);

    void ApplyAddTextBox(SandboxTextBoxData textBox);
    void ApplyRemoveTextBox(string textBoxId);
    void ApplyUpdateTextBox(SandboxTextBoxData textBox);
    void ApplyMoveTextBox(string textBoxId, Vector2 position, int zOrder);

    void ApplyAddDrawStroke(SandboxDrawStrokeData stroke);
    void ApplyRemoveDrawStroke(string strokeId);
    void ApplyBulkRemoveDrawStrokes(List<string> strokeIds);
    void ApplyBulkRestoreDrawStrokes(List<SandboxDrawStrokeData> strokes);
}
