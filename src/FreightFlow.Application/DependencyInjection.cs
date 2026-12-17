using FreightFlow.Application.Inspections;
using FreightFlow.Application.SampleData;
using FreightFlow.Application.Trailers;
using FreightFlow.Application.Workshop;
using FreightFlow.Application.Yard;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FreightFlow.Application;

/// <summary>
/// Each layer exposes one extension method that registers its own services.
/// Program.cs then reads like a table of contents: AddApplication(), AddInfrastructure(...).
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Scoped = one instance per HTTP request. Services share the same DbContext (unit of work)
        // within a request, which is exactly what we want.
        services.AddScoped<ITrailerService, TrailerService>();
        services.AddScoped<IYardService, YardService>();
        services.AddScoped<IInspectionService, InspectionService>();
        services.AddScoped<IWorkshopService, WorkshopService>();
        services.AddScoped<WorkOrderIssuer>();
        services.AddScoped<SampleDataSeeder>();

        // Singleton = one instance for the whole app. TimeProvider is injected (instead of calling
        // DateTimeOffset.UtcNow directly) so tests can freeze or move time.
        services.TryAddSingleton(TimeProvider.System);

        return services;
    }
}
