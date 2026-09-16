using AspNetCoreApiIdempotency.Application.Options;
using AspNetCoreApiIdempotency.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace AspNetCoreApiIdempotency.IntegrationTests;

public sealed class IdempotencyWebApplicationFactory : WebApplicationFactory<Program>
{
    private const string SharedSqliteConnectionString =
        "Data Source=AspNetCoreApiIdempotencyTests;Mode=Memory;Cache=Shared";

    private SqliteConnection? _keepAliveConnection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll(typeof(DbContextOptions<AppDbContext>));
            services.RemoveAll(typeof(AppDbContext));
            services.RemoveAll(typeof(IDbContextFactory<AppDbContext>));

            // Bellekte DB'yi canlı tutmak için bir bağlantı açık kalır; her DbContext kendi bağlantısını açar.
            _keepAliveConnection = new SqliteConnection(SharedSqliteConnectionString);
            _keepAliveConnection.Open();

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(SharedSqliteConnectionString));

            services.PostConfigure<IdempotencyOptions>(o =>
            {
                o.UseSqliteFallback = true;
                o.CleanupIntervalMinutes = 60;
                o.ProcessingTimeoutMinutes = 5;
            });
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _keepAliveConnection?.Dispose();
        }
    }
}
