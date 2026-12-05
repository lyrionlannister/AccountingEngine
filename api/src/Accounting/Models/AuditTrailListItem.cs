using Accounting.Domain.Enums;

namespace Accounting.Models;

/// <summary>
/// Proyección de lectura de un evento de auditoría, con las referencias resueltas a sus PublicId.
/// Un recálculo de saldo no tiene PublicId propio: se identifica por cuenta + período.
/// </summary>
public sealed record AuditTrailListItem(
    Guid PublicId,
    AuditOperation Operation,
    string Actor,
    DateTimeOffset OccurredAt,
    string? Notes,
    Guid? JournalEntryPublicId,
    Guid? AccountingPeriodPublicId,
    Guid? PeriodReopenRequestPublicId,
    Guid? AccountPublicId);
