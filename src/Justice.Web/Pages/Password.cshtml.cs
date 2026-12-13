using Justice.Contracts;
using Justice.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Justice.Web.Pages;

[Authorize]
public sealed class PasswordModel(AccountsService accounts) : JusticePage
{
    [BindProperty] public string OldPassword { get; set; } = "";
    [BindProperty] public string NewPassword { get; set; } = "";
    [BindProperty] public string PasswordConfirmation { get; set; } = "";
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            await accounts.ChangePasswordAsync(Actor, new(OldPassword, NewPassword, PasswordConfirmation), ct);
            await WebSession.SignOutAsync(HttpContext, ct);
            return RedirectToPage("/Login");
        }
        catch (JusticeException e) { ShowError(e, ""); OldPassword = NewPassword = PasswordConfirmation = ""; ModelState.Remove(nameof(OldPassword)); ModelState.Remove(nameof(NewPassword)); ModelState.Remove(nameof(PasswordConfirmation)); return Page(); }
    }
}
