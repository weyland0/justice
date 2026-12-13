using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> entity)
    {
        entity.ToTable("Accounts");
        entity.HasIndex(account => account.Login).IsUnique();
        entity.HasIndex(account => account.ManagerId);
        entity.Property(account => account.Login).HasMaxLength(100);
        entity.Property(account => account.DisplayName).HasMaxLength(200);
        entity.Property(account => account.SessionVersion).IsConcurrencyToken();
        entity.Property(account => account.Version).IsConcurrencyToken();
        entity.Ignore(account => account.Roles);
        entity.HasOne<Account>().WithMany().HasForeignKey(account => account.ManagerId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Department>().WithMany().HasForeignKey(account => account.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DepartmentAccessConfiguration : IEntityTypeConfiguration<DepartmentAccess>
{
    public void Configure(EntityTypeBuilder<DepartmentAccess> entity)
    {
        entity.ToTable("DirectorDepartments");
        entity.HasKey(grant => new { grant.DirectorId, grant.DepartmentId });
        entity.HasOne<Account>().WithMany().HasForeignKey(grant => grant.DirectorId);
        entity.HasOne<Department>().WithMany().HasForeignKey(grant => grant.DepartmentId);
    }
}

internal sealed class AuditConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> entity)
    {
        entity.ToTable("Audit");
        entity.HasIndex(entry => new { entry.Area, entry.OccurredAt });
        entity.HasOne<Account>().WithMany().HasForeignKey(entry => entry.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequestReceiptConfiguration : IEntityTypeConfiguration<RequestReceipt>
{
    public void Configure(EntityTypeBuilder<RequestReceipt> entity)
    {
        entity.ToTable("RequestReceipts");
        entity.HasKey(receipt => new { receipt.ActorId, receipt.Operation, receipt.RequestId });
        entity.Property(receipt => receipt.Operation).HasMaxLength(120);
        entity.HasOne<Account>().WithMany().HasForeignKey(receipt => receipt.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ApiSessionConfiguration : IEntityTypeConfiguration<ApiSession>
{
    public void Configure(EntityTypeBuilder<ApiSession> entity)
    {
        entity.ToTable("ApiSessions");
        entity.HasKey(session => session.TokenHash);
        entity.Property(session => session.TokenHash).HasMaxLength(64);
        entity.HasIndex(session => session.AccountId);
        entity.HasOne<Account>().WithMany().HasForeignKey(session => session.AccountId);
    }
}
