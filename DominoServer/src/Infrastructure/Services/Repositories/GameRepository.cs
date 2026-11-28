using Application.Interfaces.Repositories;

using Domain.Game;

using Infrastructure.Database;
using Infrastructure.Database.Entities;

using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services.Repositories;

public class GameRepository(ApplicationDbContext dbContext, IMoveRepository moveRepository, IUserRepository userRepository) : IGameRepository
{
    public async Task<long> Save(Game game)
    {
        bool hasRegisteredHuman = game.Players.Any(p => p.Id > 0 && !p.IsGuest && !Domain.User.IsGuestId(p.Id) && !p.IsPermanentlyBot);
        if (!hasRegisteredHuman)
        {
            // Pure guest/bot matches are strictly incognito — zero persistent match history written to DB
            return 0;
        }

        long? winnerId = game.Classement.Count > 0 &&
                         game.Classement[0].Id > 0 &&
                         !game.Classement[0].IsGuest &&
                         !Domain.User.IsGuestId(game.Classement[0].Id)
            ? game.Classement[0].Id
            : null;
        GameEntity entity = new()
        {
            StartTime = game.StartTime,
            EndTime = game.EndTime,
            GameMode = game.Mode,
            Bet = game.TotalBet,
            WinnerId = winnerId,
            GameDuration = 600,
            TurnDuration = 30
        };
        await dbContext.Games.AddAsync(entity);
        await dbContext.SaveChangesAsync();

        foreach (GamePlayer player in game.Players)
        {
            if (player.Id <= 0 || player.IsGuest || Domain.User.IsGuestId(player.Id)) continue; // Skip virtual bot and incognito guest seats
            UserEntity? userEntity = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == player.Id);
            if (userEntity is not null)
            {
                entity.Users.Add(userEntity);
            }
        }
        await dbContext.SaveChangesAsync();

        await moveRepository.Create(entity.Id, game.MoveHistory);

        return entity.Id;
    }
}
