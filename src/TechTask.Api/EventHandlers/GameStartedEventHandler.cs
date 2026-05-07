using MediatR;
using Microsoft.AspNetCore.SignalR;
using TechTask.Api.Hubs;
using TechTask.Domain.Enums;
using TechTask.Domain.Events;

namespace TechTask.Api.EventHandlers;

public sealed class GameStartedEventHandler(IHubContext<GameHub, IGameHubClient> hubContext) : INotificationHandler<GameStartedEvent>
{
    public Task Handle(GameStartedEvent notification, CancellationToken cancellationToken) =>
        hubContext.Clients
            .Group(GameHubGroups.ForGame(notification.GameId))
            .GameStarted(new GameStartedMessage(
                notification.GameId,
                notification.PlayerId,
                notification.BetAmount,
                notification.TotalLanes,
                notification.RiskLevel.ToString(),
                notification.TargetRtp,
                GameStatus.Active.ToString()));
}
