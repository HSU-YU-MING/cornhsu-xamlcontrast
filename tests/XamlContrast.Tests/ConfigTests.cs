using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>xamlcontrast.config.json —— config 是逃生口不是必經之路，
/// 但寫了就要生效，寫錯就要有好訊息（靜默忽略是謊報健康的親戚）。</summary>
public class ConfigTests
{
    private const string SmallDict = """
        <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <SolidColorBrush x:Key="Bg" Color="#111111"/>
          <SolidColorBrush x:Key="Fg" Color="#EEEEEE"/>
          <SolidColorBrush x:Key="Accent" Color="#42A5F5"/>
        </ResourceDictionary>
        """;

    [Fact]
    public void NoConfigFileMeansPureDefaults()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", "<Grid/>");
        var cfg = ToolConfig.Load(fx.Root);
        Assert.Null(cfg.SourcePath);
        Assert.Equal("auto", cfg.Palette.Mode);
        Assert.True(cfg.Thresholds.IsDefault);
        Assert.Equal(50, cfg.MinCoverage); // 覆蓋率下限的預設值（README、--help 都寫 50%）
        Assert.Equal("warn", cfg.FailOn); // 1.0 的預設 gate：沒達到 AA 就算失敗
    }

    [Fact] // 強制配對模式：檔名不含 dark/light 提示、自動偵測抓不到 → config 指定就吃得到
    public void ForcedPairModeUsesSpecifiedFiles()
    {
        using var fx = new Fixture();
        fx.File("Colors/A.xaml", SmallDict);   // 沒有 dark/light 命名提示
        fx.File("Colors/B.xaml", SmallDict.Replace("#111111", "#FAFAFA").Replace("#EEEEEE", "#1B1B1B"));
        fx.File(ToolConfig.FileName, """
            { "palette": { "mode": "pair", "darkFile": "Colors/A.xaml", "lightFile": "Colors/B.xaml" } }
            """);
        var cfg = ToolConfig.Load(fx.Root);
        var det = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg);
        Assert.Equal(PaletteMode.Pair, det.Mode);
        Assert.Equal(("#111111", "#FAFAFA"), det.Palette.Entries["Bg"]);
        Assert.Contains("config-forced", det.Description);
    }

    [Theory] // config 強制 pair／single 指定的色盤檔，只有 root 是正規化後的絕對路徑時才會被排除：RequireFile 回傳
             // GetFullPath，稽核端卻拿 EnumerateFiles(root) 的原樣路徑去比 —— 同一個專案的結果跟著 root 的寫法變
             // （Action 一律傳相對路徑，所以一定中）。這裡用「root/sub/..」讓 EnumerateFiles 的結果帶著 ..
    [InlineData("""{ "palette": { "mode": "pair", "darkFile": "Colors/A.xaml", "lightFile": "Colors/B.xaml" } }""", 2)]
    [InlineData("""{ "palette": { "mode": "single", "darkFile": "Colors/A.xaml" } }""", 1)]
    public void ForcedPaletteFilesAreExcludedWhateverTheRootSpelling(string config, int excluded)
    {
        using var fx = new Fixture();
        fx.File("Colors/A.xaml", SmallDict);
        fx.File("Colors/B.xaml", SmallDict.Replace("#111111", "#FAFAFA").Replace("#EEEEEE", "#1B1B1B"));
        fx.File("sub/keep.txt", "");
        fx.File("Main.xaml", """<Grid Background="{DynamicResource Bg}"><TextBlock Foreground="{DynamicResource Fg}"/></Grid>""");
        fx.File(ToolConfig.FileName, config);

        var spelled = Path.Combine(fx.Root, "sub", "..");
        var cfg = ToolConfig.Load(spelled);
        var r = Auditor.Run(spelled, DialectScope.Survey(spelled), PaletteDetector.Detect(spelled, DialectScope.Survey(spelled), cfg), cfg);
        Assert.Equal(excluded, r.Detection.ExcludedFiles.Count);
        Assert.Equal(3 - excluded, r.FileCount); // 只剩畫面檔（single 模式的 B.xaml 不是色盤，照常稽核）
    }

    [Fact] // 覆蓋率 = 解析成功 / 看到的總數 —— 「這份結果代不代表專案」的關鍵數字
    public void CoverageReflectsResolvedShareOfPairsSeen()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="解析得出"/>
              <Grid Background="{Binding X}">
                <TextBlock Foreground="#FFFFFF" Text="解析不出 1"/>
              </Grid>
              <Grid Background="{Binding Y}">
                <TextBlock Foreground="#FFFFFF" Text="解析不出 2"/>
              </Grid>
            </Grid>
            """);
        var r = fx.Run();
        Assert.Equal(1, r.Pairs);
        Assert.Equal(2, r.Unresolved);
        Assert.Equal(1.0 / 3, r.Coverage, 3);
        Assert.Contains("coverage 33.3%", Report.ToConsole(r));
        Assert.Contains("\"coverage\": 33.3", Report.ToJson(r));
    }

    [Fact] // rootBackground:主題函式庫使用者的逃生口 —— 視窗底色鍵在 repo、
           // 連到視窗的隱含樣式在 NuGet 套件裡(NETworkManager 726 筆 no-ancestor 的形狀)
    public void ConfigRootBackgroundProvidesTheFloor()
    {
        using var fx = new Fixture();
        fx.File("Themes/Light.Accent1.xaml", """
            <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="Lib.Window.Background" Color="#FFFFFFFF"/>
              <SolidColorBrush x:Key="Lib.Gray3" Color="#FF9D9D9D"/>
              <SolidColorBrush x:Key="Lib.Accent" Color="#FF2196F3"/>
            </ResourceDictionary>
            """);
        fx.File("Views/SomeView.xaml", """
            <UserControl>
              <TextBlock Foreground="{DynamicResource Lib.Gray3}" Text="次要文字"/>
            </UserControl>
            """);
        fx.File("xamlcontrast.config.json", """{ "rootBackground": "Lib.Window.Background" }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        var f = Assert.Single(r.Findings);
        Assert.Equal("{Lib.Window.Background}", f.Bg);   // 地板來自 config 宣告
        Assert.Equal(Category.Fail, f.Category);         // 灰疊白 2.7:1,真實問題浮出
        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.NoAncestorBackground));
    }

    [Theory] // 型別錯誤：點名欄位與期望的型別。舊版說「is not valid JSON」（JSON 本身沒錯）並帶出 .NET 的型別名
             // （could not be converted to System.Boolean）—— 使用者看不懂也找不到是哪一格（審查 1.0 C5）
    [InlineData("""{ "strictPalette": "yes" }""", "strictPalette must be true or false")]
    [InlineData("""{ "minCoverage": "50" }""", "minCoverage must be a number")]
    [InlineData("""{ "thresholds": { "normalText": "4.5" } }""", "thresholds.normalText must be a number")]
    [InlineData("""{ "failOn": 1 }""", "failOn must be a string")]
    [InlineData("""{ "palette": [] }""", "palette must be an object")]
    [InlineData("""{ "classification": { "extraText": "TextBlock" } }""", "classification.extraText must be an array of strings")]
    [InlineData("""{ "layout": { "overlap": [1] } }""", "layout.overlap[0] must be a string")]
    [InlineData("""{ "ignore": { "requireReason": "no" } }""", "ignore.requireReason must be true or false")]
    [InlineData("""{ "stats": { "share": "false" } }""", "stats.share must be true or false")] // 字串的 "false" 不算：型別錯就是設定錯誤
    [InlineData("""{ "stats": { "share": 0 } }""", "stats.share must be true or false")]
    [InlineData("""{ "stats": { "projectId": 1234567890123456 } }""", "stats.projectId must be a string")]
    [InlineData("""{ "stats": true }""", "stats must be an object")]
    public void TypeErrorsNameTheFieldAndTheExpectedType(string json, string expected)
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, json);
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains(expected, ex.Message);
        Assert.DoesNotContain("System.", ex.Message);
        Assert.DoesNotContain("not valid JSON", ex.Message);
    }

    [Theory] // 根不是物件：說「要是一個 JSON 物件」，不是「not valid JSON」也不帶出 .NET 的型別名（審查 1.0 最終驗證，可接受項）
    [InlineData("[]", "an array")]
    [InlineData("42", "a number")]
    [InlineData("\"warn\"", "a string")]
    public void ConfigRootMustBeAnObject(string json, string got)
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, json);
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains($"{ToolConfig.FileName} must be a JSON object, got {got}", ex.Message);
        Assert.DoesNotContain("XamlContrast.Core", ex.Message);
        Assert.DoesNotContain("not valid JSON", ex.Message);
    }

    [Fact] // JSON 本身壞掉才說「不是合法的 JSON」
    public void BrokenJsonStillSaysSo()
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, """{ "strictPalette": tru }""");
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains("is not valid JSON", ex.Message);
    }

    [Fact] // minCoverage 要驗證範圍 —— config 寫錯要有欄位級訊息，不能靜默忽略
    public void MinCoverageOutOfRangeIsRejected()
    {
        using var fx = new Fixture();
        fx.File("xamlcontrast.config.json", """{ "minCoverage": 150 }""");
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains("minCoverage", ex.Message);
    }

    [Fact] // 明選 none 是使用者的決定，不算退化（不觸發 --strict-palette）
    public void ForcedNoneIsNotDegraded()
    {
        using var fx = new Fixture();
        fx.File("Themes/DarkTheme.xaml", SmallDict); // 有東西可偵測，但使用者說不要
        fx.File(ToolConfig.FileName, """{ "palette": { "mode": "none" } }""");
        var det = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), ToolConfig.Load(fx.Root));
        Assert.Equal(PaletteMode.None, det.Mode);
        Assert.False(det.IsDegraded);
    }

    [Fact] // 門檻覆寫要真的改變分級，且報告要標明非預設
    public void ThresholdOverrideChangesGradingAndIsAnnounced()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#767676" Text="4.54:1 — AA 剛好過"/>
            </Grid>
            """);
        fx.File(ToolConfig.FileName, """{ "thresholds": { "normalText": 7.0 } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        var f = Assert.Single(r.Findings);
        Assert.Equal(7.0, f.Need);                       // AAA 門檻生效
        Assert.NotEqual(Category.Ok, f.Category);        // 4.54 過 AA 但不過 7.0
        Assert.Contains("non-default thresholds", Report.ToConsole(r));
        Assert.Contains("\"normalText\": 7", Report.ToJson(r));
    }

    [Fact] // classification 覆寫：自訂控制項加進排除清單 → 裝飾
    public void ExtraNonTextMakesElementDecorative()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Grid Background="#202020">
              <WaveformDisplay Foreground="#303030"/>
            </Grid>
            """);
        fx.File(ToolConfig.FileName, """{ "classification": { "extraNonText": ["WaveformDisplay"] } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        Assert.Equal(Category.Decorative, Assert.Single(r.Findings).Category);
    }

    [Fact] // requireReason=false：沒理由的 ignore 也壓（但仍計數）
    public void RequireReasonFalseAllowsBareIgnore()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <!-- xamlcontrast-ignore -->
              <TextBlock Foreground="#EEEEEE" Text="x"/>
            </Grid>
            """);
        fx.File(ToolConfig.FileName, """{ "ignore": { "requireReason": false } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        Assert.Equal(1, r.Suppressed);
        Assert.Empty(r.InvalidIgnores);
    }

    [Theory] // 寫錯要有好訊息 —— 靜默忽略等於使用者以為改了標準而其實沒有
    [InlineData("""{ "palette": { "mode": "figma" } }""", "palette.mode")]
    [InlineData("""{ "failOn": "never" }""", "failOn")]
    [InlineData("""{ "palette": { "mode": "pair", "darkFile": "a.xaml" } }""", "lightFile")]
    [InlineData("""{ "palette": { "mode": "pair", "lightFile": "b.xaml" } }""", "requires darkFile and lightFile")]
    [InlineData("""{ "palette": { "mode": "single" } }""", "palette.mode 'single' requires darkFile")]
    [InlineData("""{ "palette": { "mode": "csharp" } }""", "palette.mode 'csharp' requires csharpFile")]
    [InlineData("""{ "palette": { "mode": "Pair" } }""", "palette.mode")]             // 列舉值分大小寫
    [InlineData("""{ "failOn": "WARN" }""", "failOn must be fail|warn, got 'WARN'")]
    [InlineData("""{ "failOn": null }""", "failOn must be fail|warn, got ''")]
    [InlineData("""{ "thresholds": { "normalText": 1 } }""", "thresholds out of range")]
    [InlineData("""{ "thresholds": { "largeText": 0.5 } }""", "thresholds out of range")]
    [InlineData("""{ "thresholds": { "largeText": 1 } }""", "thresholds out of range")]     // 恰為 1 也拒（> 1 才合法）
    [InlineData("""{ "thresholds": { "failFactor": 0 } }""", "thresholds out of range")]
    // 1.0：大字級的門檻不能比一般文字嚴（盤點 8.3 第 3 點）—— 0.x 照單全收，大字反而要更高的對比
    [InlineData("""{ "thresholds": { "largeText": 5 } }""", "thresholds.largeText (5) must not exceed thresholds.normalText (4.5)")]
    [InlineData("""{ "thresholds": { "normalText": 2.5 } }""", "thresholds.largeText (3) must not exceed thresholds.normalText (2.5)")]
    [InlineData("""{ "thresholds": { "failFactor": 1.01 } }""", "thresholds out of range")]
    [InlineData("""{ "minCoverage": -0.1 }""", "minCoverage must be between 0 and 100")]
    [InlineData("""{ "minCoverage": "50" }""", "minCoverage must be a number")]         // 型別錯：點名欄位與型別
    [InlineData("""{ "classification": { "extraText": "TextBlock" } }""", "classification.extraText must be an array of strings")]
    [InlineData("""{ not json """, "not valid JSON")]
    public void InvalidConfigThrowsWithHelpfulMessage(string json, string expectInMessage)
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, json);
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains(expectInMessage, ex.Message);
    }

    /// <summary>
    /// 色盤檔指到網路共用 = 設定錯誤（2.5，2026-12-24 稽核）。設定檔跟著被掃的分支走，CI 光是檢查檔案在不在
    /// 就會對那台主機發 SMB 連線、在 Windows 上送出 NTLM 認證。主機名用 <c>.invalid</c>（保留網域，不會解析成真的主機）。
    /// 三個欄位都擋、不論 mode（其他模式下這幾格被忽略，但寫著網路路徑的設定檔本身就是可疑的），也不論作業系統。
    /// </summary>
    [Theory]
    [InlineData("darkFile", """\\\\xc-test.invalid\\share\\Dark.xaml""", "single")]
    [InlineData("darkFile", "//xc-test.invalid/share/Dark.xaml", "single")]
    [InlineData("lightFile", """\\\\xc-test.invalid\\share\\Light.xaml""", "pair")]
    [InlineData("csharpFile", """\\\\?\\UNC\\xc-test.invalid\\share\\Colors.cs""", "csharp")]
    [InlineData("darkFile", "/\\\\xc-test.invalid/share/Dark.xaml", "auto")]
    // NT 物件前綴：開頭只有一個分隔符，上一稿的「開頭兩個分隔符」放過了它（自動資安審查）
    [InlineData("darkFile", """\\??\\UNC\\xc-test.invalid\\share\\Dark.xaml""", "pair")]
    [InlineData("lightFile", "/??/UNC/xc-test.invalid/share/Light.xaml", "pair")]
    [InlineData("darkFile", "//?/UNC/xc-test.invalid/share/Dark.xaml", "single")]
    // 本機磁碟的裝置寫法也擋（理由寫在 ToolConfig.RequireLocalPath）：寫 C:/… 就讀得到同一個檔
    [InlineData("csharpFile", """\\\\?\\C:\\Colors.cs""", "csharp")]
    [InlineData("csharpFile", """\\??\\C:\\Colors.cs""", "csharp")]
    [InlineData("darkFile", """\\\\.\\pipe\\xc-test""", "single")]
    public void APaletteFileOnTheNetworkIsAConfigError(string field, string jsonPath, string mode)
    {
        using var fx = new Fixture().File("Main.xaml", "<Grid/>");
        var others = field switch
        {
            "lightFile" => "\"darkFile\": \"Dark.xaml\", ",
            "csharpFile" => "",
            _ => mode == "pair" ? "\"lightFile\": \"Light.xaml\", " : "",
        };
        fx.File(ToolConfig.FileName, $$"""{ "palette": { "mode": "{{mode}}", {{others}}"{{field}}": "{{jsonPath}}" } }""");

        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains($"palette.{field} is a network or device path", ex.Message, StringComparison.Ordinal);

        var r = Cli.Run(fx.Root);   // 也在 CLI 上：exit 2，不是去連那台主機
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("network or device path", r.Err + r.Out, StringComparison.Ordinal);
    }

    [Fact] // 組完的完整路徑再看一次：專案根目錄在本機、結果卻是網路或裝置路徑 → 設定錯誤。
           // 根目錄本身就在網路共用上（跑的人自己選的）不擋。只比字串，不碰檔案系統
    public void AResolvedPaletteFileIsCheckedAgain()
    {
        using var fx = new Fixture().File("Main.xaml", "<Grid/>");
        var ex = Assert.Throws<ConfigException>(() =>
            ToolConfig.RequireLocalResolved(fx.Root, @"\\xc-test.invalid\share\Dark.xaml", "darkFile"));
        Assert.Contains("palette.darkFile resolves to a network or device path", ex.Message, StringComparison.Ordinal);
        Assert.Throws<ConfigException>(() => ToolConfig.RequireLocalResolved(fx.Root, @"\??\UNC\xc-test.invalid\s\D.xaml", "darkFile"));

        ToolConfig.RequireLocalResolved(fx.Root, Path.Combine(fx.Root, "Dark.xaml"), "darkFile");
        ToolConfig.RequireLocalResolved(@"\\xc-test.invalid\share\proj", @"\\xc-test.invalid\share\proj\Dark.xaml", "darkFile");
    }

    [Fact] // 本機的絕對路徑與 ../ 照收：monorepo 把色盤放在專案外的共用資料夾是正常用法
    public void APaletteFileOutsideTheRootOnThisMachineIsStillAccepted()
    {
        const string dict = """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="Bg" Color="#FFFFFF"/>
              <SolidColorBrush x:Key="Fg" Color="#000000"/>
              <SolidColorBrush x:Key="Dim" Color="#777777"/>
            </ResourceDictionary>
            """;
        using var shared = new Fixture().File("Dark.xaml", dict).File("Light.xaml", dict);
        using var fx = new Fixture().File("Main.xaml", "<Grid/>");
        var relative = Path.GetRelativePath(fx.Root, shared.Root).Replace('\\', '/');
        var absolute = Path.Combine(shared.Root, "Light.xaml").Replace('\\', '/');
        fx.File(ToolConfig.FileName,
            $$"""{ "palette": { "mode": "pair", "darkFile": "{{relative}}/Dark.xaml", "lightFile": "{{absolute}}" } }""");

        var cfg = ToolConfig.Load(fx.Root);
        Assert.Equal(absolute, cfg.Palette.LightFile);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit != 2, r.ToString());
    }

    [Theory] // 1.1 的 stats（匿名使用統計，PROTOCOL.md 第 3、7.1 節）：share 只收布林；projectId 16–64 個 A-Z a-z 0-9 _ -，
             // 格式不對是設定錯誤（exit 2）—— 不是安靜丟掉（使用者以為帶了 ID，資料卻對不起來），也不是照送（收集站拒收整筆）
    [InlineData("""{ "stats": { "projectId": "too-short" } }""", "stats.projectId must be 16-64 characters, got 9")]
    [InlineData("""{ "stats": { "projectId": "0123456789012345678901234567890123456789012345678901234567890123x" } }""", "must be 16-64 characters, got 65")]
    [InlineData("""{ "stats": { "projectId": "my project id 2026" } }""", "may only contain A-Z, a-z, 0-9, '_' and '-', got U+0020 at position 3")]
    [InlineData("""{ "stats": { "projectId": "acme/desktop-app-01" } }""", "got '/' at position 5")]
    [InlineData("""{ "stats": { "projectId": "abcdefghijklmnop\n" } }""", "got U+000A at position 17")] // 結尾的換行：正則的 $ 會放行
    [InlineData("""{ "stats": { "projectId": "ünicode-project-01" } }""", "got 'ü' at position 1")]
    [InlineData("""{ "stats": null }""", "stats must be an object, got null")]
    [InlineData("""{ "stats": { "shares": false } }""", "unknown property 'stats.shares'")]
    public void InvalidStatsSectionIsAConfigError(string json, string expectInMessage)
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, json);
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains(expectInMessage, ex.Message);
    }

    [Theory] // 合法的 stats：share 沒寫是 null（不表態，不是 true —— 預設值哪天改成主動同意，這一格的意思不必跟著改）
    [InlineData("{}", null, null)]
    [InlineData("""{ "stats": {} }""", null, null)]
    [InlineData("""{ "stats": { "share": false } }""", false, null)]
    [InlineData("""{ "stats": { "share": true, "projectId": null } }""", true, null)]
    [InlineData("""{ "Stats": { "Share": false, "ProjectId": "acme_Desktop-App-2026" } }""", false, "acme_Desktop-App-2026")] // 屬性名不分大小寫（同其他欄位）
    [InlineData("""{ "stats": { "projectId": "0123456789abcdef" } }""", null, "0123456789abcdef")]                             // 恰好 16
    public void ValidStatsSectionLoads(string json, bool? share, string? projectId)
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, json);
        var cfg = ToolConfig.Load(fx.Root);
        Assert.Equal(share, cfg.Stats.Share);
        Assert.Equal(projectId, cfg.Stats.ProjectId);
    }

    [Fact] // 強制模式指到不存在的檔 → 錯誤而不是退化
    public void ForcedModeMissingFileThrows()
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, """
            { "palette": { "mode": "single", "darkFile": "Nope/Missing.xaml" } }
            """);
        var ex = Assert.Throws<ConfigException>(() => PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), ToolConfig.Load(fx.Root)));
        Assert.Contains("Missing.xaml", ex.Message);
    }

    // ── 覆蓋率求救指引 ────────────────────────────────────────────────────
    // 主題函式庫使用者撞上覆蓋率下限時，逃生口要出現在他眼前。這幾條測的是
    // 「該印時印、不該印時不印」—— 錯誤方向的提示（叫人去設一個救不了他的東西）
    // 比沒有提示更糟，會讓人以為試過了、沒用。

    /// <summary>沒有祖先背景佔多數 → 印，且要點出那一行 config</summary>
    [Fact]
    public void CoverageHintOfferedWhenRootBackgroundWouldHelp()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="#EEEEEE" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());
        Assert.NotNull(hint);
        Assert.Contains("rootBackground", hint);
        Assert.Contains("no-ancestor-background", hint);
    }

    /// <summary>
    /// 用第三方主題函式庫的專案（1.5）：提示要說**他用的那一個**，而且在「他自己的色盤真的有那個鍵」時
    /// 直接把那一行 config 寫給他。
    ///
    /// ⚠ 1.4.2 的教訓同一層：提示原本一律印 MahApps 的鍵當範例，用 WPF-UI 或 HandyControl 的人照做
    /// 就是 exit 2（rootBackground 的鍵在色盤裡解析不出來）—— 錯方向的提示比沒有提示更糟。
    /// </summary>
    [Theory]
    [InlineData("""<ResourceDictionary Source="pack://application:,,,/Wpf.Ui;component/Resources/Theme/Dark.xaml"/>""",
                "WPF-UI", "WindowBackground")]
    [InlineData("""<ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml"/>""",
                "MahApps.Metro", "MahApps.Brushes.ThemeBackground")]
    [InlineData("""<ResourceDictionary Source="pack://application:,,,/HandyControl;component/Themes/SkinDefault.xaml"/>""",
                "HandyControl", "SecondaryRegionBrush")]
    public void CoverageHintNamesTheThemeLibraryTheProjectActuallyUses(string merge, string library, string key)
    {
        // 真實形狀：色票在深／淺兩份主題字典裡（函式庫使用者多半把鍵抄一份在自己的 repo），
        // App.xaml 只負責合併函式庫的字典
        using var fx = new Fixture();
        fx.File("Themes/DarkTheme.xaml", $"""
            <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="{key}" Color="#202020"/>
              <SolidColorBrush x:Key="Fg" Color="#EEEEEE"/>
              <SolidColorBrush x:Key="Dim" Color="#2A2A2A"/>
            </ResourceDictionary>
            """);
        fx.File("Themes/LightTheme.xaml", $"""
            <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="{key}" Color="#FAFAFA"/>
              <SolidColorBrush x:Key="Fg" Color="#212121"/>
              <SolidColorBrush x:Key="Dim" Color="#E8E8E8"/>
            </ResourceDictionary>
            """);
        fx.File("App.xaml", $"""
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Application.Resources>
                <ResourceDictionary>
                  <ResourceDictionary.MergedDictionaries>{merge}</ResourceDictionary.MergedDictionaries>
                </ResourceDictionary>
              </Application.Resources>
            </Application>
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="{DynamicResource Fg}" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains(library, hint);
        Assert.Contains($$"""{ "rootBackground": "{{key}}" }""", hint);
        // 別的函式庫的鍵不可以出現 —— 那就是 1.4.2 修掉的那種錯方向提示
        foreach (var other in new[] { "MahApps.Brushes.ThemeBackground", "WindowBackground", "SecondaryRegionBrush", "MaterialDesign.Brush.Background" })
            if (other != key) Assert.DoesNotContain($"\"rootBackground\": \"{other}\"", hint);
    }

    /// <summary>
    /// 同上，但這個專案**自己沒有抄**那些鍵。這種人照著「設那個鍵」做會得到 exit 2，
    /// 所以提示要改口叫他給色碼、並依主題各跑一次。
    /// ⚠ 用 MahApps 當例子而不是 WPF-UI：1.5 起 WPF-UI 的預設色票內嵌在工具裡（<see cref="WpfUiThemeTests"/>），
    /// 那種專案的鍵現在查得到，不會走到這一條。還沒有內嵌表的函式庫才會。
    /// </summary>
    [Fact]
    public void CoverageHintAsksForALiteralWhenTheLibraryKeysAreOnlyInThePackage()
    {
        // 色盤偵測得到（三個鍵），但裡面**沒有** WPF-UI 的任何底色鍵 —— Bloxstrap 形狀
        using var fx = new Fixture().WithPalette();
        fx.File("App.xaml", """
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Application.Resources>
                <ResourceDictionary>
                  <ResourceDictionary.MergedDictionaries>
                    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml"/>
                  </ResourceDictionary.MergedDictionaries>
                </ResourceDictionary>
              </Application.Resources>
            </Application>
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="{DynamicResource Fg}" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains("MahApps.Metro", hint);
        Assert.Contains("declares none of its background keys", hint);
        Assert.Contains("""{ "rootBackground": "#FFFFFF" }""", hint);
        Assert.Contains("exit 2", hint);           // 為什麼不能直接抄那個鍵
        Assert.DoesNotContain("""{ "rootBackground": "MahApps.Brushes.ThemeBackground" }""", hint);
    }

    /// <summary>
    /// 第三種形狀（1.5，Bloxstrap 實測）：unresolved 幾乎都是 unknown-palette-key —— 這個專案直接用
    /// 函式庫的鍵、自己一個都沒抄。rootBackground 救不了（它只補視窗底色），所以提示要說**別的**話。
    /// ⚠ 原本這種專案什麼提示都沒有：使用者只看到「0 組配對、exit 3」，不知道為什麼、也不知道有沒有救。
    /// ⚠ 這裡用 MahApps 的鍵：WPF-UI 的那一份 1.5 起內嵌在工具裡（<see cref="WpfUiThemeTests"/>），
    /// 已經查得到值了 —— 這條提示是給「還沒有內嵌表」的函式庫用的。
    /// </summary>
    [Fact]
    public void CoverageHintExplainsWhenEveryKeyLivesInThePackage()
    {
        using var fx = new Fixture();
        fx.File("App.xaml", """
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Application.Resources>
                <ResourceDictionary>
                  <ResourceDictionary.MergedDictionaries>
                    <ResourceDictionary Source="pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml"/>
                  </ResourceDictionary.MergedDictionaries>
                </ResourceDictionary>
              </Application.Resources>
            </Application>
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Background="{DynamicResource MahApps.Brushes.ThemeBackground}">
              <TextBlock Foreground="{DynamicResource MahApps.Brushes.ThemeForeground}" Text="全部都是函式庫的鍵 1"/>
              <TextBlock Foreground="{DynamicResource MahApps.Brushes.Gray3}" Text="全部都是函式庫的鍵 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains("unknown-palette-key", hint);
        Assert.Contains("MahApps.Metro", hint);
        Assert.Contains("rootBackground won't recover them", hint);  // 不要把人送去設一個救不了他的東西
        Assert.Contains("not a pass", hint);
        // 這個形狀不給那一行 config（給了就是把人送去做一件救不了他的事）
        Assert.DoesNotContain("\"rootBackground\":", hint, StringComparison.Ordinal);
    }

    /// <summary>MaterialDesign 的 `<BundledTheme/>` 不是 pack URI，但一樣是「用了那個函式庫」的證據。</summary>
    [Fact]
    public void TheMaterialDesignBundledThemeElementCountsAsEvidence()
    {
        using var fx = new Fixture().WithPalette();
        fx.File("App.xaml", """
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                         xmlns:md="http://materialdesigninxaml.net/winfx/xaml/themes">
              <Application.Resources>
                <ResourceDictionary>
                  <ResourceDictionary.MergedDictionaries>
                    <md:BundledTheme BaseTheme="Dark" PrimaryColor="Amber" SecondaryColor="Lime"/>
                  </ResourceDictionary.MergedDictionaries>
                </ResourceDictionary>
              </Application.Resources>
            </Application>
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="{DynamicResource Fg}" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);

        Assert.Contains("MaterialDesignInXamlToolkit", Report.CoverageHint(fx.Run()) ?? "");
    }

    /// <summary>用 WPF 內建 Fluent 主題（<c>ThemeMode</c>）的專案要收到<b>不同的</b>提示。
    /// 這種專案的色票在框架裡、不在 repo 裡，所以「去設你自己主題檔裡的鍵」是個不存在的動作——
    /// 自家的 Cornea 就是這樣（5 個 XAML、0 組配對），原本的提示叫他去設 MahApps 的鍵。</summary>
    [Fact]
    public void CoverageHintNamesThemeModeInsteadOfThemeLibrary()
    {
        using var fx = new Fixture();
        fx.File("App.xaml", """
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ThemeMode="System" />
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="#EEEEEE" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains("ThemeMode=\"System\"", hint);
        Assert.Contains("not evidence", hint);
        // 關鍵:不可以再把這種專案送去找主題函式庫的鍵
        Assert.DoesNotContain("MahApps", hint);
    }

    /// <summary>
    /// <c>ThemeMode</c> 的值來自<b>被掃描專案的 XAML</b>，是不可信輸入，而提示會印進 CI 日誌——
    /// 帶換行的值可以偽造 GitHub Actions 的 workflow 指令（<c>::error::</c> 之類）。
    /// 1.4.2 把值直接內插進去，1.4.3 改成只認 WPF 真的支援的那幾個值。
    /// </summary>
    [Theory]
    [InlineData("System\n::error::injected")]
    [InlineData("Dark\r\n::add-mask::secret")]
    [InlineData("System\u2028::error::injected")]   // LINE SEPARATOR,有些工具也當換行
    [InlineData("NotARealMode")]
    public void CoverageHintNeverEchoesAnUntrustedThemeMode(string themeMode)
    {
        using var fx = new Fixture();
        fx.File("App.xaml", $"""
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ThemeMode="{System.Security.SecurityElement.Escape(themeMode)}" />
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="#EEEEEE" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.DoesNotContain("::error::", hint);
        Assert.DoesNotContain("::add-mask::", hint);
        Assert.DoesNotContain("injected", hint);
        Assert.DoesNotContain("NotARealMode", hint);
        // 提示本身仍然要有用:還是要講得出「你用了 ThemeMode」
        Assert.Contains("ThemeMode", hint);
    }

    /// <summary><c>ThemeMode=""</c> 不算宣告過——空屬性要走回原本那條（主題函式庫）提示，
    /// 不要變成「這個專案用了 ThemeMode」然後叫人去設一個他其實沒有的東西。</summary>
    [Fact]
    public void AnEmptyThemeModeIsNotADeclaration()
    {
        using var fx = new Fixture();
        fx.File("App.xaml", """
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ThemeMode="" />
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="#EEEEEE" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains("MahApps", hint);
        Assert.DoesNotContain("ThemeMode", hint);
    }

    /// <summary>白名單內的值照樣原樣顯示——擋注入不可以把正常訊息也擋掉。</summary>
    [Theory]
    [InlineData("System")]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("None")]
    public void CoverageHintStillNamesARecognisedThemeMode(string themeMode)
    {
        using var fx = new Fixture();
        fx.File("App.xaml", $"""
            <Application xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" ThemeMode="{themeMode}" />
            """);
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="#EEEEEE" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains($"ThemeMode=\"{themeMode}\"", hint);
    }

    /// <summary>沒有 ThemeMode 的專案維持原本那條（主題函式庫）提示——
    /// 上面那條新分支不能把舊的逃生口弄沒了。</summary>
    [Fact]
    public void CoverageHintKeepsThemeLibraryAdviceWithoutThemeMode()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="#EEEEEE" Text="沒有任何祖先宣告背景 1"/>
              <TextBlock Foreground="#DDDDDD" Text="沒有任何祖先宣告背景 2"/>
            </Window>
            """);
        var hint = Report.CoverageHint(fx.Run());

        Assert.NotNull(hint);
        Assert.Contains("MahApps", hint);
        Assert.DoesNotContain("ThemeMode", hint);
    }

    /// <summary>硬邊界（Binding／漸層）佔多數 → 不印。rootBackground 救不了執行期的值，
    /// 叫人去設等於浪費他一次嘗試，還會讓真正的結論（這是靜態分析的極限）被蓋掉。</summary>
    [Fact]
    public void CoverageHintSuppressedWhenBoundColoursDominate()
    {
        using var fx = new Fixture();
        fx.File("Main.xaml", """
            <Grid Background="#000000" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Grid Background="{Binding A}"><TextBlock Foreground="#FFFFFF" Text="1"/></Grid>
              <Grid Background="{Binding B}"><TextBlock Foreground="#FFFFFF" Text="2"/></Grid>
              <Grid Background="{Binding C}"><TextBlock Foreground="#FFFFFF" Text="3"/></Grid>
            </Grid>
            """);
        Assert.Null(Report.CoverageHint(fx.Run()));
    }

    /// <summary>已經設了 rootBackground 還是不夠 → 不印。重複叫他設一次已經設過的東西，
    /// 會讓人以為設定沒生效。</summary>
    [Fact]
    public void CoverageHintNotRepeatedOnceRootBackgroundIsDeclared()
    {
        using var fx = new Fixture();
        fx.File("Themes/DarkTheme.xaml", SmallDict);
        fx.File("Themes/LightTheme.xaml", SmallDict.Replace("#111111", "#FAFAFA").Replace("#EEEEEE", "#1B1B1B"));
        fx.File("Main.xaml", """
            <Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Foreground="{DynamicResource Nope}" Text="未知鍵"/>
            </Window>
            """);
        fx.File(ToolConfig.FileName, """{ "rootBackground": "Bg" }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        Assert.Null(Report.CoverageHint(r));
    }

    // ── 驗證的邊界與解析的寬鬆度 ──────────────────────────────────────────

    [Theory] // 範圍的邊界值本身是合法的（failFactor 可以是 1、minCoverage 可以是 0 或 100）
    [InlineData("""{ "thresholds": { "failFactor": 1 } }""")]
    [InlineData("""{ "thresholds": { "normalText": 1.01, "largeText": 1.01, "failFactor": 0.01 } }""")]
    [InlineData("""{ "minCoverage": 0 }""")]
    [InlineData("""{ "minCoverage": 100 }""")]
    public void BoundaryValuesAreAccepted(string json)
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, json);
        Assert.NotNull(ToolConfig.Load(fx.Root).SourcePath);
    }

    [Fact] // 刻意的寬鬆：屬性名不分大小寫、允許 // 與 /* */ 註解、允許尾逗號（公開介面盤點 8.1）。
           // 收緊任何一項都會讓原本能跑的設定檔 exit 2 —— 是破壞性變更，改的時候這條會紅，
           // 提醒你那要走 0.x minor + CHANGELOG。
           // ⚠ 「未知屬性（含拼錯）靜默忽略」刻意不在這裡斷言：那跟 Config.Load 自己寫的原則
           //   （寫錯卻被靜默忽略 = 謊報健康的親戚）相反，是待修的產品問題（盤點 8.3 第 1 點），不是規格
    public void ParsingAcceptsAnyCaseCommentsAndTrailingCommas()
    {
        using var fx = new Fixture();
        fx.File(ToolConfig.FileName, """
            {
              // 行註解
              "FAILON": "fail",   /* 區塊註解 */
              "Thresholds": { "NormalText": 7, },
            }
            """);
        var cfg = ToolConfig.Load(fx.Root);
        Assert.Equal("fail", cfg.FailOn);
        Assert.Equal(7.0, cfg.Thresholds.NormalText);
    }

    [Fact] // 1.0：未知屬性是設定錯誤（exit 2，決策檔 H5 選項 A）。{"strictPallete": true} 在 0.x 載入時沒有任何錯誤、
           // StrictPalette 仍是 false —— 使用者以為色盤退化保險開了。本分支先改成點名警告，現在升級成錯誤：
           // 每個未知屬性都點名（含區段內的，以 palette.mdoe 的形式）；$schema 是編輯器慣例、放行
    public void UnknownPropertiesAreAConfigError()
    {
        using var fx = new Fixture().WithPalette();
        fx.File(ToolConfig.FileName, """
            {
              "$schema": "https://example.invalid/xamlcontrast.schema.json",
              "strictPallete": true,
              "minCoverage": 10,
              "palette": { "mode": "auto", "mdoe": "pair" }
            }
            """);
        var ex = Assert.Throws<ConfigException>(() => ToolConfig.Load(fx.Root));
        Assert.Contains("unknown properties 'strictPallete', 'palette.mdoe'", ex.Message);
        Assert.Contains("docs/config-schema.md", ex.Message);

        var cli = Cli.Run(fx.Root);
        Assert.True(cli.Exit == 2, cli.ToString());
        Assert.Contains("config error: unknown properties 'strictPallete'", cli.Err);
    }

    [Fact] // 認得的屬性（不分大小寫）與 $schema 照常載入
    public void KnownPropertiesAndSchemaLoad()
    {
        using var fx = new Fixture().WithPalette();
        fx.File(ToolConfig.FileName, """{ "$schema": "x", "FAILON": "warn", "ignore": { "RequireReason": false } }""");
        var cfg = ToolConfig.Load(fx.Root);
        Assert.Equal("warn", cfg.FailOn);
        Assert.False(cfg.Ignore.RequireReason);
    }

    // ── 強制色盤模式：csharp／single ──────────────────────────────────────

    private const string CsPalette = """
        // 自訂格式：key: dark / light
        Bg: #111111 / #FAFAFA
        Fg: #EEEEEE / #1B1B1B
        Accent: #42A5F5 / #1D6FC4
        Typo: #FF0000A / #FFFFFF
        """;

    [Fact] // csharpPattern 的具名群組 key/dark/light；長度不是 7／9 的值不收（同一道 IsValidHex）；
           // 與 C# 色盤鍵集高度重疊的 XAML 靜態複本排除出 UI 掃描
    public void ForcedCSharpModeUsesCustomPatternWithNamedGroups()
    {
        using var fx = new Fixture();
        fx.File("Services/Theme.cs", CsPalette);
        fx.File("Themes/Static.xaml", SmallDict);
        fx.File(ToolConfig.FileName, """
            { "palette": { "mode": "csharp", "csharpFile": "Services/Theme.cs",
                           "csharpPattern": "^\\s*(?<key>\\w+): (?<dark>#\\w+) / (?<light>#\\w+)" } }
            """);
        var cfg = ToolConfig.Load(fx.Root);
        var det = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg);
        Assert.Equal(PaletteMode.CSharp, det.Mode);
        Assert.Equal(("#111111", "#FAFAFA"), det.Palette.Entries["Bg"]);
        Assert.Equal(3, det.Palette.Count);
        Assert.False(det.Palette.Entries.ContainsKey("Typo")); // 七位數的打字錯誤不收
        Assert.Contains("config-forced C# source: Services/Theme.cs (3 keys)", det.Description);
        Assert.Contains(det.ExcludedFiles, f => f.EndsWith("Static.xaml"));
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), det, cfg);
        Assert.Contains("\"paletteMode\": \"csharp\"", Report.ToJson(r));
    }

    [Fact] // 群組名退回 k/d/l（內建樣式的寫法）也要認得
    public void ForcedCSharpPatternFallsBackToShortGroupNames()
    {
        using var fx = new Fixture();
        fx.File("Services/Theme.cs", CsPalette);
        fx.File(ToolConfig.FileName, """
            { "palette": { "mode": "csharp", "csharpFile": "Services/Theme.cs",
                           "csharpPattern": "^\\s*(?<k>\\w+): (?<d>#\\w+) / (?<l>#\\w+)" } }
            """);
        var det = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), ToolConfig.Load(fx.Root));
        Assert.Equal(("#EEEEEE", "#1B1B1B"), det.Palette.Entries["Fg"]);
    }

    [Fact] // 沒給 csharpPattern → 內建三元組 ("Key", "#深", "#淺")
    public void ForcedCSharpModeWithoutPatternUsesTheBuiltInTuple()
    {
        using var fx = new Fixture();
        fx.File("Palette.cs", """
            ("Bg", "#111111", "#EAEAEA"),
            ("Fg", "#EEEEEE", "#1B1B1B"),
            """);
        fx.File(ToolConfig.FileName, """{ "palette": { "mode": "csharp", "csharpFile": "Palette.cs" } }""");
        var det = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), ToolConfig.Load(fx.Root));
        Assert.Equal(PaletteMode.CSharp, det.Mode);
        Assert.Equal(("#111111", "#EAEAEA"), det.Palette.Entries["Bg"]); // 強制模式不受「≥3 鍵」的偵測門檻限制
    }

    [Fact] // csharpPattern 不是合法 regex → 設定錯誤（CLI 轉 exit 2），不是例外逃出契約
    public void InvalidCsharpPatternIsAConfigError()
    {
        using var fx = new Fixture();
        fx.File("Palette.cs", "");
        fx.File(ToolConfig.FileName, """
            { "palette": { "mode": "csharp", "csharpFile": "Palette.cs", "csharpPattern": "([" } }
            """);
        var ex = Assert.Throws<ConfigException>(() => PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), ToolConfig.Load(fx.Root)));
        Assert.Contains("palette.csharpPattern is not a valid regex", ex.Message);
    }

    [Fact] // 強制單一主題：深淺同值、色盤檔排除出 UI 掃描；畸形色碼一樣不收
    public void ForcedSingleModeUsesOneFileForBothThemes()
    {
        using var fx = new Fixture();
        fx.File("Colors/Brand.xaml", """
            <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="Bg" Color="#111111"/>
              <SolidColorBrush x:Key="Fg" Color="#EEEEEE"/>
              <SolidColorBrush x:Key="Typo" Color="#EEEEEEE"/>
            </ResourceDictionary>
            """);
        fx.File(ToolConfig.FileName, """{ "palette": { "mode": "single", "darkFile": "Colors/Brand.xaml" } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var det = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg);
        Assert.Equal(PaletteMode.Single, det.Mode);
        Assert.Equal(("#111111", "#111111"), det.Palette.Entries["Bg"]);
        Assert.False(det.Palette.Entries.ContainsKey("Typo"));
        Assert.Contains("config-forced single-theme palette: Colors/Brand.xaml (2 keys)", det.Description);
        Assert.Contains(det.ExcludedFiles, f => f.EndsWith("Brand.xaml"));
        Assert.Contains("\"paletteMode\": \"single\"", Report.ToJson(Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), det, cfg)));
    }

    // ── 分類與門檻覆寫 ────────────────────────────────────────────────────

    [Fact] // extraText：後綴比對會把 TitleBorder 歸成 Border（裝飾）；加進 extraText 就是文字 ——
           // 樹走訪與 Style 的 TargetType 兩條路都要生效
    public void ExtraTextMakesCustomElementText()
    {
        const string xaml = """
            <Grid xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Background="#FFFFFF">
              <Grid.Resources>
                <Style x:Key="S" TargetType="TitleBorder">
                  <Setter Property="Background" Value="#FFFFFF"/>
                  <Setter Property="Foreground" Value="#EEEEEE"/>
                </Style>
              </Grid.Resources>
              <TitleBorder Foreground="#EEEEEE"/>
            </Grid>
            """;
        using var plain = new Fixture();
        plain.File("Main.xaml", xaml);
        var before = plain.Run();
        Assert.Equal(2, before.Findings.Count);
        Assert.All(before.Findings, f => Assert.Equal(Category.Decorative, f.Category));

        using var fx = new Fixture();
        fx.File("Main.xaml", xaml);
        fx.File(ToolConfig.FileName, """{ "classification": { "extraText": ["TitleBorder"] } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        Assert.Equal(2, r.Findings.Count);
        Assert.All(r.Findings, f => { Assert.True(f.IsText); Assert.Equal(Category.Fail, f.Category); });
    }

    [Fact] // thresholds.largeText 覆寫：大字級門檻改 4.0 → 3.5:1 的大字從 ok 變 warn
    public void LargeTextThresholdOverrideApplies()
    {
        const string xaml = """
            <Grid Background="#FFFFFF">
              <TextBlock FontSize="24" Foreground="#888888" Text="24px = 18pt，大字級，~3.5:1"/>
            </Grid>
            """;
        using var plain = new Fixture();
        plain.File("Main.xaml", xaml);
        Assert.Equal(Category.Ok, Assert.Single(plain.Run().Findings).Category);

        using var fx = new Fixture();
        fx.File("Main.xaml", xaml);
        fx.File(ToolConfig.FileName, """{ "thresholds": { "largeText": 4.0 } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var f = Assert.Single(Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg).Findings);
        Assert.Equal(4.0, f.Need);
        Assert.Equal(Category.Warn, f.Category);
    }

    [Fact] // thresholds.failFactor 覆寫：fail 線從 4.5×0.67 移到 4.5×0.9 → 3.45:1 從 warn 變 fail
    public void FailFactorOverrideMovesTheFailLine()
    {
        const string xaml = """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#8A8A8A" Text="~3.45:1"/>
            </Grid>
            """;
        using var plain = new Fixture();
        plain.File("Main.xaml", xaml);
        Assert.Equal(Category.Warn, Assert.Single(plain.Run().Findings).Category);

        using var fx = new Fixture();
        fx.File("Main.xaml", xaml);
        fx.File(ToolConfig.FileName, """{ "thresholds": { "failFactor": 0.9 } }""");
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        Assert.Equal(Category.Fail, Assert.Single(r.Findings).Category);
        Assert.Contains("fail-factor 0.9", Report.ToConsole(r));
    }

    [Theory] // rootBackground 的四種寫法都是合法的地板：裸鍵（包成 DynamicResource）、#hex、具名色、{…} markup
    [InlineData("Bg", "{Bg}")]
    [InlineData("{StaticResource Bg}", "{Bg}")]
    [InlineData("#202020", "#202020")]
    [InlineData("White", "#FFFFFF")]
    public void RootBackgroundAcceptsKeysHexNamedColoursAndMarkup(string rootBackground, string expectedBg)
    {
        using var fx = new Fixture();
        fx.File("Themes/DarkTheme.xaml", SmallDict);
        fx.File("Views/V.xaml", """
            <UserControl>
              <TextBlock Foreground="#777777" Text="根元素沒有背景"/>
            </UserControl>
            """);
        fx.File(ToolConfig.FileName, System.Text.Json.JsonSerializer.Serialize(new { rootBackground }));
        var cfg = ToolConfig.Load(fx.Root);
        var r = Auditor.Run(fx.Root, DialectScope.Survey(fx.Root), PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root), cfg), cfg);
        Assert.Equal(expectedBg, Assert.Single(r.Findings).Bg);
        Assert.Equal(0, r.Unresolved);
    }

    [Fact] // 正規化本身：只有裸鍵名會被包；具名色比對不分大小寫（white 也是色，不是鍵）
    public void NormalizeRootBackgroundOnlyWrapsBareKeys()
    {
        Assert.Null(Auditor.NormalizeRootBackground(null));
        Assert.Equal("{DynamicResource Lib.Window.Background}", Auditor.NormalizeRootBackground("Lib.Window.Background"));
        Assert.Equal("white", Auditor.NormalizeRootBackground("white"));
        Assert.Equal("#FF202020", Auditor.NormalizeRootBackground("#FF202020"));
        Assert.Equal("{StaticResource X}", Auditor.NormalizeRootBackground("{StaticResource X}"));
    }
}
