namespace TechTask.Infrastructure.Repositories;

/// <summary>
/// Lua scripts run against Redis by <see cref="RedisGameRepository"/>. Kept in one place so
/// the Redis-side logic is reviewable independent of the C# orchestration that invokes it.
/// All scripts are evaluated atomically by Redis — no other client's commands can interleave
/// while a script runs.
/// </summary>
internal static class GameRedisScripts
{
    /// <summary>
    /// Releases the per-game lock only if the stored token matches the caller's token.
    /// Prevents a stale or impersonating caller from unlocking someone else's lock after
    /// the original holder's TTL expired.
    /// </summary>
    public const string Unlock =
        "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    /// <summary>
    /// Initial save for a brand-new game: writes the JSON payload and version key together
    /// with the same TTL. A non-atomic two-step write could leave the version key missing
    /// on crash and brick all subsequent compare-and-save attempts.
    /// </summary>
    public const string Save =
        "redis.call('set', KEYS[1], ARGV[1], 'PX', ARGV[3]); " +
        "redis.call('set', KEYS[2], ARGV[2], 'PX', ARGV[3]); return 1";

    /// <summary>
    /// Compare-and-save for ongoing mutations: writes both keys only if the stored version
    /// matches the caller's expected version. Returns 1 on success, 0 on version mismatch.
    /// </summary>
    public const string SaveIfVersion =
        "if redis.call('get', KEYS[2]) == ARGV[1] then " +
        "redis.call('set', KEYS[1], ARGV[2], 'PX', ARGV[4]); " +
        "redis.call('set', KEYS[2], ARGV[3], 'PX', ARGV[4]); " +
        "return 1 else return 0 end";
}
