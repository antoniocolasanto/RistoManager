using Microsoft.EntityFrameworkCore;
using RistoManager.Core.Domain;

namespace RistoManager.Infrastructure.Storage;

/// <summary>
/// EF Core context for the local RistoManager store.
/// Business entities are added with the phases that define their requirements.
/// </summary>
public sealed class RistoManagerDbContext(DbContextOptions<RistoManagerDbContext> options) : DbContext(options)
{
    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeVersion> RecipeVersions => Set<RecipeVersion>();
    public DbSet<RecipeLine> RecipeLines => Set<RecipeLine>();
    public DbSet<MenuDish> MenuDishes => Set<MenuDish>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Expense> Expenses => Set<Expense>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RistoManagerDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
