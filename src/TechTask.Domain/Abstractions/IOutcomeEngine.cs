using TechTask.Domain.Enums;

namespace TechTask.Domain.Abstractions;

public interface IOutcomeEngine
{
    IReadOnlyList<LaneOutcome> Generate(RiskLevel riskLevel, decimal targetRtp, int lanes, int? seed = null);
}
