using System.ComponentModel.DataAnnotations;
using Justice.Contracts;
using Justice.Web.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages;

[AllowAnonymous]
public sealed class LoginModel(IAccounts accounts) : JusticePage
{
    [BindProperty]
    public Credentials Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl
    {
        get; set;
    }

    public IActionResult OnGet()
    {
        return User.Identity?.IsAuthenticated == true ? RedirectToPage("/Index") : Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var user = await accounts.SignInAsync(new LoginRequest(Input.Login, Input.Password), cancellationToken);
            if (!user.Roles.Any(x => x != UserRole.Employee))
            {
                ModelState.AddModelError(string.Empty, "Для входа исполнителя откройте приложение Justice для Windows.");
                return Page();
            }

            await WebSession.SignInAsync(HttpContext, user, cancellationToken);
            if (user.RequirePasswordChange)
            {
                return RedirectToPage("/Password");
            }

            return Url.IsLocalUrl(ReturnUrl) ? LocalRedirect(ReturnUrl!) : RedirectToPage("/Index");
        }
        catch (JusticeException exception)
        {
            ShowError(exception);
            return Page();
        }
    }

    public sealed class Credentials
    {
        [Required(ErrorMessage = "Введите логин.")]
        public string Login { get; set; } = "";

        [Required(ErrorMessage = "Введите пароль.")]
        public string Password { get; set; } = "";
    }
}
