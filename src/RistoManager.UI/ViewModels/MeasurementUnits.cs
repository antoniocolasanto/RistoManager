using RistoManager.Core.Units;

namespace RistoManager.UI.ViewModels;

public sealed record MeasurementUnitOption(MeasurementUnit Unit, string Label);

public static class MeasurementUnits
{
    public static IReadOnlyList<MeasurementUnitOption> All { get; } =
    [
        new(MeasurementUnit.Milligram, "Milligrammi (mg)"),
        new(MeasurementUnit.Gram, "Grammi (g)"),
        new(MeasurementUnit.Kilogram, "Chilogrammi (kg)"),
        new(MeasurementUnit.Milliliter, "Millilitri (ml)"),
        new(MeasurementUnit.Liter, "Litri (l)"),
        new(MeasurementUnit.Unit, "Unità"),
        new(MeasurementUnit.Piece, "Pezzi")
    ];
}
