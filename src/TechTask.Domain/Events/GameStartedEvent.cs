using MediatR;
using TechTask.Domain.Enums;

namespace TechTask.Domain.Events;

public record GameStartedEvent(
    Guid GameId,
    string PlayerId,
    decimal BetAmount,
    int TotalLanes,
    RiskLevel RiskLevel,
    decimal TargetRtp) : INotification;
