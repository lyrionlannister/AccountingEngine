using Users.Domain;
using Users.Services;

namespace Users.Tests;

public class FindUserEmailServiceTests
{
    private sealed class FakeUserRepository : IUserRepository
    {
        private readonly User? _user;

        public FakeUserRepository(User? user) => _user = user;

        public Task<User?> FindByIdAsync(long id, CancellationToken cancellationToken) => Task.FromResult(_user);

        public Task<User?> FindByPublicIdAsync(Guid publicId, CancellationToken cancellationToken) => Task.FromResult(_user);

        public Task<IReadOnlyList<User>> FindManyByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<User>>(_user is null ? [] : [_user]);

        public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult(_user);

        public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult(_user is not null);

        public Task AddAsync(User user, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task UpdateAsync(User user, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task AddSecurityTokenAsync(UserSecurityToken token, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<UserSecurityToken?> FindSecurityTokenByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
            Task.FromResult<UserSecurityToken?>(null);

        public Task InvalidateSecurityTokensAsync(long userId, string purpose, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SaveSecurityTokenAsync(UserSecurityToken token, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task ReplaceRecoveryCodesAsync(long userId, IReadOnlyList<UserRecoveryCode> codes, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<UserRecoveryCode?> FindUnusedRecoveryCodeAsync(long userId, string codeHash, CancellationToken cancellationToken) =>
            Task.FromResult<UserRecoveryCode?>(null);

        public Task SaveRecoveryCodeAsync(UserRecoveryCode code, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    [Fact]
    public async Task FindActiveEmailAsync_WithActiveUser_ReturnsEmail()
    {
        var user = User.Create("someone@example.com", PasswordHasher.Hash("correct-password"));
        var sut = new FindUserEmailService(new FakeUserRepository(user));

        var result = await sut.FindActiveEmailAsync(user.Id, CancellationToken.None);

        Assert.Equal("someone@example.com", result);
    }

    [Fact]
    public async Task FindActiveEmailAsync_WithInactiveUser_ReturnsNull()
    {
        var user = User.Create("someone@example.com", PasswordHasher.Hash("correct-password"));
        user.Deactivate();
        var sut = new FindUserEmailService(new FakeUserRepository(user));

        Assert.Null(await sut.FindActiveEmailAsync(user.Id, CancellationToken.None));
    }

    [Fact]
    public async Task FindActiveEmailAsync_WithUnknownUser_ReturnsNull()
    {
        var sut = new FindUserEmailService(new FakeUserRepository(null));

        Assert.Null(await sut.FindActiveEmailAsync(42, CancellationToken.None));
    }

    [Fact]
    public async Task FindActiveAccountAsync_ReportsWhetherMfaIsEnabled()
    {
        var user = User.Create("someone@example.com", PasswordHasher.Hash("correct-password"));
        var sut = new FindUserEmailService(new FakeUserRepository(user));

        Assert.False((await sut.FindActiveAccountAsync(user.Id, CancellationToken.None))!.MfaEnabled);
    }
}
