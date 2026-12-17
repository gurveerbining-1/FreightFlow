using System.ComponentModel.DataAnnotations;
using FreightFlow.Application.Trailers;
using FreightFlow.Domain.Common;
using FreightFlow.Domain.Yard;
using FreightFlow.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FreightFlow.Web.Pages.Trailers;

public class CreateModel(ITrailerService trailers) : PageModel
{
    [BindProperty]
    public RegisterInput Input { get; set; } = new();

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var trailer = await trailers.RegisterAsync(
                new RegisterTrailerCommand(Input.TrailerNumber, Input.LicensePlate, Input.Type, Input.Carrier), ct);
            this.Success($"Trailer {trailer.TrailerNumber} registered.");
            return RedirectToPage("Details", new { id = trailer.Id });
        }
        catch (DomainException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return Page();
        }
    }

    /// <summary>
    /// Input model ("view model"): what the form posts. Kept separate from the Trailer entity so a user
    /// can never post fields they shouldn't control (like ServiceStatus) — this prevents over-posting.
    /// </summary>
    public class RegisterInput
    {
        [Required, StringLength(20), RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "Letters, digits and dashes only.")]
        [Display(Name = "Trailer number")]
        public string TrailerNumber { get; set; } = "";

        [Required, StringLength(15)]
        [Display(Name = "License plate")]
        public string LicensePlate { get; set; } = "";

        [Required]
        public TrailerType Type { get; set; } = TrailerType.DryVan;

        [Required, StringLength(100)]
        public string Carrier { get; set; } = "";
    }
}
