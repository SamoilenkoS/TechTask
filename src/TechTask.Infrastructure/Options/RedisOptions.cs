namespace TechTask.Infrastructure.Options;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    /// <summary>StackExchange.Redis connection string. Empty/null means in-memory mode.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>TTL applied to game keys on every save. Default 168h (7 days).</summary>
    public int KeyTtlHours { get; set; } = 168;
}
