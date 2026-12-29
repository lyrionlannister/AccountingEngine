using System.Net;
using System.Threading.RateLimiting;
using Accounting;
using Api.ExceptionHandling;
using Api.Hubs;
using Api.Middleware;
using Api.Security;
using Api.Workers;
using Auth;
using Auth.Services;
using Companies;
using Companies.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Users;

var builder = WebApplication.CreateBuilder(args);

var jwtSigningKey = builder.Configuration["Jwt:SigningKey"]
    ?? throw new InvalidOperationException("Missing configuration 'Jwt:SigningKey'.");
var jwtSigningKeyBytes = Convert.FromBase64String(jwtSigningKey);
if (jwtSigningKeyBytes.Length < 32)
    throw new InvalidOperationException("'Jwt:SigningKey' must decode to at least 32 bytes (256 bits) for HS256.");

builder.Services.AddOpenApi();
builder.Services.AddUsersModule(builder.Configuration);
builder.Services.AddCompaniesModule(builder.Configuration);
builder.Services.AddAccountingModule(builder.Configuration);
builder.Services.AddAuthModule(builder.Configuration);

builder.Services.AddSingleton<JwtTokenIssuer>();
builder.Services.AddSingleton<Api.RateLimiting.LoginAccountRateLimiter>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<TurnstileVerifier>();
builder.Services.AddScoped<ISessionExpiryNotifier, SignalRSessionExpiryNotifier>();
builder.Services.AddScoped<Accounting.Notifications.INotificationPushNotifier, SignalRNotificationPushNotifier>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = JwtTokenIssuer.Issuer,
            ValidateAudience = true,
            ValidAudience = JwtTokenIssuer.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromMinutes(1),
            IssuerSigningKeys = SigningKeys(builder.Configuration, jwtSigningKeyBytes)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Ticket efímero de hub (60 s, scope=hub): lo único que se acepta por query string.
                var ticket = context.Request.Query["ticket"];
                if (!string.IsNullOrEmpty(ticket) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    context.Token = ticket;
                // El header Authorization (escritorio) tiene prioridad; el navegador usa la cookie HttpOnly.
                // El JWT de acceso nunca se acepta en la query string: quedaría en logs de proxies.
                else if (string.IsNullOrEmpty(context.Request.Headers.Authorization)
                    && context.Request.Cookies.TryGetValue(AuthCookie.Name, out var cookieToken)
                    && !string.IsNullOrEmpty(cookieToken))
                    context.Token = cookieToken;

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 2 * 1024 * 1024);

builder.Services.AddScoped<Api.Security.CompanyContextFilter>();
builder.Services.AddControllers(options => options.Filters.AddService<Api.Security.CompanyContextFilter>());
builder.Services.AddSignalR();
builder.Services.AddHostedService<ReminderWorker>();

builder.Services.AddExceptionHandler<AccountingExceptionHandler>();
builder.Services.AddExceptionHandler<CompaniesExceptionHandler>();
builder.Services.AddExceptionHandler<UsersExceptionHandler>();
builder.Services.AddExceptionHandler<AuthExceptionHandler>();
builder.Services.AddExceptionHandler<ApiContractExceptionHandler>();
builder.Services.AddExceptionHandler<FallbackExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Límite global: por usuario autenticado, o por IP si es anónimo.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value
                          ?? httpContext.Connection.RemoteIpAddress?.ToString()
                          ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = 300,
                QueueLimit = 0
            }));

    options.AddPolicy("expensive", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value
                      ?? httpContext.Connection.RemoteIpAddress?.ToString()
                      ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 10,
            QueueLimit = 0
        }));

    // Chat del agente: cada turno llama al proveedor de IA; 20/min por usuario.
    options.AddPolicy("agent-chat", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value
                      ?? httpContext.Connection.RemoteIpAddress?.ToString()
                      ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 20,
            QueueLimit = 0
        }));

    // MCP externo: anónimo para la sesión, así que la partición es la IP.
    // Encima va el límite por credencial en la puerta MCP.
    options.AddPolicy("mcp", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 120,
            QueueLimit = 0
        }));

    options.AddPolicy("login", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(15),
            PermitLimit = 10,
            QueueLimit = 0
        }));

    options.AddPolicy("account-recovery", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromHours(1),
            PermitLimit = 5,
            QueueLimit = 0
        }));

    options.AddPolicy("webhooks", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            PermitLimit = 120,
            QueueLimit = 0
        }));

    options.AddPolicy("register", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            Window = TimeSpan.FromHours(1),
            PermitLimit = 5,
            QueueLimit = 0
        }));
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Parse("172.28.0.10"));
});

var app = builder.Build();

var platformAdminEmail = app.Configuration["PlatformAdmin:Email"];
if (!string.IsNullOrWhiteSpace(platformAdminEmail))
{
    using var platformAdminScope = app.Services.CreateScope();
    await platformAdminScope.ServiceProvider.GetRequiredService<PlatformAdministratorBootstrapService>()
        .EnsureSeededAsync(platformAdminEmail, app.Configuration["PlatformAdmin:Password"], CancellationToken.None);
}

app.UseExceptionHandler();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseMiddleware<OriginCheckMiddleware>();
app.UseRateLimiter();

app.UseAuthentication();
app.UseMiddleware<SessionValidationMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<SessionHub>("/hubs/sessions");

app.Run();

static IEnumerable<SymmetricSecurityKey> SigningKeys(IConfiguration configuration, byte[] currentKeyBytes)
{
    yield return new SymmetricSecurityKey(currentKeyBytes) { KeyId = configuration["Jwt:KeyId"] ?? "v1" };

    // Rotación: durante la ventana de cambio se acepta también la clave anterior.
    var previous = configuration["Jwt:PreviousSigningKey"];
    if (!string.IsNullOrWhiteSpace(previous))
        yield return new SymmetricSecurityKey(Convert.FromBase64String(previous))
        {
            KeyId = configuration["Jwt:PreviousKeyId"] ?? "v0"
        };
}

public partial class Program;
