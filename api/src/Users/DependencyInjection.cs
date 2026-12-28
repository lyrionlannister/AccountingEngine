using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Users.Persistence;
using Users.Mail;
using Users.Repositories;
using Users.Services;

namespace Users;

public static class DependencyInjection
{
    public static IServiceCollection AddUsersModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Users") ?? configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing connection string 'Default'.");

        services.AddDbContext<UsersDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserRepositoryFactory, UserRepositoryFactory>();
        services.AddScoped<RegisterUserService>();
        services.AddScoped<FindUserCredentialsService>();
        services.AddScoped<FindUserEmailService>();
        services.AddScoped<SecurityTokenService>();
        services.AddScoped<AccountSecurityService>();
        services.AddScoped<MfaService>();
        services.AddSingleton<MfaSecretProtector>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        return services;
    }
}
