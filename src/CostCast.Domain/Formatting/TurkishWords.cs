namespace CostCast.Domain.Formatting;

/// <summary>Writes an amount in Turkish words for the offer letter: 36.879.866 → "otuz altı milyon sekiz yüz yetmiş dokuz bin sekiz yüz altmış altı".</summary>
public static class TurkishWords
{
    private static readonly string[] Ones = ["", "bir", "iki", "üç", "dört", "beş", "altı", "yedi", "sekiz", "dokuz"];
    private static readonly string[] Tens = ["", "on", "yirmi", "otuz", "kırk", "elli", "altmış", "yetmiş", "seksen", "doksan"];
    private static readonly string[] Groups = ["", "bin", "milyon", "milyar", "trilyon"];

    public static string Write(long n)
    {
        if (n == 0) return "sıfır";
        if (n < 0) return "eksi " + Write(-n);
        var parts = new List<string>();
        for (var g = 0; n > 0; g++, n /= 1000)
        {
            var chunk = (int)(n % 1000);
            if (chunk == 0) continue;
            // "bin", not "bir bin".
            var words = g == 1 && chunk == 1 ? "" : Hundreds(chunk);
            parts.Insert(0, (words + " " + Groups[g]).Trim());
        }
        return string.Join(" ", parts);
    }

    /// <summary>"otuz altı milyon … altmış altı Türk lirası" (whole lira).</summary>
    public static string Lira(decimal amount) => Write((long)Math.Round(amount, MidpointRounding.AwayFromZero)) + " Türk lirası";

    /// <summary>"sekiz yüz elli yedi bin altı yüz yetmiş bir ABD doları" (whole dollars; offers are in USD).</summary>
    public static string Dollars(decimal amount) => Write((long)Math.Round(amount, MidpointRounding.AwayFromZero)) + " ABD doları";

    private static string Hundreds(int n)
    {
        var h = n / 100;
        var t = n / 10 % 10;
        var o = n % 10;
        var s = new List<string>();
        if (h > 0) s.Add(h == 1 ? "yüz" : Ones[h] + " yüz"); // "yüz", not "bir yüz"
        if (t > 0) s.Add(Tens[t]);
        if (o > 0) s.Add(Ones[o]);
        return string.Join(" ", s);
    }
}
