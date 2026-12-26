using System.Text;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 2026-12-26 攻擊面分析的修正（F201、F202、F203、F303、F103 的副檔名限制）。
///
/// 連結那三條守的是**查的順序**：真正的危害（連到網路分享、遞出認證）在測試裡觀察不到，所以每一條都挑一個
/// 「順序錯了，答案就不一樣」的形狀 —— 舊的寫法在這裡會給出另一句訊息或另一個答案，不只是一樣拒絕。
/// </summary>
public class AttackSurfaceTests
{
    private const string MauiNs = """xmlns="http://schemas.microsoft.com/dotnet/2021/maui" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" """;

    // ── F201：掃描根目錄先查連結，再看它在不在 ──

    [Fact] // 連結指到的地方沒有那個子資料夾：舊版先問 Directory.Exists（已經穿過連結），回的是「root not found」
    public void ARootUnderALinkIsRefusedBeforeItsExistenceIsChecked()
    {
        using var outside = new Fixture();
        using var checkout = new Fixture();
        var link = Path.Combine(checkout.Root, "Colors");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.RunIn(checkout.Root, "Colors/missing");
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains("symbolic link or junction", r.Err, StringComparison.Ordinal);
            Assert.DoesNotContain("root not found", r.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    // ── F202：輸出路徑由外往內查，檔案本身最後 ──

    [SymlinkFact] // 資料夾連結裡面那個檔自己也是連結：舊版先問檔案（穿過資料夾連結才問得到），點名的是檔案
    public void AnOutputPathNamesTheOutermostLink()
    {
        using var outside = new Fixture().File("target.txt", "keep");
        File.CreateSymbolicLink(Path.Combine(outside.Root, "report.json"), Path.Combine(outside.Root, "target.txt"));
        using var project = CliProjects.Passing();
        using var checkout = new Fixture();
        var link = Path.Combine(checkout.Root, "out");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.RunIn(checkout.Root, project.Root, "--json", "out/report.json");
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains($"{Path.DirectorySeparatorChar}out is a symbolic link", r.Err, StringComparison.Ordinal);
            Assert.DoesNotContain("report.json is a symbolic link", r.Err, StringComparison.Ordinal);
            Assert.Equal("keep", File.ReadAllText(Path.Combine(outside.Root, "target.txt")));
        }
        finally { Directory.Delete(link); }
    }

    // ── F203：對應主題檔的探測不穿過連結 ──

    [Fact] // Light/ 是連結：走樹看不到它，探測也不該因為它而說「對應檔存在」
    public void ACounterpartBehindALinkDoesNotCount()
    {
        using var outside = new Fixture().File("Colors.xaml", "<ResourceDictionary/>");
        using var fx = new Fixture().File("Dark/Colors.xaml", "<ResourceDictionary/>");
        var link = Path.Combine(fx.Root, "Light");
        LinkEnumerationTests.Link(link, outside.Root);
        try { Assert.False(PaletteDetector.CounterpartExists(fx.Root, "Dark/Colors.xaml", ThemeSide.Dark)); }
        finally { Directory.Delete(link); }
    }

    [Fact] // 對照：真的資料夾照舊算數（不然上面那條可能只是這個函式整個壞掉）
    public void ARealCounterpartStillCounts()
    {
        using var fx = new Fixture()
            .File("Dark/Colors.xaml", "<ResourceDictionary/>")
            .File("Light/Colors.xaml", "<ResourceDictionary/>");
        Assert.True(PaletteDetector.CounterpartExists(fx.Root, "Dark/Colors.xaml", ThemeSide.Dark));
    }

    // ── F303：MAUI 的 BasedOn 鏈有深度上限 ──

    private static string MauiChain(int n, bool baseSetsBackground)
    {
        var sb = new StringBuilder($"<Application {MauiNs} x:Class=\"A.App\"><Application.Resources>");
        sb.Append(baseSetsBackground
            ? """<Style x:Key="S0" TargetType="Label"><Setter Property="Background" Value="Red"/></Style>"""
            : """<Style x:Key="S0" TargetType="Label"/>""");
        for (var i = 1; i <= n; i++)
            sb.Append($"""<Style x:Key="S{i}" TargetType="Label" BasedOn="{"{"}StaticResource S{i - 1}{"}"}"/>""");
        sb.Append("</Application.Resources></Application>");
        return sb.ToString();
    }

    [Fact] // 每個樣式各自往上走到底的話是 N²；有上限之後是線性
    public void AMauiBasedOnChainIsNotQuadratic()
    {
        var fixtures = new List<Fixture>();
        try
        {
            var g = Growth.Of(n =>
            {
                var fx = new Fixture().File("App.xaml", MauiChain(n, baseSetsBackground: false));
                fixtures.Add(fx);
                var files = new[] { Path.Combine(fx.Root, "App.xaml") };
                return () => Maui.Context.Build(files);
            }, small: 1_000);
            Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
        }
        finally { foreach (var f in fixtures) f.Dispose(); }
    }

    [Fact] // 上限以內照常走到底；超過的部分當成專案外的基底（同 WPF 的 MergeChain）
    public void AMauiBasedOnChainWithinTheCapIsFollowedAndBeyondItIsNot()
    {
        var max = StyleIndex.MaxBasedOnDepth;
        using var fx = new Fixture().File("App.xaml", MauiChain(2 * max, baseSetsBackground: true));
        var file = Path.Combine(fx.Root, "App.xaml");
        var ctx = Maui.Context.Build([file]);
        Assert.True(ctx.KeyedSetsBackground(file, $"S{max - 1}"));
        Assert.False(ctx.KeyedSetsBackground(file, $"S{2 * max}"));
    }

    // ── F204、F301、F302：3.0 才擋，2.x 只警告（退出碼與行為都不變）──

    private const string Until3 = "XamlContrast 3.0 will refuse this (exit 2)";

    // 點名的是那一個連結。⚠ macOS 的暫存資料夾 /var 本身是指到 /private/var 的系統連結，而子行程的目前目錄是解析過的路徑，
    // 所以 CLI 印的是 /private/var/…（CI 的 macos-latest 實際踩到）—— 兩種寫法都算點名到同一個連結
    private static void AssertWarned(string err, string what, string link)
    {
        var prefix = $"warning: {what} goes through a symbolic link or junction: ";
        var named = new[] { link, "/private" + link }.Any(l => err.Contains(prefix + l + " ", StringComparison.Ordinal));
        Assert.True(named, $"expected a warning naming {link}:\n{err}");
    }

    [Fact] // F301：目前目錄是 checkout/tools、根目錄是 ../src/App，src 是連結 —— 今天只查 App 那一段
    public void ARootThatLeavesTheWorkingDirectoryThroughALinkIsWarnedAbout()
    {
        using var outside = new Fixture().File("App/Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="21:1"/>
            </Grid>
            """);
        using var checkout = new Fixture().File("tools/readme.txt", "");
        var link = Path.Combine(checkout.Root, "src");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.RunIn(Path.Combine(checkout.Root, "tools"), "../src/App");
            Assert.True(r.Exit == 0, r.ToString());   // 行為不變：照樣掃
            AssertWarned(r.Err, "root", link);
            Assert.Contains(Until3, r.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // F302：目前目錄是 checkout/tools、--json 是 ../reports/x.json，reports 是連結 —— 今天只查檔案本身
    public void AnOutputThatLeavesTheWorkingDirectoryThroughALinkIsWarnedAbout()
    {
        using var outside = new Fixture();
        using var project = CliProjects.Passing();
        using var checkout = new Fixture().File("tools/readme.txt", "");
        var link = Path.Combine(checkout.Root, "reports");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.RunIn(Path.Combine(checkout.Root, "tools"), project.Root, "--json", "../reports/x.json");
            Assert.True(r.Exit == 0, r.ToString());
            AssertWarned(r.Err, "json output", link);
            Assert.Contains(Until3, r.Err, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(outside.Root, "x.json")), "行為不變：照樣寫出去");
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // F204：--baseline 指的檔在一個是連結的資料夾裡（提交進 repo 的 baseline，PR 換成連結）
    public void ABaselineThroughALinkIsWarnedAbout()
    {
        using var outside = new Fixture();
        using var project = CliProjects.Passing();
        var written = Cli.Run(project.Root, "--write-baseline", Path.Combine(outside.Root, "b.json"));
        Assert.True(written.Exit == 0, written.ToString());
        using var checkout = new Fixture();
        var link = Path.Combine(checkout.Root, "base");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.RunIn(checkout.Root, project.Root, "--baseline", "base/b.json");
            Assert.True(r.Exit == 0, r.ToString());   // 行為不變：照樣讀
            AssertWarned(r.Err, "--baseline", link);
            Assert.Contains(Until3, r.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // 對照：同樣的形狀、路上沒有連結 —— 一個字都不多印（誤報會教人忽略這個警告）
    public void TheSameShapesWithoutALinkPrintNoWarning()
    {
        using var checkout = new Fixture()
            .File("tools/readme.txt", "")
            .File("src/App/Main.xaml", """
                <Grid Background="#000000">
                  <TextBlock Foreground="#FFFFFF" Text="21:1"/>
                </Grid>
                """);
        Directory.CreateDirectory(Path.Combine(checkout.Root, "reports"));
        var tools = Path.Combine(checkout.Root, "tools");
        var first = Cli.RunIn(tools, "../src/App", "--json", "../reports/x.json", "--write-baseline", "../reports/b.json");
        Assert.True(first.Exit == 0, first.ToString());
        var again = Cli.RunIn(tools, "../src/App", "--baseline", "../reports/b.json");
        Assert.True(again.Exit == 0, again.ToString());
        Assert.DoesNotContain("warning:", first.Err + again.Err, StringComparison.Ordinal);

        var up = Cli.RunIn(tools, "..");   // 根目錄是目前目錄的上層：它到目前目錄之間不在它的路上
        Assert.DoesNotContain("warning:", up.Err, StringComparison.Ordinal);
    }

    [Fact] // 整個 checkout 放在一個連結底下（跑的人自己的機器設定）、根目錄寫 ..：那個連結在共同上層之上，不歸被掃的分支管。
           // ⚠ 沒有這一條的話，「路徑是目前目錄的上層就不查」那個條件拿掉也不會紅 —— 迴圈會一路往上查到那個連結
    public void ALinkAboveTheCommonAncestorIsTheMachinesNotTheBranchs()
    {
        using var machine = new Fixture().File("real/checkout/tools/readme.txt", "").File("real/checkout/Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="21:1"/>
            </Grid>
            """);
        var link = Path.Combine(machine.Root, "work");
        LinkEnumerationTests.Link(link, Path.Combine(machine.Root, "real"));
        try
        {
            var r = Cli.RunIn(Path.Combine(link, "checkout", "tools"), "..");
            Assert.True(r.Exit == 0, r.ToString());
            Assert.DoesNotContain("warning:", r.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    // ── F103：設定檔指名的色盤檔要有對的副檔名 ──

    [Theory]
    [InlineData("csharpFile", "Theme.cs")]
    [InlineData("csharpFile", "THEME.CS")]
    [InlineData("darkFile", "Dark.xaml")]
    [InlineData("lightFile", "Light.AXAML")]
    public void APaletteFileWithItsOwnExtensionIsAccepted(string field, string name)
        => PaletteDetector.RequirePaletteExtension(Path.GetFullPath(name), field);

    [Theory]
    [InlineData("csharpFile", "config")]
    [InlineData("csharpFile", "Theme.xaml")]
    [InlineData("csharpFile", "id_rsa.pub")]
    [InlineData("darkFile", "Dark.cs")]
    [InlineData("darkFile", ".env")]
    [InlineData("lightFile", "Light.xaml.bak")]
    public void APaletteFileWithAnyOtherExtensionIsAConfigError(string field, string name)
    {
        var e = Assert.Throws<ConfigException>(() => PaletteDetector.RequirePaletteExtension(Path.GetFullPath(name), field));
        Assert.Contains($"palette.{field} must name a", e.Message, StringComparison.Ordinal);
    }

    [Fact] // 接線：CLI 真的走到這一道，而且在檢查檔案在不在之前（不存在的檔照樣是副檔名的錯，不是「not found」）
    public void TheCliRefusesAPaletteFileByItsExtensionBeforeLookingForIt()
    {
        using var fx = CliProjects.Passing()
            .File("secret.txt", """("Bg", "#111111", "#FAFAFA")""")
            .File(ToolConfig.FileName, """{ "palette": { "mode": "csharp", "csharpFile": "secret.txt" } }""");
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("palette.csharpFile must name a .cs file, not .txt", r.Err, StringComparison.Ordinal);

        using var missing = CliProjects.Passing()
            .File(ToolConfig.FileName, """{ "palette": { "mode": "pair", "darkFile": "../nowhere/config", "lightFile": "B.xaml" } }""");
        var m = Cli.Run(missing.Root);
        Assert.True(m.Exit == 2, m.ToString());
        Assert.Contains("palette.darkFile must name a .xaml or .axaml file", m.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("not found", m.Err, StringComparison.Ordinal);
    }
}
