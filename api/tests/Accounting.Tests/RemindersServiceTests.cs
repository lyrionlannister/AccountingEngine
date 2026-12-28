using Accounting.Domain.Notifications;
using Accounting.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Tests;

public class RemindersServiceTests
{
    private sealed class FakeReminders : IReminderRepository, IDueReminderClaimer
    {
        public List<Reminder> Items { get; } = new();
        public Task AddAsync(Reminder reminder, CancellationToken ct) { Items.Add(reminder); return Task.CompletedTask; }
        public Task<Reminder?> FindVisibleAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(r => r.CompanyId == companyId && r.PublicId == publicId && r.VisibleTo(userId)));
        public Task<IReadOnlyList<Reminder>> ListVisibleAsync(long companyId, long userId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Reminder>>(Items.Where(r => r.CompanyId == companyId && r.VisibleTo(userId)).ToList());
        public Task<bool> OccurrenceExistsAsync(long companyId, Guid seriesId, DateTimeOffset dueAtUtc, CancellationToken ct) =>
            Task.FromResult(Items.Any(r => r.CompanyId == companyId && r.SeriesId == seriesId && r.DueAtUtc == dueAtUtc));
        public Task<IReadOnlyList<Reminder>> ClaimDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Reminder>>(Items
                .Where(r => r.Status is ReminderStatus.Scheduled or ReminderStatus.Snoozed && r.DueAtUtc <= now)
                .Take(batchSize).ToList());
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeNotifications : IUserNotificationRepository
    {
        public List<UserNotification> Items { get; } = new();
        public Task<bool> AddIfNewAsync(UserNotification n, CancellationToken ct)
        {
            if (Items.Any(x => x.CompanyId == n.CompanyId && x.UserId == n.UserId && x.DedupeKey == n.DedupeKey))
                return Task.FromResult(false);
            Items.Add(n); return Task.FromResult(true);
        }
        public Task<IReadOnlyList<UserNotification>> ListAsync(long companyId, long userId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<UserNotification>>(Items.Where(n => n.CompanyId == companyId && n.UserId == userId).Take(take).ToList());
        public Task<int> UnreadCountAsync(long companyId, long userId, CancellationToken ct) =>
            Task.FromResult(Items.Count(n => n.CompanyId == companyId && n.UserId == userId && !n.IsRead));
        public Task<UserNotification?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(n => n.CompanyId == companyId && n.UserId == userId && n.PublicId == publicId));
        public Task MarkAllReadAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct)
        {
            foreach (var n in Items.Where(n => n.CompanyId == companyId && n.UserId == userId)) n.MarkRead(now);
            return Task.CompletedTask;
        }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePreferences : INotificationPreferenceRepository
    {
        public List<NotificationPreference> Items { get; } = new();
        public Task<NotificationPreference?> FindAsync(long companyId, long userId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(p => p.CompanyId == companyId && p.UserId == userId));
        public Task AddAsync(NotificationPreference preference, CancellationToken ct) { Items.Add(preference); return Task.CompletedTask; }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeMembers : ICompanyMemberDirectory
    {
        public static readonly Guid AssigneePublicId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public Task<bool> IsActiveMemberAsync(long companyId, long userId, CancellationToken ct) =>
            Task.FromResult(companyId == 1 && userId is 10 or 20 or 30);
        public Task<IReadOnlyList<long>> ListUserIdsByRoleAsync(long companyId, string role, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<long>>(role == "Admin" ? new long[] { 10 } : Array.Empty<long>());
        public Task<long?> ResolveActiveMemberIdAsync(long companyId, Guid userPublicId, CancellationToken ct) =>
            Task.FromResult<long?>(companyId == 1 && userPublicId == AssigneePublicId ? 20 : null);
    }

    private sealed class World
    {
        public FakeReminders Reminders { get; } = new();
        public FakeNotifications Notifications { get; } = new();
        public FakePreferences Preferences { get; } = new();
        public FakeMembers Members { get; } = new();
        public INotificationChannel[] Channels => [new InAppNotificationChannel(Notifications)];

        public RemindersService Service(long companyId = 1, long userId = 10, string role = "Admin") => new(
            Reminders, Channels, new FakeCurrentCompanyContext(companyId, role, "CO", userId),
            Options.Create(new NotificationOptions()), Members);

        public ReminderDispatchService Dispatch() => new(
            Reminders, Reminders, Channels, Preferences,
            Options.Create(new NotificationOptions()), NullLogger<ReminderDispatchService>.Instance);

        public SystemNotifier Notifier() => new(
            Channels, Members, Preferences, NullLogger<SystemNotifier>.Instance);
    }

    private static ReminderInput Input(string recurrence = "None", Guid? assignee = null, bool urgent = false) => new(
        "Pagar nómina", null, DateTimeOffset.UtcNow.AddHours(1), "America/Bogota", recurrence, urgent, assignee);

    [Fact]
    public async Task Crear_QuedaProgramadoParaElDueno()
    {
        var world = new World();
        var created = await world.Service().CreateAsync(Input(), CancellationToken.None);
        Assert.Equal("Scheduled", created.Status);
        Assert.True(created.IsMine);
        Assert.Single(await world.Service().ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Asignar_AvisaAlAsignadoYAmbosLoVen()
    {
        var world = new World();
        var created = await world.Service().CreateAsync(Input(assignee: FakeMembers.AssigneePublicId), CancellationToken.None);
        Assert.Single(world.Notifications.Items, n => n.UserId == 20 && n.Kind == NotificationKind.ReminderAssigned);
        Assert.Single(await world.Service(userId: 20, role: "Viewer").ListAsync(CancellationToken.None));
        Assert.Equal(created.PublicId, (await world.Service().ListAsync(CancellationToken.None))[0].PublicId);
    }

    [Fact]
    public async Task Editar_ConservandoElAsignado_NoLoQuita()
    {
        var world = new World();
        var created = await world.Service().CreateAsync(Input(assignee: FakeMembers.AssigneePublicId), CancellationToken.None);
        var edited = await world.Service().EditAsync(created.PublicId, Input() with { KeepAssignee = true }, CancellationToken.None);
        Assert.True(edited.IsAssigned);
        var cleared = await world.Service().EditAsync(created.PublicId, Input(), CancellationToken.None);
        Assert.False(cleared.IsAssigned);
    }

    [Fact]
    public async Task Asignar_ViewerNoPuede()
    {
        var world = new World();
        await Assert.ThrowsAnyAsync<Exception>(() =>
            world.Service(userId: 20, role: "Viewer").CreateAsync(Input(assignee: FakeMembers.AssigneePublicId), CancellationToken.None));
    }

    [Fact]
    public async Task Aislamiento_OtroUsuarioYOtraEmpresaNoVen()
    {
        var world = new World();
        await world.Service().CreateAsync(Input(), CancellationToken.None);
        Assert.Empty(await world.Service(userId: 30, role: "Admin").ListAsync(CancellationToken.None));
        Assert.Empty(await world.Service(companyId: 2).ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Posponer_YCompletar()
    {
        var world = new World();
        var created = await world.Service().CreateAsync(Input(), CancellationToken.None);
        var snoozed = await world.Service().SnoozeAsync(created.PublicId, "15min", CancellationToken.None);
        Assert.Equal("Snoozed", snoozed.Status);
        var completed = await world.Service().CompleteAsync(created.PublicId, CancellationToken.None);
        Assert.Equal("Completed", completed.Status);
    }

    [Fact]
    public async Task Worker_AvisaUnaVezYRecurrenteCreaSiguiente()
    {
        var world = new World();
        var due = DateTimeOffset.UtcNow.AddMinutes(-1);
        var reminder = Reminder.Create(1, 10, null, "Pagar nómina", null, due, "America/Bogota",
            ReminderRecurrence.Monthly, false, ReminderSource.Screen, DateTimeOffset.UtcNow);
        world.Reminders.Items.Add(reminder);
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(1, await world.Dispatch().DispatchDueAsync(now, CancellationToken.None));
        Assert.Equal(0, await world.Dispatch().DispatchDueAsync(now, CancellationToken.None));
        Assert.Single(world.Notifications.Items);
        Assert.Equal(2, world.Reminders.Items.Count);
        Assert.Equal(ReminderStatus.Scheduled, world.Reminders.Items[1].Status);
    }

    [Fact]
    public async Task Worker_HorasSilenciosasPosponeSalvoUrgente()
    {
        var world = new World();
        var preference = NotificationPreference.Create(1, 10, "America/Bogota", DateTimeOffset.UtcNow);
        preference.Update("America/Bogota", new TimeOnly(0, 0), new TimeOnly(23, 59), true, true, DateTimeOffset.UtcNow);
        world.Preferences.Items.Add(preference);
        var now = DateTimeOffset.UtcNow;
        world.Reminders.Items.Add(Reminder.Create(1, 10, null, "Normal", null, now.AddMinutes(-1),
            "America/Bogota", ReminderRecurrence.None, false, ReminderSource.Screen, now));
        world.Reminders.Items.Add(Reminder.Create(1, 10, null, "Urgente", null, now.AddMinutes(-1),
            "America/Bogota", ReminderRecurrence.None, true, ReminderSource.Screen, now));
        var notified = await world.Dispatch().DispatchDueAsync(now, CancellationToken.None);
        Assert.Equal(1, notified);
        Assert.Single(world.Notifications.Items, n => n.Title == "Urgente");
        Assert.Equal(ReminderStatus.Snoozed, world.Reminders.Items[0].Status);
    }

    [Fact]
    public async Task EventoSistema_CobroFallidoNotificaAdminUnaVez()
    {
        var world = new World();
        var notifier = world.Notifier();
        await notifier.NotifyAdminsAsync(1, NotificationKind.ChargeFailed, "Cobro fallido", null,
            "/suscripcion", "charge-failed:ref-1", CancellationToken.None);
        await notifier.NotifyAdminsAsync(1, NotificationKind.ChargeFailed, "Cobro fallido", null,
            "/suscripcion", "charge-failed:ref-1", CancellationToken.None);
        Assert.Single(world.Notifications.Items, n => n.UserId == 10);
    }
}
