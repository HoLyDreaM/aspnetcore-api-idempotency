using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Application.Options;
using AspNetCoreApiIdempotency.Domain;
using AspNetCoreApiIdempotency.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AspNetCoreApiIdempotency.Infrastructure.Idempotency;

public sealed class IdempotencyService : IIdempotencyService
{
    private const int DefaultRetryAfterSeconds = 1;
    private const string BeginSavepoint = "idempotency_begin";
    private readonly AppDbContext _db;
    private readonly IdempotencyOptions _options;

    public IdempotencyService(AppDbContext db, IOptions<IdempotencyOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<IdempotencyBeginResult> BeginAsync(
        string scope,
        string idempotencyKey,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var record = new IdempotencyRecord
        {
            Id = Guid.NewGuid(),
            Scope = scope,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            Status = IdempotencyStatus.Processing,
            CreatedAt = now,
            ExpiresAt = now.AddHours(_options.TtlHours)
        };

        var transaction = _db.Database.CurrentTransaction;
        if (transaction is not null)
        {
            await transaction.CreateSavepointAsync(BeginSavepoint, cancellationToken);
        }

        _db.IdempotencyRecords.Add(record);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.ReleaseSavepointAsync(BeginSavepoint, cancellationToken);
            }

            return new Began(record.Id);
        }
        catch (Exception ex) when (IsUniqueViolation(ex) || IsConcurrencyConflict(ex))
        {
            _db.Entry(record).State = EntityState.Detached;

            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackToSavepointAsync(BeginSavepoint, cancellationToken);
                }
                catch
                {
                    // Savepoint yoksa veya provider desteklemiyorsa mevcut kaydı okumayı dene.
                }
            }

            var existing = await _db.IdempotencyRecords
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.Scope == scope && x.IdempotencyKey == idempotencyKey,
                    cancellationToken);

            if (existing is null)
            {
                // Karşı transaction henüz commit etmedi veya kilit — sunucu beklemez.
                return new InProgress(Guid.Empty, DefaultRetryAfterSeconds);
            }

            return MapExisting(existing, requestHash);
        }
    }

    public async Task CompleteAsync(
        Guid recordId,
        int httpStatusCode,
        string responseBody,
        string contentType,
        CancellationToken cancellationToken)
    {
        var record = await _db.IdempotencyRecords.SingleAsync(x => x.Id == recordId, cancellationToken);
        record.Status = IdempotencyStatus.Completed;
        record.HttpStatusCode = httpStatusCode;
        record.ResponseBody = responseBody;
        record.ContentType = contentType;
        record.CompletedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task FailAsync(
        Guid recordId,
        int httpStatusCode,
        string responseBody,
        string contentType,
        CancellationToken cancellationToken)
    {
        var record = await _db.IdempotencyRecords.SingleAsync(x => x.Id == recordId, cancellationToken);
        record.Status = IdempotencyStatus.Failed;
        record.HttpStatusCode = httpStatusCode;
        record.ResponseBody = responseBody;
        record.ContentType = contentType;
        record.CompletedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static IdempotencyBeginResult MapExisting(IdempotencyRecord existing, string requestHash)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.OrdinalIgnoreCase))
        {
            return new ConflictHash();
        }

        return existing.Status switch
        {
            IdempotencyStatus.Completed => new Replay(
                existing.HttpStatusCode ?? 200,
                existing.ResponseBody ?? string.Empty,
                existing.ContentType ?? "application/json"),
            IdempotencyStatus.Failed => new Replay(
                existing.HttpStatusCode ?? 500,
                existing.ResponseBody ?? string.Empty,
                existing.ContentType ?? "application/problem+json"),
            IdempotencyStatus.Processing => new InProgress(existing.Id, DefaultRetryAfterSeconds),
            _ => new InProgress(existing.Id, DefaultRetryAfterSeconds)
        };
    }

    private static bool IsUniqueViolation(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlEx && sqlEx.Number is 2627 or 2601)
            {
                return true;
            }

            var message = current.Message;
            if (message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase)
                || message.Contains("unique constraint", StringComparison.OrdinalIgnoreCase)
                || message.Contains("IX_IdempotencyRecords_Scope_IdempotencyKey", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsConcurrencyConflict(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            var message = current.Message;
            if (message.Contains("database is locked", StringComparison.OrdinalIgnoreCase)
                || message.Contains("SQLITE_BUSY", StringComparison.OrdinalIgnoreCase)
                || message.Contains("cannot start a transaction within a transaction", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
