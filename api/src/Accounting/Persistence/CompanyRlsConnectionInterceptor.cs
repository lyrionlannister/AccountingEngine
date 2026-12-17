using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Shared;

namespace Accounting.Persistence;

/// <summary>
/// Fija app.company_id en la conexión para las políticas RLS por empresa
/// (defensa en profundidad bajo el filtro global de EF). Sin contexto de
/// empresa resuelto se fija 0: ninguna fila contable es visible.
/// </summary>
public sealed class CompanyRlsConnectionInterceptor : DbConnectionInterceptor
{
    private readonly ICurrentCompanyContext _currentCompany;

    public CompanyRlsConnectionInterceptor(ICurrentCompanyContext currentCompany) =>
        _currentCompany = currentCompany;

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken)
    {
        long companyId;
        try
        {
            companyId = _currentCompany.CompanyId;
        }
        catch (InvalidOperationException)
        {
            companyId = 0;
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.company_id', $1, false)";
        var parameter = command.CreateParameter();
        parameter.Value = companyId.ToString();
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(cancellationToken);

        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }
}
