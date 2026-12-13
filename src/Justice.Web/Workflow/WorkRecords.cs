using Justice.Contracts;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Workflow;

public sealed class WorkTask
{
    public Guid Id
    {
        get; set;
    }
    public Guid EmployeeId
    {
        get; set;
    }
    public Account Employee { get; set; } = null!;
    public Guid ManagerId
    {
        get; set;
    }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string ExpectedResult { get; set; } = "";
    public Guid ScaleVersionId
    {
        get; set;
    }
    public Guid ScaleOptionId
    {
        get; set;
    }
    public string AttributesJson { get; set; } = "{}";
    public long? ActualMilliseconds
    {
        get; set;
    }
    public decimal? WeightedMilliseconds
    {
        get; set;
    }
    public decimal Coefficient
    {
        get; set;
    }
    public WorkStatus Status
    {
        get; set;
    }
    public TimerState TimerState
    {
        get; set;
    }
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt
    {
        get; set;
    }
    public Guid? AcceptedReportId
    {
        get; set;
    }
    public DateTimeOffset? AcceptedAt
    {
        get; set;
    }
    public decimal? ActualHours
    {
        get; set;
    }
    public decimal? WeightedHours
    {
        get; set;
    }
    public List<WorkInterval> Intervals { get; set; } = [];
    public List<WorkReport> Reports { get; set; } = [];
}

public sealed class WorkInterval
{
    public Guid Id
    {
        get; set;
    }
    public Guid TaskId
    {
        get; set;
    }
    public Guid EmployeeId
    {
        get; set;
    }
    public DateTimeOffset Start
    {
        get; set;
    }
    public DateTimeOffset? End
    {
        get; set;
    }
    public long Version { get; set; } = 1;
}

public sealed class WorkReport
{
    public Guid Id
    {
        get; set;
    }
    public Guid TaskId
    {
        get; set;
    }
    public int Revision
    {
        get; set;
    }
    public Guid SubmittedBy
    {
        get; set;
    }
    public string Text { get; set; } = "";
    public string? Link
    {
        get; set;
    }
    public string IntervalsSnapshotJson { get; set; } = "[]";
    public string ReviewedIntervalsJson { get; set; } = "[]";
    public DateTimeOffset SubmittedAt
    {
        get; set;
    }
    public ReviewDecision? Decision
    {
        get; set;
    }
    public string? Comment
    {
        get; set;
    }
    public Guid? ReviewedBy
    {
        get; set;
    }
    public string? ReviewerName
    {
        get; set;
    }
    public DateTimeOffset? ReviewedAt
    {
        get; set;
    }
}

public sealed class WorkTaskMapping : IEntityTypeConfiguration<WorkTask>
{
    public void Configure(EntityTypeBuilder<WorkTask> builder)
    {
        builder.ToTable("WorkTasks", table =>
            table.HasCheckConstraint("CK_WorkTask_PositiveCoefficient", "\"Coefficient\" > 0"));
        builder.Property(task => task.Title).HasMaxLength(200);
        builder.Property(task => task.Description).HasMaxLength(4000);
        builder.Property(task => task.ExpectedResult).HasMaxLength(4000);
        builder.Property(task => task.Version).IsConcurrencyToken();
        builder.Property(task => task.Coefficient).HasPrecision(12, 4);
        builder.Property(task => task.WeightedMilliseconds).HasPrecision(28, 4);
        builder.HasIndex(task => new { task.EmployeeId, task.Status });
        builder.HasIndex(task => task.AcceptedAt);
        builder.HasOne(task => task.Employee).WithMany().HasForeignKey(task => task.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany().HasForeignKey(task => task.ManagerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(task => task.Intervals).WithOne()
            .HasForeignKey(interval => new { interval.TaskId, interval.EmployeeId })
            .HasPrincipalKey(task => new { task.Id, task.EmployeeId });
        builder.HasMany(task => task.Reports).WithOne().HasForeignKey(report => report.TaskId);
    }
}

public sealed class WorkIntervalMapping : IEntityTypeConfiguration<WorkInterval>
{
    public void Configure(EntityTypeBuilder<WorkInterval> builder)
    {
        builder.ToTable("WorkIntervals", table =>
            table.HasCheckConstraint("CK_WorkInterval_Chronology", "\"End\" IS NULL OR \"End\" >= \"Start\""));
        builder.HasIndex(interval => interval.EmployeeId).IsUnique().HasFilter("\"End\" IS NULL");
        builder.HasIndex(interval => new { interval.EmployeeId, interval.Start });
        builder.Property(interval => interval.Version).IsConcurrencyToken();
    }
}

public sealed class WorkReportMapping : IEntityTypeConfiguration<WorkReport>
{
    public void Configure(EntityTypeBuilder<WorkReport> builder)
    {
        builder.ToTable("WorkReports");
        builder.HasIndex(report => new { report.TaskId, report.Revision }).IsUnique();
        builder.Property(report => report.Text).HasMaxLength(8000);
        builder.Property(report => report.Link).HasMaxLength(2048);
        builder.Property(report => report.Comment).HasMaxLength(2000);
    }
}
