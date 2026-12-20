using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class IngredientConfiguration : IEntityTypeConfiguration<Ingredient>
{
    public void Configure(EntityTypeBuilder<Ingredient> builder)
    {
        builder.ToTable("Ingredients");
        builder.HasKey(ingredient => ingredient.Id);
        builder.Property(ingredient => ingredient.Name).HasMaxLength(160).IsRequired();
        builder.Property(ingredient => ingredient.Category).HasMaxLength(100);
        builder.Property(ingredient => ingredient.Description).HasMaxLength(2_000);
        builder.Property(ingredient => ingredient.BaseUnit).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(ingredient => ingredient.IsArchived).IsRequired();
        builder.Property(ingredient => ingredient.CreatedAtUtc).IsRequired();
        builder.Property(ingredient => ingredient.UpdatedAtUtc).IsRequired();
        builder.HasIndex(ingredient => ingredient.Name);
        builder.HasIndex(ingredient => ingredient.IsArchived);

        builder.OwnsOne(ingredient => ingredient.Nutrition, nutrition =>
        {
            nutrition.Property(profile => profile.BasisQuantity).HasColumnName("NutritionBasisQuantity");
            nutrition.Property(profile => profile.BasisUnit)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasColumnName("NutritionBasisUnit");
            nutrition.Property(profile => profile.Calories).HasColumnName("CaloriesPerBasis");
            nutrition.Property(profile => profile.ProteinGrams).HasColumnName("ProteinGramsPerBasis");
            nutrition.Property(profile => profile.CarbohydrateGrams).HasColumnName("CarbohydrateGramsPerBasis");
            nutrition.Property(profile => profile.FatGrams).HasColumnName("FatGramsPerBasis");
        });
        builder.Navigation(ingredient => ingredient.Nutrition).IsRequired(false);
    }
}
