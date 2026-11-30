using System;
using System.Globalization;

/// <summary>
/// Universal money formatting up to Cookie-Clicker scales ($0.00 -> k -> M -> B -> T -> Qa -> ... -> Googol):
/// Below $1,000 shows two decimal places (.xx); $1,000+ uses compact suffixes up to $1e99 (Dtg) and Googol ($1e100).
/// </summary>
public static class CurrencyFormatter
{
    private static readonly string[] LargeSuffixes = new string[]
    {
        "", "k", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No",
        "Dc", "Ud", "Dd", "Td", "Qad", "Qid", "Sxd", "Spd", "Ocd", "Nod",
        "Vg", "Uvg", "Dvg", "Tvg", "Qavg", "Qivg", "Sxvg", "Spvg", "Ocvg", "Novg",
        "Tg", "Utg", "Dtg"
    };

    public static string Format(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return "$INF";

        bool negative = value < 0.0;
        double abs = negative ? -value : value;
        string body;

        if (abs >= 1e106)
        {
            body = abs.ToString("0.00e+0", CultureInfo.InvariantCulture);
        }
        else if (abs >= 1e100)
        {
            double scaled = abs / 1e100;
            body = scaled.ToString("0.00", CultureInfo.InvariantCulture) + " Googol";
        }
        else if (abs >= 1000.0)
        {
            int tier = (int)Math.Floor(Math.Log10(abs) / 3.0);
            if (tier < 1) tier = 1;
            if (tier >= LargeSuffixes.Length) tier = LargeSuffixes.Length - 1;
            double scaled = abs / Math.Pow(1000.0, tier);
            if (scaled >= 999.995 && tier + 1 < LargeSuffixes.Length)
            {
                tier++;
                scaled /= 1000.0;
            }
            body = scaled.ToString("0.00", CultureInfo.InvariantCulture) + LargeSuffixes[tier];
        }
        else
        {
            body = abs.ToString("0.00", CultureInfo.InvariantCulture);
        }

        return (negative ? "-$" : "$") + body;
    }

    public static string Format(decimal value) => Format((double)value);

    public static string Format(float value) => Format((double)value);

    public static string FormatMultiplier(double mult)
    {
        if (double.IsNaN(mult) || double.IsInfinity(mult)) return "INFx";
        if (mult >= 1e106) return mult.ToString("0.##e+0", CultureInfo.InvariantCulture) + "x";
        if (mult >= 1e100) return (mult / 1e100).ToString("0.##", CultureInfo.InvariantCulture) + " Googol x";
        if (mult >= 1000.0)
        {
            int tier = (int)Math.Floor(Math.Log10(mult) / 3.0);
            if (tier >= LargeSuffixes.Length) tier = LargeSuffixes.Length - 1;
            double scaled = mult / Math.Pow(1000.0, tier);
            if (scaled >= 999.995 && tier + 1 < LargeSuffixes.Length)
            {
                tier++;
                scaled /= 1000.0;
            }
            return scaled.ToString("0.##", CultureInfo.InvariantCulture) + LargeSuffixes[tier] + "x";
        }
        if (mult >= 10.0) return mult.ToString("0.#", CultureInfo.InvariantCulture) + "x";
        return mult.ToString("0.##", CultureInfo.InvariantCulture) + "x";
    }
}
