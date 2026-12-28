using Companies.Domain;
using Companies.Domain.Enums;
using Companies.DTOs;
using Microsoft.Extensions.Configuration;
using Shared.Auditing;
using Users.DTOs;
using Users.Services;

namespace Companies.Services;

public sealed class RegisterTenantWithOwnerService
{
    private readonly ITenantRepository _tenants;
    private readonly IUserRepositoryFactory _userRepositoryFactory;
    private readonly ISystemAuditWriter _audit;
    private readonly AccountSecurityService? _accountSecurity;
    private readonly IConfiguration? _configuration;

    public RegisterTenantWithOwnerService(
        ITenantRepository tenants,
        IUserRepositoryFactory userRepositoryFactory,
        ISystemAuditWriter audit,
        AccountSecurityService? accountSecurity = null,
        IConfiguration? configuration = null)
    {
        _tenants = tenants;
        _userRepositoryFactory = userRepositoryFactory;
        _audit = audit;
        _accountSecurity = accountSecurity;
        _configuration = configuration;
    }

    public async Task<RegisterTenantWithOwnerResult> RegisterAsync(
        RegisterTenantWithOwnerRequest request, CancellationToken cancellationToken)
    {
        // Antes de tocar el correo: si no, un país inválido respondería distinto según el correo ya exista o no.
        var countryCode = SupportedCountryGuard.NormalizeOrThrow(request.CountryCode);

        // Con verificación obligatoria, empresa y membresía nacen inactivas:
        // el tenant no opera hasta que el dueño confirma su correo.
        var requireVerification = SecurityOptions.RequireEmailVerification(_configuration);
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
            createCompany: tenantId => Company.Create(
                tenantId, request.CompanyName, countryCode, isActive: !requireVerification),
            createMembership: companyId => Membership.Create(
                ownerUserId, companyId, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow,
                isActive: !requireVerification),
            cancellationToken,
            // Si la auditoría falla, el alta completa se revierte: no hay cuentas sin su evento de registro.
            beforeCommit: (connection, transaction, companyId, ct) => _audit.WriteAsync(
                new SystemAuditEvent(
                    SystemAuditEventType.UserRegistered, ownerUserId, request.Email, ownerUserId, request.Email, companyId, request.Ip,
                    new Dictionary<string, string> { ["empresa"] = request.CompanyName, ["grupo"] = request.TenantName }),
                connection, transaction, ct));

        // Post-commit: nunca enviar el correo dentro de la transacción.
        if (_accountSecurity is not null)
            await _accountSecurity.SendEmailVerificationAsync(ownerUserId, request.Email, cancellationToken);

        return new RegisterTenantWithOwnerResult(
            result.OwnerPublicId, result.Tenant.PublicId, result.Company.PublicId, result.Membership.PublicId,
            result.Company.Id, result.Company.CountryCode);
    }
}
