using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Workshop;
using FreightFlow.Domain.Workshop;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FreightFlow.Web.Pages.WorkOrders;

public class IndexModel(IWorkshopService workshop, TimeProvider time) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public WorkOrderStatus? Status { get; set; }
    [BindProperty(SupportsGet = true)] public WorkOrderPriority? Priority { get; set; }
    [BindProperty(SupportsGet = true)] public int? MechanicId { get; set; }
    [BindProperty(SupportsGet = true)] public bool OpenOnly { get; set; }

    public IReadOnlyList<WorkOrder> Results { get; private set; } = [];
    public SelectList MechanicOptions { get; private set; } = null!;
    public DateTimeOffset Now { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Now = time.GetUtcNow();
        Results = await workshop.SearchAsync(new WorkOrderSearchCriteria(Status, Priority, MechanicId, OpenOnly, Q), ct);

        var mechanics = await workshop.ListMechanicsAsync(ct);
        MechanicOptions = new SelectList(mechanics.Select(m => m.Mechanic), "Id", "FullName", MechanicId);
    }
}
