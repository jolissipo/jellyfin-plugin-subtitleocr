using SubtitleOcr.Core.Ocr;
using Xunit;

public class RegionalLanguageTests
{
    [Theory]
    [InlineData("por","Portuguese (Portugal)",true)]
    [InlineData("por","Portuguese (Brazil)",false)]
    [InlineData("por","Portuguese",false)]
    [InlineData("pt-PT",null,true)]
    [InlineData("pt-PT","Portuguese (Brazil)",false)]
    [InlineData("pt_BR",null,false)]
    [InlineData("eng",null,false)]
    [InlineData("und",null,false)]
    public void Strict(string language, string? title, bool selected)
    {
        var wanted = new HashSet<string>{"pt-pt"};
        var br = new HashSet<string>{RegionalLanguage.Resolve("por","Portuguese (Brazil)")};
        var key = RegionalLanguage.Resolve(language,title);
        Assert.Equal(selected, RegionalLanguage.Select("pt-PT",br,[key]).Contains(key));
        Assert.DoesNotContain(key,RegionalLanguage.Select("pt-PT",wanted,[key]));
    }
}

public class PortugueseFallbackTests
{
    [Theory]
    [InlineData(true,"por","",true)]
    [InlineData(true,"pt-br,por","pt-br",true)]
    [InlineData(true,"pt-pt,por","",false)]
    [InlineData(true,"por","pt-pt",false)]
    [InlineData(true,"por","por",false)]
    [InlineData(false,"por","",false)]
    [InlineData(true,"pt-br","",false)]
    [InlineData(true,"und","",false)]
    public void Fallback(bool enabled, string images, string text, bool expected)
    {
        var regions = images.Split(',');
        var covered = text.Split(',').ToHashSet();
        var use = RegionalLanguage.Select(RegionalLanguage.Migrate(["pt-PT"],enabled,false),covered,regions).SingleOrDefault();
        Assert.Equal(expected, use == "por");
    }

    [Fact]
    public void Dune()
    {
        var streams = "eng fre dut bul cze hun pol rum chi chi dan fin ger gre ita jpn kor nor por spa spa swe"
            .Split(' ').Select((x,i) => (Index:i+3, Region: RegionalLanguage.Resolve(x,null))).ToList();
        var covered = new HashSet<string>();
        var chosen = RegionalLanguage.Select("pt-PT > por > pt-BR", covered, streams.Select(s=>s.Region));
        Assert.Equal(21,Assert.Single(streams,s => chosen.Contains(s.Region)).Index);
        Assert.Equal("und",RegionalLanguage.Resolve("pt-PT","Portuguese (Brazil)"));
    }

    [Theory]
    [InlineData("pt-pt,por,pt-br", "", "pt-pt")]
    [InlineData("pt-br,por", "", "por")]
    [InlineData("pt-br", "", "pt-br")]
    [InlineData("pt-br", "pt-br", null)]
    [InlineData("pt-br", "por", null)]
    [InlineData("pt-br", "pt-pt", null)]
    [InlineData("pt-br,por", "pt-br", "por")]
    [InlineData("eng,und", "", null)]
    public void Priority(string images, string text, string? expected)
    {
        Assert.Equal(expected, RegionalLanguage.Select("pt-PT > por > pt-BR", text.Split(',').ToHashSet(), images.Split(',')).SingleOrDefault());
    }

    [Theory]
    [InlineData("por","Portuguese (Brazil)","pt-BR")]
    [InlineData("por","Portuguese (Portugal)","pt-PT")]
    [InlineData("por",null,"por")]
    [InlineData("pt_br",null,"pt-BR")]
    [InlineData("pob",null,"pt-BR")]
    [InlineData("fre","French (fr-CA)","fr-CA")]
    [InlineData("spa","Spanish (es-419)","es-419")]
    [InlineData("eng-US",null,"en-US")]
    [InlineData("pt-PT",null,"pt-PT")]
    public void OutputName(string tag, string? title, string expected) =>
        Assert.Equal(expected,RegionalLanguage.FileCode(RegionalLanguage.Resolve(tag,title), LanguageCodes.Normalize(tag)));

    [Theory]
    [InlineData("es-ES > spa > es-419, fr-CA > fre", "spa,fr-ca,es-419", "", "fr-ca,spa")]
    [InlineData("en-GB > eng > en-US", "en-us,eng", "en-gb", "")]
    [InlineData("pt-*", "por,pt-br,pt-pt", "pt-br", "por,pt-pt")]
    [InlineData("fr-CA > eng, eng", "eng,spa", "", "eng")]
    [InlineData("es-419 > es-ES", "es-419,es-es", "", "es-419")]
    public void Chains(string rules, string available, string text, string expected) =>
        Assert.Equal(expected, string.Join(",",RegionalLanguage.Select(rules,text.Split(',').ToHashSet(),available.Split(',')).Order(StringComparer.Ordinal)));
}
