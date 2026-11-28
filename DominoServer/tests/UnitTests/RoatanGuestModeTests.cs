using System.Text.RegularExpressions;

using Application;
using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Interfaces.Repositories;
using Application.Messages.Commands.Game;

using CommonTests.Fixtures;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Enums;
using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Chat;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Game;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Lobby;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.Teams;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;

using Infrastructure;
using Infrastructure.Database;
using Infrastructure.Database.Entities;
using Infrastructure.Services;
using Infrastructure.Services.FrameHandlers;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace UnitTests;

public class RoatanGuestModeTests
{
    private static readonly Regex GuestUsernamePattern = new(@"^Guest_\d{4,6}$", RegexOptions.Compiled);

    private static ServiceProvider BuildGuestTestProvider(string dbName)
    {
        ServiceCollection services = [];
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true"
            })
            .Build();

        services.AddLogging();
        services.AddScoped<IMessageDispatcher, MessageDispatcher>();
        services.AddInfrastructure(config);
        services.AddApplication();

        ServiceDescriptor? dbDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
        if (dbDescriptor is not null) services.Remove(dbDescriptor);
        services.AddDbContext<ApplicationDbContext>(opts => opts.UseInMemoryDatabase(dbName));

        ServiceDescriptor? clientMgrDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IClientManager));
        if (clientMgrDescriptor is not null) services.Remove(clientMgrDescriptor);
        services.AddSingleton<IClientManager, ClientManagerMock>();

        return services.BuildServiceProvider();
    }

    private static void RegisterAllHandlers(IServiceProvider sp, IMessageFrameHandler handler)
    {
        sp.GetRequiredService<MessageFrameHandlers>().RegisterHandlers();
    }

    private static T GetLastResponse<T>(ClientMock client, FrameCommandType subCommandType) where T : ResponseDto
    {
        MessageFrame frame = client.FramesSended
            .SelectMany(nf => nf.Frames)
            .Last(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == subCommandType);
        return frame.GetObjectFromMessage<T>();
    }

    [Fact]
    public async Task GuestLogin_IssuesUniqueIncognitoSessions_WithoutCreatingDatabaseUsersOrLeaderboardEntries()
    {
        using ServiceProvider provider = BuildGuestTestProvider(nameof(GuestLogin_IssuesUniqueIncognitoSessions_WithoutCreatingDatabaseUsersOrLeaderboardEntries));
        using IServiceScope scope = provider.CreateScope();

        IMessageFrameHandler frameHandler = scope.ServiceProvider.GetRequiredService<IMessageFrameHandler>();
        RegisterAllHandlers(scope.ServiceProvider, frameHandler);
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();
        LeaderboardService leaderboardService = scope.ServiceProvider.GetRequiredService<LeaderboardService>();

        ClientMock guest1 = new() { Id = 7001 };
        ClientMock guest2 = new() { Id = 7002 };
        clientManager.HandleNewClient(guest1);
        clientManager.HandleNewClient(guest2);

        await frameHandler.HandleAsync(MessageFrameBuilder.GuestLoginFrame(), guest1);
        await frameHandler.HandleAsync(MessageFrameBuilder.GuestLoginFrame(), guest2);

        ResponseObjectDto<ConnectionResponseDto> resp1 = GetLastResponse<ResponseObjectDto<ConnectionResponseDto>>(guest1, FrameCommandType.GuestLogin);
        ResponseObjectDto<ConnectionResponseDto> resp2 = GetLastResponse<ResponseObjectDto<ConnectionResponseDto>>(guest2, FrameCommandType.GuestLogin);

        Assert.True(resp1.OkResult);
        Assert.True(resp2.OkResult);
        Assert.NotNull(resp1.Object?.User);
        Assert.NotNull(resp2.Object?.User);

        Assert.True(resp1.Object!.IsGuest);
        Assert.True(resp1.Object.User.IsGuest);
        Assert.Equal("Guest", resp1.Object.User.AuthProvider);
        Assert.Matches(GuestUsernamePattern, resp1.Object.User.Login);
        Assert.True(Guid.TryParse(resp1.Object.Token, out Guid tok1));
        Assert.NotEqual(Guid.Empty, tok1);
        Assert.Equal(tok1, tokenManager.GetTokenForClient(guest1));

        Assert.True(resp2.Object!.IsGuest);
        Assert.True(resp2.Object.User.IsGuest);
        Assert.Matches(GuestUsernamePattern, resp2.Object.User.Login);
        Assert.NotEqual(resp1.Object.User.Id, resp2.Object.User.Id);
        Assert.NotEqual(resp1.Object.User.Login, resp2.Object.User.Login);
        Assert.True(User.IsGuestId(resp1.Object.User.Id));
        Assert.True(User.IsGuestId(resp2.Object.User.Id));

        // Zero permanent database records created in Users table
        Assert.Equal(0, await db.Users.CountAsync());

        // Excluded from Player Leaderboard
        LeaderboardDto leaderboard = await leaderboardService.BuildLeaderboardAsync(resp1.Object.User.Id);
        Assert.Empty(leaderboard.Entries);
        Assert.Null(leaderboard.LocalPlayerEntry);

        // Even when explicitly passed to BuildFromUsers in-memory, guests are excluded
        LeaderboardDto inMemoryLb = LeaderboardService.BuildFromUsers([guest1.User!, guest2.User!], guest1.User!.Id);
        Assert.Empty(inMemoryLb.Entries);
        Assert.Null(inMemoryLb.LocalPlayerEntry);
    }

    [Fact]
    public async Task GuestPlayers_CanBrowseCreateJoinCasualTablesChatAndPlayFullOnlineMatch_WithZeroEloAndZeroHistory()
    {
        using ServiceProvider provider = BuildGuestTestProvider(nameof(GuestPlayers_CanBrowseCreateJoinCasualTablesChatAndPlayFullOnlineMatch_WithZeroEloAndZeroHistory));
        using IServiceScope scope = provider.CreateScope();

        IMessageFrameHandler frameHandler = scope.ServiceProvider.GetRequiredService<IMessageFrameHandler>();
        RegisterAllHandlers(scope.ServiceProvider, frameHandler);
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        IGameManager gameManager = provider.GetRequiredService<IGameManager>();
        IMessageDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IMessageDispatcher>();

        IClientManager clientManager = provider.GetRequiredService<IClientManager>();
        ClientMock guest1 = new() { Id = 7101 };
        ClientMock guest2 = new() { Id = 7102 };
        clientManager.HandleNewClient(guest1);
        clientManager.HandleNewClient(guest2);

        await frameHandler.HandleAsync(MessageFrameBuilder.GuestLoginFrame(), guest1);
        await frameHandler.HandleAsync(MessageFrameBuilder.GuestLoginFrame(), guest2);

        // 1. Create casual unranked 2P table
        await frameHandler.HandleAsync(MessageFrameBuilder.CreateLobbyFrame(new CreateLobbyDto
        {
            Name = "Casual Reef Table",
            Public = true,
            MaxNumberOfPlayer = 2,
            MatchFormat = MatchFormat.TWO_BEST,
            TableStyle = TableStyle.DRAW
        }), guest1);

        ResponseObjectDto<LobbyDto> createResp = GetLastResponse<ResponseObjectDto<LobbyDto>>(guest1, FrameCommandType.CreationLobby);
        Assert.True(createResp.OkResult);
        Assert.NotNull(createResp.Object);
        int lobbyId = createResp.Object!.Id;
        Assert.True(createResp.Object.Creator.IsGuest);

        // 2. Guest 2 views open tables and joins the casual table
        await frameHandler.HandleAsync(MessageFrameBuilder.GetAllLobbyFrame(), guest2);
        ResponseObjectDto<LobbiesInfoDto> lobbiesResp = GetLastResponse<ResponseObjectDto<LobbiesInfoDto>>(guest2, FrameCommandType.GetAllLobbies);
        Assert.True(lobbiesResp.OkResult);
        Assert.Contains(lobbiesResp.Object!.Lobbies, l => l.Id == lobbyId);

        await frameHandler.HandleAsync(MessageFrameBuilder.JoinLobbyFrame(new JoinLobbyDto { LobbyIdToJoin = lobbyId }), guest2);
        ResponseObjectDto<LobbyDto> joinResp = GetLastResponse<ResponseObjectDto<LobbyDto>>(guest2, FrameCommandType.JoinLobby);
        Assert.True(joinResp.OkResult);
        Assert.Equal(2, joinResp.Object!.Players.Count);

        // 3. Both guests can chat in the table room (also powers match room chat / Table Talk)
        IChatManager chatManager = provider.GetRequiredService<IChatManager>();
        int tableChatId = chatManager.GetChatsForClient(guest1).Last().Id;
        await frameHandler.HandleAsync(MessageFrameBuilder.SendMessageFrame(new SendChatMessageDto
        {
            ChatId = tableChatId,
            Message = "Good luck! Slam it!"
        }), guest1);

        MessageFrame? receivedChat = guest2.FramesSended
            .SelectMany(nf => nf.Frames)
            .LastOrDefault(f => f.CommandType == FrameCommandType.ReceiveChatMessage);
        Assert.NotNull(receivedChat);
        ReceiveChatMessageDto chatDto = receivedChat!.GetObjectFromMessage<ReceiveChatMessageDto>();
        Assert.Equal("Good luck! Slam it!", chatDto.Message);
        Assert.Equal(guest1.User!.Login, chatDto.Sender);

        // 4. Both guests ready up and start the match
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyLobbyFrame(), guest1);
        await frameHandler.HandleAsync(MessageFrameBuilder.ReadyLobbyFrame(), guest2);
        await frameHandler.HandleAsync(MessageFrameBuilder.StartTableMatchFrame(), guest1);

        ResponseDto startResp = GetLastResponse<ResponseDto>(guest1, FrameCommandType.StartTableMatch);
        Assert.True(startResp.OkResult);

        Game? liveGame = gameManager.GetForClient(guest1);
        Assert.NotNull(liveGame);
        Assert.Equal(2, liveGame!.Players.Count);
        Assert.All(liveGame.Players, p => Assert.True(p.IsGuest));

        // 5. Complete the match and verify ZERO Elo updates & ZERO persistent match history
        liveGame.Classement.Add(liveGame.Players[0]);
        liveGame.Classement.Add(liveGame.Players[1]);

        Game endedGame = await dispatcher.Dispatch(new GameEndingCommand(liveGame.Id));
        Assert.NotNull(endedGame.LastMatchEloBreakdown);
        Assert.False(endedGame.LastMatchEloBreakdown!.IsRankedMatch);
        Assert.All(endedGame.LastMatchEloBreakdown.Players, p =>
        {
            Assert.False(p.IsRankedApplied);
            Assert.Equal(0, p.Delta);
            Assert.Equal(RoatanRankTierHelper.DefaultElo, p.NewElo);
        });
        Assert.All(endedGame.Players, p =>
        {
            Assert.Equal(RoatanRankTierHelper.DefaultElo, p.Elo);
            Assert.Equal(0, p.Wins);
            Assert.Equal(0, p.Losses);
        });

        await dispatcher.Dispatch(new SaveGameCommand(liveGame.Id));

        // Zero Games or Users saved to database
        Assert.Equal(0, await db.Games.CountAsync());
        Assert.Equal(0, await db.Users.CountAsync());
    }

    [Fact]
    public async Task GuestPlayers_AreBlockedFromRankedQueueTeamsAndAccountMutations_WithClearErrorMessages()
    {
        using ServiceProvider provider = BuildGuestTestProvider(nameof(GuestPlayers_AreBlockedFromRankedQueueTeamsAndAccountMutations_WithClearErrorMessages));
        using IServiceScope scope = provider.CreateScope();

        IMessageFrameHandler frameHandler = scope.ServiceProvider.GetRequiredService<IMessageFrameHandler>();
        RegisterAllHandlers(scope.ServiceProvider, frameHandler);
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // Seed a registered user + team so we can test JoinOrRequestTeam blocking too
        UserEntity captain = new()
        {
            Email = "cap@roatan.com",
            Login = "CaptainReal",
            Password = "hashed-password",
            DateSignup = DateTime.UtcNow,
            Birthdate = new DateOnly(1992, 5, 1),
            Elo = 1200
        };
        await db.Users.AddAsync(captain);
        await db.SaveChangesAsync();

        TeamEntity existingTeam = new()
        {
            Name = "Roatan Legends",
            Tag = "ROA",
            TeamElo = 1100,
            JoinPolicy = TeamJoinPolicy.Open,
            MinElo = 1000,
            MaxMembers = 20,
            CreatedAtUtc = DateTime.UtcNow
        };
        await db.Teams.AddAsync(existingTeam);
        await db.SaveChangesAsync();

        ClientMock guest = new() { Id = 7201 };
        await frameHandler.HandleAsync(MessageFrameBuilder.GuestLoginFrame(), guest);
        Assert.True(guest.IsLoggedIn);

        // 1. Blocked from Quick Ranked Match
        await frameHandler.HandleAsync(MessageFrameBuilder.JoinRankedFrame(), guest);
        ResponseDto rankedResp = GetLastResponse<ResponseDto>(guest, FrameCommandType.JoinRanked);
        Assert.False(rankedResp.OkResult);
        Assert.Equal(ErrorTypes.GuestActionNotAllowed, rankedResp.ErrorType);
        Assert.Contains("Create an account", rankedResp.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // 2. Blocked from Creating a Team / Crew
        await frameHandler.HandleAsync(MessageFrameBuilder.CreateTeamFrame(new CreateTeamDto
        {
            Name = "Guest Crew",
            Tag = "GST",
            JoinPolicy = TeamJoinPolicy.Open,
            MinElo = 1000,
            ActivityRequirement = TeamActivityRequirement.Any
        }), guest);
        ResponseObjectDto<MyTeamDetailsDto> createTeamResp = GetLastResponse<ResponseObjectDto<MyTeamDetailsDto>>(guest, FrameCommandType.CreateTeam);
        Assert.False(createTeamResp.OkResult);
        Assert.Equal(ErrorTypes.GuestActionNotAllowed, createTeamResp.ErrorType);
        Assert.Contains("Teams", createTeamResp.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await db.Teams.CountAsync()); // Still only the pre-seeded team

        // 3. Blocked from Joining an Existing Team
        await frameHandler.HandleAsync(MessageFrameBuilder.JoinOrRequestTeamFrame(new JoinOrRequestTeamDto
        {
            TeamId = existingTeam.Id
        }), guest);
        ResponseObjectDto<MyTeamDetailsDto> joinTeamResp = GetLastResponse<ResponseObjectDto<MyTeamDetailsDto>>(guest, FrameCommandType.JoinOrRequestTeam);
        Assert.False(joinTeamResp.OkResult);
        Assert.Equal(ErrorTypes.GuestActionNotAllowed, joinTeamResp.ErrorType);
        Assert.Equal(0, await db.TeamMembers.CountAsync(m => m.UserId == guest.User!.Id));

        // 4. Browsing Teams marks existing teams ineligible for guest
        await frameHandler.HandleAsync(MessageFrameBuilder.GetTeamsFrame(new GetTeamsRequestDto()), guest);
        ResponseObjectDto<TeamsListDto> listTeamsResp = GetLastResponse<ResponseObjectDto<TeamsListDto>>(guest, FrameCommandType.GetTeams);
        Assert.True(listTeamsResp.OkResult);
        Assert.Single(listTeamsResp.Object!.Teams);
        Assert.False(listTeamsResp.Object.Teams[0].MeetsRequirements);

        // 5. Blocked from Profile Avatar / Profile Updates & DeleteAccount
        await frameHandler.HandleAsync(MessageFrameBuilder.UpdateProfileAvatarFrame(new UpdateProfileAvatarDto
        {
            AvatarBase64 = "abc"
        }), guest);
        ResponseDto avatarResp = GetLastResponse<ResponseDto>(guest, FrameCommandType.UpdateProfileAvatar);
        Assert.False(avatarResp.OkResult);
        Assert.Equal(ErrorTypes.GuestActionNotAllowed, avatarResp.ErrorType);

        // 6. Read-only Guest Profile & History return safe zeroed/empty responses without DB crashes
        await frameHandler.HandleAsync(MessageFrameBuilder.GetInfoProfileFrame(), guest);
        ResponseObjectDto<InfoProfileDto> profileResp = GetLastResponse<ResponseObjectDto<InfoProfileDto>>(guest, FrameCommandType.GetInfoProfile);
        Assert.True(profileResp.OkResult);
        Assert.True(profileResp.Object!.User.IsGuest);
        Assert.Equal(0, profileResp.Object.Statistic.NumberOfGamePlayed);

        await frameHandler.HandleAsync(MessageFrameBuilder.GetAllHistoryGames(), guest);
        ResponseObjectDto<AllHistoryGamesDto> historyResp = GetLastResponse<ResponseObjectDto<AllHistoryGamesDto>>(guest, FrameCommandType.GetAllHistoryGames);
        Assert.True(historyResp.OkResult);
        Assert.Empty(historyResp.Object!.HistoryGames);
    }

    [Fact]
    public void EloCalculator_MixedRegisteredAndGuestMatch_NeverUpdatesGuestElo()
    {
        User registered1 = new("r1@roatan.com", "RegOne") { Id = 10, Elo = 1100 };
        User registered2 = new("r2@roatan.com", "RegTwo") { Id = 11, Elo = 1100 };
        User guest = new(string.Empty, "Guest_4829") { Id = User.GuestIdFloor + 5, IsGuest = true, Elo = 1000 };

        // 1v1 Registered vs Guest -> fewer than 2 registered humans -> Unranked, zero Elo change for both
        MatchEloBreakdownDto oneVsOne = RoatanEloCalculator.CalculateMatchRatings(new EloMatchContext
        {
            GameId = 1,
            IsOnlineMatch = true,
            IsTeam2v2 = false,
            Players =
            [
                new EloPlayerMatchInput { PlayerId = registered1.Id, Username = registered1.Login, CurrentElo = registered1.Elo, IsHuman = true, IsGuest = false, IsWinner = true },
                new EloPlayerMatchInput { PlayerId = guest.Id, Username = guest.Login, CurrentElo = guest.Elo, IsHuman = true, IsGuest = true, IsWinner = false }
            ]
        });
        Assert.False(oneVsOne.IsRankedMatch);
        Assert.All(oneVsOne.Players, p =>
        {
            Assert.False(p.IsRankedApplied);
            Assert.Equal(0, p.Delta);
        });

        // 2 Registered + 1 Guest -> Guest still receives zero Elo change even if registered players are ranked
        MatchEloBreakdownDto mixed3P = RoatanEloCalculator.CalculateMatchRatings(new EloMatchContext
        {
            GameId = 2,
            IsOnlineMatch = true,
            IsTeam2v2 = false,
            Players =
            [
                new EloPlayerMatchInput { PlayerId = registered1.Id, Username = registered1.Login, CurrentElo = registered1.Elo, IsHuman = true, IsGuest = false, IsWinner = false },
                new EloPlayerMatchInput { PlayerId = registered2.Id, Username = registered2.Login, CurrentElo = registered2.Elo, IsHuman = true, IsGuest = false, IsWinner = false },
                new EloPlayerMatchInput { PlayerId = guest.Id, Username = guest.Login, CurrentElo = guest.Elo, IsHuman = true, IsGuest = true, IsWinner = true }
            ]
        });
        PlayerEloBreakdownDto guestEntry = mixed3P.Players.First(p => p.PlayerId == guest.Id);
        Assert.False(guestEntry.IsRankedApplied);
        Assert.Equal(0, guestEntry.Delta);
        Assert.Equal(1000, guestEntry.NewElo);

        // ApplyMatchUpdateToUser is strictly a no-op for guests even if called directly
        RoatanEloCalculator.ApplyMatchUpdateToUser(guest, new PlayerEloBreakdownDto
        {
            PlayerId = guest.Id,
            NewElo = 1500,
            Delta = 500,
            ResultLabel = "Win",
            IsRankedApplied = true
        });
        Assert.Equal(1000, guest.Elo);
        Assert.Equal(0, guest.Wins);
    }
}
