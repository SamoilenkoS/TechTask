using TechTask.Domain.Enums;

namespace TechTask.Api.Contracts;

/// <summary>Wire DTO for <c>POST /games</c>.</summary>
public record CreateGameRequest(
    string PlayerId,
    decimal BetAmount,
    RiskLevel RiskLevel,
    decimal? TargetRtp = null,
    int? Seed = null,
    int? Lanes = null);
