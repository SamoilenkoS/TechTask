using TechTask.Domain.Abstractions;
using TechTask.Domain.Enums;

namespace TechTask.Domain.Services;

public sealed class OutcomeEngine : IOutcomeEngine
{
    public IReadOnlyList<LaneOutcome> Generate(RiskLevel riskLevel, decimal targetRtp, int lanes, int? seed = null)
    {
        if (lanes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lanes));
        }

        ValidateTargetRtp(targetRtp);

        var collisionProbability = CollisionProbability(riskLevel);
        var rng = seed.HasValue ? new Random(CombineSeed(seed.Value, riskLevel, targetRtp)) : Random.Shared;
        var sequence = new LaneOutcome[lanes];
        GenerateInto(sequence, collisionProbability, rng);

        return Array.AsReadOnly(sequence);
    }

    private static void GenerateInto(Span<LaneOutcome> sequence, double collisionProbability, Random rng)
    {
        for (var i = 0; i < sequence.Length; ++i)
        {
            sequence[i] = rng.NextDouble() < collisionProbability ? LaneOutcome.Collision : LaneOutcome.Safe;
        }
    }

    internal static void ValidateTargetRtp(decimal targetRtp)
    {
        if (targetRtp is <= 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(targetRtp), "RTP must be between 0 and 1.");
        }
    }

    internal static double CollisionProbability(RiskLevel riskLevel) => riskLevel switch
    {
        RiskLevel.Low => 0.10,
        RiskLevel.Medium => 0.20,
        RiskLevel.High => 0.30,
        _ => throw new ArgumentOutOfRangeException(nameof(riskLevel))
    };

    private static int CombineSeed(int seed, RiskLevel riskLevel, decimal targetRtp)
    {
        var scaledRtp = decimal.ToInt32(decimal.Round(targetRtp * 1_000_000m, 0));
        return HashCode.Combine(seed, riskLevel, scaledRtp);
    }
}
