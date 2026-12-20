using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("Suppliers");
        builder.HasKey(supplier => supplier.Id);
        builder.Property(supplier => supplier.Name).HasMaxLength(160).IsRequired();
        builder.Property(supplier => supplier.ContactName).HasMaxLength(160);
        builder.Property(supplier => supplier.Email).HasMaxLength(320);
        builder.Property(supplier => supplier.Phone).HasMaxLength(80);
        builder.Property(supplier => supplier.Address).HasMaxLength(500);
        builder.Property(supplier => supplier.Notes).HasMaxLength(2_000);
        builder.Property(supplier => supplier.IsArchived).IsRequired();
        builder.Property(supplier => supplier.CreatedAtUtc).IsRequired();
        builder.Property(supplier => supplier.UpdatedAtUtc).IsRequired();
        builder.HasIndex(supplier => supplier.Name);
        builder.HasIndex(supplier => supplier.IsArchived);
    }
}
