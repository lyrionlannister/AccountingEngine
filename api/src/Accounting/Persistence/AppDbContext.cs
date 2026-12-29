using Accounting.Domain;
using Accounting.Domain.Ai;
using Accounting.Domain.Billing;
using Accounting.Domain.Invoicing;
using Accounting.Domain.Notifications;
using Accounting.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Shared;

namespace Accounting.Persistence;

public sealed class AppDbContext : DbContext
{
    private readonly ICurrentCompanyContext _currentCompany;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentCompanyContext currentCompany) : base(options)
    {
        _currentCompany = currentCompany;
    }

    public long CurrentCompanyId => _currentCompany.CompanyId;

    public string CurrentCountryCode => _currentCompany.CountryCode;

    public string CurrentBaseCurrencyCode => _currentCompany.BaseCurrencyCode;

    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<CostCenter> CostCenters => Set<CostCenter>();
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<VoucherType> VoucherTypes => Set<VoucherType>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<AccountBalanceSnapshot> AccountBalanceSnapshots => Set<AccountBalanceSnapshot>();
    public DbSet<OpeningBalance> OpeningBalances => Set<OpeningBalance>();
    public DbSet<PeriodReopenRequest> PeriodReopenRequests => Set<PeriodReopenRequest>();
    public DbSet<FiscalYearClosing> FiscalYearClosings => Set<FiscalYearClosing>();
    public DbSet<AuditTrailEntry> AuditTrailEntries => Set<AuditTrailEntry>();
    public DbSet<FiscalDocument> FiscalDocuments => Set<FiscalDocument>();
    public DbSet<CompanyInvoicingConfiguration> CompanyInvoicingConfigurations => Set<CompanyInvoicingConfiguration>();
    public DbSet<InvoiceIssuer> InvoiceIssuers => Set<InvoiceIssuer>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionCharge> SubscriptionCharges => Set<SubscriptionCharge>();
    public DbSet<SubscriptionEvent> SubscriptionEvents => Set<SubscriptionEvent>();
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<AgentConversation> AgentConversations => Set<AgentConversation>();
    public DbSet<AgentMessage> AgentMessages => Set<AgentMessage>();
    public DbSet<AgentUsageEntry> AgentUsageEntries => Set<AgentUsageEntry>();
    public DbSet<AgentWriteProposal> AgentWriteProposals => Set<AgentWriteProposal>();
    public DbSet<McpCredential> McpCredentials => Set<McpCredential>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresEnum<AccountNature>(name: "naturaleza_cuenta");
        modelBuilder.HasPostgresEnum<AccountType>(name: "tipo_cuenta");
        modelBuilder.HasPostgresEnum<PeriodStatus>(name: "estado_periodo");
        modelBuilder.HasPostgresEnum<JournalEntryStatus>(name: "estado_asiento");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        modelBuilder.ApplyCompanyScopeFilters(this, ctx => ctx.CurrentCompanyId, typeof(Currency), typeof(ExchangeRate));
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.ApplyCompanyIdOnAdd(_currentCompany);
        return base.SaveChangesAsync(cancellationToken);
    }
}
