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
