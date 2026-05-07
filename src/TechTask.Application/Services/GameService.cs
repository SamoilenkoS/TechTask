using MediatR;
using Microsoft.Extensions.Logging;
using TechTask.Application.Abstractions;
using TechTask.Application.Models;
using TechTask.Domain.Abstractions;
using TechTask.Domain.Entities;
using TechTask.Domain.Enums;

namespace TechTask.Application.Services;

public sealed class GameService(
    IGameRepository repository,
    IOutcomeEngine outcomeEngine,
    IMathService mathService,
    IPublisher publisher,
    ILogger<GameService> logger) : IGameService
{
    public async Task<StartGameResult> StartGameAsync(StartGameRequest request, CancellationToken cancellationToken = default)
    {
        var sequence = outcomeEngine.Generate(request.RiskLevel, request.TargetRtp, request.Lanes, request.Seed);
        var gameId = request.GameId ?? Guid.NewGuid();
        var game = new Game(gameId, request.PlayerId, request.BetAmount, request.RiskLevel, request.TargetRtp, sequence);

        await repository.SaveAsync(game, cancellationToken: cancellationToken);
        var domainEvents = game.DrainDomainEvents();

        logger.LogInformation("Game {GameId} started. Risk={Risk}, Bet={Bet}, Lanes={Lanes}, RTP={Rtp}",
            game.Id, request.RiskLevel, request.BetAmount, request.Lanes, request.TargetRtp);

        await PublishAsync(domainEvents, cancellationToken);

        return new StartGameResult(game.Id, request.PlayerId, request.BetAmount, request.RiskLevel, request.TargetRtp, request.Lanes, GameStatus.Active);
    }

    public Task MoveForwardAsync(Guid gameId, string playerId, string? actionId = null, CancellationToken cancellationToken = default) =>
        ApplyMutationAsync(
            gameId,
            playerId,
            actionId,
            actionName: "MoveForward",
            mutate: game =>
            {
                var result = game.Advance(mathService);
                logger.LogInformation("Game {GameId} step {Step}: {Outcome}. Multiplier={Multiplier}",
                    gameId, result.Step, result.Outcome, result.Multiplier);
            },
            cancellationToken);

    public Task CashOutAsync(Guid gameId, string playerId, string? actionId = null, CancellationToken cancellationToken = default) =>
        ApplyMutationAsync(
            gameId,
            playerId,
            actionId,
            actionName: "CashOut",
            mutate: game =>
            {
                var result = game.CashOut();
                logger.LogInformation("Game {GameId} cashed out at step {Step}. Payout={Payout}",
                    gameId, result.Step, result.Payout);
            },
            cancellationToken);

    public async Task<GameStateResult?> GetGameStateAsync(Guid gameId, CancellationToken cancellationToken = default)
    {
        var game = await repository.GetAsync(gameId, cancellationToken);
        return game is null ? null : GameStateResult.Create(game.ToSnapshot());
    }

    /// <summary>
    /// Template for any action that mutates a game under the per-game lock:
    /// acquire → ownership check → idempotency check → caller-supplied mutation →
    /// versioned save → release → dispatch domain events.
    /// </summary>
    private async Task ApplyMutationAsync(
        Guid gameId,
        string playerId,
        string? actionId,
        string actionName,
        Action<Game> mutate,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<INotification> domainEvents = [];
        var lockHeld = false;
        try
        {
            var game = await repository.AcquireAndGetAsync(gameId, cancellationToken);
            lockHeld = true;

            if (game is null)
            {
                throw new KeyNotFoundException($"Game {gameId} not found.");
            }

            game.EnsureOwnedBy(playerId);

            if (actionId is not null && game.IsRetryOf(actionId))
            {
                logger.LogInformation("Game {GameId} duplicate {Action} action {ActionId} ignored",
                    gameId, actionName, actionId);
                return;
            }

            var expectedVersion = game.Version;
            mutate(game);
            if (actionId is not null) game.RecordAction(actionId);

            await repository.SaveAsync(game, expectedVersion, cancellationToken);
            domainEvents = game.DrainDomainEvents();
        }
        finally
        {
            if (lockHeld)
            {
                await repository.ReleaseAsync(gameId, cancellationToken);
            }
        }

        await PublishAsync(domainEvents, cancellationToken);
    }

    // State is persisted first, then events are published — handlers receive a consistent view.
    private async Task PublishAsync(IEnumerable<INotification> domainEvents, CancellationToken cancellationToken)
    {
        foreach (var domainEvent in domainEvents)
        {
            await publisher.Publish(domainEvent, cancellationToken);
        }
    }
}
