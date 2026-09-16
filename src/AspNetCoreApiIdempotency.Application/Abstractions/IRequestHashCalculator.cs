namespace AspNetCoreApiIdempotency.Application.Abstractions;

public interface IRequestHashCalculator
{
    string Compute(string customerCode, decimal amount, string currency);
}
