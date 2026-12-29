using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Journal Entries")]
[Route("api/companies/{companyPublicId:guid}/journal-entries")]
public sealed class JournalEntriesController(
    ICurrentCompanyContext currentCompany,
    PostJournalEntryService postJournalEntry,
    JournalEntryDraftsService journalEntryDrafts,
    ReverseJournalEntryService reverseJournalEntry,
    IJournalEntryRepository journalEntries,
    IVoucherTypeRepository voucherTypes,
    IAccountRepository accounts,
    ICostCenterRepository costCenters,
    IPartyRepository parties,
    ICurrencyRepository currencies,
    IAccountingPeriodRepository accountingPeriods,
    JournalEntriesQueryService journalEntriesQuery,
    AccountingExportsService exports) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<JournalEntryListItemDto>>> Get(
        [FromQuery] Guid? period, [FromQuery] Guid? voucherType, [FromQuery] JournalEntryStatus? status,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? account, [FromQuery] string? q,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await journalEntriesQuery.ListAsync(
            currentCompany.CompanyId, period, voucherType, status, from, to, account, q,
            validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<JournalEntryListItemDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    /// <summary>Lista filtrada completa como Excel (.xlsx) o PDF, con los mismos filtros de la pantalla.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] Guid? period, [FromQuery] Guid? voucherType, [FromQuery] JournalEntryStatus? status,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? account, [FromQuery] string? q,
        [FromQuery] string? order, [FromQuery] string? format, CancellationToken cancellationToken)
    {
        var export = await exports.ExportJournalEntriesAsync(
            currentCompany.CompanyId, period, voucherType, status, from, to, account, q, order,
            ExportDownload.ParseFormat(format), cancellationToken);
        return ExportDownload.File(this, export);
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<JournalEntryDetailDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await journalEntriesQuery.GetDetailByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Asiento contable no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };

    public sealed record JournalEntryLineBody(
        Guid AccountPublicId,
        Guid? CostCenterPublicId,
        Guid? PartyPublicId,
        [Required(ErrorMessage = "El código de moneda es obligatorio.")][StringLength(3, MinimumLength = 3)] string CurrencyCode,
        decimal DebitAmount,
        decimal CreditAmount,
        [MaxLength(500)] string? Description = null);

    public sealed record PostJournalEntryBody(
        Guid VoucherTypePublicId,
        Guid AccountingPeriodPublicId,
        DateOnly EntryDate,
        [Required(ErrorMessage = "La descripción es obligatoria.")][MaxLength(500)] string Description,
        [Required(ErrorMessage = "El asiento debe tener al menos una línea.")]
        [MinLength(1, ErrorMessage = "El asiento debe tener al menos una línea.")]
        [MaxLength(1000, ErrorMessage = "El asiento admite hasta 1000 líneas.")]
        IReadOnlyList<JournalEntryLineBody> Lines,
        [MaxLength(100)] string? SourceModule = null,
        [MaxLength(200)] string? SourceReference = null,
        long? SequenceNumber = null);

    public sealed record ReverseJournalEntryBody(
        DateOnly EntryDate,
        [Required(ErrorMessage = "La descripción es obligatoria.")][MaxLength(500)] string Description);

    /// <summary>Guardar un borrador: puede quedar desbalanceado; sin consecutivo, se asigna al contabilizar.</summary>
    public sealed record SaveJournalEntryDraftBody(
        Guid VoucherTypePublicId,
        Guid AccountingPeriodPublicId,
        DateOnly EntryDate,
        [Required(ErrorMessage = "La descripción es obligatoria.")][MaxLength(500)] string Description,
        [Required(ErrorMessage = "El borrador debe tener al menos una línea.")]
        [MinLength(1, ErrorMessage = "El borrador debe tener al menos una línea.")]
        [MaxLength(1000, ErrorMessage = "El borrador admite hasta 1000 líneas.")]
        IReadOnlyList<JournalEntryLineBody> Lines,
        [MaxLength(100)] string? SourceModule = null,
        [MaxLength(200)] string? SourceReference = null);

    /// <summary>Contabilizar un borrador: el consecutivo solo viene con numeración manual.</summary>
    public sealed record PostJournalEntryDraftBody(long? SequenceNumber = null);

    private sealed class ReferenceNotFoundException(string referenceKind) : Exception
    {
        public string ReferenceKind { get; } = referenceKind;
    }

    [HttpPost]
    public async Task<ActionResult<JournalEntryResult>> Post([FromBody] PostJournalEntryBody body, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        try
        {
            var (voucherType, period, lines) = await ResolveEntryBodyAsync(
                companyId, body.VoucherTypePublicId, body.AccountingPeriodPublicId, body.Lines, cancellationToken);

            var request = new PostJournalEntryRequest(
                companyId,
                voucherType.Id,
                period.Id,
                body.EntryDate,
                body.Description,
                PostedByFromToken(),
                lines,
                body.SourceModule,
                body.SourceReference,
                body.SequenceNumber);

            var result = await postJournalEntry.PostAsync(request, cancellationToken);
            return Created(string.Empty, result);
        }
        catch (ReferenceNotFoundException ex)
        {
            return NotFoundProblem(ex.ReferenceKind);
        }
    }

    [HttpPost("drafts")]
    public async Task<ActionResult<JournalEntryResult>> CreateDraft(
        [FromBody] SaveJournalEntryDraftBody body, CancellationToken cancellationToken)
    {
        try
        {
            var request = await ResolveDraftBodyAsync(body, cancellationToken);
            var result = await journalEntryDrafts.CreateAsync(request, cancellationToken);
            return Created(string.Empty, result);
        }
        catch (ReferenceNotFoundException ex)
        {
            return NotFoundProblem(ex.ReferenceKind);
        }
    }

    [HttpPut("drafts/{publicId:guid}")]
    public async Task<ActionResult<JournalEntryResult>> UpdateDraft(
        Guid publicId, [FromBody] SaveJournalEntryDraftBody body, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var existing = await journalEntries.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (existing is null)
            return NotFoundProblem();

        try
        {
            var draft = await ResolveDraftBodyAsync(body, cancellationToken);
            var result = await journalEntryDrafts.UpdateAsync(
                new UpdateJournalEntryDraftRequest(companyId, existing.Id, draft), cancellationToken);
            return Ok(result);
        }
        catch (ReferenceNotFoundException ex)
        {
            return NotFoundProblem(ex.ReferenceKind);
        }
    }

    [HttpPost("{publicId:guid}/post")]
    public async Task<ActionResult<JournalEntryResult>> PostDraft(
        Guid publicId, [FromBody] PostJournalEntryDraftBody? body, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var existing = await journalEntries.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (existing is null)
            return NotFoundProblem();

        var request = new PostJournalEntryDraftRequest(companyId, existing.Id, PostedByFromToken(), body?.SequenceNumber);
        var result = await journalEntryDrafts.PostAsync(request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{publicId:guid}/void")]
    public async Task<ActionResult<JournalEntryResult>> VoidDraft(Guid publicId, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var existing = await journalEntries.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (existing is null)
            return NotFoundProblem();

        var request = new VoidJournalEntryDraftRequest(companyId, existing.Id, PostedByFromToken());
        var result = await journalEntryDrafts.VoidAsync(request, cancellationToken);
        return Ok(result);
    }

    private async Task<SaveJournalEntryDraftRequest> ResolveDraftBodyAsync(
        SaveJournalEntryDraftBody body, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;
        var (voucherType, period, lines) = await ResolveEntryBodyAsync(
            companyId, body.VoucherTypePublicId, body.AccountingPeriodPublicId, body.Lines, cancellationToken);

        return new SaveJournalEntryDraftRequest(
            companyId,
            voucherType.Id,
            period.Id,
            body.EntryDate,
            body.Description,
            PostedByFromToken(),
            lines,
            body.SourceModule,
            body.SourceReference);
    }

    private async Task<(VoucherType VoucherType, AccountingPeriod Period, IReadOnlyList<JournalEntryLineRequest> Lines)>
        ResolveEntryBodyAsync(
            long companyId, Guid voucherTypePublicId, Guid accountingPeriodPublicId,
            IReadOnlyList<JournalEntryLineBody> lines, CancellationToken cancellationToken)
    {
        var voucherType = await voucherTypes.FindByPublicIdAsync(companyId, voucherTypePublicId, cancellationToken)
            ?? throw new ReferenceNotFoundException("VoucherType");

        var period = await accountingPeriods.FindByPublicIdAsync(companyId, accountingPeriodPublicId, cancellationToken)
            ?? throw new ReferenceNotFoundException("AccountingPeriod");

        var resolvedLines = await ResolveLinesAsync(companyId, lines, cancellationToken);
        return (voucherType, period, resolvedLines);
    }

    [HttpPost("{publicId:guid}/reversal")]
    public async Task<ActionResult<JournalEntryResult>> Reverse(Guid publicId, [FromBody] ReverseJournalEntryBody body, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var original = await journalEntries.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (original is null)
            return NotFoundProblem(nameof(JournalEntryResult));

        var request = new ReverseJournalEntryRequest(companyId, original.Id, body.EntryDate, body.Description, PostedByFromToken());
        var result = await reverseJournalEntry.ReverseAsync(request, cancellationToken);
        return Created(string.Empty, result);
    }

    private async Task<IReadOnlyList<JournalEntryLineRequest>> ResolveLinesAsync(
        long companyId, IReadOnlyList<JournalEntryLineBody> lines, CancellationToken cancellationToken)
    {
        var accountIds = lines.Select(l => l.AccountPublicId).Distinct().ToList();
        var costCenterIds = lines.Where(l => l.CostCenterPublicId is not null).Select(l => l.CostCenterPublicId!.Value).Distinct().ToList();
        var partyIds = lines.Where(l => l.PartyPublicId is not null).Select(l => l.PartyPublicId!.Value).Distinct().ToList();
        var currencyCodes = lines.Select(l => CurrencyCodes.Normalize(l.CurrencyCode)).Distinct().ToList();

        var accountsById = (await accounts.FindManyByPublicIdAsync(companyId, accountIds, cancellationToken)).ToDictionary(a => a.PublicId);
        var costCentersById = costCenterIds.Count == 0
            ? []
            : (await costCenters.FindManyByPublicIdAsync(companyId, costCenterIds, cancellationToken)).ToDictionary(c => c.PublicId);
        var partiesById = partyIds.Count == 0
            ? []
            : (await parties.FindManyByPublicIdAsync(companyId, partyIds, cancellationToken)).ToDictionary(p => p.PublicId);
        var currenciesByCode = (await currencies.FindManyByCodeAsync(currencyCodes, cancellationToken)).ToDictionary(c => c.Code);

        var resolved = new List<JournalEntryLineRequest>(lines.Count);
        foreach (var line in lines)
        {
            if (!accountsById.TryGetValue(line.AccountPublicId, out var account))
                throw new ReferenceNotFoundException("Account");

            long? costCenterId = null;
            if (line.CostCenterPublicId is { } costCenterPublicId)
            {
                if (!costCentersById.TryGetValue(costCenterPublicId, out var costCenter))
                    throw new ReferenceNotFoundException("CostCenter");
                costCenterId = costCenter.Id;
            }

            long? partyId = null;
            if (line.PartyPublicId is { } partyPublicId)
            {
                if (!partiesById.TryGetValue(partyPublicId, out var party))
                    throw new ReferenceNotFoundException("Party");
                partyId = party.Id;
            }

            if (!currenciesByCode.TryGetValue(CurrencyCodes.Normalize(line.CurrencyCode), out var currency))
                throw new ReferenceNotFoundException("Currency");

            resolved.Add(new JournalEntryLineRequest(account.Id, costCenterId, partyId, currency.Id, line.DebitAmount, line.CreditAmount, line.Description));
        }

        return resolved;
    }

    private string PostedByFromToken() => User.FindFirstValue(JwtRegisteredClaimNames.Sub)!;

    private ObjectResult NotFoundProblem(string referenceKind) => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Referencia no encontrada",
        Detail = $"No se encontró \"{referenceKind}\" en la empresa activa."
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
