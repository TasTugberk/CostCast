using System.Globalization;

namespace CostCast.Domain.Formatting;

/// <summary>
/// tr-TR display formats used across the app. Amounts are in USD ("857.671 $"); TL is shown as an equivalent at the
/// Rev's rate ("≈ 36.879.866 ₺"). "%7" for percents.
/// </summary>
public static class Tr
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>An amount in USD, whole dollars: "857.671 $".</summary>
    public static string Usd(decimal amount) => Math.Round(amount, MidpointRounding.AwayFromZero).ToString("#,0", Culture) + " $";

    /// <summary>An amount in TL, whole lira: "36.879.866 ₺" (title-cost tables entered in TL before the switch to USD).</summary>
    public static string Tl(decimal amount) => Math.Round(amount, MidpointRounding.AwayFromZero).ToString("#,0", Culture) + " ₺";

    public static string Percent(decimal value) => "%" + value.ToString("0.##", Culture);

    /// <summary>TL equivalent of a USD amount for display; the rate is entered by the user (air-gapped network).</summary>
    public static string TlOf(decimal amountUsd, decimal tlPerUsd) =>
        tlPerUsd <= 0 ? throw new ArgumentOutOfRangeException(nameof(tlPerUsd)) :
        "≈ " + Math.Round(amountUsd * tlPerUsd, MidpointRounding.AwayFromZero).ToString("#,0", Culture) + " ₺";
}
