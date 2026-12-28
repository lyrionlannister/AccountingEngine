using Accounting.Billing;
using Accounting.Domain.Billing;
using Microsoft.EntityFrameworkCore;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class SubscriptionChargeConcurrencyTests(PostgresContainerFixture fixture)
{
    private static SubscriptionCharge Charge(Subscription subscription, string reference) => SubscriptionCharge.Create(
        subscription.CompanyId, subscription.Id, reference, 49900m, "COP", DateTimeOffset.UtcNow);

    [Fact]
    public async Task TwoSimultaneousCharges_OnlyOneIsSaved()
    {
        await using var database = await TestDatabase.CreateAsync(await fixture.CreateDatabaseAsync());
        await using (var seed = database.NewContext())
        {
            seed.Subscriptions.Add(Subscription.StartTrial(1, "CO", "COP", "esencial", "Esencial", 49900m, 1, 0,
                "wompi", "sandbox", "actor", DateTimeOffset.UtcNow));
            await seed.SaveChangesAsync();
        }
        await using var firstContext = database.NewContext();
        await using var secondContext = database.NewContext();
        var firstRepository = new SubscriptionRepository(firstContext);
        var secondRepository = new SubscriptionRepository(secondContext);
        var first = (await firstRepository.FindByCompanyAsync(1, CancellationToken.None))!;
        var second = (await secondRepository.FindByCompanyAsync(1, CancellationToken.None))!;

        first.Charges.Add(Charge(first, "ref-1"));
        second.Charges.Add(Charge(second, "ref-2"));
        await firstRepository.SaveAsync(CancellationToken.None);

        await Assert.ThrowsAsync<SubscriptionChargeInProgressException>(() => secondRepository.SaveAsync(CancellationToken.None));
        await using var check = database.NewContext();
        Assert.Equal("ref-1", (await check.SubscriptionCharges.SingleAsync()).Reference);
    }

    [Fact]
    public async Task Migration_WithSeveralPendingCharges_KeepsTheMostRecent()
    {
        await using var database = await TestDatabase.CreateUpToAsync(
            await fixture.CreateDatabaseAsync(), "20261227201507_AddRowLevelSecurityToInvoicing");
        await using (var context = database.NewContext())
        {
            await context.Database.ExecuteSqlRawAsync("""
                INSERT INTO suscripciones (empresa_id, pais, moneda, plan_clave, plan_nombre, precio, periodo_meses, estado,
                    proveedor, ambiente_proveedor, cancela_al_fin_periodo, creada_en, actualizada_en)
                VALUES (1, 'CO', 'COP', 'esencial', 'Esencial', 49900, 1, 'Grace', 'wompi', 'sandbox', false, now(), now());
                INSERT INTO cobros_suscripcion (empresa_id, suscripcion_id, referencia, monto, moneda, estado, creado_en)
                SELECT 1, id, r, 49900, 'COP', 'Pending', now() FROM suscripciones, unnest(ARRAY['vieja', 'nueva']) r;
                """);
            await context.Database.MigrateAsync();
        }

        await using var check = database.NewContext();
        var charges = await check.SubscriptionCharges.ToDictionaryAsync(c => c.Reference, c => c.Status);
        Assert.Equal(SubscriptionChargeStatus.Error, charges["vieja"]);
        Assert.Equal(SubscriptionChargeStatus.Pending, charges["nueva"]);
    }
}
