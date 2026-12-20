namespace RistoManager.Core.Units;

public enum MeasurementUnit
{
    Milligram = 1,
    Gram = 2,
    Kilogram = 3,
    Milliliter = 4,
    Liter = 5,
    Unit = 6,
    Piece = 7
}

public enum MeasurementFamily
{
    Mass = 1,
    Volume = 2,
    Count = 3
}

public static class MeasurementUnitConverter
{
    public static MeasurementFamily GetFamily(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Milligram or MeasurementUnit.Gram or MeasurementUnit.Kilogram => MeasurementFamily.Mass,
        MeasurementUnit.Milliliter or MeasurementUnit.Liter => MeasurementFamily.Volume,
        MeasurementUnit.Unit or MeasurementUnit.Piece => MeasurementFamily.Count,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unità di misura non supportata.")
    };

    public static decimal Convert(decimal quantity, MeasurementUnit from, MeasurementUnit to)
    {
        var family = GetFamily(from);
        if (family != GetFamily(to))
        {
            throw new InvalidOperationException(
                $"Non è possibile convertire {from} in {to}: servirebbe una densità o una conversione specifica.");
        }

        return ToFamilyBase(quantity, from) / UnitsPerFamilyBase(to);
    }

    public static decimal ToFamilyBase(decimal quantity, MeasurementUnit unit) =>
        quantity * UnitsPerFamilyBase(unit);

    public static decimal UnitsPerFamilyBase(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Milligram => 0.001m,
        MeasurementUnit.Gram => 1m,
        MeasurementUnit.Kilogram => 1_000m,
        MeasurementUnit.Milliliter => 1m,
        MeasurementUnit.Liter => 1_000m,
        MeasurementUnit.Unit or MeasurementUnit.Piece => 1m,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unità di misura non supportata.")
    };

    public static string GetSymbol(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Milligram => "mg",
        MeasurementUnit.Gram => "g",
        MeasurementUnit.Kilogram => "kg",
        MeasurementUnit.Milliliter => "ml",
        MeasurementUnit.Liter => "l",
        MeasurementUnit.Unit => "unità",
        MeasurementUnit.Piece => "pezzi",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unità di misura non supportata.")
    };
}
