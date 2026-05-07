using MediatR;
using Microsoft.AspNetCore.SignalR;
using TechTask.Api.Hubs;
using TechTask.Domain.Events;

namespace TechTask.Api.EventHandlers;

public sealed class StepAdvancedEventHandler(IHubContext<GameHub, IGameHubClient> hubContext) : INotificationHandler<StepAdvancedEvent>
{
    public Task Handle(StepAdvancedEvent notification, CancellationToken cancellationToken) =>
        hubContext.Clients
            .Group(GameHubGroups.ForGame(notification.GameId))
            .StepResult(new StepResultMessage(
                notification.GameId,
                notification.Step,
                notification.Outcome.ToString(),
                notification.Multiplier,
                notification.CurrentPayout,
                notification.Status.ToString()));
}
