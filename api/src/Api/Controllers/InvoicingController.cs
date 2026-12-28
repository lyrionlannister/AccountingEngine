using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Accounting.Domain.Invoicing;
using Accounting.Invoicing;
using Accounting.Invoicing.Innoval;
using Api.Contracts;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

/// <summary>Facturación electrónica por empresa: configuración (solo Admin), documentos, emisión y anulación.</summary>
[ApiController]
[Authorize]
[Tags("Invoicing")]
[Route("api/companies/{companyPublicId:guid}/invoicing")]
public sealed class InvoicingController(FiscalDocumentsService invoicing) : ControllerBase
{
    [HttpGet("configuration")]
    public async Task<ActionResult<InvoicingConfigurationDto>> GetConfiguration(CancellationToken ct)
    {
        var dto = await invoicing.GetConfigurationAsync(ct);
        return dto is null ? NotFoundProblem("Configuración de facturación no encontrada") : Ok(dto);
    }

    /// <summary>Emisor conectado. Nunca incluye credenciales ni su identificador en el proveedor.</summary>
    [HttpGet("issuer")]
    public async Task<ActionResult<InvoiceIssuerDto>> GetIssuer(CancellationToken ct)
    {
        var dto = await invoicing.GetIssuerAsync(ct);
        return dto is null ? NotFoundProblem("La empresa aún no conectó su emisor de facturación") : Ok(dto);
    }

    /// <summary>Conecta o reemplaza el emisor. Las credenciales van al servicio de facturación; aquí no se guardan. Solo Admin.</summary>
    [HttpPost("issuer")]
    public async Task<ActionResult<InvoiceIssuerDto>> ConnectIssuer([FromBody] ConnectIssuerBody body, CancellationToken ct) =>
        Ok(await invoicing.ConnectIssuerAsync(new ConnectIssuerInput(body.TaxId, body.LegalName, body.NumberingRangeId,
            body.CreditNoteRangeId, new Dictionary<string, string>
            {
                ["clientId"] = body.ClientId,
                ["clientSecret"] = body.ClientSecret,
                ["username"] = body.Username,
                ["password"] = body.Password
            }, body.DefaultTaxRate, Actor()), ct));

    /// <summary>Rangos de numeración autorizados del emisor. Solo Admin.</summary>
    [HttpGet("issuer/ranges")]
    public async Task<ActionResult<IReadOnlyList<InvoiceNumberingRange>>> Ranges(CancellationToken ct) =>
        Ok(await invoicing.ListRangesAsync(ct));

    /// <summary>Configura proveedor, endpoint y credenciales (se guardan cifradas). Solo rol Admin.</summary>
    [HttpPut("configuration")]
    public async Task<ActionResult<InvoicingConfigurationDto>> PutConfiguration(
        [FromBody] ConfigurationBody body, CancellationToken ct) =>
        Ok(await invoicing.UpsertConfigurationAsync(new UpsertInvoicingConfigurationInput(
            body.ProviderKey, body.Endpoint, body.CredentialsJson, body.SettingsJson ?? "{}", body.DefaultTaxRate), ct));

    [HttpGet("documents")]
    public async Task<ActionResult<PagedResult<FiscalDocumentDto>>> List(
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);
        var (items, total) = await invoicing.ListAsync(validatedPage, validatedPageSize, ct);
        return Ok(new PagedResult<FiscalDocumentDto>(items, validatedPage, validatedPageSize, total));
    }

    [HttpGet("documents/{publicId:guid}")]
    public async Task<ActionResult<FiscalDocumentDto>> Get(Guid publicId, CancellationToken ct)
    {
        var dto = await invoicing.GetAsync(publicId, ct);
        return dto is null ? NotFoundProblem("Documento fiscal no encontrado") : Ok(dto);
    }

    /// <summary>Crea el borrador; misma clave de idempotencia y mismo contenido devuelve el mismo documento.</summary>
    [HttpPost("documents")]
    public async Task<ActionResult<FiscalDocumentDto>> Create(Guid companyPublicId, [FromBody] CreateDocumentBody body, CancellationToken ct)
    {
        var dto = await invoicing.CreateDraftAsync(new CreateFiscalDocumentInput(
            body.Type, body.Series, body.IdempotencyKey, body.IssuerTaxId, body.IssuerName,
            body.ReceiverTaxId, body.ReceiverName, body.IssuedAt,
            body.Lines.Select(l => new FiscalLineInput(l.Description, l.ProductCode, l.Quantity, l.UnitPrice, l.TaxRate, l.TaxCode)).ToList(),
            Actor(),
            body.Receiver is null ? null : new FiscalReceiver(body.Receiver.IdentificationType, body.Receiver.IsLegalEntity,
                body.Receiver.Email, body.Receiver.Address, body.Receiver.MunicipalityCode),
            body.Payment is null ? null : new FiscalPayment(body.Payment.IsCredit, body.Payment.MethodCode, body.Payment.DueDate)), ct);
        return CreatedAtAction(nameof(Get), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    [HttpPost("documents/{publicId:guid}/emit")]
    public async Task<ActionResult<FiscalDocumentDto>> Emit(Guid publicId, CancellationToken ct) =>
        Ok(await invoicing.EmitAsync(publicId, Actor(), ct));

    /// <summary>Consulta al proveedor el resultado de una emisión o anulación en curso.</summary>
    [HttpPost("documents/{publicId:guid}/refresh")]
    public async Task<ActionResult<FiscalDocumentDto>> Refresh(Guid publicId, CancellationToken ct) =>
        Ok(await invoicing.RefreshAsync(publicId, Actor(), ct));

    [HttpGet("documents/{publicId:guid}/{format:regex(^(pdf|xml)$)}")]
    public async Task<IActionResult> Download(Guid publicId, string format, CancellationToken ct)
    {
        var file = await invoicing.DownloadAsync(publicId, format, ct);
        return File(file.Content!, file.ContentType!, $"documento-{publicId}.{format}");
    }

    [HttpPost("documents/{publicId:guid}/cancel")]
    public async Task<ActionResult<FiscalDocumentDto>> Cancel(Guid publicId, [FromBody] CancelBody body, CancellationToken ct) =>
        Ok(await invoicing.CancelAsync(publicId, body.Reason, Actor(), ct));

    public sealed record ConfigurationBody(
        [Required] string ProviderKey, [Required] string Endpoint,
        string? CredentialsJson, string? SettingsJson, decimal DefaultTaxRate);

    public sealed record CreateDocumentBody(
        FiscalDocumentType Type, [MaxLength(20)] string? Series, [Required, MaxLength(120)] string IdempotencyKey,
        [MaxLength(30)] string? IssuerTaxId, [MaxLength(300)] string? IssuerName,
        [Required] string ReceiverTaxId, [Required] string ReceiverName,
        DateTimeOffset? IssuedAt, [Required, MinLength(1)] IReadOnlyList<LineBody> Lines,
        ReceiverBody? Receiver = null, PaymentBody? Payment = null);

    public sealed record ReceiverBody([Required, MaxLength(5)] string IdentificationType, bool IsLegalEntity,
        [EmailAddress, MaxLength(300)] string? Email, [MaxLength(300)] string? Address, [MaxLength(10)] string? MunicipalityCode);

    public sealed record PaymentBody(bool IsCredit, [Required, MaxLength(5)] string MethodCode, DateOnly? DueDate);

    public sealed record ConnectIssuerBody(
        [Required, MaxLength(30)] string TaxId, [Required, MaxLength(200)] string LegalName,
        long? NumberingRangeId, long? CreditNoteRangeId,
        [Required] string ClientId, [Required] string ClientSecret, [Required] string Username, [Required] string Password,
        decimal DefaultTaxRate);

    public sealed record LineBody([Required] string Description, string? ProductCode,
        decimal Quantity, decimal UnitPrice, decimal? TaxRate, string? TaxCode);

    public sealed record CancelBody([Required] string Reason);

    private string Actor() => User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "unknown";

    private ObjectResult NotFoundProblem(string title) => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = title
    })
    { StatusCode = StatusCodes.Status404NotFound };
}

/// <summary>Aviso del servicio de facturación: sin sesión, autenticado por firma.</summary>
[ApiController]
[AllowAnonymous]
[Tags("Invoicing")]
[Route("api/invoicing/innoval")]
public sealed class InnovalWebhookController(
    InnovalWebhookService webhooks, FiscalDocumentsService invoicing, CurrentCompanyContext currentCompany) : ControllerBase
{
    [HttpPost("webhook")]
    [EnableRateLimiting("webhooks")]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        var target = await webhooks.ResolveAsync(body, Request.Headers["X-Innoval-Timestamp"],
            Request.Headers["X-Innoval-Signature"], ct);
        if (target is not null)
        {
            // Fija la empresa del emisor antes de leer documentos: el filtro global y RLS siguen aplicando.
            currentCompany.BeginSystemOperation(target.CompanyId, "CO");
            if (await invoicing.SyncFromProviderAsync(target.DocumentExternalId, "facturacion-aviso", ct)) return NoContent();
        }
        // El aviso puede adelantarse a que se guarde el identificador del documento: 404 para que lo reintenten.
        return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Documento fiscal no encontrado" });
    }
}
