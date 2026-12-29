using System.Text.Json;
using Accounting.Ai.Tools;
using Shared;

namespace Accounting.Tests;

/// <summary>
/// Puerta única de ejecución: contexto contra la membresía resuelta, permiso
/// por rol, catálogo/esquemas sanos, escritura rechazada y auditoría sin
/// valores. Las herramientas falsas cuentan llamadas para probar que lo
/// denegado ni siquiera toca el servicio.
/// </summary>
public class AgentToolExecutorTests
{
    private sealed class FakeReadTool(
        string name = "consultar_saldos",
        AgentToolPermission permission = AgentToolPermission.AccountingRead,
        AgentToolRisk risk = AgentToolRisk.Read,
        string? schema = null,
        Func<AgentToolOutcome>? outcome = null) : IReadAgentTool
    {
        public int Calls { get; private set; }

        public AgentToolDefinition Definition { get; } = new(
            name, "Herramienta falsa de prueba.",
            AgentToolDefinition.Schema(schema ?? """
                {"type":"object","additionalProperties":false,
                 "properties":{"texto":{"type":"string"}},"required":["texto"]}
                """),
            permission, risk);

        public Task<AgentToolOutcome> ExecuteAsync(
            AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(outcome?.Invoke() ?? new AgentToolOutcome(
                AgentToolJson.Serialize(new { Saldo = 100m }),
                new AgentToolSourceScreen("Balance de comprobación", "/balanza"), RowCount: 1));
        }
    }

    private sealed class FakeWriteTool : IWriteAgentTool
    {
        public int Calls { get; private set; }

        public AgentToolDefinition Definition { get; } = new(
            "crear_comprobante_borrador", "Escritura falsa: solo propone la tarjeta pendiente.",
            AgentToolDefinition.Schema("""{"type":"object","additionalProperties":false,"properties":{}}"""),
            AgentToolPermission.AccountingWrite, AgentToolRisk.WriteWithApproval);

        public Task<AgentToolOutcome> ProposeAsync(
            AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken)
        {
            Calls++;
            var card = new Accounting.Ai.Proposals.AgentWriteProposalCardDto(
                Guid.NewGuid(), "comprobante_borrador", "crear_comprobante_borrador", "pendiente",
                "Crear borrador de comprobante", "Resumen de prueba.",
                AgentToolDefinition.Schema("{}"), null,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(72), null, null, null, null);
            return Task.FromResult(new AgentToolOutcome(
                AgentToolJson.Serialize(new { Estado = "pendiente_de_aprobacion", Creado = false }),
                new AgentToolSourceScreen("Comprobantes", "/polizas"), RowCount: 1, Proposal: card));
        }
    }

    private sealed class AuditWriter : IAgentToolCallAuditWriter
    {
        public List<AgentToolCallAudit> Audits { get; } = [];
        public void Record(AgentToolCallAudit audit) => Audits.Add(audit);
    }

    private static (AgentToolExecutor Executor, AuditWriter Audit) Build(
        IEnumerable<IReadAgentTool> readTools,
        IEnumerable<IWriteAgentTool>? writeTools = null,
        string role = "Viewer", long companyId = 1, long userId = 10)
    {
        var audit = new AuditWriter();
        var executor = new AgentToolExecutor(
            new AgentToolRegistry(readTools, writeTools ?? []),
            new FakeCurrentCompanyContext(companyId, role, "CO", userId),
            audit, TimeProvider.System);
        return (executor, audit);
    }

    private static readonly AgentToolContext Context = new(CompanyId: 1, UserId: 10);

    [Theory]
    [InlineData("Admin")]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task ReadRoles_CanExecute(string role)
    {
        var tool = new FakeReadTool();
        var (executor, audit) = Build([tool], role: role);

        var result = await executor.ExecuteAsync(Context, "consultar_saldos", """{"texto":"secreto"}""", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, tool.Calls);
        var entry = Assert.Single(audit.Audits);
        Assert.Equal(AgentToolCallOutcome.Succeeded, entry.Outcome);
        Assert.Equal(["texto"], entry.ArgumentNames);
        // La auditoría guarda nombres, nunca valores.
        Assert.DoesNotContain("secreto", string.Join(",", entry.ArgumentNames));
    }

    [Fact]
    public async Task UnknownRole_PermissionDeniedAndToolNeverRuns()
    {
        var tool = new FakeReadTool();
        var (executor, audit) = Build([tool], role: "Guest");

        var result = await executor.ExecuteAsync(Context, "consultar_saldos", "{}", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.PermissionDenied, result.ErrorCode);
        Assert.Equal(0, tool.Calls);
        Assert.Equal(AgentToolCallOutcome.Denied, Assert.Single(audit.Audits).Outcome);
    }

    [Theory]
    [InlineData(2, 10)] // otra empresa
    [InlineData(1, 99)] // otro usuario
    [InlineData(0, 10)] // sin empresa
    public async Task ContextMismatch_DeniedAndToolNeverRuns(long companyId, long userId)
    {
        var tool = new FakeReadTool();
        var (executor, _) = Build([tool]);

        var result = await executor.ExecuteAsync(
            new AgentToolContext(companyId, userId), "consultar_saldos", "{}", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.PermissionDenied, result.ErrorCode);
        Assert.Equal(0, tool.Calls);
        Assert.Null(result.Data);
    }

    [Fact]
    public async Task WriteTool_ViewerDenied_AccountantOnlyProposes()
    {
        var write = new FakeWriteTool();
        var (viewerExecutor, viewerAudit) = Build([new FakeReadTool()], [write], role: "Viewer");

        var denied = await viewerExecutor.ExecuteAsync(
            Context, "crear_comprobante_borrador", "{}", CancellationToken.None);

        Assert.False(denied.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.PermissionDenied, denied.ErrorCode);
        Assert.Equal(0, write.Calls);
        Assert.Equal(AgentToolCallOutcome.Denied, Assert.Single(viewerAudit.Audits).Outcome);

        var (executor, audit) = Build([new FakeReadTool()], [write], role: "Accountant");
        var result = await executor.ExecuteAsync(
            Context, "crear_comprobante_borrador", "{}", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, write.Calls);
        Assert.NotNull(result.Proposal);
        Assert.Equal("pendiente", result.Proposal!.Status);
        Assert.Equal(AgentToolCallOutcome.Proposed, Assert.Single(audit.Audits).Outcome);
        // A Viewer no se le ofrece la escritura; a Accountant sí.
        var registry = new AgentToolRegistry([new FakeReadTool()], [write]);
        Assert.DoesNotContain(registry.ToolDefinitionsForModel("Viewer"),
            d => d.Name == "crear_comprobante_borrador");
        Assert.Contains(registry.ToolDefinitionsForModel("Accountant"),
            d => d.Name == "crear_comprobante_borrador");
    }

    [Fact]
    public async Task UnknownTool_AndInvalidJson_FailInSpanish()
    {
        var (executor, _) = Build([new FakeReadTool()]);

        var unknown = await executor.ExecuteAsync(Context, "borrar_todo", "{}", CancellationToken.None);
        var invalid = await executor.ExecuteAsync(Context, "consultar_saldos", "{no es json", CancellationToken.None);
        var tooBig = await executor.ExecuteAsync(
            Context, "consultar_saldos", "{\"texto\":\"" + new string('a', AgentToolLimits.MaxArgumentsChars) + "\"}",
            CancellationToken.None);

        Assert.Equal(AgentToolErrorCodes.UnknownTool, unknown.ErrorCode);
        Assert.Equal(AgentToolErrorCodes.InvalidArguments, invalid.ErrorCode);
        Assert.Equal(AgentToolErrorCodes.InvalidArguments, tooBig.ErrorCode);
    }

    [Fact]
    public async Task OversizedResponse_IsRejectedAskingToNarrowFilters()
    {
        var tool = new FakeReadTool(outcome: () => new AgentToolOutcome(
            AgentToolJson.Serialize(new { Texto = new string('a', AgentToolLimits.MaxResponseChars) }),
            new AgentToolSourceScreen("Panel", "/panel")));
        var (executor, audit) = Build([tool]);

        var result = await executor.ExecuteAsync(Context, "consultar_saldos", "{}", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.ResponseTooLarge, result.ErrorCode);
        Assert.Contains("Acota los filtros", result.ErrorMessage);
        Assert.Equal(AgentToolCallOutcome.ResponseTooLarge, Assert.Single(audit.Audits).Outcome);
    }

    [Fact]
    public void Registry_RejectsDuplicatesOpenSchemaAndRiskMismatch()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new AgentToolRegistry([new FakeReadTool(), new FakeReadTool()], []));
        Assert.Throws<InvalidOperationException>(() =>
            new AgentToolRegistry([new FakeReadTool(schema: """{"type":"object","properties":{}}""")], []));
        Assert.Throws<InvalidOperationException>(() =>
            new AgentToolRegistry([new FakeReadTool(risk: AgentToolRisk.WriteDirect)], []));
        Assert.Throws<InvalidOperationException>(() =>
            new AgentToolRegistry([new FakeReadTool(name: "Consultar Saldos")], []));
        Assert.Throws<InvalidOperationException>(() =>
            new AgentToolRegistry([], [new FakeWriteTool(), new FakeWriteTool()]));
    }

    [Fact]
    public void RealCatalog_HasEightReadToolsWithClosedSchemasAndNoWriteTools()
    {
        var fixture = new AgentReadToolsTests.Fixture();
        // El ejecutor real se construye con el catálogo completo; aquí se
        // verifica el catálogo a través de las definiciones para el modelo.
        var executor = fixture.BuildExecutor();
        Assert.NotNull(executor);

        IReadAgentTool[] tools =
        [
            new ConsultarSaldosTool(null!, null!, null!),
            new BalanceComprobacionTool(null!),
            new LibroMayorTool(null!),
            new BuscarComprobantesTool(null!),
            new DetalleComprobanteTool(null!),
            new BuscarTercerosTool(null!),
            new BuscarCuentasTool(null!),
            new ResumenPanelTool(null!)
        ];
        var registry = new AgentToolRegistry(tools, []);

        Assert.Equal(
            ["balance_comprobacion", "buscar_comprobantes", "buscar_cuentas", "buscar_terceros",
             "consultar_saldos", "detalle_comprobante", "libro_mayor", "resumen_panel"],
            registry.Definitions.Select(d => d.Name).ToArray());
        Assert.All(registry.Definitions, d =>
        {
            Assert.Equal(AgentToolRisk.Read, d.Risk);
            Assert.False(string.IsNullOrWhiteSpace(d.Description));
            Assert.Equal("object", d.ParametersSchema.GetProperty("type").GetString());
            Assert.False(d.ParametersSchema.GetProperty("additionalProperties").GetBoolean());
        });
        Assert.Equal(8, registry.ReadToolDefinitionsForModel().Count);
    }
}
