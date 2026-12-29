using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class PostJournalEntryService
{
    private readonly IJournalEntryRepository _journalEntries;
    private readonly IVoucherTypeRepository _voucherTypes;
    private readonly IAuditTrailWriter _auditTrail;
    private readonly ICurrentCompanyContext _currentCompany;
    private readonly JournalEntryPostingRules _rules;

    public PostJournalEntryService(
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

    public async Task<JournalEntryResult> PostAsync(PostJournalEntryRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(_currentCompany.Role, "Admin", "Accountant");

        // Antes de la idempotencia: ni siquiera reintentando el contenido exacto se puede suplantar al cierre.
        ReservedSourceModuleGuard.EnsureNotReserved(request.SourceModule);
        request = request with
        {
            SourceModule = ReservedSourceModuleGuard.Normalize(request.SourceModule),
            SourceReference = string.IsNullOrWhiteSpace(request.SourceReference) ? null : request.SourceReference.Trim()
        };

        if (!string.IsNullOrWhiteSpace(request.SourceReference))
        {
            var existing = await _journalEntries.FindBySourceAsync(
                request.CompanyId, request.SourceModule, request.SourceReference, cancellationToken);

            if (existing is not null)
            {
                if (!MatchesRequest(existing, request.EntryDate, request.Description, request.Lines))
                    throw new JournalEntryIdempotencyConflictException(request.SourceModule, request.SourceReference);

                return ToResult(existing);
            }
        }

        await _rules.EnsureSingleBaseCurrencyAsync(request.CompanyId, request.Lines, cancellationToken);
        await _rules.EnsurePeriodOpenForEntryAsync(
            request.CompanyId, request.AccountingPeriodId, request.EntryDate, cancellationToken);
        await _rules.EnsureLineReferencesAreUsableAsync(request.CompanyId, request.Lines, cancellationToken);
        await _rules.EnsureVoucherTypeIsActiveAsync(request.CompanyId, request.VoucherTypeId, cancellationToken);

        var entry = JournalEntry.Create(
            request.CompanyId, request.VoucherTypeId, request.AccountingPeriodId, request.EntryDate,
            request.Description, request.SourceModule, request.SourceReference);

        foreach (var line in request.Lines)
            entry.AddLine(line.AccountId, line.CostCenterId, line.PartyId, line.CurrencyId, line.DebitAmount, line.CreditAmount, line.Description);

        _auditTrail.Record(AuditOperation.JournalEntryPosted, request.CompanyId, request.PostedBy, entry, DateTimeOffset.UtcNow);

        await JournalEntryPoster.PostAsync(_journalEntries, _voucherTypes, entry, request.SequenceNumber, request.PostedBy, cancellationToken);

        return ToResult(entry);
    }

    /// <summary>El contenido ya registrado con una referencia de origen es el mismo que se reintenta registrar.</summary>
    internal static bool MatchesRequest(
        JournalEntry existing, DateOnly entryDate, string description, IReadOnlyList<JournalEntryLineRequest> lines)
    {
        if (existing.EntryDate != entryDate || existing.Description != description)
            return false;
        if (existing.Lines.Count != lines.Count)
            return false;

        for (var i = 0; i < existing.Lines.Count; i++)
        {
            var existingLine = existing.Lines[i];
            var requestLine = lines[i];
            if (existingLine.AccountId != requestLine.AccountId
                || existingLine.CostCenterId != requestLine.CostCenterId
                || existingLine.PartyId != requestLine.PartyId
                || existingLine.CurrencyId != requestLine.CurrencyId
                || existingLine.DebitAmount != requestLine.DebitAmount
                || existingLine.CreditAmount != requestLine.CreditAmount)
                return false;
        }

        return true;
    }

    internal static JournalEntryResult ToResult(JournalEntry entry) =>
        new(entry.PublicId, entry.SequenceNumber, entry.Status.ToString(), entry.PostedAt);
}
