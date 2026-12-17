using FreightFlow.Application.Abstractions;
using FreightFlow.Application.Trailers;
using FreightFlow.Domain.Yard;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Pages.Trailers;

public class IndexModel(ITrailerService trailers) : PageModel
{
    // SupportsGet = also bind from the query string (?q=...&type=...), so filtered URLs are shareable.
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public TrailerType? Type { get; set; }
    [BindProperty(SupportsGet = true)] public TrailerAvailability? Availability { get; set; }

    public IReadOnlyList<Trailer> Results { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) =>
        Results = await trailers.SearchAsync(new TrailerSearchCriteria(Q, Type, Availability), ct);
}
