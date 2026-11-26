namespace Domain.Game;

public class DominoEndPosition(GridCell gridCell, Domino domino, int openPip, int branchSide)
{
    public GridCell GridCell { get; } = gridCell;
    public Domino Domino { get; } = domino;
    public int OpenPip { get; } = openPip;
    public int BranchSide { get; } = branchSide;
}
