using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> b)
    {
        b.ToTable("Expenses", table =>
        {
            table.HasCheckConstraint("CK_Expense_Amount", "CAST(Amount AS NUMERIC) > 0");
            table.HasCheckConstraint("CK_Expense_Category", "length(trim(Category)) BETWEEN 1 AND 80");
            table.HasCheckConstraint("CK_Expense_Description", "length(trim(Description)) BETWEEN 1 AND 300");
        });
        b.HasKey(e => e.Id);
        b.HasIndex(e => new { e.Date, e.Category });
        b.HasIndex(e => new { e.InvoiceId, e.IsVoided });
        b.Property(e => e.Revision).IsConcurrencyToken();
        b.Property(e => e.Amount).HasColumnType("TEXT");
        b.HasOne<Invoice>().WithMany().HasForeignKey(e => e.InvoiceId).OnDelete(DeleteBehavior.Restrict);
    }
}
