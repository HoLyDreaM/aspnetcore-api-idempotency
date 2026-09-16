namespace AspNetCoreApiIdempotency.Application.Orders;

public sealed record CreateOrderCommand(
    string TenantId,
    string IdempotencyKey,
    string CustomerCode,
    decimal Amount,
    string Currency);
