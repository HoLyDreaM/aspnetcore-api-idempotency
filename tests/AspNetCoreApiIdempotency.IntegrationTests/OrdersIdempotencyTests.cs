using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AspNetCoreApiIdempotency.Application.Orders;
using AspNetCoreApiIdempotency.Application.Options;
using AspNetCoreApiIdempotency.Application.Services;
using AspNetCoreApiIdempotency.Domain;
using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Infrastructure.Background;
using AspNetCoreApiIdempotency.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreApiIdempotency.IntegrationTests;

public sealed class OrdersIdempotencyTests : IClassFixture<IdempotencyWebApplicationFactory>
{
    private readonly IdempotencyWebApplicationFactory _factory;

    public OrdersIdempotencyTests(IdempotencyWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task First_post_returns_201()
    {
        var client = _factory.CreateClient();
        var key = $"key-first-{Guid.NewGuid():N}";

        using var response = await PostOrderAsync(client, key, "CUST-1", 100.50m, "TRY");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CUST-1", body.GetProperty("customerCode").GetString());
        Assert.Equal(100.50m, body.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Same_key_replay_returns_same_body_and_single_order()
    {
        var client = _factory.CreateClient();
        var key = $"key-replay-{Guid.NewGuid():N}";

        using var first = await PostOrderAsync(client, key, "CUST-2", 25.00m, "TRY");
        var firstBody = await first.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await PostOrderAsync(client, key, "CUST-2", 25.00m, "TRY");
        var secondBody = await second.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(firstBody, secondBody);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orderCount = await db.Orders.CountAsync(x => x.TenantId == "tenant-a" && x.CustomerCode == "CUST-2");
        Assert.Equal(1, orderCount);
    }

    [Fact]
    public async Task Different_body_same_key_returns_409()
    {
        var client = _factory.CreateClient();
        var key = $"key-conflict-{Guid.NewGuid():N}";

        using var first = await PostOrderAsync(client, key, "CUST-3", 10m, "TRY");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await PostOrderAsync(client, key, "CUST-3", 99m, "TRY");
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Concurrent_same_key_never_creates_two_orders()
    {
        var client = _factory.CreateClient();
        var key = $"key-concurrent-{Guid.NewGuid():N}";
        var payload = """{"customerCode":"CUST-4","amount":40.00,"currency":"TRY"}""";

        var tasks = Enumerable.Range(0, 8)
            .Select(_ => PostRawAsync(client, key, payload))
            .ToArray();

        var responses = await Task.WhenAll(tasks);
        var statuses = responses.Select(r => r.StatusCode).ToList();

        Assert.All(statuses, s => Assert.True(
            s is HttpStatusCode.Created or (HttpStatusCode)425,
            $"Beklenmeyen durum kodu: {(int)s}"));
        Assert.Contains(HttpStatusCode.Created, statuses);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orderCount = await db.Orders.CountAsync(x =>
            x.TenantId == "tenant-a" && x.CustomerCode == "CUST-4" && x.Amount == 40.00m);
        Assert.Equal(1, orderCount);

        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Missing_headers_return_400()
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(
                """{"customerCode":"CUST-5","amount":1,"currency":"TRY"}""",
                Encoding.UTF8,
                "application/json")
        };

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Processing_seed_returns_425_with_retry_after_and_record_id()
    {
        var key = $"key-425-{Guid.NewGuid():N}";
        var recordId = Guid.NewGuid();
        var hash = new RequestHashCalculator().Compute("CUST-425", 12.34m, "TRY");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTimeOffset.UtcNow;
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Id = recordId,
                Scope = CreateOrderHandler.BuildScope("tenant-a"),
                IdempotencyKey = key,
                RequestHash = hash,
                Status = IdempotencyStatus.Processing,
                CreatedAt = now,
                ExpiresAt = now.AddHours(24)
            });
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClient();
        using var response = await PostOrderAsync(client, key, "CUST-425", 12.34m, "TRY");

        Assert.Equal((HttpStatusCode)425, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Retry-After", out var retryValues));
        Assert.Equal("1", Assert.Single(retryValues));

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("recordId", out var recordProp));
        Assert.Equal(recordId, recordProp.GetGuid());
    }

    [Fact]
    public async Task Retention_cleanup_marks_stuck_processing_as_failed()
    {
        var recordId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var createdAt = DateTimeOffset.UtcNow.AddMinutes(-30);
            db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Id = recordId,
                Scope = CreateOrderHandler.BuildScope("tenant-cleanup"),
                IdempotencyKey = $"key-stuck-{Guid.NewGuid():N}",
                RequestHash = new string('a', 64),
                Status = IdempotencyStatus.Processing,
                CreatedAt = createdAt,
                ExpiresAt = createdAt.AddHours(24)
            });
            await db.SaveChangesAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var metrics = scope.ServiceProvider.GetRequiredService<IIdempotencyMetrics>();
            var options = new IdempotencyOptions
            {
                ProcessingTimeoutMinutes = 5,
                RetentionDays = 7
            };

            var result = await IdempotencyRetentionCleanup.ExecuteAsync(db, options, metrics);

            Assert.Equal(0, result.DeletedCount);
            Assert.Equal(1, result.StuckFailedCount);

            var record = await db.IdempotencyRecords.AsNoTracking().SingleAsync(x => x.Id == recordId);
            Assert.Equal(IdempotencyStatus.Failed, record.Status);
            Assert.Equal(500, record.HttpStatusCode);
        }
    }

    [Fact]
    public async Task Invalid_body_returns_400()
    {
        var client = _factory.CreateClient();
        var key = $"key-invalid-body-{Guid.NewGuid():N}";
        using var response = await PostRawAsync(
            client,
            key,
            """{"customerCode":"CUST-X","amount":0,"currency":"TRY"}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_tenant_id_returns_400()
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(
                """{"customerCode":"CUST-T","amount":1,"currency":"TRY"}""",
                Encoding.UTF8,
                "application/json")
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", $"key-tenant-{Guid.NewGuid():N}");
        request.Headers.TryAddWithoutValidation("X-Tenant-Id", "bad tenant!");

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostOrderAsync(
        HttpClient client,
        string key,
        string customerCode,
        decimal amount,
        string currency)
    {
        var json = $$"""{"customerCode":"{{customerCode}}","amount":{{amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"currency":"{{currency}}"}""";
        return await PostRawAsync(client, key, json);
    }

    private static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, string key, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Headers.TryAddWithoutValidation("X-Tenant-Id", "tenant-a");
        return await client.SendAsync(request);
    }
}
