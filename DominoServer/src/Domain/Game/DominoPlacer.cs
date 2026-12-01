using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;

namespace Domain.Game;

public class DominoPlacer(GameGridDto gridDto, RoatanTableStyle roatanTableStyle = RoatanTableStyle.Horizontal)
{
    public const int HorizontalRowMaxSpanCells = 8;
    public const int HorizontalCenterRowSingleArmMaxSpanCells = 5;
    public const double HorizontalBridgeMinClearGapTileWidths = 1.25;
    public const int VerticalColumnMaxSpanCells = 16;
    public const int VerticalCenterSpineSingleArmMaxSpanCells = 10;
    public const double VerticalBridgeMinClearGapTileWidths = 1.25;
    public const double VerticalBridgeMaxClearGapTileWidths = 1.85;
    private const int SerpentineFoldSteps = 2;

    public MoveRecorder MoveHistory = new();
    public RoatanTableStyle RoatanTableStyle { get; } = roatanTableStyle;

    private readonly MoveValidator validator = new(gridDto);
    private List<DominoEndPosition> endDominoes = [];
    private int openEndA = -1;
    private int openEndB = -1;
    private int horizontalCenterRowLeftCol = -1;
    private int horizontalCenterRowRightCol = -1;
    private bool horizontalCenterRowHasDouble;
    private int verticalCenterSpineTopRow = -1;
    private int verticalCenterSpineBottomRow = -1;
    private bool verticalCenterSpineHasDouble;

    private int HorizontalCenterRowCombinedSpanCells =>
        horizontalCenterRowLeftCol >= 0 && horizontalCenterRowRightCol >= horizontalCenterRowLeftCol
            ? horizontalCenterRowRightCol - horizontalCenterRowLeftCol + 1
            : 0;

    private int VerticalCenterSpineCombinedSpanCells =>
        verticalCenterSpineTopRow >= 0 && verticalCenterSpineBottomRow >= verticalCenterSpineTopRow
            ? verticalCenterSpineBottomRow - verticalCenterSpineTopRow + 1
            : 0;

    public (int End1, int End2)? GetOpenEnds()
    {
        if (openEndA < 0 || openEndB < 0) return null;
        return (openEndA, openEndB);
    }

    public void PlaceFirstDomino(GamePlayer currentPlayer, GameMove move)
    {
        AddFirstDomino(move);
        currentPlayer.Hand.Remove(move.Domino);
    }

    public bool PlaceDomino(GamePlayer currentPlayer, GameMove move)
    {
        if (CanPlaceDomino(move) && currentPlayer.Hand.Contains(move.Domino))
        {
            AddDomino(move);
            currentPlayer.Hand.Remove(move.Domino);
            return true;
        }
        return false;
    }

    private void AddFirstDomino(GameMove move)
    {
        int newEndOuterPip;
        int newEndBranchSide;
        Orientation newEndTravelDir;
        Orientation newEndPendingReverse;

        switch (move.Orientation)
        {
            case Orientation.HorizontalLeft:
                // Horizontal Table Style opening non-double:
                // Inner cell (row, col) exposes Side2 to Branch 1 (+X); outer cell (row, col - 1) exposes Side1 to Branch 0 (-X).
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side2;
                gridDto.Grid[move.Row][move.Col - 1] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side2;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                horizontalCenterRowLeftCol = move.Col - 1;
                horizontalCenterRowRightCol = move.Col;
                horizontalCenterRowHasDouble = false;
                endDominoes.Add(new DominoEndPosition(
                    new GridCell(move.Row, move.Col + 1),
                    move.Domino,
                    move.Domino.Side2,
                    branchSide: 1,
                    travelDirection: Orientation.HorizontalRight,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: Orientation.HorizontalLeft,
                    isCenterSpine: true,
                    horizontalRowSpanCells: 2,
                    horizontalRowCenterRow: move.Row,
                    horizontalRowHasDouble: false));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 0;
                newEndTravelDir = Orientation.HorizontalLeft;
                newEndPendingReverse = Orientation.HorizontalRight;
                break;

            case Orientation.PerpendicularVerticalFromLeft:
                // Horizontal Table Style opening double (Option A: vertical / perpendicular across horizontal spine):
                gridDto.Grid[move.Row - 1][move.Col] = move.Domino.Side1;
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side1;
                gridDto.Grid[move.Row + 1][move.Col] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side1;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                horizontalCenterRowLeftCol = move.Col;
                horizontalCenterRowRightCol = move.Col;
                horizontalCenterRowHasDouble = true;
                endDominoes.Add(new DominoEndPosition(
                    new GridCell(move.Row, move.Col - 1),
                    move.Domino,
                    move.Domino.Side1,
                    branchSide: 0,
                    travelDirection: Orientation.HorizontalLeft,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: Orientation.HorizontalRight,
                    isCenterSpine: true,
                    horizontalRowSpanCells: 1,
                    horizontalRowCenterRow: move.Row,
                    horizontalRowHasDouble: true));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 1;
                newEndTravelDir = Orientation.HorizontalRight;
                newEndPendingReverse = Orientation.HorizontalLeft;
                break;

            case Orientation.VerticalUp:
                // Vertical Table Style opening non-double:
                // Inner cell (row, col) exposes Side1 to Branch 0 (Down); outer cell (row - 1, col) exposes Side2 to Branch 1 (Up).
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side1;
                gridDto.Grid[move.Row - 1][move.Col] = move.Domino.Side2;
                move.InnerPip = move.Domino.Side1;
                move.OuterPip = move.Domino.Side2;
                move.BranchSide = 1;
                verticalCenterSpineTopRow = move.Row - 1;
                verticalCenterSpineBottomRow = move.Row;
                verticalCenterSpineHasDouble = false;
                endDominoes.Add(new DominoEndPosition(
                    new GridCell(move.Row + 1, move.Col),
                    move.Domino,
                    move.Domino.Side1,
                    branchSide: 0,
                    travelDirection: Orientation.VerticalDown,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: Orientation.VerticalUp,
                    verticalColumnSpanCells: 2,
                    verticalColumnCenterCol: move.Col,
                    verticalColumnHasDouble: false,
                    isCenterSpine: true));
                newEndOuterPip = move.Domino.Side2;
                newEndBranchSide = 1;
                newEndTravelDir = Orientation.VerticalUp;
                newEndPendingReverse = Orientation.VerticalDown;
                break;

            case Orientation.PerpendicularHorizontalFromBottom:
                // Vertical Table Style opening double (Option A: horizontal / perpendicular across vertical spine):
                gridDto.Grid[move.Row][move.Col - 1] = move.Domino.Side1;
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side1;
                gridDto.Grid[move.Row][move.Col + 1] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side1;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                verticalCenterSpineTopRow = move.Row;
                verticalCenterSpineBottomRow = move.Row;
                verticalCenterSpineHasDouble = true;
                endDominoes.Add(new DominoEndPosition(
                    new GridCell(move.Row + 1, move.Col),
                    move.Domino,
                    move.Domino.Side1,
                    branchSide: 0,
                    travelDirection: Orientation.VerticalDown,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: Orientation.VerticalUp,
                    verticalColumnSpanCells: 1,
                    verticalColumnCenterCol: move.Col,
                    verticalColumnHasDouble: true,
                    isCenterSpine: true));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 1;
                newEndTravelDir = Orientation.VerticalUp;
                newEndPendingReverse = Orientation.VerticalDown;
                break;

            default:
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side2;
                gridDto.Grid[move.Row][move.Col - 1] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side2;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                horizontalCenterRowLeftCol = move.Col - 1;
                horizontalCenterRowRightCol = move.Col;
                horizontalCenterRowHasDouble = false;
                endDominoes.Add(new DominoEndPosition(
                    new GridCell(move.Row, move.Col + 1),
                    move.Domino,
                    move.Domino.Side2,
                    branchSide: 1,
                    travelDirection: Orientation.HorizontalRight,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: Orientation.HorizontalLeft,
                    isCenterSpine: true,
                    horizontalRowSpanCells: 2,
                    horizontalRowCenterRow: move.Row,
                    horizontalRowHasDouble: false));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 0;
                newEndTravelDir = Orientation.HorizontalLeft;
                newEndPendingReverse = Orientation.HorizontalRight;
                break;
        }

        openEndA = move.Domino.Side1;
        openEndB = move.Domino.Side2;
        MoveHistory.AddToHistory(move);
        UpdatePlacementPositions(move, previousEnd: null, newEndOuterPip, newEndBranchSide, newEndTravelDir, foldStepsOverride: 0, pendingReverseOverride: newEndPendingReverse);
    }

    private bool CanPlaceDomino(GameMove move)
    {
        DominoEndPosition? endPos = FindEndPositionForMove(move, out bool isCornerTurnDouble, out Orientation cornerNewTravelDir, out _);
        if (endPos is null) return false;

        // Strict domino chain validation: the played tile MUST contain the targeted open end's pip value.
        if (move.Domino.Side1 != endPos.OpenPip && move.Domino.Side2 != endPos.OpenPip)
        {
            return false;
        }

        if (move.Row < 0 || move.Col < 0 || move.Row > gridDto.Row - 1 || move.Col > gridDto.Col - 1) return false;

        if (isCornerTurnDouble)
        {
            return CanPlaceCornerTurnDouble(move.Domino, new GridCell(move.Row, move.Col), endPos, cornerNewTravelDir);
        }

        return move.Orientation switch
        {
            Orientation.HorizontalLeft => validator.CanPlaceHorizontal(move.Domino, move.Row, move.Col, previousDominoOnLeft: false),
            Orientation.HorizontalRight => validator.CanPlaceHorizontal(move.Domino, move.Row, move.Col, previousDominoOnLeft: true),
            Orientation.VerticalUp => validator.CanPlaceVertical(move.Domino, move.Row, move.Col, previousDominoAtTop: false),
            Orientation.VerticalDown => validator.CanPlaceVertical(move.Domino, move.Row, move.Col, previousDominoAtTop: true),
            Orientation.PerpendicularHorizontalFromBottom => validator.CanPlaceDoubleHorizontal(move.Domino, move.Row, move.Col, previousDominoUp: false),
            Orientation.PerpendicularHorizontalFromTop => validator.CanPlaceDoubleHorizontal(move.Domino, move.Row, move.Col, previousDominoUp: true),
            Orientation.PerpendicularVerticalFromLeft => validator.CanPlaceDoubleVertical(move.Domino, move.Row, move.Col, previousDominoLeft: true),
            Orientation.PerpendicularVerticalFromRight => validator.CanPlaceDoubleVertical(move.Domino, move.Row, move.Col, previousDominoLeft: false),
            _ => false
        };
    }

    public List<GameMove> GetDominoPossibleMoves(Domino domino, long playerId)
    {
        List<GameMove> possibleMoves = [];

        foreach (DominoEndPosition endPos in endDominoes)
        {
            if (domino.Side1 != endPos.OpenPip && domino.Side2 != endPos.OpenPip) continue;

            int innerPip = endPos.OpenPip;
            int outerPip = domino.Side1 == innerPip ? domino.Side2 : domino.Side1;

            if (domino.IsDouble() &&
                TryGetCornerDoublePlan(endPos, out GridCell cornerCell, out Orientation cornerOrientation, out _, out _))
            {
                GameMove cornerCandidate = new(domino, cornerCell.Row, cornerCell.Col, cornerOrientation, playerId, innerPip, outerPip, endPos.BranchSide);
                if (CanPlaceDomino(cornerCandidate))
                {
                    possibleMoves.Add(cornerCandidate);
                    continue;
                }
            }

            Orientation[] orderedCandidates = BuildDeterministicOrientations(endPos, domino.IsDouble());
            foreach (Orientation orientation in orderedCandidates)
            {
                GameMove candidate = new(domino, endPos.GridCell.Row, endPos.GridCell.Col, orientation, playerId, innerPip, outerPip, endPos.BranchSide);
                if (CanPlaceDomino(candidate))
                {
                    possibleMoves.Add(candidate);
                    break;
                }
            }
        }
        return possibleMoves;
    }

    public List<GameMove> GetPlayerPossibleMoves(GamePlayer player)
    {
        return player.Hand
            .SelectMany(domino => GetDominoPossibleMoves(domino, player.Id))
            .ToList();
    }

    private void AddDomino(GameMove move)
    {
        DominoEndPosition endPos = FindEndPositionForMove(move, out bool isCornerTurnDouble, out Orientation cornerNewTravelDir, out bool cornerIsEnteringTurn)
            ?? throw new InvalidOperationException($"No open end position at ({move.Row}, {move.Col}).");

        int innerPip = endPos.OpenPip;
        int outerPip = move.Domino.Side1 == innerPip ? move.Domino.Side2 : move.Domino.Side1;
        int branchSide = endPos.BranchSide;

        move.InnerPip = innerPip;
        move.OuterPip = outerPip;
        move.BranchSide = branchSide;

        switch (move.Orientation)
        {
            case Orientation.HorizontalLeft:
                gridDto.Grid[move.Row][move.Col] = innerPip;
                gridDto.Grid[move.Row][move.Col - 1] = outerPip;
                break;
            case Orientation.HorizontalRight:
                gridDto.Grid[move.Row][move.Col] = innerPip;
                gridDto.Grid[move.Row][move.Col + 1] = outerPip;
                break;
            case Orientation.VerticalUp:
                gridDto.Grid[move.Row][move.Col] = innerPip;
                gridDto.Grid[move.Row - 1][move.Col] = outerPip;
                break;
            case Orientation.VerticalDown:
                gridDto.Grid[move.Row][move.Col] = innerPip;
                gridDto.Grid[move.Row + 1][move.Col] = outerPip;
                break;
            case Orientation.PerpendicularHorizontalFromBottom:
            case Orientation.PerpendicularHorizontalFromTop:
                gridDto.Grid[move.Row][move.Col - 1] = innerPip;
                gridDto.Grid[move.Row][move.Col] = innerPip;
                gridDto.Grid[move.Row][move.Col + 1] = innerPip;
                break;
            case Orientation.PerpendicularVerticalFromLeft:
            case Orientation.PerpendicularVerticalFromRight:
                gridDto.Grid[move.Row - 1][move.Col] = innerPip;
                gridDto.Grid[move.Row][move.Col] = innerPip;
                gridDto.Grid[move.Row + 1][move.Col] = innerPip;
                break;
        }

        if (branchSide == 0)
        {
            openEndA = outerPip;
        }
        else
        {
            openEndB = outerPip;
        }

        MoveHistory.AddToHistory(move);
        if (isCornerTurnDouble)
        {
            int nextFoldSteps = cornerIsEnteringTurn ? SerpentineFoldSteps : 0;
            Orientation nextPendingReverse = cornerIsEnteringTurn
                ? OppositeDirection(endPos.TravelDirection)
                : OppositeDirection(cornerNewTravelDir);
            UpdatePlacementPositions(
                move,
                endPos,
                outerPip,
                branchSide,
                travelOverride: cornerNewTravelDir,
                foldStepsOverride: nextFoldSteps,
                pendingReverseOverride: nextPendingReverse,
                isCornerTurnDouble: true,
                cornerIsEnteringTurn: cornerIsEnteringTurn);
        }
        else
        {
            UpdatePlacementPositions(move, endPos, outerPip, branchSide);
        }
    }

    private void UpdatePlacementPositions(
        GameMove move,
        DominoEndPosition? previousEnd,
        int outerPip,
        int branchSide,
        Orientation? travelOverride = null,
        int? foldStepsOverride = null,
        Orientation? pendingReverseOverride = null,
        bool isCornerTurnDouble = false,
        bool cornerIsEnteringTurn = false)
    {
        List<DominoEndPosition> newEndDominoes = endDominoes.Where(endPosition =>
            !ReferenceEquals(endPosition, previousEnd) &&
            gridDto.Grid[endPosition.GridCell.Row][endPosition.GridCell.Col] == GameGridDto.EmptySpotValue).ToList();

        (Orientation nextTravel, int nextFoldSteps, Orientation nextPendingReverse) = travelOverride.HasValue
            ? (travelOverride.Value, foldStepsOverride ?? 0, pendingReverseOverride ?? OppositeDirection(travelOverride.Value))
            : ComputeNextSerpentineState(move.Orientation, previousEnd, branchSide);

        if (RoatanTableStyle == RoatanTableStyle.Vertical)
        {
            DominoEndPosition? verticalEnd = BuildNextVerticalEndPosition(
                move,
                previousEnd,
                outerPip,
                branchSide,
                nextTravel,
                nextPendingReverse,
                isCornerTurnDouble,
                cornerIsEnteringTurn);

            if (verticalEnd is not null)
            {
                newEndDominoes.Add(verticalEnd);
            }

            endDominoes.Clear();
            endDominoes = newEndDominoes;
            return;
        }

        DominoEndPosition? horizontalEnd = BuildNextHorizontalEndPosition(
            move,
            previousEnd,
            outerPip,
            branchSide,
            nextTravel,
            nextPendingReverse,
            isCornerTurnDouble,
            cornerIsEnteringTurn);

        if (horizontalEnd is not null)
        {
            newEndDominoes.Add(horizontalEnd);
        }

        endDominoes.Clear();
        endDominoes = newEndDominoes;
    }

    private DominoEndPosition? BuildNextHorizontalEndPosition(
        GameMove move,
        DominoEndPosition? previousEnd,
        int outerPip,
        int branchSide,
        Orientation nextTravel,
        Orientation nextPendingReverse,
        bool isCornerTurnDouble,
        bool cornerIsEnteringTurn)
    {
        if (isCornerTurnDouble)
        {
            GridCell nextCell = OffsetCell(new GridCell(move.Row, move.Col), nextTravel);
            if (!IsCellInsideMargin(nextCell)) return null;

            if (cornerIsEnteringTurn)
            {
                int prevRowCenter = previousEnd is not null && previousEnd.HorizontalRowCenterRow >= 0
                    ? previousEnd.HorizontalRowCenterRow
                    : (previousEnd?.GridCell.Row ?? move.Row);
                bool prevRowHasDouble = (previousEnd?.IsCenterSpine == true && horizontalCenterRowHasDouble) ||
                                        (previousEnd?.HorizontalRowHasDouble ?? false);
                double prevOuter = ComputeHorizontalRowOuterEdge(prevRowCenter, prevRowHasDouble, nextTravel);

                return new DominoEndPosition(
                    nextCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: nextTravel,
                    foldStepsRemaining: 1,
                    pendingReverseDirection: nextPendingReverse,
                    isBridgeTurnReady: false,
                    isCenterSpine: false,
                    horizontalRowSpanCells: 0,
                    horizontalRowCenterRow: prevRowCenter,
                    horizontalRowHasDouble: prevRowHasDouble,
                    bridgePrevRowOuterEdge: prevOuter);
            }

            // Exiting vertical bridge via staggered corner-turn double into a new horizontal row:
            // the vertical corner double is centered on move.Row (protruding 1 cell outward in both directions)
            // and occupies 1 horizontal col (0.5 standard tile) with the next tile exiting centered from move.Row.
            return new DominoEndPosition(
                nextCell,
                move.Domino,
                outerPip,
                branchSide,
                travelDirection: nextTravel,
                foldStepsRemaining: 0,
                pendingReverseDirection: nextPendingReverse,
                isBridgeTurnReady: false,
                isCenterSpine: false,
                horizontalRowSpanCells: 1,
                horizontalRowCenterRow: move.Row,
                horizontalRowHasDouble: true,
                bridgePrevRowOuterEdge: 0.0);
        }

        switch (move.Orientation)
        {
            case Orientation.HorizontalLeft:
            case Orientation.HorizontalRight:
            {
                GridCell nextCell = move.Orientation == Orientation.HorizontalLeft
                    ? new GridCell(move.Row, move.Col - 2)
                    : new GridCell(move.Row, move.Col + 2);
                if (!IsCellInsideMargin(nextCell)) return null;

                bool continuingRow = previousEnd is not null && IsOnPrimaryAxis(previousEnd.TravelDirection);
                bool isCenterSpine = previousEnd is null || (continuingRow && previousEnd.IsCenterSpine);
                int nextSpan = continuingRow ? previousEnd!.HorizontalRowSpanCells + 2 : 2;
                int nextCenter = continuingRow && previousEnd!.HorizontalRowCenterRow >= 0
                    ? previousEnd.HorizontalRowCenterRow
                    : move.Row;
                bool nextHasDouble = continuingRow && previousEnd!.HorizontalRowHasDouble;

                if (isCenterSpine)
                {
                    int tileLeftCol = move.Orientation == Orientation.HorizontalLeft ? move.Col - 1 : move.Col;
                    int tileRightCol = move.Orientation == Orientation.HorizontalLeft ? move.Col : move.Col + 1;
                    ExpandHorizontalCenterRowCols(tileLeftCol, tileRightCol);
                    nextHasDouble = nextHasDouble || horizontalCenterRowHasDouble;
                }

                return new DominoEndPosition(
                    nextCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: move.Orientation,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: OppositeDirection(move.Orientation),
                    isBridgeTurnReady: false,
                    isCenterSpine: isCenterSpine,
                    horizontalRowSpanCells: nextSpan,
                    horizontalRowCenterRow: nextCenter,
                    horizontalRowHasDouble: nextHasDouble);
            }

            case Orientation.PerpendicularVerticalFromLeft:
            case Orientation.PerpendicularVerticalFromRight:
            {
                GridCell nextCell = move.Orientation == Orientation.PerpendicularVerticalFromLeft
                    ? new GridCell(move.Row, move.Col + 1)
                    : new GridCell(move.Row, move.Col - 1);
                if (!IsCellInsideMargin(nextCell)) return null;

                bool isCenterSpine = previousEnd is null || previousEnd.IsCenterSpine;
                int nextSpan = (previousEnd?.HorizontalRowSpanCells ?? 0) + 1;
                int nextCenter = previousEnd is not null && previousEnd.HorizontalRowCenterRow >= 0
                    ? previousEnd.HorizontalRowCenterRow
                    : move.Row;

                if (isCenterSpine)
                {
                    ExpandHorizontalCenterRowCols(move.Col, move.Col);
                    horizontalCenterRowHasDouble = true;
                }

                return new DominoEndPosition(
                    nextCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: nextTravel,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: OppositeDirection(nextTravel),
                    isBridgeTurnReady: false,
                    isCenterSpine: isCenterSpine,
                    horizontalRowSpanCells: nextSpan,
                    horizontalRowCenterRow: nextCenter,
                    horizontalRowHasDouble: true);
            }

            case Orientation.VerticalUp:
            case Orientation.VerticalDown:
            {
                bool enteringBridge = previousEnd is not null && IsOnPrimaryAxis(previousEnd.TravelDirection);
                int prevRowCenter = previousEnd is not null && previousEnd.HorizontalRowCenterRow >= 0
                    ? previousEnd.HorizontalRowCenterRow
                    : move.Row;
                bool prevRowHasDouble = (enteringBridge && previousEnd!.IsCenterSpine && horizontalCenterRowHasDouble) ||
                                        (previousEnd?.HorizontalRowHasDouble ?? false);
                Orientation bridgeReverse = enteringBridge
                    ? OppositeDirection(previousEnd!.TravelDirection)
                    : (previousEnd?.PendingReverseDirection ?? OppositeDirection(GetDefaultPrimaryDirection(branchSide)));
                double prevOuter = enteringBridge
                    ? ComputeHorizontalRowOuterEdge(prevRowCenter, prevRowHasDouble, move.Orientation)
                    : (previousEnd?.BridgePrevRowOuterEdge ?? ComputeHorizontalRowOuterEdge(prevRowCenter, prevRowHasDouble, move.Orientation));

                GridCell outerHalfCell = OffsetCell(new GridCell(move.Row, move.Col), move.Orientation);
                double clearGapAtOuterHalf = ComputeHorizontalBridgeClearGap(outerHalfCell.Row, move.Orientation, prevOuter);

                if (clearGapAtOuterHalf >= HorizontalBridgeMinClearGapTileWidths)
                {
                    GridCell turnCell = OffsetCell(outerHalfCell, bridgeReverse);
                    if (IsCellInsideMargin(turnCell) &&
                        gridDto.Grid[turnCell.Row][turnCell.Col] == GameGridDto.EmptySpotValue)
                    {
                        return new DominoEndPosition(
                            turnCell,
                            move.Domino,
                            outerPip,
                            branchSide,
                            travelDirection: move.Orientation,
                            foldStepsRemaining: 0,
                            pendingReverseDirection: bridgeReverse,
                            isBridgeTurnReady: true,
                            isCenterSpine: false,
                            horizontalRowSpanCells: 0,
                            horizontalRowCenterRow: prevRowCenter,
                            horizontalRowHasDouble: prevRowHasDouble,
                            bridgePrevRowOuterEdge: prevOuter);
                    }
                }

                GridCell continueCell = OffsetCell(outerHalfCell, move.Orientation);
                if (!IsCellInsideMargin(continueCell)) return null;

                return new DominoEndPosition(
                    continueCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: move.Orientation,
                    foldStepsRemaining: 1,
                    pendingReverseDirection: bridgeReverse,
                    isBridgeTurnReady: false,
                    isCenterSpine: false,
                    horizontalRowSpanCells: 0,
                    horizontalRowCenterRow: prevRowCenter,
                    horizontalRowHasDouble: prevRowHasDouble,
                    bridgePrevRowOuterEdge: prevOuter);
            }

            case Orientation.PerpendicularHorizontalFromBottom:
            case Orientation.PerpendicularHorizontalFromTop:
            {
                GridCell continueCell = move.Orientation == Orientation.PerpendicularHorizontalFromBottom
                    ? new GridCell(move.Row - 1, move.Col)
                    : new GridCell(move.Row + 1, move.Col);
                if (!IsCellInsideMargin(continueCell)) return null;

                Orientation bridgeReverse = previousEnd?.PendingReverseDirection ?? OppositeDirection(GetDefaultPrimaryDirection(branchSide));
                return new DominoEndPosition(
                    continueCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: nextTravel,
                    foldStepsRemaining: 1,
                    pendingReverseDirection: bridgeReverse,
                    isBridgeTurnReady: false,
                    isCenterSpine: false,
                    horizontalRowSpanCells: 0,
                    horizontalRowCenterRow: previousEnd?.HorizontalRowCenterRow ?? -1,
                    horizontalRowHasDouble: previousEnd?.HorizontalRowHasDouble ?? false,
                    bridgePrevRowOuterEdge: previousEnd?.BridgePrevRowOuterEdge ?? 0.0);
            }

            default:
                return null;
        }
    }

    private static double ComputeHorizontalRowOuterEdge(int rowCenterRow, bool rowHasDouble, Orientation bridgeDir)
    {
        double halfHeight = rowHasDouble ? 1.0 : 0.5;
        return bridgeDir == Orientation.VerticalDown
            ? rowCenterRow + halfHeight
            : rowCenterRow - halfHeight;
    }

    private static double ComputeHorizontalBridgeClearGap(int candidateRow, Orientation bridgeDir, double prevRowOuterEdge)
    {
        return bridgeDir == Orientation.VerticalDown
            ? (candidateRow - 0.5) - prevRowOuterEdge
            : prevRowOuterEdge - (candidateRow + 0.5);
    }

    private DominoEndPosition? BuildNextVerticalEndPosition(
        GameMove move,
        DominoEndPosition? previousEnd,
        int outerPip,
        int branchSide,
        Orientation nextTravel,
        Orientation nextPendingReverse,
        bool isCornerTurnDouble,
        bool cornerIsEnteringTurn)
    {
        if (isCornerTurnDouble)
        {
            GridCell nextCell = OffsetCell(new GridCell(move.Row, move.Col), nextTravel);
            if (!IsCellInsideMargin(nextCell)) return null;

            if (cornerIsEnteringTurn)
            {
                int prevColCenter = previousEnd is not null && previousEnd.VerticalColumnCenterCol >= 0
                    ? previousEnd.VerticalColumnCenterCol
                    : (previousEnd?.GridCell.Col ?? move.Col);
                bool prevColHasDouble = (previousEnd?.IsCenterSpine == true && verticalCenterSpineHasDouble) ||
                                        (previousEnd?.VerticalColumnHasDouble ?? false);
                double prevOuter = ComputeVerticalColumnOuterEdge(prevColCenter, prevColHasDouble, nextTravel);

                return new DominoEndPosition(
                    nextCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: nextTravel,
                    foldStepsRemaining: 1,
                    pendingReverseDirection: nextPendingReverse,
                    verticalColumnSpanCells: 0,
                    verticalColumnCenterCol: prevColCenter,
                    verticalColumnHasDouble: prevColHasDouble,
                    bridgePrevColumnOuterEdge: prevOuter,
                    isBridgeTurnReady: false,
                    isCenterSpine: false);
            }

            // Exiting horizontal bridge via staggered corner-turn double into a new vertical column:
            // the horizontal corner double is centered on move.Col (protruding 1 cell outward in both directions)
            // and occupies 1 vertical row (0.5 standard tile) with the next tile exiting centered from move.Col.
            return new DominoEndPosition(
                nextCell,
                move.Domino,
                outerPip,
                branchSide,
                travelDirection: nextTravel,
                foldStepsRemaining: 0,
                pendingReverseDirection: nextPendingReverse,
                verticalColumnSpanCells: 1,
                verticalColumnCenterCol: move.Col,
                verticalColumnHasDouble: true,
                bridgePrevColumnOuterEdge: 0.0,
                isBridgeTurnReady: false,
                isCenterSpine: false);
        }

        switch (move.Orientation)
        {
            case Orientation.VerticalUp:
            case Orientation.VerticalDown:
            {
                GridCell nextCell = move.Orientation == Orientation.VerticalUp
                    ? new GridCell(move.Row - 2, move.Col)
                    : new GridCell(move.Row + 2, move.Col);
                if (!IsCellInsideMargin(nextCell)) return null;

                bool continuingColumn = previousEnd is not null && IsOnPrimaryAxis(previousEnd.TravelDirection);
                bool isCenterSpine = previousEnd is null || (continuingColumn && previousEnd.IsCenterSpine);
                int nextSpan = continuingColumn ? previousEnd!.VerticalColumnSpanCells + 2 : 2;
                int nextCenter = continuingColumn && previousEnd!.VerticalColumnCenterCol >= 0
                    ? previousEnd.VerticalColumnCenterCol
                    : move.Col;
                bool nextHasDouble = continuingColumn && previousEnd!.VerticalColumnHasDouble;

                if (isCenterSpine)
                {
                    int tileTopRow = move.Orientation == Orientation.VerticalUp ? move.Row - 1 : move.Row;
                    int tileBottomRow = move.Orientation == Orientation.VerticalUp ? move.Row : move.Row + 1;
                    ExpandVerticalCenterSpineRows(tileTopRow, tileBottomRow);
                    nextHasDouble = nextHasDouble || verticalCenterSpineHasDouble;
                }

                return new DominoEndPosition(
                    nextCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: move.Orientation,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: OppositeDirection(move.Orientation),
                    verticalColumnSpanCells: nextSpan,
                    verticalColumnCenterCol: nextCenter,
                    verticalColumnHasDouble: nextHasDouble,
                    isCenterSpine: isCenterSpine);
            }

            case Orientation.PerpendicularHorizontalFromBottom:
            case Orientation.PerpendicularHorizontalFromTop:
            {
                GridCell nextCell = move.Orientation == Orientation.PerpendicularHorizontalFromBottom
                    ? new GridCell(move.Row - 1, move.Col)
                    : new GridCell(move.Row + 1, move.Col);
                if (!IsCellInsideMargin(nextCell)) return null;

                bool isCenterSpine = previousEnd is null || previousEnd.IsCenterSpine;
                int nextSpan = (previousEnd?.VerticalColumnSpanCells ?? 0) + 1;
                int nextCenter = previousEnd is not null && previousEnd.VerticalColumnCenterCol >= 0
                    ? previousEnd.VerticalColumnCenterCol
                    : move.Col;

                if (isCenterSpine)
                {
                    ExpandVerticalCenterSpineRows(move.Row, move.Row);
                    verticalCenterSpineHasDouble = true;
                }

                return new DominoEndPosition(
                    nextCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: nextTravel,
                    foldStepsRemaining: 0,
                    pendingReverseDirection: OppositeDirection(nextTravel),
                    verticalColumnSpanCells: nextSpan,
                    verticalColumnCenterCol: nextCenter,
                    verticalColumnHasDouble: true,
                    isCenterSpine: isCenterSpine);
            }

            case Orientation.HorizontalRight:
            case Orientation.HorizontalLeft:
            {
                bool enteringBridge = previousEnd is not null && IsOnPrimaryAxis(previousEnd.TravelDirection);
                int prevColCenter = previousEnd is not null && previousEnd.VerticalColumnCenterCol >= 0
                    ? previousEnd.VerticalColumnCenterCol
                    : move.Col;
                bool prevColHasDouble = (enteringBridge && previousEnd!.IsCenterSpine && verticalCenterSpineHasDouble) ||
                                        (previousEnd?.VerticalColumnHasDouble ?? false);
                Orientation bridgeReverse = enteringBridge
                    ? OppositeDirection(previousEnd!.TravelDirection)
                    : (previousEnd?.PendingReverseDirection ?? OppositeDirection(GetDefaultPrimaryDirection(branchSide)));
                double prevOuter = enteringBridge
                    ? ComputeVerticalColumnOuterEdge(prevColCenter, prevColHasDouble, move.Orientation)
                    : (previousEnd?.BridgePrevColumnOuterEdge ?? ComputeVerticalColumnOuterEdge(prevColCenter, prevColHasDouble, move.Orientation));

                GridCell outerHalfCell = OffsetCell(new GridCell(move.Row, move.Col), move.Orientation);
                double clearGapAtOuterHalf = ComputeVerticalBridgeClearGap(outerHalfCell.Col, move.Orientation, prevOuter);

                if (clearGapAtOuterHalf >= VerticalBridgeMinClearGapTileWidths)
                {
                    GridCell turnCell = OffsetCell(outerHalfCell, bridgeReverse);
                    if (IsCellInsideMargin(turnCell) &&
                        gridDto.Grid[turnCell.Row][turnCell.Col] == GameGridDto.EmptySpotValue)
                    {
                        return new DominoEndPosition(
                            turnCell,
                            move.Domino,
                            outerPip,
                            branchSide,
                            travelDirection: move.Orientation,
                            foldStepsRemaining: 0,
                            pendingReverseDirection: bridgeReverse,
                            verticalColumnSpanCells: 0,
                            verticalColumnCenterCol: prevColCenter,
                            verticalColumnHasDouble: prevColHasDouble,
                            bridgePrevColumnOuterEdge: prevOuter,
                            isBridgeTurnReady: true);
                    }
                }

                GridCell continueCell = OffsetCell(outerHalfCell, move.Orientation);
                if (!IsCellInsideMargin(continueCell)) return null;

                return new DominoEndPosition(
                    continueCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: move.Orientation,
                    foldStepsRemaining: 1,
                    pendingReverseDirection: bridgeReverse,
                    verticalColumnSpanCells: 0,
                    verticalColumnCenterCol: prevColCenter,
                    verticalColumnHasDouble: prevColHasDouble,
                    bridgePrevColumnOuterEdge: prevOuter,
                    isBridgeTurnReady: false);
            }

            case Orientation.PerpendicularVerticalFromLeft:
            case Orientation.PerpendicularVerticalFromRight:
            {
                GridCell continueCell = move.Orientation == Orientation.PerpendicularVerticalFromLeft
                    ? new GridCell(move.Row, move.Col + 1)
                    : new GridCell(move.Row, move.Col - 1);
                if (!IsCellInsideMargin(continueCell)) return null;

                Orientation bridgeReverse = previousEnd?.PendingReverseDirection ?? OppositeDirection(GetDefaultPrimaryDirection(branchSide));
                return new DominoEndPosition(
                    continueCell,
                    move.Domino,
                    outerPip,
                    branchSide,
                    travelDirection: nextTravel,
                    foldStepsRemaining: 1,
                    pendingReverseDirection: bridgeReverse,
                    verticalColumnSpanCells: 0,
                    verticalColumnCenterCol: previousEnd?.VerticalColumnCenterCol ?? -1,
                    verticalColumnHasDouble: previousEnd?.VerticalColumnHasDouble ?? false,
                    bridgePrevColumnOuterEdge: previousEnd?.BridgePrevColumnOuterEdge ?? 0.0,
                    isBridgeTurnReady: false);
            }

            default:
                return null;
        }
    }

    private static double ComputeVerticalColumnOuterEdge(int columnCenterCol, bool columnHasDouble, Orientation bridgeDir)
    {
        double halfWidth = columnHasDouble ? 1.0 : 0.5;
        return bridgeDir == Orientation.HorizontalRight
            ? columnCenterCol + halfWidth
            : columnCenterCol - halfWidth;
    }

    private static double ComputeVerticalBridgeClearGap(int candidateColumnCol, Orientation bridgeDir, double prevColumnOuterEdge)
    {
        return bridgeDir == Orientation.HorizontalRight
            ? (candidateColumnCol - 0.5) - prevColumnOuterEdge
            : prevColumnOuterEdge - (candidateColumnCol + 0.5);
    }

    private Orientation[] BuildDeterministicOrientations(DominoEndPosition endPos, bool isDouble)
    {
        if (isDouble)
        {
            Orientation primaryDouble = endPos.TravelDirection switch
            {
                Orientation.HorizontalRight => Orientation.PerpendicularVerticalFromLeft,
                Orientation.HorizontalLeft => Orientation.PerpendicularVerticalFromRight,
                Orientation.VerticalUp => Orientation.PerpendicularHorizontalFromBottom,
                Orientation.VerticalDown => Orientation.PerpendicularHorizontalFromTop,
                _ => RoatanTableStyle == RoatanTableStyle.Vertical
                    ? Orientation.PerpendicularHorizontalFromBottom
                    : Orientation.PerpendicularVerticalFromLeft
            };

            Orientation[] allDoubles =
            [
                Orientation.PerpendicularVerticalFromLeft,
                Orientation.PerpendicularVerticalFromRight,
                Orientation.PerpendicularHorizontalFromBottom,
                Orientation.PerpendicularHorizontalFromTop
            ];

            List<Orientation> orderedDoubles = [primaryDouble];
            foreach (Orientation candidate in allDoubles)
            {
                if (!orderedDoubles.Contains(candidate))
                {
                    orderedDoubles.Add(candidate);
                }
            }
            return [.. orderedDoubles];
        }

        Orientation foldDir = GetFoldDirection(endPos.BranchSide);
        Orientation travel = endPos.TravelDirection;

        List<Orientation> ordered = [];
        if (IsOnPrimaryAxis(travel))
        {
            if (IsAtTableMargin(endPos))
            {
                ordered.Add(foldDir);
                ordered.Add(travel);
                ordered.Add(OppositeDirection(foldDir));
                ordered.Add(OppositeDirection(travel));
            }
            else
            {
                ordered.Add(travel);
                ordered.Add(foldDir);
                ordered.Add(OppositeDirection(foldDir));
                ordered.Add(OppositeDirection(travel));
            }
        }
        else
        {
            if (endPos.FoldStepsRemaining > 0)
            {
                ordered.Add(travel);
                ordered.Add(endPos.PendingReverseDirection);
                ordered.Add(OppositeDirection(endPos.PendingReverseDirection));
                ordered.Add(OppositeDirection(travel));
            }
            else
            {
                ordered.Add(endPos.PendingReverseDirection);
                ordered.Add(travel);
                ordered.Add(OppositeDirection(endPos.PendingReverseDirection));
                ordered.Add(OppositeDirection(travel));
            }
        }

        return ordered.Distinct().ToArray();
    }

    private (Orientation NextTravel, int NextFoldSteps, Orientation NextPendingReverse) ComputeNextSerpentineState(
        Orientation placedOrientation,
        DominoEndPosition? previousEnd,
        int branchSide)
    {
        if (IsPerpendicularDouble(placedOrientation))
        {
            Orientation travel = placedOrientation switch
            {
                Orientation.PerpendicularVerticalFromLeft => Orientation.HorizontalRight,
                Orientation.PerpendicularVerticalFromRight => Orientation.HorizontalLeft,
                Orientation.PerpendicularHorizontalFromBottom => Orientation.VerticalUp,
                Orientation.PerpendicularHorizontalFromTop => Orientation.VerticalDown,
                _ => previousEnd?.TravelDirection ?? GetDefaultPrimaryDirection(branchSide)
            };

            // Doubles sit perpendicular to the local travel axis and do NOT consume serpentine fold steps.
            int remaining = previousEnd?.FoldStepsRemaining ?? 0;
            Orientation pendingRev = previousEnd?.PendingReverseDirection ?? OppositeDirection(travel);
            return (travel, remaining, pendingRev);
        }

        if (IsOnPrimaryAxis(placedOrientation))
        {
            return (placedOrientation, 0, OppositeDirection(placedOrientation));
        }

        // Placed a non-double along the fold axis (90-degree turn segment).
        if (previousEnd is not null && IsOnPrimaryAxis(previousEnd.TravelDirection))
        {
            // Step 1 of the 2-step serpentine turn.
            return (placedOrientation, SerpentineFoldSteps - 1, OppositeDirection(previousEnd.TravelDirection));
        }

        int prevRemaining = previousEnd?.FoldStepsRemaining ?? (SerpentineFoldSteps - 1);
        Orientation prevPending = previousEnd?.PendingReverseDirection ?? OppositeDirection(GetDefaultPrimaryDirection(branchSide));
        return (placedOrientation, Math.Max(0, prevRemaining - 1), prevPending);
    }

    private bool IsOnPrimaryAxis(Orientation orientation)
    {
        return RoatanTableStyle == RoatanTableStyle.Vertical
            ? orientation is Orientation.VerticalUp or Orientation.VerticalDown
            : orientation is Orientation.HorizontalLeft or Orientation.HorizontalRight;
    }

    private void ExpandHorizontalCenterRowCols(int leftCol, int rightCol)
    {
        if (horizontalCenterRowLeftCol < 0)
        {
            horizontalCenterRowLeftCol = leftCol;
            horizontalCenterRowRightCol = rightCol;
        }
        else
        {
            horizontalCenterRowLeftCol = Math.Min(horizontalCenterRowLeftCol, leftCol);
            horizontalCenterRowRightCol = Math.Max(horizontalCenterRowRightCol, rightCol);
        }
    }

    private void ExpandVerticalCenterSpineRows(int topRow, int bottomRow)
    {
        if (verticalCenterSpineTopRow < 0)
        {
            verticalCenterSpineTopRow = topRow;
            verticalCenterSpineBottomRow = bottomRow;
        }
        else
        {
            verticalCenterSpineTopRow = Math.Min(verticalCenterSpineTopRow, topRow);
            verticalCenterSpineBottomRow = Math.Max(verticalCenterSpineBottomRow, bottomRow);
        }
    }

    private bool IsAtTableMargin(DominoEndPosition endPos)
    {
        if (RoatanTableStyle == RoatanTableStyle.Vertical)
        {
            if (endPos.IsCenterSpine)
            {
                if (VerticalCenterSpineCombinedSpanCells >= VerticalColumnMaxSpanCells ||
                    endPos.VerticalColumnSpanCells >= VerticalCenterSpineSingleArmMaxSpanCells)
                {
                    return true;
                }
            }
            else if (endPos.VerticalColumnSpanCells >= VerticalColumnMaxSpanCells)
            {
                return true;
            }

            return (endPos.TravelDirection == Orientation.VerticalUp && endPos.GridCell.Row <= 5) ||
                   (endPos.TravelDirection == Orientation.VerticalDown && endPos.GridCell.Row >= gridDto.Row - 6);
        }

        if (endPos.IsCenterSpine)
        {
            if (HorizontalCenterRowCombinedSpanCells >= HorizontalRowMaxSpanCells ||
                endPos.HorizontalRowSpanCells >= HorizontalCenterRowSingleArmMaxSpanCells)
            {
                return true;
            }
        }
        else if (endPos.HorizontalRowSpanCells >= HorizontalRowMaxSpanCells)
        {
            return true;
        }

        return (endPos.TravelDirection == Orientation.HorizontalLeft && endPos.GridCell.Col <= 5) ||
               (endPos.TravelDirection == Orientation.HorizontalRight && endPos.GridCell.Col >= gridDto.Col - 6);
    }

    private Orientation GetFoldDirection(int branchSide)
    {
        if (RoatanTableStyle == RoatanTableStyle.Vertical)
        {
            return branchSide == 0 ? Orientation.HorizontalLeft : Orientation.HorizontalRight;
        }

        return branchSide == 0 ? Orientation.VerticalUp : Orientation.VerticalDown;
    }

    private Orientation GetDefaultPrimaryDirection(int branchSide)
    {
        if (RoatanTableStyle == RoatanTableStyle.Vertical)
        {
            return branchSide == 0 ? Orientation.VerticalDown : Orientation.VerticalUp;
        }

        return branchSide == 0 ? Orientation.HorizontalLeft : Orientation.HorizontalRight;
    }

    private static bool IsPerpendicularDouble(Orientation orientation)
    {
        return orientation is Orientation.PerpendicularHorizontalFromBottom
            or Orientation.PerpendicularHorizontalFromTop
            or Orientation.PerpendicularVerticalFromLeft
            or Orientation.PerpendicularVerticalFromRight;
    }

    private static Orientation OppositeDirection(Orientation orientation)
    {
        return orientation switch
        {
            Orientation.HorizontalLeft => Orientation.HorizontalRight,
            Orientation.HorizontalRight => Orientation.HorizontalLeft,
            Orientation.VerticalUp => Orientation.VerticalDown,
            Orientation.VerticalDown => Orientation.VerticalUp,
            _ => Orientation.HorizontalLeft
        };
    }

    private bool TryGetCornerDoublePlan(
        DominoEndPosition endPos,
        out GridCell cornerCell,
        out Orientation cornerOrientation,
        out Orientation newTravelDir,
        out bool isEnteringTurn)
    {
        Orientation prevDir = endPos.TravelDirection;
        if (IsOnPrimaryAxis(prevDir))
        {
            if (!IsAtTableMargin(endPos))
            {
                cornerCell = new GridCell(0, 0);
                cornerOrientation = default;
                newTravelDir = default;
                isEnteringTurn = false;
                return false;
            }

            newTravelDir = GetFoldDirection(endPos.BranchSide);
            isEnteringTurn = true;
        }
        else
        {
            if (endPos.FoldStepsRemaining > 0)
            {
                cornerCell = new GridCell(0, 0);
                cornerOrientation = default;
                newTravelDir = default;
                isEnteringTurn = false;
                return false;
            }

            newTravelDir = endPos.PendingReverseDirection;
            isEnteringTurn = false;
        }

        // Staggered half-tile 90-degree L-corner hinge geometry:
        // Step laterally by 1 cell into the new perpendicular axis AND shift forward by 1 cell
        // along the exiting segment so ONLY the double's trailing half touches outerHalfCell
        // (never flush against the previous tile's non-matching half), and the next tile exits
        // centered on the double's outer long face at cornerCell + newTravelDir.
        GridCell outerHalfCell = (!isEnteringTurn && endPos.IsBridgeTurnReady)
            ? OffsetCell(endPos.GridCell, OppositeDirection(newTravelDir))
            : OffsetCell(endPos.GridCell, OppositeDirection(prevDir));

        cornerCell = OffsetCell(OffsetCell(outerHalfCell, prevDir), newTravelDir);
        cornerOrientation = GetCornerDoubleOrientation(newTravelDir);
        return true;
    }

    private static Orientation GetCornerDoubleOrientation(Orientation newTravelDir)
    {
        return newTravelDir switch
        {
            Orientation.HorizontalRight => Orientation.PerpendicularVerticalFromLeft,
            Orientation.HorizontalLeft => Orientation.PerpendicularVerticalFromRight,
            Orientation.VerticalUp => Orientation.PerpendicularHorizontalFromBottom,
            Orientation.VerticalDown => Orientation.PerpendicularHorizontalFromTop,
            _ => Orientation.PerpendicularVerticalFromLeft
        };
    }

    private DominoEndPosition? FindEndPositionForMove(
        GameMove move,
        out bool isCornerTurnDouble,
        out Orientation cornerNewTravelDir,
        out bool cornerIsEnteringTurn)
    {
        if (move.Domino.IsDouble())
        {
            foreach (DominoEndPosition endPos in endDominoes)
            {
                if (TryGetCornerDoublePlan(endPos, out GridCell cornerCell, out Orientation cornerOrientation, out Orientation newDir, out bool entering) &&
                    cornerCell.Row == move.Row &&
                    cornerCell.Col == move.Col &&
                    move.Orientation == cornerOrientation)
                {
                    isCornerTurnDouble = true;
                    cornerNewTravelDir = newDir;
                    cornerIsEnteringTurn = entering;
                    return endPos;
                }
            }
        }

        DominoEndPosition? directEnd = FindEndPosition(move.Row, move.Col);
        if (directEnd is not null)
        {
            isCornerTurnDouble = false;
            cornerNewTravelDir = default;
            cornerIsEnteringTurn = false;
            return directEnd;
        }

        isCornerTurnDouble = false;
        cornerNewTravelDir = default;
        cornerIsEnteringTurn = false;
        return null;
    }

    private bool CanPlaceCornerTurnDouble(
        Domino domino,
        GridCell cornerCell,
        DominoEndPosition endPos,
        Orientation newTravelDir)
    {
        if (!domino.IsDouble()) return false;

        Orientation prevDir = endPos.TravelDirection;
        GridCell outerHalfCell = endPos.IsBridgeTurnReady
            ? OffsetCell(endPos.GridCell, OppositeDirection(newTravelDir))
            : OffsetCell(endPos.GridCell, OppositeDirection(prevDir));
        GridCell trailingCell = OffsetCell(cornerCell, OppositeDirection(prevDir));
        GridCell leadingCell = OffsetCell(cornerCell, prevDir);
        GridCell next1 = OffsetCell(cornerCell, newTravelDir);
        GridCell next2 = OffsetCell(next1, newTravelDir);
        GridCell trailingForward = OffsetCell(trailingCell, newTravelDir);
        GridCell leadingForward = OffsetCell(leadingCell, newTravelDir);

        if (!IsCellInsideMargin(outerHalfCell) ||
            !IsCellInsideMargin(trailingCell) ||
            !IsCellInsideMargin(cornerCell) ||
            !IsCellInsideMargin(leadingCell) ||
            !IsCellInsideMargin(next1) ||
            !IsCellInsideMargin(next2) ||
            !IsCellInsideMargin(trailingForward) ||
            !IsCellInsideMargin(leadingForward))
        {
            return false;
        }

        if (gridDto.Grid[outerHalfCell.Row][outerHalfCell.Col] != domino.Side1)
        {
            return false;
        }

        return gridDto.Grid[trailingCell.Row][trailingCell.Col] == GameGridDto.EmptySpotValue &&
               gridDto.Grid[cornerCell.Row][cornerCell.Col] == GameGridDto.EmptySpotValue &&
               gridDto.Grid[leadingCell.Row][leadingCell.Col] == GameGridDto.EmptySpotValue &&
               gridDto.Grid[next1.Row][next1.Col] == GameGridDto.EmptySpotValue &&
               gridDto.Grid[next2.Row][next2.Col] == GameGridDto.EmptySpotValue &&
               gridDto.Grid[trailingForward.Row][trailingForward.Col] == GameGridDto.EmptySpotValue &&
               gridDto.Grid[leadingForward.Row][leadingForward.Col] == GameGridDto.EmptySpotValue;
    }

    private bool IsCellInsideMargin(GridCell cell)
    {
        return cell.Row > 0 && cell.Row < gridDto.Row - 1 &&
               cell.Col > 0 && cell.Col < gridDto.Col - 1;
    }

    private static GridCell OffsetCell(GridCell cell, Orientation direction)
    {
        return direction switch
        {
            Orientation.HorizontalLeft => new GridCell(cell.Row, cell.Col - 1),
            Orientation.HorizontalRight => new GridCell(cell.Row, cell.Col + 1),
            Orientation.VerticalUp => new GridCell(cell.Row - 1, cell.Col),
            Orientation.VerticalDown => new GridCell(cell.Row + 1, cell.Col),
            _ => cell
        };
    }

    private DominoEndPosition? FindEndPosition(int row, int col)
    {
        return endDominoes.FirstOrDefault(endPos => endPos.GridCell.Row == row && endPos.GridCell.Col == col);
    }
}
