using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace Api.Security;

public sealed class JwtTokenIssuer
{
    public const string Issuer = "AccountingEngine.Api";
    public const string Audience = "AccountingEngine.Api";
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private readonly SymmetricSecurityKey _signingKey;

    public JwtTokenIssuer(IConfiguration configuration)
    {
        var key = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Missing configuration 'Jwt:SigningKey'.");

        _signingKey = new SymmetricSecurityKey(Convert.FromBase64String(key))
        {
            KeyId = configuration["Jwt:KeyId"] ?? "v1"
        };
    }

    public string IssueAccessToken(long userId, Guid sessionId) =>
        Issue(userId, sessionId, Lifetime, scope: null);

    /// <summary>Ticket efímero (60 s) solo para el hub de SignalR: si queda en un log, no sirve para la API.</summary>
    public string IssueHubTicket(long userId, Guid sessionId) =>
        Issue(userId, sessionId, TimeSpan.FromSeconds(60), scope: SessionClaims.HubScope);

    private string Issue(long userId, Guid sessionId, TimeSpan lifetime, string? scope)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(SessionClaims.SessionId, sessionId.ToString())
        };
        if (scope is not null)
            claims.Add(new Claim(SessionClaims.Scope, scope));

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            expires: DateTime.UtcNow.Add(lifetime),
            signingCredentials: new SigningCredentials(_signingKey, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
