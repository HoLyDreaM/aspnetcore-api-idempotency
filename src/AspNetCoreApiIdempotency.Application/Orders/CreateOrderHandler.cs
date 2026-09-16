using System.Text.Json;
using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Domain;

namespace AspNetCoreApiIdempotency.Application.Orders;

public sealed class CreateOrderHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IIdempotencyService _idempotencyService;
    private readonly IOrderRepository _orderRepository;
    private readonly IRequestHashCalculator _hashCalculator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IIdempotencyMetrics _metrics;

    public CreateOrderHandler(
        IIdempotencyService idempotencyService,
        IOrderRepository orderRepository,
        IRequestHashCalculator hashCalculator,
        IUnitOfWork unitOfWork,
        IIdempotencyMetrics metrics)
    {
        _idempotencyService = idempotencyService;
        _orderRepository = orderRepository;
        _hashCalculator = hashCalculator;
        _unitOfWork = unitOfWork;
        _metrics = metrics;
    }

    public async Task<CreateOrderOutcome> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken)
    {
        var scope = BuildScope(command.TenantId);
        var requestHash = _hashCalculator.Compute(command.CustomerCode, command.Amount, command.Currency);
        CreateOrderOutcome? outcome = null;
        Exception? captured = null;

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var begin = await _idempotencyService.BeginAsync(scope, command.IdempotencyKey, requestHash, ct);

            switch (begin)
            {
                case Replay replay:
                    _metrics.Replay();
                    outcome = new CreateOrderReplay(replay.HttpStatusCode, replay.ResponseBody, replay.ContentType);
                    return;

                case ConflictHash:
                    _metrics.HashConflict();
                    outcome = new CreateOrderHashConflict();
                    return;

                case InProgress inProgress:
                    _metrics.InProgress();
                    outcome = new CreateOrderInProgress(inProgress.RecordId, inProgress.RetryAfterSeconds);
                    return;

                case Began began:
                    _metrics.Began();
                    try
                    {
                        var order = new Order
                        {
                            Id = Guid.NewGuid(),
                            TenantId = command.TenantId,
                            CustomerCode = command.CustomerCode.Trim(),
                            Amount = command.Amount,
                            Currency = command.Currency.Trim().ToUpperInvariant(),
                            CreatedAt = DateTimeOffset.UtcNow,
                            IdempotencyRecordId = began.RecordId
                        };

                        await _orderRepository.AddAsync(order, ct);

                        var dto = new OrderDto(
                            order.Id,
                            order.TenantId,
                            order.CustomerCode,
                            order.Amount,
                            order.Currency,
                            order.CreatedAt);

                        var body = JsonSerializer.Serialize(dto, JsonOptions);
                        await _idempotencyService.CompleteAsync(
                            began.RecordId,
                            StatusCodes.Created,
                            body,
                            "application/json",
                            ct);

                        _metrics.OrderCreated();
                        outcome = new CreateOrderCreated(dto);
                    }
                    catch (Exception ex)
                    {
                        // Order SaveChanges sonrası hata: Fail commit öncesi siparişi geri al
                        // (Failed kayıtta orphan Order bırakılmaz).
                        await _orderRepository.DeleteByIdempotencyRecordIdAsync(began.RecordId, ct);

                        var problem = JsonSerializer.Serialize(new
                        {
                            type = "https://httpstatuses.com/500",
                            title = "Sipariş oluşturulamadı",
                            status = 500
                        }, JsonOptions);

                        await _idempotencyService.FailAsync(
                            began.RecordId,
                            500,
                            problem,
                            "application/problem+json",
                            ct);
                        captured = ex;
                    }

                    return;

                default:
                    throw new InvalidOperationException("Beklenmeyen idempotency sonucu.");
            }
        }, cancellationToken);

        if (captured is not null)
        {
            throw captured;
        }

        return outcome ?? throw new InvalidOperationException("Sipariş sonucu üretilemedi.");
    }

    public static string BuildScope(string tenantId) => $"orders:{tenantId}";

    private static class StatusCodes
    {
        public const int Created = 201;
    }
}
