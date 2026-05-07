using TechTask.Application.Options;
using TechTask.Application.Validation;
using TechTask.Domain.Enums;

namespace TechTask.Application.Models;

public record StartGameRequest(
    string PlayerId,
    decimal BetAmount,
    RiskLevel RiskLevel,
    decimal TargetRtp = 0.95m,
    int? Seed = null,
    int Lanes = 20,
    Guid? GameId = null)
{
    /// <summary>Returns null if valid, otherwise the message to relay to the caller.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(PlayerId))
        {
            return ValidationMessages.PlayerIdRequired;
        }
        if (BetAmount <= 0)
        {
            return ValidationMessages.BetAmountMustBePositive;
        }
        if (!Enum.IsDefined(RiskLevel))
        {
            return ValidationMessages.RiskLevelInvalid;
        }
        if (TargetRtp is <= 0 or > 1)
        {
            return ValidationMessages.TargetRtpOutOfRange;
        }
        if (Lanes <= 0)
        {
            return ValidationMessages.LanesMustBePositive;
        }
        return null;
    }

    /// <summary>
    /// Builds a service-layer request from a public input by filling in defaults from
    /// <see cref="GameOptions"/>. Used by both the REST controller and the SignalR hub
    /// so the mapping rules live in one place.
    /// </summary>
    public static StartGameRequest Create(
        string playerId,
        decimal betAmount,
        RiskLevel riskLevel,
        decimal? targetRtp,
        int? seed,
        int? lanes,
        GameOptions options,
        Guid? gameId = null) => new(
            playerId,
            betAmount,
            riskLevel,
            targetRtp ?? options.DefaultTargetRtp,
            seed,
            lanes ?? options.MaxLanes,
            gameId);
}
