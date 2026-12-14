using StackExchange.Redis;
using Testcontainers.Redis;
using Xunit;

namespace DatabasesForDevelopers.Tests.Fixtures;

public sealed class RedisFixture : IAsyncLifetime
{
    private readonly RedisContainer _redis =
        new RedisBuilder("redis:7-alpine").Build();

    public IConnectionMultiplexer Connection
    {
        get;
        private set;
    } = null!;

    public async ValueTask InitializeAsync()
    {
        await _redis.StartAsync();

        Connection = await ConnectionMultiplexer
            .ConnectAsync(_redis.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        Connection?.Dispose();

        await _redis.DisposeAsync();
    }
}

[CollectionDefinition("Cache consistency")]
public sealed class CacheConsistencyCollection :
    ICollectionFixture<PostgresFixture>,
    ICollectionFixture<RedisFixture>
{
}