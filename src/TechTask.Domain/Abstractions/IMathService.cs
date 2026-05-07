using TechTask.Domain.Enums;
using TechTask.Domain.Services;

namespace TechTask.Domain.Abstractions;

public interface IMathService
{
    /// <summary>
    /// Multiplier for cashing out at <paramref name="step"/>.
    /// Formula: targetRtp / (1 - collisionProbability)^step
    /// </summary>
    double GetMultiplier(int step, RiskLevel riskLevel, decimal targetRtp);

    /// <summary>
    /// Runs <paramref name="rounds"/> simulated games where the player cashes out at a
    /// uniformly random step in [1, <paramref name="maxLanes"/>] and returns the observed
    /// RTP. Deterministic when <paramref name="seed"/> is provided.
    /// </summary>
    SimulationResult RunMonteCarloSimulation(
        RiskLevel riskLevel,
        decimal targetRtp,
        int rounds = 1_000_000,
        int? seed = null,
        int maxLanes = 20);
}
