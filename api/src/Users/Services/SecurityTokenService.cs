using System.Security.Cryptography;
using System.Text;
using Users.Domain;

namespace Users.Services;

/// <summary>
/// Emite y consume tokens de un solo uso. El valor en claro (256 bits) solo
/// existe en el correo; en BD queda su SHA-256. Emitir uno nuevo invalida
/// los pendientes del mismo propósito.
/// </summary>
public sealed class SecurityTokenService
{
    private readonly IUserRepository _users;

    public SecurityTokenService(IUserRepository users) => _users = users;

    public async Task<string> IssueAsync(long userId, string purpose, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await _users.InvalidateSecurityTokensAsync(userId, purpose, now, cancellationToken);

        var plain = Base64Url(RandomNumberGenerator.GetBytes(32));
        var token = UserSecurityToken.Create(userId, purpose, Hash(plain), now.Add(lifetime), now);
        await _users.AddSecurityTokenAsync(token, cancellationToken);
        return plain;
    }

    /// <returns>El userId si el token es válido; null si no existe, expiró o ya se usó.</returns>
    public async Task<long?> ConsumeAsync(string plainToken, string purpose, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plainToken))
            return null;

        var token = await _users.FindSecurityTokenByHashAsync(Hash(plainToken.Trim()), cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (token is null || token.Purpose != purpose || !token.IsUsableAt(now))
            return null;

        token.MarkUsed(now);
        await _users.SaveSecurityTokenAsync(token, cancellationToken);
        return token.UserId;
    }

    /// <summary>Valida sin consumir (para no quemar el token si la nueva contraseña es débil).</summary>
    public async Task<long?> PeekAsync(string plainToken, string purpose, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plainToken))
            return null;

        var token = await _users.FindSecurityTokenByHashAsync(Hash(plainToken.Trim()), cancellationToken);
        return token is not null && token.Purpose == purpose && token.IsUsableAt(DateTimeOffset.UtcNow)
            ? token.UserId
            : null;
    }

    internal static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
