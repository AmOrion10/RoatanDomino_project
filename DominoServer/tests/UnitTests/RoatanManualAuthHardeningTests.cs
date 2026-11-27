using Application;
using Application.Common;
using Application.Interfaces;
using Application.Interfaces.Managers;
using Application.Interfaces.Repositories;
using Application.Messages.Commands.User;

using CommonTests.Fixtures;

using Domain;
using Domain.Game;

using DominoCommon.com.domino.common.Scripts.Networking;
using DominoCommon.com.domino.common.Scripts.Networking.Dto;
using DominoCommon.com.domino.common.Scripts.Networking.Dto.User;
using DominoCommon.com.domino.common.Scripts.Networking.Frame;
using DominoCommon.com.domino.common.Scripts.Networking.Frame.MessageFrame;

using Infrastructure;
using Infrastructure.Database;
using Infrastructure.Services;
using Infrastructure.Services.FrameHandlers;
using Infrastructure.Services.Managers;
using Infrastructure.Services.Repositories;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace UnitTests;

public class RoatanManualAuthHardeningTests
{
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }

    private sealed class FailingUserRepository(Func<Exception> failureFactory) : IUserRepository
    {
        public Task<User> Create(User user, string password, DateOnly birthdate) => throw failureFactory();
        public Task<bool> ExistsByEmail(string email) => throw failureFactory();
        public Task<bool> ExistsByLogin(string login) => throw failureFactory();
        public Task<User?> Login(string login, string password) => throw failureFactory();
        public Task<User> GetById(long id) => throw failureFactory();
        public Task<UserStats> GetUserStats(long id) => throw failureFactory();
        public Task<User> UpdateProfile(User user) => throw failureFactory();
        public Task UpdatePassword(User user, string actualPassword, string newPassword) => throw failureFactory();
        public Task<User> GetByLogin(string login) => throw failureFactory();
        public Task UpdateScore(User user, int newScore) => throw failureFactory();
        public Task<User?> UpdateRankedStats(User user) => throw failureFactory();
        public Task<List<User>> GetLeaderboardUsers(int limit = 100) => throw failureFactory();
        public Task<List<HistoryGame>> GetAllHistoryGames(long id) => throw failureFactory();
        public Task<HistoryGame> GetHistoryGame(long id) => throw failureFactory();
        public Task<int> GetNumberOfGamePlayedByUser(long id) => throw failureFactory();
        public Task<int> GetNumberOfGameWonByUser(long id) => throw failureFactory();
        public Task<int> GetNumberOfGameLostByUser(long id) => throw failureFactory();
        public Task ChangePassword(long id, string newPassword) => throw failureFactory();
        public Task<User?> GetByEmail(string email) => throw failureFactory();
        public Task<List<User>> GetAllUsers() => Task.FromResult(new List<User>());
        public Task<User> FindOrCreateSocialUser(string provider, string providerUserId, string? email, string? displayName, string? avatarUrl = null, string? avatarBase64 = null) => throw failureFactory();
        public Task<User> UpdateAvatar(long userId, string? avatarBase64, string? avatarUrl) => throw failureFactory();
        public Task<bool> DeleteUser(long userId) => throw failureFactory();
    }

    private sealed class DuplicateOnCreateUserRepository(string dbErrorMessage) : IUserRepository
    {
        public Task<User> Create(User user, string password, DateOnly birthdate) =>
            throw new DbUpdateException("Database update failed", new InvalidOperationException(dbErrorMessage));
        public Task<bool> ExistsByEmail(string email) => Task.FromResult(false);
        public Task<bool> ExistsByLogin(string login) => Task.FromResult(false);
        public Task<User?> Login(string login, string password) => Task.FromResult<User?>(null);
        public Task<User> GetById(long id) => throw new NotImplementedException();
        public Task<UserStats> GetUserStats(long id) => throw new NotImplementedException();
        public Task<User> UpdateProfile(User user) => throw new NotImplementedException();
        public Task UpdatePassword(User user, string actualPassword, string newPassword) => throw new NotImplementedException();
        public Task<User> GetByLogin(string login) => throw new NotImplementedException();
        public Task UpdateScore(User user, int newScore) => throw new NotImplementedException();
        public Task<User?> UpdateRankedStats(User user) => throw new NotImplementedException();
        public Task<List<User>> GetLeaderboardUsers(int limit = 100) => throw new NotImplementedException();
        public Task<List<HistoryGame>> GetAllHistoryGames(long id) => throw new NotImplementedException();
        public Task<HistoryGame> GetHistoryGame(long id) => throw new NotImplementedException();
        public Task<int> GetNumberOfGamePlayedByUser(long id) => throw new NotImplementedException();
        public Task<int> GetNumberOfGameWonByUser(long id) => throw new NotImplementedException();
        public Task<int> GetNumberOfGameLostByUser(long id) => throw new NotImplementedException();
        public Task ChangePassword(long id, string newPassword) => throw new NotImplementedException();
        public Task<User?> GetByEmail(string email) => throw new NotImplementedException();
        public Task<List<User>> GetAllUsers() => Task.FromResult(new List<User>());
        public Task<User> FindOrCreateSocialUser(string provider, string providerUserId, string? email, string? displayName, string? avatarUrl = null, string? avatarBase64 = null) => throw new NotImplementedException();
        public Task<User> UpdateAvatar(long userId, string? avatarBase64, string? avatarUrl) => throw new NotImplementedException();
        public Task<bool> DeleteUser(long userId) => throw new NotImplementedException();
    }

    private static ServiceProvider BuildAuthTestProvider(
        string dbName,
        CapturingLogger<MessageFrameHandler> frameLogger,
        CapturingLogger<LoggingFrameHandlers> authLogger,
        IUserRepository? customUserRepository = null)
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

        // Replace DbContext with an isolated per-test InMemory database
        ServiceDescriptor? dbDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>));
        if (dbDescriptor is not null) services.Remove(dbDescriptor);
        services.AddDbContext<ApplicationDbContext>(opts => opts.UseInMemoryDatabase(dbName));

        services.AddSingleton<ILogger<MessageFrameHandler>>(frameLogger);
        services.AddSingleton<ILogger<LoggingFrameHandlers>>(authLogger);

        if (customUserRepository is not null)
        {
            ServiceDescriptor? repoDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IUserRepository));
            if (repoDescriptor is not null) services.Remove(repoDescriptor);
            services.AddSingleton(customUserRepository);
        }

        return services.BuildServiceProvider();
    }

    private static ResponseDto GetLastResponse(ClientMock client, FrameCommandType subCommandType)
    {
        MessageFrame frame = client.FramesSended
            .SelectMany(nf => nf.Frames)
            .Last(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == subCommandType);
        return frame.GetObjectFromMessage<ResponseDto>();
    }

    [Fact]
    public async Task ManualRegistrationAndLogin_ReturnExplicitSuccessAndValidationErrorResponses_WithoutLoggingPasswords()
    {
        CapturingLogger<MessageFrameHandler> frameLogger = new();
        CapturingLogger<LoggingFrameHandlers> authLogger = new();

        using ServiceProvider provider = BuildAuthTestProvider(
            nameof(ManualRegistrationAndLogin_ReturnExplicitSuccessAndValidationErrorResponses_WithoutLoggingPasswords),
            frameLogger,
            authLogger);

        using IServiceScope scope = provider.CreateScope();
        IMessageFrameHandler frameHandler = scope.ServiceProvider.GetRequiredService<IMessageFrameHandler>();
        scope.ServiceProvider.GetRequiredService<LoggingFrameHandlers>().RegisterHandlers(frameHandler);
        ITokenManager tokenManager = provider.GetRequiredService<ITokenManager>();
        IUserRepository userRepo = scope.ServiceProvider.GetRequiredService<IUserRepository>();

        ClientMock client = new() { Id = 101 };
        const string secretPassword = "Island!Secret99";

        // 1. Valid registration returns explicit Ok response and sets non-min DateSignup
        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "captain@roatan.com",
            Login = "RoatanCap",
            Password = secretPassword,
            Birthdate = "05/21/1995"
        }), client);

        ResponseDto regOk = GetLastResponse(client, FrameCommandType.Registration);
        Assert.True(regOk.OkResult);
        User? persisted = await userRepo.GetByEmail("captain@roatan.com");
        Assert.NotNull(persisted);
        Assert.NotEqual(DateTime.MinValue, persisted!.DateSignup);

        // 2. Duplicate email returns explicit failure response
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "CAPTAIN@roatan.com",
            Login = "AnotherCap",
            Password = secretPassword,
            Birthdate = "05/21/1995"
        }), client);

        ResponseDto dupEmailResp = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(dupEmailResp.OkResult);
        Assert.Equal(ErrorTypes.UserAlreadyExist, dupEmailResp.ErrorType);
        Assert.Equal("An account with this email address already exists. Please sign in instead.", dupEmailResp.ErrorMessage);

        // 3. Duplicate username returns explicit failure response
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "other@roatan.com",
            Login = "roatancap",
            Password = secretPassword,
            Birthdate = "05/21/1995"
        }), client);

        ResponseDto dupUserResp = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(dupUserResp.OkResult);
        Assert.Equal(ErrorTypes.UserAlreadyExist, dupUserResp.ErrorType);
        Assert.Equal("That username is already taken. Please choose another username.", dupUserResp.ErrorMessage);

        // 4. Invalid DOB format returns explicit failure response
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "newdob@roatan.com",
            Login = "NewDobUser",
            Password = secretPassword,
            Birthdate = "not-a-date"
        }), client);

        ResponseDto badDobResp = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(badDobResp.OkResult);
        Assert.Equal(ErrorTypes.InvalidDateFormat, badDobResp.ErrorType);
        Assert.Contains("date of birth", badDobResp.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // 5. Invalid password format returns explicit failure response
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "weakpw@roatan.com",
            Login = "WeakPwUser",
            Password = "weak",
            Birthdate = "05/21/1995"
        }), client);

        ResponseDto badPwResp = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(badPwResp.OkResult);
        Assert.Equal(ErrorTypes.InvalidPasswordFormat, badPwResp.ErrorType);

        // 6. Malformed JSON payload returns explicit failure response without throwing
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(new MessageFrame(FrameCommandType.Registration, "{bad-json"), client);
        ResponseDto malformedRegResp = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(malformedRegResp.OkResult);
        Assert.False(string.IsNullOrWhiteSpace(malformedRegResp.ErrorMessage));

        // 7. Manual login with wrong password returns explicit failure response
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ConnectionFrame(new LoggingDto
        {
            Login = "RoatanCap",
            Password = "WrongPassword!1"
        }), client);

        ResponseDto wrongPwResp = GetLastResponse(client, FrameCommandType.Connection);
        Assert.False(wrongPwResp.OkResult);
        Assert.Equal(ErrorTypes.WrongLoggingOrPassword, wrongPwResp.ErrorType);
        Assert.Equal("Incorrect password. Please try again.", wrongPwResp.ErrorMessage);

        // 8. Manual login with unknown account returns explicit failure response
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ConnectionFrame(new LoggingDto
        {
            Login = "nobody@roatan.com",
            Password = secretPassword
        }), client);

        ResponseDto unknownResp = GetLastResponse(client, FrameCommandType.Connection);
        Assert.False(unknownResp.OkResult);
        Assert.Equal(ErrorTypes.UserNotFound, unknownResp.ErrorType);
        Assert.Equal("No account found with that username or email.", unknownResp.ErrorMessage);

        // 9. Valid manual login by email succeeds even if a stale token was left on the unauthenticated client
        tokenManager.GenerateTokenForClient(client);
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ConnectionFrame(new LoggingDto
        {
            Login = "captain@roatan.com",
            Password = secretPassword
        }), client);

        MessageFrame loginFrame = client.FramesSended
            .SelectMany(nf => nf.Frames)
            .Last(f => f.CommandType == FrameCommandType.Response && f.SubCommandType == FrameCommandType.Connection);
        ResponseObjectDto<ConnectionResponseDto> loginOk = loginFrame.GetObjectFromMessage<ResponseObjectDto<ConnectionResponseDto>>();
        Assert.True(loginOk.OkResult);
        Assert.NotNull(loginOk.Object);
        Assert.Equal("RoatanCap", loginOk.Object.User.Login);
        Assert.False(string.IsNullOrWhiteSpace(loginOk.Object.Token));
        Assert.True(client.IsLoggedIn);

        // Ensure plaintext password was NEVER logged
        foreach (var entry in frameLogger.Entries)
        {
            Assert.DoesNotContain(secretPassword, entry.Message);
        }
        foreach (var entry in authLogger.Entries)
        {
            Assert.DoesNotContain(secretPassword, entry.Message);
        }
    }

    [Fact]
    public async Task ManualRegistrationAndLogin_DatabaseAndUnexpectedFailures_LogAndAlwaysSendFailureResponse()
    {
        CapturingLogger<MessageFrameHandler> frameLogger = new();
        CapturingLogger<LoggingFrameHandlers> authLogger = new();
        FailingUserRepository failingRepo = new(() => new DbUpdateException("Simulated MySQL write error"));

        using ServiceProvider provider = BuildAuthTestProvider(
            nameof(ManualRegistrationAndLogin_DatabaseAndUnexpectedFailures_LogAndAlwaysSendFailureResponse),
            frameLogger,
            authLogger,
            failingRepo);

        using IServiceScope scope = provider.CreateScope();
        IMessageFrameHandler frameHandler = scope.ServiceProvider.GetRequiredService<IMessageFrameHandler>();
        scope.ServiceProvider.GetRequiredService<LoggingFrameHandlers>().RegisterHandlers(frameHandler);

        ClientMock client = new() { Id = 202 };

        // 1. Registration DB failure -> logs error and sends failure response frame
        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "dbfail@roatan.com",
            Login = "DbFailUser",
            Password = "Valid!Pass1",
            Birthdate = "05/21/1995"
        }), client);

        ResponseDto regErr = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(regErr.OkResult);
        Assert.Equal(ErrorTypes.Unknown, regErr.ErrorType);
        Assert.False(string.IsNullOrWhiteSpace(regErr.ErrorMessage));
        Assert.Contains(authLogger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Manual registration"));

        // 2. Login DB failure -> logs error and sends failure response frame
        client.FramesSended.Clear();
        await frameHandler.HandleAsync(MessageFrameBuilder.ConnectionFrame(new LoggingDto
        {
            Login = "DbFailUser",
            Password = "Valid!Pass1"
        }), client);

        ResponseDto loginErr = GetLastResponse(client, FrameCommandType.Connection);
        Assert.False(loginErr.OkResult);
        Assert.Equal(ErrorTypes.Unknown, loginErr.ErrorType);
        Assert.False(string.IsNullOrWhiteSpace(loginErr.ErrorMessage));
        Assert.Contains(authLogger.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("Manual sign-in"));
    }

    [Fact]
    public async Task ManualRegistration_DatabaseUniqueConstraintRace_ReturnsFriendlyDuplicateResponse()
    {
        CapturingLogger<MessageFrameHandler> frameLogger = new();
        CapturingLogger<LoggingFrameHandlers> authLogger = new();
        DuplicateOnCreateUserRepository raceRepo = new("Duplicate entry 'race@roatan.com' for key 'Users.email'");

        using ServiceProvider provider = BuildAuthTestProvider(
            nameof(ManualRegistration_DatabaseUniqueConstraintRace_ReturnsFriendlyDuplicateResponse),
            frameLogger,
            authLogger,
            raceRepo);

        using IServiceScope scope = provider.CreateScope();
        IMessageFrameHandler frameHandler = scope.ServiceProvider.GetRequiredService<IMessageFrameHandler>();
        scope.ServiceProvider.GetRequiredService<LoggingFrameHandlers>().RegisterHandlers(frameHandler);

        ClientMock client = new() { Id = 303 };

        await frameHandler.HandleAsync(MessageFrameBuilder.RegistrationFrame(new RegistrationDto
        {
            Email = "race@roatan.com",
            Login = "RaceUser",
            Password = "Valid!Pass1",
            Birthdate = "05/21/1995"
        }), client);

        ResponseDto dupRaceResp = GetLastResponse(client, FrameCommandType.Registration);
        Assert.False(dupRaceResp.OkResult);
        Assert.Equal(ErrorTypes.UserAlreadyExist, dupRaceResp.ErrorType);
        Assert.Equal("An account with this email address already exists. Please sign in instead.", dupRaceResp.ErrorMessage);
    }

    [Fact]
    public async Task MessageFrameHandler_UnhandledNonApplicationException_LogsErrorAndSendsFailureResponse()
    {
        CapturingLogger<MessageFrameHandler> frameLogger = new();
        MessageFrameHandler handler = new(frameLogger);
        handler.RegisterHandler(
            FrameCommandType.Connection,
            (_, _) => throw new InvalidOperationException("Simulated unexpected service crash"),
            needToBeLoggedIn: false);

        ClientMock client = new() { Id = 404 };
        await handler.HandleAsync(new MessageFrame(FrameCommandType.Connection, "{}"), client);

        ResponseDto resp = GetLastResponse(client, FrameCommandType.Connection);
        Assert.False(resp.OkResult);
        Assert.Equal(ErrorTypes.Unknown, resp.ErrorType);
        Assert.False(string.IsNullOrWhiteSpace(resp.ErrorMessage));
        Assert.Contains(frameLogger.Entries, e => e.Level == LogLevel.Error);
    }
}
