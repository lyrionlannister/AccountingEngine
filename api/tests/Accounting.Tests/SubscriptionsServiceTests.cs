using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Accounting.Billing;
using Accounting.Billing.Colombia;
using Accounting.Domain.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Accounting.Tests;

public class SubscriptionsServiceTests
{
    private sealed class FakeSubscriptions : ISubscriptionRepository
    {
        public List<Subscription> Items { get; } = new();
        public Task<Subscription?> FindByCompanyAsync(long companyId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(s => s.CompanyId == companyId));
        public Task AddAsync(Subscription subscription, CancellationToken ct)
        {
            Items.Add(subscription);
            return Task.CompletedTask;
        }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeWebhooks(FakeSubscriptions subscriptions) : IPaymentWebhookRepository
    {
        public List<PaymentWebhookEvent> Events { get; } = new();
        public Task<SubscriptionCharge?> FindChargeByReferenceAsync(string reference, CancellationToken ct) =>
            Task.FromResult(subscriptions.Items.SelectMany(s => s.Charges)
                .FirstOrDefault(c => c.Reference == reference));
        public Task<Subscription?> FindSubscriptionWithChargesAsync(long subscriptionId, CancellationToken ct) =>
            Task.FromResult(subscriptions.Items.FirstOrDefault(s => s.Id == subscriptionId));
        public Task<bool> EventAlreadyProcessedAsync(string providerKey, string environment, string eventKey, CancellationToken ct) =>
            Task.FromResult(Events.Any(e => e.ProviderKey == providerKey
                && e.Environment == environment && e.EventKey == eventKey));
        public Task RecordEventAsync(PaymentWebhookEvent webhookEvent, CancellationToken ct)
        {
            Events.Add(webhookEvent);
            return Task.CompletedTask;
        }
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeGateway : IPaymentMethodRegistrar, ISubscriptionCharger
    {
        public string CountryCode => "CO";
        public string ProviderKey => "wompi";
        public string SourceStatus { get; set; } = "AVAILABLE";
        public SubscriptionChargeStatus ChargeStatus { get; set; } = SubscriptionChargeStatus.Approved;
        public int ChargeCalls { get; private set; }
        public GatewayTransaction? Confirmed { get; set; }
        public bool LoseResponse { get; set; }
        public bool FailBeforeCharging { get; set; }

        public Task<AcceptanceTokens> GetAcceptanceTokensAsync(CancellationToken ct) =>
            Task.FromResult(new AcceptanceTokens("acc", "https://example.com/terms", "pers", "https://example.com/data"));
        public Task<PaymentMethodResult> RegisterAsync(RegisterPaymentMethodRequest request, CancellationToken ct) =>
            Task.FromResult(Result());
        public Task<PaymentMethodResult> GetStatusAsync(string paymentSourceId, CancellationToken ct) =>
            Task.FromResult(Result());
        public Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken ct)
        {
            ChargeCalls++;
            if (FailBeforeCharging) throw new BillingGatewayNotConfiguredException("Sin llaves");
            if (LoseResponse) return Task.FromResult(new ChargeResult(null, SubscriptionChargeStatus.Pending, "timeout"));
            Confirmed = new GatewayTransaction("tx-1", request.Reference,
                WompiGateway.ToCents(request.Amount), request.CurrencyCode, ChargeStatus, null);
            return Task.FromResult(new ChargeResult("tx-1", ChargeStatus,
                ChargeStatus == SubscriptionChargeStatus.Approved ? null : "Fondos insuficientes"));
        }
        public Task<GatewayTransaction?> GetTransactionAsync(string transactionId, CancellationToken ct) =>
            Task.FromResult(Confirmed);

        private PaymentMethodResult Result() => new("3891", SourceStatus, "Visa", "4242", "12", "30",
            SourceStatus == "PENDING" ? "CHALLENGE" : null,
            SourceStatus == "PENDING" ? "<html>challenge</html>" : null, null);
    }

    private static BillingOptions Options(int trialDays = 14) => new()
    {
        GraceDays = 5,
        RetryDays = 1,
        Plans = new List<BillingPlanOptions>
        {
            new()
            {
                Key = "esencial", Name = "Esencial", CountryCode = "CO", CurrencyCode = "COP",
                Price = 49900m, PeriodMonths = 1, TrialDays = trialDays, MaxCompanies = 1, MaxUsers = 3
            }
        },
        Wompi = new WompiOptions
        {
            Environment = "sandbox",
            PublicKey = "pub_test_x",
            PrivateKey = "prv_test_x",
            EventsSecret = "test_events_secret",
            IntegritySecret = "test_integrity_secret"
        }
    };

    private static (SubscriptionsService Service, FakeSubscriptions Repo, FakeGateway Gateway, BillingOptions Options) Build(
        string country = "CO", string role = "Admin", long companyId = 1, int trialDays = 14)
    {
        var repo = new FakeSubscriptions();
        var gateway = new FakeGateway();
        var options = Options(trialDays);
        var registry = new PaymentGatewayRegistry(
            new IPaymentMethodRegistrar[] { gateway }, new ISubscriptionCharger[] { gateway });
        var service = new SubscriptionsService(repo, registry, Microsoft.Extensions.Options.Options.Create(options),
            new FakeCurrentCompanyContext(companyId, role, country),
            NullLogger<SubscriptionsService>.Instance);
        return (service, repo, gateway, options);
    }

    private static CheckoutInput Input() => new("esencial", "cliente@example.com", "tok_test_1", "acc", "pers", "actor-1");

    [Fact]
    public async Task Checkout_PrimeraVez_QuedaEnPruebaSinCobrar()
    {
        var (service, repo, gateway, _) = Build();
        var result = await service.CheckoutAsync(Input(), CancellationToken.None);
        Assert.Equal("Trial", result.Subscription.Status);
        Assert.Equal("4242", result.Subscription.CardLastFour);
        Assert.False(result.ChargeAttempted);
        Assert.Equal(0, gateway.ChargeCalls);
        Assert.Single(repo.Items);
    }

    [Fact]
    public async Task Checkout_SinPrueba_CobraYActiva()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        var result = await service.CheckoutAsync(Input(), CancellationToken.None);
        Assert.True(result.ChargeAttempted);
        Assert.Equal("Active", result.Subscription.Status);
        Assert.Equal(1, gateway.ChargeCalls);
        Assert.NotNull(result.Subscription.CurrentPeriodEnd);
    }

    [Fact]
    public async Task Checkout_CobroRechazado_QuedaEnGracia()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        gateway.ChargeStatus = SubscriptionChargeStatus.Declined;
        var result = await service.CheckoutAsync(Input(), CancellationToken.None);
        Assert.Equal("Grace", result.Subscription.Status);
        Assert.NotNull(result.Subscription.NextChargeAt);
    }

    [Fact]
    public async Task Checkout_MetodoPendiente3ds_NoCobraYDevuelveChallenge()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        gateway.SourceStatus = "PENDING";
        var result = await service.CheckoutAsync(Input(), CancellationToken.None);
        Assert.False(result.ChargeAttempted);
        Assert.Equal("CHALLENGE", result.ThreeDsStep);
        Assert.NotNull(result.ThreeDsHtml);
        Assert.Equal(0, gateway.ChargeCalls);
    }

    [Fact]
    public async Task Checkout_EmpresaMexico_RechazadaSinPasarela()
    {
        var (service, _, _, _) = Build(country: "MX");
        await Assert.ThrowsAsync<BillingGatewayNotAvailableException>(
            () => service.CheckoutAsync(Input(), CancellationToken.None));
        Assert.Empty(service.Plans());
        Assert.False(service.Overview().GatewayAvailable);
    }

    [Fact]
    public async Task Checkout_RolNoAdmin_Rechazado()
    {
        var (service, _, _, _) = Build(role: "Accountant");
        await Assert.ThrowsAsync<Accounting.Services.InsufficientRoleException>(
            () => service.CheckoutAsync(Input(), CancellationToken.None));
    }

    [Fact]
    public async Task Aislamiento_OtraEmpresaNoVeLaSuscripcion()
    {
        var (service, repo, gateway, options) = Build(companyId: 1);
        await service.CheckoutAsync(Input(), CancellationToken.None);
        var registry = new PaymentGatewayRegistry(
            new IPaymentMethodRegistrar[] { gateway }, new ISubscriptionCharger[] { gateway });
        var other = new SubscriptionsService(repo, registry,
            Microsoft.Extensions.Options.Options.Create(options),
            new FakeCurrentCompanyContext(2, "Admin", "CO"), NullLogger<SubscriptionsService>.Instance);
        var overview = await other.OverviewAsync(CancellationToken.None);
        Assert.Null(overview.Subscription);
        await Assert.ThrowsAsync<SubscriptionNotFoundException>(
            () => other.CancelAsync(true, "actor-2", CancellationToken.None));
    }

    [Fact]
    public async Task Cancelar_AlFinDelPeriodo_ConservaAccesoHastaElFin()
    {
        var (service, _, _, _) = Build(trialDays: 0);
        await service.CheckoutAsync(Input(), CancellationToken.None);
        var cancelled = await service.CancelAsync(true, "actor-1", CancellationToken.None);
        Assert.True(cancelled.CancelAtPeriodEnd);
        Assert.Equal("Active", cancelled.Status);
        Assert.Null(cancelled.NextChargeAt);
    }

    [Fact]
    public async Task CobrarAhora_ConPeriodoPagado_NoCobraDeNuevo()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        await service.CheckoutAsync(Input(), CancellationToken.None);
        await Assert.ThrowsAsync<SubscriptionChargeNotDueException>(
            () => service.ChargeNowAsync("actor-1", CancellationToken.None));
        Assert.Equal(1, gateway.ChargeCalls);
    }

    [Fact]
    public async Task Checkout_CambiarTarjetaConPeriodoPagado_NoCobraDeNuevo()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        await service.CheckoutAsync(Input(), CancellationToken.None);
        var second = await service.CheckoutAsync(Input(), CancellationToken.None);
        Assert.False(second.ChargeAttempted);
        Assert.False(second.Subscription.ChargeDue);
        Assert.Equal(1, gateway.ChargeCalls);
    }

    [Fact]
    public async Task CobrarAhora_ConCobroPendiente_NoCreaOtro()
    {
        var (service, repo, gateway, _) = Build(trialDays: 0);
        gateway.ChargeStatus = SubscriptionChargeStatus.Pending;
        await service.CheckoutAsync(Input(), CancellationToken.None);
        await Assert.ThrowsAsync<SubscriptionChargeInProgressException>(
            () => service.ChargeNowAsync("actor-1", CancellationToken.None));
        Assert.Equal(1, gateway.ChargeCalls);
        Assert.Single(repo.Items[0].Charges);
    }

    [Fact]
    public async Task CobrarAhora_PendienteYaAprobadoEnLaPasarela_LoAplicaSinCobrarOtraVez()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        gateway.ChargeStatus = SubscriptionChargeStatus.Pending;
        await service.CheckoutAsync(Input(), CancellationToken.None);
        gateway.Confirmed = gateway.Confirmed! with { Status = SubscriptionChargeStatus.Approved };
        var result = await service.ChargeNowAsync("actor-1", CancellationToken.None);
        Assert.Equal("Active", result.Status);
        Assert.Equal(1, gateway.ChargeCalls);
    }

    [Fact]
    public async Task CobrarAhora_PasarelaNoConfirmaElPendiente_FallaSinCobrar()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        gateway.ChargeStatus = SubscriptionChargeStatus.Pending;
        await service.CheckoutAsync(Input(), CancellationToken.None);
        gateway.Confirmed = null;
        await Assert.ThrowsAsync<BillingGatewayUnreachableException>(
            () => service.ChargeNowAsync("actor-1", CancellationToken.None));
        Assert.Equal(1, gateway.ChargeCalls);
    }

    [Fact]
    public async Task CobrarAhora_RespuestaPerdida_BloqueaElReintento()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        gateway.LoseResponse = true;
        await service.CheckoutAsync(Input(), CancellationToken.None);
        await Assert.ThrowsAsync<SubscriptionChargeInProgressException>(
            () => service.ChargeNowAsync("actor-1", CancellationToken.None));
        Assert.Equal(1, gateway.ChargeCalls);
    }

    [Fact]
    public async Task CobrarAhora_FallaAntesDeCobrar_PermiteReintentar()
    {
        var (service, _, gateway, _) = Build(trialDays: 0);
        gateway.FailBeforeCharging = true;
        await Assert.ThrowsAsync<BillingGatewayNotConfiguredException>(
            () => service.CheckoutAsync(Input(), CancellationToken.None));
        gateway.FailBeforeCharging = false;
        var result = await service.ChargeNowAsync("actor-1", CancellationToken.None);
        Assert.Equal("Active", result.Status);
    }

    private sealed class ScriptedWompiClient(WompiResponse transaction) : IWompiClient
    {
        public Task<WompiResponse> GetAsync(string path, bool usePrivateKey, CancellationToken ct) =>
            Task.FromResult(new WompiResponse(true, 200, JsonDocument.Parse("""
                {"presigned_acceptance":{"acceptance_token":"a"},"presigned_personal_data_auth":{"acceptance_token":"p"}}
                """).RootElement.Clone(), null));
        public Task<WompiResponse> PostAsync(string path, object body, bool usePrivateKey, CancellationToken ct) =>
            Task.FromResult(transaction);
    }

    [Theory]
    [InlineData(0, SubscriptionChargeStatus.Pending)]
    [InlineData(502, SubscriptionChargeStatus.Pending)]
    [InlineData(422, SubscriptionChargeStatus.Error)]
    public async Task Wompi_FalloAlCobrar_SoloEsErrorSiWompiRechazo(int statusCode, SubscriptionChargeStatus expected)
    {
        var gateway = new WompiGateway(new ScriptedWompiClient(new WompiResponse(false, statusCode, null, "fallo")),
            Microsoft.Extensions.Options.Options.Create(Options()));
        var result = await gateway.ChargeAsync(
            new ChargeRequest("3891", 49900m, "COP", "ref-1", "cliente@example.com"), CancellationToken.None);
        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task Webhook_FirmaInvalida_Rechazado()
    {
        var (_, repo, gateway, options) = Build(trialDays: 0);
        var webhooks = new PaymentWebhookService(new FakeWebhooks(repo),
            new PaymentGatewayRegistry(new IPaymentMethodRegistrar[] { gateway }, new ISubscriptionCharger[] { gateway }),
            Microsoft.Extensions.Options.Options.Create(options), NullLogger<PaymentWebhookService>.Instance);
        var payload = EventJson("ref-1", "APPROVED", 4990000, "firma-mala");
        await Assert.ThrowsAsync<BillingWebhookSignatureException>(
            () => webhooks.HandleWompiAsync(payload, CancellationToken.None));
    }

    [Fact]
    public async Task Webhook_Aprobado_ActivaYRepetidoEsIdempotente()
    {
        var (service, repo, gateway, options) = Build(trialDays: 0);
        gateway.ChargeStatus = SubscriptionChargeStatus.Pending;
        await service.CheckoutAsync(Input(), CancellationToken.None);
        var charge = repo.Items[0].Charges.Single();
        Assert.Equal(SubscriptionChargeStatus.Pending, charge.Status);
        gateway.Confirmed = new GatewayTransaction("tx-1", charge.Reference,
            WompiGateway.ToCents(charge.Amount), "COP", SubscriptionChargeStatus.Approved, null);

        var webhooks = new PaymentWebhookService(new FakeWebhooks(repo),
            new PaymentGatewayRegistry(new IPaymentMethodRegistrar[] { gateway }, new ISubscriptionCharger[] { gateway }),
            Microsoft.Extensions.Options.Options.Create(options), NullLogger<PaymentWebhookService>.Instance);
        var payload = EventJson(charge.Reference, "APPROVED", WompiGateway.ToCents(charge.Amount), null,
            options.Wompi.EventsSecret!);

        var first = await webhooks.HandleWompiAsync(payload, CancellationToken.None);
        var second = await webhooks.HandleWompiAsync(payload, CancellationToken.None);
        Assert.Equal("approved", first.Outcome);
        Assert.True(second.AlreadyProcessed);
        Assert.Equal(SubscriptionStatus.Active, repo.Items[0].Status);
        Assert.Single(repo.Items[0].Charges);
    }

    [Fact]
    public async Task Webhook_MontoQueNoCuadra_NoActiva()
    {
        var (service, repo, gateway, options) = Build(trialDays: 0);
        gateway.ChargeStatus = SubscriptionChargeStatus.Pending;
        await service.CheckoutAsync(Input(), CancellationToken.None);
        var charge = repo.Items[0].Charges.Single();
        var webhooks = new PaymentWebhookService(new FakeWebhooks(repo),
            new PaymentGatewayRegistry(new IPaymentMethodRegistrar[] { gateway }, new ISubscriptionCharger[] { gateway }),
            Microsoft.Extensions.Options.Options.Create(options), NullLogger<PaymentWebhookService>.Instance);
        var payload = EventJson(charge.Reference, "APPROVED", 100, null, options.Wompi.EventsSecret!);
        var outcome = await webhooks.HandleWompiAsync(payload, CancellationToken.None);
        Assert.Equal("amount_mismatch", outcome.Outcome);
        Assert.Equal(SubscriptionChargeStatus.Pending, charge.Status);
    }

    [Fact]
    public void Checksum_PropiedadesDelEvento_Valida()
    {
        var payload = EventJson("ref-9", "APPROVED", 4490000, null, "test_events_secret");
        Assert.True(WompiEventChecksum.IsValid(payload, "test_events_secret"));
        Assert.False(WompiEventChecksum.IsValid(payload, "otro-secreto"));
    }

    private static JsonElement EventJson(string reference, string status, long amountInCents,
        string? checksumOverride, string? secret = null)
    {
        var timestamp = 1735689600L;
        var checksum = checksumOverride ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"tx-1{status}{amountInCents}{timestamp}{secret}"))).ToLowerInvariant();
        var json = $$"""
        {
          "event": "transaction.updated",
          "data": { "transaction": {
            "id": "tx-1", "reference": "{{reference}}", "status": "{{status}}",
            "amount_in_cents": {{amountInCents}}, "currency": "COP"
          } },
          "signature": {
            "properties": ["transaction.id", "transaction.status", "transaction.amount_in_cents"],
            "checksum": "{{checksum}}"
          },
          "timestamp": {{timestamp}},
          "environment": "test"
        }
        """;
        return JsonDocument.Parse(json).RootElement.Clone();
    }
}
