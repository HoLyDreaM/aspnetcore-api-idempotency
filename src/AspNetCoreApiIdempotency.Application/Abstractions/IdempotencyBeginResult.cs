namespace AspNetCoreApiIdempotency.Application.Abstractions;

public abstract record IdempotencyBeginResult;

public sealed record Began(Guid RecordId) : IdempotencyBeginResult;

public sealed record Replay(int HttpStatusCode, string ResponseBody, string ContentType) : IdempotencyBeginResult;

public sealed record ConflictHash : IdempotencyBeginResult;

public sealed record InProgress(Guid RecordId, int RetryAfterSeconds) : IdempotencyBeginResult;
