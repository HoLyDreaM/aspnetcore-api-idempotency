using System.Diagnostics.Metrics;
using AspNetCoreApiIdempotency.Application.Abstractions;

namespace AspNetCoreApiIdempotency.Infrastructure.Telemetry;

public sealed class IdempotencyMetrics : IIdempotencyMetrics
{
    public const string MeterName = "AspNetCoreApiIdempotency.Idempotency";

    private readonly Counter<long> _began;
    private readonly Counter<long> _replay;
    private readonly Counter<long> _inProgress;
    private readonly Counter<long> _hashConflict;
    private readonly Counter<long> _badRequest;
    private readonly Counter<long> _ordersCreated;
    private readonly Counter<long> _cleanupDeleted;

    public IdempotencyMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _began = meter.CreateCounter<long>("began");
        _replay = meter.CreateCounter<long>("replay");
        _inProgress = meter.CreateCounter<long>("in_progress");
        _hashConflict = meter.CreateCounter<long>("hash_conflict");
        _badRequest = meter.CreateCounter<long>("bad_request");
        _ordersCreated = meter.CreateCounter<long>("orders.created");
        _cleanupDeleted = meter.CreateCounter<long>("cleanup.deleted");
    }

    public void Began() => _began.Add(1);
    public void Replay() => _replay.Add(1);
    public void InProgress() => _inProgress.Add(1);
    public void HashConflict() => _hashConflict.Add(1);
    public void BadRequest() => _badRequest.Add(1);
    public void OrderCreated() => _ordersCreated.Add(1);
    public void CleanupDeleted(long count) => _cleanupDeleted.Add(count);
}
