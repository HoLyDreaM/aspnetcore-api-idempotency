using AspNetCoreApiIdempotency.Domain;

namespace AspNetCoreApiIdempotency.Application.Abstractions;

public interface IOrderRepository
{
    Task AddAsync(Order order, CancellationToken cancellationToken);
    Task DeleteByIdempotencyRecordIdAsync(Guid idempotencyRecordId, CancellationToken cancellationToken);
    Task<int> CountByIdempotencyRecordIdAsync(Guid idempotencyRecordId, CancellationToken cancellationToken);
}
