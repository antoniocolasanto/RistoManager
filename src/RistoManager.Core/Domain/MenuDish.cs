using RistoManager.Core.Financial;

namespace RistoManager.Core.Domain;

public sealed class MenuDish
{
    private MenuDish() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Guid RecipeId { get; private set; }
    public decimal Price { get; private set; }
    public bool IsArchived { get; private set; }
    public int Revision { get; private set; }

    public static MenuDish Create(string name, Guid recipeId, decimal price)
    {
        var dish = new MenuDish { Id = Guid.NewGuid() };
        dish.Edit(name, recipeId, price);
        return dish;
    }

    public static decimal NormalizePrice(decimal price)
    {
        var rounded = FinancialPrecision.RoundCurrency(price);
        return rounded > 0 ? rounded : throw new ArgumentOutOfRangeException(nameof(price),
            "Il prezzo del piatto deve essere almeno un centesimo dopo l'arrotondamento.");
    }

    public void Edit(string name, Guid recipeId, decimal price)
    {
        if (IsArchived) throw new InvalidOperationException("Ripristinare il piatto prima di modificarlo.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 160)
            throw new ArgumentException("Inserire un nome da 1 a 160 caratteri.", nameof(name));
        if (recipeId == Guid.Empty) throw new ArgumentException("Selezionare una ricetta.", nameof(recipeId));

        Price = NormalizePrice(price);
        Name = name.Trim();
        RecipeId = recipeId;
        Revision++;
    }

    public void SetArchived(bool archived)
    {
        IsArchived = archived;
        Revision++;
    }
}
