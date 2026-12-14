using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace DatabasesForDevelopers.Tests.Fixtures;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("shop_test")
        .WithUsername("shop")
        .WithPassword("shop")
        .Build();

    public async ValueTask InitializeAsync()
    {
        try
        {
            await _postgres.StartAsync();
            await using var db = CreateContext();
            await db.Database.MigrateAsync();
        }
        catch
        {
            await _postgres.DisposeAsync();
            throw;
        }
    }

    public ShopDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ShopDbContext>()
            .UseNpgsql(_postgres.GetConnectionString(), o => o.CommandTimeout(30))
            .Options;
        return new ShopDbContext(options);
    }

    public ValueTask DisposeAsync() => _postgres.DisposeAsync();
}

[CollectionDefinition("PostgreSQL")]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture> { }
