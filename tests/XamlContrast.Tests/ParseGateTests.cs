namespace XamlContrast.Tests;

/// <summary>
/// 剖析成功率那道門（2.5，exit 3）。2026-12-24 稽核實跑：21 個檔 20 個讀不進來、剩下那一個黑底白字，
/// 工具照樣印「coverage 100%」「exit 0: all pairs meet AA」—— 讀不進來的檔既不在配對也不在 unresolved 裡，
/// 覆蓋率那道門結構上看不到它。門檻、比法照 XamlKeys（讀得進來的比例 &lt; --min-coverage → 3，0 關掉）。
/// </summary>
public class ParseGateTests
{
    private const string Good = """
        <Grid Background="#000000">
          <TextBlock Foreground="#FFFFFF" Text="21:1"/>
        </Grid>
        """;

    // 每一頁本來是一組 fail（#EEEEEE 疊白底），但結尾的註解沒有收 —— 讀不進來
    private const string Broken = """
        <Grid Background="#FFFFFF">
          <TextBlock Foreground="#EEEEEE" Text="would fail"/>
        </Grid>
        <!-- unterminated
        """;

    private static Fixture MostlyBroken(int broken)
    {
        var fx = new Fixture().File("Good.xaml", Good);
        for (var i = 1; i <= broken; i++) fx.File($"Views/Page{i}.xaml", Broken);
        return fx;
    }

    [Fact] // 稽核找到的那個形狀：幾乎全讀不進來 → 不能 exit 0
    public void AlmostNothingParsedIsNotAPass()
    {
        using var fx = MostlyBroken(9);
        var json = Path.Combine(fx.Root, "r.json");
        var r = Cli.Run(fx.Root, "--json", json);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: 9 of 10 XAML file(s) could not be parsed (only 10.0% parsed, minimum 50%)", r.Out);
        Assert.DoesNotContain("all pairs meet AA", r.Out);
        Assert.Equal(3, Cli.ReadJson(json).GetProperty("exitCode").GetInt32());
    }

    [Fact] // 下限是「低於」才擋：恰好一半讀得進來照樣過；少數讀不進來的照舊只是點名
    public void AMinorityOfParseErrorsIsStillListedAndNotGated()
    {
        using var fx = MostlyBroken(1);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 0, r.ToString());
        Assert.Contains("!! parse failed: Views/Page1.xaml", r.Out);
        Assert.Contains("exit 0: all pairs meet AA", r.Out);
    }

    [Fact] // 同一個下限：--min-coverage 給高，門就跟著收緊
    public void TheFloorIsMinCoverage()
    {
        using var fx = MostlyBroken(1);
        var r = Cli.Run(fx.Root, "--min-coverage", "60");
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: 1 of 2 XAML file(s) could not be parsed (only 50.0% parsed, minimum 60%)", r.Out);
    }

    [Fact] // 逃生口跟覆蓋率那道門是同一個（XamlKeys 也是）
    public void MinCoverageZeroOptsOut()
    {
        using var fx = MostlyBroken(9);
        var r = Cli.Run(fx.Root, "--min-coverage", "0");
        Assert.True(r.Exit == 0, r.ToString());
    }

    [Fact] // 擋在 baseline 模式之前：把「工具沒看到」凍成「沒有債」，之後每一組都會被當成新的
    public void ABaselineIsNotWrittenFromAnUnreadableProject()
    {
        using var fx = MostlyBroken(9);
        var baseline = Path.Combine(fx.Root, "b.json");
        var r = Cli.Run(fx.Root, "--write-baseline", baseline);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.False(File.Exists(baseline));
    }

    [Fact] // 分母只算這一跑真的要走樹的檔：--exclude 排掉的、別的方言的，不算讀失敗也不算讀成功
    public void ExcludedAndOtherDialectFilesDoNotCount()
    {
        using var fx = MostlyBroken(0)
            .File("Legacy/Old1.xaml", Broken)
            .File("Legacy/Old2.xaml", Broken)
            .File("Maui/Page.xaml", """<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"><Label Text="x"/></ContentPage>""");
        var r = Cli.Run(fx.Root, "--exclude", "Legacy/");
        Assert.True(r.Exit == 0, r.ToString());
    }

    [Fact] // 中文輸出也翻這一行（ChineseTests 掃原始碼只保證表上有這一句；這裡保證真的印出來）
    public void TheChineseReasonIsTranslated()
    {
        using var fx = MostlyBroken(9);
        var r = Cli.Run(fx.Root, "--lang", "zh-Hant");
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3：9／10 個 XAML 檔讀不進來（只有 10.0% 讀得進來，下限 50%）", r.Out);
    }

    [Fact] // HTML 的結論句是自己推的（Report.Html.VerdictText）：不能把這道門說成覆蓋率太低
    public void TheHtmlVerdictNamesTheParseGate()
    {
        using var fx = MostlyBroken(9);
        var html = Path.Combine(fx.Root, "r.html");
        var r = Cli.Run(fx.Root, "--html", html);
        Assert.True(r.Exit == 3, r.ToString());
        var text = File.ReadAllText(html);
        Assert.Contains("only 10.0% of the XAML files could be parsed (9 of 10 could not), below the 50% floor.", text);
        Assert.DoesNotContain("of colour pairs could be resolved", text);
    }
}
