using Users.Services;

namespace Users.Tests;

public class TotpServiceTests
{
    // Vector RFC 6238: clave ASCII "12345678901234567890", T=59 -> 94287082 (8 dígitos), 6 dígitos: 287082.
    [Fact]
    public void Verify_Rfc6238Vector_Passes()
    {
        var secret = TotpService.ToBase32(System.Text.Encoding.ASCII.GetBytes("12345678901234567890"));
        var at = DateTimeOffset.FromUnixTimeSeconds(59);

        Assert.True(TotpService.Verify(secret, "287082", at));
        Assert.False(TotpService.Verify(secret, "000000", at));
    }

    [Fact]
    public void GenerateSecret_RoundTripsBase32()
    {
        var secret = TotpService.GenerateSecret();
        Assert.Equal(20, TotpService.FromBase32(secret).Length);
    }
}
