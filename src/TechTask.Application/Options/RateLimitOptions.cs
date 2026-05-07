namespace TechTask.Application.Options;

public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimit";

    /// <summary>Requests permitted per window per partition (client IP).</summary>
    public int PermitLimit { get; set; } = 30;

    /// <summary>Window length in seconds.</summary>
    public int WindowSeconds { get; set; } = 10;

    /// <summary>Max queued requests once the window is full.</summary>
    public int QueueLimit { get; set; } = 0;
}
