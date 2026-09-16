using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Application.Options;
using AspNetCoreApiIdempotency.Infrastructure.Background;
using AspNetCoreApiIdempotency.Infrastructure.Idempotency;
using AspNetCoreApiIdempotency.Infrastructure.Persistence;
using AspNetCoreApiIdempotency.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreApiIdempotency.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IdempotencyOptions>(configuration.GetSection(IdempotencyOptions.SectionName));

        var options = configuration.GetSection(IdempotencyOptions.SectionName).Get<IdempotencyOptions>()
                      ?? new IdempotencyOptions();

        var connectionString = configuration.GetConnectionString("Default")
                               ?? "Server=(localdb)\\mssqllocaldb;Database=AspNetCoreApiIdempotency;Trusted_Connection=True;TrustServerCertificate=True";

        services.AddDbContext<AppDbContext>(db =>
        {
            if (options.UseSqliteFallback)
            {
                db.UseSqlite(connectionString);
            }
            else
            {
                db.UseSqlServer(connectionString);
            }
        });

        services.AddScoped<IIdempotencyService, IdempotencyService>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<IIdempotencyMetrics, IdempotencyMetrics>();
        services.AddHostedService<IdempotencyRetentionHostedService>();

        return services;
    }
}
