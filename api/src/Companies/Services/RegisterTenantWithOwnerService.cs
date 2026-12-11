using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;
using Shared.Auditing;
using Users.DTOs;
using Users.Services;

namespace Companies.Services;

public sealed class RegisterTenantWithOwnerService
{
    private readonly ITenantRepository _tenants;
    private readonly IUserRepositoryFactory _userRepositoryFactory;
    private readonly ISystemAuditWriter _audit;

    public RegisterTenantWithOwnerService(
        ITenantRepository tenants, IUserRepositoryFactory userRepositoryFactory, ISystemAuditWriter audit)
    {
        _tenants = tenants;
        _userRepositoryFactory = userRepositoryFactory;
        _audit = audit;
    }

    public async Task<RegisterTenantWithOwnerResult> RegisterAsync(
        RegisterTenantWithOwnerRequest request, CancellationToken cancellationToken)
    {
        var ownerUserId = 0L;

        var result = await _tenants.CreateWithOwnerAsync(
            createOwner: async (connection, transaction, ct) =>
            {
                var repository = _userRepositoryFactory.CreateFor(connection, transaction);
                var registered = await new RegisterUserService(repository)
                    .RegisterAsync(new RegisterUserRequest(request.Email, request.Password), ct);
                ownerUserId = registered.Id;
                return (registered.Id, registered.PublicId);
            },
            createTenant: () => Tenant.Create(request.TenantName),
            createCompany: tenantId => Company.Create(tenantId, request.CompanyName, request.CountryCode),
            createMembership: companyId => Membership.Create(ownerUserId, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow),
            cancellationToken,
            // Si la auditoría falla, el alta completa se revierte: no hay cuentas sin su evento de registro.
            beforeCommit: (connection, transaction, companyId, ct) => _audit.WriteAsync(
                new SystemAuditEvent(
                    SystemAuditEventType.UserRegistered, ownerUserId, request.Email, ownerUserId, request.Email, companyId, request.Ip,
                    new Dictionary<string, string> { ["empresa"] = request.CompanyName, ["grupo"] = request.TenantName }),
                connection, transaction, ct));

        return new RegisterTenantWithOwnerResult(
            result.OwnerPublicId, result.Tenant.PublicId, result.Company.PublicId, result.Membership.PublicId);
    }
}
