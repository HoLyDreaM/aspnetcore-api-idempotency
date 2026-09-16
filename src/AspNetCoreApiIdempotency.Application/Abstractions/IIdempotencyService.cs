namespace AspNetCoreApiIdempotency.Application.Abstractions;

public interface IIdempotencyService
{
    Task<IdempotencyBeginResult> BeginAsync(
        string scope,
        string idempotencyKey,
        string requestHash,
        CancellationToken cancellationToken);

    Task CompleteAsync(
        Guid recordId,
        int httpStatusCode,
        string responseBody,
        string contentType,
        CancellationToken cancellationToken);

    Task FailAsync(
        Guid recordId,
        int httpStatusCode,
        string responseBody,
        string contentType,
        CancellationToken cancellationToken);
}
