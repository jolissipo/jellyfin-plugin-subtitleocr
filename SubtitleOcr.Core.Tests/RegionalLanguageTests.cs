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
        Assert.Equal(selected, RegionalLanguage.Include(key,wanted,br));
        Assert.False(RegionalLanguage.Include(key,wanted,wanted));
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
        var use = RegionalLanguage.UseFallback(enabled,new HashSet<string>{"pt-pt"},covered,regions);
        Assert.Equal(expected, use && regions.Contains("por"));
    }

    [Fact]
    public void Dune()
    {
        var streams = "eng fre dut bul cze hun pol rum chi chi dan fin ger gre ita jpn kor nor por spa spa swe"
            .Split(' ').Select((x,i) => (Index:i+3, Region: RegionalLanguage.Resolve(x,null))).ToList();
        var wanted = new HashSet<string>{"pt-pt"};
        var covered = new HashSet<string>();
        var fallback = RegionalLanguage.UseFallback(true,wanted,covered,streams.Select(s=>s.Region));
        Assert.Equal(21,Assert.Single(streams.Where(s => (fallback && s.Region=="por") ||
            RegionalLanguage.Include(s.Region,wanted,covered))).Index);
        Assert.Equal("und",RegionalLanguage.Resolve("pt-PT","Portuguese (Brazil)"));
    }
}
