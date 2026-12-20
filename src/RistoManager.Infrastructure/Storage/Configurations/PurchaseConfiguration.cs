using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.ToTable("Purchases");
        builder.HasKey(purchase => purchase.Id);
        builder.Property(purchase => purchase.PurchaseDate).IsRequired();
        builder.Property(purchase => purchase.DocumentReference).HasMaxLength(160);
        builder.Property(purchase => purchase.Notes).HasMaxLength(2_000);
        builder.Property(purchase => purchase.CreatedAtUtc).IsRequired();

        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(purchase => purchase.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(purchase => purchase.Items)
            .WithOne()
            .HasForeignKey(item => item.PurchaseId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(purchase => purchase.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(purchase => purchase.PurchaseDate);
        builder.HasIndex(purchase => new { purchase.SupplierId, purchase.PurchaseDate });
    }
}
