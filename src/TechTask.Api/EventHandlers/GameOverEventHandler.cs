using MediatR;
using Microsoft.AspNetCore.SignalR;
using TechTask.Api.Hubs;
using TechTask.Domain.Events;

namespace TechTask.Api.EventHandlers;

public sealed class GameOverEventHandler(IHubContext<GameHub, IGameHubClient> hubContext) : INotificationHandler<GameOverEvent>
{
    public Task Handle(GameOverEvent notification, CancellationToken cancellationToken) =>
        hubContext.Clients
            .Group(GameHubGroups.ForGame(notification.GameId))
            .GameOver(new GameOverMessage(notification.GameId, notification.Step));
}
