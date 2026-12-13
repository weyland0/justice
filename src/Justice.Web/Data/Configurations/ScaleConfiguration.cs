using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

internal sealed class ScaleConfiguration : IEntityTypeConfiguration<ScaleVersion>, IEntityTypeConfiguration<ScaleOption>
{
    public void Configure(EntityTypeBuilder<ScaleVersion> entity)
    {
        entity.ToTable("ScaleVersions");
        entity.HasIndex(scale => scale.EffectiveAt).IsUnique();
        entity.Property(scale => scale.EffectiveAt).IsConcurrencyToken();
        entity.Property(scale => scale.Version).IsConcurrencyToken();
        entity.HasMany(scale => scale.Options).WithOne().HasForeignKey(option => option.ScaleId);
        entity.HasOne<Account>().WithMany().HasForeignKey(scale => scale.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ScaleOption> entity)
    {
        entity.ToTable("ScaleOptions", table => table.HasCheckConstraint("CK_ScaleOptions_PositiveCoefficient", "\"Coefficient\" > 0"));
        entity.Property(option => option.AttributesKey).HasMaxLength(64);
        entity.HasIndex(option => new
        {
            option.ScaleId,
            option.AttributesKey
        }).IsUnique();
        entity.Property(option => option.Coefficient).HasPrecision(12, 4);
    }
}
