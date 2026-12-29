using System.Globalization;
using System.Text;
using Accounting.Domain.Enums;
using Accounting.Exports;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Exportaciones contables a Excel (.xlsx) y PDF, generadas en el servidor: balance de comprobación por
/// período, libro mayor por cuenta y rango, y lista de comprobantes con los mismos filtros de la pantalla.
/// Reusa las consultas existentes (que ya filtran por la empresa activa), así que un período o una cuenta de
/// otra empresa no existen para esta operación y el controlador responde 404. Lectura para cualquier rol de
/// la empresa. Sin dependencias nuevas: los escritores OpenXML/PDF son propios (<see cref="XlsxExportWriter"/>,
/// <see cref="PdfExportWriter"/>).
/// </summary>
public sealed class AccountingExportsService(
    AccountBalanceSnapshotsQueryService snapshotsQuery,
    AccountLedgerQueryService ledgerQuery,
    JournalEntriesQueryService journalEntriesQuery,
    IAccountingPeriodRepository accountingPeriods,
    ICurrentCompanyContext currentCompany,
    TimeProvider timeProvider)
{
    /// <summary>Tope de filas por archivo: acota memoria y tamaño; superarlo es error, nunca truncamiento.</summary>
    public const int MaxRows = 10_000;

    private bool IsColombia => string.Equals(currentCompany.CountryCode, "CO", StringComparison.OrdinalIgnoreCase);
    private string DebitLabel => IsColombia ? "Débito" : "Debe";
    private string CreditLabel => IsColombia ? "Crédito" : "Haber";
    private string EntriesLabel => IsColombia ? "Comprobantes" : "Pólizas";
    private string SequenceLabel => IsColombia ? "Consecutivo" : "Folio";

    public async Task<ExportFile?> ExportTrialBalanceAsync(
        long companyId, Guid periodPublicId, ExportFormat format, CancellationToken cancellationToken)
    {
        RequireReadRole();

        var period = await accountingPeriods.FindByPublicIdAsync(companyId, periodPublicId, cancellationToken);
        if (period is null)
            return null;

        var (items, totalItems, totals) = await snapshotsQuery.GetTrialBalanceAsync(
            companyId, period.Id, page: 1, pageSize: MaxRows + 1, cancellationToken);
        EnsureWithinLimit(totalItems);

        var title = IsColombia ? "Balance de comprobación" : "Balanza de comprobación";
        var rows = items.Select(line =>
        {
            var finalNet = line.OpeningDebit - line.OpeningCredit + line.DebitTotal - line.CreditTotal;
            return new ExportRow([
                ExportCell.OfText(line.AccountCode),
                ExportCell.OfText(line.AccountName),
                ExportCell.OfText(NatureLabel(line.Nature)),
                ExportCell.OfMoney(line.OpeningDebit),
                ExportCell.OfMoney(line.OpeningCredit),
                ExportCell.OfMoney(line.DebitTotal),
                ExportCell.OfMoney(line.CreditTotal),
                ExportCell.OfMoney(Math.Max(finalNet, 0m)),
                ExportCell.OfMoney(Math.Max(-finalNet, 0m))
            ]);
        }).ToList();

        var finalDebit = rows.Sum(r => r.Cells[7].Money!.Value);
        var finalCredit = rows.Sum(r => r.Cells[8].Money!.Value);
        rows.Add(new ExportRow([
            ExportCell.OfText(string.Empty),
            ExportCell.OfText("Totales del período"),
            ExportCell.OfText(string.Empty),
            ExportCell.OfMoney(totals.OpeningDebit),
            ExportCell.OfMoney(totals.OpeningCredit),
            ExportCell.OfMoney(totals.DebitTotal),
            ExportCell.OfMoney(totals.CreditTotal),
            ExportCell.OfMoney(finalDebit),
            ExportCell.OfMoney(finalCredit)
        ], IsTotal: true));

        var document = new ExportDocument(
            title,
            title,
            [
                $"Período: {period.Name} ({Iso(period.StartDate)} a {Iso(period.EndDate)})",
                $"Importes en {totals.CurrencyCode} · {items.Count} cuentas",
                GeneratedAt()
            ],
            [
                new ExportColumn(IsColombia ? "Código PUC" : "Código", 8),
                new ExportColumn("Cuenta", 30),
                new ExportColumn("Naturaleza", 10),
                new ExportColumn($"Saldo inicial {DebitLabel.ToLowerInvariant()}", 13, AlignRight: true),
                new ExportColumn($"Saldo inicial {CreditLabel.ToLowerInvariant()}", 13, AlignRight: true),
                new ExportColumn(DebitLabel, 13, AlignRight: true),
                new ExportColumn(CreditLabel, 13, AlignRight: true),
                new ExportColumn($"Saldo final {DebitLabel.ToLowerInvariant()}", 13, AlignRight: true),
                new ExportColumn($"Saldo final {CreditLabel.ToLowerInvariant()}", 13, AlignRight: true)
            ],
            rows,
            currentCompany.CountryCode);

        return Build(document, format, $"balance-comprobacion-{Slug(period.Name)}");
    }

    public async Task<ExportFile?> ExportAccountLedgerAsync(
        long companyId, Guid accountPublicId, DateOnly? from, DateOnly? to, ExportFormat format,
        CancellationToken cancellationToken)
    {
        RequireReadRole();

        var ledger = await ledgerQuery.GetAsync(
            companyId, accountPublicId, from, to, page: 1, pageSize: MaxRows + 1, cancellationToken);
        if (ledger is null)
            return null;
        EnsureWithinLimit(ledger.TotalItems);

        var rows = ledger.Items.Select(movement => new ExportRow([
            ExportCell.OfDate(movement.EntryDate),
            ExportCell.OfText(movement.SequenceNumber is null
                ? movement.VoucherTypeCode
                : $"{movement.VoucherTypeCode} {movement.SequenceNumber.Value}"),
            ExportCell.OfText(movement.PartyName is null
                ? string.Empty
                : movement.PartyCode is null ? movement.PartyName : $"{movement.PartyName} ({movement.PartyCode})"),
            ExportCell.OfText(movement.Description),
            ExportCell.OfMoney(movement.Debit),
            ExportCell.OfMoney(movement.Credit),
            ExportCell.OfMoney(movement.RunningBalance)
        ])).ToList();

        rows.Add(new ExportRow([
            ExportCell.OfText(string.Empty),
            ExportCell.OfText(string.Empty),
            ExportCell.OfText(string.Empty),
            ExportCell.OfText("Totales del rango"),
            ExportCell.OfMoney(ledger.Totals.DebitTotal),
            ExportCell.OfMoney(ledger.Totals.CreditTotal),
            ExportCell.OfMoney(ledger.Totals.ClosingBalance)
        ], IsTotal: true));

        var range = (from, to) switch
        {
            (not null, not null) => $"{Iso(from.Value)} a {Iso(to.Value)}",
            (not null, null) => $"desde {Iso(from.Value)}",
            (null, not null) => $"hasta {Iso(to.Value)}",
            _ => "todo el histórico"
        };

        var document = new ExportDocument(
            "Libro mayor",
            "Libro mayor",
            [
                $"Cuenta: {ledger.AccountCode} · {ledger.AccountName} (naturaleza {NatureLabel(ledger.Nature).ToLowerInvariant()})",
                $"Rango: {range} · importes en {ledger.Totals.CurrencyCode} · {ledger.TotalItems} movimientos",
                $"Saldo inicial: {ExportMoneyFormatter.Format(ledger.Totals.OpeningBalance, currentCompany.CountryCode)} · " +
                $"saldo final: {ExportMoneyFormatter.Format(ledger.Totals.ClosingBalance, currentCompany.CountryCode)}",
                GeneratedAt()
            ],
            [
                new ExportColumn("Fecha", 9),
                new ExportColumn(IsColombia ? "Comprobante" : "Póliza", 11),
                new ExportColumn("Tercero", 22),
                new ExportColumn("Descripción", 34),
                new ExportColumn(DebitLabel, 13, AlignRight: true),
                new ExportColumn(CreditLabel, 13, AlignRight: true),
                new ExportColumn("Saldo", 13, AlignRight: true)
            ],
            rows,
            currentCompany.CountryCode);

        return Build(document, format, $"libro-mayor-{Slug(ledger.AccountCode)}");
    }

    public async Task<ExportFile> ExportJournalEntriesAsync(
        long companyId, Guid? periodPublicId, Guid? voucherTypePublicId, JournalEntryStatus? status,
        DateOnly? from, DateOnly? to, Guid? accountPublicId, string? q, string? order, ExportFormat format,
        CancellationToken cancellationToken)
    {
        RequireReadRole();

        if (from is not null && to is not null && from.Value > to.Value)
            throw new ArgumentException("La fecha inicial del rango no puede ser posterior a la fecha final.", nameof(from));
        if (q is { Length: > 200 })
            throw new ArgumentException("El texto de búsqueda admite hasta 200 caracteres.", nameof(q));
        if (order is not null && order is not ("asc" or "desc"))
            throw new ArgumentException("El orden debe ser 'asc' o 'desc'.", nameof(order));

        var (items, totalItems) = await journalEntriesQuery.ListAsync(
            companyId, periodPublicId, voucherTypePublicId, status, from, to, accountPublicId, q,
            page: 1, pageSize: MaxRows + 1, cancellationToken);
        EnsureWithinLimit(totalItems);

        // La consulta ordena del más reciente al más antiguo, como la pantalla; "asc" lo invierte completo.
        var ordered = string.Equals(order, "asc", StringComparison.OrdinalIgnoreCase)
            ? items.OrderBy(e => e.EntryDate).ThenBy(e => e.SequenceNumber).ToList()
            : items;
        var rows = ordered.Select(entry => new ExportRow([
            ExportCell.OfDate(entry.EntryDate),
            ExportCell.OfText(entry.VoucherTypeCode),
            ExportCell.OfInteger(entry.SequenceNumber),
            ExportCell.OfText(entry.Description),
            ExportCell.OfText(StatusLabel(entry.Status)),
            ExportCell.OfText(entry.SourceModule),
            ExportCell.OfText(entry.SourceReference)
        ])).ToList();

        var document = new ExportDocument(
            EntriesLabel,
            EntriesLabel,
            [
                $"Importes en {currentCompany.BaseCurrencyCode} · {totalItems} {(IsColombia ? "comprobantes" : "pólizas")} con los filtros elegidos",
                GeneratedAt()
            ],
            [
                new ExportColumn("Fecha", 9),
                new ExportColumn("Tipo", 9),
                new ExportColumn(SequenceLabel, 11, AlignRight: true),
                new ExportColumn("Descripción", 44),
                new ExportColumn("Estado", 13),
                new ExportColumn("Módulo de origen", 15),
                new ExportColumn("Referencia de origen", 20)
            ],
            rows,
            currentCompany.CountryCode);

        return Build(document, format, IsColombia ? "comprobantes" : "polizas");
    }

    private void RequireReadRole() => RoleGuard.Require(currentCompany.Role, "Admin", "Accountant", "Viewer");

    private static void EnsureWithinLimit(int totalRows)
    {
        if (totalRows > MaxRows)
            throw new ExportTooLargeException(totalRows, MaxRows);
    }

    private ExportFile Build(ExportDocument document, ExportFormat format, string fileNameBase)
    {
        var stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        return format switch
        {
            ExportFormat.Pdf => new ExportFile(
                PdfExportWriter.Write(document), PdfExportWriter.ContentType, $"{fileNameBase}-{stamp}.pdf"),
            _ => new ExportFile(
                XlsxExportWriter.Write(document), XlsxExportWriter.ContentType, $"{fileNameBase}-{stamp}.xlsx")
        };
    }

    private string GeneratedAt() =>
        $"Generado el {timeProvider.GetUtcNow():yyyy-MM-dd HH:mm} UTC";

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string NatureLabel(string nature) => nature switch
    {
        nameof(AccountNature.Debit) => IsColombia ? "Débito" : "Deudora",
        nameof(AccountNature.Credit) => IsColombia ? "Crédito" : "Acreedora",
        _ => nature
    };

    private string StatusLabel(string status) => status switch
    {
        nameof(JournalEntryStatus.Draft) => "Borrador",
        nameof(JournalEntryStatus.Posted) => IsColombia ? "Contabilizado" : "Contabilizada",
        nameof(JournalEntryStatus.Voided) => IsColombia ? "Anulado" : "Anulada",
        _ => status
    };

    /// <summary>
    /// Nombre de archivo seguro: minúsculas ASCII, sin tildes ni separadores de ruta, acotado. Nunca lleva
    /// datos de otra empresa ni caracteres que rompan el encabezado Content-Disposition.
    /// </summary>
    internal static string Slug(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        var lastWasDash = true;
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
                lastWasDash = false;
            }
            else if (!lastWasDash)
            {
                builder.Append('-');
                lastWasDash = true;
            }

            if (builder.Length >= 40)
                break;
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "exportacion" : slug;
    }
}
