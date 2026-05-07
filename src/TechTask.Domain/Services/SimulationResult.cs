namespace TechTask.Domain.Services;

public record SimulationResult(int Rounds, decimal TargetRtp, decimal ObservedRtp)
{
    public decimal DeviationPercent => Math.Abs(ObservedRtp - TargetRtp) / TargetRtp * 100m;
}
