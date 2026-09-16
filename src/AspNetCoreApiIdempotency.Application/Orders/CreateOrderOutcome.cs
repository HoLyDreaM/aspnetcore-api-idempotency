namespace AspNetCoreApiIdempotency.Application.Orders;

public sealed record OrderDto(
    Guid Id,
    string TenantId,
    string CustomerCode,
    decimal Amount,
    string Currency,
    DateTimeOffset CreatedAt);

public abstract record CreateOrderOutcome;

public sealed record CreateOrderCreated(OrderDto Order) : CreateOrderOutcome;

public sealed record CreateOrderReplay(int HttpStatusCode, string ResponseBody, string ContentType) : CreateOrderOutcome;

public sealed record CreateOrderHashConflict : CreateOrderOutcome;

public sealed record CreateOrderInProgress(Guid RecordId, int RetryAfterSeconds) : CreateOrderOutcome;
