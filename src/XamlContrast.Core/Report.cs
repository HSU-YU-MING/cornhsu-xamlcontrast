using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace XamlContrast.Core;

/// <summary>
/// 只有 CLI 執行時才知道的事：工具版本、這次的退出碼、實際生效的 gate、--baseline 的逐筆判定。
/// 函式庫呼叫端可以不給 —— toolVersion／exitCode 輸出 null，gate 取 <see cref="AuditResult.Config"/> 的值，baseline 全 null。
/// </summary>
public sealed record ReportContext
{
    public string? ToolVersion { get; init; }
    /// <summary>稽核的判定（0／1／3）。之後寫輸出檔失敗的 exit 2 不在這裡 —— 那時這份 JSON 已經寫出去了。</summary>
    public int? ExitCode { get; init; }
    public string? FailOn { get; init; }
    public double? MinCoverage { get; init; }
    public bool? StrictPalette { get; init; }
    /// <summary>--fail-on-new-unresolved 或 config 的 failOnNewUnresolved（1.3）；null = 取 config 的值。</summary>
    public bool? FailOnNewUnresolved { get; init; }
    public IReadOnlyDictionary<Finding, string>? BaselineStatus { get; init; }
    /// <summary>--baseline 而且 baseline 有 unresolved 段時（1.3），每一處 unresolved 的判定：known／new／worsened。</summary>
    public IReadOnlyDictionary<UnresolvedSite, string>? UnresolvedBaselineStatus { get; init; }
}

/// <summary>
/// 輸出合約（規劃書 4.5）。JSON 分兩層：summary 讓退化資訊機器可讀
/// （CI 只消費 findings 的話，「退化要用喊的」等於不存在），findings 是逐筆結果。
/// 文案一律英文 —— JSON 的 category 是給 CI 腳本 match 的。HTML 報告在 Report.Html.cs。
/// </summary>
public static partial class Report
{
    public static string CategoryLabel(Category c) => c switch
    {
        Category.Ok => "ok",
        Category.Warn => "warn",
        Category.Fail => "fail",
        _ => "decorative",
    };

    public static string SymmetryLabel(Symmetry s) => s switch
    {
        Symmetry.BothLow => "both-low",
        Symmetry.DarkFails => "dark-fails",
        Symmetry.LightFails => "light-fails",
        Symmetry.SingleTheme => "single-theme",
        _ => "n/a",
    };

    /// <summary>unresolved 原因的對外名稱。「可補救 / 硬邊界」的區分是這個欄位的重點：
    /// 使用者要知道的不是「漏了 1373 組」，是「其中 1295 組只要宣告根背景就會回來」。</summary>
    public static string ReasonLabel(UnresolvedReason r) => r switch
    {
        UnresolvedReason.NoAncestorBackground => "no-ancestor-background",
        UnresolvedReason.BoundOrGradient => "bound-or-gradient",
        UnresolvedReason.UnknownPaletteKey => "unknown-palette-key",
        UnresolvedReason.SameBrushPair => "same-brush-pair",
        UnresolvedReason.OverSiblingContent => "over-sibling-content",
        UnresolvedReason.InStyleTemplate => "in-style-template",
        UnresolvedReason.UnknownStyleKey => "unknown-style-key",
        UnresolvedReason.TemplatePainted => "template-painted",
        UnresolvedReason.InheritedForeground => "inherited-foreground",
        UnresolvedReason.ContentStyleTrigger => "content-style-trigger",
        UnresolvedReason.BoundContent => "bound-content",
        UnresolvedReason.AvaloniaSelector => "avalonia-selector",
        UnresolvedReason.TooManyStates => "too-many-states",
        _ => "translucent-uncomposited",
    };

    private static IEnumerable<KeyValuePair<UnresolvedReason, int>> Reasons(AuditResult r)
        => r.UnresolvedBy.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value);

    private static IEnumerable<KeyValuePair<string, int>> TopUnknownKeys(AuditResult r, int take = 5)
        => r.UnresolvedSites.Where(s => s.Reason == UnresolvedReason.UnknownPaletteKey)
            .GroupBy(s => s.Value)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(take);

    /// <summary>覆蓋率不足而失敗時附的求救指引;沒有可行動的建議時回 null。
    ///
    /// 為什麼印在退出訊息旁而不是只寫在 README:主題函式庫的使用者(MahApps 等)照
    /// README 的第一條指令跑,就是撞在這個退出碼上(NETworkManager 實測 8.8%)。
    /// 解法只有一行 config,但它住在 README 深處 —— 而使用者不會回頭讀 README,
    /// 他會把工具判定成「不支援我的專案」然後關掉。求救訊號要出現在人求救的那一刻。
    ///
    /// 只在「底下沒有底」過半時印 —— no-ancestor-background，加上半透明的一層疊不到東西的
    /// translucent-uncomposited（1.0，決策檔 L2：rootBackground 給那一層一個可以疊的底；Style 定義處的透明底不算，
    /// 那裡根本沒有祖先）。否則是雜訊:bound-or-gradient 佔大宗
    /// 代表那是靜態分析的硬邊界,rootBackground 救不了(見 ROADMAP 的 Roslyn 決策)。
    /// 已經設了 rootBackground 還不夠的人不需要再被叫去設一次。</summary>
    public static string? CoverageHint(AuditResult r, Lang? lang = null)
    {
        var L = lang ?? Lang.En;
        if (r.Config.RootBackground is not null || r.Unresolved == 0) return null;
        var noBg = r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.NoAncestorBackground);
        var overNothing = r.TranslucentOverNothing;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        // ⚠ 這幾段**一段一句 `L.Note`，不是一行一句**。英文是手工折行的，折點落在句子中間
        //   （「…so there is nothing for static analysis to read, and」），一行一條表的話每一條
        //   都是半句話，翻出來的中文會散掉。整段一條，中文自己折。
        // ⚠ 換行寫死 `\n` 不用 `AppendLine`：`AppendLine` 在 Windows 給 CRLF、Linux 給 LF，
        //   而表是拿整段比對的 —— 兩個平台的英文會長得不一樣，其中一邊永遠對不上。
        //   主控台兩種換行都照印（`TheHintHasNoCarriageReturns` 釘住這條）。
        // ⚠ 設定檔那一行（`{ "rootBackground": … }`）刻意不翻：那是要照抄的 JSON。

        // 另一種形狀（1.5，Bloxstrap 實測）：unresolved 幾乎都是 unknown-palette-key，而那些鍵是主題函式庫的。
        // 這種專案直接用函式庫的鍵、自己一個都沒抄，所以 rootBackground 救不了（它只補視窗底色那一層）——
        // 原本這裡什麼都不印，使用者只看到「0 組配對、exit 3」而不知道為什麼，也不知道還有沒有救。
        var unknownKeys = r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.UnknownPaletteKey);
        if (r.ThemeLibraries.Count > 0 && unknownKeys * 2 >= r.Unresolved && unknownKeys > noBg + overNothing)
        {
            var keyLib = string.Join(" and ", r.ThemeLibraries);
            sb.Append(L.Note(string.Create(inv,
                $"  hint: {unknownKeys} of them are 'unknown-palette-key' — this project uses\n" +
                $"        {keyLib}'s keys directly, and those brushes are defined inside the NuGet\n" +
                $"        package, not here — so there is nothing for static analysis to read, and\n" +
                $"        rootBackground won't recover them (it only supplies the window background).\n" +
                $"        The honest options are to declare the keys you care about in your own theme files\n" +
                $"        (which is what most apps on these libraries already do), or to accept that this\n" +
                $"        project isn't statically auditable yet — exit 3 says exactly that, and it is not a pass.")));
            return sb.ToString();
        }

        // 門檻：rootBackground 補得回來的那一類要是**單一最大原因**，而且不是零星幾筆。
        // ⚠ 1.5 之前是「過半」，而實測（Bloxstrap）原因分散時就什麼都不印：
        //   no-ancestor-background 54、unknown-palette-key 37、bound-or-gradient 27 —— 一個都不過半，
        //   於是使用者只看到「0 組配對、exit 3」，沒有任何下一步。而那個專案照提示設一行 rootBackground
        //   就從 0 組配對變成 55 組、覆蓋率 46.2%。
        //   「rootBackground 幫不上忙」才是不印的理由（硬邊界佔大宗那條測試顧的就是這個），
        //   不是「它只能幫一半」。
        var fixable = noBg + overNothing;
        var otherCauses = r.UnresolvedBy
            .Where(kv => kv.Key is not (UnresolvedReason.NoAncestorBackground or UnresolvedReason.TranslucentUncomposited))
            .Select(kv => kv.Value).DefaultIfEmpty(0).Max();
        if (fixable == 0 || fixable < otherCauses || fixable * 4 < r.Unresolved) return null;
        // 原因代號（`no-ancestor-background` 這些）不翻 —— 它們是識別字，JSON 裡也是這個值
        var counts = overNothing == 0
            ? L.Note(string.Create(inv, $"{noBg} of them are 'no-ancestor-background'"))
            : L.Note(string.Create(inv, $"{noBg + overNothing} of them have nothing underneath " +
                                 $"({noBg} 'no-ancestor-background', {overNothing} 'translucent-uncomposited')"));

        // ⚠ 這裡原本只講第三方主題函式庫,把用 WPF 內建 Fluent 主題(ThemeMode)的人送去找
        //    「自己主題檔裡的鍵」—— 而那種專案的色票在框架裡,沒有那個鍵可以指。
        //    自家的 Cornea 就是這樣:5 個 XAML、0 組配對,提示叫他去設 MahApps 的鍵。
        //    錯方向的提示比沒有提示更糟:人會以為試過了、沒用。
        if (r.ThemeMode is { } themeMode)
        {
            sb.Append(L.Note(string.Create(inv,
                $"  hint: {counts} — this project sets WPF's own\n" +
                $"        {ThemeModeLabel(themeMode)} (the built-in Fluent theme, .NET 9+), so the brushes that paint\n" +
                $"        your windows live in the framework, not in this repo: there is no key of yours for\n" +
                $"        rootBackground to name, and nothing here for static analysis to read.\n" +
                $"        To get your own text measured, give rootBackground the window colour you actually\n" +
                $"        render, as a literal, and run once per theme (one config each):")));
            sb.Append('\n');
            sb.Append("""          { "rootBackground": "#FFFFFF" }""");
            sb.Append('\n');
            sb.Append(L.Note("        Inheriting a framework theme is a reasonable choice — it just is not evidence."));
            return sb.ToString();
        }

        // 1.5：偵測到是哪一個主題函式庫就說那一個，而且只在「這個專案的色盤真的有那個鍵」時叫人去設它。
        // ⚠ 這是 1.4.2 那個教訓的同一層：原本一律印 MahApps 的鍵當範例，用 WPF-UI 或 HandyControl 的人
        //   照做就是 exit 2（rootBackground 的鍵在色盤裡解析不出來）—— 錯方向的提示比沒有提示更糟。
        if (r.ThemeLibraries.Count > 0)
        {
            // 專案同時用兩個函式庫時兩個都說（實測 MaaAssistantArknights）—— 說一個就是在挑,而挑錯會讓人
            // 去設一個救不了他的鍵。底色鍵就依序找第一個「這個專案的色盤真的有」的
            var lib = string.Join(" and ", r.ThemeLibraries);
            sb.Append(L.Note(string.Create(inv,
                $"  hint: {counts} — this project merges {lib}'s theme\n" +
                $"        dictionaries, and the implicit style that paints your windows lives inside that\n" +
                $"        NuGet package (compiled into the assembly), invisible to static analysis.")));
            sb.Append('\n');
            if (r.ThemeLibraries.Select(l => ThemeLibraries.BackgroundKeyIn(l, r.Detection.Palette))
                    .FirstOrDefault(k => k is not null) is { } key)
            {
                // ⚠ 那個鍵可能是工具自己補的（WPF-UI 的內建色票,見 WpfUiTheme）——
                //   說成「你的主題檔有宣告」就是假話。那一行設定照樣有效,但要說清楚值從哪來
                sb.Append(r.Detection.FrameworkKeys.Contains(key)
                    ? L.Note("        Its window background key resolves here from the library defaults this tool ships\n" +
                             "        (your repo doesn't declare it), so one line in xamlcontrast.config.json is enough:")
                    : L.Note("        Your own theme files do declare its window background key, so one line in\n" +
                             "        xamlcontrast.config.json is enough:"));
                sb.Append('\n');
                sb.Append(string.Create(inv, $$"""          { "rootBackground": "{{key}}" }"""));
                sb.Append('\n');
                sb.Append(L.Note("        Measured on a public MahApps app: 135 pairs at 9.4% coverage -> 1161 at 83.5%."));
            }
            else
            {
                var keys = string.Join(" / ", r.ThemeLibraries.SelectMany(ThemeLibraries.BackgroundKeysOf));
                sb.Append(L.Note(string.Create(inv,
                    $"        Your repo declares none of its background keys ({keys}),\n" +
                    $"        so they only exist inside the package. Give rootBackground the window colour you\n" +
                    $"        actually render, as a literal, and run once per theme (one config each):")));
                sb.Append('\n');
                sb.Append("""          { "rootBackground": "#FFFFFF" }""");
                sb.Append('\n');
                sb.Append(L.Note("        A key the palette doesn't have is a usage error (exit 2), not a shortcut."));
            }
            return sb.ToString();
        }

        sb.Append(L.Note(string.Create(inv,
            $"  hint: {counts} — typical of an app built on a theme\n" +
            $"        library (MahApps, HandyControl, MaterialDesign, WPF-UI...), where the implicit style\n" +
            $"        that paints your windows lives inside the NuGet package, invisible to static analysis.\n" +
            $"        Declare your window background key once in xamlcontrast.config.json:")));
        sb.Append('\n');
        sb.Append("""          { "rootBackground": "YourWindowBackgroundKey" }""");
        sb.Append('\n');
        sb.Append(L.Note("        Use a key from your own theme files. Measured on NETworkManager: 9.4% -> 83.5%."));
        return sb.ToString();
    }

    /// <summary>--show-unresolved：逐筆列出無法解析的位置。分開一個區塊而不是混進
    /// findings —— 它們不是「問題」,是「工具沒看到的地方」,混在一起會稀釋兩者。</summary>
    public static string UnresolvedList(AuditResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine();
        SafeLine(sb, $"===== unresolved ({r.UnresolvedSites.Count}) =====");
        foreach (var s in r.UnresolvedSites
                     .OrderBy(s => s.Reason).ThenBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Line))
            SafeLine(sb, $"{s.File + ":" + s.Line,-42} {ReasonLabel(s.Reason),-26} {s.Value}");
        return sb.ToString();
    }

    /// <summary>
    /// console 輸出的一行：控制字元換成看得見的跳脫（\n、\r、\u001B…）。console 是 workflow command 的通道 ——
    /// GitHub 的 runner 把以 :: 開頭的行當成指令，被稽核的 XAML 裡一個 &amp;#10;（鍵名、元素名、檔名、值）就能讓後面的內容
    /// 落在行首（審查 1.0 最終驗證 S2，0.6.1 就有）。與 Markdown 的 Esc 同一個立場：報告裡的文字只能是資料。
    /// 定位字元保留（不換行，排版用得到）。
    /// </summary>
    /// <summary>
    /// 提示裡要怎麼稱呼這個 <c>ThemeMode</c>。
    ///
    /// <para>⚠ 這個值來自<b>被掃描專案的 XAML</b>,是不可信輸入 —— 而這段文字會印進 CI 日誌。
    /// 帶換行的值可以偽造 GitHub Actions 的 workflow 指令(<c>::error::</c>、<c>::add-mask::</c> 之類),
    /// 而這支工具的使用情境正好包含「掃別人的專案」與「掃 PR 帶進來的程式碼」。</para>
    ///
    /// <para>所以只認 WPF 真的支援的那幾個值,其餘一律**不把原字串印出來** ——
    /// 使用者需要的資訊是「你用了 ThemeMode」,不是「你那個字串長什麼樣」。
    /// 外面再包一層 <see cref="ConsoleSafe"/> 當保險(白名單已經夠了,但這條路徑不值得賭)。</para>
    ///
    /// <para>2026-11-13:1.4.2 漏了這一道,原本是直接把值內插進去。</para>
    /// </summary>
    private static string ThemeModeLabel(string value) =>
        value is "System" or "Light" or "Dark" or "None"
            ? ConsoleSafe($"ThemeMode=\"{value}\"")
            : "a ThemeMode";

    /// <summary>
    /// 印到 console（CI 日誌、MSBuild、job summary）的不可信文字：
    /// <list type="bullet">
    /// <item>控制字元與換行寫成 <c>\uXXXX</c>／<c>\n</c> —— 夾一個換行就能在下一行偽造 workflow 指令或 MSBuild 診斷；</item>
    /// <item>**看不見的格式字元**也寫成 <c>\uXXXX</c>（2.5）：雙向控制（U+202E…）會把日誌裡的檔名與比值倒過來顯示，
    ///   零寬字元夾在 <c>##</c> 與 <c>vso[</c> 中間可以躲過比對（同 XamlA11y 的 <c>Text.Safe</c>）；</item>
    /// <item><c>##</c> 拆成 <c>#\u0023</c>（2.5）：Azure Pipelines 的 <c>##vso[…]</c> 與 <c>##[…]</c> 不限行首；</item>
    /// <item>開頭（可以有空白）的 <c>::</c> 拆成 <c>:\u003A</c>（2.5）：GitHub Actions 的 workflow 指令。舊版只擋換行，
    ///   而 fail 列以檔名開頭 —— Linux 上叫 <c>::warning::x.xaml</c> 的檔就是一條指令（2026-12-24 稽核）。</item>
    /// </list>
    /// ⚠ 這支只做跳脫，不改其他字：一般的中文、emoji、全形標點原樣輸出。
    /// </summary>
    public static string ConsoleSafe(string s)
    {
        if (!NeedsEscaping(s) && !s.Contains("##", StringComparison.Ordinal) && !StartsWithCommand(s)) return s;
        var sb = new StringBuilder(s.Length + 8);
        foreach (var r in s.EnumerateRunes())
            sb.Append(r.Value switch
            {
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\t",
                _ when Invisible(r) => Escaped(r),
                _ => r.ToString(),
            });
        var safe = sb.ToString().Replace("##", "#\\u0023", StringComparison.Ordinal);
        if (StartsWithCommand(safe))
        {
            var at = safe.IndexOf(':', StringComparison.Ordinal);
            safe = string.Concat(safe.AsSpan(0, at + 1), "\\u003A", safe.AsSpan(at + 2));
        }
        return safe;
    }

    // ⚠ 修剪的是**所有**空白（char.IsWhiteSpace），不是只有空格與 tab（2026-12-25 資安掃描）：GitHub runner 認指令前
    //   做的是不帶參數的 TrimStart()，U+00A0、U+3000 之類的空白分隔字元在 Invisible 眼裡是看得見的字，照樣印出來 ——
    //   以 U+00A0 開頭的檔名就會在行首變成一條指令。兩邊要用同一個定義。
    private static bool StartsWithCommand(string s) => s.TrimStart().StartsWith("::", StringComparison.Ordinal);

    /// <summary>控制字元（tab 除外）、格式字元（雙向控制、零寬、軟連字號、標籤字元）、行分隔、沒有字形的諺文填充。</summary>
    private static bool Invisible(Rune r) =>
        (Rune.IsControl(r) && r.Value != '\t')
        || Rune.GetUnicodeCategory(r) == System.Globalization.UnicodeCategory.Format
        || r.Value is 0x0085 or 0x2028 or 0x2029 or 0x115F or 0x1160 or 0x3164 or 0xFFA0;

    private static bool NeedsEscaping(string s)
    {
        foreach (var r in s.EnumerateRunes())
            if (Invisible(r)) return true;
        return false;
    }

    private static string Escaped(Rune r) => r.IsBmp ? $"\\u{r.Value:X4}" : $"\\U{r.Value:X8}";

    private static void SafeLine(StringBuilder sb, string line) => sb.AppendLine(ConsoleSafe(line));

    internal static string ModeLabel(PaletteMode m) => m switch
    {
        PaletteMode.Pair => "pair",
        PaletteMode.CSharp => "csharp",
        PaletteMode.Single => "single",
        _ => "none",
    };

    // SARIF 省略 null（SARIF 的慣例，消費端是 GitHub code scanning）
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // --json 從 schemaVersion 6 起每個欄位一律輸出，沒有值的是 null —— 消費端不必分辨「省略」與「null」
    private static readonly JsonSerializerOptions ReportJsonOpts = new() { WriteIndented = true };

    /// <summary>JSON 報告的格式版本。1.0 凍結在 6：1.x 只新增欄位、不改名不刪除，新增不遞增這個數字
    /// （消費端必須忽略不認得的欄位）；破壞性的改變才遞增，而且只在主版本。形狀見 docs/report.schema.json。</summary>
    public const int JsonSchemaVersion = 6;

    internal static string ThemeLabel(ThemeSide s) => s == ThemeSide.Dark ? "dark" : "light";

    /// <summary>一個主題那一欄：有值印「4.5:1」（width 是數字的欄寬），那個主題下不存在的配對印「n/a (dark theme only)」——
    /// 不印一個不存在的主題的比值（審查 1.0 B3）。</summary>
    private static string RatioCell(Finding f, ThemeSide side, int width = 0)
        => f.RatioIn(side) is { } v
            ? string.Create(CultureInfo.InvariantCulture, $"{v.ToString(CultureInfo.InvariantCulture).PadLeft(width)}:1")
            : $"n/a ({ThemeLabel(f.Theme!.Value)} theme only)";

    /// <summary>SARIF 訊息的比值：兩個主題「X:1 dark / Y:1 light」；只存在於一個主題「X:1 (dark theme only)」。</summary>
    private static string RatioPhrase(Finding f) => f.Theme is { } t
        ? string.Create(CultureInfo.InvariantCulture, $"{f.RatioIn(t)}:1 ({ThemeLabel(t)} theme only)")
        : string.Create(CultureInfo.InvariantCulture, $"{f.RatioDark}:1 dark / {f.RatioLight}:1 light");

    /// <summary>findings[].colors 的一個主題：{ fg, bg }；那個主題下不存在的配對（或函式庫呼叫端沒給顏色）是 null。</summary>
    private static object? ColorsJson(Finding f, ThemeSide side)
        => f.ColorsIn(side) is { } c ? new { fg = c.Fg, bg = c.Bg } : null;

    public static string ToJson(AuditResult r, ReportContext? context = null)
    {
        var ctx = context ?? new ReportContext();
        var payload = new
        {
            // JSON 消費端要能偵測格式演進
            // 2：ok/decorative 的 findings 不再輸出 symmetry（該維度只在沒過的配對上有意義）
            // 3：summary 新增 unresolvedBy（unresolved 的原因細目）
            // 4：summary 新增 coverage（解析成功的配對佔看到的比例）
            // 5：summary 新增 unknownKeys；頂層新增 unresolved 陣列（逐筆位置）
            // 6（1.0 凍結）：每個欄位一律輸出（null／[]／{}）；頂層 unresolved → unresolvedSites、新增 toolVersion／exitCode；
            //    summary 新增 failOn／minCoverage／strictPalette／invalidIgnoreCount、拿掉 paletteSource；
            //    findings 的 largeText → isLargeText、fontSize 改成數字、新增 theme／baseline
            schemaVersion = JsonSchemaVersion,
            toolVersion = ctx.ToolVersion,
            exitCode = ctx.ExitCode,
            summary = new
            {
                paletteMode = ModeLabel(r.Detection.Mode),
                // 色盤偵測退化（退回寫死色碼、或深淺分不出來）要機器可讀 —— 只看 paletteMode 分不出「明選 none」與「找不到」
                paletteDegraded = r.Detection.IsDegraded,
                paletteDetail = r.Detection.Description,
                paletteKeys = r.Detection.Palette.Count,
                singleTheme = r.Detection.Palette.IsSingleTheme,
                configLoaded = r.Config.SourcePath is not null,
                thresholds = new
                {
                    normalText = r.Config.Thresholds.NormalText,
                    largeText = r.Config.Thresholds.LargeText,
                    failFactor = r.Config.Thresholds.FailFactor,
                },
                // 這份結果是用哪把尺量的：預設 gate 在 1.0 改成 warn，只看 counts 分不出這次 warn 擋不擋
                failOn = ctx.FailOn ?? r.Config.FailOn,
                minCoverage = ctx.MinCoverage ?? r.Config.MinCoverage,
                strictPalette = ctx.StrictPalette ?? r.Config.StrictPalette,
                // 1.3：--baseline 模式下多出來的 unresolved 擋不擋（沒有 --baseline 時照樣記設定值，但不作用）
                failOnNewUnresolved = ctx.FailOnNewUnresolved ?? r.Config.FailOnNewUnresolved,
                files = r.FileCount,
                pairs = r.Pairs,
                // 覆蓋率是「這份結果代不代表專案」的關鍵數字 —— 只給 pairs 的話，
                // 消費端無從分辨「全綠」是掃得乾淨還是根本沒掃到
                coverage = r.CoveragePercent,
                unresolved = r.Unresolved,
                // 細目讓「漏了多少」變成「該修哪裡」—— 只有總數的話，
                // 使用者看不出其中絕大多數可能是同一個可補救的原因
                unresolvedBy = Reasons(r).ToDictionary(kv => ReasonLabel(kv.Key), kv => kv.Value),
                // 每個 unknown key 都是死引用、打字錯誤、或偵測漏掉的色盤檔 —— 全量點名
                unknownKeys = r.UnresolvedSites.Where(s => s.Reason == UnresolvedReason.UnknownPaletteKey)
                    .GroupBy(s => s.Value).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count()),
                skipped = r.Skipped,
                deadForeground = r.DeadForeground,
                disabledExempt = r.DisabledExempt,
                // 1.2：經轉換器的候選色評出來的配對數（config 的 converters.constantBrushes；沒打開是 0）。
                // 讓「覆蓋率變高了」看得出來是哪裡來的：這些配對以前是 bound-or-gradient
                converterPairs = r.ConverterPairs,
                // 1.4：非文字對比評出來的配對數（config 的 nonText.uiComponents；沒打開是 0）
                uiComponentPairs = r.UiComponentPairs,
                parseErrors = r.ParseErrors.Count,
                parseErrorFiles = r.ParseErrors,
                // 與 parseErrors／parseErrorFiles 同一個樣子：計數＋清單
                auditedDialect = r.AuditedDialect,
                nonWpfFiles = r.NonWpfFiles.Count,
                nonWpfFileList = r.NonWpfFiles,
                suppressed = r.Suppressed,
                // 1.5：VisualStateManager 的狀態顏色 —— 明文盲區的計數器。
                // ⚠ 刻意不進 pairs／unresolved／coverage：那會讓每個用 VSM 的專案覆蓋率無聲下降
                // （覆蓋率是 exit 3 的門），而換到的資訊是零。逐筆位置在 stateColorSites
                stateColors = r.StateColors.Count,
                // 與 parseErrors／parseErrorFiles 同一個樣子：計數＋清單
                invalidIgnoreCount = r.InvalidIgnores.Count,
                invalidIgnores = r.InvalidIgnores,
                counts = new
                {
                    fail = r.CountOf(Category.Fail),
                    warn = r.CountOf(Category.Warn),
                    ok = r.CountOf(Category.Ok),
                    decorative = r.CountOf(Category.Decorative),
                },
            },
            // 逐筆的「工具沒看到的地方」—— 與 findings 分開:它們不是問題,是盲區地圖
            // （6 改名：舊名與 summary.unresolved 同名，一個是計數一個是陣列）
            unresolvedSites = r.UnresolvedSites.Select(s => new
            {
                file = s.File,
                line = s.Line,
                reason = ReasonLabel(s.Reason),
                value = s.Value,
                // 1.3：跟 baseline 的 unresolved 段比的結果（known／new／worsened）；沒有比（沒有 --baseline、baseline 沒有這一段）是 null
                baseline = ctx.UnresolvedBaselineStatus is { } us && us.TryGetValue(s, out var ub) ? ub : null,
            }),
            // 1.5：VisualStateManager 的狀態顏色，逐筆。跟 unresolvedSites 一樣是盲區地圖，
            // 但分開一個陣列：unresolved 是「本來要評、解不出來」，這些是「整個狀態不在稽核範圍內」
            stateColorSites = r.StateColors.Select(s => new
            {
                file = s.File,
                line = s.Line,
                state = s.State,
                // animation = 狀態 storyboard（WPF／Blend 方言）；setter = VisualState.Setters（WinUI／UWP）
                kind = s.Kind,
                property = s.Property,
                target = s.Target,
            }),
            findings = r.Findings.Select(f => new
            {
                file = f.File,
                line = f.Line,
                element = f.Element,
                fg = f.Fg,
                bg = f.Bg,
                // 只存在於一個主題的配對：另一個主題的比值不存在 → null（1.0 之前兩欄都填那個主題的值）
                ratioDark = f.RatioIn(ThemeSide.Dark),
                ratioLight = f.RatioIn(ThemeSide.Light),
                // 1.1 新增（不遞增 schemaVersion）：比值是拿哪兩個顏色算的 —— 半透明的層已經合成，是螢幕上的顏色。
                // 讀報告的人不必自己重做一次合成才知道「1.6:1 是什麼配什麼」。那個主題下不存在的配對是 null（同 ratioDark／ratioLight）
                colors = new
                {
                    dark = ColorsJson(f, ThemeSide.Dark),
                    light = ColorsJson(f, ThemeSide.Light),
                },
                threshold = f.Need,
                category = CategoryLabel(f.Category),
                // 合格的配對沒有「換主題救不救得回來」可言 —— null，
                // 比給一個看起來像分類結果的錯值安全
                symmetry = f.Symmetry == Symmetry.NotApplicable ? null : SymmetryLabel(f.Symmetry),
                isText = f.IsText,
                isLargeText = f.Large,
                fontSize = f.FontSize,
                theme = f.Theme is { } t ? ThemeLabel(t) : null,
                // 1.4：非文字對比的配對比的是控制項的哪一部分（border／fill／focus-visual）；文字與圖示是 null
                component = f.Component,
                baseline = ctx.BaselineStatus is { } st && st.TryGetValue(f, out var b) ? b : null,
            }),
        };
        return JsonSerializer.Serialize(payload, ReportJsonOpts);
    }

    /// <summary>
    /// SARIF 2.1.0（GitHub code scanning 消費）。只輸出 fail/warn ——
    /// ok/decorative 灌進 Security tab 是噪音；退化計數器不屬於 SARIF 的語彙，
    /// machine-readable 的退化資訊仍以 --json 的 summary 為準。
    /// </summary>
    /// <summary>
    /// 掃描來的文字放進 SARIF 的 <c>message.text</c> 之前（2026-12-25 資安掃描）：SARIF 2.1.0 §3.11.6 的純文字訊息裡
    /// <c>[文字](目標)</c> 是內嵌連結，產生端要把字面的 <c>[</c>、<c>]</c> 用反斜線跳脫（反斜線自己也是）——
    /// 一個 <c>x:Key="[點這裡](https://…)"</c> 原本會在 code scanning 的警示裡變成連結。看不見的字元同 <see cref="ConsoleSafe"/>
    /// 寫成 <c>\uXXXX</c>。只處理掃描來的那幾格，工具自己寫的字不動；訊息的文字不是凍結面（凍結的是規則與等級）。
    /// </summary>
    internal static string SarifText(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (var r in s.EnumerateRunes())
            sb.Append(r.Value switch
            {
                '\\' => "\\\\",
                '[' => "\\[",
                ']' => "\\]",
                _ when Invisible(r) => Escaped(r),
                _ => r.ToString(),
            });
        return sb.ToString();
    }

    public static string ToSarif(AuditResult r, string toolVersion)
    {
        var results = r.Findings
            .Where(f => f.Category is Category.Fail or Category.Warn)
            .Select(f => new
            {
                ruleId = "wcag-contrast",
                level = f.Category == Category.Fail ? "error" : "warning",
                message = new
                {
                    // InvariantCulture：console 與 Markdown 早就是，這裡漏了 —— de-DE 下會印 "1,92:1 … needs 4,5:1"
                    text = string.Create(CultureInfo.InvariantCulture,
                        $"Contrast {RatioPhrase(f)} — needs {f.Need}:1 " +
                        $"(fg={SarifText(f.Fg)}, bg={SarifText(f.Bg)}, {SymmetryLabel(f.Symmetry)}, {SarifText(f.Element)})"),
                },
                locations = new[]
                {
                    new
                    {
                        physicalLocation = new
                        {
                            artifactLocation = new { uri = f.File }, // root 相對、正斜線
                            region = new { startLine = Math.Max(f.Line, 1) },
                        },
                    },
                },
            });

        var payload = new
        {
            version = "2.1.0",
            runs = new[]
            {
                new
                {
                    tool = new
                    {
                        driver = new
                        {
                            name = "XamlContrast",
                            version = toolVersion,
                            informationUri = "https://github.com/HSU-YU-MING/cornhsu-xamlcontrast",
                            rules = new[]
                            {
                                new
                                {
                                    id = "wcag-contrast",
                                    name = "WcagContrast",
                                    shortDescription = new { text = "Text contrast below WCAG 2.x AA" },
                                    helpUri = "https://github.com/HSU-YU-MING/cornhsu-xamlcontrast#readme",
                                },
                            },
                        },
                    },
                    results,
                },
            },
        };
        return JsonSerializer.Serialize(payload, JsonOpts);
    }

    /// <summary>
    /// 主控台報告。逐段對應原型的輸出（那是規格），但文案改英文（M3 合約）。
    /// </summary>
    public static string ToConsole(AuditResult r, bool showOk = false, Lang? lang = null)
    {
        // 預設英文：既有的呼叫端一個字都不必改。
        var L = lang ?? Lang.En;
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        // ⚠ Note 只包字面值，描述接在外面（表裡那兩條沒有洞，見 Zh.Lines）
        SafeLine(sb, L.Note(r.Detection.IsDegraded ? "!! palette: " : "palette: ") + L.Message(r.Detection.Description));
        if (r.Config.SourcePath is not null)
            SafeLine(sb, L.Note($"config: {Path.GetFileName(r.Config.SourcePath)} loaded"));
        foreach (var n in r.UnmatchedLayoutNames)
            SafeLine(sb, L.Note($"!! config: layout name '{n}' matched no element — names are matched exactly (case-sensitive, without a namespace prefix)"));
        if (!r.Config.Thresholds.IsDefault)
        {
            // 改門檻等於改稽核標準 —— 允許，但要標明，報告的讀者才知道基準不是 WCAG 預設
            var t = r.Config.Thresholds;
            SafeLine(sb, L.Note(string.Create(inv,
                $"!! non-default thresholds: normal {t.NormalText}, large {t.LargeText}, fail-factor {t.FailFactor}")));
        }
        SafeLine(sb, L.Note(string.Create(inv,
            $"files {r.FileCount} | text-on-background pairs {r.Pairs} | coverage {r.CoveragePercent:F1}% of pairs seen")));
        SafeLine(sb, L.Note(string.Create(inv,
            $"unresolved (colour bound at runtime / gradient / key not in palette): {r.Unresolved} | skipped (invisible: transparent or opacity 0): {r.Skipped}")));
        if (r.Unresolved > 0)
        {
            // 細目才是可行動的部分：no-ancestor-background 佔大宗代表「宣告根背景就會回來」，
            // bound-or-gradient 佔大宗代表那是靜態分析的硬邊界，沒得救
            SafeLine(sb, L.Note("  unresolved by reason: ") +
                string.Join(", ", Reasons(r).Select(kv => string.Create(inv, $"{ReasonLabel(kv.Key)} {kv.Value}"))));
            // unknown-key 點名 —— 每一個都是死引用、打字錯誤、或色盤偵測漏了某個檔。
            // 這對開發者是免費的 lint,可能比對比度本身更常派上用場
            var unknown = TopUnknownKeys(r).ToList();
            if (unknown.Count > 0)
            {
                // 偵測時因為定義讀不懂而剔除的鍵另外標明 —— 原因不是打字錯誤或死引用，看偵測那一行
                var dropped = r.Detection.DroppedKeys;
                SafeLine(sb, L.Note("  unknown palette keys (top): ") +
                    string.Join(", ", unknown.Select(kv => string.Create(inv,
                        $"{kv.Key} x{kv.Value}{(dropped.Contains(kv.Key) ? L.Note(" (dropped: unreadable definition)") : "")}"))) +
                    (unknown.All(kv => dropped.Contains(kv.Key))
                        ? L.Note(" — see the palette line for the definitions the tool could not read")
                        : L.Note(" — dead reference, typo, or a palette file detection missed")));
            }
        }
        if (r.DeadForeground > 0)
        {
            // 過濾不靜默：被判定為死 setter 的配對要讓使用者知道有幾組、憑什麼被排除
            SafeLine(sb, L.Note(string.Create(inv,
                $"excluded {r.DeadForeground} style pair(s): template has no Foreground consumer (no ContentPresenter/TextBlock/... — the Foreground setter is never rendered)")));
        }
        if (r.DisabledExempt > 0)
            SafeLine(sb, L.Note(string.Create(inv,
                $"exempted {r.DisabledExempt} disabled-state pair(s) (IsEnabled=False; WCAG 1.4.3 does not require contrast for disabled controls)")));
        if (r.StateColors.Count > 0)
        {
            // 盲區自己喊：「不評」不等於「沒有」。1.4 之前這一類連計數器都沒有 —— 報告看起來很完整，
            // 而使用 VSM 的專案有數十處狀態顏色從頭到尾沒被提過一個字
            var where = r.StateColors.Select(s => s.File).Distinct(StringComparer.Ordinal).Count();
            SafeLine(sb, L.Note(string.Create(inv,
                $"not audited: {r.StateColors.Count} VisualStateManager state colour(s) in {where} file(s) — state storyboards and VisualState setters paint at runtime; the base state above is audited, these states are not")));
            foreach (var s in r.StateColors.Take(3))
                SafeLine(sb, $"  {s.File}:{s.Line} {s.State} ({s.Property})");
            if (r.StateColors.Count > 3)
                SafeLine(sb, L.Note(string.Create(inv, $"  … and {r.StateColors.Count - 3} more — every one is listed in the JSON report (stateColorSites)")));
        }
        // 稽核的不是預設那一組時一定要明講：報告裡每個數字都是用那一套語意算的。
        // ⚠ 只在非預設時印 —— WPF 專案的主控台輸出因此一個位元都不變
        //   （verify-readme-sample.ps1 凍著那一段，demo 的 jq 計數斷言也凍著）。
        if (r.AuditedDialect != DialectScope.WpfGroup)
            SafeLine(sb, L.Note($"audited dialect: {r.AuditedDialect} — every number below was computed with that dialect's semantics"));
        if (r.NonWpfFiles.Count > 0)
        {
            // 不印成 "!!"：這不是錯誤，是這支工具讀不到的框架。但一定要印 ——
            // 不印就等於拿別的框架的檔案數去撐一份「看起來掃過了」的報告。
            SafeLine(sb, L.Note(string.Create(inv,
                $"not audited: {r.NonWpfFiles.Count} file(s) are in a XAML dialect this run did not audit — each is listed with the dialect this tool saw")));
            foreach (var f in r.NonWpfFiles.Take(3))
                SafeLine(sb, $"  {f}");
            if (r.NonWpfFiles.Count > 3)
                SafeLine(sb, L.Note(string.Create(inv, $"  … and {r.NonWpfFiles.Count - 3} more — every one is listed in the JSON report (nonWpfFileList)")));
        }
        foreach (var e in r.ParseErrors)
            SafeLine(sb, L.Note($"!! parse failed: {e}")); // 檔案不能從報告裡靜默消失
        if (r.Suppressed > 0)
            SafeLine(sb, L.Note(string.Create(inv, $"suppressed {r.Suppressed} pair(s) via xamlcontrast-ignore comments")));
        foreach (var w in r.InvalidIgnores)
            // 這幾句是工具寫的（前面接 file:line），所以走片段比對
            SafeLine(sb, $"!! {L.Message(w)}"); // 沒理由的 ignore 是無效的，且要讓人看見
        // 1.2：converters.constantBrushes 打開時，說清楚哪些配對是經轉換器的固定顏色評的、哪些轉換器不是固定顏色（照舊看不懂）
        if (r.ConvertersUsed is { } used)
        {
            var fixedOnes = used.Where(u => u.Info.Candidates is not null).ToList();
            var which = fixedOnes.Count > 0 ? " (" + string.Join(", ", fixedOnes.Select(u => string.Create(inv, $"{u.Key}: {u.Info.Candidates!.Count}"))) + ")" : "";
            SafeLine(sb, L.Note(string.Create(inv, $"converter colours: {r.ConverterPairs} pair(s) graded once per fixed colour of {fixedOnes.Count} converter(s){which}")));
            foreach (var u in used.Where(u => u.Info.Candidates is null))
                SafeLine(sb, L.Note($"  not fixed, still unresolved: {u.Key} ({u.Info.Name}, {u.Info.File}:{u.Info.Line}) — {u.Info.NotFixedBecause}"));
        }
        sb.AppendLine();

        if (r.Detection.Palette.Count > 0 && r.Detection.Palette.IsSingleTheme)
            SafeLine(sb, L.Note("single-theme palette detected: symmetry column not applicable, absolute contrast only"));

        foreach (var cat in (ReadOnlySpan<Category>)[Category.Ok, Category.Fail, Category.Warn, Category.Decorative])
        {
            var n = r.CountOf(cat);
            if (n > 0) SafeLine(sb, L.Note(string.Create(inv, $"  {CategoryLabel(cat),-11} {n}")));
        }
        sb.AppendLine();

        // ⚠「低於 AA」只算 fail + warn。裝飾不適用 AA，算進來是虛胖的數字
        //   （v0.1 曾把一個未發行 App 報成 80 = 破1+偏低1+裝飾78，規劃書 8.2 #6）。
        var bad = r.Findings.Where(f => f.Category is Category.Fail or Category.Warn).ToList();
        if (bad.Count > 0)
        {
            SafeLine(sb, L.Note(string.Create(inv, $"  below AA: {bad.Count}, by cause:")));
            foreach (var g in bad.GroupBy(f => f.Symmetry).OrderByDescending(g => g.Count()))
                SafeLine(sb, L.Note(string.Create(inv, $"    {SymmetryLabel(g.Key),-13} {g.Count()}")));
            sb.AppendLine();
            SafeLine(sb, L.Note("  both-low = the palette itself is too weak, switching theme won't save it;"));
            SafeLine(sb, L.Note("  dark-fails / light-fails = the design intent didn't survive the other theme."));
            sb.AppendLine();
        }

        foreach (var cat in (ReadOnlySpan<Category>)[Category.Fail, Category.Warn])
        {
            var group = r.Findings.Where(f => f.Category == cat).ToList();
            if (group.Count == 0) continue;
            SafeLine(sb, $"===== {CategoryLabel(cat)} ({group.Count}) =====");
            foreach (var f in group.OrderBy(f => f.Worst))
            {
                var tag = string.Create(inv, $"need {f.Need}");
                if (f.Large) tag += $" large-text {f.Size}";
                else if (!f.IsText && f.Need > 0) tag += " non-text"; // 圖示字型（1.2）：WCAG 1.4.11 的 3:1
                else if (f.Size.Length > 0) tag += $" {f.Size}";
                // ⚠ 這一列與下面 ok 的那一列**不翻**：`fg=`／`bg=`／`dark=`／`light=`／`need` 是欄名（識別字），
                //   而且中文是雙寬字 —— 翻了等寬對齊就壞了。判定代號本來就不翻。
                SafeLine(sb, string.Create(inv,
                    $"{f.File + ":" + f.Line,-34} {f.Element,-24} fg={f.Fg,-26} bg={f.Bg,-20} dark={RatioCell(f, ThemeSide.Dark, 6)} light={RatioCell(f, ThemeSide.Light, 6)}  [{SymmetryLabel(f.Symmetry)}] {tag}"));
            }
            sb.AppendLine();
        }

        if (showOk)
        {
            var ok = r.Findings.Where(f => f.Category == Category.Ok).ToList();
            SafeLine(sb, L.Note($"===== ok ({ok.Count}), grouped by pair (top 30) ====="));
            foreach (var g in ok.GroupBy(f => (f.Fg, f.Bg, f.Theme)).OrderByDescending(g => g.Count()).Take(30))
            {
                var x = g.First();
                SafeLine(sb, string.Create(inv,
                    $"  fg={x.Fg,-28} bg={x.Bg,-20} dark={RatioCell(x, ThemeSide.Dark, 6)} light={RatioCell(x, ThemeSide.Light, 6)}   x{g.Count()}"));
            }
            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>
    /// Markdown 報告 —— 給 PR 留言用(姊妹專案 Parity 的 action 早就這樣做,這邊補上)。
    ///
    /// 為什麼行內註記不夠:::error 只標在出問題的那一行,PR 上沒有總覽 —— reviewer 看不到
    /// 「這次總共破幾組、色盤有沒有偵測失敗、有幾組被豁免/壓掉」。而退化計數(unresolved、
    /// skipped、parse errors)正是本工具的憲法「稽核工具最大的風險是謊報健康」的體現,
    /// 它們必須出現在人會看的那份報告裡,不能只躺在 --json 裡。
    /// </summary>
    /// <param name="ctx">--baseline 模式的逐筆判定在這裡。沒給或不是 baseline 模式：結論數全部的 fail 與 warn；
    /// 是的話數「新的或惡化的」—— 已知的債寫成「PASS · 1 fail」，讀的人分不出那 1 筆是新的還是早就知道的。</param>
    public static string ToMarkdown(AuditResult r, int exitCode, ReportContext? ctx = null, Lang? lang = null)
    {
        var L = lang ?? Lang.En;
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        var fail = r.CountOf(Category.Fail);
        var warn = r.CountOf(Category.Warn);
        var baseline = ctx?.BaselineStatus;
        string Judged(Finding f) => baseline!.TryGetValue(f, out var s) ? s : "not gated";

        sb.AppendLine(L.Note("## XamlContrast — WCAG contrast audit"));
        sb.AppendLine();
        // ⚠ 判定先算好再帶進去：L.Note 不能套在 L.Note 的參數裡面（漏翻測試會把兩句看成一句）
        // ⚠ exit 3 不是 FAIL：那是「這份結果不可信」（0 組配對、覆蓋率或讀得進來的 XAML 低於下限、--strict-palette 下色盤退化），
        //   寫成 FAIL 讀的人會去找不存在的違規。跟 HTML 的 NOT TRUSTED、四件套的 Markdown 同一個說法（2.5）
        var verdict = exitCode switch
        {
            0 => L.Note("✅ **PASS**"),
            3 => L.Note("⚠️ **NOT TRUSTWORTHY**"),
            _ => L.Note("❌ **FAIL**"),
        };
        sb.AppendLine(L.Note(string.Create(inv,
            $"{verdict} · {Counts()} · " +
            $"{r.Pairs} text-on-background pair(s) across {r.FileCount} file(s)")));
        sb.AppendLine();

        // ⚠ 這份報告會貼成 PR 留言,而下面這些警示的字串都來自 repo:檔案路徑、XML 解析器的訊息、設定檔的名稱。
        // 一律是 code span:GitHub 只有在裡面不處理連結、圖片、@ 提及與 www. 開頭的自動連結,反斜線跳脫擋不住後兩個。
        //
        // 色盤偵測退化要放最前面:退回「只算寫死色碼」時,下面那張表是嚴重不完整的,
        // 讀者必須先知道這件事再看數字。描述裡有被跳過的候選檔路徑,不是只有工具自己寫的句子。
        if (r.Detection.IsDegraded)
        {
            sb.AppendLine(L.Note($"> ⚠️ **Palette detection degraded** — {Code(L.Message(r.Detection.Description), table: false)}"));
            sb.AppendLine(L.Note("> Only hard-coded colors were evaluated; theme-driven colors are not covered by this run."));
            sb.AppendLine();
        }
        foreach (var n in r.UnmatchedLayoutNames)
        {
            sb.AppendLine(L.Note($"> ⚠️ **Config: layout name {Code(n, table: false)} matched no element** — names are matched exactly (case-sensitive, without a namespace prefix)."));
            sb.AppendLine();
        }
        if (!r.Config.Thresholds.IsDefault)
        {
            var t = r.Config.Thresholds;
            sb.AppendLine(L.Note(string.Create(inv,
                $"> ⚠️ **Non-default thresholds** — normal {t.NormalText}, large {t.LargeText}, fail-factor {t.FailFactor}.")));
            sb.AppendLine(L.Note("> The audit standard for this run is not the WCAG default."));
            sb.AppendLine();
        }
        if (r.Pairs == 0)
        {
            sb.AppendLine(L.Note("> ⚠️ **Zero pairs resolved** — nothing was audited. An empty scan is not a pass."));
            sb.AppendLine();
        }

        foreach (var cat in (ReadOnlySpan<Category>)[Category.Fail, Category.Warn])
        {
            // baseline 模式：新的與惡化的排前面，已知的在後面
            var group = r.Findings.Where(f => f.Category == cat)
                .OrderBy(f => baseline is not null && Judged(f) is "known" or "not gated").ThenBy(f => f.Worst).ToList();
            if (group.Count == 0) continue;
            sb.AppendLine($"### {CategoryLabel(cat)} ({group.Count})");
            sb.AppendLine();
            // ⚠ 表頭**不翻**：每一格都是欄名，`fg → bg`／`dark`／`light`／`need` 就是 JSON 的欄位名（識別字）
            sb.AppendLine((baseline is null ? "" : "| baseline ") + "| Location | Element | fg → bg | dark | light | need | symmetry |");
            sb.AppendLine(L.Note((baseline is null ? "" : "|---") + "|---|---|---|---|---|---|---|"));
            foreach (var f in group)
            {
                var need = string.Create(inv, $"{f.Need}");
                if (f.Large) need += " (large)";
                else if (!f.IsText && f.Need > 0) need += " (non-text)";
                sb.AppendLine(L.Note(string.Create(inv,
                    // Element 也是 code span：標籤含 XAML 的鍵，鍵裡的 [文字](網址)、@帳號 在 PR 留言裡會被渲染
                    $"{(baseline is null ? "" : $"| {Judged(f)} ")}| {Code($"{f.File}:{f.Line}")} | {Code(f.Element)} | {Code(f.Fg)} → {Code(f.Bg)} | " +
                    $"{RatioCell(f, ThemeSide.Dark)} | {RatioCell(f, ThemeSide.Light)} | {need} | {SymmetryLabel(f.Symmetry)} |")));
            }
            sb.AppendLine();
        }

        if (fail + warn > 0)
        {
            sb.AppendLine(L.Note("<sub>`both-low` = the palette itself is too weak, switching theme won't save it. " +
                          "`dark-fails` / `light-fails` = the design intent didn't survive the other theme.</sub>"));
            sb.AppendLine();
        }

        // 「放過的東西」一律計數並列出 —— 豁免、排除、壓掉、解析失敗都是本工具沒看的地方。
        var notes = new List<string>();
        if (r.Unresolved > 0)
            notes.Add(L.Note(string.Create(inv, $"{r.Unresolved} unresolved (@)")).Replace("@",
                string.Join(", ", Reasons(r).Select(kv => string.Create(inv, $"{ReasonLabel(kv.Key)} {kv.Value}"))), StringComparison.Ordinal));
        if (r.Skipped > 0) notes.Add(L.Note(string.Create(inv, $"{r.Skipped} skipped (invisible: transparent or opacity 0)")));
        if (r.DeadForeground > 0) notes.Add(L.Note(string.Create(inv, $"{r.DeadForeground} excluded (dead Foreground setter)")));
        if (r.DisabledExempt > 0) notes.Add(L.Note(string.Create(inv, $"{r.DisabledExempt} exempted (IsEnabled=False; WCAG 1.4.3)")));
        if (r.Suppressed > 0) notes.Add(L.Note(string.Create(inv, $"{r.Suppressed} suppressed via xamlcontrast-ignore")));
        // 1.5：盲區也算「沒評到的東西」—— PR 留言與 job summary 看到的就是這一行
        if (r.StateColors.Count > 0)
            notes.Add(L.Note(string.Create(inv, $"{r.StateColors.Count} VisualStateManager state colour(s) not audited (painted at runtime)")));
        if (notes.Count > 0)
        {
            sb.AppendLine(L.Note($"**Not evaluated:** {string.Join(" · ", notes)}"));
            sb.AppendLine();
        }
        foreach (var f in r.NonWpfFiles)
        {
            sb.AppendLine(L.Note($"> **Not audited:** {Code(f, table: false)} — a XAML dialect this run did not audit."));
            sb.AppendLine();
        }
        foreach (var e in r.ParseErrors)
        {
            sb.AppendLine(L.Note($"> ⚠️ **Parse failed:** {Code(e, table: false)} — this file is missing from the audit above."));
            sb.AppendLine();
        }
        foreach (var w in r.InvalidIgnores)
        {
            sb.AppendLine($"> ⚠️ {Code(L.Message(w), table: false)}");
            sb.AppendLine();
        }

        sb.AppendLine(L.Note("<sub>Generated by XamlContrast · static WCAG contrast audit for XAML source</sub>"));
        return sb.ToString();

        string Counts()
        {
            if (baseline is null) return string.Create(inv, $"**{fail} fail**, {warn} warn");
            var known = baseline.Values.Count(s => s == "known");
            var rest = fail + warn - baseline.Count;
            // 擋下來的可能是多出來的 unresolved，不是哪一組配對
            var blind = ctx!.FailOnNewUnresolved == true && ctx.UnresolvedBaselineStatus is { } u && u.Values.Any(s => s != "known");
            return string.Create(inv, $"**{baseline.Count - known} new or worse** than the baseline, {known} known") +
                (rest > 0 ? string.Create(inv, $" · {rest} not gated") : "") +
                (blind ? " · **more unresolved than the baseline**" : "");
        }
    }

    /// <summary>Markdown 的 code span：圍欄用比內容裡最長的反引號串多一個的反引號（CommonMark），內容裡有反引號時
    /// 兩邊各墊一個空白。換行收成空白。表格裡的 | 照樣要跳脫（GFM）；表格外的 code span 不處理反斜線，跳脫了會印出來，所以 table: false 不跳脫。
    /// ⚠ 舊版直接用一個反引號包起來，檔名裡一個反引號就提早結束 code span、整列走樣。
    /// ⚠ 不是工具自己寫的字串進 Markdown 一律走這裡，沒有「一般文字版」：以前的 Esc 只處理反引號與 |，檔名裡的 [文字](網址)、@帳號 照樣生效。</summary>
    private static string Code(string s, bool table = true)
    {
        // 換行換成空白（code span 不能跨行）；其餘看不見的字元寫成 \uXXXX（2.5）：雙向控制會把 PR 留言裡的
        // 檔名倒過來顯示，code span 裡反斜線不是跳脫字元，所以讀的人看到的就是 \u202E 這幾個字
        var visible = new StringBuilder(s.Length);
        foreach (var r in s.EnumerateRunes())
            visible.Append(r.Value is '\r' or '\n' ? " " : Invisible(r) ? Escaped(r) : r.ToString());
        var body = table ? visible.ToString().Replace("|", "\\|") : visible.ToString();
        var longest = 0;
        for (int i = 0, run = 0; i < body.Length; i++)
        {
            run = body[i] == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        var fence = new string('`', longest + 1);
        var pad = longest > 0 ? " " : "";
        return fence + pad + body + pad + fence;
    }
}
