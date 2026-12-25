using System.Text;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 資安掃描 F27、F28（2.6）：一個帶 T 個觸發器的樣式被 E 個元素用到時，逐狀態評分的結果數。
/// F27 是上限（超過就整組記一筆 <c>too-many-states</c>），F28 是同一次評分裡同一個（原因, 值）只記一次。
/// </summary>
public class StateFanOutTests
{
    /// <summary>一個 Button 樣式：字色來自 Binding（讀不懂），底是元素自己寫的（不讓給定義處），
    /// 帶 <paramref name="triggers"/> 個只改 FontSize 的觸發器 —— 每一個都是一個獨立的狀態。</summary>
    private static string Window(int triggers, int elements, string fg = "{Binding Fg}")
    {
        var t = new StringBuilder();
        for (var i = 0; i < triggers; i++)
            t.Append($"""<Trigger Property="Tag" Value="t{i}"><Setter Property="FontSize" Value="{10 + i % 7}"/></Trigger>""");
        var e = new StringBuilder();
        for (var i = 0; i < elements; i++)
            e.Append("""<Button Style="{StaticResource S}" Background="#FFFFFF" Content="x"/>""");
        return $"""
            <Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Window.Resources>
                <Style x:Key="S" TargetType="Button">
                  <Setter Property="Foreground" Value="{fg}"/>
                  <Style.Triggers>{t}</Style.Triggers>
                </Style>
              </Window.Resources>
              <StackPanel Background="#FFFFFF">{e}</StackPanel>
            </Window>
            """;
    }

    [Fact] // F28：之前是 1 + 5 筆一模一樣的 bound-or-gradient（基礎狀態加五個觸發狀態各一筆）
    public void AnUnreadableColourIsRecordedOncePerElementNotOncePerState()
    {
        using var fx = new Fixture();
        fx.File("Views/Main.xaml", Window(triggers: 5, elements: 1));
        var r = fx.Run();

        var sites = r.UnresolvedSites.Where(s => s.Reason == UnresolvedReason.BoundOrGradient).ToList();
        Assert.Single(sites);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.BoundOrGradient));
    }

    [Fact] // F28 的界線：只在同一次評分裡去重，兩個元素照樣各記一筆
    public void TwoElementsAreStillTwoSites()
    {
        using var fx = new Fixture();
        fx.File("Views/Main.xaml", Window(triggers: 5, elements: 2));
        var r = fx.Run();

        Assert.Equal(2, r.UnresolvedSites.Count(s => s.Reason == UnresolvedReason.BoundOrGradient));
    }

    [Fact] // F27：超過上限的樣式整組不評，每個元素記一筆，而且不是評前面那些狀態
    public void AStyleOverTheStateLimitIsRecordedOnceAndNotGraded()
    {
        using var fx = new Fixture();
        // 字色讀得懂（#EEEEEE 疊白底是 fail），所以「評了前面幾個」會留下 finding
        fx.File("Views/Main.xaml", Window(triggers: Auditor.MaxGradedStatesPerElement + 1, elements: 3, fg: "#EEEEEE"));
        var r = fx.Run();

        var sites = r.UnresolvedSites.Where(s => s.Reason == UnresolvedReason.TooManyStates).ToList();
        Assert.Equal(3, sites.Count);
        Assert.All(sites, s => Assert.Contains("Style[S]", s.Value));
        Assert.DoesNotContain(r.Findings, f => f.Element.Contains("Style[S]", StringComparison.Ordinal));
    }

    [Fact] // 上限的另一邊：真實專案的量（語料最大 33）照常逐狀態評
    public void AStyleUnderTheLimitIsGradedStateByState()
    {
        using var fx = new Fixture();
        fx.File("Views/Main.xaml", Window(triggers: 40, elements: 1, fg: "#EEEEEE"));
        var r = fx.Run();

        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.TooManyStates));
        Assert.Contains(r.Findings, f => f.Element.Contains("Style[S]", StringComparison.Ordinal) && f.Category == Category.Fail);
    }

    [Fact]
    public void TheNewReasonIsInTheCatalogueAndHasAName()
    {
        Assert.Equal("too-many-states", Report.ReasonLabel(UnresolvedReason.TooManyStates));
        Assert.False(Rules.IsRemediable(UnresolvedReason.TooManyStates));
    }
}
