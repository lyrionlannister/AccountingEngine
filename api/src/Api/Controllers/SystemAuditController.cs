using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.Contracts;
using Auth.DTOs;
using Auth.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;
using Shared.Auditing;

namespace Api.Controllers;

/// <summary>
/// Auditoría del sistema (identidad y accesos), solo lectura: no hay endpoints que la escriban ni la modifiquen.
/// </summary>
[ApiController]
[Authorize]
[Tags("System Audit")]
public sealed class SystemAuditController(SystemAuditQueryService systemAudit, ICurrentCompanyContext currentCompany) : ControllerBase
{
    /// <summary>Eventos donde el usuario de la sesión es actor o afectado.</summary>
    [HttpGet("api/audit/system/mine")]
    public Task<ActionResult<PagedResult<SystemAuditEntryDto>>> GetMine(
        [FromQuery] SystemAuditEventType? type, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken) =>
        PageAsync(page, pageSize, (p, s) =>
            systemAudit.ListMineAsync(UserId(), new SystemAuditFilter(type, from, to), p, s, cancellationToken));

    /// <summary>Eventos de la empresa (solo admin de esa empresa).</summary>
    [HttpGet("api/companies/{companyPublicId:guid}/system-audit")]
    public Task<ActionResult<PagedResult<SystemAuditEntryDto>>> GetForCompany(
        [FromQuery] SystemAuditEventType? type, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken) =>
        PageAsync(page, pageSize, (p, s) =>
            systemAudit.ListForCompanyAsync(currentCompany, new SystemAuditFilter(type, from, to), p, s, cancellationToken));

    /// <summary>Todos los eventos (solo admin de plataforma).</summary>
    [HttpGet("api/audit/system")]
    public Task<ActionResult<PagedResult<SystemAuditEntryDto>>> GetAll(
        [FromQuery] SystemAuditEventType? type, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken) =>
        PageAsync(page, pageSize, (p, s) =>
            systemAudit.ListAllAsync(UserId(), new SystemAuditFilter(type, from, to), p, s, cancellationToken));

    private static async Task<ActionResult<PagedResult<SystemAuditEntryDto>>> PageAsync(
        int? page, int? pageSize,
        Func<int, int, Task<(IReadOnlyList<SystemAuditEntryDto> Items, int TotalItems)>> list)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);
        var (items, totalItems) = await list(validatedPage, validatedPageSize);
        return new PagedResult<SystemAuditEntryDto>(items, validatedPage, validatedPageSize, totalItems);
    }

    private long UserId() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
}
