using DominoCommon.com.domino.common.Scripts.Networking;

namespace Domain.Game;

public class GameMove(
    Domino domino,
    int row,
    int col,
    Orientation orientation,
    long playerId,
    int? innerPip = null,
    int? outerPip = null,
    int? branchSide = null,
    bool isSlam = false)
{
    public Domino Domino { get; } = domino;
    public int Row { get; } = row;
    public int Col { get; } = col;
    public Orientation Orientation { get; } = orientation;
    public long PlayerId { get; } = playerId;
    public int? InnerPip { get; set; } = innerPip;
    public int? OuterPip { get; set; } = outerPip;
    public int? BranchSide { get; set; } = branchSide;
    public bool IsSlam { get; set; } = isSlam;

    public override string ToString() // Temp: print in the console
    {
        return $"Place {Domino.Side1}-{Domino.Side2} (in:{InnerPip}/out:{OuterPip}) at ({Row}, {Col}) {Orientation}";
    }
}
