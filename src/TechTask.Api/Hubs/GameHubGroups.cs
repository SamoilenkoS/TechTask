namespace TechTask.Api.Hubs;

internal static class GameHubGroups
{
    internal static string ForGame(Guid gameId) => $"game-{gameId}";
}
