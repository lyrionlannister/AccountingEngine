using System.Text.Json;

namespace Api.Security;

/// <summary>
/// Verificación anti-abuso del registro (Cloudflare Turnstile), configurable
/// por entorno: si Registration:TurnstileSecretKey no está definida no se
/// exige (la verificación de correo sigue siendo la barrera en producción).
/// Nunca se inventan claves.
/// </summary>
public sealed class TurnstileVerifier
{
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClients;
    private readonly ILogger<TurnstileVerifier> _logger;

    public TurnstileVerifier(
        IConfiguration configuration, IHttpClientFactory httpClients, ILogger<TurnstileVerifier> logger)
    {
        _configuration = configuration;
        _httpClients = httpClients;
        _logger = logger;
    }

    public async Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken cancellationToken)
    {
        var secret = _configuration["Registration:TurnstileSecretKey"];
        if (string.IsNullOrWhiteSpace(secret))
            return true;

        if (string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var client = _httpClients.CreateClient();
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["secret"] = secret,
                ["response"] = token,
                ["remoteip"] = remoteIp ?? string.Empty
            });
            using var response = await client.PostAsync(
                "https://challenges.cloudflare.com/turnstile/v0/siteverify", content, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return false;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return document.RootElement.TryGetProperty("success", out var success) && success.GetBoolean();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Fallo verificando Turnstile; se rechaza el registro.");
            return false;
        }
    }
}
