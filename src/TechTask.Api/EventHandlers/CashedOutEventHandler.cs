using MediatR;
using Microsoft.AspNetCore.SignalR;
using TechTask.Api.Hubs;
using TechTask.Domain.Events;

namespace TechTask.Api.EventHandlers;

public sealed class CashedOutEventHandler(IHubContext<GameHub, IGameHubClient> hubContext) : INotificationHandler<CashedOutEvent>
{
    public Task Handle(CashedOutEvent notification, CancellationToken cancellationToken) =>
        hubContext.Clients
            .Group(GameHubGroups.ForGame(notification.GameId))
            .CashoutResult(new CashoutResultMessage(
                notification.GameId,
                notification.Step,
                notification.Multiplier,
                notification.Payout));
}
