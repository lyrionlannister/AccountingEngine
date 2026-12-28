using Companies.Domain.Enums;

namespace Companies.Domain;

public sealed class Membership
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long UserId { get; private set; }
    public long CompanyId { get; private set; }
    public CompanyMembershipRole Role { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset GrantedAt { get; private set; }

    private Membership()
    {
    }

    public static Membership Create(long userId, long companyId, CompanyMembershipRole role, DateTimeOffset grantedAt, bool isActive = true)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId), "UserId must be positive.");
        if (companyId <= 0)
            throw new ArgumentOutOfRangeException(nameof(companyId), "CompanyId must be positive.");

        return new Membership
        {
            UserId = userId,
            CompanyId = companyId,
            Role = role,
            IsActive = isActive,
            GrantedAt = grantedAt
        };
    }

    public void Revoke() => IsActive = false;

    public void Activate() => IsActive = true;

    public void ChangeRole(CompanyMembershipRole role)
    {
        if (!IsActive)
            throw new InvalidOperationException("Cannot change the role of a revoked membership.");

        Role = role;
    }

    /// <summary>Vuelve a dar acceso a una membresía revocada (la fila es única por usuario y empresa).</summary>
    public void Reactivate(CompanyMembershipRole role, DateTimeOffset grantedAt)
    {
        if (IsActive)
            throw new InvalidOperationException("Membership is already active.");

        Role = role;
        IsActive = true;
        GrantedAt = grantedAt;
    }
}
