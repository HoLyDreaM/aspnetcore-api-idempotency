namespace AspNetCoreApiIdempotency.Domain;

public enum IdempotencyStatus
{
    Processing = 0,
    Completed = 1,
    Failed = 2
}
