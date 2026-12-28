namespace Api.Security;

public static class AuthCookie
{
    public const string Name = "ae_access";
    public const string ClientHeader = "X-Client";
    public const string DesktopClient = "desktop";

    public static bool IsDesktopClient(HttpRequest request) =>
        string.Equals(request.Headers[ClientHeader], DesktopClient, StringComparison.OrdinalIgnoreCase);

    public static void Append(HttpResponse response, string accessToken) =>
        response.Cookies.Append(Name, accessToken, Options(JwtTokenIssuer.Lifetime));

    public static void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(maxAge: null));

    private static CookieOptions Options(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        MaxAge = maxAge
    };
}
