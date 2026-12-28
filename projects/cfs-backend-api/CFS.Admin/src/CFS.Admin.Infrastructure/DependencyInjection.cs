using CFS.Admin.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.Admin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));
        services.Configure<SmtpOptions>(configuration.GetSection("Smtp"));
        services.Configure<PasswordResetOptions>(configuration.GetSection("PasswordReset"));
        services.AddDbContextPool<AdminDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("AdminDb"),
            npgsql =>
            {
                npgsql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
                npgsql.CommandTimeout(60);
            }), poolSize: 128);
        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<PasswordService>();
        services.AddSingleton<IPasswordService>(sp => sp.GetRequiredService<PasswordService>());
        services.AddSingleton<TokenService>();
        services.AddSingleton<ITokenService>(sp => sp.GetRequiredService<TokenService>());
        services.AddSingleton<IJwtValidationKeyProvider>(sp => sp.GetRequiredService<TokenService>());
        services.AddSingleton<IAuthenticationSettings, AuthenticationSettings>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuditLogReportReader, AuditLogReportReader>();
        services.AddSingleton<IPasswordResetNotifier, PasswordResetNotifier>();
        return services;
    }
}
