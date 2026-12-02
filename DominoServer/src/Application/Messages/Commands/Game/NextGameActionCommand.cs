using Application.Common;
using Application.Interfaces.Managers;

namespace Application.Messages.Commands.Game;

using Application.Exceptions;
using Application.Exceptions.Game;

using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;

public class NextGameActionCommand : ICommand<GameAction>
{
    public int GameId { get; set; }
    public required PlayActionType ActionType { get; set; }
    public MoveDto? Move { get; set; }
    public bool IsSlam { get; set; }
}

public class NextGameActionCommandHandler(IGameManager gameManager) : ICommandHandler<NextGameActionCommand, GameAction>
{
    public Task<GameAction> Handle(NextGameActionCommand request, CancellationToken cancellationToken)
    {
        Game game = gameManager.GetById(request.GameId) ?? throw new GameNotFoundException($"Game with id {request.GameId} not found");
        if (!game.IsLegacyDrawAdvance && game.IsAwaitingNextRound)
        {
            throw new WrongPositionForDominoException("Current hand has ended; waiting for next round.");
        }
        if (!game.IsLegacyDrawAdvance && game.Phase == MatchPhase.CHOOSE_POSER)
        {
            throw new WrongPositionForDominoException("Waiting for Call Your Padna poser choice.");
        }
        GameAction gameAction = new(GameActionType.Default);

        if (request.ActionType == PlayActionType.PlaceDomino)
        {
            if (request.Move is null || request.Move.Domino is null)
            {
                throw new WrongPositionForDominoException("Missing domino placement payload.");
            }

            if (!game.IsLegacyDrawAdvance &&
                game.Phase == MatchPhase.AWAITING_POSE &&
                game.MoveHistory.MoveHistory.Count == 0)
            {
                bool isSlam = request.IsSlam || request.Move.IsSlam;
                bool placedOpening = game.PlaceOpeningDomino(
                    game.PlayerPlaying.Id,
                    new Domino(request.Move.Domino.Side1, request.Move.Domino.Side2),
                    isSlam: isSlam);
                if (!placedOpening) throw new WrongPositionForDominoException("Wrong position for this domino");
                gameAction.PlacedDomino = game.LastGameMove;
                game.NextTurn();
                gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                    ? GameActionType.NextPlayerCanPlay
                    : GameActionType.NextPlayerBlocked;
            }
            else if (game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0)
            {
                bool isSlam = request.IsSlam || request.Move.IsSlam;
                GameMove move = new(
                    new Domino(request.Move.Domino.Side1, request.Move.Domino.Side2),
                    request.Move.Row,
                    request.Move.Col,
                    request.Move.Orientation,
                    request.Move.PlayerId,
                    isSlam: isSlam);
                bool validMovement = game.PlaceDomino(move);
                if (!validMovement) throw new WrongPositionForDominoException("Wrong position for this domino");
                gameAction.PlacedDomino = move;
                game.NextTurn();
                gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                    ? GameActionType.NextPlayerCanPlay
                    : GameActionType.NextPlayerBlocked;
            }
            else if (!game.IsLegacyDrawAdvance)
            {
                throw new WrongPositionForDominoException("No legal placement available for current player.");
            }
        }
        else if (request.ActionType == PlayActionType.Draw)
        {
            if (game.IsLegacyDrawAdvance)
            {
                if (!game.Stack.IsEmpty())
                {
                    Domino? domino = game.Draw(game.PlayerPlaying.Id);
                    gameAction.DrawDomino = domino;
                }
                game.NextTurn();
                gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                    ? GameActionType.NextPlayerCanPlay
                    : GameActionType.NextPlayerBlocked;
            }
            else if (game.TableStyle == TableStyle.BLOCK)
            {
                // BLOCK mode forbids drawing; immediately pass when blocked
                game.PassTurn(game.PlayerPlaying.Id);
                gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                    ? GameActionType.NextPlayerCanPlay
                    : GameActionType.NextPlayerBlocked;
            }
            else
            {
                // DRAW mode: draw 1 tile at a time until playable or boneyard empty; pass only once boneyard is empty
                if (game.CanDraw(game.PlayerPlaying.Id))
                {
                    gameAction.DrawDomino = game.Draw(game.PlayerPlaying.Id);
                    if (game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0)
                    {
                        gameAction.Type = GameActionType.NextPlayerCanPlay;
                    }
                    else if (!game.Stack.IsEmpty())
                    {
                        gameAction.Type = GameActionType.NextPlayerBlocked;
                    }
                    else
                    {
                        game.PassTurn(game.PlayerPlaying.Id);
                        gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                            ? GameActionType.NextPlayerCanPlay
                            : GameActionType.NextPlayerBlocked;
                    }
                }
                else
                {
                    game.PassTurn(game.PlayerPlaying.Id);
                    gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                        ? GameActionType.NextPlayerCanPlay
                        : GameActionType.NextPlayerBlocked;
                }
            }
        }
        else if (request.ActionType == PlayActionType.Pass)
        {
            game.PassTurn(game.PlayerPlaying.Id);
            gameAction.Type = game.GetPlayerPossibleMoves(game.PlayerPlaying).Count > 0
                ? GameActionType.NextPlayerCanPlay
                : GameActionType.NextPlayerBlocked;
        }

        if (game.CheckEndGame())
        {
            gameAction.Type = GameActionType.EndGame;
        }
        return Task.FromResult(gameAction);
    }
}
