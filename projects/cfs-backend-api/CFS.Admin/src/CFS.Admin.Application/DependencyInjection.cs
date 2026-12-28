using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CFS.Admin.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddValidatorsFromAssembly(assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(Common.ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(Common.RequestLoggingBehavior<,>));
        services.TryAddSingleton<Authentication.IAccessTokenValidationCache>(Authentication.NullAccessTokenValidationCache.Instance);
        services.AddScoped<Authentication.IAccessTokenValidator, Authentication.AccessTokenValidator>();
        return services;
    }
}
