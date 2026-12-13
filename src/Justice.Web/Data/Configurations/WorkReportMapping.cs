using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Workflow;

public sealed class WorkReportMapping : IEntityTypeConfiguration<WorkReport>
{
    public void Configure(EntityTypeBuilder<WorkReport> builder)
    {
        builder.ToTable("WorkReports");
        builder.HasIndex(report => new
        {
            report.TaskId,
            report.Revision
        }).IsUnique();
        builder.Property(report => report.Text).HasMaxLength(8000);
        builder.Property(report => report.Link).HasMaxLength(2048);
        builder.Property(report => report.Comment).HasMaxLength(2000);
    }
}
