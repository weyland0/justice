using Justice.Web.Data;

namespace Justice.Web.Application.Common;

public sealed class ManagementAudit(JusticeDb db, TimeProvider clock)
{
    public void Record(Guid actor, string action, string target, string details)
    {
        db.Audit.Add(new AuditEntry
        {
            ActorId = actor,
            OccurredAt = clock.GetUtcNow(),
            Area = "management",
            Action = action,
            Target = target,
            Details = details
        });
    }
}
