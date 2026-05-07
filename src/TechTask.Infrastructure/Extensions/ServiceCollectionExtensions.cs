using Microsoft.Extensions.DependencyInjection;
using TechTask.Application.Abstractions;
using TechTask.Application.Services;
using TechTask.Domain.Abstractions;
using TechTask.Domain.Services;
using TechTask.Infrastructure.Repositories;

namespace TechTask.Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public static void AddGameServices(this IServiceCollection services)
    {
        services.AddSingleton<IOutcomeEngine, OutcomeEngine>();
        services.AddSingleton<IMathService, MathService>();
        services.AddScoped<IGameService, GameService>();
    }

    public static void AddInMemoryRepository(this IServiceCollection services) =>
        services.AddSingleton<IGameRepository, InMemoryGameRepository>();
}
