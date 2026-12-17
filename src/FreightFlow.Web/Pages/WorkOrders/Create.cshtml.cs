using System.ComponentModel.DataAnnotations;
using FreightFlow.Application.Trailers;
using FreightFlow.Application.Workshop;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FreightFlow.Web.Pages.WorkOrders;

public class CreateModel(IWorkshopService workshop, ITrailerService trailers) : PageModel
{
    [BindProperty]
    public WorkOrderInput Input { get; set; } = new();

    public SelectList TrailerOptions { get; private set; } = null!;

    public async Task OnGetAsync(int? trailerId, CancellationToken ct)
    {
        Input.TrailerId = trailerId;
        await LoadOptionsAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await LoadOptionsAsync(ct);
            return Page();
        }

        try
        {
            var workOrder = await workshop.CreateWorkOrderAsync(new CreateWorkOrderCommand(
                Input.TrailerId!.Value, Input.Type, Input.Priority, Input.Title, Input.Description), ct);

            this.Success($"{workOrder.Number} opened." +
                         (workOrder.TakesTrailerOutOfService ? $" {workOrder.Trailer.TrailerNumber} is now out of service." : ""));
            return RedirectToPage("Details", new { id = workOrder.Id });
        }
        catch (DomainException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            await LoadOptionsAsync(ct);
            return Page();
        }
    }

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        var all = await trailers.SearchAsync(new(), ct);
        TrailerOptions = new SelectList(all.Select(t => new { t.Id, Text = $"{t.TrailerNumber} · {t.Type}" }), "Id", "Text");
    }

    public class WorkOrderInput
    {
        [Required(ErrorMessage = "Choose a trailer.")]
        [Display(Name = "Trailer")]
        public int? TrailerId { get; set; }

        public WorkOrderType Type { get; set; } = WorkOrderType.Repair;

        public WorkOrderPriority Priority { get; set; } = WorkOrderPriority.Medium;

        [Required, StringLength(200)]
        public string Title { get; set; } = "";

        [StringLength(2000)]
        public string? Description { get; set; }
    }
}
