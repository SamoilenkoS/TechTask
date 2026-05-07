using TechTask.Domain.Enums;

namespace TechTask.Domain.Entities;

public record GameSnapshot(
    Guid Id,
    string PlayerId,
    long Version,
    decimal BetAmount,
    RiskLevel RiskLevel,
    decimal TargetRtp,
    IReadOnlyList<LaneOutcome> Sequence,
    int CurrentStep,
    GameStatus Status,
    decimal CurrentMultiplier,
    IReadOnlyList<string>? ProcessedActionIds = null);
