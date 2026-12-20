using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.ToTable("Recipes");
        builder.HasKey(recipe => recipe.Id);
        builder.Property(recipe => recipe.Name).HasMaxLength(160).IsRequired();
        builder.Property(recipe => recipe.Description).HasMaxLength(2_000);
        builder.Property(recipe => recipe.IsArchived).IsRequired();
        builder.Property(recipe => recipe.CreatedAtUtc).IsRequired();
        builder.Property(recipe => recipe.UpdatedAtUtc).IsRequired();
        builder.HasIndex(recipe => recipe.Name);
        builder.HasIndex(recipe => recipe.IsArchived);

        builder.HasMany(recipe => recipe.Versions)
            .WithOne()
            .HasForeignKey(version => version.RecipeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(recipe => recipe.Versions)
            .HasField("_versions")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
