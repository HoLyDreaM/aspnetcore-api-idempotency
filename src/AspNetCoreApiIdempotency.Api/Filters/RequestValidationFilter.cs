using System.ComponentModel.DataAnnotations;

namespace AspNetCoreApiIdempotency.Api.Filters;

/// <summary>
/// Minimal API'de DataAnnotations doğrulamasını runtime'da çalıştırır.
/// </summary>
public sealed class RequestValidationFilter<T> : IEndpointFilter where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var model = context.Arguments.OfType<T>().FirstOrDefault();
        if (model is null)
        {
            return await next(context);
        }

        var results = new List<ValidationResult>();
        var validationContext = new ValidationContext(model);
        if (!Validator.TryValidateObject(model, validationContext, results, validateAllProperties: true))
        {
            var detail = string.Join(" ", results.Select(r => r.ErrorMessage).Where(m => !string.IsNullOrWhiteSpace(m)));
            return Results.Problem(
                title: "Geçersiz istek gövdesi",
                detail: string.IsNullOrWhiteSpace(detail)
                    ? "İstek gövdesi doğrulama kurallarını karşılamıyor."
                    : detail,
                statusCode: StatusCodes.Status400BadRequest);
        }

        return await next(context);
    }
}
