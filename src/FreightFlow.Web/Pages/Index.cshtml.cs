using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Workshop;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Pages;

// A Razor Page = a .cshtml view + this "PageModel" class.
// OnGetAsync runs for GET requests; OnPost{Name}Async runs for <form method="post" asp-page-handler="{Name}">.
// Dependencies arrive through the constructor, resolved by the DI container.
public class IndexModel(IDashboardQueries dashboard, IWorkshopService workshop, TimeProvider time) : PageModel
{
    public DashboardSummary Summary { get; private set; } = null!;
    public DateTimeOffset Now { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Now = time.GetUtcNow();
        Summary = await dashboard.GetSummaryAsync(Now, ct);
    }

    public async Task<IActionResult> OnPostGeneratePreventiveMaintenanceAsync(CancellationToken ct)
    {
        var created = await workshop.GenerateDuePreventiveMaintenanceAsync(ct);
        this.Success(created == 0
            ? "No new preventive maintenance needed — every overdue trailer already has a work order."
            : $"Opened {created} preventive maintenance work order(s).");
        return RedirectToPage(); // Post/Redirect/Get: refreshing the page won't repeat the action
    }
}
