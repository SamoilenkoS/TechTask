using MediatR;

namespace TechTask.Domain.Events;

public record GameOverEvent(Guid GameId, int Step) : INotification;
