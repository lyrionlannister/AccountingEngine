using Users.Services;

namespace Users.Tests;

public class PasswordPolicyTests
{
    [Fact]
    public void Validate_ShortPassword_Throws()
    {
        Assert.Throws<WeakPasswordException>(() => PasswordPolicy.Validate("corta123", "a@b.co"));
    }

    [Fact]
    public void Validate_CommonPassword_Throws()
    {
        Assert.Throws<WeakPasswordException>(() => PasswordPolicy.Validate("password1234", "a@b.co"));
    }

    [Fact]
    public void Validate_PasswordContainingEmail_Throws()
    {
        Assert.Throws<WeakPasswordException>(() =>
            PasswordPolicy.Validate("luisguzman-clave-larga", "luisguzman@example.com"));
    }

    [Fact]
    public void Validate_LongPassphrase_Passes()
    {
        PasswordPolicy.Validate("mi frase larga de contabilidad", "a@b.co");
    }

    [Fact]
    public void DummyHash_VerifiesOnlyAgainstItsOwnPassword()
    {
        Assert.False(PasswordHasher.Verify("cualquier-clave-larga", PasswordHasher.DummyHash));
    }
}
