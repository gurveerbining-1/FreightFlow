using FreightFlow.Application.Yard;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Pages.Yard;

public class IndexModel(IYardService yard) : PageModel
{
    public YardBoard Board { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => Board = await yard.GetYardBoardAsync(ct);
}
