using System.ComponentModel.DataAnnotations;
using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Trailers;
using FreightFlow.Application.Yard;
using FreightFlow.Domain.Common;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FreightFlow.Web.Pages.Yard;

public class CheckInModel(IYardService yard, ITrailerService trailers) : PageModel
{
    // [BindProperty] = "fill this from the posted form". Validation attributes run automatically
    // and their results land in ModelState.
    [BindProperty]
    public CheckInInput Input { get; set; } = new();

    public SelectList TrailerOptions { get; private set; } = null!;
    public SelectList LocationOptions { get; private set; } = null!;

    public async Task OnGetAsync(int? trailerId, int? locationId, CancellationToken ct)
    {
        Input.TrailerId = trailerId;
        Input.YardLocationId = locationId;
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
            var visit = await yard.CheckInAsync(new CheckInCommand(Input.TrailerId!.Value, Input.YardLocationId, Input.Notes), ct);
            this.Success($"Trailer {visit.Trailer.TrailerNumber} checked in" +
                         (visit.YardLocation is null ? " (no location yet)." : $" to {visit.YardLocation.Code}."));
            return RedirectToPage("/Trailers/Details", new { id = visit.TrailerId });
        }
        catch (DomainException ex)
        {
            // Business-rule violation: show it on the form instead of crashing.
            ModelState.AddModelError(string.Empty, ex.Message);
            await LoadOptionsAsync(ct);
            return Page();
        }
    }

    private async Task LoadOptionsAsync(CancellationToken ct)
    {
        var offSite = await trailers.SearchAsync(new TrailerSearchCriteria(Availability: TrailerAvailability.OffSite), ct);
        TrailerOptions = new SelectList(
            offSite.Select(t => new { t.Id, Text = $"{t.TrailerNumber} · {t.Type} · {t.Carrier}" }), "Id", "Text");

        var free = await yard.ListFreeLocationsAsync(ct);
        LocationOptions = new SelectList(
            free.Select(l => new { l.Id, Text = $"{l.Code} ({Display.Label(l.Type)})" }), "Id", "Text");
    }

    public class CheckInInput
    {
        [Required(ErrorMessage = "Choose the trailer arriving at the gate.")]
        [Display(Name = "Trailer")]
        public int? TrailerId { get; set; }

        [Display(Name = "Yard location")]
        public int? YardLocationId { get; set; }

        [StringLength(500)]
        public string? Notes { get; set; }
    }
}
