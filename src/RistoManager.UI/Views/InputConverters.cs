using System.Globalization;
using System.Windows;
using System.Windows.Data;
using RistoManager.Core.Units;

namespace RistoManager.UI.Views;

public sealed class NumericInputConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        System.Convert.ToString(value, culture) ?? string.Empty;

    public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var text = value as string;
        if (string.IsNullOrWhiteSpace(text) && Nullable.GetUnderlyingType(targetType) != null)
            return null;

        if (targetType == typeof(int))
            return int.TryParse(text, NumberStyles.Integer, culture, out var count)
                ? count : DependencyProperty.UnsetValue;

        // A decimal point must never silently become an Italian thousands separator.
        return decimal.TryParse(text, NumberStyles.Integer | NumberStyles.AllowDecimalPoint, culture, out var amount)
            ? amount : DependencyProperty.UnsetValue;
    }
}

public sealed class UnitConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        MeasurementUnit.Milligram => "mg",
        MeasurementUnit.Gram => "g",
        MeasurementUnit.Kilogram => "kg",
        MeasurementUnit.Milliliter => "ml",
        MeasurementUnit.Liter => "l",
        MeasurementUnit.Unit => "unità",
        MeasurementUnit.Piece => "pz",
        _ => "—"
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
