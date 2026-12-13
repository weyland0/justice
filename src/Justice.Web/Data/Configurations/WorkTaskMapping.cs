using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Workflow;

public sealed class WorkTaskMapping : IEntityTypeConfiguration<WorkTask>
{
    public void Configure(EntityTypeBuilder<WorkTask> builder)
    {
        builder.ToTable("WorkTasks", table => table.HasCheckConstraint("CK_WorkTask_PositiveCoefficient", "\"Coefficient\" > 0"));
        builder.Property(task => task.Title).HasMaxLength(200);
        builder.Property(task => task.Description).HasMaxLength(4000);
        builder.Property(task => task.ExpectedResult).HasMaxLength(4000);
        builder.Property(task => task.Version).IsConcurrencyToken();
        builder.Property(task => task.Coefficient).HasPrecision(12, 4);
        builder.Property(task => task.WeightedMilliseconds).HasPrecision(28, 4);
        builder.HasIndex(task => new
        {
            task.EmployeeId,
            task.Status
        });
        builder.HasIndex(task => task.AcceptedAt);
        builder.HasOne(task => task.Employee).WithMany().HasForeignKey(task => task.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany().HasForeignKey(task => task.ManagerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(task => task.Intervals).WithOne().HasForeignKey(interval => new
        {
            interval.TaskId,
            interval.EmployeeId
        }).HasPrincipalKey(task => new
        {
            task.Id,
            task.EmployeeId
        });
        builder.HasMany(task => task.Reports).WithOne().HasForeignKey(report => report.TaskId);
    }
}
