using Accounting.Domain.Enums;
using Accounting.Domain.Invoicing;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

public class GlobalSearchQueryServiceTests
{
    private static (GlobalSearchQueryService Service, FakeGlobalSearchRepository Search) Build(
        string role = "Viewer", string countryCode = "CO")
    {
        var search = new FakeGlobalSearchRepository();
        var service = new GlobalSearchQueryService(
            search,
            new FakeCurrentCompanyContext(companyId: 7, role: role, countryCode: countryCode, userId: 10));
        return (service, search);
    }

    private static GlobalSearchData SampleData() => new(
        JournalEntries:
        [
            new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "CC", 42,
                new DateOnly(2027, 2, 10), JournalEntryStatus.Posted, "Pago a proveedores", "FAC-9")
        ],
        Accounts:
        [
            new(Guid.Parse("22222222-2222-2222-2222-222222222222"), "220505", "Proveedores nacionales",
                AccountType.Liability, AllowsPosting: true, IsActive: true),
            new(Guid.Parse("33333333-3333-3333-3333-333333333333"), "22", "Proveedores",
                AccountType.Liability, AllowsPosting: false, IsActive: true)
        ],
        Parties:
        [
            new(Guid.Parse("44444444-4444-4444-4444-444444444444"), "900123456", "Distribuidora Andina SAS", true)
        ],
        Invoices:
        [
            new(Guid.Parse("55555555-5555-5555-5555-555555555555"), "FE-1042", "FE", 1042,
                FiscalDocumentType.Invoice, FiscalDocumentStatus.Accepted,
                "Distribuidora Andina SAS", "900123456-1",
                new DateTimeOffset(2027, 2, 11, 15, 0, 0, TimeSpan.Zero))
        ]);

    [Fact]
    public async Task SearchAsync_GroupsResultsWithInternalLinksAndCompanyScope()
    {
        var (service, search) = Build();
        search.NextData = SampleData();

        var result = await service.SearchAsync(companyId: 7, "  proveedores  ", limit: null, CancellationToken.None);

        Assert.Equal("proveedores", result.Query);
        Assert.Equal(GlobalSearchQueryService.DefaultLimitPerGroup, result.Limit);

        var entry = Assert.Single(result.JournalEntries);
        Assert.Equal("CC", entry.VoucherTypeCode);
        Assert.Equal(42, entry.SequenceNumber);
        Assert.Equal("Posted", entry.Status);
        Assert.Equal("/polizas/11111111-1111-1111-1111-111111111111", entry.Link);

        Assert.Equal(2, result.Accounts.Count);
        // Cuenta que admite movimientos: a su libro mayor. Cuenta de agrupación: al PUC filtrado.
        Assert.Equal("/libro-mayor?account=22222222-2222-2222-2222-222222222222", result.Accounts[0].Link);
        Assert.Equal("/cuentas?q=22", result.Accounts[1].Link);
        Assert.Equal("Liability", result.Accounts[0].Type);

        var party = Assert.Single(result.Parties);
        Assert.Equal("/maestros?tab=parties&q=900123456", party.Link);

        var invoice = Assert.Single(result.Invoices);
        Assert.Equal("FE-1042", invoice.OfficialNumber);
        Assert.Equal("Accepted", invoice.Status);
        Assert.Equal("/facturacion/55555555-5555-5555-5555-555555555555", invoice.Link);

        // El repositorio recibe la empresa del contexto y el patrón de «contiene».
        Assert.NotNull(search.LastCall);
        Assert.Equal(7L, search.LastCall.Value.CompanyId);
        Assert.Equal("%proveedores%", search.LastCall.Value.Pattern);
        Assert.Equal(GlobalSearchQueryService.DefaultLimitPerGroup, search.LastCall.Value.LimitPerGroup);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData(" a ")]
    public async Task SearchAsync_ShortQueryReturnsEmptyGroupsWithoutTouchingRepository(string? query)
    {
        var (service, search) = Build();
        search.NextData = SampleData();

        var result = await service.SearchAsync(companyId: 7, query, limit: 5, CancellationToken.None);

        Assert.Empty(result.JournalEntries);
        Assert.Empty(result.Accounts);
        Assert.Empty(result.Parties);
        Assert.Empty(result.Invoices);
        Assert.Equal(0, search.CallCount);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(3, 3)]
    [InlineData(10, 10)]
    [InlineData(500, 10)]
    public async Task SearchAsync_LimitIsClampedPerGroup(int requested, int expected)
    {
        var (service, search) = Build();

        var result = await service.SearchAsync(companyId: 7, "caja", requested, CancellationToken.None);

        Assert.Equal(expected, result.Limit);
        Assert.NotNull(search.LastCall);
        Assert.Equal(expected, search.LastCall.Value.LimitPerGroup);
    }

    [Theory]
    // «%» y «_» del usuario son literales, no comodines: sin escape, «%» traería la empresa entera.
    [InlineData("100%", "%100\\%%")]
    [InlineData("a_b", "%a\\_b%")]
    [InlineData("a\\b", "%a\\\\b%")]
    [InlineData("%_\\", "%\\%\\_\\\\%")]
    public async Task SearchAsync_LikeWildcardsAreEscaped(string query, string expectedPattern)
    {
        var (service, search) = Build();

        await service.SearchAsync(companyId: 7, query, limit: null, CancellationToken.None);

        Assert.NotNull(search.LastCall);
        Assert.Equal(expectedPattern, search.LastCall.Value.Pattern);
    }

    [Fact]
    public async Task SearchAsync_LongQueryIsTruncatedBeforeSearching()
    {
        var (service, search) = Build();
        var longQuery = new string('x', GlobalSearchQueryService.MaxQueryLength + 50);

        var result = await service.SearchAsync(companyId: 7, longQuery, limit: null, CancellationToken.None);

        Assert.Equal(GlobalSearchQueryService.MaxQueryLength, result.Query.Length);
        Assert.NotNull(search.LastCall);
        Assert.Equal(
            $"%{new string('x', GlobalSearchQueryService.MaxQueryLength)}%",
            search.LastCall.Value.Pattern);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task SearchAsync_ReadRolesAreAllowed(string role)
    {
        var (service, search) = Build(role: role);

        await service.SearchAsync(companyId: 7, "caja", limit: null, CancellationToken.None);

        Assert.Equal(1, search.CallCount);
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("")]
    [InlineData("viewer")]
    public async Task SearchAsync_UnknownRoleIsDeniedBeforeSearching(string role)
    {
        var (service, search) = Build(role: role);

        await Assert.ThrowsAsync<InsufficientRoleException>(
            () => service.SearchAsync(companyId: 7, "caja", limit: null, CancellationToken.None));
        Assert.Equal(0, search.CallCount);
    }
}
