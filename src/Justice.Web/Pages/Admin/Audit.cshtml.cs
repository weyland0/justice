using Justice.Contracts;
using Microsoft.AspNetCore.Authorization;

namespace Justice.Web.Pages.Admin;

[Authorize(Roles = nameof(UserRole.Administrator))]
public sealed class AuditModel(IAccounts accounts, IConfiguration configuration) : JusticePage
{
    public IReadOnlyList<AuditDto> Entries { get; private set; } = [];
    public CompanyClock Clock { get; } = new(configuration);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Entries = await accounts.AccessAuditAsync(Actor, cancellationToken);
    }
}
