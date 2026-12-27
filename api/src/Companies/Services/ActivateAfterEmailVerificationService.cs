using Users.Services;

namespace Companies.Services;

/// <summary>
/// Consume el token de verificación y activa empresa(s) y membresía(s) del
/// dueño que nacieron inactivas esperando la confirmación del correo.
/// </summary>
public sealed class ActivateAfterEmailVerificationService
{
    private readonly AccountSecurityService _accountSecurity;
    private readonly IMembershipRepository _memberships;
    private readonly ICompanyRepository _companies;

    public ActivateAfterEmailVerificationService(
        AccountSecurityService accountSecurity,
        IMembershipRepository memberships,
        ICompanyRepository companies)
    {
        _accountSecurity = accountSecurity;
        _memberships = memberships;
        _companies = companies;
    }

    public async Task<bool> VerifyAndActivateAsync(string token, CancellationToken cancellationToken)
    {
        var userId = await _accountSecurity.VerifyEmailAsync(token, cancellationToken);
        if (userId is null)
            return false;

        var memberships = await _memberships.ListByUserAsync(userId.Value, cancellationToken);
        foreach (var membership in memberships.Where(m => !m.IsActive))
        {
            // Solo el alta pendiente (empresa también inactiva): una membresía revocada no se recupera verificando.
            var company = await _companies.FindByIdAsync(membership.CompanyId, cancellationToken);
            if (company is null || company.IsActive)
                continue;

            membership.Activate();
            await _memberships.SaveAsync(membership, cancellationToken);
            company.Activate();
            await _companies.SaveAsync(company, cancellationToken);
        }

        return true;
    }
}
