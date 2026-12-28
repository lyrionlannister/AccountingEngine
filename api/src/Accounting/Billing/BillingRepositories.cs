using Accounting.Configurations;
using Accounting.Domain.Billing;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Accounting.Billing;

public interface ISubscriptionRepository
{
    Task<Subscription?> FindByCompanyAsync(long companyId, CancellationToken ct);
    Task AddAsync(Subscription subscription, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

/// <summary>
/// Lecturas del webhook, que llega sin sesión ni empresa activa: por eso ignoran el filtro global por
/// empresa y resuelven la empresa desde la referencia del cobro, nunca desde datos que mande el cliente.
/// </summary>
public interface IPaymentWebhookRepository
{
    Task<SubscriptionCharge?> FindChargeByReferenceAsync(string reference, CancellationToken ct);
    Task<Subscription?> FindSubscriptionWithChargesAsync(long subscriptionId, CancellationToken ct);
    Task<bool> EventAlreadyProcessedAsync(string providerKey, string environment, string eventKey, CancellationToken ct);
    Task RecordEventAsync(PaymentWebhookEvent webhookEvent, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public sealed class SubscriptionRepository(AppDbContext db) : ISubscriptionRepository
{
    public Task<Subscription?> FindByCompanyAsync(long companyId, CancellationToken ct) =>
        db.Subscriptions.Include(s => s.Charges).Include(s => s.Events)
            .FirstOrDefaultAsync(s => s.CompanyId == companyId, ct);

    public async Task AddAsync(Subscription subscription, CancellationToken ct)
    {
        db.Subscriptions.Add(subscription);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: SubscriptionChargeConfiguration.SinglePendingIndexName
        })
        {
            throw new SubscriptionChargeInProgressException();
        }
    }
}

public sealed class PaymentWebhookRepository(AppDbContext db) : IPaymentWebhookRepository
{
    public Task<SubscriptionCharge?> FindChargeByReferenceAsync(string reference, CancellationToken ct) =>
        db.SubscriptionCharges.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Reference == reference, ct);

    public Task<Subscription?> FindSubscriptionWithChargesAsync(long subscriptionId, CancellationToken ct) =>
        db.Subscriptions.IgnoreQueryFilters().Include(s => s.Charges).Include(s => s.Events)
            .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct);

    public Task<bool> EventAlreadyProcessedAsync(string providerKey, string environment, string eventKey, CancellationToken ct) =>
        db.PaymentWebhookEvents.AnyAsync(
            e => e.ProviderKey == providerKey && e.Environment == environment && e.EventKey == eventKey, ct);

    public async Task RecordEventAsync(PaymentWebhookEvent webhookEvent, CancellationToken ct)
    {
        db.PaymentWebhookEvents.Add(webhookEvent);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
