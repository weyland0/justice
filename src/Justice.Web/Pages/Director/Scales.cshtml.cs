using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Justice.Web.Pages.Director;

[Authorize(Roles = nameof(UserRole.Director))]
public sealed class ScalesModel(IManagement management, IConfiguration configuration) : JusticePage
{
    [BindProperty]
    public ScaleForm Input { get; set; } = new();

    [BindProperty]
    public DateTime? Effective { get; set; }

    public CompanyClock Clock { get; } = new(configuration);
    public IReadOnlyList<ScaleDto> Scales { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken) => await LoadAsync(cancellationToken);

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var options = Input.Options.Select(row => new ScaleOptionInput(row.Novelty, row.Qualification, row.Coefficient));
                await management.CreateScaleAsync(Actor, new CreateScaleRequest(Input.Name, options.ToArray()), cancellationToken);
                Notice("Проект шкалы создан.");
                return RedirectToPage();
            }
            catch (JusticeException exception)
            {
                ShowError(exception);
            }
        }

        await LoadAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostPublishAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Effective is null)
            ModelState.AddModelError(nameof(Effective), "Укажите дату вступления в силу.");

        if (ModelState.IsValid)
        {
            try
            {
                await management.PublishScaleAsync(Actor, id, new PublishScaleRequest(Clock.ToUtc(Effective!.Value)), cancellationToken);
                Notice("Версия шкалы утверждена.");
                return RedirectToPage();
            }
            catch (JusticeException exception)
            {
                ShowError(exception, string.Empty);
            }
            catch (ArgumentException)
            {
                ModelState.AddModelError(nameof(Effective), "Проверьте время в часовом поясе компании.");
            }
        }

        await LoadAsync(cancellationToken);
        return Page();
    }

    private async Task LoadAsync(CancellationToken cancellationToken) =>
        Scales = await management.ListScalesAsync(Actor, cancellationToken);

    public sealed class ScaleForm
    {
        public string Name { get; set; } = "";
        public List<OptionForm> Options { get; set; } = [new()];
    }

    public sealed class OptionForm
    {
        public string Novelty { get; set; } = "";
        public string Qualification { get; set; } = "";
        public decimal Coefficient { get; set; } = 1;
    }
}
