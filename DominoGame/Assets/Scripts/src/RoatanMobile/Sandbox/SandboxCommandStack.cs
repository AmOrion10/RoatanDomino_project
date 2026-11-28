using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reversible action executed inside Domino Sandbox Studio.
/// </summary>
public interface ISandboxCommand
{
    string Description { get; }
    void Execute();
    void Undo();
}

/// <summary>
/// Bounded reversible command-pattern history stack (capacity >= 50 steps) for Sandbox Studio.
/// Raises HistoryStateChanged whenever Undo/Redo availability changes so HUD buttons stay synced.
/// </summary>
public sealed class SandboxCommandStack
{
    public const int MinimumCapacity = 50;
    public const int DefaultCapacity = 64;

    private readonly List<ISandboxCommand> undoStack;
    private readonly List<ISandboxCommand> redoStack;

    public int Capacity { get; }
    public int UndoCount => undoStack.Count;
    public int RedoCount => redoStack.Count;
    public bool CanUndo => undoStack.Count > 0;
    public bool CanRedo => redoStack.Count > 0;

    /// <summary>
    /// Invoked whenever undo/redo stack availability changes: (canUndo, canRedo).
    /// </summary>
    public event Action<bool, bool> HistoryStateChanged;

    public SandboxCommandStack(int capacity = DefaultCapacity)
    {
        Capacity = Mathf.Max(MinimumCapacity, capacity);
        undoStack = new List<ISandboxCommand>(Capacity);
        redoStack = new List<ISandboxCommand>(Capacity);
    }

    public void ExecuteCommand(ISandboxCommand command)
    {
        if (command == null) return;

        command.Execute();
        undoStack.Add(command);
        if (undoStack.Count > Capacity)
        {
            undoStack.RemoveAt(0);
        }

        redoStack.Clear();
        NotifyHistoryChanged();
    }

    public bool Undo()
    {
        if (undoStack.Count == 0) return false;

        int lastIdx = undoStack.Count - 1;
        ISandboxCommand cmd = undoStack[lastIdx];
        undoStack.RemoveAt(lastIdx);

        cmd.Undo();
        redoStack.Add(cmd);
        if (redoStack.Count > Capacity)
        {
            redoStack.RemoveAt(0);
        }

        NotifyHistoryChanged();
        return true;
    }

    public bool Redo()
    {
        if (redoStack.Count == 0) return false;

        int lastIdx = redoStack.Count - 1;
        ISandboxCommand cmd = redoStack[lastIdx];
        redoStack.RemoveAt(lastIdx);

        cmd.Execute();
        undoStack.Add(cmd);
        if (undoStack.Count > Capacity)
        {
            undoStack.RemoveAt(0);
        }

        NotifyHistoryChanged();
        return true;
    }

    public void Clear()
    {
        undoStack.Clear();
        redoStack.Clear();
        NotifyHistoryChanged();
    }

    private void NotifyHistoryChanged()
    {
        HistoryStateChanged?.Invoke(CanUndo, CanRedo);
    }
}

/// <summary>
/// Places a new domino tile onto the sandbox table; Undo removes it by Id.
/// </summary>
public sealed class PlaceTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly SandboxTileData tileSnapshot;

    public string Description => $"Place [{tileSnapshot.PipA}|{tileSnapshot.PipB}]";

    public PlaceTileCommand(ISandboxStateTarget target, SandboxTileData tile)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        tileSnapshot = (tile ?? throw new ArgumentNullException(nameof(tile))).Clone();
    }

    public void Execute()
    {
        target.ApplyPlaceTile(tileSnapshot.Clone());
    }

    public void Undo()
    {
        target.ApplyRemoveTile(tileSnapshot.Id);
    }
}

/// <summary>
/// Moves, rotates, and/or updates Z-order of an existing tile; commits as a single reversible step.
/// </summary>
public sealed class MoveTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly string tileId;
    private readonly Vector2 oldPosition;
    private readonly float oldAngleDegrees;
    private readonly int oldZOrder;
    private readonly Vector2 newPosition;
    private readonly float newAngleDegrees;
    private readonly int newZOrder;

    public string Description => $"Move Tile {tileId}";

    public MoveTileCommand(
        ISandboxStateTarget target,
        string tileId,
        Vector2 oldPosition,
        float oldAngleDegrees,
        int oldZOrder,
        Vector2 newPosition,
        float newAngleDegrees,
        int newZOrder)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.tileId = tileId;
        this.oldPosition = oldPosition;
        this.oldAngleDegrees = SandboxTileData.NormalizeAngle(oldAngleDegrees);
        this.oldZOrder = oldZOrder;
        this.newPosition = newPosition;
        this.newAngleDegrees = SandboxTileData.NormalizeAngle(newAngleDegrees);
        this.newZOrder = newZOrder;
    }

    public void Execute()
    {
        target.ApplyMoveTile(tileId, newPosition, newAngleDegrees, newZOrder);
    }

    public void Undo()
    {
        target.ApplyMoveTile(tileId, oldPosition, oldAngleDegrees, oldZOrder);
    }
}

/// <summary>
/// Deletes a placed tile from the sandbox table; Undo restores the exact tile snapshot.
/// </summary>
public sealed class DeleteTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly SandboxTileData tileSnapshot;

    public string Description => $"Delete [{tileSnapshot.PipA}|{tileSnapshot.PipB}]";

    public DeleteTileCommand(ISandboxStateTarget target, SandboxTileData tile)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        tileSnapshot = (tile ?? throw new ArgumentNullException(nameof(tile))).Clone();
    }

    public void Execute()
    {
        target.ApplyRemoveTile(tileSnapshot.Id);
    }

    public void Undo()
    {
        target.ApplyPlaceTile(tileSnapshot.Clone());
    }
}

/// <summary>
/// Clears all tiles from the sandbox table; Undo restores the complete snapshot so accidental clears are recoverable.
/// </summary>
public sealed class ClearTableCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly List<SandboxTileData> previousTiles;

    public string Description => $"Clear Table ({previousTiles.Count} tiles)";

    public ClearTableCommand(ISandboxStateTarget target, IList<SandboxTileData> existingTiles)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        previousTiles = new List<SandboxTileData>(existingTiles != null ? existingTiles.Count : 0);
        if (existingTiles != null)
        {
            for (int i = 0; i < existingTiles.Count; i++)
            {
                if (existingTiles[i] != null)
                {
                    previousTiles.Add(existingTiles[i].Clone());
                }
            }
        }
    }

    public void Execute()
    {
        target.ApplyClearTable();
    }

    public void Undo()
    {
        List<SandboxTileData> restored = new List<SandboxTileData>(previousTiles.Count);
        for (int i = 0; i < previousTiles.Count; i++)
        {
            restored.Add(previousTiles[i].Clone());
        }
        target.ApplyRestoreTiles(restored);
    }
}

/// <summary>
/// Reversible update of SandboxTableConfig (mode, static table preset, global tile scale, grid visibility, etc.).
/// </summary>
public sealed class UpdateTableConfigCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly SandboxTableConfig previousConfig;
    private readonly SandboxTableConfig newConfig;

    public string Description => "Update Table Settings";

    public UpdateTableConfigCommand(
        ISandboxStateTarget target,
        SandboxTableConfig previousConfig,
        SandboxTableConfig newConfig)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.previousConfig = (previousConfig ?? new SandboxTableConfig()).Clone();
        this.newConfig = (newConfig ?? new SandboxTableConfig()).Clone();
    }

    public void Execute()
    {
        target.ApplyTableConfig(newConfig.Clone());
    }

    public void Undo()
    {
        target.ApplyTableConfig(previousConfig.Clone());
    }
}

/// <summary>
/// Reversible single-tile rotation command (committed once on wheel release or step nudge).
/// </summary>
public sealed class RotateTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly string tileId;
    private readonly float oldAngle;
    private readonly float newAngle;

    public string Description => $"Rotate Tile {tileId} ({oldAngle:0}° -> {newAngle:0}°)";

    public RotateTileCommand(ISandboxStateTarget target, string tileId, float oldAngle, float newAngle)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.tileId = tileId;
        this.oldAngle = SandboxTileData.NormalizeAngle(oldAngle);
        this.newAngle = SandboxTileData.NormalizeAngle(newAngle);
    }

    public void Execute()
    {
        target.ApplyRotateTile(tileId, newAngle);
    }

    public void Undo()
    {
        target.ApplyRotateTile(tileId, oldAngle);
    }
}

/// <summary>
/// Reversible per-tile scale command (committed once on slider release or 1x reset).
/// </summary>
public sealed class ScaleTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly string tileId;
    private readonly float oldScale;
    private readonly float newScale;

    public string Description => $"Scale Tile {tileId} ({oldScale:0.00}x -> {newScale:0.00}x)";

    public ScaleTileCommand(ISandboxStateTarget target, string tileId, float oldScale, float newScale)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.tileId = tileId;
        this.oldScale = Mathf.Clamp(oldScale, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
        this.newScale = Mathf.Clamp(newScale, SandboxTableConfig.MinGlobalTileScale, SandboxTableConfig.MaxGlobalTileScale);
    }

    public void Execute()
    {
        target.ApplyScaleTile(tileId, newScale);
    }

    public void Undo()
    {
        target.ApplyScaleTile(tileId, oldScale);
    }
}

/// <summary>
/// Reversible face-up / face-down flip command for a placed tile.
/// </summary>
public sealed class FlipTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly string tileId;
    private readonly bool oldFaceDown;
    private readonly bool newFaceDown;

    public string Description => $"Flip Tile {tileId}";

    public FlipTileCommand(ISandboxStateTarget target, string tileId, bool oldFaceDown, bool newFaceDown)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.tileId = tileId;
        this.oldFaceDown = oldFaceDown;
        this.newFaceDown = newFaceDown;
    }

    public void Execute()
    {
        target.ApplyFlipTile(tileId, newFaceDown);
    }

    public void Undo()
    {
        target.ApplyFlipTile(tileId, oldFaceDown);
    }
}

/// <summary>
/// Reversible lock / unlock toggle command for a placed tile.
/// </summary>
public sealed class LockTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly string tileId;
    private readonly bool oldLocked;
    private readonly bool newLocked;

    public string Description => newLocked ? $"Lock Tile {tileId}" : $"Unlock Tile {tileId}";

    public LockTileCommand(ISandboxStateTarget target, string tileId, bool oldLocked, bool newLocked)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.tileId = tileId;
        this.oldLocked = oldLocked;
        this.newLocked = newLocked;
    }

    public void Execute()
    {
        target.ApplyLockTile(tileId, newLocked);
    }

    public void Undo()
    {
        target.ApplyLockTile(tileId, oldLocked);
    }
}

/// <summary>
/// Reversible Z-order layering command (Bring to Front / Send to Back).
/// </summary>
public sealed class ReorderTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly string tileId;
    private readonly int oldZOrder;
    private readonly int newZOrder;

    public string Description => $"Reorder Tile {tileId} (Z {oldZOrder} -> {newZOrder})";

    public ReorderTileCommand(ISandboxStateTarget target, string tileId, int oldZOrder, int newZOrder)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.tileId = tileId;
        this.oldZOrder = oldZOrder;
        this.newZOrder = newZOrder;
    }

    public void Execute()
    {
        target.ApplyReorderTile(tileId, newZOrder);
    }

    public void Undo()
    {
        target.ApplyReorderTile(tileId, oldZOrder);
    }
}

/// <summary>
/// Reversible tile duplication command: Execute places the cloned tile; Undo removes it by Id.
/// </summary>
public sealed class DuplicateTileCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly SandboxTileData clonedTile;

    public string Description => $"Duplicate [{clonedTile.PipA}|{clonedTile.PipB}]";

    public DuplicateTileCommand(ISandboxStateTarget target, SandboxTileData clonedTile)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.clonedTile = (clonedTile ?? throw new ArgumentNullException(nameof(clonedTile))).Clone();
    }

    public void Execute()
    {
        target.ApplyPlaceTile(clonedTile.Clone());
    }

    public void Undo()
    {
        target.ApplyRemoveTile(clonedTile.Id);
    }
}

/// <summary>
/// Reversible group transform command recording before/after (Position, AngleDegrees, Scale)
/// for a set of selected tiles so group move, rotate, or scale undoes in a single step.
/// </summary>
public sealed class BulkTransformCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly List<SandboxTileTransformState> beforeStates;
    private readonly List<SandboxTileTransformState> afterStates;

    public string Description { get; }

    public BulkTransformCommand(
        ISandboxStateTarget target,
        IList<SandboxTileTransformState> beforeStates,
        IList<SandboxTileTransformState> afterStates,
        string description = null)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        this.beforeStates = new List<SandboxTileTransformState>(beforeStates != null ? beforeStates.Count : 0);
        this.afterStates = new List<SandboxTileTransformState>(afterStates != null ? afterStates.Count : 0);
        if (beforeStates != null)
        {
            for (int i = 0; i < beforeStates.Count; i++) this.beforeStates.Add(beforeStates[i]);
        }
        if (afterStates != null)
        {
            for (int i = 0; i < afterStates.Count; i++) this.afterStates.Add(afterStates[i]);
        }
        Description = string.IsNullOrEmpty(description) ? $"Group Transform ({this.afterStates.Count} tiles)" : description;
    }

    public void Execute()
    {
        target.ApplyBulkTransform(new List<SandboxTileTransformState>(afterStates));
    }

    public void Undo()
    {
        target.ApplyBulkTransform(new List<SandboxTileTransformState>(beforeStates));
    }
}

/// <summary>
/// Reversible bulk spawn / preset / layout-load command.
/// Supports both additive multi-tile spawning and full-table replacement (e.g. Spawn All 28,
/// Auto-Layout S-Curve, and Loading a Saved Layout) with optional table config rollback.
/// </summary>
public sealed class BulkSpawnCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly bool replaceExistingTable;
    private readonly List<SandboxTileData> previousTiles;
    private readonly List<SandboxTileData> spawnedTiles;
    private readonly SandboxTableConfig previousConfig;
    private readonly SandboxTableConfig newConfig;

    public string Description { get; }

    public BulkSpawnCommand(
        ISandboxStateTarget target,
        IList<SandboxTileData> spawnedTiles,
        string description = null)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        replaceExistingTable = false;
        previousTiles = null;
        this.spawnedTiles = CloneTiles(spawnedTiles);
        Description = string.IsNullOrEmpty(description) ? $"Bulk Spawn ({this.spawnedTiles.Count} tiles)" : description;
    }

    public BulkSpawnCommand(
        ISandboxStateTarget target,
        IList<SandboxTileData> previousTiles,
        IList<SandboxTileData> spawnedTiles,
        SandboxTableConfig previousConfig = null,
        SandboxTableConfig newConfig = null,
        string description = null)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        replaceExistingTable = true;
        this.previousTiles = CloneTiles(previousTiles);
        this.spawnedTiles = CloneTiles(spawnedTiles);
        this.previousConfig = previousConfig != null ? previousConfig.Clone() : null;
        this.newConfig = newConfig != null ? newConfig.Clone() : null;
        Description = string.IsNullOrEmpty(description) ? $"Load Layout ({this.spawnedTiles.Count} tiles)" : description;
    }

    public void Execute()
    {
        if (replaceExistingTable)
        {
            if (newConfig != null) target.ApplyTableConfig(newConfig.Clone());
            target.ApplyRestoreTiles(CloneTiles(spawnedTiles));
        }
        else
        {
            target.ApplyBulkPlaceTiles(CloneTiles(spawnedTiles));
        }
    }

    public void Undo()
    {
        if (replaceExistingTable)
        {
            if (previousConfig != null) target.ApplyTableConfig(previousConfig.Clone());
            target.ApplyRestoreTiles(CloneTiles(previousTiles));
        }
        else
        {
            List<string> ids = new List<string>(spawnedTiles.Count);
            for (int i = 0; i < spawnedTiles.Count; i++) ids.Add(spawnedTiles[i].Id);
            target.ApplyBulkRemoveTiles(ids);
        }
    }

    private static List<SandboxTileData> CloneTiles(IList<SandboxTileData> source)
    {
        List<SandboxTileData> list = new List<SandboxTileData>(source != null ? source.Count : 0);
        if (source != null)
        {
            for (int i = 0; i < source.Count; i++)
            {
                if (source[i] != null) list.Add(source[i].Clone());
            }
        }
        return list;
    }
}

/// <summary>
/// Reversible multi-tile deletion command for Multi-Select group deletion.
/// </summary>
public sealed class BulkDeleteCommand : ISandboxCommand
{
    private readonly ISandboxStateTarget target;
    private readonly List<SandboxTileData> deletedTiles;

    public string Description => $"Delete {deletedTiles.Count} Tiles";

    public BulkDeleteCommand(ISandboxStateTarget target, IList<SandboxTileData> tilesToDelete)
    {
        this.target = target ?? throw new ArgumentNullException(nameof(target));
        deletedTiles = new List<SandboxTileData>(tilesToDelete != null ? tilesToDelete.Count : 0);
        if (tilesToDelete != null)
        {
            for (int i = 0; i < tilesToDelete.Count; i++)
            {
                if (tilesToDelete[i] != null) deletedTiles.Add(tilesToDelete[i].Clone());
            }
        }
    }

    public void Execute()
    {
        List<string> ids = new List<string>(deletedTiles.Count);
        for (int i = 0; i < deletedTiles.Count; i++) ids.Add(deletedTiles[i].Id);
        target.ApplyBulkRemoveTiles(ids);
    }

    public void Undo()
    {
        List<SandboxTileData> restored = new List<SandboxTileData>(deletedTiles.Count);
        for (int i = 0; i < deletedTiles.Count; i++) restored.Add(deletedTiles[i].Clone());
        target.ApplyBulkPlaceTiles(restored);
    }
}
