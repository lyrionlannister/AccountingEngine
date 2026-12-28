using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using AccountingEngine.Desktop.Auth.Models;
using AccountingEngine.Desktop.Shared.Http;

namespace AccountingEngine.Desktop.Auth.Services;

public sealed class AuthService : IAuthService
{
    private readonly HttpClient _http;

    public Session? CurrentSession { get; private set; }
    public event EventHandler? SessionChanged;

    public AuthService(HttpClient http) => _http = http;

    public async Task LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        // El API solo devuelve el token en el cuerpo al cliente de escritorio; el navegador lo recibe en cookie HttpOnly.
        using var request = new HttpRequestMessage(HttpMethod.Post, "auth/login")
        {
            Content = JsonContent.Create(new { email, password }, options: JsonDefaults.Options)
        };
        request.Headers.Add("X-Client", "desktop");
        var response = await _http.SendAsync(request, cancellationToken);
        await response.EnsureApiSuccessAsync(cancellationToken);

        var session = await response.Content.ReadFromJsonAsync<Session>(JsonDefaults.Options, cancellationToken)
            ?? throw new ApiException((int)response.StatusCode, "Respuesta vacía del servidor.");

        // Con verificación en dos pasos pendiente el API manda un reto en vez del token: todavía no hay sesión.
        if (string.IsNullOrEmpty(session.AccessToken))
            throw new ApiException(403,
                "Tu cuenta pide verificación en dos pasos y la versión de escritorio todavía no la admite. Avisa a soporte para poder entrar.");

        CurrentSession = session;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task LogoutAsync(CancellationToken cancellationToken)
    {
        if (CurrentSession is { } session)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "auth/logout");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

            try
            {
                var response = await _http.SendAsync(request, cancellationToken);
                await response.EnsureApiSuccessAsync(cancellationToken);
            }
            catch (ApiException)
            {
                // la sesión local se limpia de todas formas
            }
        }

        CurrentSession = null;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }
}
