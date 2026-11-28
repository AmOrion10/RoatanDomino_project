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
