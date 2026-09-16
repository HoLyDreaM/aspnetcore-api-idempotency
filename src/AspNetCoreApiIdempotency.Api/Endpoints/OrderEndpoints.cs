using System.Globalization;
using AspNetCoreApiIdempotency.Api.Contracts;
using AspNetCoreApiIdempotency.Api.Filters;
using AspNetCoreApiIdempotency.Application.Orders;
using Microsoft.AspNetCore.Mvc;

namespace AspNetCoreApiIdempotency.Api.Endpoints;

public static class OrderEndpoints
{
    private const int StatusTooEarly = 425;

    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", CreateOrderAsync)
            .AddEndpointFilter<IdempotencyHeadersFilter>()
            .AddEndpointFilter<RequestValidationFilter<CreateOrderRequest>>()
            .WithName("CreateOrder")
            .WithTags("Orders")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusTooEarly);

        return app;
    }

    private static async Task<IResult> CreateOrderAsync(
        [FromBody] CreateOrderRequest request,
        HttpContext httpContext,
        CreateOrderHandler handler,
        CancellationToken cancellationToken)
    {
        var tenantId = (string)httpContext.Items["TenantId"]!;
        var idempotencyKey = (string)httpContext.Items["IdempotencyKey"]!;

        var outcome = await handler.HandleAsync(
            new CreateOrderCommand(
                tenantId,
                idempotencyKey,
                request.CustomerCode,
                request.Amount,
                request.Currency),
            cancellationToken);

        return outcome switch
        {
            CreateOrderCreated created => Results.Json(created.Order, statusCode: StatusCodes.Status201Created),
            CreateOrderReplay replay => Results.Content(
                replay.ResponseBody,
                replay.ContentType,
                statusCode: replay.HttpStatusCode),
            CreateOrderHashConflict => Results.Problem(
                title: "Idempotency anahtarı çakışması",
                detail: "Aynı Idempotency-Key farklı istek gövdesi ile kullanıldı.",
                statusCode: StatusCodes.Status409Conflict),
            CreateOrderInProgress inProgress => CreateTooEarlyResult(httpContext, inProgress),
            _ => Results.Problem(title: "Beklenmeyen durum", statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    private static IResult CreateTooEarlyResult(HttpContext httpContext, CreateOrderInProgress inProgress)
    {
        httpContext.Response.Headers.RetryAfter =
            inProgress.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        return Results.Json(
            new ProblemDetails
            {
                Title = "İstek işleniyor",
                Detail = "Aynı Idempotency-Key için işlem devam ediyor. Lütfen yeniden deneyin.",
                Status = StatusTooEarly,
                Extensions =
                {
                    ["recordId"] = inProgress.RecordId
                }
            },
            statusCode: StatusTooEarly,
            contentType: "application/problem+json");
    }
}
