namespace TechTask.Application.Options;

public sealed class GameOptions
{
    public const string SectionName = "Game";

    /// <summary>Default RTP applied to a game when the request doesn't supply one. Range (0, 1].</summary>
    public decimal DefaultTargetRtp { get; set; } = 0.95m;

    /// <summary>Default lane count applied to a game when the request doesn't supply one.</summary>
    public int MaxLanes { get; set; } = 20;
}
