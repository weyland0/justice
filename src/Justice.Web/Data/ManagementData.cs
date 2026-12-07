using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

public sealed class ScaleVersion
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public Guid AuthorId { get; set; }
    public DateTimeOffset? EffectiveAt { get; set; }
    public List<ScaleOption> Options { get; set; } = [];
}

public sealed class ScaleOption
{
    public Guid Id { get; set; }
    public Guid ScaleId { get; set; }
    public string Novelty { get; set; } = "";
    public string Qualification { get; set; } = "";
    public decimal Coefficient { get; set; }
}

public sealed class Payment
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public Account Employee { get; set; } = null!;
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public long Version { get; set; }
    public List<PaymentRevision> Revisions { get; set; } = [];
}

public sealed class PaymentRevision
{
    public Guid PaymentId { get; set; }
    public long Version { get; set; }
    public decimal Salary { get; set; }
    public decimal? Bonus { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset SavedAt { get; set; }
    public Guid AuthorId { get; set; }
    public string AuthorName { get; set; } = "";
    public string StatisticsJson { get; set; } = "";
}

internal sealed class ScaleConfiguration : IEntityTypeConfiguration<ScaleVersion>, IEntityTypeConfiguration<ScaleOption>
{
    public void Configure(EntityTypeBuilder<ScaleVersion> entity)
    {
        entity.ToTable("ScaleVersions");
        entity.HasIndex(scale => scale.EffectiveAt).IsUnique();
        entity.Property(scale => scale.EffectiveAt).IsConcurrencyToken();
        entity.HasMany(scale => scale.Options).WithOne().HasForeignKey(option => option.ScaleId);
        entity.HasOne<Account>().WithMany().HasForeignKey(scale => scale.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ScaleOption> entity)
    {
        entity.ToTable("ScaleOptions", table => table.HasCheckConstraint("CK_ScaleOptions_PositiveCoefficient", "\"Coefficient\" > 0"));
        entity.HasIndex(option => new { option.ScaleId, option.Novelty, option.Qualification }).IsUnique();
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>, IEntityTypeConfiguration<PaymentRevision>
{
    public void Configure(EntityTypeBuilder<Payment> entity)
    {
        entity.ToTable("Payments", table => table.HasCheckConstraint("CK_Payments_Period", "\"From\" < \"To\""));
        entity.HasIndex(payment => new { payment.EmployeeId, payment.From, payment.To }).IsUnique();
        entity.Property(payment => payment.Version).IsConcurrencyToken();
        entity.HasOne(payment => payment.Employee).WithMany().HasForeignKey(payment => payment.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(payment => payment.Revisions).WithOne().HasForeignKey(revision => revision.PaymentId);
    }

    public void Configure(EntityTypeBuilder<PaymentRevision> entity)
    {
        entity.ToTable("PaymentRevisions", table => table.HasCheckConstraint("CK_PaymentRevisions_Amounts",
            "\"Salary\" >= 0 AND (\"Bonus\" IS NULL OR \"Bonus\" >= 0)"));
        entity.HasKey(revision => new { revision.PaymentId, revision.Version });
        entity.HasOne<Account>().WithMany().HasForeignKey(revision => revision.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
