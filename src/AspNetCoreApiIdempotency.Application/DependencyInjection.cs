using AspNetCoreApiIdempotency.Application.Abstractions;
using AspNetCoreApiIdempotency.Application.Orders;
using AspNetCoreApiIdempotency.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AspNetCoreApiIdempotency.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<IRequestHashCalculator, RequestHashCalculator>();
        services.AddScoped<CreateOrderHandler>();
        return services;
    }
}
