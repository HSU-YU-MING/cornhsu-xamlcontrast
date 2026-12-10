using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 一次執行稽核**哪一個方言**（<see cref="DialectScope"/>），以及四個索引有沒有跟著走那道閘門。
///
/// <para>為什麼要有這一組：1.12 加了「不是 WPF／WinUI 的方言點名、不稽核」那道閘門，而那道閘門
/// 在 <c>Auditor</c> 的逐檔迴圈裡 —— 色盤、具名 <c>Style</c>、轉換器與主題庫四個索引在那之前
/// 就建好了，而且只收 <c>*.xaml</c>。後果是一個真正的 Avalonia 專案（副檔名 <c>.axaml</c>）的
/// 資源字典**一個都進不了色盤**。拿 SukiUI 實測（219 個檔，2026-12-10）：它自己定義的 263 筆
/// 色票鍵全部是 <c>unknown-palette-key</c>，配對 6 組、覆蓋率 1.7%。閘門與色盤一起走之後是
/// 201 組、59.1%、32 筆 fail。</para>
///
/// <para>⚠ <b>語料對這條路什麼都沒證明。</b>17 個語料專案與 3 個快照全是 WPF，而
/// <c>verify-corpus.ps1</c> 的 sparse checkout 只抓 <c>*.xaml</c> —— 它們的作用是守
/// 「WPF 專案逐位元組不變」那一半（1.8 讓一條死碼上線的教訓：語料零變化不等於那條路跑得到）。
/// Avalonia 那一半由這一組釘住。</para>
/// </summary>
public class DialectScopeTests
{
    private const string Av = "https://github.com/avaloniaui";
    private const string Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string X = "http://schemas.microsoft.com/winfx/2006/xaml";


    [Fact] // ⚠ 這是整件事的那一條。Avalonia 專案自己定義的色票鍵要解得出來 ——
           // 解不出來的時候報告會說「0 組配對」或「unknown-palette-key ×N」，而那句話跟
           // 「你把掃描根目錄打錯了」長得一模一樣，使用者沒辦法分辨（憲法第 2 條）
    public void AnAvaloniaProjectsOwnDictionariesReachThePalette()
    {
        using var fx = new Fixture().WithAvaloniaPalette()
            .File("Views/MainWindow.axaml", $$"""
                <Window xmlns="{{Av}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
                  <TextBlock Foreground="{DynamicResource Fg}" Text="hello"/>
                </Window>
                """);
        var r = fx.Run();

        // 稽核的是 Avalonia，而且報告說得出來
        Assert.Equal(DialectScope.Avalonia, r.AuditedDialect);
        Assert.Empty(r.NonWpfFiles);
        // 色票鍵兩側都解得出來 —— 這正是 1.12 做不到的事
        Assert.Equal(1, r.Pairs);
        Assert.Empty(r.UnresolvedBy);
        var f = Assert.Single(r.Findings);
        Assert.Equal("Views/MainWindow.axaml", f.File);
        // #EEEEEE 疊 #2A2A2A、#212121 疊 #E8E8E8：兩側都過
        Assert.Equal(Category.Ok, f.Category);
    }

    [Fact] // ⚠ 凍結面那一半：WPF 專案的結果必須逐位元組不變。這條比對的是「同一個 WPF 專案，
           // 旁邊多一棵 Avalonia 子樹」—— 多數決於是把稽核對象留在 WPF，而 WPF 那邊的
           // 配對、findings、色盤描述一個字都不准動（20 個真實專案的零變動驗證守同一條）
    public void AWpfProjectIsUnchangedWhenAvaloniaFilesAppear()
    {
        static Fixture Wpfish(Fixture fx) => fx.WithPalette()
            .File("Views/Main.xaml", $$"""
                <Window xmlns="{{Wpf}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
                  <TextBlock Foreground="{DynamicResource Fg}" Text="hello"/>
                  <TextBlock Foreground="#3A3A3A" Text="low"/>
                </Window>
                """);

        using var plain = Wpfish(new Fixture());
        using var mixed = Wpfish(new Fixture()).WithAvaloniaPalette();
        var a = plain.Run();
        var b = mixed.Run();

        Assert.Equal(DialectScope.WpfGroup, b.AuditedDialect);
        Assert.Equal(a.Pairs, b.Pairs);
        Assert.Equal(a.Unresolved, b.Unresolved);
        Assert.Equal(a.Detection.Description, b.Detection.Description);
        Assert.Equal(
            a.Findings.Select(f => $"{f.File}:{f.Line} {f.Category} {f.RatioDark} {f.RatioLight}"),
            b.Findings.Select(f => $"{f.File}:{f.Line} {f.Category} {f.RatioDark} {f.RatioLight}"));
        // 那兩個 Avalonia 字典沒有消失，是被點名的
        Assert.Equal(2, b.NonWpfFiles.Count);
        Assert.All(b.NonWpfFiles, n => Assert.EndsWith(": Avalonia", n));
    }

    [Fact] // 混合專案靠檔案數多寡決定；這一條守的是「多的那邊」真的贏
    public void TheDialectWithMoreFilesIsTheOneAudited()
    {
        using var fx = new Fixture().WithAvaloniaPalette()
            .File("Views/A.axaml", $"<Window xmlns=\"{Av}\"><TextBlock Text=\"a\"/></Window>")
            .File("Legacy/Old.xaml", $"<Window xmlns=\"{Wpf}\"><TextBlock Text=\"b\"/></Window>");
        var r = fx.Run();

        Assert.Equal(DialectScope.Avalonia, r.AuditedDialect);
        Assert.Equal("Legacy/Old.xaml: WPF or WinUI/UWP", Assert.Single(r.NonWpfFiles));
    }

    [Fact] // ⚠ 平手歸 WPF —— 1.12 以前唯一的行為。倒過來的話，一個 WPF 專案搬進同樣多的
           // .axaml 就會讓整批 WPF 檔從稽核裡消失，而報告上只有一行「not audited」
    public void ATieGoesToWpf()
    {
        using var fx = new Fixture()
            .File("A.axaml", $"<Window xmlns=\"{Av}\"><TextBlock Text=\"a\"/></Window>")
            .File("B.xaml", $"<Window xmlns=\"{Wpf}\"><TextBlock Text=\"b\"/></Window>");
        var r = fx.Run();

        Assert.Equal(DialectScope.WpfGroup, r.AuditedDialect);
        Assert.Equal("A.axaml: Avalonia", Assert.Single(r.NonWpfFiles));
    }

    [Fact] // 使用者宣告的就是事實（同 rootBackground 的角色）：混合專案不必受多數決擺布
    public void ConfigCanDeclareTheDialect()
    {
        using var fx = new Fixture()
            .File("A.axaml", $"<Window xmlns=\"{Av}\"><TextBlock Text=\"a\"/></Window>")
            .File("B.xaml", $"<Window xmlns=\"{Wpf}\"><TextBlock Text=\"b\"/></Window>")
            .File("C.xaml", $"<Window xmlns=\"{Wpf}\"><TextBlock Text=\"c\"/></Window>");

        // 多數決會選 WPF（2 對 1）
        Assert.Equal(DialectScope.WpfGroup, fx.Run().AuditedDialect);

        // 宣告之後選 Avalonia，而兩個 WPF 檔被點名
        var r = fx.Run(new ToolConfig { Dialect = "avalonia" });
        Assert.Equal(DialectScope.Avalonia, r.AuditedDialect);
        Assert.Equal(2, r.NonWpfFiles.Count);
    }

    [Theory] // ⚠ 封閉集，認不得的值一律 exit 2、不默默退回 wpf：退回去的話打錯字的宣告
             // （"avalonai"）會讓整個 Avalonia 專案被當成別的方言點名、0 組配對，
             // 而使用者以為自己已經宣告過了（同 --lang 認不得的代號不退回英文那條）
    [InlineData("avalonai")]
    [InlineData("wpf ")]
    [InlineData("")]
    public void AnUnknownDialectValueIsAConfigError(string value)
    {
        using var fx = new Fixture().File(ToolConfig.FileName, $"{{ \"dialect\": \"{value}\" }}");

        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains("dialect must be one of", ex.Message);
    }

    [Theory] // 大小寫不挑：XAML 圈子寫的是 "Avalonia"
    [InlineData("avalonia")]
    [InlineData("Avalonia")]
    [InlineData("AVALONIA")]
    public void TheDialectValueIsCaseInsensitive(string value)
    {
        using var fx = new Fixture()
            .File(ToolConfig.FileName, $"{{ \"dialect\": \"{value}\" }}")
            .File("A.xaml", $"<Window xmlns=\"{Wpf}\"><TextBlock Text=\"a\"/></Window>");

        var r = fx.Run(ToolConfig.Load(fx.Root));
        Assert.Equal(DialectScope.Avalonia, r.AuditedDialect);
    }

    [Fact] // ⚠ 讀不出根元素的檔算 WPF 這一組，不算「別的方言」：那條路上 Auditor 會喊
           // parse failed 並記進 ParseErrors —— 把壞檔排到「別的方言」去會讓那個錯誤**消失**，
           // 而檔案從報告裡消失正是這個工具最不該做的事
    public void AnUnreadableFileStillReportsItsParseError()
    {
        using var fx = new Fixture().WithPalette()
            .File("Broken.xaml", "<Window><TextBlock Text=\"unclosed\"></Window>");
        var r = fx.Run();

        Assert.Equal(DialectScope.WpfGroup, r.AuditedDialect);
        Assert.Contains("Broken.xaml", Assert.Single(r.ParseErrors));
        Assert.Empty(r.NonWpfFiles);
    }

    [Fact] // ⚠ 一份壞掉的 .axaml 在 Avalonia 專案裡也要喊 parse failed（副檔名就夠判它是
           // 稽核對象，不必讀得懂根元素）—— 不然壞檔會靜默落到「不是這個方言」那一袋
    public void AnUnreadableAvaloniaFileStillReportsItsParseError()
    {
        using var fx = new Fixture().WithAvaloniaPalette()
            .File("Broken.axaml", "<Window><TextBlock Text=\"unclosed\"></Window>");
        var r = fx.Run();

        Assert.Equal(DialectScope.Avalonia, r.AuditedDialect);
        Assert.Contains("Broken.axaml", Assert.Single(r.ParseErrors));
    }

    [Fact] // ⚠ 整份專案都是別的方言時配對數 0，由 exit 3 那道門接住 —— 但方言的判定讓它
           // 不再是「0 組配對」那種講不出原因的 0：稽核的是 Avalonia，只是這個專案沒設顏色
    public void AnAvaloniaProjectThatSetsNoColoursHasNoPairsAndSaysWhatItAudited()
    {
        using var fx = new Fixture()
            .File("A.axaml", $"<Window xmlns=\"{Av}\"><TextBlock Text=\"a\"/></Window>")
            .File("B.axaml", $"<Window xmlns=\"{Av}\"><TextBlock Text=\"b\"/></Window>");
        var r = fx.Run();

        Assert.Equal(DialectScope.Avalonia, r.AuditedDialect);
        Assert.Equal(0, r.Pairs);
        Assert.Empty(r.NonWpfFiles);
        Assert.Empty(r.ParseErrors);
    }

    [Fact] // ⚠ WpfOnly 是給「只有一個檔」那種呼叫點用的逃生口，不是正式路徑的預設值。
           // 這條釘住它真的什麼都不排除 —— 哪天有人給它加了過濾，正式路徑會跟著錯
    public void WpfOnlyExcludesNothing()
    {
        Assert.Equal(DialectScope.WpfGroup, DialectScope.WpfOnly.AuditedName);
        Assert.Empty(DialectScope.WpfOnly.Others);
        Assert.True(DialectScope.WpfOnly.Includes("anything.axaml"));
    }
}
