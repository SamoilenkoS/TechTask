using TechTask.Domain.Enums;

namespace TechTask.Domain.Entities;

public record AdvanceResult(int Step, LaneOutcome Outcome, decimal Multiplier, decimal Payout, GameStatus Status);
