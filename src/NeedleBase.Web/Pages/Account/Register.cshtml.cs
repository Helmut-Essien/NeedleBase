using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NeedleBase.Application.Contracts.Auth;
using NeedleBase.Web.Services;

namespace NeedleBase.Web.Pages.Account;

public class RegisterModel : PageModel
{
    private readonly IApiAuthService _authService;
    private readonly ILogger<RegisterModel> _logger;

    public RegisterModel(IApiAuthService authService, ILogger<RegisterModel> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? ErrorMessage { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress]
        [MaxLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required]
        [MinLength(NeedleBase.Application.Common.PasswordPolicy.MinLength, ErrorMessage = NeedleBase.Application.Common.PasswordPolicy.Hint)]
        [MaxLength(NeedleBase.Application.Common.PasswordPolicy.MaxLength)]
        [RegularExpression(NeedleBase.Application.Common.PasswordPolicy.Pattern, ErrorMessage = NeedleBase.Application.Common.PasswordPolicy.Hint)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [Compare(nameof(Password), ErrorMessage = "Passwords do not match")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        [Display(Name = "First name")]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        [Display(Name = "Surname")]
        public string Surname { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        [Display(Name = "Business name")]
        public string BusinessName { get; set; } = string.Empty;

        // The server decides whether a key is required (Platform:RequireLicenseKey) and says so in plain words.
        [MaxLength(200)]
        [Display(Name = "Licence key")]
        public string? LicenseKey { get; set; }

        [MaxLength(40)]
        [Display(Name = "Business phone (optional)")]
        public string? BusinessPhone { get; set; }

        // Client-side gate only: not sent to the Api and not part of any shared DTO.
        // Do not use [Range(typeof(bool), "true", "true")]: jQuery Validate compares the
        // checkbox value "true" to min "True" as strings, so a ticked box always fails.
        // Do not use data-val-required on the checkbox: jquery.validate.unobtrusive skips
        // the required adapter for input[type=checkbox] (it never becomes a client rule).
        [Display(Name = "I agree to the Terms and Conditions and Privacy Policy")]
        public bool AcceptTerms { get; set; }
    }

    public const string AgreeTermsMessage = "Please agree to the Terms and Conditions before creating an account.";

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken = default)
    {
        if (!Input.AcceptTerms)
        {
            ModelState.AddModelError(
                $"{nameof(Input)}.{nameof(Input.AcceptTerms)}",
                AgreeTermsMessage);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var request = new RegisterBusinessRequest(
                Input.Email,
                Input.Password,
                Input.FirstName,
                Input.Surname,
                Input.BusinessName,
                string.IsNullOrWhiteSpace(Input.BusinessPhone) ? null : Input.BusinessPhone.Trim(),
                string.IsNullOrWhiteSpace(Input.LicenseKey) ? null : Input.LicenseKey.Trim());

            var session = await _authService.RegisterBusinessAsync(request, cancellationToken);
            if (session is null)
            {
                ErrorMessage = _authService.LastErrorMessage
                    ?? "Registration failed. Check your details or try a different email.";
                return Page();
            }

            await AuthCookieSignIn.SignInAsync(HttpContext, session, rememberMe: false, _logger);
            return RedirectToPage("/Dashboard/Index");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Registration failed for {Email}", Input.Email);
            ErrorMessage = "An unexpected error occurred. Please try again.";
            return Page();
        }
    }
}
