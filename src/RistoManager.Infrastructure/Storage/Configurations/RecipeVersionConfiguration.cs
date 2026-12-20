using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage.Configurations;

internal sealed class RecipeVersionConfiguration : IEntityTypeConfiguration<RecipeVersion>
{
    public void Configure(EntityTypeBuilder<RecipeVersion> builder)
    {
        builder.ToTable("RecipeVersions");
        builder.HasKey(version => version.Id);
        builder.Property(version => version.VersionNumber).IsRequired();
        builder.Property(version => version.EffectiveFrom).IsRequired();
        builder.Property(version => version.Servings).IsRequired();
        builder.Property(version => version.SellingPricePerServing);
        builder.Property(version => version.CreatedAtUtc).IsRequired();
        builder.HasIndex(version => new { version.RecipeId, version.VersionNumber }).IsUnique();
        builder.HasIndex(version => new { version.RecipeId, version.EffectiveFrom });

        builder.HasMany(version => version.Lines)
            .WithOne()
            .HasForeignKey(line => line.RecipeVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(version => version.Lines)
            .HasField("_lines")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
