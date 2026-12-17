using FreightFlow.Application.Inspections;
using FreightFlow.Application.Trailers;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Yard;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Pages.Inspections;

public class CreateModel(ITrailerService trailers, IInspectionService inspections) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public int TrailerId { get; set; }

    [BindProperty]
    public InspectionType Type { get; set; } = InspectionType.YardCheck;

    [BindProperty]
    public string? Notes { get; set; }

    // Model binding can fill a list from form fields named Items[0].Component, Items[0].Result, ...
    [BindProperty]
    public List<ChecklistLine> Items { get; set; } = [];

    public Trailer Trailer { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Trailer = await trailers.GetAsync(TrailerId, ct);
        Items = Enum.GetValues<TrailerComponent>()
            .Where(c => c != TrailerComponent.ReeferUnit || Trailer.Type == TrailerType.Reefer)
            .Select(c => new ChecklistLine { Component = c, Result = CheckResult.Pass })
            .ToList();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var checkedItems = Items
            .Where(i => i.Result != CheckResult.NotChecked)
            .Select(i => new InspectionItemInput(i.Component, i.Result == CheckResult.Pass, i.Notes))
            .ToList();

        try
        {
            var outcome = await inspections.RecordAsync(new RecordInspectionCommand(TrailerId, Type, checkedItems, Notes), ct);

            if (outcome.WorkOrdersCreated.Count == 0)
            {
                this.Success("Inspection passed.");
            }
            else
            {
                var numbers = string.Join(", ", outcome.WorkOrdersCreated.Select(w => w.Number));
                this.Error($"Inspection failed: opened {numbers}." +
                           (outcome.TrailerTakenOutOfService ? " The trailer is now OUT OF SERVICE." : ""));
            }

            return RedirectToPage("/Trailers/Details", new { id = TrailerId });
        }
        catch (DomainException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            Trailer = await trailers.GetAsync(TrailerId, ct);
            return Page();
        }
    }

    public enum CheckResult
    {
        Pass,
        Fail,
        NotChecked
    }

    public class ChecklistLine
    {
        public TrailerComponent Component { get; set; }
        public CheckResult Result { get; set; }
        public string? Notes { get; set; }
    }
}
