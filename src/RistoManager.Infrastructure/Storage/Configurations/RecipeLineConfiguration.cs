using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class RecipeLineConfiguration : IEntityTypeConfiguration<RecipeLine>
{
    public void Configure(EntityTypeBuilder<RecipeLine> builder)
    {
        builder.ToTable("RecipeLines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.IngredientNameAtVersion).HasMaxLength(160).IsRequired();
        builder.Property(line => line.Quantity).IsRequired();
        builder.Property(line => line.Unit).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(line => new { line.RecipeVersionId, line.LineNumber }).IsUnique();
        builder.HasIndex(line => line.IngredientId);
        builder.HasOne<Ingredient>()
            .WithMany()
            .HasForeignKey(line => line.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.OwnsOne(line => line.NutritionSnapshot, nutrition =>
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
        builder.Navigation(line => line.NutritionSnapshot).IsRequired(false);
    }
}
