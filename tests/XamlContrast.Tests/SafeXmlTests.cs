using System.Xml;
using System.Xml.Linq;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 讀 XML 一律禁止 DTD（2.5，2026-12-24 稽核）。舊版的 <c>XDocument.Load(path)</c> 預設 <c>DtdProcessing.Parse</c>：
/// 外部實體讀不到（resolver 是 null），但**內部實體照樣展開** —— 被掃的檔可以拿一個實體把底色換掉，
/// 或用幾百 bytes 的巢狀實體把 CI 的記憶體吃掉。SECURITY.md 說「DTD processing is prohibited」，對一半的讀法不成立。
/// </summary>
public class SafeXmlTests
{
    private const string Ok = """
        <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="#000000">
          <TextBlock Foreground="#FFFFFF" Text="ok"/>
        </Grid>
        """;

    [Fact]
    public void AnInternalEntityIsAParseErrorNotExpanded()
    {
        // 實體把白底換進來：舊版展開它，評出 #EEEEEE on #FFFFFF 的 fail（exit 1）；現在這個檔整個讀不進來、點名
        using var fx = new Fixture()
            .File("Internal.xaml", """
                <?xml version="1.0"?>
                <!DOCTYPE Grid [<!ENTITY bg "#FFFFFF">]>
                <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="&bg;">
                  <TextBlock Foreground="#EEEEEE" Text="x"/>
                </Grid>
                """)
            .File("A.xaml", Ok)
            .File("B.xaml", Ok);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 0, r.ToString());   // 2 of 3 讀得進來，沒碰到剖析下限
        Assert.Contains("!! parse failed: Internal.xaml: For security reasons DTD is prohibited", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("below", r.Out, StringComparison.Ordinal);
    }

    [Fact] // 色盤字典也走同一支：帶 DOCTYPE 的字典不是色盤（舊版的根元素探測用 XmlReader.Create(path)，預設已經禁止，這條釘著別退回去）
    public void EveryLoaderRefusesADoctype()
    {
        using var fx = new Fixture().File("Dict.xaml", """
            <!DOCTYPE ResourceDictionary [<!ENTITY c "#FFFFFF">]>
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"/>
            """);
        var path = Path.Combine(fx.Root, "Dict.xaml");
        Assert.Throws<XmlException>(() => SafeXml.Load(path));
        Assert.Throws<XmlException>(() => { using var r = SafeXml.Reader(path); r.MoveToContent(); });
    }

    [Theory] // 換了入口，讀出來的文件要跟 XDocument.Load(path, options) 逐字相同（空白節點、行號）—— 不然每一份檔的走樹都跟著變
    [InlineData(LoadOptions.None)]
    [InlineData(LoadOptions.SetLineInfo)]
    [InlineData(LoadOptions.PreserveWhitespace)]
    public void TheSafeLoaderReadsAPlainFileExactlyLikeTheOldOne(LoadOptions options)
    {
        using var fx = new Fixture().File("Plain.xaml", """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <TextBlock Text="a  b"/>   <!-- c -->
              <TextBlock xml:space="preserve">  x  </TextBlock>
            </Grid>
            """);
        var path = Path.Combine(fx.Root, "Plain.xaml");
        var safe = SafeXml.Load(path, options);
        var old = XDocument.Load(path, options);
        Assert.Equal(old.ToString(SaveOptions.DisableFormatting), safe.ToString(SaveOptions.DisableFormatting));
        if (options.HasFlag(LoadOptions.SetLineInfo))
            Assert.Equal(
                old.Descendants().Select(e => ((IXmlLineInfo)e).LineNumber),
                safe.Descendants().Select(e => ((IXmlLineInfo)e).LineNumber));
    }

    /// <summary>
    /// 舊版把路徑交給 XDocument.Load，它當 URI 解：叫 <c>A%41.xaml</c> 的檔實際讀到的是 <c>AA.xaml</c>。
    /// 旁邊剛好有 AA.xaml 的話，那一份被讀兩次、A%41.xaml 裡的 fail 沒有人看到（修 DTD 時順手挖出來的；同 XamlA11y SafeXml）。
    /// </summary>
    [Fact]
    public void APercentInAFileNameIsNotDecodedIntoAnotherFile()
    {
        using var fx = new Fixture()
            .File("A%41.xaml", """
                <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="#FFFFFF">
                  <TextBlock Foreground="#EEEEEE" Text="fail"/>
                </Grid>
                """)
            .File("AA.xaml", Ok);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 1, r.ToString());
        Assert.Contains("A%41.xaml", r.Out, StringComparison.Ordinal);
    }
}
