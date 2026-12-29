using Accounting.Domain.Notifications;
using Accounting.Notifications;

namespace Accounting.Tests;

/// <summary>El empuje en vivo de la campana: solo al crear, y un fallo del hub no tumba la entrega.</summary>
public class NotificationPushTests
{
    private sealed class FakeNotifications(bool created) : IUserNotificationRepository
    {
        public Task<bool> AddIfNewAsync(UserNotification notification, CancellationToken ct) => Task.FromResult(created);
        public Task<IReadOnlyList<UserNotification>> ListAsync(long companyId, long userId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<UserNotification>>([]);
        public Task<int> UnreadCountAsync(long companyId, long userId, CancellationToken ct) => Task.FromResult(0);
        public Task<UserNotification?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult<UserNotification?>(null);
        public Task MarkAllReadAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct) => Task.CompletedTask;
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePush(bool fail = false) : INotificationPushNotifier
    {
        public List<UserNotification> Pushed { get; } = new();

        public Task NotifyCreatedAsync(UserNotification notification, CancellationToken ct)
        {
            if (fail)
                throw new InvalidOperationException("hub caído");
            Pushed.Add(notification);
            return Task.CompletedTask;
        }
    }

    private static UserNotification NewNotification() => UserNotification.Create(
        companyId: 1, userId: 10, NotificationKind.Reminder, "Pagar nómina", null, "/recordatorios",
        "reminder:1:1", DateTimeOffset.UtcNow);

    [Fact]
    public async Task SendAsync_WhenCreated_PushesToUser()
    {
        var push = new FakePush();
        var channel = new InAppNotificationChannel(new FakeNotifications(created: true), push);
        var notification = NewNotification();

        Assert.True(await channel.SendAsync(notification, CancellationToken.None));
        Assert.Same(notification, Assert.Single(push.Pushed));
    }

    [Fact]
    public async Task SendAsync_WhenDuplicate_DoesNotPush()
    {
        var push = new FakePush();
        var channel = new InAppNotificationChannel(new FakeNotifications(created: false), push);

        Assert.False(await channel.SendAsync(NewNotification(), CancellationToken.None));
        Assert.Empty(push.Pushed);
    }

    [Fact]
    public async Task SendAsync_WhenPushFails_StillDelivers()
    {
        var channel = new InAppNotificationChannel(new FakeNotifications(created: true), new FakePush(fail: true));

        Assert.True(await channel.SendAsync(NewNotification(), CancellationToken.None));
    }
}
