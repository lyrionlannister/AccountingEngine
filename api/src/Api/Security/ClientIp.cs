using Microsoft.AspNetCore.Http;

namespace Api.Security;

/// <summary>IP del cliente tal como la usa la regla de sesión (IPv4 mapeada a IPv6 se normaliza a IPv4).</summary>
public static class ClientIp
{
    public static string From(HttpContext context)
    {
        var remoteIp = context.Connection.RemoteIpAddress
            ?? throw new InvalidOperationException("Request has no RemoteIpAddress.");
        return (remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp).ToString();
    }
}
