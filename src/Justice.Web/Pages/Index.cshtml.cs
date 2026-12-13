using Justice.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Justice.Web.Pages;

public sealed class IndexModel : PageModel
{
    public IActionResult OnGet()
    {
        if (User.IsInRole(nameof(UserRole.Manager)))
        {
            return RedirectToPage("/Manager/Tasks");
        }

        if (User.IsInRole(nameof(UserRole.Administrator)))
        {
            return RedirectToPage("/Admin/Accounts");
        }

        if (User.IsInRole(nameof(UserRole.Director)))
        {
            return RedirectToPage("/Director/Summary");
        }

        return RedirectToPage(User.Identity?.IsAuthenticated == true ? "/AccessDenied" : "/Login");
    }
}
