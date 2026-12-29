using System.Reflection;
using System.Text.Json;
using Accounting.Ai.Mcp;
using Accounting.Ai.Tools;
using Accounting.Domain.Ai;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Tests;

/// <summary>
/// Servidor MCP externo de punta a punta sin BD: puerta (apagado, auth,
/// membresía, tasa, tamaño), adaptador JSON-RPC sobre el registro interno
/// (initialize, tools/list filtrado por rol y alcance, tools/call lectura y
/// propuesta) y gestión de credenciales. Las herramientas falsas cuentan
/// llamadas y devuelven la empresa del contexto para probar aislamiento:
/// lo denegado ni siquiera toca la herramienta.
/// </summary>
public class McpExternalServerTests
{
    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeCredentialRepository : IMcpCredentialRepository
    {
        public List<McpCredential> Items { get; } = [];
        private long _nextId = 1;

        public Task AddAsync(McpCredential credential, CancellationToken ct)
        {
            // Como la BD: id e id público nacen al insertar.
            Set(credential, nameof(McpCredential.Id), _nextId++);
            Set(credential, nameof(McpCredential.PublicId), Guid.NewGuid());
            Items.Add(credential);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<McpCredential>> ListForUserAsync(long companyId, long userId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<McpCredential>>(
                Items.Where(c => c.BelongsTo(companyId, userId)).OrderByDescending(c => c.CreatedAt).ToList());

        public Task<McpCredential?> FindForUserAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(c => c.BelongsTo(companyId, userId) && c.PublicId == publicId));

        public Task<McpCredential?> FindInCompanyAsync(long companyId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(c => c.CompanyId == companyId && c.PublicId == publicId));

        public Task<int> CountActiveAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct) =>
            Task.FromResult(Items.Count(c => c.BelongsTo(companyId, userId) && c.IsUsableAt(now)));

        public Task<McpCredential?> FindByTokenHashAsync(string tokenHash, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(c => c.TokenHash == tokenHash));

        public Task TouchLastUsedAsync(long credentialId, DateTimeOffset now, CancellationToken ct)
        {
            var credential = Items.FirstOrDefault(c => c.Id == credentialId);
            if (credential is not null)
                Set(credential, nameof(McpCredential.LastUsedAt), now);
            return Task.CompletedTask;
        }

        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;

        private static void Set(object target, string property, object? value) =>
            target.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(target, value);
    }

    /// <summary>Empresa activa mutable: la fija el resolvedor falso al validar la membresía.</summary>
    private sealed class FakeMcpCompanyContext : ICurrentCompanyContext
    {
        public long CompanyId { get; set; }
        public long UserId { get; set; }
        public string Role { get; set; } = "Viewer";
        public string CountryCode => "CO";
        public string BaseCurrencyCode => "COP";
    }

    /// <summary>Membresías vigentes (usuario, empresa) → rol. Sin entrada, no resuelve.</summary>
    private sealed class FakeResolver(FakeMcpCompanyContext context) : ICompanyContextResolver
    {
        public Dictionary<(long UserId, long CompanyId), string> Memberships { get; } = [];

        public Task<bool> TryResolveAsync(long userId, long companyId, CancellationToken ct)
        {
            if (!Memberships.TryGetValue((userId, companyId), out var role))
                return Task.FromResult(false);
            context.CompanyId = companyId;
            context.UserId = userId;
            context.Role = role;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeReadTool : IReadAgentTool
    {
        public int Calls { get; private set; }
        public long LastCompanyId { get; private set; }

        public AgentToolDefinition Definition { get; } = new(
            "consultar_saldos", "Saldos de prueba.",
            AgentToolDefinition.Schema(
                """{"type":"object","additionalProperties":false,"properties":{"texto":{"type":"string"}}}"""),
            AgentToolPermission.AccountingRead, AgentToolRisk.Read);

        public Task<AgentToolOutcome> ExecuteAsync(
            AgentToolContext context, JsonElement arguments, CancellationToken ct)
        {
            Calls++;
            LastCompanyId = context.CompanyId;
            return Task.FromResult(new AgentToolOutcome(
                AgentToolJson.Serialize(new { EmpresaId = context.CompanyId, Saldo = 100m }),
                new AgentToolSourceScreen("Balance de comprobación", "/balanza"), RowCount: 1));
        }
    }

    private sealed class FakeWriteTool : IWriteAgentTool
    {
        public int ProposeCalls { get; private set; }

        public AgentToolDefinition Definition { get; } = new(
            "crear_tercero", "Propone un tercero; no lo crea.",
            AgentToolDefinition.Schema(
                """{"type":"object","additionalProperties":false,"properties":{"nombre":{"type":"string"}}}"""),
            AgentToolPermission.MastersWrite, AgentToolRisk.WriteWithApproval);

        public Task<AgentToolOutcome> ProposeAsync(
            AgentToolContext context, JsonElement arguments, CancellationToken ct)
        {
            ProposeCalls++;
            var card = new Accounting.Ai.Proposals.AgentWriteProposalCardDto(
                Guid.NewGuid(), "tercero", "crear_tercero", "pendiente",
                "Crear tercero", "Resumen de prueba.", AgentToolDefinition.Schema("{}"), null,
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(72), null, null, null, null);
            return Task.FromResult(new AgentToolOutcome(
                AgentToolJson.Serialize(new { Estado = "pendiente_de_aprobacion", Creado = false }),
                new AgentToolSourceScreen("Terceros", "/terceros"), RowCount: 1, Proposal: card));
        }
    }

    private sealed class AuditWriter : IAgentToolCallAuditWriter
    {
        public List<AgentToolCallAudit> Audits { get; } = [];
        public void Record(AgentToolCallAudit audit) => Audits.Add(audit);
    }

    private sealed class Harness
    {
        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));
        public FakeCredentialRepository Repository { get; } = new();
        public FakeMcpCompanyContext Context { get; } = new();
        public FakeResolver Resolver { get; }
        public FakeReadTool ReadTool { get; } = new();
        public FakeWriteTool WriteTool { get; } = new();
        public AuditWriter Audit { get; } = new();
        public McpOptions Options { get; } = new() { Enabled = true };

        public Harness() => Resolver = new FakeResolver(Context);

        public McpGatewayService Gateway()
        {
            var registry = new AgentToolRegistry([ReadTool], [WriteTool]);
            var executor = new AgentToolExecutor(registry, Context, Audit, Time);
            var handler = new McpProtocolHandler(registry, executor, Context);
            return new McpGatewayService(
                Microsoft.Extensions.Options.Options.Create(Options),
                new McpAuthenticator(Repository, Time),
                Resolver, new McpRateLimiter(), handler, Time);
        }

        public McpCredentialService CredentialService(long companyId = 1, long userId = 10, string role = "Admin")
        {
            Context.CompanyId = companyId;
            Context.UserId = userId;
            Context.Role = role;
            return new McpCredentialService(
                Repository, Context, Microsoft.Extensions.Options.Options.Create(Options), Time);
        }

        /// <summary>Crea credencial + membresía y devuelve el token en claro.</summary>
        public async Task<string> SeedCredentialAsync(
            string scope = McpCredentialScopes.ReadAndPropose,
            long companyId = 1, long userId = 10, string role = "Admin", int? expiryDays = null)
        {
            Resolver.Memberships[(userId, companyId)] = role;
            var created = await CredentialService(companyId, userId, role)
                .CreateAsync("Claude de prueba", scope, expiryDays, CancellationToken.None);
            return created.Token;
        }

        public Task<McpGatewayResult> CallAsync(string? token, string body, string? protocolVersion = null) =>
            Gateway().HandleAsync(
                token is null ? null : $"Bearer {token}", protocolVersion, body, CancellationToken.None);
    }

    private static JsonElement Parse(McpGatewayResult result) =>
        JsonDocument.Parse(result.Body!).RootElement.Clone();

    private const string InitializeBody =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"prueba","version":"1"}}}""";

    private const string ToolsListBody = """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""";

    private static string ToolsCallBody(string name, string arguments = "{}") =>
        "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\""
        + name + "\",\"arguments\":" + arguments + "}}";

    // ---- Puerta: apagado, auth, membresía, límites ----

    [Fact]
    public async Task Disabled_Rejects404EvenWithValidCredential()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync();
        h.Options.Enabled = false;

        var result = await h.CallAsync(token, InitializeBody);

        Assert.Equal(404, result.StatusCode);
        Assert.Null(result.Body);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("token-inventado")]
    [InlineData("esq_mcp_corto")]
    // Un JWT de sesión nunca sirve como credencial MCP.
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMCJ9.firma")]
    public async Task InvalidCredential_401(string? token)
    {
        var h = new Harness();
        await h.SeedCredentialAsync();

        var result = await h.CallAsync(token, InitializeBody);

        Assert.Equal(401, result.StatusCode);
    }

    [Fact]
    public async Task RevokedOrExpiredCredential_401()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync(expiryDays: 1);
        Assert.Equal(200, (await h.CallAsync(token, InitializeBody)).StatusCode);

        h.Time.Now = h.Time.Now.AddDays(2);
        Assert.Equal(401, (await h.CallAsync(token, InitializeBody)).StatusCode);

        var h2 = new Harness();
        var token2 = await h2.SeedCredentialAsync();
        var mine = await h2.CredentialService().ListMineAsync(CancellationToken.None);
        await h2.CredentialService().RevokeAsync(mine[0].PublicId, CancellationToken.None);
        Assert.Equal(401, (await h2.CallAsync(token2, InitializeBody)).StatusCode);
    }

    [Fact]
    public async Task CredentialOfCompanyWithoutMembership_401()
    {
        var h = new Harness();
        // Credencial de la empresa 2, pero la membresía vigente es solo en la 1:
        // la credencial no arrastra acceso a una empresa de la que ya salió.
        var token = await h.SeedCredentialAsync(companyId: 2);
        h.Resolver.Memberships.Remove((10, 2));
        h.Resolver.Memberships[(10, 1)] = "Admin";

        var result = await h.CallAsync(token, ToolsCallBody("consultar_saldos"));

        Assert.Equal(401, result.StatusCode);
        Assert.Equal(0, h.ReadTool.Calls);
    }

    [Fact]
    public async Task RateLimitPerCredential_429WithRetryAfter()
    {
        var h = new Harness();
        h.Options.RequestsPerMinutePerCredential = 2;
        var token = await h.SeedCredentialAsync();

        Assert.Equal(200, (await h.CallAsync(token, InitializeBody)).StatusCode);
        Assert.Equal(200, (await h.CallAsync(token, InitializeBody)).StatusCode);
        var limited = await h.CallAsync(token, InitializeBody);

        Assert.Equal(429, limited.StatusCode);
        Assert.NotNull(limited.RetryAfterSeconds);
    }

    [Fact]
    public async Task OversizedBody_413_AndUnsupportedProtocolHeader_400()
    {
        var h = new Harness();
        h.Options.MaxRequestBytes = 1024;
        var token = await h.SeedCredentialAsync();

        var big = await h.CallAsync(token, new string('x', 2048));
        Assert.Equal(413, big.StatusCode);

        var badVersion = await h.CallAsync(token, InitializeBody, protocolVersion: "1999-01-01");
        Assert.Equal(400, badVersion.StatusCode);
    }

    // ---- Protocolo ----

    [Fact]
    public async Task Initialize_NegotiatesVersionAndDeclaresTools()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync();

        var known = Parse(await h.CallAsync(token, InitializeBody));
        var result = known.GetProperty("result");
        Assert.Equal("2025-03-26", result.GetProperty("protocolVersion").GetString());
        Assert.Equal("esquadra", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.False(result.GetProperty("capabilities").GetProperty("tools")
            .GetProperty("listChanged").GetBoolean());
        Assert.Contains("pendiente", result.GetProperty("instructions").GetString());

        var unknown = Parse(await h.CallAsync(token,
            """{"jsonrpc":"2.0","id":"abc","method":"initialize","params":{"protocolVersion":"2099-01-01"}}"""));
        Assert.Equal("abc", unknown.GetProperty("id").GetString());
        Assert.Equal(McpProtocolHandler.SupportedProtocolVersions[0],
            unknown.GetProperty("result").GetProperty("protocolVersion").GetString());
    }

    [Fact]
    public async Task Notification_202WithoutBody_AndPingAnswers()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync();

        var notification = await h.CallAsync(token,
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Equal(202, notification.StatusCode);
        Assert.Null(notification.Body);

        var ping = Parse(await h.CallAsync(token, """{"jsonrpc":"2.0","id":9,"method":"ping"}"""));
        Assert.Equal(9, ping.GetProperty("id").GetInt32());
        Assert.Equal(JsonValueKind.Object, ping.GetProperty("result").ValueKind);
    }

    [Fact]
    public async Task ToolsList_FilteredByRoleAndScope()
    {
        // Admin + lectura y propuesta: ve las dos, con esquema y anotaciones.
        var h = new Harness();
        var token = await h.SeedCredentialAsync();
        var tools = Parse(await h.CallAsync(token, ToolsListBody))
            .GetProperty("result").GetProperty("tools");
        Assert.Equal(2, tools.GetArrayLength());
        var write = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "crear_tercero");
        Assert.False(write.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.Equal("object", write.GetProperty("inputSchema").GetProperty("type").GetString());

        // Admin + solo lectura: la de propuesta ni se ofrece.
        var h2 = new Harness();
        var readOnly = await h2.SeedCredentialAsync(scope: McpCredentialScopes.Read);
        var tools2 = Parse(await h2.CallAsync(readOnly, ToolsListBody))
            .GetProperty("result").GetProperty("tools");
        Assert.Single(tools2.EnumerateArray());
        Assert.Equal("consultar_saldos", tools2[0].GetProperty("name").GetString());

        // Viewer aunque la credencial diga propuesta (rol bajado después de
        // crearla): el rol vigente manda y no se ofrece escritura.
        var h3 = new Harness();
        var viewer = await h3.SeedCredentialAsync(role: "Admin");
        h3.Resolver.Memberships[(10, 1)] = "Viewer";
        var tools3 = Parse(await h3.CallAsync(viewer, ToolsListBody))
            .GetProperty("result").GetProperty("tools");
        Assert.Single(tools3.EnumerateArray());
    }

    [Fact]
    public async Task ToolsCall_ReadRunsInCredentialCompanyOnly()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync(companyId: 7);
        // Aunque los argumentos intenten decir otra empresa, corre en la de la credencial.
        var result = Parse(await h.CallAsync(token,
            ToolsCallBody("consultar_saldos", """{"empresaId":999,"texto":"x"}""")));

        var call = result.GetProperty("result");
        Assert.False(call.GetProperty("isError").GetBoolean());
        Assert.Equal(7, h.ReadTool.LastCompanyId);
        var structured = call.GetProperty("structuredContent");
        Assert.Equal(7, structured.GetProperty("datos").GetProperty("empresaId").GetInt64());
        Assert.Equal("/balanza", structured.GetProperty("fuente").GetProperty("ruta").GetString());
        // Auditoría del ejecutor: empresa/usuario de la credencial, sin valores.
        var audit = Assert.Single(h.Audit.Audits);
        Assert.Equal(7, audit.CompanyId);
        Assert.Equal(AgentToolCallOutcome.Succeeded, audit.Outcome);
    }

    [Fact]
    public async Task ToolsCall_WriteOnlyProposesPendingCard()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync();

        var result = Parse(await h.CallAsync(token,
            ToolsCallBody("crear_tercero", """{"nombre":"Cliente de prueba"}""")));

        var call = result.GetProperty("result");
        Assert.False(call.GetProperty("isError").GetBoolean());
        Assert.Equal(1, h.WriteTool.ProposeCalls);
        var structured = call.GetProperty("structuredContent");
        Assert.False(structured.GetProperty("datos").GetProperty("creado").GetBoolean());
        Assert.Equal("pendiente", structured.GetProperty("propuesta").GetProperty("estado").GetString());
        Assert.Equal(AgentToolCallOutcome.Proposed, Assert.Single(h.Audit.Audits).Outcome);
    }

    [Fact]
    public async Task ToolsCall_WriteWithReadScope_IsToolErrorAndNeverProposes()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync(scope: McpCredentialScopes.Read);

        var result = Parse(await h.CallAsync(token,
            ToolsCallBody("crear_tercero", """{"nombre":"Cliente"}""")));

        var call = result.GetProperty("result");
        Assert.True(call.GetProperty("isError").GetBoolean());
        Assert.Contains("solo lectura", call.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(0, h.WriteTool.ProposeCalls);
    }

    [Fact]
    public async Task ToolsCall_RoleWithoutPermission_IsToolError()
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync(role: "Admin");
        h.Resolver.Memberships[(10, 1)] = "Viewer"; // crear tercero es solo Admin

        var result = Parse(await h.CallAsync(token,
            ToolsCallBody("crear_tercero", """{"nombre":"Cliente"}""")));

        Assert.True(result.GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Equal(0, h.WriteTool.ProposeCalls);
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"no_existe"}}""", -32602)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"resources/list"}""", -32601)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{}}""", -32602)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"consultar_saldos","arguments":[1]}}""", -32602)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{"cursor":"x"}}""", -32602)]
    [InlineData("""[{"jsonrpc":"2.0","id":1,"method":"ping"}]""", -32600)]
    [InlineData("""{"id":1,"method":"ping"}""", -32600)]
    [InlineData("""esto no es json""", -32700)]
    public async Task ProtocolErrors_JsonRpcCodes(string body, int expectedCode)
    {
        var h = new Harness();
        var token = await h.SeedCredentialAsync();

        var result = Parse(await h.CallAsync(token, body));

        Assert.Equal(expectedCode, result.GetProperty("error").GetProperty("code").GetInt32());
    }

    // ---- Gestión de credenciales ----

    [Fact]
    public async Task Create_ReturnsTokenOnce_StoresOnlyHash()
    {
        var h = new Harness();
        var created = await h.CredentialService()
            .CreateAsync("Claude escritorio", McpCredentialScopes.Read, null, CancellationToken.None);

        Assert.StartsWith(McpToken.Prefix, created.Token);
        Assert.True(McpToken.HasValidShape(created.Token));
        var stored = Assert.Single(h.Repository.Items);
        Assert.Equal(McpToken.Hash(created.Token), stored.TokenHash);
        Assert.NotEqual(created.Token, stored.TokenHash);
        Assert.Equal(created.Token[..McpToken.VisiblePrefixLength], created.Credential.TokenPrefix);
        Assert.True(created.Credential.IsActive);

        var listed = await h.CredentialService().ListMineAsync(CancellationToken.None);
        var dto = Assert.Single(listed);
        Assert.DoesNotContain(created.Token, JsonSerializer.Serialize(dto));
        Assert.DoesNotContain(stored.TokenHash, JsonSerializer.Serialize(dto));
    }

    [Fact]
    public async Task Create_ValidatesScopeNameExpiryViewerAndCap()
    {
        var h = new Harness();
        await Assert.ThrowsAsync<McpCredentialValidationException>(() =>
            h.CredentialService().CreateAsync("x", "todo", null, CancellationToken.None));
        await Assert.ThrowsAsync<McpCredentialValidationException>(() =>
            h.CredentialService().CreateAsync("  ", McpCredentialScopes.Read, null, CancellationToken.None));
        await Assert.ThrowsAsync<McpCredentialValidationException>(() =>
            h.CredentialService().CreateAsync("x", McpCredentialScopes.Read, 9999, CancellationToken.None));
        await Assert.ThrowsAsync<McpCredentialValidationException>(() =>
            h.CredentialService(role: "Viewer")
                .CreateAsync("x", McpCredentialScopes.ReadAndPropose, null, CancellationToken.None));

        h.Options.MaxActiveCredentialsPerUser = 1;
        await h.CredentialService().CreateAsync("una", McpCredentialScopes.Read, null, CancellationToken.None);
        await Assert.ThrowsAsync<McpCredentialValidationException>(() =>
            h.CredentialService().CreateAsync("otra", McpCredentialScopes.Read, null, CancellationToken.None));
    }

    [Fact]
    public async Task Revoke_OwnOrAdminOnly_OtherCompanyNotFound()
    {
        var h = new Harness();
        var created = await h.CredentialService(userId: 10)
            .CreateAsync("mía", McpCredentialScopes.Read, null, CancellationToken.None);

        // Otro usuario no Admin de la misma empresa: no encontrada.
        await Assert.ThrowsAsync<McpCredentialNotFoundException>(() =>
            h.CredentialService(userId: 11, role: "Accountant")
                .RevokeAsync(created.Credential.PublicId, CancellationToken.None));
        // Admin de otra empresa: tampoco (aislamiento por empresa).
        await Assert.ThrowsAsync<McpCredentialNotFoundException>(() =>
            h.CredentialService(companyId: 2, userId: 11)
                .RevokeAsync(created.Credential.PublicId, CancellationToken.None));
        // Admin de la misma empresa sí puede revocarla.
        await h.CredentialService(userId: 11)
            .RevokeAsync(created.Credential.PublicId, CancellationToken.None);
        Assert.NotNull(Assert.Single(h.Repository.Items).RevokedAt);
    }
}
