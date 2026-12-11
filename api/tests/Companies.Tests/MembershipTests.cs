using Companies.Domain;
using Companies.Domain.Enums;

namespace Companies.Tests;

public class MembershipTests
{
    [Fact]
    public void Create_WithValidData_SetsProperties()
    {
        var grantedAt = DateTimeOffset.UtcNow;

        var membership = Membership.Create(1, 2, CompanyMembershipRole.Admin, grantedAt);

        Assert.Equal(1, membership.UserId);
        Assert.Equal(2, membership.CompanyId);
        Assert.Equal(CompanyMembershipRole.Admin, membership.Role);
        Assert.Equal(grantedAt, membership.GrantedAt);
        Assert.True(membership.IsActive);
    }

    [Fact]
    public void Create_WithNonPositiveUserId_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Membership.Create(0, 1, CompanyMembershipRole.Viewer, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_WithNonPositiveCompanyId_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Membership.Create(1, 0, CompanyMembershipRole.Viewer, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Revoke_SetsIsActiveFalse()
    {
        var membership = Membership.Create(1, 2, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow);

        membership.Revoke();

        Assert.False(membership.IsActive);
    }

    [Fact]
    public void Reactivate_RevokedMembership_RestoresAccessWithTheNewRoleAndDate()
    {
        var membership = Membership.Create(1, 2, CompanyMembershipRole.Admin, DateTimeOffset.UtcNow.AddDays(-10));
        membership.Revoke();
        var now = DateTimeOffset.UtcNow;

        membership.Reactivate(CompanyMembershipRole.Viewer, now);

        Assert.True(membership.IsActive);
        Assert.Equal(CompanyMembershipRole.Viewer, membership.Role);
        Assert.Equal(now, membership.GrantedAt);
    }

    [Fact]
    public void Reactivate_ActiveMembership_Throws()
    {
        var membership = Membership.Create(1, 2, CompanyMembershipRole.Viewer, DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => membership.Reactivate(CompanyMembershipRole.Admin, DateTimeOffset.UtcNow));
    }
}
