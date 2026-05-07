using TechTask.Application.Models;

namespace TechTask.Application.Abstractions;

public interface IGameService
{
    Task<StartGameResult> StartGameAsync(StartGameRequest request, CancellationToken cancellationToken = default);

    Task MoveForwardAsync(Guid gameId, string playerId, string? actionId = null, CancellationToken cancellationToken = default);

    Task CashOutAsync(Guid gameId, string playerId, string? actionId = null, CancellationToken cancellationToken = default);

    Task<GameStateResult?> GetGameStateAsync(Guid gameId, CancellationToken cancellationToken = default);
}
