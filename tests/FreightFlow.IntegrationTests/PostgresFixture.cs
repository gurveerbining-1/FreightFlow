using FreightFlow.Application;
using FreightFlow.Application.Abstractions;
using FreightFlow.Infrastructure;
using FreightFlow.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace FreightFlow.IntegrationTests;

/// <summary>
/// Starts ONE throwaway PostgreSQL container for the whole test run (xUnit "collection fixture"),
/// then gives each test its own fresh database inside it, so tests never see each other's data.
/// Requires Docker. Azure DevOps Microsoft-hosted Ubuntu agents have Docker installed.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>
    /// Builds the REAL dependency-injection container (AddApplication + AddInfrastructure, exactly as
    /// Program.cs does) against a brand-new database. This also proves the DI wiring is valid.
    /// </summary>
    public async Task<ServiceProvider> CreateAppAsync()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "test_" + Guid.NewGuid().ToString("N")
        }.ConnectionString;

        var services = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(connectionString)
            .AddSingleton<ICurrentUser>(new TestUser());

        var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,  // catches "singleton depends on scoped" mistakes
            ValidateOnBuild = true  // fails fast if any registration can't be constructed
        });

        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<FreightFlowDbContext>().Database.EnsureCreatedAsync();
        return provider;
    }

    private sealed class TestUser : ICurrentUser
    {
        public string Name => "integration.test";
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
