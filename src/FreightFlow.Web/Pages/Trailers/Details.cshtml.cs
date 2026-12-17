using FreightFlow.Application.Trailers;
using FreightFlow.Application.Workshop;
using FreightFlow.Application.Yard;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Workshop;
using FreightFlow.Domain.Yard;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FreightFlow.Web.Pages.Trailers;

public class DetailsModel(ITrailerService trailers, IYardService yard, IWorkshopService workshop, TimeProvider time) : PageModel
{
    public Trailer Trailer { get; private set; } = null!;
    public IReadOnlyList<WorkOrder> WorkOrders { get; private set; } = [];
    public SelectList FreeLocations { get; private set; } = null!;
    public DateTimeOffset Now { get; private set; }

    // Route: /Trailers/Details/5  (see "{id:int}" in the .cshtml @page directive)
    public async Task OnGetAsync(int id, CancellationToken ct)
    {
        Now = time.GetUtcNow();
        Trailer = await trailers.GetAsync(id, ct); // throws NotFoundException -> 404 via NotFoundExceptionFilter
        WorkOrders = await workshop.ListForTrailerAsync(id, ct);

        var free = await yard.ListFreeLocationsAsync(ct);
        FreeLocations = new SelectList(free.Select(l => new { l.Id, Text = $"{l.Code} ({Display.Label(l.Type)})" }), "Id", "Text");
    }

    public Task<IActionResult> OnPostCheckOutAsync(int id, CancellationToken ct) =>
        RunAsync(id, () => yard.CheckOutAsync(id, ct), "Trailer checked out and dispatched.");

    public Task<IActionResult> OnPostMoveAsync(int id, int locationId, CancellationToken ct) =>
        RunAsync(id, () => yard.AssignLocationAsync(id, locationId, ct), "Location updated.");

    /// <summary>Run an action; on a business-rule violation show the message instead of an error page.</summary>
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
