using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>, IEntityTypeConfiguration<PaymentRevision>
{
    public void Configure(EntityTypeBuilder<Payment> entity)
    {
        entity.ToTable("Payments", table => table.HasCheckConstraint("CK_Payments_Period", "\"From\" < \"To\""));
        entity.HasIndex(payment => new
        {
            payment.EmployeeId,
            payment.From,
            payment.To
        }).IsUnique();
        entity.Property(payment => payment.Version).IsConcurrencyToken();
        entity.HasOne(payment => payment.Employee).WithMany().HasForeignKey(payment => payment.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(payment => payment.Revisions).WithOne().HasForeignKey(revision => revision.PaymentId);
    }

    public void Configure(EntityTypeBuilder<PaymentRevision> entity)
    {
        entity.ToTable("PaymentRevisions", table => table.HasCheckConstraint("CK_PaymentRevisions_Amounts", "\"Salary\" >= 0 AND (\"Bonus\" IS NULL OR \"Bonus\" >= 0)"));
        entity.HasKey(revision => new
        {
            revision.PaymentId,
            revision.Version
        });
        entity.Property(revision => revision.Salary).HasPrecision(18, 2);
        entity.Property(revision => revision.Bonus).HasPrecision(18, 2);
        entity.HasOne<Account>().WithMany().HasForeignKey(revision => revision.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
