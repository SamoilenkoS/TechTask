namespace TechTask.Api.Hubs;

public record StepResultMessage(
    Guid GameId,
    int Step,
    string Outcome,
    decimal Multiplier,
    decimal CurrentPayout,
    string Status);
