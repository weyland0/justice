using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

internal sealed class DepartmentAccessConfiguration : IEntityTypeConfiguration<DepartmentAccess>
{
    public void Configure(EntityTypeBuilder<DepartmentAccess> entity)
    {
        entity.ToTable("DirectorDepartments");
        entity.HasKey(grant => new
        {
            grant.DirectorId,
            grant.DepartmentId
        });
        entity.HasOne<Account>().WithMany().HasForeignKey(grant => grant.DirectorId);
        entity.HasOne<Department>().WithMany().HasForeignKey(grant => grant.DepartmentId);
    }
}
