namespace TechTask.Api.Hubs;

public interface IGameHubClient
{
    Task GameStarted(GameStartedMessage message);
    Task StepResult(StepResultMessage message);
    Task GameOver(GameOverMessage message);
    Task CashoutResult(CashoutResultMessage message);
    Task Error(string message);
}
