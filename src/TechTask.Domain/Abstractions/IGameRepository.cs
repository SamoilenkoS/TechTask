using TechTask.Domain.Entities;

namespace TechTask.Domain.Abstractions;

public interface IGameRepository
{
    Task<Game?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(Game game, long? expectedVersion = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Acquires an exclusive per-game lock and returns the game.
    /// Caller MUST call <see cref="ReleaseAsync"/> in a finally block.
    /// Returns null if the game does not exist.
    /// </summary>
    Task<Game?> AcquireAndGetAsync(Guid id, CancellationToken cancellationToken = default);

    Task ReleaseAsync(Guid id, CancellationToken cancellationToken = default);
}
