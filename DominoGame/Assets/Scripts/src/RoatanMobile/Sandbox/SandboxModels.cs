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
    public const string PrefShowMatchHudGhostKey = "RoatanSandbox_ShowMatchHudGhost";
    public const string PrefShowMetricsHudKey = "RoatanSandbox_ShowMetricsHud";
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
    public bool ShowMatchHudGhost = false;
    public bool ShowMetricsHud = true;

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
        ShowMatchHudGhost = false;
        ShowMetricsHud = true;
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
            ShowMatchHudGhost = LoadShowMatchHudGhostPref(),
            ShowMetricsHud = LoadShowMetricsHudPref()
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
            ShowMatchHudGhost = ShowMatchHudGhost,
            ShowMetricsHud = ShowMetricsHud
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
               ShowMatchHudGhost == other.ShowMatchHudGhost &&
               ShowMetricsHud == other.ShowMetricsHud;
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
    void ApplyTableConfig(SandboxTableConfig config);
}
