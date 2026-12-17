using System.ComponentModel.DataAnnotations;
using FreightFlow.Application.Workshop;
using FreightFlow.Domain.Common;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Pages.Mechanics;

public class IndexModel(IWorkshopService workshop) : PageModel
{
    public IReadOnlyList<MechanicWorkload> Mechanics { get; private set; } = [];

    [BindProperty]
    public MechanicInput Input { get; set; } = new();

    public async Task OnGetAsync(CancellationToken ct) => Mechanics = await workshop.ListMechanicsAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var mechanic = await workshop.RegisterMechanicAsync(
                    new RegisterMechanicCommand(Input.FullName, Input.EmployeeNumber, Input.Specialty), ct);
                this.Success($"{mechanic.FullName} added.");
                return RedirectToPage();
            }
            catch (DomainException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        Mechanics = await workshop.ListMechanicsAsync(ct);
        return Page();
    }

    public class MechanicInput
    {
        [Required, StringLength(100)]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = "";

        [Required, StringLength(20)]
        [Display(Name = "Employee #")]
        public string EmployeeNumber { get; set; } = "";

        [StringLength(100)]
        public string? Specialty { get; set; }
    }
}
