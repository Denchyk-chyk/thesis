using System.Globalization;

namespace BDFleVi.Application.Preprocessing;

internal static class DatasetValue
{
    public static double GetNumber(object? value)
    {
        TryGetNumber(value, out var number);
        return number;
    }

    public static bool TryGetNumber(object? value, out double number)
    {
        switch (value)
        {
            case double doubleValue:
                number = doubleValue;
                return true;
            case float floatValue:
                number = floatValue;
                return true;
            case decimal decimalValue:
                number = (double)decimalValue;
                return true;
            case int intValue:
                number = intValue;
                return true;
            case long longValue:
                number = longValue;
                return true;
            case string text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed):
                number = parsed;
                return true;
            default:
                number = 0;
                return false;
        }
    }
}
