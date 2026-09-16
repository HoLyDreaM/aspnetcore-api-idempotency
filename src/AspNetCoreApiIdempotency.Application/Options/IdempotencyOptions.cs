namespace AspNetCoreApiIdempotency.Application.Options;

public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    public int TtlHours { get; set; } = 24;
    public int RetentionDays { get; set; } = 7;
    public int KeyMaxLength { get; set; } = 128;
    public int CleanupIntervalMinutes { get; set; } = 60;
    public int ProcessingTimeoutMinutes { get; set; } = 5;
    public bool UseSqliteFallback { get; set; }
}
