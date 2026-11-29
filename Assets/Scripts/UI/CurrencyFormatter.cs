using System.Globalization;

/// <summary>
/// Universal money formatting: $0.00, $12.34, $950.00, $1.25k, $4.50M, $10.20B, $12.50T.
/// Below $1,000 shows two decimal places (.xx); $1,000+ uses compact k/M/B/T suffixes.
/// </summary>
public static class CurrencyFormatter
{
    public static string Format(decimal value)
    {
        bool negative = value < 0m;
        decimal abs = negative ? -value : value;
        string body;

        if (abs >= 1_000_000_000_000m) body = (abs / 1_000_000_000_000m).ToString("0.00", CultureInfo.InvariantCulture) + "T";
        else if (abs >= 1_000_000_000m) body = (abs / 1_000_000_000m).ToString("0.00", CultureInfo.InvariantCulture) + "B";
        else if (abs >= 1_000_000m) body = (abs / 1_000_000m).ToString("0.00", CultureInfo.InvariantCulture) + "M";
        else if (abs >= 1_000m) body = (abs / 1_000m).ToString("0.00", CultureInfo.InvariantCulture) + "k";
        else body = abs.ToString("0.00", CultureInfo.InvariantCulture);

        return (negative ? "-$" : "$") + body;
    }

    public static string Format(float value) => Format((decimal)value);

    public static string Format(double value) => Format((decimal)value);
}
