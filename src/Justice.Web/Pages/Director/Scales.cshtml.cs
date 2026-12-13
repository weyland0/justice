using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Api;
using Justice.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Justice.Web.Pages.Director;

[Authorize(Roles = nameof(UserRole.Director))]
public sealed class ScalesModel(ManagementService management, IConfiguration configuration, Mutations mutations) : JusticePage
{
    [BindProperty] public string Definition { get; set; } = "";
    [BindProperty]
    public Guid? Id
    {
        get; set;
    }
    [BindProperty]
    public Guid RequestId
    {
        get; set;
    }
    [BindProperty] public long Version { get; set; } = 1;
    [BindProperty]
    public DateTime? Effective
    {
        get; set;
    }
    public CompanyClock Clock { get; } = new(configuration);
    public IReadOnlyList<ScaleDto> Scales { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);
    public async Task<IActionResult> OnPostSaveAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(ct);
            return Page();
        }

        try
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.Converters.Add(new DecimalStringConverter());
            var input = JsonSerializer.Deserialize<ScaleDefinitionRequest>(Definition, options) ?? throw V1Mapping.Invalid("definition");
            await mutations.RunAsync(Actor, RequestId, Id == null ? "web.scales.create" : "web.scales.edit", new
            {
                Id,
                input
            }, UserRole.Director, Id == null ? null : "scale", Id, () => management.SaveDefinitionAsync(Actor, Id, input, ct), Id == null ? 201 : 200, ct);
            Notice("Проект шкалы сохранён.");
            return RedirectToPage();
        }
        catch (JusticeException e) { ShowError(e, ""); }
        catch (JsonException) { ModelState.AddModelError("", "Проверьте определение шкалы."); }
        await LoadAsync(ct);
        return Page();
    }
    public async Task<IActionResult> OnPostPublishAsync(Guid id, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(ct);
            return Page();
        }

        try
        {
            var input = new PublishScaleRequest(Effective == null ? default : Clock.ToUtc(Effective.Value)) { Version = Version };
            await mutations.RunAsync(Actor, RequestId, "web.scales.approve", new
            {
                id,
                input
            }, UserRole.Director, "scale", id, () => management.PublishScaleAsync(Actor, id, input, ct), ct: ct);
            Notice("Шкала утверждена.");
            return RedirectToPage();
        }
        catch (JusticeException e) { ShowError(e, ""); }
        catch (ArgumentException) { ModelState.AddModelError("Effective", "Проверьте время."); }
        await LoadAsync(ct);
        return Page();
    }
    private async Task LoadAsync(CancellationToken ct) => Scales = await management.ListScalesAsync(Actor, ct);
}
