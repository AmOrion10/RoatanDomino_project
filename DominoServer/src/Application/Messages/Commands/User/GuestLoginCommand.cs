using System.Security.Cryptography;

using Application.Common;
using Application.Exceptions.Chat;
using Application.Exceptions.Connection;
using Application.Interfaces;
using Application.Interfaces.Managers;

using Domain;

using DominoCommon.com.domino.common.Scripts.Enums;

namespace Application.Messages.Commands.User;

public class GuestLoginCommand : ICommand<Tuple<Domain.User, Guid>>
{
    public required IClient Client { get; set; }
}

public class GuestLoginCommandHandler(
    IClientManager clientManager,
    ITokenManager tokenManager,
    IChatManager chatManager) : ICommandHandler<GuestLoginCommand, Tuple<Domain.User, Guid>>
{
    private static long nextGuestUserId = Domain.User.GuestIdFloor;

    public Task<Tuple<Domain.User, Guid>> Handle(GuestLoginCommand request, CancellationToken cancellationToken)
    {
        if (request.Client.IsLoggedIn)
        {
            throw new ClientAlreadyLoggedInException("Client is already logged in.");
        }

        string guestLogin = GenerateUniqueGuestLogin();
        long guestId = Interlocked.Increment(ref nextGuestUserId);

        Domain.User guestUser = new(string.Empty, guestLogin)
        {
            Id = guestId,
            IsGuest = true,
            AuthProvider = "Guest",
            Score = 0,
            Elo = RoatanRankTierHelper.DefaultElo,
            DateSignup = DateTime.UtcNow,
            Statistics = new UserStats(0, 0, 0)
        };

        // Clear any stale token left over on this unauthenticated socket before issuing a fresh session token.
        tokenManager.RemoveTokenForClientIfPresent(request.Client);
        Guid sessionToken = tokenManager.GenerateTokenForClient(request.Client);
        request.Client.User = guestUser;
        request.Client.IsLoggedIn = true;

        try
        {
            chatManager.ClientJoinChat(request.Client, chatManager.GlobalChatId);
        }
        catch (ClientAlreadyInChatException)
        {
            // Already in global chat; safe to continue.
        }
        catch
        {
            request.Client.IsLoggedIn = false;
            request.Client.User = null;
            tokenManager.RemoveTokenForClientIfPresent(request.Client);
            throw;
        }

        return Task.FromResult(new Tuple<Domain.User, Guid>(guestUser, sessionToken));
    }

    private string GenerateUniqueGuestLogin()
    {
        HashSet<string> activeLogins = clientManager.GetAllLoggedInClients()
            .Where(c => c.User is not null && !string.IsNullOrWhiteSpace(c.User.Login))
            .Select(c => c.User!.Login)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (int attempt = 0; attempt < 64; attempt++)
        {
            int suffix = RandomNumberGenerator.GetInt32(1000, 10000);
            string candidate = $"Guest_{suffix}";
            if (!activeLogins.Contains(candidate))
            {
                return candidate;
            }
        }

        int fallbackSuffix = RandomNumberGenerator.GetInt32(100000, 1000000);
        return $"Guest_{fallbackSuffix}";
    }
}
