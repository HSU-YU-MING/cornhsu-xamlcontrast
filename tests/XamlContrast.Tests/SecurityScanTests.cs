using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 2026-12-25 資安掃描（F1–F37）的回歸測試。被掃的檔案是不可信的輸入（PR 的分支），所以這裡守三件事：
/// <list type="number">
/// <item>**不會因為一份刻意寫的檔卡住**：會退化成二次方以上的地方用 <see cref="Growth.Of"/> 比成長的次方，不看時鐘；
/// 量到的值寫在每一條旁邊（乾淨的程式碼，Windows，2026-12-25）；門檻一律 1.5。
/// ⚠ 只有 F2 與 F29 那兩條做過變異驗證（把修法拿掉，量到 2.14、1.94）；其餘的大小是照「小的那邊要量得出來」挑的，
///   沒有逐條證明它們抓得到原本那個二次方 —— 要動大小之前先補變異。</item>
/// <item>**換掉的正則跟原本逐字相同**：手寫的掃描器拿亂數字串跟舊的正則對答案（答案一變就是稽核語意變了）。</item>
/// <item>**掃描來的文字印出去之前跳脫**、**不穿過連結讀寫**。</item>
/// </list>
/// </summary>
public class SecurityScanTests
{
    private const string Wpf = """xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" """;

    // ── 換掉的正則：逐字相同 ──

    private static readonly char[] Alphabet =
        ['a', 'Z', '_', '1', ' ', '\t', '\n', '\r', '}', '{', ':', 'x', '-', '(', ')', '!', '.', 'é', '\u0301', '\u200C', '\u200D', '\u00A0', '\u3000', '٣', '‿', 'ǅ'];

    private static IEnumerable<string> RandomStrings(int seed, int count, int maxLength, params string[] seeds)
    {
        var rng = new Random(seed);
        for (var i = 0; i < count; i++)
        {
            var sb = new StringBuilder();
            if (seeds.Length > 0 && rng.Next(2) == 0)
            {
                for (var k = rng.Next(3); k > 0; k--) sb.Append(Alphabet[rng.Next(Alphabet.Length)]);
                sb.Append(seeds[rng.Next(seeds.Length)]);
            }
            for (var k = rng.Next(maxLength); k > 0; k--) sb.Append(Alphabet[rng.Next(Alphabet.Length)]);
            yield return sb.ToString();
        }
    }

    [Fact] // F11、F12、F46、F47：TargetType 的型別名，跟舊的 (?<t>\w+)\s*\}?\s*$ 逐字相同
    public void TargetTypeNameMatchesTheOldRegex()
    {
        var old = new Regex(@"(?<t>\w+)\s*\}?\s*$");
        foreach (var s in RandomStrings(11, 20_000, 12, "{x:Type Button}", "local:Foo", "Button"))
        {
            var m = old.Match(s);
            Assert.True((m.Success ? m.Groups["t"].Value : null) == TypeNames.TargetTypeName(s), $"input: {Escape(s)}");
        }
    }

    [Fact] // F10：ControlTheme 的 TargetType，跟舊的 [A-Za-z_]\w*$ 逐字相同
    public void TrailingIdentifierMatchesTheOldRegex()
    {
        var old = new Regex(@"[A-Za-z_]\w*$");
        foreach (var s in RandomStrings(10, 20_000, 12, "local:MyButton", "Button"))
        {
            var m = old.Match(s);
            Assert.True((m.Success ? m.Value : null) == TypeNames.TrailingIdentifier(s), $"input: {Escape(s)}");
        }
    }

    [Fact] // F22：壓抑註解，跟舊的 ^\s*xamlcontrast-ignore(?:\s*:\s*(?<reason>.*\S))?\s*$ 逐字相同
    public void IgnoreCommentParserMatchesTheOldRegex()
    {
        var old = new Regex(@"^\s*xamlcontrast-ignore(?:\s*:\s*(?<reason>.*\S))?\s*$");
        foreach (var s in RandomStrings(22, 20_000, 10, "xamlcontrast-ignore", "xamlcontrast-ignore:", "xamlcontrast-ignore : icon"))
        {
            var m = old.Match(s);
            var ok = Auditor.TryParseIgnore(s, out var reason);
            Assert.True(m.Success == ok, $"input: {Escape(s)}");
            if (ok)
                Assert.True((m.Groups["reason"].Success ? m.Groups["reason"].Value : null) == reason, $"input: {Escape(s)}");
        }
    }

    [Fact] // F2：Avalonia 的偽類，跟舊的 :[A-Za-z][\w-]*(?:\([^)]*\))? 的 Replace／IsMatch 逐字相同
    public void PseudoClassStripperMatchesTheOldRegex()
    {
        var old = new Regex(@":[A-Za-z][\w-]*(?:\([^)]*\))?");
        foreach (var s in RandomStrings(2, 20_000, 14, ":pointerover", ":not(:disabled)", "Button:a(", ":nth-child(2)"))
        {
            var (bare, any) = AvaloniaStyles.StripPseudoClasses(s);
            Assert.True(old.Replace(s, "") == bare, $"input: {Escape(s)}");
            Assert.True(old.IsMatch(s) == any, $"input: {Escape(s)}");
        }
    }

    private static string Escape(string s) => Report.ConsoleSafe(s).Replace(" ", "·", StringComparison.Ordinal);

    // ── 成長的次方 ──

    [Fact] // F2：一長串沒收尾的 :a(:a(:a(… —— 舊的正則每一個都掃到字串尾。量到 0.76～0.81；每次都重找 ')'（變異）量到 2.14
    public void UnclosedPseudoClassesAreNotQuadratic()
    {
        var g = Growth.Of(n =>
        {
            var s = "Button" + string.Concat(Enumerable.Repeat(":a(", n));
            return () => AvaloniaStyles.StripPseudoClasses(s);
        }, small: 20_000);
        Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
    }

    [Fact] // F3：九層巢狀、每層十個 ^ —— 舊版展開成十億個選擇器。現在超過上限整條記成讀不懂
    public void NestedCaretListsStopAtTheCap()
    {
        var parents = AvaloniaStyles.Parse("Button", null);
        var tens = string.Join(",", Enumerable.Repeat("^", 10));
        for (var level = 0; level < 9; level++)
        {
            parents = AvaloniaStyles.Parse(tens, parents);
            Assert.InRange(parents.Count, 1, AvaloniaStyles.MaxSubjects);
        }
        Assert.All(parents, p => Assert.False(p.Resolvable));   // 往「不知道」那邊錯，不是挑前幾個
        // 上限以內照常展開
        var two = AvaloniaStyles.Parse("^.a,^.b", AvaloniaStyles.Parse("Button,TextBlock", null));
        Assert.Equal(4, two.Count);
        Assert.All(two, p => Assert.True(p.Resolvable));
    }

    [Theory] // F4、F14、F21：色盤偵測的整份文字掃描。量到 0.6～1.0
    [InlineData("theme")]      // <ResourceDictionary x:Key="Dark"> 一直開不收尾（F4）
    [InlineData("brush")]      // <SolidColorBrush 一直開、沒有 > （F14）
    [InlineData("comment")]    // <!-- 一直開不收尾（F21）
    public void PaletteDetectionOfAnUnclosedTagIsNotQuadratic(string kind)
    {
        var fixtures = new List<Fixture>();
        try
        {
            var g = Growth.Of(n =>
            {
                var piece = kind switch
                {
                    "theme" => """<ResourceDictionary x:Key="Dark"> """,
                    "brush" => """<SolidColorBrush x:Key="k" Color="#FFFFFF" """,
                    _ => "<!-- ",
                };
                var body = (kind == "theme" ? "<ResourceDictionary.ThemeDictionaries>" : "") + string.Concat(Enumerable.Repeat(piece, n));
                var fx = new Fixture()
                    .File("Themes/Dark.xaml", $"""<ResourceDictionary {Wpf}>{body}</ResourceDictionary>""")
                    .File("Themes/Light.xaml", $"""<ResourceDictionary {Wpf}>{body}</ResourceDictionary>""");
                fixtures.Add(fx);
                return () => PaletteDetector.Detect(fx.Root, fx.Scope());
            }, small: 8_000);
            Assert.True(g < Growth.Quadratic - 0.5, $"{kind}: growth {g:0.00}");
        }
        finally { foreach (var f in fixtures) f.Dispose(); }
    }

    [Theory] // F7、F9、F25、F31：轉換器的 C# 分析
    [InlineData("modifiers")]   // 一長串修飾字再宣告（F7）。四種量到 0.55～1.1
    [InlineData("parens")]      // 回傳值包了很多層括號（F9）
    [InlineData("class")]       // class 後面一長串字、沒有 { 也沒有 ;（F25）
    [InlineData("classes")]     // 很多個小的轉換器類別（F31：每一個都從頭數行號）
    public void ConverterAnalysisIsNotQuadratic(string kind)
    {
        var g = Growth.Of(n =>
        {
            var src = kind switch
            {
                "modifiers" => Converter(string.Concat(Enumerable.Repeat("static ", n)) + "readonly SolidColorBrush On = new(Colors.Red);", " => On;"),
                "parens" => Converter("", " => " + new string('(', n) + "Brushes.Red" + new string(')', n) + ";"),
                "class" => "class " + new string('a', n * 4),
                _ => string.Concat(Enumerable.Range(0, n / 10).Select(i => Converter("", " => Brushes.Red;", "C" + i))),
            };
            return () => ConverterIndex.Analyze(src, "C.cs").ToList();
        }, small: kind switch { "modifiers" => 4_000, _ => 40_000 });
        // ⚠ "classes" 原本 small 10_000（1,000 個類別）：小的那一輪只有約 6 ms，macOS 沒有執行緒 CPU、退回牆鐘，
        //   CI 量到 1.54（2026-12-25）。本機同樣用牆鐘：10_000 是 0.90～1.08、40_000 是 0.95～1.01（約 28 ms 對 110 ms），
        //   執行緒 CPU 0.92～1.10。16,000 個類別配置 61 MB，在「不准整理」的 240 MB 額度內
        //   真正的原因是 Growth 在 macOS 讀不到執行緒 CPU（常數寫成 Linux 的），同一跑 class 量到 2.68 —— 已改成讀 macOS 的那個
        Assert.True(g < Growth.Quadratic - 0.5, $"{kind}: growth {g:0.00}");
    }

    private static string Converter(string members, string convert, string name = "C") => $$"""
        public class {{name}} : IValueConverter
        {
            {{members}}
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture){{convert}}
            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
        }

        """;

    [Fact] // F16：回傳路徑有上限，超過就說不出固定顏色（往「看不懂」那邊錯）
    public void AConvertWithTooManyReturnsIsNotRead()
    {
        var body = " { switch (value) { " + string.Concat(Enumerable.Range(0, ConverterIndex.MaxReturns + 1).Select(i => $"case {i}: return Brushes.Red; ")) + "} return Brushes.Blue; }";
        var info = Assert.Single(ConverterIndex.Analyze(Converter("", body), "C.cs"));
        Assert.Null(info.Candidates);
        Assert.Contains($"more than {ConverterIndex.MaxReturns} return", info.NotFixedBecause, StringComparison.Ordinal);
        // 上限以內照常讀得出來
        var few = " { switch (value) { case 1: return Brushes.Red; } return Brushes.Blue; }";
        Assert.NotNull(Assert.Single(ConverterIndex.Analyze(Converter("", few), "C.cs")).Candidates);
    }

    [Fact] // F22：壓抑註解的理由裡一大段空白（舊的正則 .*\S 配 \s*$ 來回試）。量到 0.64～0.65
    public void IgnoreCommentWithLongWhitespaceIsNotQuadratic()
    {
        var g = Growth.Of(n =>
        {
            var s = "xamlcontrast-ignore:" + new string(' ', n) + "a" + new string(' ', n) + "\u00A0!" + new string(' ', n) + "\n\n";
            return () => Auditor.TryParseIgnore(s, out _);
        }, small: 20_000);
        Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
    }

    [Fact] // F10、F11、F12：很長的 TargetType 尾巴接一個不合的字元，三個呼叫點一起跑（樣式索引、WalkStyles）
    public void ALongTargetTypeIsNotQuadratic()
    {
        var fixtures = new List<Fixture>();
        try
        {
            var g = Growth.Of(n =>
            {
                var tt = new string('a', n) + "!";
                var fx = new Fixture().File("Main.xaml", $"""
                    <Window {Wpf}>
                      <Window.Resources>
                        <Style TargetType="{tt}"><Setter Property="Foreground" Value="#000000"/></Style>
                        <Style x:Key="K" TargetType="{tt}"><Setter Property="Foreground" Value="#000000"/></Style>
                      </Window.Resources>
                      <Grid Background="#FFFFFF"><TextBlock Text="x" Foreground="#000000"/></Grid>
                    </Window>
                    """);
                fixtures.Add(fx);
                return () => fx.Run();
            }, small: 20_000);
            Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
            Assert.Equal("Button", TypeNames.TargetTypeName("{x:Type local:Button }"));
            Assert.Equal("Button", TypeNames.TrailingIdentifier("local:Button"));
        }
        finally { foreach (var f in fixtures) f.Dispose(); }
    }

    [Fact] // F29、F30：很多個隱含樣式（每一個的範圍都走一次整棵子樹；每個元素都把同型別的隱含樣式重比一次）。
           // 量到 1.01～1.04；拿掉 ScopeOf 的記憶（變異）量到 1.94
    public void ManyImplicitStylesAreNotQuadratic()
    {
        var fixtures = new List<Fixture>();
        try
        {
            var g = Growth.Of(n =>
            {
                // ⚠ 擁有者不能是根元素（根元素的範圍是整個檔，ScopeOf 不走子樹），所以包一層 StackPanel
                var sb = new StringBuilder($"<Window {Wpf}><StackPanel Background=\"#FFFFFF\"><StackPanel.Resources>");
                for (var i = 0; i < n; i++) sb.Append($"""<Style TargetType="T{i}"><Setter Property="Foreground" Value="#000000"/></Style>""");
                sb.Append("</StackPanel.Resources>");
                for (var i = 0; i < n; i++) sb.Append("<Border/>");   // 讓子樹跟樣式數一起長，稽核本身又不多做事
                for (var i = 0; i < n; i++)
                    sb.Append("""<Grid><Grid.Resources><Style TargetType="TextBlock"><Setter Property="Foreground" Value="#000000"/></Style></Grid.Resources><TextBlock Text="x"/></Grid>""");
                sb.Append("</StackPanel></Window>");
                var fx = new Fixture().File("Main.xaml", sb.ToString());
                fixtures.Add(fx);
                return () => fx.Run();
            }, small: 600);
            Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
        }
        finally { foreach (var f in fixtures) f.Dispose(); }
    }

    [Fact] // F24：BasedOn 一路串下去，每個元素用鏈尾的一個。超過上限的那一段當成找不到的基底（同函式庫的樣式）
    public void ALongBasedOnChainIsNotQuadratic()
    {
        var fixtures = new List<Fixture>();
        try
        {
            var g = Growth.Of(n =>
            {
                var sb = new StringBuilder($"<Window {Wpf}><Window.Resources>");
                sb.Append("""<Style x:Key="S0" TargetType="TextBlock"><Setter Property="Foreground" Value="#000000"/></Style>""");
                for (var i = 1; i < n; i++) sb.Append($"""<Style x:Key="S{i}" TargetType="TextBlock" BasedOn="{"{"}StaticResource S{i - 1}{"}"}"/>""");
                sb.Append("</Window.Resources><StackPanel Background=\"#FFFFFF\">");
                for (var i = 0; i < n; i++) sb.Append($"""<TextBlock Text="x" Style="{"{"}StaticResource S{i}{"}"}"/>""");
                sb.Append("</StackPanel></Window>");
                var fx = new Fixture().File("Main.xaml", sb.ToString());
                fixtures.Add(fx);
                return () => fx.Run();
            }, small: 150);
            Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
        }
        finally { foreach (var f in fixtures) f.Dispose(); }
    }

    [Fact] // F24：上限以內的鏈照常走到底 —— 字色寫在第一層，第 MaxBasedOnDepth 層的使用處照樣評得到
    public void ABasedOnChainWithinTheCapIsStillFollowed()
    {
        var sb = new StringBuilder($"<Window {Wpf}><Window.Resources>");
        sb.Append("""<Style x:Key="S0" TargetType="TextBlock"><Setter Property="Foreground" Value="#EEEEEE"/></Style>""");
        var last = StyleIndex.MaxBasedOnDepth - 1;
        for (var i = 1; i <= last; i++) sb.Append($"""<Style x:Key="S{i}" TargetType="TextBlock" BasedOn="{"{"}StaticResource S{i - 1}{"}"}"/>""");
        sb.Append($"""</Window.Resources><Grid Background="#FFFFFF"><TextBlock Text="x" Style="{"{"}StaticResource S{last}{"}"}"/></Grid></Window>""");
        using var fx = new Fixture().File("Main.xaml", sb.ToString());
        var r = fx.Run();
        Assert.Contains(r.Findings, f => f.Category == Category.Fail);
    }

    [Fact] // F26：MAUI 寫死主題的掃描，同一行重複很多次指派（舊版每一筆都把行首到比對點複製一份）。量到 0.76～0.77
    public void AForcedThemeScanOfALongLineIsNotQuadratic()
    {
        const string M = "http://schemas.microsoft.com/dotnet/2021/maui";
        var fixtures = new List<Fixture>();
        try
        {
            var g = Growth.Of(n =>
            {
                var fx = new Fixture()
                    .File("App.xaml", $"""<Application xmlns="{M}" xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml" x:Class="A.App"/>""")
                    .File("App.xaml.cs", string.Concat(Enumerable.Repeat("UserAppTheme = AppTheme.Dark; ", n)) + "\n");
                fixtures.Add(fx);
                var files = new[] { Path.Combine(fx.Root, "App.xaml") };
                return () => Maui.Context.Build(files);
            }, small: 4_000);
            Assert.True(g < Growth.Quadratic - 0.5, $"growth {g:0.00}");
        }
        finally { foreach (var f in fixtures) f.Dispose(); }
    }

    // ── F34：巢狀深度 ──

    [Fact] // 一萬層巢狀：剖析錯誤（點名那個檔），不是堆疊溢位讓整個行程死掉
    public void APathologicallyNestedFileIsAParseError()
    {
        var deep = new StringBuilder($"<Grid {Wpf}>");
        for (var i = 0; i < 10_000; i++) deep.Append("<Grid>");
        for (var i = 0; i < 10_000; i++) deep.Append("</Grid>");
        deep.Append("</Grid>");
        using var fx = new Fixture().File("Deep.xaml", deep.ToString()).File("Main.xaml", $"""
            <Grid {Wpf} Background="#000000"><TextBlock Foreground="#FFFFFF" Text="ok"/></Grid>
            """);
        Assert.Throws<XmlException>(() => SafeXml.Load(Path.Combine(fx.Root, "Deep.xaml")));
        var r = fx.Run();
        Assert.Contains(r.ParseErrors, e => e.Contains("Deep.xaml", StringComparison.Ordinal));
        Assert.Equal(1, r.Pairs);   // 另一個檔照常稽核
    }

    [Fact] // 上限以內（真實的 XAML 遠低於它）照常讀
    public void NestingWithinTheCapStillLoads()
    {
        var ok = new StringBuilder($"<Grid {Wpf}>");
        for (var i = 0; i < SafeXml.MaxDepth - 2; i++) ok.Append("<Grid>");
        for (var i = 0; i < SafeXml.MaxDepth - 2; i++) ok.Append("</Grid>");
        ok.Append("</Grid>");
        using var fx = new Fixture().File("Ok.xaml", ok.ToString());
        Assert.NotNull(SafeXml.Load(Path.Combine(fx.Root, "Ok.xaml")).Root);
    }

    // ── F1：使用者的 C# 色盤樣式 ──

    [Fact] // ^(\w+\s?)*$ 配一行字母加一個 '!' 是指數時間 —— 現在是設定錯誤（exit 2），不是卡到 CI 逾時
    public void ACatastrophicCsharpPatternIsAConfigError()
    {
        using var fx = CliProjects.Passing()
            .File("Palette.cs", new string('a', 40) + "!\n")
            .File(ToolConfig.FileName, """{ "palette": { "mode": "csharp", "csharpFile": "Palette.cs", "csharpPattern": "^(\\w+\\s?)*$" } }""");
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("csharpPattern", r.Err, StringComparison.Ordinal);
    }

    // ── F5、F36、F37：跳脫 ──

    [Theory] // F5：GitHub 認指令前做的是 TrimStart()（所有空白），不是只有空格與 tab
    [InlineData("\u00A0::warning::x.xaml", "\u00A0:\\u003Awarning::x.xaml")]
    [InlineData("\u3000::error file=a::b", "\u3000:\\u003Aerror file=a::b")]
    [InlineData("\u2003 ::notice::x", "\u2003 :\\u003Anotice::x")]
    public void ConsoleTextEscapesCommandsAfterAnyWhitespace(string input, string expected)
        => Assert.Equal(expected, Report.ConsoleSafe(input));

    [Theory] // F37：HTML 的跳脫也認 BMP 外的格式字元與沒有字形的諺文填充
    [InlineData("tag\U000E0041", "tag\\U000E0041")]
    [InlineData("a\u3164b", "a\\u3164b")]
    [InlineData("a\u115Fb\uFFA0", "a\\u115Fb\\uFFA0")]
    [InlineData("Ev\u202Eil<b>", "Ev\\u202Eil&lt;b&gt;")]
    public void HtmlEscapesInvisibleCharacters(string input, string expected)
    {
        var h = Report.H(input);
        Assert.Equal(expected, h);
        foreach (var bad in new[] { "\U000E0041", "\u3164", "\u115F", "\uFFA0", "\u202E" })
            Assert.DoesNotContain(bad, h, StringComparison.Ordinal);
    }

    [Theory] // F36：SARIF 純文字訊息的 [文字](目標) 是連結；字面的 [ ] \ 要跳脫，看不見的字元寫出來
    [InlineData("[click](https://example.com)", "\\[click\\](https://example.com)")]
    [InlineData("a\\b", "a\\\\b")]
    [InlineData("Ev\u202Eil", "Ev\\u202Eil")]
    [InlineData("TextBlock⊕Style[implicit TextBlock]/base", "TextBlock⊕Style\\[implicit TextBlock\\]/base")]
    public void SarifTextEscapesLinksAndInvisibleCharacters(string input, string expected)
        => Assert.Equal(expected, Report.SarifText(input));

    [Fact] // F36：走一趟 ToSarif —— 掃描來的元素標籤（帶 [ ]）在訊息裡是跳脫過的
    public void SarifMessagesCarryEscapedScannedText()
    {
        using var fx = new Fixture().File("Main.xaml", $"""
            <Window {Wpf}>
              <Window.Resources><Style TargetType="TextBlock"><Setter Property="Foreground" Value="#EEEEEE"/></Style></Window.Resources>
              <Grid Background="#FFFFFF"><TextBlock Text="x"/></Grid>
            </Window>
            """);
        var sarif = Report.ToSarif(fx.Run(), "0.0.0-test");
        Assert.Contains("\\\\[implicit TextBlock\\\\]", sarif, StringComparison.Ordinal);   // JSON 裡的 \[ 是 \\[
    }

    // ── F6、F20、F33、F8：連結 ──

    [Fact] // F20：掃描根目錄自己是連結 → exit 2，不跟過去
    public void ARootThatIsALinkIsRefused()
    {
        using var target = CliProjects.Failing();
        using var holder = new Fixture();
        var link = Path.Combine(holder.Root, "root");
        LinkEnumerationTests.Link(link, target.Root);
        try
        {
            var r = Cli.Run(link);
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains("symbolic link or junction", r.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // F6：報告的落點穿過連結 → exit 2，不跟著連結去覆寫別的地方
    public void AReportWrittenThroughALinkIsRefused()
    {
        using var fx = CliProjects.Passing();
        using var elsewhere = new Fixture();
        using var cwd = new Fixture();
        var link = Path.Combine(cwd.Root, "out");
        LinkEnumerationTests.Link(link, elsewhere.Root);
        try
        {
            var r = Cli.RunIn(cwd.Root, fx.Root, "--json", "out/report.json");
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains("symbolic link or junction", r.Err, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(elsewhere.Root, "report.json")));
            // 對照：同一個 cwd 底下的真資料夾照寫
            Directory.CreateDirectory(Path.Combine(cwd.Root, "real"));
            var ok = Cli.RunIn(cwd.Root, fx.Root, "--json", "real/report.json");
            Assert.True(ok.Exit == 0, ok.ToString());
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // F8、F20：設定檔指名的色盤檔穿過連結 → 設定錯誤
    public void APaletteFileThroughALinkIsAConfigError()
    {
        using var outside = new Fixture()
            .File("A.xaml", $"""<ResourceDictionary {Wpf}><SolidColorBrush x:Key="Fg" Color="#FFFFFF"/></ResourceDictionary>""")
            .File("B.xaml", $"""<ResourceDictionary {Wpf}><SolidColorBrush x:Key="Fg" Color="#000000"/></ResourceDictionary>""");
        using var fx = CliProjects.Passing()
            .File(ToolConfig.FileName, """{ "palette": { "mode": "pair", "darkFile": "Colors/A.xaml", "lightFile": "Colors/B.xaml" } }""");
        var link = Path.Combine(fx.Root, "Colors");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.Run(fx.Root);
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains("symbolic link or junction", r.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // 提交後的審查：根目錄是 checkout 的子資料夾、設定檔寫 ../ 指到根目錄外面 —— 那一段還在目前目錄底下，
           // 穿過連結一樣是設定錯誤（第一版只查根目錄底下那一段，這裡直接放行）
    public void APaletteFileOutsideTheRootButUnderTheWorkingDirectoryIsCheckedToo()
    {
        using var outside = new Fixture()
            .File("A.xaml", $"""<ResourceDictionary {Wpf}><SolidColorBrush x:Key="Fg" Color="#FFFFFF"/></ResourceDictionary>""")
            .File("B.xaml", $"""<ResourceDictionary {Wpf}><SolidColorBrush x:Key="Fg" Color="#000000"/></ResourceDictionary>""");
        using var checkout = new Fixture()
            .File("app/Main.xaml", """
                <Grid Background="#000000">
                  <TextBlock Foreground="#FFFFFF" Text="21:1"/>
                </Grid>
                """)
            .File("app/" + ToolConfig.FileName, """{ "palette": { "mode": "pair", "darkFile": "../Colors/A.xaml", "lightFile": "../Colors/B.xaml" } }""");
        var link = Path.Combine(checkout.Root, "Colors");
        LinkEnumerationTests.Link(link, outside.Root);
        try
        {
            var r = Cli.RunIn(checkout.Root, "app");
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains("symbolic link or junction", r.Err, StringComparison.Ordinal);
            // 第二輪審查：目前目錄就是 app、根目錄是「.」—— 那個檔在根目錄與目前目錄**都**外面，第二版照樣放行
            var inside = Cli.RunIn(Path.Combine(checkout.Root, "app"), ".");
            Assert.True(inside.Exit == 2, inside.ToString());
            Assert.Contains("symbolic link or junction", inside.Err, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }

    [Fact] // 提交後的審查：單行時限擋不住「每一行都跑得久」—— 整個檔另有一個總時限，超過是設定錯誤
    public void ACsharpPatternHasABudgetForTheWholeFile()
    {
        using var fx = new Fixture().File("Theme.cs", """
            ("Bg", "#111111", "#FAFAFA"),
            ("Fg", "#FAFAFA", "#111111"),
            """);
        var file = Path.Combine(fx.Root, "Theme.cs");
        var pattern = new Regex("""\("(?<k>\w+)", "(?<d>#\w+)", "(?<l>#\w+)"\)""", RegexOptions.None, PaletteDetector.CsharpPatternTimeout);
        Assert.Equal(2, PaletteDetector.ParseCsPalette(file, pattern).Count);
        var e = Assert.Throws<ConfigException>(() => PaletteDetector.ParseCsPalette(file, pattern, TimeSpan.FromTicks(-1)));
        Assert.Contains("as a whole", e.Message, StringComparison.Ordinal);
    }

    [SymlinkFact] // F33：旁邊那份設定檔是符號連結 → exit 2，不讀連結指到的檔
    public void AConfigFileThatIsALinkIsRefused()
    {
        using var outside = new Fixture().File("secret.json", """{ "topSecretKey": 1 }""");
        using var fx = CliProjects.Passing();
        File.CreateSymbolicLink(Path.Combine(fx.Root, ToolConfig.FileName), Path.Combine(outside.Root, "secret.json"));
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("symbolic link", r.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("topSecretKey", r.Out + r.Err, StringComparison.Ordinal);
    }
}

/// <summary>
/// 要建檔案的符號連結的 Fact。Windows 沒開開發人員模式（也不是系統管理員）時建不起來 —— 那時在結果裡顯示「略過」
/// 並附理由，而不是 return 之後算成通過（同 <see cref="WindowsOnlyFactAttribute"/> 的理由）。目錄的連結用
/// junction（<see cref="LinkEnumerationTests"/>），檔案沒有 junction 可用。
/// </summary>
public sealed class SymlinkFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> CanCreate = new(() =>
    {
        var dir = Path.Combine(Path.GetTempPath(), "xc-symlink-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var target = Path.Combine(dir, "t");
            File.WriteAllText(target, "");
            File.CreateSymbolicLink(Path.Combine(dir, "l"), target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { try { Directory.Delete(dir, true); } catch { } }
    });

    public SymlinkFactAttribute()
    {
        if (!CanCreate.Value) Skip = "cannot create a file symbolic link on this machine (Windows without Developer Mode)";
    }
}
