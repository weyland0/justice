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
        entity.HasOne<Account>().WithMany().HasForeignKey(account => account.ManagerId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Department>().WithMany().HasForeignKey(account => account.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
