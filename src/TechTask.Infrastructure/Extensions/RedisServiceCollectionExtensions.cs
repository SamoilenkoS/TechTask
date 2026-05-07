using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using TechTask.Domain.Abstractions;
using TechTask.Infrastructure.Repositories;

namespace TechTask.Infrastructure.Extensions;

public static class RedisServiceCollectionExtensions
{
    public static void AddRedisRepository(this IServiceCollection services, string connectionString, int keyTtlHours)
    {
        // Lazy connection: defer Connect() until the multiplexer is first resolved by DI.
        // Avoids a side effect during service registration and lets the host fail-fast on
        // the very first request rather than during Configure-time.
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });

        services.AddSingleton<IGameRepository>(serviceProvider =>
            new RedisGameRepository(
                serviceProvider.GetRequiredService<IConnectionMultiplexer>(),
                TimeSpan.FromHours(keyTtlHours)));
    }
}
