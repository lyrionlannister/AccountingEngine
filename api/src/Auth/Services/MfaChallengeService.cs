using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Auth.Services;

/// <summary>
/// Desafío MFA de corta vida (5 min) y un solo uso, firmado con HMAC-SHA256
/// derivado de la clave JWT. No es una sesión: solo autoriza completar el
/// segundo factor (o enrolarlo si es obligatorio).
/// </summary>
public sealed class MfaChallengeService
{
    public const string VerifyPurpose = "mfa-verify";
    public const string EnrollPurpose = "mfa-enroll";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly byte[] _key;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _consumed = new();

    public MfaChallengeService(IConfiguration configuration)
    {
        var jwtKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Missing configuration 'Jwt:SigningKey'.");
        _key = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Convert.FromBase64String(jwtKey),
            32,
            salt: Encoding.UTF8.GetBytes("esquadra-mfa-challenge"),
            info: Encoding.UTF8.GetBytes("login-second-factor"));
    }

    public string Issue(long userId, string purpose)
    {
        var expires = DateTimeOffset.UtcNow.Add(Lifetime).ToUnixTimeSeconds();
        var jti = Guid.NewGuid().ToString("N");
        var payload = $"{userId}.{purpose}.{expires}.{jti}";
        return $"{Base64Url(Encoding.UTF8.GetBytes(payload))}.{Base64Url(Sign(payload))}";
    }

    /// <returns>El userId si el desafío es válido y no se había usado.</returns>
    public long? Consume(string challenge, string expectedPurpose)
    {
        var parts = challenge.Split('.');
        if (parts.Length != 2)
            return null;

        string payload;
        try
        {
            payload = Encoding.UTF8.GetString(FromBase64Url(parts[0]));
        }
        catch (FormatException)
        {
            return null;
        }

        var expectedSignature = Base64Url(Sign(payload));
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(expectedSignature), Encoding.ASCII.GetBytes(parts[1])))
            return null;

        var fields = payload.Split('.');
        if (fields.Length != 4
            || !long.TryParse(fields[0], out var userId)
            || fields[1] != expectedPurpose
            || !long.TryParse(fields[2], out var expires)
            || DateTimeOffset.FromUnixTimeSeconds(expires) <= DateTimeOffset.UtcNow)
            return null;

        Cleanup();
        return _consumed.TryAdd(fields[3], DateTimeOffset.UtcNow) ? userId : null;
    }

    /// <summary>Valida firma y expiración sin consumir (iniciar enrolamiento).</summary>
    public long? Peek(string challenge, string expectedPurpose)
    {
        var parts = challenge.Split('.');
        if (parts.Length != 2)
            return null;

        string payload;
        try
        {
            payload = Encoding.UTF8.GetString(FromBase64Url(parts[0]));
        }
        catch (FormatException)
        {
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Base64Url(Sign(payload))), Encoding.ASCII.GetBytes(parts[1])))
            return null;

        var fields = payload.Split('.');
        if (fields.Length != 4
            || !long.TryParse(fields[0], out var userId)
            || fields[1] != expectedPurpose
            || !long.TryParse(fields[2], out var expires)
            || DateTimeOffset.FromUnixTimeSeconds(expires) <= DateTimeOffset.UtcNow)
            return null;

        return userId;
    }

    private byte[] Sign(string payload)
    {
        using var hmac = new HMACSHA256(_key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
    }

    private void Cleanup()
    {
        var cutoff = DateTimeOffset.UtcNow.Subtract(Lifetime);
        foreach (var entry in _consumed.Where(e => e.Value < cutoff).ToList())
            _consumed.TryRemove(entry.Key, out _);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }
}
