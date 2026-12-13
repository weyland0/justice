using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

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
