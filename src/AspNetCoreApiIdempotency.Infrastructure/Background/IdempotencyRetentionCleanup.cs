using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Application.Options;
using AspNetCoreApiIdempotency.Domain;
using AspNetCoreApiIdempotency.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AspNetCoreApiIdempotency.Infrastructure.Background;

/// <summary>
/// Süresi dolmuş kayıtları siler; takılı Processing kayıtlarını Failed yapar.
/// Hosted service ve testler tarafından çağrılabilir.
/// </summary>
public static class IdempotencyRetentionCleanup
{
    public sealed record Result(int DeletedCount, int StuckFailedCount);

    public static async Task<Result> ExecuteAsync(
        AppDbContext db,
        IdempotencyOptions options,
        IIdempotencyMetrics metrics,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var retentionCutoff = now.AddDays(-Math.Max(1, options.RetentionDays));
        var timeoutCutoff = now.AddMinutes(-Math.Max(1, options.ProcessingTimeoutMinutes));

        List<IdempotencyRecord> expired;
        List<IdempotencyRecord> stuck;

        if (db.Database.IsSqlite())
        {
            // SQLite EF Core DateTimeOffset karşılaştırmasını çeviremez; istemci filtre (demo/test).
            var all = await db.IdempotencyRecords.ToListAsync(cancellationToken);
            expired = all
                .Where(x => x.ExpiresAt < now || x.CreatedAt < retentionCutoff)
                .ToList();
            var expiredIds = expired.Select(x => x.Id).ToHashSet();
            stuck = all
                .Where(x =>
                    !expiredIds.Contains(x.Id)
                    && x.Status == IdempotencyStatus.Processing
                    && x.CreatedAt < timeoutCutoff)
                .ToList();
        }
        else
        {
            expired = await db.IdempotencyRecords
                .Where(x => x.ExpiresAt < now || x.CreatedAt < retentionCutoff)
                .ToListAsync(cancellationToken);

            stuck = await db.IdempotencyRecords
                .Where(x => x.Status == IdempotencyStatus.Processing && x.CreatedAt < timeoutCutoff)
                .ToListAsync(cancellationToken);
        }

        if (expired.Count > 0)
        {
            db.IdempotencyRecords.RemoveRange(expired);
        }

        foreach (var record in stuck)
        {
            record.Status = IdempotencyStatus.Failed;
            record.HttpStatusCode = 500;
            record.ContentType = "application/problem+json";
            record.ResponseBody = """{"title":"İşlem zaman aşımı","status":500}""";
            record.CompletedAt = now;
        }

        var deleted = expired.Count;
        if (deleted > 0 || stuck.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        if (deleted > 0)
        {
            metrics.CleanupDeleted(deleted);
            logger?.LogInformation("Idempotency retention: {Deleted} kayıt silindi.", deleted);
        }

        if (stuck.Count > 0)
        {
            logger?.LogWarning("Idempotency timeout: {Count} Processing kayıt Failed yapıldı.", stuck.Count);
        }

        return new Result(deleted, stuck.Count);
    }
}
