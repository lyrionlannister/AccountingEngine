using System.Text.Json;
using Auth.DTOs;
using Auth.Models;
using Companies.Services;
using Shared;

namespace Auth.Services;

/// <summary>
/// Lectura de la auditoría del sistema. Solo lectura: no existe ningún caso de uso que la modifique.
/// Cada usuario ve sus eventos; el admin de una empresa, los de esa empresa; el admin de plataforma, todos.
/// </summary>
public sealed class SystemAuditQueryService(
    ISystemAuditReadRepository audit,
    ICompanyRepository companies,
    IPlatformAdministratorRepository platformAdministrators)
{
    public Task<(IReadOnlyList<SystemAuditEntryDto> Items, int TotalItems)> ListMineAsync(
        long userId, SystemAuditFilter filter, int page, int pageSize, CancellationToken cancellationToken) =>
        ListAsync(SystemAuditVisibility.ForUser(userId), filter, page, pageSize, cancellationToken);

    public Task<(IReadOnlyList<SystemAuditEntryDto> Items, int TotalItems)> ListForCompanyAsync(
        ICurrentCompanyContext currentCompany, SystemAuditFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (currentCompany.Role != "Admin")
            throw new SystemAuditAccessDeniedException();

        return ListAsync(SystemAuditVisibility.ForCompany(currentCompany.CompanyId), filter, page, pageSize, cancellationToken);
    }

    public async Task<(IReadOnlyList<SystemAuditEntryDto> Items, int TotalItems)> ListAllAsync(
        long userId, SystemAuditFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (!await platformAdministrators.IsPlatformAdministratorAsync(userId, cancellationToken))
            throw new SystemAuditAccessDeniedException();

        return await ListAsync(SystemAuditVisibility.Platform, filter, page, pageSize, cancellationToken);
    }

    private async Task<(IReadOnlyList<SystemAuditEntryDto> Items, int TotalItems)> ListAsync(
        SystemAuditVisibility visibility, SystemAuditFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (records, totalItems) = await audit.ListAsync(visibility, filter, page, pageSize, cancellationToken);

        // Una sola consulta para las empresas de la página (no una por fila).
        var companyIds = records.Where(r => r.CompanyId is not null).Select(r => r.CompanyId!.Value).Distinct().ToList();
        var companiesById = companyIds.Count == 0
            ? new Dictionary<long, (Guid PublicId, string Name)>()
            : (await companies.FindByIdsAsync(companyIds, cancellationToken)).ToDictionary(c => c.Id, c => (c.PublicId, c.Name));

        var items = records.Select(r => ToDto(r, companiesById)).ToList();
        return (items, totalItems);
    }

    private static SystemAuditEntryDto ToDto(SystemAuditRecord record, Dictionary<long, (Guid PublicId, string Name)> companiesById)
    {
        (Guid PublicId, string Name)? company =
            record.CompanyId is { } id && companiesById.TryGetValue(id, out var found) ? found : null;

        return new SystemAuditEntryDto(
            record.PublicId,
            record.Type.ToString(),
            record.OccurredAt,
            record.ActorUserId,
            record.ActorEmail,
            record.SubjectUserId,
            record.SubjectEmail,
            company?.PublicId,
            company?.Name,
            record.Ip,
            record.DetailJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(record.DetailJson));
    }
}
