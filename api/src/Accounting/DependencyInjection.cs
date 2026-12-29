using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Repositories;
using Accounting.Ai;
using Accounting.Ai.Chat;
using Accounting.Ai.Mcp;
using Accounting.Ai.Proposals;
using Accounting.Ai.Tools;
using Accounting.Ai.Anthropic;
using Accounting.Ai.OpenAi;
using Accounting.Billing;
using Accounting.Billing.Colombia;
using Accounting.Invoicing;
using Accounting.Invoicing.Innoval;
using Accounting.Invoicing.Mexico;
using Accounting.Notifications;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Accounting;

public static class DependencyInjection
{
    public static IServiceCollection AddAccountingModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Accounting") ?? configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing connection string 'Default'.");

        var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
        dataSourceBuilder.MapEnum<AccountNature>("naturaleza_cuenta");
        dataSourceBuilder.MapEnum<AccountType>("tipo_cuenta");
        dataSourceBuilder.MapEnum<PeriodStatus>("estado_periodo");
        dataSourceBuilder.MapEnum<JournalEntryStatus>("estado_asiento");
        var dataSource = dataSourceBuilder.Build();

        services.AddSingleton(dataSource);
        services.AddScoped<CompanyRlsConnectionInterceptor>();
        services.AddDbContext<AppDbContext>((serviceProvider, options) => options
            .UseNpgsql(dataSource, npgsqlOptions =>
            {
                npgsqlOptions.MapEnum<AccountNature>("naturaleza_cuenta");
                npgsqlOptions.MapEnum<AccountType>("tipo_cuenta");
                npgsqlOptions.MapEnum<PeriodStatus>("estado_periodo");
                npgsqlOptions.MapEnum<JournalEntryStatus>("estado_asiento");
            })
            .AddInterceptors(serviceProvider.GetRequiredService<CompanyRlsConnectionInterceptor>()));

        services.AddScoped<IJournalEntryRepository, JournalEntryRepository>();
        services.AddScoped<IAccountingPeriodRepository, AccountingPeriodRepository>();
        services.AddScoped<IVoucherTypeRepository, VoucherTypeRepository>();
        services.AddScoped<IPeriodReopenRequestRepository, PeriodReopenRequestRepository>();
        services.AddScoped<IAccountBalanceSnapshotRepository, AccountBalanceSnapshotRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IAccountLedgerRepository, AccountLedgerRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<IGlobalSearchRepository, GlobalSearchRepository>();
        services.AddScoped<ICostCenterRepository, CostCenterRepository>();
        services.AddScoped<IPartyRepository, PartyRepository>();
        services.AddScoped<ICurrencyRepository, CurrencyRepository>();
        services.AddScoped<IExchangeRateRepository, ExchangeRateRepository>();
        services.AddScoped<IAuditTrailWriter, AuditTrailWriter>();
        services.AddScoped<IAuditTrailRepository, AuditTrailRepository>();
        services.AddScoped<IOpeningBalanceRepository, OpeningBalanceRepository>();
        services.AddScoped<IFiscalYearClosingRepository, FiscalYearClosingRepository>();

        services.AddScoped<PostJournalEntryService>();
        services.AddScoped<JournalEntryDraftsService>();
        services.AddScoped<ReverseJournalEntryService>();
        services.AddScoped<CloseAccountingPeriodService>();
        services.AddScoped<IPeriodCloseChecklistRepository, PeriodCloseChecklistRepository>();
        services.AddScoped<PeriodCloseChecklistService>();
        services.AddScoped<RequestPeriodReopenService>();
        services.AddScoped<ResolvePeriodReopenService>();
        services.AddScoped<RecalculateAccountBalanceSnapshotService>();
        services.AddScoped<ListCurrenciesService>();
        services.AddScoped<ListExchangeRatesService>();
        services.AddScoped<CostCentersService>();
        services.AddScoped<PartiesService>();
        services.AddScoped<VoucherTypesService>();
        services.AddScoped<AccountsService>();
        services.AddScoped<AccountingPeriodsService>();
        services.AddScoped<JournalEntriesQueryService>();
        services.AddScoped<AccountBalanceSnapshotsQueryService>();
        services.AddScoped<AccountLedgerQueryService>();
        services.AddScoped<DashboardTodayQueryService>();
        services.AddScoped<GlobalSearchQueryService>();
        services.AddScoped<AccountingExportsService>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<AuditTrailQueryService>();
        services.AddScoped<OpeningBalancesService>();
        services.AddScoped<CloseFiscalYearService>();
        services.AddScoped<ChartOfAccountsTemplateService>();
        services.AddScoped<IFiscalDocumentRepository, FiscalDocumentRepository>();
        services.AddScoped<ICompanyInvoicingConfigurationRepository, CompanyInvoicingConfigurationRepository>();
        services.AddSingleton<ICredentialProtector, AesGcmCredentialProtector>();
        services.AddScoped<ElectronicInvoiceProviderRegistry>();
        services.AddScoped<FiscalDocumentsService>();
        services.AddScoped<IPacClient, HttpPacClient>();
        services.AddScoped<MexicoPacInvoiceProvider>();
        services.AddScoped<IElectronicInvoiceEmitter>(sp => sp.GetRequiredService<MexicoPacInvoiceProvider>());
        services.AddScoped<IElectronicInvoiceCanceller>(sp => sp.GetRequiredService<MexicoPacInvoiceProvider>());
        services.AddScoped<IElectronicInvoiceStatusQuery>(sp => sp.GetRequiredService<MexicoPacInvoiceProvider>());
        services.AddScoped<IElectronicInvoiceRepresentationDownloader>(sp => sp.GetRequiredService<MexicoPacInvoiceProvider>());
        services.Configure<InnovalOptions>(configuration.GetSection(InnovalOptions.SectionName));
        services.AddScoped<IInvoiceIssuerRepository, InvoiceIssuerRepository>();
        services.AddSingleton<IInnovalClient>(sp => new HttpInnovalClient(sp.GetRequiredService<IOptions<InnovalOptions>>()));
        services.AddScoped<InnovalWebhookService>();
        services.AddScoped<InnovalInvoiceProvider>();
        services.AddScoped<IElectronicInvoiceEmitter>(sp => sp.GetRequiredService<InnovalInvoiceProvider>());
        services.AddScoped<IElectronicInvoiceCanceller>(sp => sp.GetRequiredService<InnovalInvoiceProvider>());
        services.AddScoped<IElectronicInvoiceStatusQuery>(sp => sp.GetRequiredService<InnovalInvoiceProvider>());
        services.AddScoped<IElectronicInvoiceRepresentationDownloader>(sp => sp.GetRequiredService<InnovalInvoiceProvider>());
        services.AddScoped<IInvoiceIssuerRegistrar>(sp => sp.GetRequiredService<InnovalInvoiceProvider>());
        services.AddScoped<IInvoiceDraftPolicy>(sp => sp.GetRequiredService<InnovalInvoiceProvider>());

        services.Configure<BillingOptions>(configuration.GetSection(BillingOptions.SectionName));
        services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
        services.AddScoped<IPaymentWebhookRepository, PaymentWebhookRepository>();
        services.AddScoped<IWompiClient, HttpWompiClient>();
        services.AddScoped<WompiGateway>();
        services.AddScoped<IPaymentMethodRegistrar>(sp => sp.GetRequiredService<WompiGateway>());
        services.AddScoped<ISubscriptionCharger>(sp => sp.GetRequiredService<WompiGateway>());
        services.AddScoped<PaymentGatewayRegistry>();
        services.AddScoped<SubscriptionsService>();
        services.AddScoped<PaymentWebhookService>();

        // Agente de IA: proveedor tras puerto (ILlmProvider). Agregar uno es una
        // clase adaptadora nueva más una línea aquí; dominio y agente no cambian.
        // Sin Ai__Provider/clave el agente falla cerrado y el resto funciona.
        services.Configure<LlmOptions>(configuration.GetSection(LlmOptions.SectionName));
        services.AddSingleton<ILlmProvider, OpenAiLlmProvider>();
        services.AddSingleton<ILlmProvider, AnthropicLlmProvider>();
        services.AddSingleton<ILlmProvider, FakeLlmProvider>();
        services.AddSingleton<LlmProviderRegistry>();

        // Herramientas MCP internas del agente: lectura (pieza 2) y escritura
        // con aprobación (pieza 4) sobre los servicios existentes. Agregar
        // una es una clase nueva más su registro aquí; registro y ejecutor no
        // cambian. Las de escritura solo proponen la tarjeta pendiente.
        services.AddScoped<IReadAgentTool, ConsultarSaldosTool>();
        services.AddScoped<IReadAgentTool, BalanceComprobacionTool>();
        services.AddScoped<IReadAgentTool, LibroMayorTool>();
        services.AddScoped<IReadAgentTool, BuscarComprobantesTool>();
        services.AddScoped<IReadAgentTool, DetalleComprobanteTool>();
        services.AddScoped<IReadAgentTool, BuscarTercerosTool>();
        services.AddScoped<IReadAgentTool, BuscarCuentasTool>();
        services.AddScoped<IReadAgentTool, ResumenPanelTool>();
        services.AddScoped<IWriteAgentTool, CrearComprobanteBorradorTool>();
        services.AddScoped<IWriteAgentTool, CrearTerceroTool>();
        services.AddScoped<IWriteAgentTool, ProgramarRecordatorioTool>();
        services.AddScoped<AgentToolRegistry>();
        services.AddScoped<IAgentToolCallAuditWriter, LogAgentToolCallAuditWriter>();
        services.AddScoped<AgentToolExecutor>();

        // Chat del agente (pieza 3): conversación por empresa+usuario, loop
        // con tope, consumo reservado antes de cada llamada y límite
        // mensual/conversación configurable (Ai__Chat__*).
        services.Configure<AgentChatOptions>(configuration.GetSection(AgentChatOptions.SectionName));
        services.AddScoped<IAgentChatRepository, AgentChatRepository>();
        services.AddScoped<IAgentChatAuditWriter, LogAgentChatAuditWriter>();
        services.AddScoped<AgentChatService>();

        // Escritura con aprobación (pieza 4): tarjeta pendiente persistida
        // por empresa+usuario, vencimiento configurable (Ai__Proposals__*) y
        // ejecución solo al aprobar, con los servicios existentes.
        services.Configure<AgentWriteProposalOptions>(
            configuration.GetSection(AgentWriteProposalOptions.SectionName));
        services.AddScoped<IAgentWriteProposalRepository, AgentWriteProposalRepository>();
        services.AddScoped<IAgentWriteProposalExecutor, AgentWriteProposalExecutor>();
        services.AddScoped<IAgentWriteProposalAuditWriter, LogAgentWriteProposalAuditWriter>();
        services.AddScoped<AgentWriteProposalService>();

        // Servidor MCP externo: adaptador JSON-RPC sobre el mismo registro y
        // ejecutor de arriba, con credencial propia por empresa+usuario.
        // Apagado por defecto (Ai__Mcp__Enabled); encenderlo es despliegue.
        services.Configure<McpOptions>(configuration.GetSection(McpOptions.SectionName));
        services.AddScoped<IMcpCredentialRepository, McpCredentialRepository>();
        services.AddScoped<McpCredentialService>();
        services.AddScoped<McpAuthenticator>();
        services.AddSingleton<McpRateLimiter>();
        services.AddScoped<McpProtocolHandler>();
        services.AddScoped<McpGatewayService>();

        services.Configure<NotificationOptions>(configuration.GetSection(NotificationOptions.SectionName));
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IUserNotificationRepository, UserNotificationRepository>();
        services.AddScoped<INotificationPreferenceRepository, NotificationPreferenceRepository>();
        services.AddScoped<IDueReminderClaimer, DueReminderClaimer>();
        services.AddScoped<INotificationChannel, InAppNotificationChannel>();
        services.AddScoped<ISystemNotifier, SystemNotifier>();
        services.AddScoped<RemindersService>();
        services.AddScoped<NotificationsService>();
        services.AddScoped<ReminderDispatchService>();

        return services;
    }
}
