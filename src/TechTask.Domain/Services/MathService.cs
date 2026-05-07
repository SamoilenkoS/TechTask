using TechTask.Domain.Abstractions;
using TechTask.Domain.Enums;

namespace TechTask.Domain.Services;

public sealed class MathService : IMathService
{
    public double GetMultiplier(int step, RiskLevel riskLevel, decimal targetRtp)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        OutcomeEngine.ValidateTargetRtp(targetRtp);
        return MultiplierCore(step, OutcomeEngine.CollisionProbability(riskLevel), (double)targetRtp);
    }

    public SimulationResult RunMonteCarloSimulation(
        RiskLevel riskLevel,
        decimal targetRtp,
        int rounds = 1_000_000,
        int? seed = null,
        int maxLanes = 20)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rounds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLanes);
        OutcomeEngine.ValidateTargetRtp(targetRtp);

        var rng = seed.HasValue ? new Random(seed.Value) : new Random();
        var collisionProbability = OutcomeEngine.CollisionProbability(riskLevel);
        var targetRtpDouble = (double)targetRtp;
        var sequence = new LaneOutcome[maxLanes];
        double totalPayout = 0.0;

        for (var i = 0; i < rounds; ++i)
        {
            var cashOutStep = rng.Next(1, maxLanes + 1);
            for (var lane = 0; lane < maxLanes; ++lane)
                sequence[lane] = rng.NextDouble() < collisionProbability ? LaneOutcome.Collision : LaneOutcome.Safe;
            var survived = true;

            for (var step = 1; step <= cashOutStep; ++step)
            {
                if (sequence[step - 1] == LaneOutcome.Collision)
                {
                    survived = false;
                    break;
                }
            }

            if (survived)
            {
                totalPayout += MultiplierCore(cashOutStep, collisionProbability, targetRtpDouble);
            }
        }

        var observedRtp = (decimal)(totalPayout / rounds);
        return new SimulationResult(rounds, targetRtp, observedRtp);
    }

    private static double MultiplierCore(int step, double collisionProbability, double targetRtp)
        => targetRtp / Math.Pow(1.0 - collisionProbability, step);
}
