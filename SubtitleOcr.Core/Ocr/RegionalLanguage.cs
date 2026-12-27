using System.Text.RegularExpressions;

namespace SubtitleOcr.Core.Ocr;

public static class RegionalLanguage
{
    // Do not infer the region from a generic Portuguese tag or a bare "PT".
    public static string Resolve(string? language, string? title)
    {
        var tag = LanguageCodes.Normalize(language?.Replace('_','-'));
        if (tag is "pob" or "ptbr") tag = "pt-br";
        if (tag is not ("por" or "pt-pt" or "pt-br" or "por-pt" or "por-br" or "und"))
        {
            var root = Base(tag);
            var code = LanguageCodes.ToTwoLetter(root) ?? root;
            if (!Regex.IsMatch(root, "^[a-z]{2,3}$")) return "und";
            var parts = tag.Split('-');
            if (parts.Length == 2 && Regex.IsMatch(parts[1], @"^([a-z]{2}|[0-9]{3})$"))
                return code + "-" + parts[1];
            var explicitTag = Regex.Match(title ?? "", $@"(?i)\b(?:{code}|{root})[-_]([a-z]{{2}}|[0-9]{{3}})\b");
            return explicitTag.Success ? code + "-" + explicitTag.Groups[1].Value.ToLowerInvariant() : root;
        }
        bool Match(string pattern) => Regex.IsMatch(title ?? "", pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var pt = tag is "pt-pt" or "por-pt" || Match(@"\b(Portugal|pt[-_ ]pt|European Portuguese|Português Europeu)\b");
        var br = tag is "pt-br" or "por-br" || Match(@"\b(Brasil|Brazil|Brazilian|Brasileir[oa]|pt[-_ ]br|ptbr|pob|br)\b");
        if (pt && br) return "und";
        if (!pt && !br) return tag == "und" ? "und" : "por";
        return pt ? "pt-pt" : "pt-br";
    }


    public static string Base(string tag) => LanguageCodes.Normalize(tag.Split('-')[0]);

    public static string FileCode(string region, string language)
    {
        var parts = region.Split('-');
        return parts.Length == 2 ? parts[0] + "-" + parts[1].ToUpperInvariant() : language;
    }

    public static string Migrate(string[] languages, bool generic, bool brazil)
    {
        if (languages.Length == 0) return "*";
        return string.Join(", ", languages.Select(x => Resolve(x, null) switch
        {
            "pt-pt" => "pt-PT" + (generic ? " > por" : "") + (brazil ? " > pt-BR" : ""),
            "por" => "pt-*",
            _ => x
        }));
    }

    // Commas separate independent requests. Within each chain, existing text
    // satisfies a priority just like an image would, without triggering OCR.
    public static HashSet<string> Select(string rules, IReadOnlySet<string> covered, IEnumerable<string> images)
    {
        var available = images.ToHashSet(StringComparer.Ordinal);
        var selected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var chain in rules.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var token in chain.Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                bool family = token.EndsWith("-*", StringComparison.Ordinal);
                var key = Resolve(family ? token[..^2] : token, null);
                bool Matches(string r) => token == "*" || (family ? Base(r) == key : r == key);
                var matches = available.Where(Matches).ToArray();
                foreach (var r in matches)
                    if (r == "und" || !covered.Contains(r)) selected.Add(r);
                if (matches.Length > 0 || covered.Any(Matches)) break;
            }
        }
        return selected;
    }
}
