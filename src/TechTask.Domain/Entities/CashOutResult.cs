using TechTask.Domain.Enums;

namespace TechTask.Domain.Entities;

public record CashOutResult(int Step, decimal Multiplier, decimal Payout, GameStatus Status);
