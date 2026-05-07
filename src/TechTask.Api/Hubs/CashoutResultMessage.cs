namespace TechTask.Api.Hubs;

public record CashoutResultMessage(Guid GameId, int Step, decimal Multiplier, decimal Payout);
