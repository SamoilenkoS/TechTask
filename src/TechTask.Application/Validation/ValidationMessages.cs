namespace TechTask.Application.Validation;

/// <summary>
/// Centralised user-facing validation strings. Grouping them here keeps the wording
/// consistent across REST and SignalR entry points and is the natural seam for swapping
/// in <c>IStringLocalizer</c>-backed lookups when the project picks up i18n.
/// </summary>
public static class ValidationMessages
{
    public const string PlayerIdRequired = "PlayerId is required.";
    public const string BetAmountMustBePositive = "BetAmount must be positive.";
    public const string RiskLevelInvalid = "RiskLevel must be Low, Medium, or High.";
    public const string TargetRtpOutOfRange = "TargetRtp must be between 0 and 1.";
    public const string LanesMustBePositive = "Lanes must be positive.";
}
