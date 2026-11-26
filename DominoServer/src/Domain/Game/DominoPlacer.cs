using DominoCommon.com.domino.common.Scripts.Networking;

namespace Domain.Game;

public class DominoPlacer(GameGridDto gridDto)
{
    public MoveRecorder MoveHistory = new();
    private readonly MoveValidator validator = new(gridDto);
    private List<DominoEndPosition> endDominoes = [];
    private int openEndA = -1;
    private int openEndB = -1;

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

        switch (move.Orientation)
        {
            case Orientation.HorizontalLeft:
                // Inner cell (row, col) exposes Side2 to the right branch; outer cell (row, col - 1) exposes Side1 to the left branch.
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side2;
                gridDto.Grid[move.Row][move.Col - 1] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side2;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                endDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col + 1), move.Domino, move.Domino.Side2, branchSide: 1));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 0;
                break;
            case Orientation.PerpendicularVerticalFromLeft:
                gridDto.Grid[move.Row - 1][move.Col] = move.Domino.Side1;
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side1;
                gridDto.Grid[move.Row + 1][move.Col] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side1;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                endDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col - 1), move.Domino, move.Domino.Side1, branchSide: 0));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 1;
                break;
            default:
                gridDto.Grid[move.Row][move.Col] = move.Domino.Side2;
                gridDto.Grid[move.Row][move.Col - 1] = move.Domino.Side1;
                move.InnerPip = move.Domino.Side2;
                move.OuterPip = move.Domino.Side1;
                move.BranchSide = 0;
                endDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col + 1), move.Domino, move.Domino.Side2, branchSide: 1));
                newEndOuterPip = move.Domino.Side1;
                newEndBranchSide = 0;
                break;
        }
        openEndA = move.Domino.Side1;
        openEndB = move.Domino.Side2;
        MoveHistory.AddToHistory(move);
        UpdatePlacementPositions(move, newEndOuterPip, newEndBranchSide);
    }

    private bool CanPlaceDomino(GameMove move)
    {
        DominoEndPosition? endPos = FindEndPosition(move.Row, move.Col);
        if (endPos is null) return false;

        // Strict domino chain validation: the played tile MUST contain the targeted open end's pip value.
        if (move.Domino.Side1 != endPos.OpenPip && move.Domino.Side2 != endPos.OpenPip)
        {
            return false;
        }

        if (move.Row < 0 || move.Col < 0 || move.Row > gridDto.Row - 1 || move.Col > gridDto.Col - 1) return false;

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

            if (domino.IsDouble())
            {
                Orientation[] perpendicularOrientations = [Orientation.PerpendicularHorizontalFromBottom, Orientation.PerpendicularHorizontalFromTop, Orientation.PerpendicularVerticalFromLeft, Orientation.PerpendicularVerticalFromRight];
                foreach (Orientation orientation in perpendicularOrientations)
                {
                    GameMove candidate = new(domino, endPos.GridCell.Row, endPos.GridCell.Col, orientation, playerId, innerPip, outerPip, endPos.BranchSide);
                    if (CanPlaceDomino(candidate))
                    {
                        possibleMoves.Add(candidate);
                    }
                }
                continue;
            }

            Orientation[] normalOrientations = [Orientation.HorizontalLeft, Orientation.HorizontalRight, Orientation.VerticalDown, Orientation.VerticalUp];
            foreach (Orientation orientation in normalOrientations)
            {
                GameMove candidate = new(domino, endPos.GridCell.Row, endPos.GridCell.Col, orientation, playerId, innerPip, outerPip, endPos.BranchSide);
                if (CanPlaceDomino(candidate))
                {
                    possibleMoves.Add(candidate);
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
        DominoEndPosition endPos = FindEndPosition(move.Row, move.Col)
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
        UpdatePlacementPositions(move, outerPip, branchSide);
    }

    private void UpdatePlacementPositions(GameMove move, int outerPip, int branchSide)
    {
        List<DominoEndPosition> newEndDominoes = endDominoes.Where(endPosition =>
            gridDto.Grid[endPosition.GridCell.Row][endPosition.GridCell.Col] == GameGridDto.EmptySpotValue).ToList();

        switch (move.Orientation)
        {
            case Orientation.HorizontalLeft:
                if (move.Col - 2 > 0)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col - 2), move.Domino, outerPip, branchSide));
                break;
            case Orientation.HorizontalRight:
                if (move.Col + 2 < gridDto.Col - 1)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col + 2), move.Domino, outerPip, branchSide));
                break;
            case Orientation.VerticalUp:
                if (move.Row - 2 > 0)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row - 2, move.Col), move.Domino, outerPip, branchSide));
                break;
            case Orientation.VerticalDown:
                if (move.Row + 2 < gridDto.Row - 1)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row + 2, move.Col), move.Domino, outerPip, branchSide));
                break;
            case Orientation.PerpendicularHorizontalFromBottom:
                if (move.Row - 1 > 0)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row - 1, move.Col), move.Domino, outerPip, branchSide));
                break;
            case Orientation.PerpendicularHorizontalFromTop:
                if (move.Row + 1 < gridDto.Row - 1)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row + 1, move.Col), move.Domino, outerPip, branchSide));
                break;
            case Orientation.PerpendicularVerticalFromLeft:
                if (move.Col + 1 < gridDto.Col - 1)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col + 1), move.Domino, outerPip, branchSide));
                break;
            case Orientation.PerpendicularVerticalFromRight:
                if (move.Col - 1 > 0)
                    newEndDominoes.Add(new DominoEndPosition(new GridCell(move.Row, move.Col - 1), move.Domino, outerPip, branchSide));
                break;
        }

        endDominoes.Clear();
        endDominoes = newEndDominoes;
    }

    private DominoEndPosition? FindEndPosition(int row, int col)
    {
        return endDominoes.FirstOrDefault(endPos => endPos.GridCell.Row == row && endPos.GridCell.Col == col);
    }
}
