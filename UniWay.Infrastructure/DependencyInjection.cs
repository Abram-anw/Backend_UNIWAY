using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UniWay.Application.Common.Interfaces;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Application.Features.Authentication.Services;
using UniWay.Infrastructure.Identity;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Repositories;
using UniWay.Infrastructure.Persistence.Seed;

namespace UniWay.Infrastructure;

/// <summary>
/// Single registration entry point for infrastructure. WebApi will call
/// AddInfrastructure(configuration) in Phase D; implementations never live in Application.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<UniWayDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<RefreshTokenOptions>(configuration.GetSection(RefreshTokenOptions.SectionName));

        services.AddScoped<IUserAccountRepository, UserAccountRepository>();
        services.AddScoped<IPasswordHashService, PasswordHashService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IDevAccountSeeder, DevAccountSeeder>();

        return services;
    }
}
