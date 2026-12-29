using Accounting.Domain.Enums;

namespace Accounting.Services;

/// <summary>Se intenta editar, contabilizar o descartar un asiento que ya no está en borrador.</summary>
public sealed class JournalEntryNotDraftException : Exception
{
    public JournalEntryStatus Status { get; }

    public JournalEntryNotDraftException(JournalEntryStatus status)
        : base($"Journal entry is {status}, not Draft; only a draft can be edited, posted or voided.")
    {
        Status = status;
    }
}

public sealed class AccountingPeriodClosedException : Exception
{
    public long AccountingPeriodId { get; }

    public AccountingPeriodClosedException(long accountingPeriodId)
        : base($"Accounting period {accountingPeriodId} is closed.")
    {
        AccountingPeriodId = accountingPeriodId;
    }
}

public sealed class AccountingPeriodHasDraftEntriesException : Exception
{
    public long AccountingPeriodId { get; }

    public AccountingPeriodHasDraftEntriesException(long accountingPeriodId)
        : base($"Accounting period {accountingPeriodId} has draft journal entries; post or void them before closing.")
    {
        AccountingPeriodId = accountingPeriodId;
    }
}

public sealed class JournalEntryLineReferenceNotFoundException : Exception
{
    public string ReferenceKind { get; }
    public long CompanyId { get; }
    public long ReferenceId { get; }

    public JournalEntryLineReferenceNotFoundException(string referenceKind, long companyId, long referenceId)
        : base($"{referenceKind} {referenceId} was not found for company {companyId}.")
    {
        ReferenceKind = referenceKind;
        CompanyId = companyId;
        ReferenceId = referenceId;
    }
}

public sealed class AccountDoesNotAllowPostingException : Exception
{
    public long AccountId { get; }

    public AccountDoesNotAllowPostingException(long accountId)
        : base($"Account {accountId} does not allow posting.")
    {
        AccountId = accountId;
    }
}

public sealed class JournalEntryIdempotencyConflictException : Exception
{
    public string? SourceModule { get; }
    public string SourceReference { get; }

    public JournalEntryIdempotencyConflictException(string? sourceModule, string sourceReference)
        : base($"A journal entry with source '{sourceModule}:{sourceReference}' already exists with different content.")
    {
        SourceModule = sourceModule;
        SourceReference = sourceReference;
    }
}

internal static class RoleGuard
{
    public static void Require(string currentRole, params string[] allowedRoles)
    {
        if (!allowedRoles.Contains(currentRole))
            throw new InsufficientRoleException(currentRole, allowedRoles);
    }
}

public sealed class InsufficientRoleException : Exception
{
    public string CurrentRole { get; }
    public IReadOnlyList<string> AllowedRoles { get; }

    public InsufficientRoleException(string currentRole, IReadOnlyList<string> allowedRoles)
        : base($"Role '{currentRole}' is not allowed; requires one of: {string.Join(", ", allowedRoles)}.")
    {
        CurrentRole = currentRole;
        AllowedRoles = allowedRoles;
    }
}

public sealed class SelfApprovalNotAllowedException : Exception
{
    public SelfApprovalNotAllowedException()
        : base("A user cannot resolve their own period reopen request.")
    {
    }
}

public sealed class JournalEntryAlreadyReversedException : Exception
{
    public long JournalEntryId { get; }

    public JournalEntryAlreadyReversedException(long journalEntryId)
        : base($"Journal entry {journalEntryId} was already reversed.")
    {
        JournalEntryId = journalEntryId;
    }
}

public sealed class JournalEntrySequenceConflictException : Exception
{
    public long CompanyId { get; }
    public long VoucherTypeId { get; }
    public long SequenceNumber { get; }

    public JournalEntrySequenceConflictException(long companyId, long voucherTypeId, long sequenceNumber)
        : base($"Sequence number {sequenceNumber} is already used for voucher type {voucherTypeId} in company {companyId}.")
    {
        CompanyId = companyId;
        VoucherTypeId = voucherTypeId;
        SequenceNumber = sequenceNumber;
    }
}

public sealed class AccountCodeAlreadyExistsException : Exception
{
    public string Code { get; }

    public AccountCodeAlreadyExistsException(string code)
        : base($"An account with code '{code}' already exists in the company.")
    {
        Code = code;
    }
}

public sealed class ParentAccountNotFoundException : Exception
{
    public Guid ParentPublicId { get; }

    public ParentAccountNotFoundException(Guid parentPublicId)
        : base($"Parent account {parentPublicId} was not found in the company.")
    {
        ParentPublicId = parentPublicId;
    }
}

public sealed class ParentAccountAllowsPostingException : Exception
{
    public Guid ParentPublicId { get; }

    public ParentAccountAllowsPostingException(Guid parentPublicId)
        : base($"Parent account {parentPublicId} allows posting; only grouping accounts can have children.")
    {
        ParentPublicId = parentPublicId;
    }
}

public enum MasterDataKind
{
    CostCenter,
    Party,
    VoucherType
}

public sealed class MasterDataCodeAlreadyExistsException : Exception
{
    public MasterDataKind Kind { get; }
    public string Code { get; }

    public MasterDataCodeAlreadyExistsException(MasterDataKind kind, string code)
        : base($"A {kind} with code '{code}' already exists in the company.")
    {
        Kind = kind;
        Code = code;
    }
}

public sealed class AccountingPeriodOverlapException : Exception
{
    public AccountingPeriodOverlapException(DateOnly startDate, DateOnly endDate)
        : base($"The period {startDate:yyyy-MM-dd}..{endDate:yyyy-MM-dd} overlaps another period of the company.")
    {
    }
}

public sealed class AccountingPeriodNameAlreadyExistsException : Exception
{
    public string Name { get; }

    public AccountingPeriodNameAlreadyExistsException(string name)
        : base($"An accounting period named '{name}' already exists in the company.")
    {
        Name = name;
    }
}

public enum OpeningBalanceReference
{
    AccountingPeriod,
    Account,
    Currency
}

public sealed class OpeningBalanceReferenceNotFoundException : Exception
{
    public OpeningBalanceReference Reference { get; }

    public OpeningBalanceReferenceNotFoundException(OpeningBalanceReference reference)
        : base($"Opening balance reference '{reference}' was not found.")
    {
        Reference = reference;
    }
}

public sealed class OpeningBalancePeriodClosedException : Exception
{
    public long AccountingPeriodId { get; }

    public OpeningBalancePeriodClosedException(long accountingPeriodId)
        : base($"Accounting period {accountingPeriodId} is closed; opening balances require an open period.")
    {
        AccountingPeriodId = accountingPeriodId;
    }
}

/// <summary>La empresa ya tiene apertura: se carga una sola vez y el resto se arrastra de período en período.</summary>
public sealed class CompanyOpeningAlreadyLoadedException : Exception
{
    public CompanyOpeningAlreadyLoadedException(long companyId)
        : base($"Company {companyId} already has its opening balances loaded.")
    {
    }
}

public enum FiscalYearClosingReference
{
    RetainedEarningsAccount,
    VoucherType
}

public sealed class FiscalYearClosingReferenceNotFoundException : Exception
{
    public FiscalYearClosingReference Reference { get; }

    public FiscalYearClosingReferenceNotFoundException(FiscalYearClosingReference reference)
        : base($"Fiscal year closing reference '{reference}' was not found.")
    {
        Reference = reference;
    }
}

/// <summary>La cuenta de utilidad acumulada debe ser de capital y admitir movimientos.</summary>
public sealed class RetainedEarningsAccountInvalidException : Exception
{
    public RetainedEarningsAccountInvalidException(long accountId)
        : base($"Account {accountId} must be an equity account that allows posting to receive the fiscal year result.")
    {
    }
}

/// <summary>Las pólizas de cierre se numeran solas: el tipo de comprobante debe tener numeración automática.</summary>
public sealed class FiscalYearClosingVoucherTypeNotAutomaticException : Exception
{
    public FiscalYearClosingVoucherTypeNotAutomaticException(long voucherTypeId)
        : base($"Voucher type {voucherTypeId} must use automatic numbering for fiscal year closing entries.")
    {
    }
}

public sealed class FiscalYearAlreadyClosedException : Exception
{
    public int Year { get; }

    public FiscalYearAlreadyClosedException(int year)
        : base($"Fiscal year {year} is already closed.")
    {
        Year = year;
    }
}

/// <summary>Un período que cruza el cambio de año no pertenece a un solo ejercicio.</summary>
public sealed class FiscalYearPeriodCrossesYearException : Exception
{
    public string PeriodName { get; }

    public FiscalYearPeriodCrossesYearException(string periodName, int year)
        : base($"Accounting period '{periodName}' crosses the boundary of fiscal year {year}.")
    {
        PeriodName = periodName;
    }
}

/// <summary>No hay un período que termine el 31 de diciembre para contabilizar las pólizas de cierre.</summary>
public sealed class FiscalYearWithoutClosingPeriodException : Exception
{
    public FiscalYearWithoutClosingPeriodException(int year)
        : base($"Fiscal year {year} has no accounting period ending on December 31.")
    {
    }
}

/// <summary>El período que termina el 31 de diciembre ya está cerrado: las pólizas de cierre no tienen dónde ir.</summary>
public sealed class FiscalYearClosingPeriodClosedException : Exception
{
    public FiscalYearClosingPeriodClosedException(long accountingPeriodId)
        : base($"Accounting period {accountingPeriodId}, which ends the fiscal year, is already closed.")
    {
    }
}

/// <summary>Todos los períodos del año, salvo el último, deben estar cerrados antes de cerrar el ejercicio.</summary>
public sealed class FiscalYearHasOpenPeriodsException : Exception
{
    public IReadOnlyList<string> PeriodNames { get; }

    public FiscalYearHasOpenPeriodsException(IReadOnlyList<string> periodNames)
        : base($"Fiscal year still has open accounting periods: {string.Join(", ", periodNames)}.")
    {
        PeriodNames = periodNames;
    }
}

/// <summary>El período cae en un ejercicio cerrado: no se reabre ni se crea otro dentro de ese año.</summary>
public sealed class PeriodInClosedFiscalYearException : Exception
{
    public int Year { get; }

    public PeriodInClosedFiscalYearException(int year)
        : base($"Fiscal year {year} is closed; its periods cannot be reopened or created.")
    {
        Year = year;
    }
}

/// <summary>
/// El asiento o la apertura viene en una moneda distinta de la moneda base única de la empresa
/// (MX → MXN, CO → COP). No hay conversión: se rechaza tal cual.
/// </summary>
public sealed class CurrencyNotBaseCurrencyException : Exception
{
    public string CurrencyCode { get; }
    public string BaseCurrencyCode { get; }

    public CurrencyNotBaseCurrencyException(string currencyCode, string baseCurrencyCode)
        : base($"La moneda '{currencyCode}' no es la moneda base de la empresa ('{baseCurrencyCode}'): " +
               "cada empresa contabiliza solo en su moneda base.")
    {
        CurrencyCode = currencyCode;
        BaseCurrencyCode = baseCurrencyCode;
    }
}

/// <summary>La moneda base de la empresa no existe en el catálogo de monedas: no se puede contabilizar.</summary>
public sealed class BaseCurrencyNotConfiguredException : Exception
{
    public string BaseCurrencyCode { get; }

    public BaseCurrencyNotConfiguredException(string baseCurrencyCode)
        : base($"La moneda base '{baseCurrencyCode}' de la empresa no está en el catálogo de monedas.")
    {
        BaseCurrencyCode = baseCurrencyCode;
    }
}

/// <summary>La moneda está inactiva en el catálogo: no se contabiliza en ella aunque sea la base.</summary>
public sealed class CurrencyInactiveException : Exception
{
    public string CurrencyCode { get; }

    public CurrencyInactiveException(string currencyCode)
        : base($"La moneda '{currencyCode}' está inactiva en el catálogo y no admite registros.")
    {
        CurrencyCode = currencyCode;
    }
}

/// <summary>Un importe trae más decimales de los que admite su moneda (p. ej. 100.001 en MXN, que admite 2).</summary>
public sealed class AmountExceedsCurrencyDecimalsException : Exception
{
    public string CurrencyCode { get; }
    public int DecimalPlaces { get; }
    public decimal Amount { get; }

    public AmountExceedsCurrencyDecimalsException(string currencyCode, int decimalPlaces, decimal amount)
        : base($"El importe {amount} tiene más decimales de los que admite la moneda '{currencyCode}' ({decimalPlaces}).")
    {
        CurrencyCode = currencyCode;
        DecimalPlaces = decimalPlaces;
        Amount = amount;
    }
}

/// <summary>El asiento manual intenta usar un módulo de origen reservado al sistema (el cierre de ejercicio).</summary>
public sealed class ReservedSourceModuleException : Exception
{
    public string SourceModule { get; }

    public ReservedSourceModuleException(string sourceModule)
        : base($"El módulo de origen '{sourceModule}' está reservado al sistema y no se puede usar en un asiento manual.")
    {
        SourceModule = sourceModule;
    }
}

/// <summary>Se intenta cerrar un ejercicio habiendo uno anterior con períodos y sin cerrar: el cierre va en orden.</summary>
public sealed class FiscalYearPriorYearNotClosedException : Exception
{
    public int Year { get; }
    public int PriorYear { get; }

    public FiscalYearPriorYearNotClosedException(int year, int priorYear)
        : base($"No se puede cerrar el ejercicio {year} porque el ejercicio {priorYear} aún no está cerrado.")
    {
        Year = year;
        PriorYear = priorYear;
    }
}

/// <summary>Los períodos del ejercicio no cubren el año sin huecos: hay fechas sin período donde contabilizar.</summary>
public sealed class FiscalYearPeriodCoverageGapException : Exception
{
    public int Year { get; }
    public DateOnly GapStart { get; }
    public DateOnly GapEnd { get; }

    public FiscalYearPeriodCoverageGapException(int year, DateOnly gapStart, DateOnly gapEnd)
        : base($"Los períodos del ejercicio {year} no cubren del {gapStart:yyyy-MM-dd} al {gapEnd:yyyy-MM-dd}.")
    {
        Year = year;
        GapStart = gapStart;
        GapEnd = gapEnd;
    }
}

/// <summary>Se intenta cerrar un período habiendo períodos anteriores abiertos: el cierre va en orden.</summary>
public sealed class PeriodCloseOutOfOrderException : Exception
{
    public IReadOnlyList<string> EarlierOpenPeriodNames { get; }

    public PeriodCloseOutOfOrderException(IReadOnlyList<string> earlierOpenPeriodNames)
        : base($"No se puede cerrar este período porque hay períodos anteriores abiertos: {string.Join(", ", earlierOpenPeriodNames)}.")
    {
        EarlierOpenPeriodNames = earlierOpenPeriodNames;
    }
}

/// <summary>Asiento fechado en o antes del fin de un período ya cerrado: no se retrodata tras un cierre.</summary>
public sealed class EntryBackdatedAfterClosedPeriodException : Exception
{
    public DateOnly EntryDate { get; }

    public EntryBackdatedAfterClosedPeriodException(DateOnly entryDate)
        : base($"No se puede registrar un asiento con fecha {entryDate:yyyy-MM-dd} porque ya hay un período cerrado que termina en o después de esa fecha.")
    {
        EntryDate = entryDate;
    }
}

/// <summary>Período nuevo creado hacia atrás, antes de un período ya cerrado.</summary>
public sealed class BackdatedAccountingPeriodException : Exception
{
    public BackdatedAccountingPeriodException(DateOnly startDate, DateOnly endDate)
        : base($"No se puede crear el período {startDate:yyyy-MM-dd}..{endDate:yyyy-MM-dd} porque ya hay un período cerrado posterior.")
    {
    }
}

/// <summary>La apertura solo se carga o corrige antes de contabilizar el primer asiento.</summary>
public sealed class OpeningAfterPostingException : Exception
{
    public OpeningAfterPostingException()
        : base("La apertura solo se puede cargar o corregir antes de contabilizar el primer asiento.")
    {
    }
}

/// <summary>Se intenta corregir una apertura que la empresa aún no ha cargado.</summary>
public sealed class OpeningNotLoadedException : Exception
{
    public OpeningNotLoadedException()
        : base("La empresa aún no tiene apertura cargada; primero cárgala y después podrás corregirla.")
    {
    }
}

/// <summary>Una cuenta, centro de costo, tercero o tipo de comprobante inactivo no recibe movimientos nuevos.</summary>
public sealed class InactivePostingReferenceException(string kind, string code)
    : Exception($"{kind} «{code}» no admite movimientos nuevos porque está fuera de uso.");

/// <summary>La cuenta exige un centro de costo o un tercero que el movimiento no trae.</summary>
public sealed class AccountRequiresDimensionException(string accountCode, string dimension)
    : Exception($"La cuenta «{accountCode}» exige {dimension} en cada movimiento.");

/// <summary>La exportación supera el límite de filas: se pide acotar los filtros en vez de truncar en silencio.</summary>
public sealed class ExportTooLargeException(int totalRows, int maxRows)
    : ArgumentException(
        $"La exportación tiene {totalRows} filas y el límite es {maxRows}. Acota el período, el rango de fechas o los filtros e intenta de nuevo.")
{
    public int TotalRows { get; } = totalRows;
    public int MaxRows { get; } = maxRows;
}


/// <summary>
/// El maestro no se puede desactivar (o cambiar su estructura) porque rompería referencias vivas:
/// borradores que lo usan, subcuentas activas o movimientos ya registrados. El mensaje dice qué lo impide.
/// </summary>
public sealed class MasterDataInUseException(string detail) : Exception(detail);

/// <summary>El maestro indicado no existe en la empresa activa (editar/desactivar sobre un id ajeno o borrado).</summary>
public sealed class MasterDataNotFoundException(MasterDataKind? kind) : Exception("Master data was not found in the company.")
{
    /// <summary>Null cuando es una cuenta del PUC, que no es un maestro simple.</summary>
    public MasterDataKind? Kind { get; } = kind;
}
