namespace AspNetCoreApiIdempotency.Application.Abstractions;

public interface IIdempotencyMetrics
{
    void Began();
    void Replay();
    void InProgress();
    void HashConflict();
    void BadRequest();
    void OrderCreated();
    void CleanupDeleted(long count);
}
