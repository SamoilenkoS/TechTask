using System.Text.Json;
using StackExchange.Redis;
using TechTask.Domain.Abstractions;
using TechTask.Domain.Entities;
using TechTask.Domain.Enums;

namespace TechTask.Infrastructure.Repositories;

/// <summary>
/// Redis-backed repository using SET NX PX for distributed per-game locking.
/// A unique lock token per caller prevents a client from unlocking another's lock.
/// </summary>
public sealed class RedisGameRepository : IGameRepository
{
    private static readonly TimeSpan LockTtl = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LockPollInterval = TimeSpan.FromMilliseconds(20);

    private readonly IDatabase _db;
    private readonly TimeSpan _keyTtl;

    // AsyncLocal holds the lock token for the current async context so Acquire/Release pair correctly.
    private readonly AsyncLocal<Dictionary<Guid, string>> _lockTokens = new();
    private Dictionary<Guid, string> LockTokens => _lockTokens.Value ??= new();

    public RedisGameRepository(IConnectionMultiplexer multiplexer, TimeSpan keyTtl)
    {
        _db = multiplexer.GetDatabase();
        _keyTtl = keyTtl;
    }

    public async Task<Game?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var value = await _db.StringGetAsync(GameKey(id));
        return value.IsNullOrEmpty ? null : Deserialize(value!);
    }

    public async Task SaveAsync(Game game, long? expectedVersion = null, CancellationToken cancellationToken = default)
    {
        var json = Serialize(game);
        var version = game.Version.ToString();
        var ttlMs = ((long)_keyTtl.TotalMilliseconds).ToString();

        if (!expectedVersion.HasValue)
        {
            await _db.ScriptEvaluateAsync(
                GameRedisScripts.Save,
                [GameKey(game.Id), VersionKey(game.Id)],
                [json, version, ttlMs]);
            return;
        }

        var saved = (int)await _db.ScriptEvaluateAsync(
            GameRedisScripts.SaveIfVersion,
            [GameKey(game.Id), VersionKey(game.Id)],
            [expectedVersion.Value.ToString(), json, version, ttlMs]);

        if (saved != 1)
        {
            throw new InvalidOperationException($"Game {game.Id} was modified by another operation.");
        }
    }

    public async Task<Game?> AcquireAndGetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var token = Guid.NewGuid().ToString("N");
        var lockKey = LockKey(id);

        // Poll up to LockTtl waiting for the lock; non-busy via Task.Delay.
        var deadline = DateTimeOffset.UtcNow + LockTtl;
        while (DateTimeOffset.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var acquired = await _db.StringSetAsync(lockKey, token, LockTtl, When.NotExists);
            if (acquired)
            {
                LockTokens[id] = token;
                return await GetAsync(id, cancellationToken);
            }
            await Task.Delay(LockPollInterval, cancellationToken);
        }

        throw new TimeoutException($"Could not acquire lock for game {id} within {LockTtl.TotalSeconds}s.");
    }

    public async Task ReleaseAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!LockTokens.TryGetValue(id, out var token))
        {
            return;
        }
        LockTokens.Remove(id);
        await _db.ScriptEvaluateAsync(GameRedisScripts.Unlock, [LockKey(id)], [token]);
    }

    private static string GameKey(Guid id) => $"game:{id}";
    private static string VersionKey(Guid id) => $"game:{id}:version";
    private static string LockKey(Guid id) => $"game:{id}:lock";

    private static string Serialize(Game game)
    {
        var snapshot = game.ToSnapshot();
        return JsonSerializer.Serialize(new GameDto(
            snapshot.Id, snapshot.PlayerId, snapshot.Version, snapshot.BetAmount, snapshot.RiskLevel, snapshot.TargetRtp,
            snapshot.Sequence.ToArray(), snapshot.CurrentStep, snapshot.Status, snapshot.CurrentMultiplier,
            snapshot.ProcessedActionIds?.ToArray()));
    }

    private static Game Deserialize(string json)
    {
        var dto = JsonSerializer.Deserialize<GameDto>(json)!;
        return Game.Restore(new GameSnapshot(
            dto.Id, dto.PlayerId, dto.Version, dto.BetAmount, dto.RiskLevel, dto.TargetRtp,
            dto.Sequence, dto.CurrentStep, dto.Status, dto.CurrentMultiplier, dto.ProcessedActionIds));
    }

    private record GameDto(
        Guid Id,
        string PlayerId,
        long Version,
        decimal BetAmount,
        RiskLevel RiskLevel,
        decimal TargetRtp,
        LaneOutcome[] Sequence,
        int CurrentStep,
        GameStatus Status,
        decimal CurrentMultiplier,
        string[]? ProcessedActionIds = null);
}
