namespace CostCast.Domain.Formatting;

/// <summary>Turkish case suffix after a number, decided by how the number is read: 2027'de, 2030'da, Rev.3'te.</summary>
public static class TurkishSuffix
{
    private static readonly string[] OnesLoc = ["", "de", "de", "te", "te", "te", "da", "de", "de", "da"];
    private static readonly string[] TensLoc = ["", "da", "de", "da", "ta", "de", "ta", "te", "de", "da"];

    public static string Locative(long n)
    {
        if (n == 0) return "da";
        var last = n % 10;
        if (last != 0) return OnesLoc[last];
        var tens = n / 10 % 10;
        if (tens != 0) return TensLoc[tens];
        // yüz, bin → de; milyon → da (rare in practice)
        return n % 1_000_000 == 0 ? "da" : "de";
    }
}
