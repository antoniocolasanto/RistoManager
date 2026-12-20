namespace RistoManager.Core.Domain;

public sealed class Recipe
{
    private readonly List<RecipeVersion> _versions = [];

    private Recipe()
    {
        Name = string.Empty;
    }

    private Recipe(Guid id, string name, string? description)
    {
        Id = id;
        Name = string.Empty;
        UpdateDetails(name, description);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }
    public string? Description { get; private set; }
    public bool IsArchived { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public IReadOnlyCollection<RecipeVersion> Versions => _versions.AsReadOnly();

    public static Recipe Create(string name, string? description)
    {
        var now = DateTimeOffset.UtcNow;
        return new Recipe(Guid.NewGuid(), name, description)
        {
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void UpdateDetails(string name, string? description)
    {
        var normalizedName = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedName) || normalizedName.Length > 160)
        {
            throw new ArgumentException("Il nome della ricetta è obbligatorio e non può superare 160 caratteri.", nameof(name));
        }

        if (description?.Length > 2_000)
        {
            throw new ArgumentException("La descrizione della ricetta supera 2000 caratteri.", nameof(description));
        }

        Name = normalizedName;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public RecipeVersion AddVersion(
        DateOnly effectiveFrom,
        int servings,
        decimal? sellingPricePerServing,
        IEnumerable<RecipeLineDraft> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var latestVersion = _versions.OrderByDescending(version => version.VersionNumber).FirstOrDefault();
        if (latestVersion is not null && effectiveFrom < latestVersion.EffectiveFrom)
        {
            throw new InvalidOperationException("Una nuova versione non può avere una data di efficacia precedente all'ultima versione.");
        }

        var versionNumber = (latestVersion?.VersionNumber ?? 0) + 1;
        var version = RecipeVersion.Create(Id, versionNumber, effectiveFrom, servings, sellingPricePerServing, lines);
        _versions.Add(version);
        UpdatedAtUtc = DateTimeOffset.UtcNow;
        return version;
    }

    public RecipeVersion VersionAt(DateOnly date) => Versions
        .Where(version => version.EffectiveFrom <= date)
        .OrderByDescending(version => version.EffectiveFrom)
        .ThenByDescending(version => version.VersionNumber)
        .FirstOrDefault()
        ?? throw new InvalidOperationException("Alla data selezionata non esiste ancora una versione della ricetta.");

    public void Archive()
    {
        IsArchived = true;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Restore()
    {
        IsArchived = false;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }
}
