using Accounting.Domain;

namespace Accounting.Models;

/// <summary>
/// Lo que el cierre de un ejercicio necesita leer con los períodos del año ya bloqueados: los períodos (con
/// seguimiento, para cerrar el último), cuáles tienen borradores, si el año ya está cerrado y los saldos de
/// resultados del año.
/// </summary>
public sealed record FiscalYearState(
    IReadOnlyList<AccountingPeriod> Periods,
    IReadOnlySet<long> PeriodIdsWithDrafts,
    bool AlreadyClosed,
    IReadOnlyList<ProfitAndLossBalance> Balances,
    int? PriorUnclosedYear = null,
    bool HasPriorPeriods = false);

/// <summary>
/// Lo que el cierre escribe: el registro del cierre y las pólizas en borrador. El repositorio reserva para cada
/// póliza el siguiente número del tipo de comprobante y llama a <see cref="OnSequenceReserved"/> para numerarla y
/// contabilizarla.
/// </summary>
public sealed record FiscalYearClosePlan(
    FiscalYearClosing Closing,
    long VoucherTypeId,
    IReadOnlyList<JournalEntry> Entries,
    Action<JournalEntry, long> OnSequenceReserved);

public sealed record FiscalYearClosingListItem(
    Guid PublicId,
    int Year,
    Guid RetainedEarningsAccountPublicId,
    string RetainedEarningsAccountCode,
    Guid AccountingPeriodPublicId,
    DateTimeOffset ClosedAt,
    string ClosedBy,
    IReadOnlyList<Guid> JournalEntryPublicIds);
