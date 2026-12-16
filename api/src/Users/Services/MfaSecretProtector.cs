using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Users.Services;

/// <summary>
/// Cifra el secreto TOTP en reposo con AES-256-GCM. Clave: Mfa:EncryptionKey
/// (base64 de 32 bytes), distinta de la de firma JWT. En desarrollo, si falta,
/// se deriva de Jwt:SigningKey con HKDF para no bloquear el flujo local; en
/// producción debe configurarse la clave propia (ver checklist de despliegue).
/// </summary>
public sealed class MfaSecretProtector
{
    private readonly byte[] _key;

    public MfaSecretProtector(IConfiguration configuration)
    {
        var configured = configuration["Mfa:EncryptionKey"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            _key = Convert.FromBase64String(configured);
            if (_key.Length != 32)
                throw new InvalidOperationException("'Mfa:EncryptionKey' must decode to 32 bytes.");
            return;
        }

        var jwtKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Missing configuration 'Mfa:EncryptionKey' (or 'Jwt:SigningKey' in development).");
        _key = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Convert.FromBase64String(jwtKey),
            32,
            salt: Encoding.UTF8.GetBytes("esquadra-mfa"),
            info: Encoding.UTF8.GetBytes("totp-secret-encryption"));
    }

    public string Protect(string plainSecret)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(plainSecret);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    public string Unprotect(string protectedSecret)
    {
        var all = Convert.FromBase64String(protectedSecret);
        var nonce = all[..12];
        var tag = all[12..28];
        var cipher = all[28..];
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}
