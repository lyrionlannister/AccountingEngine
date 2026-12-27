using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.Domain.Invoicing;
using Accounting.Invoicing;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
            Actor()), ct);
        return CreatedAtAction(nameof(Get), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    [HttpPost("documents/{publicId:guid}/emit")]
    public async Task<ActionResult<FiscalDocumentDto>> Emit(Guid publicId, CancellationToken ct) =>
        Ok(await invoicing.EmitAsync(publicId, Actor(), ct));

    [HttpPost("documents/{publicId:guid}/cancel")]
    public async Task<ActionResult<FiscalDocumentDto>> Cancel(Guid publicId, [FromBody] CancelBody body, CancellationToken ct) =>
        Ok(await invoicing.CancelAsync(publicId, body.Reason, Actor(), ct));

    public sealed record ConfigurationBody(
        [Required] string ProviderKey, [Required] string Endpoint,
        string? CredentialsJson, string? SettingsJson, decimal DefaultTaxRate);

    public sealed record CreateDocumentBody(
        FiscalDocumentType Type, [Required] string Series, [Required] string IdempotencyKey,
        [Required] string IssuerTaxId, [Required] string IssuerName,
        [Required] string ReceiverTaxId, [Required] string ReceiverName,
        DateTimeOffset? IssuedAt, [Required] IReadOnlyList<LineBody> Lines);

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
