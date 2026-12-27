using System.Text.RegularExpressions;

namespace SubtitleOcr.Core.Ocr;

public static class RegionalLanguage
{
    // Do not infer the region from a generic Portuguese tag or a bare "PT".
    public static string Resolve(string? language, string? title)
    {
        var tag = LanguageCodes.Normalize(language?.Replace('_','-'));
        if (tag is not ("por" or "pt-pt" or "pt-br" or "por-pt" or "por-br" or "und")) return tag;
        bool Match(string pattern) => Regex.IsMatch(title ?? "", pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var pt = tag is "pt-pt" or "por-pt" || Match(@"\b(Portugal|pt[-_ ]pt|European Portuguese|Português Europeu)\b");
        var br = tag is "pt-br" or "por-br" || Match(@"\b(Brasil|Brazil|Brazilian|Brasileiro|pt[-_ ]br|ptbr)\b");
        if (pt == br) return tag == "und" ? "und" : "por";
        return pt ? "pt-pt" : "pt-br";
    }

    public static bool Include(string region, IReadOnlySet<string> allowed, IReadOnlySet<string> covered)
    {
        var portuguese = region is "pt-pt" or "pt-br";
        return (allowed.Count == 0 || allowed.Contains(region) || (portuguese && allowed.Contains("por")))
            && (region == "und" || !covered.Contains(region));
    }
}
