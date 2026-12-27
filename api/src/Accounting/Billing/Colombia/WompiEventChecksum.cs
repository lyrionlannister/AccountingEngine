using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Accounting.Billing.Colombia;

/// <summary>
/// Checksum de eventos Wompi (docs.wompi.co/docs/colombia/eventos): SHA256 de los valores de
/// signature.properties en orden + timestamp + secreto de eventos. Las properties se leen de cada
/// evento, nunca se asumen fijas. Comparación en tiempo constante.
/// </summary>
public static class WompiEventChecksum
{
    public static bool IsValid(JsonElement root, string eventsSecret)
    {
        if (!root.TryGetProperty("signature", out var signature)
            || !signature.TryGetProperty("properties", out var properties)
            || properties.ValueKind != JsonValueKind.Array
            || !signature.TryGetProperty("checksum", out var checksumElement)
            || checksumElement.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("data", out var data)
            || !root.TryGetProperty("timestamp", out var timestamp))
            return false;

        var builder = new StringBuilder();
        foreach (var property in properties.EnumerateArray())
        {
            var path = property.GetString();
            if (string.IsNullOrWhiteSpace(path)) return false;
            var value = ResolvePath(data, path);
            if (value is null) return false;
            builder.Append(value);
        }
        builder.Append(timestamp.ValueKind == JsonValueKind.Number
            ? timestamp.GetRawText()
            : timestamp.GetString());
        builder.Append(eventsSecret);

        var computed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
        var received = checksumElement.GetString() ?? string.Empty;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(computed.ToLowerInvariant()),
            Encoding.UTF8.GetBytes(received.ToLowerInvariant()));
    }

    private static string? ResolvePath(JsonElement data, string path)
    {
        var current = data;
        foreach (var segment in path.Split('.'))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
                return null;
        }
        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString(),
            JsonValueKind.Number => current.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }
}
