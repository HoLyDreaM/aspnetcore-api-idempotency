using System.Text.RegularExpressions;
using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Application.Options;
using Microsoft.Extensions.Options;

namespace AspNetCoreApiIdempotency.Api.Filters;

public sealed partial class IdempotencyHeadersFilter : IEndpointFilter
{
    private readonly IIdempotencyMetrics _metrics;
    private readonly IdempotencyOptions _options;

    public IdempotencyHeadersFilter(IIdempotencyMetrics metrics, IOptions<IdempotencyOptions> options)
    {
        _metrics = metrics;
        _options = options.Value;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        var tenantId = http.Request.Headers["X-Tenant-Id"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(tenantId))
        {
            _metrics.BadRequest();
            return Results.Problem(
                title: "Zorunlu başlık eksik",
                detail: "Idempotency-Key ve X-Tenant-Id başlıkları zorunludur.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        key = key.Trim();
        tenantId = tenantId.Trim();

        if (key.Length is < 1 or > 128 || !IdempotencyKeyRegex().IsMatch(key))
        {
            _metrics.BadRequest();
            return Results.Problem(
                title: "Geçersiz Idempotency-Key",
                detail: "Anahtar 1-128 karakter olmalı ve yalnızca A-Z a-z 0-9 . _ - : karakterlerini içermelidir.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (key.Length > _options.KeyMaxLength)
        {
            _metrics.BadRequest();
            return Results.Problem(
                title: "Idempotency-Key çok uzun",
                detail: $"Maksimum uzunluk {_options.KeyMaxLength}.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (tenantId.Length is < 1 or > 64 || !TenantIdRegex().IsMatch(tenantId))
        {
            _metrics.BadRequest();
            return Results.Problem(
                title: "Geçersiz X-Tenant-Id",
                detail: "Kiracı kimliği 1-64 karakter olmalı ve yalnızca A-Z a-z 0-9 _ - karakterlerini içermelidir.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        http.Items["IdempotencyKey"] = key;
        http.Items["TenantId"] = tenantId;
        return await next(context);
    }

    [GeneratedRegex("^[A-Za-z0-9._\\-:]+$", RegexOptions.CultureInvariant)]
    private static partial Regex IdempotencyKeyRegex();

    [GeneratedRegex("^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex TenantIdRegex();
}
