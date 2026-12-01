using DominoCommon.com.domino.common.Scripts.Networking;

namespace Domain.Game;

public class DominoEndPosition(
    GridCell gridCell,
    Domino domino,
    int openPip,
    int branchSide,
    Orientation travelDirection = Orientation.HorizontalRight,
    int foldStepsRemaining = 0,
    Orientation pendingReverseDirection = Orientation.HorizontalLeft)
{
    public GridCell GridCell { get; } = gridCell;
    public Domino Domino { get; } = domino;
    public int OpenPip { get; } = openPip;
    public int BranchSide { get; } = branchSide;
    public Orientation TravelDirection { get; } = travelDirection;
    public int FoldStepsRemaining { get; } = foldStepsRemaining;
    public Orientation PendingReverseDirection { get; } = pendingReverseDirection;
}
