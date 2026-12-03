using System.Globalization;

namespace CostCast.Domain.Formatting;

/// <summary>tr-TR display formats used across the app: "36.879.866 ₺", "%7", "≈ 857.671 USD".</summary>
public static class Tr
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("tr-TR");

    public static string Tl(decimal amount) => Math.Round(amount, MidpointRounding.AwayFromZero).ToString("#,0", Culture) + " ₺";

    public static string Percent(decimal value) => "%" + value.ToString("0.##", Culture);

    /// <summary>USD equivalent for display; the rate is entered by the user (air-gapped network).</summary>
    public static string Usd(decimal amountTl, decimal tlPerUsd) =>
        tlPerUsd <= 0 ? throw new ArgumentOutOfRangeException(nameof(tlPerUsd)) :
        "≈ " + Math.Round(amountTl / tlPerUsd, MidpointRounding.AwayFromZero).ToString("#,0", Culture) + " USD";
}
