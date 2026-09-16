using System.ComponentModel.DataAnnotations;

namespace AspNetCoreApiIdempotency.Api.Contracts;

public sealed class CreateOrderRequest
{
    [Required(ErrorMessage = "customerCode zorunludur.")]
    [MaxLength(64, ErrorMessage = "customerCode en fazla 64 karakter olabilir.")]
    public string CustomerCode { get; set; } = string.Empty;

    [Range(0.01, 999999999999.99, ErrorMessage = "amount 0'dan büyük olmalıdır.")]
    public decimal Amount { get; set; }

    [Required(ErrorMessage = "currency zorunludur.")]
    [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "currency 3 harfli ISO benzeri kod olmalıdır (ör. TRY, USD).")]
    public string Currency { get; set; } = string.Empty;
}
