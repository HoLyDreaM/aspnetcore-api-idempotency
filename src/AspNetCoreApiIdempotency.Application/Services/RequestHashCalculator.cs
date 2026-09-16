using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AspNetCoreApiIdempotency.Application.Abstractions;

namespace AspNetCoreApiIdempotency.Application.Services;

public sealed class RequestHashCalculator : IRequestHashCalculator
{
    public string Compute(string customerCode, decimal amount, string currency)
    {
        var normalizedCustomer = (customerCode ?? string.Empty).Trim().ToUpperInvariant();
        var normalizedCurrency = (currency ?? string.Empty).Trim().ToUpperInvariant();
        var normalizedAmount = amount.ToString("0.00", CultureInfo.InvariantCulture);
        var payload = $"{normalizedCustomer}|{normalizedAmount}|{normalizedCurrency}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
