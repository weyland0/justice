using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Workflow;

public sealed class WorkIntervalMapping : IEntityTypeConfiguration<WorkInterval>
{
    public void Configure(EntityTypeBuilder<WorkInterval> builder)
    {
        builder.ToTable("WorkIntervals", table => table.HasCheckConstraint("CK_WorkInterval_Chronology", "\"End\" IS NULL OR \"End\" >= \"Start\""));
        builder.HasIndex(interval => interval.EmployeeId).IsUnique().HasFilter("\"End\" IS NULL");
        builder.HasIndex(interval => new
        {
            interval.EmployeeId,
            interval.Start
        });
        builder.Property(interval => interval.Version).IsConcurrencyToken();
    }
}
