using RistoManager.Core.Financial;

namespace RistoManager.Core.Domain;

public sealed class RecipeVersion
{
    private readonly List<RecipeLine> _lines = [];

    private RecipeVersion()
    {
    }

    private RecipeVersion(
        Guid recipeId,
        int versionNumber,
        DateOnly effectiveFrom,
        int servings,
        decimal? sellingPricePerServing,
        IEnumerable<RecipeLineDraft> lines)
    {
        if (servings <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(servings), "Il numero di porzioni deve essere positivo.");
        }

        if (sellingPricePerServing is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sellingPricePerServing), "Il prezzo di vendita deve essere maggiore di zero.");
        }

        var drafts = lines.ToArray();
        if (drafts.Length == 0)
        {
            throw new ArgumentException("Una ricetta deve contenere almeno un ingrediente.", nameof(lines));
        }

        Id = Guid.NewGuid();
        RecipeId = recipeId;
        VersionNumber = versionNumber;
        EffectiveFrom = effectiveFrom;
        Servings = servings;
        SellingPricePerServing = sellingPricePerServing is null
            ? null
            : FinancialPrecision.RoundCurrency(sellingPricePerServing.Value);
        CreatedAtUtc = DateTimeOffset.UtcNow;

        for (var index = 0; index < drafts.Length; index++)
        {
            _lines.Add(RecipeLine.Create(Id, index + 1, drafts[index]));
        }
    }

    public Guid Id { get; private set; }
    public Guid RecipeId { get; private set; }
    public int VersionNumber { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public int Servings { get; private set; }
    public decimal? SellingPricePerServing { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public IReadOnlyCollection<RecipeLine> Lines => _lines.AsReadOnly();

    internal static RecipeVersion Create(
        Guid recipeId,
        int versionNumber,
        DateOnly effectiveFrom,
        int servings,
        decimal? sellingPricePerServing,
        IEnumerable<RecipeLineDraft> lines) =>
        new(recipeId, versionNumber, effectiveFrom, servings, sellingPricePerServing, lines);
}
