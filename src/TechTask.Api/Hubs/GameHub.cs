using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using TechTask.Application.Abstractions;
using TechTask.Application.Models;
using TechTask.Application.Options;

namespace TechTask.Api.Hubs;

public sealed class GameHub(
    IGameService gameService,
    IOptions<GameOptions> gameOptions,
    ILogger<GameHub> logger) : Hub<IGameHubClient>
{
    /// <summary>Create a game over SignalR and subscribe the caller to its broadcast group.</summary>
    public Task StartGame(StartGameHubRequest request) => InvokeSafelyAsync(async () =>
    {
        // Pre-allocate gameId so the caller is added to the group BEFORE the
        // GameStartedEvent is published; otherwise the broadcast would miss them.
        var gameId = Guid.NewGuid();
        var serviceRequest = StartGameRequest.Create(
            request.PlayerId,
            request.BetAmount,
            request.RiskLevel,
            request.TargetRtp,
            request.Seed,
            request.Lanes,
            gameOptions.Value,
            gameId);

        if (serviceRequest.Validate() is { } error)
        {
            await Clients.Caller.Error(error);
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GameHubGroups.ForGame(gameId));
        await gameService.StartGameAsync(serviceRequest);

        logger.LogInformation("Connection {ConnectionId} started game {GameId}", Context.ConnectionId, gameId);
    });

    /// <summary>Join an existing game's broadcast group after ownership is verified.</summary>
    public Task JoinGame(Guid gameId, string playerId) => InvokeSafelyAsync(async () =>
    {
        var state = await gameService.GetGameStateAsync(gameId);

        if (state is null)
        {
            await Clients.Caller.Error($"Game {gameId} not found.");
            return;
        }

        if (!string.Equals(state.PlayerId, playerId, StringComparison.Ordinal))
        {
            await Clients.Caller.Error("Game does not belong to this player.");
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GameHubGroups.ForGame(gameId));
        await Clients.Caller.GameStarted(new GameStartedMessage(
            state.GameId,
            state.PlayerId,
            state.BetAmount,
            state.TotalLanes,
            state.RiskLevel.ToString(),
            state.TargetRtp,
            state.Status.ToString()));

        logger.LogInformation("Connection {ConnectionId} joined game {GameId}", Context.ConnectionId, gameId);
    });

    /// <summary>
    /// Advance one step. Broadcasting is handled by <see cref="EventHandlers.StepAdvancedEventHandler"/>
    /// and <see cref="EventHandlers.GameOverEventHandler"/> via MediatR.
    /// </summary>
    public Task MoveForward(Guid gameId, string playerId, string? actionId = null) =>
        InvokeSafelyAsync(() => gameService.MoveForwardAsync(gameId, playerId, actionId));

    /// <summary>Cash out. Broadcasting is handled by <see cref="EventHandlers.CashedOutEventHandler"/> via MediatR.</summary>
    public Task CashOut(Guid gameId, string playerId, string? actionId = null) =>
        InvokeSafelyAsync(() => gameService.CashOutAsync(gameId, playerId, actionId));

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        logger.LogInformation("Connection {ConnectionId} disconnected", Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Wraps every public hub method: any non-cancellation exception is funneled to the
    /// caller as a stable <c>Error</c> event. Known safe exceptions surface their original
    /// message; unknown ones are logged with full stack and downgraded to a generic retry
    /// message so internal details don't leak over the wire.
    /// </summary>
    private async Task InvokeSafelyAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await SendErrorAsync(ex);
        }
    }

    private Task SendErrorAsync(Exception exception)
    {
        if (exception is InvalidOperationException
            or KeyNotFoundException
            or UnauthorizedAccessException
            or TimeoutException)
        {
            return Clients.Caller.Error(exception.Message);
        }

        logger.LogError(exception, "Unhandled game hub error for connection {ConnectionId}", Context.ConnectionId);
        return Clients.Caller.Error("Temporary server error. Please retry.");
    }
}
