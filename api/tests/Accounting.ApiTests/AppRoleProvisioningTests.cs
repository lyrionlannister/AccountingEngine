using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Accounting.ApiTests;

/// <summary>
/// El API conectado con el rol de aplicación, como en producción: a ese rol sí le aplican las políticas RLS (el
/// dueño de las tablas, que usa el resto de la suite, las salta).
/// </summary>
[Collection(AccountingApiTestCollection.Name)]
public sealed class AppRoleProvisioningTests(AccountingApiTestEnvironment environment)
{
    [Fact]
    public async Task Register_AsAppRole_SeedsTheChartOfAccountsOfTheNewCompany()
    {
        using var baseFactory = new AccountingApiFactory(environment);
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:Accounting", AppRoleConnectionString()));
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/users/register", new
        {
            Email = "rls-owner@acme.test",
            Password = "s3cret-password",
            TenantName = "RLS",
            CompanyName = "RLS Provisioning",
            CountryCode = "CO"
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(await ScalarAsync(environment.PostgresConnectionString, """
            SELECT count(*) FROM cuentas c JOIN empresas e ON e.id = c.empresa_id WHERE e.nombre = 'RLS Provisioning'
            """) > 0);
    }

    [Theory]
    [InlineData("cuentas")]
    [InlineData("documentos_fiscales")]
    [InlineData("eventos_documento_fiscal")]
    [InlineData("lineas_documento_fiscal")]
    [InlineData("configuracion_facturacion_empresa")]
    public async Task CompanyTables_HaveRowLevelSecurity(string table) =>
        Assert.Equal(1, await ScalarAsync(environment.PostgresConnectionString, $"""
            SELECT count(*) FROM pg_class c JOIN pg_policies p ON p.tablename = c.relname
            WHERE c.relname = '{table}' AND c.relrowsecurity AND p.policyname = 'aislamiento_empresa'
            """));

    private string AppRoleConnectionString() => new NpgsqlConnectionStringBuilder(environment.PostgresConnectionString)
    {
        Username = "motor_contable_app",
        Password = "test-app-role-password",
        MaxPoolSize = 10
    }.ConnectionString;

    private static async Task<long> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
