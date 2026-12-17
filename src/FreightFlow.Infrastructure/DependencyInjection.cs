using FreightFlow.Application.Abstractions;
using FreightFlow.Application.SampleData;
using FreightFlow.Infrastructure.Persistence;
using FreightFlow.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FreightFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        // Registers FreightFlowDbContext as Scoped and tells EF Core to use PostgreSQL via Npgsql.
        services.AddDbContext<FreightFlowDbContext>(options => options.UseNpgsql(connectionString));

        // "When someone asks for ITrailerRepository, give them a TrailerRepository."
        services.AddScoped<ITrailerRepository, TrailerRepository>();
        services.AddScoped<IYardLocationRepository, YardLocationRepository>();
        services.AddScoped<IWorkOrderRepository, WorkOrderRepository>();
        services.AddScoped<IMechanicRepository, MechanicRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IDashboardQueries, DashboardQueries>();

        return services;
    }

    /// <summary>Applies migrations (creates/updates tables) and optionally seeds demo data. Called once at startup.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, bool seedSampleData, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FreightFlowDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("FreightFlow.Database");

        if (db.Database.GetMigrations().Any())
        {
            logger.LogInformation("Applying EF Core migrations...");
            await db.Database.MigrateAsync(ct);
        }
        else
        {
            // Fallback so the app runs before you've created your first migration. See README, step 3.
            logger.LogWarning("No migrations found; creating the schema with EnsureCreated(). " +
                "Run 'dotnet ef migrations add InitialCreate' to switch to migrations.");
            await db.Database.EnsureCreatedAsync(ct);
        }

        if (seedSampleData)
        {
            await scope.ServiceProvider.GetRequiredService<SampleDataSeeder>().SeedAsync(ct);
        }
    }
}
