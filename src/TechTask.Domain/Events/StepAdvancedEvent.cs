using MediatR;
using TechTask.Domain.Enums;

namespace TechTask.Domain.Events;

public record StepAdvancedEvent(
    Guid GameId,
    int Step,
    LaneOutcome Outcome,
    decimal Multiplier,
    decimal CurrentPayout,
    GameStatus Status) : INotification;
