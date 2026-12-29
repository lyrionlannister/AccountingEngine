namespace Accounting.DTOs;

/// <summary>
/// Alta o reemplazo completo de un borrador de comprobante. A diferencia del alta que contabiliza de una vez,
/// el borrador puede quedar desbalanceado o con una sola línea: el cuadre y las referencias activas se exigen
/// al contabilizarlo. No lleva número de secuencia: el consecutivo se asigna al contabilizar.
/// </summary>
public sealed record SaveJournalEntryDraftRequest(
    long CompanyId,
    long VoucherTypeId,
    long AccountingPeriodId,
    DateOnly EntryDate,
    string Description,
    string Actor,
    IReadOnlyList<JournalEntryLineRequest> Lines,
    string? SourceModule = null,
    string? SourceReference = null);

public sealed record UpdateJournalEntryDraftRequest(
    long CompanyId,
    long JournalEntryId,
    SaveJournalEntryDraftRequest Draft);

/// <summary>Contabilizar un borrador existente. El consecutivo solo viene con numeración manual.</summary>
public sealed record PostJournalEntryDraftRequest(
    long CompanyId,
    long JournalEntryId,
    string Actor,
    long? SequenceNumber = null);

public sealed record VoidJournalEntryDraftRequest(
    long CompanyId,
    long JournalEntryId,
    string Actor);
