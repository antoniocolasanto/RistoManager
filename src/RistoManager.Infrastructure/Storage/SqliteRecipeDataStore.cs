using Microsoft.EntityFrameworkCore;
using RistoManager.Application.Management;
using RistoManager.Core.Domain;
using Microsoft.Data.Sqlite;

namespace RistoManager.Infrastructure.Storage;

/// <summary>SQLite persistence for recipes. Every call owns a short-lived context on a worker.</summary>
public sealed class SqliteRecipeDataStore(IDbContextFactory<RistoManagerDbContext> contextFactory)
    : IRecipeDataStore
{
    public Task<IReadOnlyList<Recipe>> GetRecipesAsync(
        string? search,
        bool includeArchived,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyList<Recipe>>(context =>
        {
            IQueryable<Recipe> query = context.Recipes.AsNoTracking().Include(recipe => recipe.Versions);
            if (!includeArchived)
            {
                query = query.Where(recipe => !recipe.IsArchived);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = CreateSearchPattern(search);
                query = query.Where(recipe => EF.Functions.Like(recipe.Name, pattern, "\\"));
            }

            return query.OrderBy(recipe => recipe.Name).ToArray();
        }, cancellationToken);

    public Task<Recipe?> GetRecipeAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync(context => context.Recipes.AsNoTracking().AsSplitQuery()
            .Include(recipe => recipe.Versions)
            .ThenInclude(version => version.Lines)
            .SingleOrDefault(recipe => recipe.Id == id), cancellationToken);

    public Task<IReadOnlyDictionary<Guid, decimal>> GetLatestPurchasePricesAsOfAsync(
        IReadOnlyCollection<Guid> ingredientIds,
        DateOnly costDate,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<IReadOnlyDictionary<Guid, decimal>>(context =>
        {
            if (ingredientIds.Count == 0)
            {
                return new Dictionary<Guid, decimal>();
            }

            context.Database.OpenConnection();
            using var snapshot = ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: true);
            context.Database.UseTransaction(snapshot);
            var latest = LatestPurchaseRows.Read(context, ingredientIds.Distinct().ToArray(), costDate, cancellationToken);
            snapshot.Commit();
            return latest.ToDictionary(row => row.Item.IngredientId, row => row.Item.PricePerFamilyBaseUnit);
        }, cancellationToken);

    public Task SaveRecipeAsync(
        Recipe recipe,
        bool isNew,
        RecipeVersion? newVersion,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(context =>
        {
            using var transaction = context.Database.BeginTransaction();
            if (isNew)
            {
                context.Recipes.Add(recipe);
            }
            else
            {
                var existing = context.Recipes.SingleOrDefault(candidate => candidate.Id == recipe.Id)
                    ?? throw new InvalidOperationException("La ricetta selezionata non esiste più.");
                existing.UpdateDetails(recipe.Name, recipe.Description);
                if (existing.IsArchived != recipe.IsArchived)
                {
                    if (recipe.IsArchived)
                    {
                        existing.Archive();
                    }
                    else
                    {
                        existing.Restore();
                    }
                }

                if (newVersion is not null)
                {
                    context.RecipeVersions.Add(newVersion);
                }
            }

            context.SaveChanges();
            transaction.Commit();
            return true;
        }, cancellationToken);

    private static string CreateSearchPattern(string search)
    {
        var escaped = search.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }

    private Task<TResult> ExecuteAsync<TResult>(
        Func<RistoManagerDbContext, TResult> operation,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var context = contextFactory.CreateDbContext();
            return operation(context);
        }, cancellationToken);
    }
}
