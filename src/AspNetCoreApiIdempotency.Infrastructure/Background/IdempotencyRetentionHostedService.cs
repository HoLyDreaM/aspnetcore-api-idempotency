using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Application.Options;
using AspNetCoreApiIdempotency.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AspNetCoreApiIdempotency.Infrastructure.Background;

public sealed class IdempotencyRetentionHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<IdempotencyOptions> _options;
    private readonly ILogger<IdempotencyRetentionHostedService> _logger;

    public IdempotencyRetentionHostedService(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<IdempotencyOptions> options,
        ILogger<IdempotencyRetentionHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var options = _options.CurrentValue;
            try
            {
                await RunCleanupAsync(options, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Idempotency retention temizliği başarısız oldu.");
            }

            var delay = TimeSpan.FromMinutes(Math.Max(1, options.CleanupIntervalMinutes));
            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Tek seferlik cleanup (test ve manuel tetikleme için).
    /// </summary>
    public Task<IdempotencyRetentionCleanup.Result> RunCleanupOnceAsync(CancellationToken cancellationToken = default)
        => RunCleanupAsync(_options.CurrentValue, cancellationToken);

    private async Task<IdempotencyRetentionCleanup.Result> RunCleanupAsync(
        IdempotencyOptions options,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var metrics = scope.ServiceProvider.GetRequiredService<IIdempotencyMetrics>();
        return await IdempotencyRetentionCleanup.ExecuteAsync(db, options, metrics, _logger, cancellationToken);
    }
}
