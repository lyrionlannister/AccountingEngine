using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

/// <summary>
/// Aplica la plantilla básica de plan de cuentas del país de la empresa (MX o CO). Es idempotente y no pisa
/// cuentas existentes: las que ya estén por código se dejan tal cual, aunque difieran de la plantilla. Cada
/// cuenta creada se audita como <see cref="AuditOperation.AccountCreated"/> en su transacción.
/// </summary>
public sealed class ChartOfAccountsTemplateService(
    IAccountRepository accounts, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
{
    /// <summary>Aplicación sobre la empresa activa desde la API: solo <c>Admin</c>, país del contexto.</summary>
    public Task<ChartOfAccountsTemplateResultDto> ApplyForCurrentCompanyAsync(string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        return ApplyAsync(currentCompany.CompanyId, currentCompany.CountryCode, actor, cancellationToken);
    }

    /// <summary>
    /// Aplicación al crear la empresa (registro o empresa adicional), cuando aún no hay contexto de empresa
    /// resuelto: quien llama ya verificó que el actor es el creador/Admin de la empresa nueva.
    /// </summary>
    public async Task<ChartOfAccountsTemplateResultDto> ApplyAsync(
        long companyId, string countryCode, string actor, CancellationToken cancellationToken)
    {
        var normalizedCountry = CompanyCountry.Normalize(countryCode);
        var template = ChartOfAccountsTemplates.ForCountry(normalizedCountry);

        var existingByCode = (await accounts.FindAllByCompanyAsync(companyId, cancellationToken))
            .ToDictionary(a => a.Code, StringComparer.Ordinal);
        var skipped = template.Where(t => existingByCode.ContainsKey(t.Code)).Select(t => t.Code).ToList();
        var created = new List<string>();

        // Por niveles (padres antes que hijas) para que cada hija nazca con el id de su padre ya guardado.
        var pending = template.Where(t => !existingByCode.ContainsKey(t.Code)).ToList();
        while (pending.Count > 0)
        {
            var level = pending
                .Where(t => t.ParentCode is null || existingByCode.ContainsKey(t.ParentCode))
                .ToList();
            if (level.Count == 0)
                throw new InvalidOperationException("La plantilla de cuentas tiene un ciclo o un padre inexistente.");

            var toInsert = level.Select(t => Account.Create(
                companyId, t.Code, t.Name, t.Nature, t.Type,
                t.ParentCode is null ? null : existingByCode[t.ParentCode].Id,
                t.AllowsPosting)).ToList();

            var inserted = await accounts.AddMissingByCodeAsync(companyId, toInsert, insertedAccounts =>
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var account in insertedAccounts)
                    auditTrail.Record(AuditOperation.AccountCreated, companyId, actor, account, now);
            }, cancellationToken);

            foreach (var account in inserted)
            {
                existingByCode[account.Code] = account;
                created.Add(account.Code);
            }
            // Las que otro proceso creó en el medio ya existen: se releen para resolver los padres del nivel siguiente.
            if (inserted.Count < level.Count)
            {
                foreach (var account in await accounts.FindAllByCompanyAsync(companyId, cancellationToken))
                    existingByCode[account.Code] = account;
                skipped.AddRange(level.Where(t => !created.Contains(t.Code)).Select(t => t.Code));
            }
            pending.RemoveAll(t => existingByCode.ContainsKey(t.Code));
        }

        return new ChartOfAccountsTemplateResultDto(
            normalizedCountry, CompanyCountry.BaseCurrencyCodeFor(normalizedCountry), created, skipped);
    }
}
