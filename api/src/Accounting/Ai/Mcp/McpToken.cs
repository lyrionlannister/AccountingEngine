using System.Security.Cryptography;
using System.Text;

namespace Accounting.Ai.Mcp;

/// <summary>
/// Formato del token MCP: <c>esq_mcp_</c> más 32 bytes aleatorios en
/// base64url. El prefijo hace reconocible una filtración (escáneres de
/// secretos, logs) y permite rechazar de entrada cualquier otro Bearer
/// —incluido un JWT de sesión, que nunca sirve aquí— sin tocar la base de
/// datos. En BD solo vive el SHA-256: con 256 bits de entropía no hace falta
/// un hash lento de contraseñas y la búsqueda por hash es directa.
/// </summary>
public static class McpToken
{
    public const string Prefix = "esq_mcp_";

    /// <summary>Caracteres del token que se guardan visibles para identificar la credencial.</summary>
    public const int VisiblePrefixLength = 16;

    private const int RandomBytes = 32;

    public static string Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(RandomBytes);
        var body = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return Prefix + body;
    }

    /// <summary>Forma esperada, sin consultar BD: prefijo propio, largo y alfabeto base64url.</summary>
    public static bool HasValidShape(string? token)
    {
        if (string.IsNullOrEmpty(token) || !token.StartsWith(Prefix, StringComparison.Ordinal))
            return false;
        var body = token.AsSpan(Prefix.Length);
        if (body.Length is < 40 or > 64)
            return false;
        foreach (var c in body)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
                return false;
        }
        return true;
    }

    public static string VisiblePrefixOf(string token) =>
        token.Length <= VisiblePrefixLength ? token : token[..VisiblePrefixLength];

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
