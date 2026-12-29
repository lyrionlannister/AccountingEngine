using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Borrador de comprobante: se guarda sin contabilizar, se edita reemplazando cabecera y líneas, se
/// contabiliza cuando cuadra o se descarta (anulado, no borrado, para que quede en auditoría). Solo
/// <c>Admin</c> y <c>Accountant</c> escriben, igual que en el alta directa. Al guardar se exige lo que no
/// puede quedar mal ni en borrador (referencias de la empresa, una sola moneda y que sea la base, período
/// abierto con la fecha dentro); el cuadre, las referencias activas y las dimensiones que exige cada cuenta
/// se exigen al contabilizar, con las mismas reglas del alta directa (<see cref="JournalEntryPostingRules"/>),
/// porque entre guardar y contabilizar algo pudo desactivarse o el período cerrarse. El consecutivo se
/// asigna al contabilizar, nunca al guardar. Listar borradores es la lista de comprobantes con estado Draft.
/// </summary>
public sealed class JournalEntryDraftsService
{
    private readonly IJournalEntryRepository _journalEntries;
    private readonly IVoucherTypeRepository _voucherTypes;
    private readonly IAuditTrailWriter _auditTrail;
    private readonly ICurrentCompanyContext _currentCompany;
    private readonly JournalEntryPostingRules _rules;

    public JournalEntryDraftsService(
        IJournalEntryRepository journalEntries,
        IAccountingPeriodRepository periods,
        IVoucherTypeRepository voucherTypes,
        IAccountRepository accounts,
        ICostCenterRepository costCenters,
        IPartyRepository parties,
        ICurrencyRepository currencies,
        IAuditTrailWriter auditTrail,
        ICurrentCompanyContext currentCompany)
    {
        _journalEntries = journalEntries;
        _voucherTypes = voucherTypes;
        _auditTrail = auditTrail;
        _currentCompany = currentCompany;
        _rules = new JournalEntryPostingRules(periods, voucherTypes, accounts, costCenters, parties, currencies, currentCompany);
    }

    public async Task<JournalEntryResult> CreateAsync(SaveJournalEntryDraftRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");
        request = Normalize(request);

        // Idempotencia por referencia de origen, igual que el alta directa: reintentar el mismo guardado
        // devuelve el borrador ya creado; la misma referencia con otro contenido es conflicto (para cambiar
        // un borrador se edita, no se crea otro con su referencia).
        if (!string.IsNullOrWhiteSpace(request.SourceReference))
        {
            var existing = await _journalEntries.FindBySourceAsync(
                request.CompanyId, request.SourceModule, request.SourceReference, cancellationToken);
            if (existing is not null)
            {
                if (!PostJournalEntryService.MatchesRequest(existing, request.EntryDate, request.Description, request.Lines))
                    throw new JournalEntryIdempotencyConflictException(request.SourceModule, request.SourceReference);
                return PostJournalEntryService.ToResult(existing);
            }
        }

        await ValidateDraftContentAsync(request, cancellationToken);

        var entry = JournalEntry.Create(
            request.CompanyId, request.VoucherTypeId, request.AccountingPeriodId, request.EntryDate,
            request.Description, request.SourceModule, request.SourceReference);
        AddLines(entry, request.Lines);

        _auditTrail.Record(AuditOperation.JournalEntryDraftCreated, request.CompanyId, request.Actor, entry, DateTimeOffset.UtcNow);
        await _journalEntries.AddDraftAsync(entry, cancellationToken);

        return PostJournalEntryService.ToResult(entry);
    }

    public async Task<JournalEntryResult> UpdateAsync(UpdateJournalEntryDraftRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");
        var draft = Normalize(request.Draft);

        var entry = await FindEditableDraftAsync(request.CompanyId, request.JournalEntryId, cancellationToken);

        // La referencia de origen no puede pisar la de otro asiento de la empresa.
        if (!string.IsNullOrWhiteSpace(draft.SourceReference))
        {
            var existing = await _journalEntries.FindBySourceAsync(
                draft.CompanyId, draft.SourceModule, draft.SourceReference, cancellationToken);
            if (existing is not null && existing.Id != entry.Id)
                throw new JournalEntryIdempotencyConflictException(draft.SourceModule, draft.SourceReference);
        }

        await ValidateDraftContentAsync(draft, cancellationToken);

        var removedLines = entry.ReplaceDraftContent(
            draft.VoucherTypeId, draft.AccountingPeriodId, draft.EntryDate, draft.Description,
            draft.SourceModule, draft.SourceReference);
        AddLines(entry, draft.Lines);

        _auditTrail.Record(AuditOperation.JournalEntryDraftUpdated, draft.CompanyId, draft.Actor, entry, DateTimeOffset.UtcNow);
        await _journalEntries.UpdateDraftAsync(entry, removedLines, cancellationToken);

        return PostJournalEntryService.ToResult(entry);
    }

    public async Task<JournalEntryResult> PostAsync(PostJournalEntryDraftRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");

        var entry = await _journalEntries.FindByIdAsync(request.CompanyId, request.JournalEntryId, cancellationToken)
            ?? throw new InvalidOperationException($"Journal entry {request.JournalEntryId} not found.");
        ReservedSourceModuleGuard.EnsureNotReserved(entry.SourceModule);

        // Reintento idempotente: contabilizar dos veces el mismo borrador devuelve el asiento ya contabilizado,
        // sin segundo consecutivo ni segunda auditoría. Un borrador descartado ya no se contabiliza.
        if (entry.Status == JournalEntryStatus.Posted)
            return PostJournalEntryService.ToResult(entry);
        if (entry.Status != JournalEntryStatus.Draft)
            throw new JournalEntryNotDraftException(entry.Status);

        var lines = entry.Lines
            .Select(l => new JournalEntryLineRequest(l.AccountId, l.CostCenterId, l.PartyId, l.CurrencyId, l.DebitAmount, l.CreditAmount, l.Description))
            .ToList();

        // Las mismas validaciones del alta directa, en el mismo orden, sobre el contenido guardado.
        await _rules.EnsureSingleBaseCurrencyAsync(request.CompanyId, lines, cancellationToken);
        await _rules.EnsurePeriodOpenForEntryAsync(
            request.CompanyId, entry.AccountingPeriodId, entry.EntryDate, cancellationToken);
        await _rules.EnsureLineReferencesAreUsableAsync(request.CompanyId, lines, cancellationToken);
        await _rules.EnsureVoucherTypeUsableAsync(request.CompanyId, entry.VoucherTypeId, cancellationToken);

        if (lines.Count < 2)
            throw new JournalEntryTooFewLinesException();
        if (lines.Sum(l => l.DebitAmount) != lines.Sum(l => l.CreditAmount))
            throw new JournalEntryNotBalancedException();

        _auditTrail.Record(AuditOperation.JournalEntryPosted, request.CompanyId, request.Actor, entry, DateTimeOffset.UtcNow);
        await JournalEntryPoster.PostExistingDraftAsync(
            _journalEntries, _voucherTypes, entry, request.SequenceNumber, request.Actor, cancellationToken);

        return PostJournalEntryService.ToResult(entry);
    }

    public async Task<JournalEntryResult> VoidAsync(VoidJournalEntryDraftRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");

        var entry = await _journalEntries.FindByIdAsync(request.CompanyId, request.JournalEntryId, cancellationToken)
            ?? throw new InvalidOperationException($"Journal entry {request.JournalEntryId} not found.");
        ReservedSourceModuleGuard.EnsureNotReserved(entry.SourceModule);

        // Descartar dos veces es idempotente; un contabilizado no se descarta (se reversa).
        if (entry.Status == JournalEntryStatus.Voided)
            return PostJournalEntryService.ToResult(entry);
        if (entry.Status != JournalEntryStatus.Draft)
            throw new JournalEntryNotDraftException(entry.Status);

        entry.Void();
        _auditTrail.Record(AuditOperation.JournalEntryDraftVoided, request.CompanyId, request.Actor, entry, DateTimeOffset.UtcNow);
        await _journalEntries.VoidDraftAsync(entry, cancellationToken);

        return PostJournalEntryService.ToResult(entry);
    }

    private async Task<JournalEntry> FindEditableDraftAsync(long companyId, long journalEntryId, CancellationToken cancellationToken)
    {
        var entry = await _journalEntries.FindByIdAsync(companyId, journalEntryId, cancellationToken)
            ?? throw new InvalidOperationException($"Journal entry {journalEntryId} not found.");
        ReservedSourceModuleGuard.EnsureNotReserved(entry.SourceModule);
        // Una reversa es el espejo de un asiento contabilizado: no se edita como borrador manual.
        if (entry.Status != JournalEntryStatus.Draft || entry.ReversalOfEntryId is not null)
            throw new JournalEntryNotDraftException(entry.Status);
        return entry;
    }

    private async Task ValidateDraftContentAsync(SaveJournalEntryDraftRequest request, CancellationToken cancellationToken)
    {
        if (request.Lines.Count == 0)
            throw new ArgumentException("A draft journal entry needs at least one line.", nameof(request));
        foreach (var line in request.Lines)
        {
            if (line.DebitAmount < 0 || line.CreditAmount < 0 || line.DebitAmount > 0 == line.CreditAmount > 0)
                throw new ArgumentException("Exactly one of debit or credit amount must be greater than zero.", nameof(request));
        }

        await _rules.EnsureSingleBaseCurrencyAsync(request.CompanyId, request.Lines, cancellationToken);
        await _rules.EnsurePeriodOpenForEntryAsync(
            request.CompanyId, request.AccountingPeriodId, request.EntryDate, cancellationToken);
        await _rules.EnsureLineReferencesExistAsync(request.CompanyId, request.Lines, cancellationToken);
        await _rules.EnsureVoucherTypeExistsAsync(request.CompanyId, request.VoucherTypeId, cancellationToken);
    }

    private static SaveJournalEntryDraftRequest Normalize(SaveJournalEntryDraftRequest request)
    {
        // Antes de la idempotencia: ni siquiera reintentando el contenido exacto se puede suplantar al cierre.
        ReservedSourceModuleGuard.EnsureNotReserved(request.SourceModule);
        return request with
        {
            SourceModule = ReservedSourceModuleGuard.Normalize(request.SourceModule),
            SourceReference = string.IsNullOrWhiteSpace(request.SourceReference) ? null : request.SourceReference.Trim()
        };
    }

    private static void AddLines(JournalEntry entry, IReadOnlyList<JournalEntryLineRequest> lines)
    {
        foreach (var line in lines)
            entry.AddLine(line.AccountId, line.CostCenterId, line.PartyId, line.CurrencyId, line.DebitAmount, line.CreditAmount, line.Description);
    }
}
