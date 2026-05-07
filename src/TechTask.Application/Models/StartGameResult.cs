using TechTask.Domain.Enums;

namespace TechTask.Application.Models;

public record StartGameResult(
    Guid GameId,
    string PlayerId,
    decimal BetAmount,
    RiskLevel RiskLevel,
    decimal TargetRtp,
    int TotalLanes,
    GameStatus Status);
