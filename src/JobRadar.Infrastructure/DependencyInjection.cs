using JobRadar.Application.Abstractions;
using JobRadar.Domain.Interfaces;
using JobRadar.Infrastructure.Http;
using JobRadar.Infrastructure.Persistence;
using JobRadar.Infrastructure.Persistence.Repositories;
using JobRadar.Infrastructure.Services;
using JobRadar.Infrastructure.Sources;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobRadar.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString("DefaultConnection")));

        services.AddDataProtection()
            .SetApplicationName("JobRadar")
            .PersistKeysToDbContext<AppDbContext>();

        services.AddScoped<IJobRepository, JobRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IFavoriteRepository, FavoriteRepository>();
        services.AddScoped<IJobAlertRepository, JobAlertRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.AddScoped<ITokenService, TokenService>();
        services.AddSingleton<IResumeTextExtractor, ResumeTextExtractor>();
        if (!string.IsNullOrWhiteSpace(configuration["Smtp:Host"]))
            services.AddSingleton<IEmailService, SmtpEmailService>();
        else
            services.AddSingleton<IEmailService, MockEmailService>();

        services.AddTransient<ResilientRetryHandler>();
        services.AddHttpClient<RemoteOkSource>(c => c.Timeout = TimeSpan.FromSeconds(30))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<AdzunaSource>(c => c.Timeout = TimeSpan.FromSeconds(30))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<RemotiveSource>(c => c.Timeout = TimeSpan.FromSeconds(30))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<CareerNestSource>(c => c.Timeout = TimeSpan.FromSeconds(30))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<JobsBaseSource>(c => c.Timeout = TimeSpan.FromSeconds(30))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<GreenhouseSource>(c => c.Timeout = TimeSpan.FromSeconds(25))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<LeverSource>(c => c.Timeout = TimeSpan.FromSeconds(25))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<AshbySource>(c => c.Timeout = TimeSpan.FromSeconds(25))
            .AddHttpMessageHandler<ResilientRetryHandler>();
        services.AddHttpClient<IExternalJobImporter, ExternalJobImporter>(c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(5)
            });

        services.AddTransient<IJobSource, RemoteOkSource>();
        services.AddTransient<IJobSource, AdzunaSource>();
        services.AddTransient<IJobSource, RemotiveSource>();
        services.AddTransient<IJobSource, CareerNestSource>();
        services.AddTransient<IJobSource, JobsBaseSource>();
        services.AddTransient<IJobSource, GreenhouseSource>();
        services.AddTransient<IJobSource, LeverSource>();
        services.AddTransient<IJobSource, AshbySource>();

        return services;
    }
}
