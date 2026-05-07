namespace TechTask.Api.Hubs;

public record GameStartedMessage(
    Guid GameId,
    string PlayerId,
    decimal BetAmount,
    int TotalLanes,
    string RiskLevel,
    decimal TargetRtp,
    string Status);
