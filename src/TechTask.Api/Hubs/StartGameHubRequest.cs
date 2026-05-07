using TechTask.Domain.Enums;

namespace TechTask.Api.Hubs;

public record StartGameHubRequest(
    string PlayerId,
    decimal BetAmount,
    RiskLevel RiskLevel,
    decimal? TargetRtp = null,
    int? Seed = null,
    int? Lanes = null);
