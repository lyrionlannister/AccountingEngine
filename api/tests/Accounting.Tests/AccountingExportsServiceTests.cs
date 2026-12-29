using System.IO.Compression;
using System.Text;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Exports;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

/// <summary>
/// Exportaciones Excel/PDF: firma y contenido de ambos formatos, terminología y moneda de Colombia,
/// aislamiento por empresa (período/cuenta ajenos = null, que el controlador vuelve 404), límite de filas
/// y nombres de archivo seguros.
/// </summary>
public class AccountingExportsServiceTests
{
    private sealed class Fixture
    {
        public FakeAccountBalanceSnapshotRepository Snapshots { get; } = new();
        public FakeAccountLedgerRepository Ledger { get; } = new();
        public FakeAccountRepository Accounts { get; } = new();
        public FakeAccountingPeriodRepository Periods { get; } = new();
        public FakeJournalEntryRepository Entries { get; } = new();

        public AccountingExportsService Build(string role = "Viewer", string countryCode = "CO")
        {
            var currentCompany = new FakeCurrentCompanyContext(companyId: 1, role: role, countryCode: countryCode);
            return new AccountingExportsService(
                new AccountBalanceSnapshotsQueryService(Snapshots, Periods, Accounts, currentCompany),
                new AccountLedgerQueryService(Ledger, Accounts, currentCompany),
                new JournalEntriesQueryService(
                    Entries, Periods, new FakeVoucherTypeRepository(), Accounts,
                    new FakeCostCenterRepository(), new FakePartyRepository(), new FakeCurrencyRepository()),
                Periods,
                currentCompany,
                TimeProvider.System);
        }
    }

    private static AccountingPeriod Period(long companyId = 1, string name = "Febrero 2027") =>
        AccountingPeriod.Create(companyId, name, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)).WithIds(5);

    private static Account Cash(long companyId = 1) =>
        Account.Create(companyId, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);

    private static string SheetXml(byte[] xlsx)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        var entry = zip.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static void AssertXlsxSignature(byte[] content)
    {
        // Firma ZIP local (PK\x03\x04): un .xlsx real, no un CSV renombrado.
        Assert.True(content.Take(4).SequenceEqual(new byte[] { 0x50, 0x4B, 0x03, 0x04 }));
        using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        Assert.NotNull(zip.GetEntry("xl/styles.xml"));
    }

    private static string PdfText(byte[] content)
    {
        Assert.StartsWith("%PDF-1.4", Encoding.Latin1.GetString(content.Take(8).ToArray()));
        Assert.Contains("%%EOF", Encoding.Latin1.GetString(content));
        return Encoding.Latin1.GetString(content);
    }

    [Fact]
    public async Task TrialBalance_Xlsx_HasZipSignatureColombiaTermsAndDecimalMoney()
    {
        var fixture = new Fixture();
        var period = Period();
        fixture.Periods.Periods.Add(period);
        fixture.Snapshots.TrialBalanceItems =
        [
            new TrialBalanceLine(Guid.NewGuid(), "110505", "Caja general", AccountNature.Debit, AccountType.Asset,
                OpeningDebit: 1000.50m, OpeningCredit: 0m, DebitTotal: 250000m, CreditTotal: 0m, CalculatedAt: null),
            new TrialBalanceLine(Guid.NewGuid(), "220505", "Proveedores nacionales", AccountNature.Credit, AccountType.Liability,
                OpeningDebit: 0m, OpeningCredit: 1000.50m, DebitTotal: 0m, CreditTotal: 250000m, CalculatedAt: null)
        ];
        fixture.Snapshots.TrialBalanceTotals = new TrialBalanceTotals(1000.50m, 1000.50m, 250000m, 250000m);

        var export = await fixture.Build().ExportTrialBalanceAsync(1, period.PublicId, ExportFormat.Xlsx, CancellationToken.None);

        Assert.NotNull(export);
        AssertXlsxSignature(export.Content);
        Assert.Equal(XlsxExportWriter.ContentType, export.ContentType);
        Assert.Matches(@"^balance-comprobacion-febrero-2027-\d{8}-\d{6}\.xlsx$", export.FileName);
        var sheet = SheetXml(export.Content);
        Assert.Contains("Balance de comprobación", sheet);
        Assert.Contains("Código PUC", sheet);
        Assert.Contains("Débito", sheet);
        Assert.Contains("COP", sheet);
        // El dinero va como número decimal en la celda, no como texto formateado.
        Assert.Contains("<v>251000.50</v>", sheet);
        Assert.Contains("Totales del período", sheet);
    }

    [Fact]
    public async Task TrialBalance_Pdf_HasPdfSignatureAndColombianMoneyFormat()
    {
        var fixture = new Fixture();
        var period = Period();
        fixture.Periods.Periods.Add(period);
        fixture.Snapshots.TrialBalanceItems =
        [
            new TrialBalanceLine(Guid.NewGuid(), "110505", "Caja general", AccountNature.Debit, AccountType.Asset,
                0m, 0m, 1234567.89m, 0m, null)
        ];
        fixture.Snapshots.TrialBalanceTotals = new TrialBalanceTotals(0m, 0m, 1234567.89m, 0m);

        var export = await fixture.Build().ExportTrialBalanceAsync(1, period.PublicId, ExportFormat.Pdf, CancellationToken.None);

        Assert.NotNull(export);
        Assert.Equal(PdfExportWriter.ContentType, export.ContentType);
        Assert.EndsWith(".pdf", export.FileName);
        var text = PdfText(export.Content);
        Assert.Contains("Balance de comprobaci", text); // la ó viaja en WinAnsi
        // Colombia: miles con punto, decimales con coma.
        Assert.Contains("1.234.567,89", text);
        Assert.Contains("Página 1 de 1", text);
    }

    [Fact]
    public async Task TrialBalance_PeriodOfAnotherCompany_ReturnsNull()
    {
        var fixture = new Fixture();
        var foreign = Period(companyId: 2);
        fixture.Periods.Periods.Add(foreign);

        var export = await fixture.Build().ExportTrialBalanceAsync(1, foreign.PublicId, ExportFormat.Xlsx, CancellationToken.None);

        Assert.Null(export);
    }

    [Fact]
    public async Task Ledger_Xlsx_ContainsMovementsRunningBalanceAndTotals()
    {
        var fixture = new Fixture();
        var account = Cash();
        fixture.Accounts.Accounts.Add(account);
        fixture.Ledger.NextData = new AccountLedgerData(
            [
                new AccountLedgerMovement(Guid.NewGuid(), 1, new DateOnly(2027, 2, 10), 12, "CC",
                    null, "900123456", "Cliente Andina S.A.S.", "Recaudo de cartera", 500000m, 0m),
                new AccountLedgerMovement(Guid.NewGuid(), 2, new DateOnly(2027, 2, 11), 13, "CE",
                    null, null, null, "Pago de arriendo", 0m, 200000m)
            ],
            TotalItems: 2, OpeningBalance: 100000m, BalanceBeforePage: 0m, DebitTotal: 500000m, CreditTotal: 200000m);

        var export = await fixture.Build().ExportAccountLedgerAsync(
            1, account.PublicId, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28),
            ExportFormat.Xlsx, CancellationToken.None);

        Assert.NotNull(export);
        AssertXlsxSignature(export.Content);
        Assert.Matches(@"^libro-mayor-110505-\d{8}-\d{6}\.xlsx$", export.FileName);
        var sheet = SheetXml(export.Content);
        Assert.Contains("Libro mayor", sheet);
        Assert.Contains("CC 12", sheet);
        Assert.Contains("Cliente Andina S.A.S. (900123456)", sheet);
        Assert.Contains("<v>600000</v>", sheet); // saldo acumulado tras el recaudo
        Assert.Contains("<v>400000</v>", sheet); // saldo final
        Assert.Contains("Totales del rango", sheet);
    }

    [Fact]
    public async Task Ledger_Pdf_AndForeignAccount()
    {
        var fixture = new Fixture();
        var account = Cash();
        var foreign = Cash(companyId: 2);
        fixture.Accounts.Accounts.AddRange([account, foreign]);
        fixture.Ledger.NextData = new AccountLedgerData([], 0, 0m, 0m, 0m, 0m);

        var service = fixture.Build();
        var pdf = await service.ExportAccountLedgerAsync(1, account.PublicId, null, null, ExportFormat.Pdf, CancellationToken.None);
        var foreignExport = await service.ExportAccountLedgerAsync(1, foreign.PublicId, null, null, ExportFormat.Pdf, CancellationToken.None);

        Assert.NotNull(pdf);
        Assert.Contains("Libro mayor", PdfText(pdf.Content));
        Assert.Null(foreignExport);
    }

    [Fact]
    public async Task JournalEntries_XlsxAndPdf_UseColombiaTermsAndFilters()
    {
        var fixture = new Fixture();
        var own = JournalEntry.Create(1, voucherTypeId: 3, accountingPeriodId: 5,
            new DateOnly(2027, 2, 10), "Venta de contado", sourceModule: "facturacion", sourceReference: "FV-100").WithIds(21);
        var foreign = JournalEntry.Create(2, voucherTypeId: 3, accountingPeriodId: 5,
            new DateOnly(2027, 2, 10), "Venta de otra empresa").WithIds(22);
        fixture.Entries.Entries.AddRange([own, foreign]);

        var service = fixture.Build();
        var xlsx = await service.ExportJournalEntriesAsync(
            1, null, null, null, null, null, null, "Venta", null, ExportFormat.Xlsx, CancellationToken.None);
        var pdf = await service.ExportJournalEntriesAsync(
            1, null, null, null, null, null, null, "Venta", null, ExportFormat.Pdf, CancellationToken.None);

        AssertXlsxSignature(xlsx.Content);
        Assert.Matches(@"^comprobantes-\d{8}-\d{6}\.xlsx$", xlsx.FileName);
        var sheet = SheetXml(xlsx.Content);
        Assert.Contains("Comprobantes", sheet);
        Assert.Contains("Consecutivo", sheet);
        Assert.Contains("Venta de contado", sheet);
        Assert.DoesNotContain("Venta de otra empresa", sheet);
        Assert.Contains("Venta de contado", PdfText(pdf.Content));
    }

    [Fact]
    public async Task Export_OverRowLimit_IsRejectedNotTruncated()
    {
        var fixture = new Fixture();
        var account = Cash();
        fixture.Accounts.Accounts.Add(account);
        fixture.Ledger.NextData = new AccountLedgerData(
            [], TotalItems: AccountingExportsService.MaxRows + 1, 0m, 0m, 0m, 0m);

        var exception = await Assert.ThrowsAsync<ExportTooLargeException>(() =>
            fixture.Build().ExportAccountLedgerAsync(1, account.PublicId, null, null, ExportFormat.Xlsx, CancellationToken.None));

        Assert.Equal(AccountingExportsService.MaxRows, exception.MaxRows);
    }

    [Fact]
    public async Task Export_UnknownRole_IsRejected()
    {
        var fixture = new Fixture();
        var period = Period();
        fixture.Periods.Periods.Add(period);

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            fixture.Build(role: "Guest").ExportTrialBalanceAsync(1, period.PublicId, ExportFormat.Pdf, CancellationToken.None));
    }

    [Theory]
    [InlineData("Febrero 2027", "febrero-2027")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    [InlineData("Período ñandú / cierre", "periodo-nandu-cierre")]
    [InlineData("***", "exportacion")]
    public void Slug_ProducesSafeFileNamePart(string input, string expected) =>
        Assert.Equal(expected, AccountingExportsService.Slug(input));

    [Fact]
    public void MoneyFormatter_ColombiaAndMexico()
    {
        Assert.Equal("1.234.567,89", ExportMoneyFormatter.Format(1234567.891m, "CO"));
        Assert.Equal("-1,234,567.89", ExportMoneyFormatter.Format(-1234567.891m, "MX"));
        Assert.Equal("0,00", ExportMoneyFormatter.Format(0m, "CO"));
        Assert.Equal("1.000,00", ExportMoneyFormatter.Format(999.999m, "CO"));
    }

    [Fact]
    public void Xlsx_TextStartingWithEqualsIsNotAFormula()
    {
        var document = new ExportDocument(
            "Prueba", "Prueba", [], [new ExportColumn("Texto", 20)],
            [new ExportRow([ExportCell.OfText("=SUMA(A1:A2)")])], "CO");

        var sheet = SheetXml(XlsxExportWriter.Write(document));

        Assert.Contains("t=\"inlineStr\"", sheet);
        Assert.DoesNotContain("<f>", sheet);
    }

    [Fact]
    public void Pdf_ManyRows_PaginatesWithRepeatedHeader()
    {
        var rows = Enumerable.Range(1, 120)
            .Select(i => new ExportRow([ExportCell.OfText($"Movimiento {i}"), ExportCell.OfMoney(i)]))
            .ToList();
        var document = new ExportDocument(
            "Libro mayor", "Libro mayor", ["Cuenta: 110505"],
            [new ExportColumn("Descripción", 30), new ExportColumn("Débito", 12, AlignRight: true)],
            rows, "CO");

        var text = PdfText(PdfExportWriter.Write(document));

        Assert.Contains("de 5", text);
        Assert.Equal(5, text.Split("Descripción").Length - 1);
    }
}
