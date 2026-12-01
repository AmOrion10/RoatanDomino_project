using DominoCommon.com.domino.common.Scripts.Networking;

namespace Domain.Game;

public class DominoEndPosition(
    GridCell gridCell,
    Domino domino,
    int openPip,
    int branchSide,
    Orientation travelDirection = Orientation.HorizontalRight,
    int foldStepsRemaining = 0,
    Orientation pendingReverseDirection = Orientation.HorizontalLeft,
    int verticalColumnSpanCells = 0,
    int verticalColumnCenterCol = -1,
    bool verticalColumnHasDouble = false,
    double bridgePrevColumnOuterEdge = 0.0,
    bool isBridgeTurnReady = false,
    bool isCenterSpine = false,
    int horizontalRowSpanCells = 0,
    int horizontalRowCenterRow = -1,
    bool horizontalRowHasDouble = false,
    double bridgePrevRowOuterEdge = 0.0)
{
    public GridCell GridCell { get; } = gridCell;
    public Domino Domino { get; } = domino;
    public int OpenPip { get; } = openPip;
    public int BranchSide { get; } = branchSide;
    public Orientation TravelDirection { get; } = travelDirection;
    public int FoldStepsRemaining { get; } = foldStepsRemaining;
    public Orientation PendingReverseDirection { get; } = pendingReverseDirection;
    public int VerticalColumnSpanCells { get; } = verticalColumnSpanCells;
    public int VerticalColumnCenterCol { get; } = verticalColumnCenterCol;
    public bool VerticalColumnHasDouble { get; } = verticalColumnHasDouble;
    public double BridgePrevColumnOuterEdge { get; } = bridgePrevColumnOuterEdge;
    public bool IsBridgeTurnReady { get; } = isBridgeTurnReady;
    public bool IsCenterSpine { get; } = isCenterSpine;
    public int HorizontalRowSpanCells { get; } = horizontalRowSpanCells;
    public int HorizontalRowCenterRow { get; } = horizontalRowCenterRow;
    public bool HorizontalRowHasDouble { get; } = horizontalRowHasDouble;
    public double BridgePrevRowOuterEdge { get; } = bridgePrevRowOuterEdge;
}
