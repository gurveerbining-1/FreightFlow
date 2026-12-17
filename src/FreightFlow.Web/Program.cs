using FreightFlow.Application;
using FreightFlow.Application.Abstractions;
using FreightFlow.Infrastructure;
using FreightFlow.Web.Services;

// ---------------------------------------------------------------------------------------------
// 1. BUILD: register services in the dependency-injection (DI) container.
//    Nothing runs yet; we are only telling .NET "when someone needs X, create Y".
// ---------------------------------------------------------------------------------------------
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddRazorPages()
    .AddMvcOptions(options => options.Filters.Add(new NotFoundExceptionFilter()));

builder.Services.AddApplication();   // services + business logic   (FreightFlow.Application)
builder.Services.AddInfrastructure(  // EF Core + PostgreSQL         (FreightFlow.Infrastructure)
    builder.Configuration.GetConnectionString("FreightFlow")
    ?? throw new InvalidOperationException("Connection string 'FreightFlow' is not configured."));

builder.Services.AddSingleton<ICurrentUser, ConfiguredCurrentUser>();
builder.Services.AddHealthChecks();

var app = builder.Build();

// ---------------------------------------------------------------------------------------------
// 2. PIPELINE: the middleware every HTTP request passes through, in this order.
// ---------------------------------------------------------------------------------------------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/StatusCode", "?code={0}");
app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapHealthChecks("/health");

// ---------------------------------------------------------------------------------------------
// 3. STARTUP TASKS, then RUN.
// ---------------------------------------------------------------------------------------------
await app.Services.InitializeDatabaseAsync(seedSampleData: app.Configuration.GetValue("SeedSampleData", false));

app.Run();

// Makes the auto-generated Program class visible to WebApplicationFactory<Program> in tests.
public partial class Program;
