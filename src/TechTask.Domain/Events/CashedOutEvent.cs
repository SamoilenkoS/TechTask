using MediatR;

namespace TechTask.Domain.Events;

public record CashedOutEvent(
    Guid GameId,
    int Step,
    decimal Multiplier,
    decimal Payout) : INotification;
