using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class PurchaseItemConfiguration : IEntityTypeConfiguration<PurchaseItem>
{
    public void Configure(EntityTypeBuilder<PurchaseItem> builder)
    {
        builder.ToTable("PurchaseItems");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.IngredientNameAtPurchase).HasMaxLength(160).IsRequired();
        builder.Property(item => item.PackageContentUnit).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PackageCount).IsRequired();
        builder.Property(item => item.PackageContentQuantity).IsRequired();
        builder.Property(item => item.PricePerPackage).IsRequired();
        builder.Property(item => item.LineTotal).IsRequired();
        builder.Property(item => item.RecordedAtUtc).IsRequired();

        builder.HasOne<Ingredient>()
            .WithMany()
            .HasForeignKey(item => item.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => new { item.PurchaseId, item.LineNumber }).IsUnique();
        builder.HasIndex(item => item.IngredientId);
    }
}
