using TechTask.Domain.Entities;
using TechTask.Domain.Enums;

namespace TechTask.Application.Models;

public record GameStateResult(
    Guid GameId,
    string PlayerId,
    long Version,
    decimal BetAmount,
    RiskLevel RiskLevel,
    decimal TargetRtp,
    int CurrentStep,
    int TotalLanes,
    GameStatus Status,
    decimal CurrentMultiplier,
    decimal CurrentPayout)
{
    public static GameStateResult Create(GameSnapshot snapshot) => new(
        snapshot.Id,
        snapshot.PlayerId,
        snapshot.Version,
        snapshot.BetAmount,
        snapshot.RiskLevel,
        snapshot.TargetRtp,
        snapshot.CurrentStep,
        snapshot.Sequence.Count,
        snapshot.Status,
        snapshot.CurrentMultiplier,
        snapshot.BetAmount * snapshot.CurrentMultiplier);
}
