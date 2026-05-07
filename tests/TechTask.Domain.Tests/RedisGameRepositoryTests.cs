using StackExchange.Redis;
using TechTask.Domain.Entities;
using TechTask.Domain.Enums;
using TechTask.Infrastructure.Repositories;

namespace TechTask.Domain.Tests;

public sealed class RedisGameRepositoryTests
{
    private static Game NewGame(Guid? id = null) =>
        new(id ?? Guid.NewGuid(), "player-1", 100m, RiskLevel.Low, 0.95m,
            new[] { LaneOutcome.Safe, LaneOutcome.Safe, LaneOutcome.Safe });

    [Fact]
    public async Task SaveAsync_RoundTripsGameState_WhenRedisIsConfigured()
    {
        using var fixture = await RedisFixture.TryCreateAsync();
        if (fixture is null) return;

        var repo = fixture.CreateRepository();
        var game = NewGame();
        game.RecordAction("action-1");

        await repo.SaveAsync(game);

        var loaded = await repo.GetAsync(game.Id);
        Assert.NotNull(loaded);
        Assert.Equal(game.Id, loaded!.Id);
        Assert.True(loaded.IsRetryOf("action-1"));
    }

    [Fact]
    public async Task SaveAsync_WithStaleExpectedVersion_Throws_WhenRedisIsConfigured()
    {
        using var fixture = await RedisFixture.TryCreateAsync();
        if (fixture is null) return;

        var repo = fixture.CreateRepository();
        var game = NewGame();
        await repo.SaveAsync(game);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repo.SaveAsync(game, expectedVersion: 999));
    }

    [Fact]
    public async Task AcquireAndGetAsync_SerializesAcrossRepositoryInstances_WhenRedisIsConfigured()
    {
        using var fixture = await RedisFixture.TryCreateAsync();
        if (fixture is null) return;

        var repo1 = fixture.CreateRepository();
        var repo2 = fixture.CreateRepository();
        var game = NewGame();
        await repo1.SaveAsync(game);

        await repo1.AcquireAndGetAsync(game.Id);
        var secondAcquire = repo2.AcquireAndGetAsync(game.Id);

        await Task.Delay(100);
        Assert.False(secondAcquire.IsCompleted);

        await repo1.ReleaseAsync(game.Id);
        var loaded = await secondAcquire.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotNull(loaded);
        await repo2.ReleaseAsync(game.Id);
    }

    private sealed class RedisFixture : IDisposable
    {
        private readonly IConnectionMultiplexer _multiplexer;

        private RedisFixture(IConnectionMultiplexer multiplexer)
        {
            _multiplexer = multiplexer;
        }

        public static async Task<RedisFixture?> TryCreateAsync()
        {
            var connectionString = Environment.GetEnvironmentVariable("TECHTASK_REDIS_TEST_CONNECTION")
                ?? Environment.GetEnvironmentVariable("Redis__ConnectionString");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return null;
            }

            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 1_000;
            options.SyncTimeout = 1_000;

            try
            {
                var multiplexer = await ConnectionMultiplexer.ConnectAsync(options);
                await multiplexer.GetDatabase().PingAsync();
                return new RedisFixture(multiplexer);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public RedisGameRepository CreateRepository() =>
            new(_multiplexer, TimeSpan.FromMinutes(30));

        public void Dispose() => _multiplexer.Dispose();
    }
}
