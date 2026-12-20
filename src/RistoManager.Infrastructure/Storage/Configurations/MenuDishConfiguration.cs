using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class MenuDishConfiguration : IEntityTypeConfiguration<MenuDish>
{
    public void Configure(EntityTypeBuilder<MenuDish> builder)
    {
        builder.ToTable("MenuDishes", table =>
        {
            table.HasCheckConstraint("CK_MenuDish_Name", "length(trim(Name)) BETWEEN 1 AND 160");
            table.HasCheckConstraint("CK_MenuDish_Price", "CAST(Price AS NUMERIC) > 0");
        });
        builder.HasKey(dish => dish.Id);
        builder.Property(dish => dish.Name).HasMaxLength(160).IsRequired();
        builder.Property(dish => dish.Price).HasColumnType("TEXT");
        builder.Property(dish => dish.Revision).IsConcurrencyToken();
        builder.HasIndex(dish => new { dish.IsArchived, dish.Name });
        builder.HasOne<Recipe>().WithMany().HasForeignKey(dish => dish.RecipeId).OnDelete(DeleteBehavior.Restrict);
    }
}
