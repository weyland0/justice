using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Justice.Web.Data;

internal sealed class RequestReceiptConfiguration : IEntityTypeConfiguration<RequestReceipt>
{
    public void Configure(EntityTypeBuilder<RequestReceipt> entity)
    {
        entity.ToTable("RequestReceipts");
        entity.HasKey(receipt => new
        {
            receipt.ActorId,
            receipt.Operation,
            receipt.RequestId
        });
        entity.Property(receipt => receipt.Operation).HasMaxLength(120);
        entity.HasOne<Account>().WithMany().HasForeignKey(receipt => receipt.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
