using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Accounting.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

/// <summary>Suscripción comercial de la empresa activa: planes, checkout, cobro manual y cancelación.</summary>
[ApiController]
[Authorize]
[Tags("Billing")]
[Route("api/companies/{companyPublicId:guid}/billing")]
public sealed class BillingController(SubscriptionsService billing) : ControllerBase
{
    [HttpGet("overview")]
    public async Task<ActionResult<BillingOverviewDto>> Overview(CancellationToken ct) =>
        Ok(await billing.OverviewAsync(ct));

    [HttpGet("plans")]
    public ActionResult<IReadOnlyList<BillingPlanDto>> Plans() => Ok(billing.Plans());

    /// <summary>Llave pública y tokens de aceptación para tokenizar la tarjeta en el navegador. Solo Admin.</summary>
    [HttpGet("checkout-config")]
    public async Task<ActionResult<CheckoutConfigDto>> CheckoutConfig(CancellationToken ct) =>
        Ok(await billing.CheckoutConfigAsync(ct));

    /// <summary>Registra método de pago (token de tarjeta) y activa prueba o cobra. Solo Admin.</summary>
    [HttpPost("checkout")]
    public async Task<ActionResult<CheckoutResultDto>> Checkout([FromBody] CheckoutBody body, CancellationToken ct) =>
        Ok(await billing.CheckoutAsync(new CheckoutInput(body.PlanKey, body.CustomerEmail, body.CardToken,
            body.AcceptanceToken, body.PersonalAuthToken, Actor()), ct));

    /// <summary>Polling del estado 3DS de la fuente de pago. Solo Admin.</summary>
    [HttpPost("payment-method/refresh")]
    public async Task<ActionResult<CheckoutResultDto>> RefreshPaymentMethod(CancellationToken ct) =>
        Ok(await billing.RefreshPaymentMethodAsync(Actor(), ct));

    [HttpPost("charge-now")]
    public async Task<ActionResult<SubscriptionDto>> ChargeNow(CancellationToken ct) =>
        Ok(await billing.ChargeNowAsync(Actor(), ct));

    [HttpPost("cancel")]
    public async Task<ActionResult<SubscriptionDto>> Cancel([FromBody] CancelBody body, CancellationToken ct) =>
        Ok(await billing.CancelAsync(body.AtPeriodEnd, Actor(), ct));

    public sealed record CheckoutBody(
        [Required] string PlanKey,
        [Required, EmailAddress] string CustomerEmail,
        [Required] string CardToken,
        [Required] string AcceptanceToken,
        [Required] string PersonalAuthToken);

    public sealed record CancelBody(bool AtPeriodEnd = true);

    private string Actor() => User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "unknown";
}

/// <summary>Webhook público de Wompi: sin sesión, autenticado por checksum del secreto de eventos.</summary>
[ApiController]
[AllowAnonymous]
[Tags("Billing")]
[Route("api/billing/wompi")]
public sealed class WompiWebhookController(PaymentWebhookService webhooks) : ControllerBase
{
    [HttpPost("webhook")]
    [EnableRateLimiting("webhooks")]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        using var json = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
        var outcome = await webhooks.HandleWompiAsync(json.RootElement.Clone(), ct);
        // 503 para que Wompi reintente cuando no se pudo confirmar la transacción contra su API.
        return outcome.Outcome == "provider_unreachable"
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, new { outcome = outcome.Outcome })
            : Ok(new { outcome = outcome.Outcome });
    }
}
