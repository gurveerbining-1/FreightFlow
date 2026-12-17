using FreightFlow.Application.Workshop;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FreightFlow.Web.Pages.WorkOrders;

public class DetailsModel(IWorkshopService workshop) : PageModel
{
    public WorkOrder WorkOrder { get; private set; } = null!;
    public SelectList MechanicOptions { get; private set; } = null!;

    public async Task OnGetAsync(int id, CancellationToken ct)
    {
        WorkOrder = await workshop.GetAsync(id, ct);

        var mechanics = await workshop.ListMechanicsAsync(ct);
        MechanicOptions = new SelectList(
            mechanics.Where(m => m.Mechanic.IsActive)
                     .Select(m => new { m.Mechanic.Id, Text = $"{m.Mechanic.FullName} ({m.OpenWorkOrders} open)" }),
            "Id", "Text", WorkOrder.AssignedMechanicId);
    }

    // Each button posts to its own named handler: asp-page-handler="Assign" -> OnPostAssignAsync.

    public Task<IActionResult> OnPostAssignAsync(int id, int mechanicId, CancellationToken ct) =>
        RunAsync(id, () => workshop.AssignAsync(id, mechanicId, ct), "Mechanic assigned.");

    public Task<IActionResult> OnPostStartAsync(int id, CancellationToken ct) =>
        RunAsync(id, () => workshop.StartAsync(id, ct), "Work started.");

    public Task<IActionResult> OnPostCompleteAsync(int id, string? resolution, decimal laborHours, CancellationToken ct) =>
        RunAsync(id, () => workshop.CompleteAsync(id, resolution ?? "", laborHours, ct), "Work order completed.");

    public Task<IActionResult> OnPostCancelAsync(int id, string? reason, CancellationToken ct) =>
        RunAsync(id, () => workshop.CancelAsync(id, reason ?? "", ct), "Work order cancelled.");

    private async Task<IActionResult> RunAsync(int id, Func<Task> action, string successMessage)
    {
        try
        {
            await action();
            this.Success(successMessage);
        }
        catch (DomainException ex)
        {
            this.Error(ex.Message);
        }

        return RedirectToPage(new { id });
    }
}
