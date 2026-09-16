using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Domain;
using Microsoft.EntityFrameworkCore;

namespace AspNetCoreApiIdempotency.Infrastructure.Persistence;

public sealed class OrderRepository : IOrderRepository
{
    private readonly AppDbContext _db;

    public OrderRepository(AppDbContext db)
    {
        _db = db;
    }

    public async Task AddAsync(Order order, CancellationToken cancellationToken)
    {
        await _db.Orders.AddAsync(order, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteByIdempotencyRecordIdAsync(Guid idempotencyRecordId, CancellationToken cancellationToken)
    {
        var orders = await _db.Orders
            .Where(x => x.IdempotencyRecordId == idempotencyRecordId)
            .ToListAsync(cancellationToken);

        if (orders.Count == 0)
        {
            return;
        }

        _db.Orders.RemoveRange(orders);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task<int> CountByIdempotencyRecordIdAsync(Guid idempotencyRecordId, CancellationToken cancellationToken)
    {
        return _db.Orders.CountAsync(x => x.IdempotencyRecordId == idempotencyRecordId, cancellationToken);
    }
}
