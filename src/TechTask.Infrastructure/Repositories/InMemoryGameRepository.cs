using System.Collections.Concurrent;
using TechTask.Domain.Abstractions;
using TechTask.Domain.Entities;
using TechTask.Domain.Enums;

namespace TechTask.Infrastructure.Repositories;

public sealed class InMemoryGameRepository : IGameRepository
{
    private readonly ConcurrentDictionary<Guid, GameSnapshot> _store = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    public Task<Game?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _store.TryGetValue(id, out var snapshot);
        return Task.FromResult(snapshot is null ? null : Game.Restore(snapshot));
    }

    public Task SaveAsync(Game game, long? expectedVersion = null, CancellationToken cancellationToken = default)
    {
        if (expectedVersion.HasValue &&
            (!_store.TryGetValue(game.Id, out var current) || current.Version != expectedVersion.Value))
        {
            throw new InvalidOperationException($"Game {game.Id} was modified by another operation.");
        }

        _store[game.Id] = game.ToSnapshot();
        return Task.CompletedTask;
    }

    public async Task<Game?> AcquireAndGetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var semaphore = _locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(cancellationToken);

        // If reading the snapshot or rehydrating throws, release the lock so we don't
        // strand it. Successful return leaves the lock held for the caller to release.
        try
        {
            _store.TryGetValue(id, out var snapshot);
            return snapshot is null ? null : Game.Restore(snapshot);
        }
        catch
        {
            semaphore.Release();
            throw;
        }
    }

    public Task ReleaseAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_locks.TryGetValue(id, out var semaphore))
        {
            return Task.CompletedTask;
        }

        semaphore.Release();

        // Once the game is terminal no further mutations are valid (Advance/CashOut would
        // throw via EnsureActive). Drop its semaphore so the dictionary doesn't grow with
        // every finished game. A late waiter that slips in between Release and TryRemove
        // gets an orphaned semaphore — harmless because their mutation will reject.
        if (_store.TryGetValue(id, out var snapshot) &&
            snapshot.Status is GameStatus.CashedOut or GameStatus.GameOver)
        {
            _locks.TryRemove(id, out _);
        }

        return Task.CompletedTask;
    }
}
