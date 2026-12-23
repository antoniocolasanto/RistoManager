using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>,
    IEntityTypeConfiguration<InvoiceLine>, IEntityTypeConfiguration<InvoicePurchase>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.ToTable("Invoices");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.SupplierId, x.Year, x.Number }).IsUnique();
        b.HasIndex(x => x.Date);
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Purchases).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<InvoiceLine> b)
    {
        b.ToTable("InvoiceLines");
        b.HasKey(x => new { x.InvoiceId, x.Position });
    }

    public void Configure(EntityTypeBuilder<InvoicePurchase> b)
    {
        b.ToTable("InvoicePurchases");
        b.HasKey(x => new { x.InvoiceId, x.PurchaseId });
        b.HasIndex(x => x.PurchaseId).IsUnique();
        b.HasOne<Purchase>().WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);
    }
}
