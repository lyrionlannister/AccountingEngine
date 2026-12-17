using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace Accounting.Invoicing;

/// <summary>Cifrado de credenciales de proveedor en reposo. La llave vive en configuración/secretos, no en BD.</summary>
public interface ICredentialProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedValue);
}

/// <summary>AES-256-GCM con nonce aleatorio por valor. Llave: Invoicing:CredentialEncryptionKey (base64, 32 bytes).</summary>
public sealed class AesGcmCredentialProtector(IConfiguration configuration) : ICredentialProtector
{
    private byte[] Key()
    {
        var raw = configuration["Invoicing:CredentialEncryptionKey"]
            ?? throw new InvalidOperationException("Falta configuración 'Invoicing:CredentialEncryptionKey' (base64 de 32 bytes).");
        var key = Convert.FromBase64String(raw);
        if (key.Length != 32) throw new InvalidOperationException("'Invoicing:CredentialEncryptionKey' debe decodificar a 32 bytes.");
        return key;
    }

    public string Protect(string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(Key(), 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    public string Unprotect(string protectedValue)
    {
        var all = Convert.FromBase64String(protectedValue);
        var nonce = all[..12]; var tag = all[12..28]; var cipher = all[28..];
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(Key(), 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}
