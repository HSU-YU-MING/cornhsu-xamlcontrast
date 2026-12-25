using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace XamlContrast.Core;

/// <summary>
/// XAML 樹解析式對比度稽核。對每個有文字色的元素，沿父節點往上找
/// 「最近一個真正生效的背景色」，再把兩邊的資源鍵各自代入深淺兩套值算 WCAG 對比。
///
/// 處理的情況（十七條解析規則，一條都不能少 —— 全部是真實專案踩出來的；
/// 完整清單見規劃書 4.1。下面列的是樹走訪這一層的主幹）：
///   1. 元素屬性上的 Background / Foreground（含祖先繼承）
///   2. Background="Transparent" 視為穿透，繼續往上找
///   3. 背景是半透明 ARGB → 與下層合成
///   4. Opacity 沿樹累乘（Border 0.5 裡的 TextBlock 0.5 = 0.25）
///   5. ControlTemplate 內部自成一個子樹（模板根的背景管到模板內的文字）
///   6. Style 裡同時有 Background 與 Foreground 兩個 Setter → 一組配對
///   7. Trigger / DataTrigger 內的 Setter：以所屬 Style 的另一半為對照
///   8. Style 自帶 ControlTemplate 且模板內無 Foreground 消費者 → 死 setter，
///      整組排除並計數回報（QuillNest DataGridCheckBoxStyle 誤報案例）
///
/// 明確不處理（標成「無法解析」而不是猜 —— 不猜比猜錯好）：
///   - 只有單邊 Setter 的 Style（套用位置由型別決定，不在樹上）
///   - TemplateBinding / Binding 來的顏色
///   - 漸層等非純色 brush（屬性語法與 &lt;Border.Background&gt; 屬性元素語法都一樣；
///     屬性元素由 <see cref="XamlBrush"/> 讀進來，純色照常解析，其餘計入 unresolved）
/// </summary>
public sealed partial class Auditor
{
    // ── 文字／裝飾分類表（Walk 與 WalkStyles 共用）──
    // Rectangle 當分隔線、ProgressBar 當進度條、Ellipse 當圓點，都是裝飾元素，
    // 用文字標準去要求它們是錯的（分隔線本來就該低調）。
    private static readonly HashSet<string> TextEls = new()
    {
        "TextBlock", "Run", "Label", "AccessText", "TextBox", "PasswordBox",
        "RichTextBox", "Hyperlink", "MenuItem", "CheckBox", "RadioButton",
        "ComboBox", "ComboBoxItem", "Expander", "DataGridTextColumn", "Button",
    };

    // ⚠ 有些控制項的 Foreground 根本不是文字：ProgressBar 的 Foreground 是進度條填色、
    //   Shape 類的是圖形本身。只看「有沒有 Foreground」會把它們全誤判成文字，
    //   然後用 4.5 去要求一條進度條。先排除，再看元素型別。
    private static readonly HashSet<string> NonTextEls = new()
    {
        "ProgressBar", "Rectangle", "Ellipse", "Path", "Polygon", "Polyline",
        "Line", "Border", "Separator", "Slider", "Thumb", "Track", "ScrollBar",
    };

    private static readonly XName XKey = XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");


    /// <summary><c>{TemplateBinding P}</c> 的屬性名 —— 模板裡那一層底的值要回到宿主身上查（1.6，見
    /// <see cref="TemplateLayerValue"/>）。</summary>
    [GeneratedRegex(@"^\{TemplateBinding\s+(?<p>[\w\.]+)\s*\}$")]
    private static partial Regex TemplateBoundProp();

    // WCAG 大字級的「粗體」指 weight ≥ 700：Bold(700)、ExtraBold/UltraBold(800)、
    // Black/Heavy(900)、ExtraBlack/UltraBlack(950)、數字 700–999。
    // SemiBold/DemiBold 是 600，不算 —— 舊版子字串匹配（"Bold" 命中 "SemiBold"）
    // 把 600 也放寬到 3:1，會漏掉 3.0~4.5 之間真正不合格的文字。錨定整字匹配。
    [GeneratedRegex(@"^\s*(?:Bold|ExtraBold|UltraBold|Black|ExtraBlack|UltraBlack|Heavy|[7-9]\d{2})\s*$")]
    private static partial Regex BoldWeight();

    private static bool IsBold(string? fw) => fw is not null && BoldWeight().IsMatch(fw);

    // ThemeResource 是 WinUI／UWP 的寫法（1.4），跟 DynamicResource 一樣是「依目前主題查資源」
    [GeneratedRegex(@"^\{(?:\w+:)?(Dynamic|Static|Theme)Resource\s+(?<k>[\w\.]+)\}$")] // 前綴：wpfui 的 {ui:ThemeResource K}（1.7）
    private static partial Regex StyleResourceRef();

    /// <summary>元素 Style="{StaticResource X}" 的 X（行內 Style 或其他寫法回傳 null）。</summary>
    private static string? StyleKeyOf(XElement el)
        => el.Attribute("Style")?.Value is { } s && StyleResourceRef().Match(s.Trim()) is { Success: true } m ? m.Groups["k"].Value : null;

    // 非 readonly:多 App repo 時每個檔案切到它所屬作用域的色盤(PaletteFor)
    private Palette _pal;
    private readonly ToolConfig _cfg;
    private readonly HashSet<string> _textEls;
    private readonly HashSet<string> _nonTextEls;
    private readonly List<Finding> _findings = new();
    private readonly List<string> _parseErrors = new();
    private readonly List<string> _invalidIgnores = new();
    /// <summary>不是這次稽核那個方言的 XAML（Avalonia、MAUI、Xamarin.Forms 之中這次沒選到的）：沒有稽核，但要點名。
    ///
    /// ⚠ 2026-12-09 實跑查出來的：一份 Avalonia 的 MainWindow.xaml，這支工具照 WPF 走完、報出 1 筆 fail、
    ///   exit 1，而且整份報告沒有一個字提到那是 Avalonia。十六進位色碼的對比算法本身不分框架，所以
    ///   那一筆數字剛好是對的 —— 但 Avalonia 的資源主題、預設色票、選擇器語法都是另一套，那些位置
    ///   會算錯，而使用者沒有任何線索知道工具讀錯了框架。**憲法第 2 條：「工具沒看到」與「看到了
    ///   沒問題」必須分得開。** 四件套的另外三支早就這樣做了（XamlFit 的坑 45：WinUI-Gallery 被當成
    ///   WPF 在算，還報出「可解析率 99.2%」），這支是最後一支。
    ///
    /// ⚠ **色盤偵測不在這道門後面**（明文盲區，不是忘了）：<see cref="PaletteDetector"/> 在這個迴圈
    ///   之前就跑完了，所以混合專案裡 Avalonia 的資源字典還是會把鍵餵進 WPF 的色盤。整份都是
    ///   Avalonia 的專案不受影響（0 組配對 → exit 3）。要補的話是 PaletteDetector 自己的一件事，
    ///   會動到色盤的鍵數與偵測描述，不要夾帶在這條裡。
    /// </summary>
    private readonly List<string> _nonWpf = new();
    private readonly Dictionary<string, int> _suppressedReasons = new(StringComparer.Ordinal);
    private int _pairs, _unresolved, _skipped, _deadFg, _suppressed, _disabled, _translucentOverNothing, _converterPairs, _uiComponentPairs;
    /// <summary>轉換器的固定顏色（config 的 converters.constantBrushes；沒打開是 null —— 行為與 1.1 完全相同）。</summary>
    private ConverterIndex? _converters;
    private readonly HashSet<string> _walkedNames = new(StringComparer.Ordinal); // config 的 layout 宣告有沒有命中
    private StyleIndex _styles = null!;
    /// <summary>Avalonia 的選擇器樣式（稽核 WPF 時是 <see cref="AvaloniaStyleIndex.Empty"/>，什麼都不做）。</summary>
    private AvaloniaStyleIndex _avStyles = AvaloniaStyleIndex.Empty;
    private string _curFile = ""; // 具名 Style 查找的「同檔優先」範圍（完整路徑）
    private string? _themeMode;   // Application/Window 上的 WPF ThemeMode（第一個看到的就算）
    /// <summary>目前這個元素從祖先繼承到的 FontFamily（原始寫法；null = 沒有或不知道）。FontFamily 是繼承屬性：
    /// TextBlock 裡的 Run、Button 裡的 TextBlock 跟著外層的字型走。只給圖示字型的判斷用（<see cref="IconFonts"/>）。</summary>
    private string? _inheritedFont;
    private ThemeSide? _curSide;  // 目前這個檔只屬於哪一個主題（ThemeFileSides；Style 查找依主題解析，見 StyleIndex.Build）
    private readonly Dictionary<(Palette, ThemeSide), Palette> _sideViews = new();


    /// <summary>
    /// ignore 註解（規劃書 4.6）：&lt;!-- xamlcontrast-ignore: 理由 --&gt; 管下一個元素（含子樹）。
    /// 理由必填 —— 沒理由的 ignore 視為無效並警告；被壓掉的計入 suppressed。
    /// 否則 ignore 就是新開的一條靜默退化通道。
    /// 回傳壓掉這個元素（含子樹）的註解的理由原文（requireReason 關掉、沒寫理由時是空字串）；沒被壓掉是 null。
    /// </summary>
    private string? SuppressionOf(XElement el, string file)
    {
        var (reason, invalid) = IgnoreStateOf(el, file);
        if (invalid is not null) _invalidIgnores.Add(invalid);
        return reason;
    }

    /// <summary>同上，不記錄無效的註解（給「祖先有沒有被壓掉」這種重複查詢用 —— 那些註解在樹走訪時已經記過）。
    /// Reason 不是 null = 壓掉（值是理由原文，沒寫理由時是空字串）。</summary>
    private (string? Reason, string? Invalid) IgnoreStateOf(XElement el, string file)
    {
        var (c, stranded) = NearestMarker(el);
        if (c is null) return (null, null);
        if (stranded)
            return (null, $"{file}:{LineOfComment(c)}: xamlcontrast-ignore has a commented-out element or text after it (not suppressed)" +
                          " — put the comment right before the element it is for");
        if (!TryParseIgnore(c.Value, out var parsedReason))
        {
            // ⚠ 寫錯的變體（大小寫不同、冒號後沒有理由、漏冒號、理由換到第二行）舊版整段認不出來：
            //   不壓（方向安全），但也不警告 —— 使用者看不出自己的註解沒生效。看起來像標記就要講出來。
            //   多行理由維持不接受：接受等於放寬，會讓既有的這類註解開始壓掉配對
            return (null, $"{file}:{LineOfComment(c)}: malformed xamlcontrast-ignore comment (not suppressed)" +
                          " — write it as 'xamlcontrast-ignore: reason', lowercase, with the reason on the same line");
        }
        if (parsedReason is null && _cfg.Ignore.RequireReason)
            return (null, $"{file}:{LineOfComment(c)}: xamlcontrast-ignore without a reason is invalid (not suppressed)");
        return (parsedReason ?? "", null);
    }

    /// <summary>
    /// 壓抑註解的語法（凍結面）：<c>^\s*xamlcontrast-ignore(?:\s*:\s*(?&lt;reason&gt;.*\S))?\s*$</c>，逐字照那條正則的結果。
    /// <paramref name="reason"/> 是 null = 合法但沒寫理由。
    /// ⚠ 不用那條正則（2026-12-25 資安掃描）：冒號後的 <c>\s*</c> 與理由的 <c>.*</c> 都吃空白，一個「冒號 + 幾萬個空白 + 換行 + 字」
    ///   的註解要一個一個空白退回去試，二次方 —— 而 WalkStyles 對每一個 Style 的每一層祖先都問一次。
    /// </summary>
    internal static bool TryParseIgnore(string value, out string? reason)
    {
        const string Tag = "xamlcontrast-ignore";
        reason = null;
        var s = value.AsSpan().TrimStart();
        if (!s.StartsWith(Tag, StringComparison.Ordinal)) return false;
        var rest = s[Tag.Length..].TrimStart();
        if (rest.IsEmpty) return true;                       // 沒有理由（後面只有空白）
        if (rest[0] != ':') return false;
        var text = rest[1..].TrimStart();                    // 冒號後的空白（含換行）
        if (text.IsEmpty) return false;                      // 有冒號就要有理由
        var nl = text.IndexOf('\n');                         // 理由的 . 不跨行
        if (nl >= 0 && !text[(nl + 1)..].IsWhiteSpace()) return false;
        reason = (nl < 0 ? text : text[..nl]).TrimEnd().ToString();
        return true;
    }

    /// <summary>
    /// 元素前面最靠近的 xamlcontrast-ignore 標記（寫錯的也算，由呼叫端警告）；沒有是 null。
    /// 中間可以隔不相關的註解與處理指令（1.9 起）：四件套的 ignore 會疊在同一個元素上，只看最靠近的那一個的話，
    /// 標記不放最後就安靜失效。⚠ 自己寫錯的標記不是「不相關」—— 跳過它，警告說 not suppressed、配對卻被更前面那個壓掉。
    /// 隔了元素或文字內容就停。被註解掉的元素（註解內容以 &lt; 開頭）也算隔了元素：前面的 ignore 管的是它，
    /// 不能因為它被註解掉就改壓下一個。Stranded = 標記在文字或被註解掉的元素前面（不壓，由呼叫端警告 ——
    /// 不講的話，使用者只看到配對重新報出來，看不出自己的註解為什麼沒生效）。
    /// </summary>
    private static (XComment? Marker, bool Stranded) NearestMarker(XElement el)
    {
        // 由前往後走一遍：XNode.PreviousNode 每次都從父元素的第一個子節點找起，註解一多就是平方。
        // ⚠ 而且**一個父元素只走一遍**（2026-12-25 資安掃描）：舊版每個子元素各從第一個兄弟走到自己，n 個兄弟是 n²/2；
        //   第一次問到某個父元素的子元素時，一次把所有子元素的答案算好記下來（ConditionalWeakTable：文件丟掉就跟著丟）
        if (Markers.TryGetValue(el, out var known)) return (known.Marker, known.Stranded);
        IEnumerable<XNode> siblings = el.Parent is { } parent ? parent.Nodes() : el.Document is { } d ? d.Nodes() : [el];
        List<XNode>? run = null;
        foreach (var node in siblings)
        {
            if (node is XElement e)
            {
                var (m, s) = MarkerIn(run);
                Markers.AddOrUpdate(e, new MarkerOf(m, s));
                run?.Clear();
            }
            else if (node is XComment || node is XText t && !string.IsNullOrWhiteSpace(t.Value)) (run ??= []).Add(node);
        }
        return Markers.TryGetValue(el, out known) ? (known.Marker, known.Stranded) : (null, false);
    }

    private sealed record MarkerOf(XComment? Marker, bool Stranded);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<XElement, MarkerOf> Markers = new();

    /// <summary>一個元素前面那一串（上一個元素之後的）註解與文字裡，最靠近的標記。</summary>
    private static (XComment? Marker, bool Stranded) MarkerIn(List<XNode>? run)
    {
        var stranded = false;
        for (var i = (run?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (run![i] is not XComment c) { stranded = true; continue; }
            if (IgnoreCommentLenient().IsMatch(c.Value)) return (c, stranded);
            stranded |= c.Value.AsSpan().TrimStart().StartsWith("<");
        }
        return (null, false);
    }

    /// <summary>一組配對被 ignore 壓掉：計數，並記在壓掉它的那個註解的理由底下（總和 = _suppressed）。
    /// 理由原文只留在記憶體裡給統計分類（<see cref="UsageStats.SuppressedBy"/>），不進任何報告、也不送出去。</summary>
    private void Suppress(string reason)
    {
        _suppressed++;
        _suppressedReasons[reason] = _suppressedReasons.GetValueOrDefault(reason) + 1;
    }

    /// <summary>「看起來像 ignore 標記」：註解開頭、不分大小寫、整個字（xamlcontrast-ignored 不算）。
    /// <see cref="TryParseIgnore"/> 認得的一定也符合這個。</summary>
    [GeneratedRegex(@"^\s*xamlcontrast-ignore\b", RegexOptions.IgnoreCase)]
    private static partial Regex IgnoreCommentLenient();

    private static int LineOfComment(XComment c) => c is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;

    /// <summary>XAML 數值屬性一律以 InvariantCulture 解析 ——
    /// 否則德語系等 locale 的 CI 上 Opacity="0.5" 會靜默解析失敗。</summary>
    private static bool ParseDouble(string s, out double value)
        => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// FontSize → DIP，照 WPF 的 FontSizeConverter（LengthConverter）：數字後面可以接單位 px（預設）、in（96）、
    /// cm（96/2.54）、pt（96/72），不分大小寫，數字與單位之間可以有空白（審查 1.0 C4）。
    /// ⚠ 舊版只吃純數字：FontSize="18pt"（= 24 DIP，大字級）讀不懂 → 當成沒設，照一般文字要求 4.5。
    /// 讀不懂（資源引用、Binding、不是正數）回 false、dip = 0。
    /// </summary>
    internal static bool ParseFontSize(string s, out double dip)
    {
        dip = 0;
        var v = s.Trim();
        var (mul, div) = (1.0, 1.0);
        foreach (var (unit, m, d) in new[] { ("px", 1.0, 1.0), ("in", 96.0, 1.0), ("cm", 96.0, 2.54), ("pt", 96.0, 72.0) })
            if (v.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) { (mul, div) = (m, d); v = v[..^2].TrimEnd(); break; }
        if (!ParseDouble(v, out var n) || !double.IsFinite(n) || n <= 0) return false;
        dip = n * mul / div;
        return true;
    }

    /// <summary>
    /// 字色疊到已解析的不透明底上之後、螢幕上實際的顏色（深淺各自）。元素 Opacity 與半透明字色
    /// （#AARRGGBB、帶 Opacity 的色票、只有一個主題半透明的色票）都是「以 alpha 疊在底上」，兩者相乘 ——
    /// 確定性的合成，不是猜。
    /// ⚠ 舊設計把半透明字色一律歸 skipped（「合法跳過」），而 skipped 不進覆蓋率分母：Opacity 0.2 的白字
    ///   疊黑底（1.66:1）、只有淺色主題半透明的次要字色（深色那側 1.65:1）整組不在報告裡，覆蓋率照樣 100%。
    /// </summary>
    private static (string Dark, string Light) EffectiveForeground(Resolved fg, double op, Resolved bg)
    {
        var (rd, ad) = fg.Kind == ColorKind.Alpha ? (fg.Rgb!, fg.Alpha * op) : (fg.Dark!, op);
        var (rl, al) = fg.Kind == ColorKind.Alpha ? (fg.RgbLight!, fg.AlphaLight * op) : (fg.Light!, op);
        return (ad < 0.999 ? Wcag.Composite(rd, ad, bg.Dark!) : rd,
                al < 0.999 ? Wcag.Composite(rl, al, bg.Light!) : rl);
    }

    /// <summary>字色看得見的程度（兩側 alpha 取大的）—— 兩側都幾乎為 0 才算隱形、合法跳過。</summary>
    private static double VisibleAlpha(Resolved fg)
        => fg.Kind == ColorKind.Alpha ? Math.Max(fg.Alpha, fg.AlphaLight) : 1.0;

    /// <summary>findings 的 fg 附上累乘的 Opacity（"#FFFFFF ×0.5"）。⚠ 一樣要 InvariantCulture：
    /// fg 是 baseline 鍵的一部分，逗號小數點的機器寫出 "×0,5"，換一台機器比對就全部變成 NEW。</summary>
    private static string WithOpacityNote(string fg, double op)
        => string.Create(CultureInfo.InvariantCulture, $"{fg} ×{Math.Round(op, 2)}");

    private Auditor(Palette palette, ToolConfig cfg)
    {
        _pal = palette;
        _cfg = cfg;
        // config 的 classification 覆寫：加進內建分類表（排除清單優先於元素型別判斷）
        _textEls = new HashSet<string>(TextEls.Concat(cfg.Classification.ExtraText));
        _nonTextEls = new HashSet<string>(NonTextEls.Concat(cfg.Classification.ExtraNonText));
    }

    /// <summary>畫面檔的區域 brush 疊在全域色盤上：值深淺兩欄（字面色同值、Color 引用逐側解析）；
    /// 讀不懂的（Binding）記成執行期才知道；引用的 Color 找不到記成 unknown-palette-key（點名那個 Color）。</summary>
    private static Palette WithLocalOverrides(Palette global, Dictionary<string, PaletteDetector.LocalBrush> local)
    {
        var pal = global.Clone();
        foreach (var (k, b) in local)
        {
            pal.RuntimeKeys.Remove(k);
            pal.MissingRefs.Remove(k);
            if (b.Dark is not null) { pal.Entries[k] = (b.Dark, b.Light!); continue; }
            pal.Entries.Remove(k);
            if (b.MissingColor is not null) pal.MissingRefs[k] = b.MissingColor;
            else pal.RuntimeKeys.Add(k);
        }
        return pal;
    }

    /// <summary>只有別的畫面定義的區域鍵，這個檔看不到（執行期查不到）—— 從視圖拿掉，使用處走 unknown-palette-key。
    /// ⚠ 舊版讓它們補全域的洞：只有 Badge.xaml 定義的鍵，Main.xaml 用了也評得出比值（審查素材 m3）。</summary>
    private static Palette VisibleIn(Palette pal, string file)
    {
        if (pal.LocalOnly.Count == 0) return pal;
        var full = Path.GetFullPath(file);
        var hidden = pal.LocalOnly.Where(kv => !kv.Value.Contains(full)).Select(kv => kv.Key).ToList();
        if (hidden.Count == 0) return pal;
        var view = pal.Clone();
        foreach (var k in hidden) view.Entries.Remove(k);
        return view;
    }

    /// <summary>色盤的「單一主題視圖」：每個鍵兩欄都用指定主題的值（給只屬於那個主題的字典檔用）。</summary>
    private Palette SideView(Palette pal, ThemeSide side)
    {
        if (_sideViews.TryGetValue((pal, side), out var view)) return view;
        view = pal.Clone(); // 執行期才知道的鍵在哪個主題都一樣不知道
        foreach (var (k, (d, l)) in pal.Entries)
            view.Entries[k] = side == ThemeSide.Dark ? (d, d) : (l, l);
        // Color 表也只看那個主題（1.4 起 brush 裡直接寫的 Color 鍵會查它；不收成一側的話，單一主題視圖會拿到另一個主題的 Color）
        var colours = side == ThemeSide.Dark ? pal.DarkColors : pal.LightColors;
        view.DarkColors.Clear();
        view.LightColors.Clear();
        foreach (var (k, v) in colours) { view.DarkColors[k] = v; view.LightColors[k] = v; }
        return _sideViews[(pal, side)] = view;
    }

    private double NeedFor(bool isText, bool isLarge) =>
        !isText ? 0.0 : isLarge ? _cfg.Thresholds.LargeText : _cfg.Thresholds.NormalText;

    /// <summary>WCAG 1.4.11 非文字對比：看懂畫面要用到的圖形（圖示字型畫的圖示）3:1。條文沒有 AAA 的版本，
    /// 所以不跟 config 的 thresholds 走（largeText 是大字級文字的門檻，不是圖形的）。</summary>
    internal const double NonTextGraphic = 3.0;

    /// <summary>
    /// 用圖示字型的文字元素是圖形：isText = false、不算大字級、門檻 3:1（1.2；之前當文字用 4.5:1）。
    /// 只在原本當文字時改：本來就是非文字（Rectangle、ProgressBar…）的照舊是 decorative。
    /// 字型認不出來（Binding、找不到的資源、混了一般字型的後備清單）照舊當文字 —— 往嚴格那邊錯。
    /// </summary>
    private void ApplyIconFont(string? font, ref bool isText, ref bool isLarge, ref double need)
    {
        if (!isText || !IconFonts.IsIconFont(font, _styles.FontFamilies)) return;
        (isText, isLarge, need) = (false, false, NonTextGraphic);
    }

    /// <summary>元素自己寫的 FontFamily：屬性，或附加屬性的寫法（TextElement.FontFamily、TextBlock.FontFamily…）。</summary>
    private static string? LocalFontFamily(XElement el)
        => el.Attribute("FontFamily")?.Value
           ?? el.Attributes().FirstOrDefault(a => a.Name.LocalName.EndsWith(".FontFamily", StringComparison.Ordinal))?.Value;

    private static string? ChainFont(StyleIndex.Merged? chain)
        => chain is not null && chain.Props.TryGetValue("FontFamily", out var f) ? f.V : null;

    /// <summary>config 的 rootBackground 正規化成 ColorResolver 認得的值：
    /// 色碼／具名色／markup 原樣通過，裸鍵名包成 {DynamicResource X}。</summary>
    public static string? NormalizeRootBackground(string? raw)
        => raw is null ? null :
           raw.StartsWith('#') || raw.StartsWith('{') ? raw :
           ColorResolver.NamedHex(raw) is not null ? raw :
           "{DynamicResource " + raw + "}";

    private string? NormalizedRootBackground => NormalizeRootBackground(_cfg.RootBackground);

    /// <summary>元素是否屬非文字（裝飾）類。⚠ 全名相等不夠 —— WPF 生態滿地都是
    /// 衍生命名的控制項：MahApps 的 MetroProgressBar 對不上排除清單裡的 ProgressBar，
    /// 進度條填色被當文字用 4.5 要求（八專案抽驗實證，MahApps 唯一一筆 fail 就是它）。
    /// 改成「後綴比對」：MetroProgressBar／HandyControl 的 WaveProgressBar 都收斂到
    /// ProgressBar。文字清單同理（ExtendedRadioButton → RadioButton）。
    /// 兩邊都中時取「最長的後綴」—— 名字愈長愈具體。</summary>
    private bool IsNonTextElement(string localName)
    {
        if (_nonTextEls.Contains(localName)) return true;
        if (_textEls.Contains(localName)) return false;
        var nt = _nonTextEls.Where(localName.EndsWith).OrderByDescending(n => n.Length).FirstOrDefault();
        var tx = _textEls.Where(localName.EndsWith).OrderByDescending(n => n.Length).FirstOrDefault();
        return nt is not null && (tx is null || nt.Length > tx.Length);
    }

    public static AuditResult Run(string root, DialectScope scope, PaletteDetection detection, ToolConfig? config = null)
    {
        var auditor = new Auditor(detection.Palette, config ?? new ToolConfig());
        // 具名 Style 索引含色盤／主題字典 ——「排除出 UI 掃描」不等於「排除出索引」
        // 主題字典的歸屬一併交給索引：同 key 的 Style 依主題各自解析
        auditor._styles = StyleIndex.Build(root, scope, detection.ThemeFileSides.Count > 0 ? detection.SideOf : null, auditor._cfg);
        // 讀 *.cs 找轉換器是擴大稽核範圍（凍結面第 9 面）：只在 config 打開時做
        if (auditor._cfg.Converters.ConstantBrushes) auditor._converters = ConverterIndex.Build(root, scope);
        // Avalonia 的選擇器樣式（稽核 Avalonia 時才建）—— WPF 專案拿到 Empty，那條路一個位元都不變
        auditor._avStyles = AvaloniaStyleIndex.Build(root, scope);
        auditor._parseErrors.AddRange(detection.ReadErrors); // 偵測時讀不到的檔（被鎖住的 .cs 之類）一樣要喊
        var all = PaletteDetector.EnumerateFiles(root, PaletteDetector.AuditPatterns).ToList();
        // ⚠ 兩邊都 GetFullPath 再比：config 強制模式的色盤檔是 GetFullPath 過的，EnumerateFiles 卻沿用 root 的
        //   原寫法（相對路徑、正斜線、sub/..）—— 不正規化的話排除只在 root 剛好是正規化絕對路徑時成立，
        //   同一個專案的結果跟著 root 的寫法變（Action 一律傳相對路徑）
        var excluded = new HashSet<string>(detection.ExcludedFiles.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        bool IsPaletteFile(string f) => excluded.Contains(Path.GetFullPath(f));

        // 路徑篩選（1.12 的 --exclude／--only、config 的 exclude）。
        // ⚠ 篩的是「走樹的清單」，不是「讀檔的清單」：色盤（PaletteDetector）、具名 Style（StyleIndex）
        //   與轉換器索引在上面就建好了，掃的是全專案。這個順序是刻意的 —— 反過來（連索引都篩）會讓
        //   排除一份主題字典就把它定義的顏色全部變成 unresolved，覆蓋率無聲崩掉。
        //   這樣篩還有一個好處：配對數、unresolved、覆蓋率自然只算留下來的檔，不必在事後重算
        //   （也算不出來 —— Pairs 是一個整數，沒有逐檔歸屬）。
        string RelOf(string full) => Path.GetRelativePath(root, full).Replace(Path.DirectorySeparatorChar, '/');
        var skipByFilter = new HashSet<string>(StringComparer.Ordinal);
        var unmatchedOnly = new List<string>();
        {
            var excludes = auditor._cfg.Excludes.ToList();
            var onlys = auditor._cfg.Only.Select(Given).ToList();
            var hit = new bool[onlys.Count];
            foreach (var f in all)
            {
                var rel = RelOf(f);
                if (excludes.Any(x => rel.Contains(x, StringComparison.OrdinalIgnoreCase))) { skipByFilter.Add(f); continue; }
                if (onlys.Count == 0) continue;
                var any = false;
                for (var k = 0; k < onlys.Count; k++)
                    // 檔案本身，或那個資料夾底下。整段比對（Dialogs 不吃 DialogsOld 的檔），不分大小寫（Windows）
                    if (string.Equals(rel, onlys[k], StringComparison.OrdinalIgnoreCase) ||
                        rel.StartsWith(onlys[k] + "/", StringComparison.OrdinalIgnoreCase)) { hit[k] = true; any = true; }
                if (!any) skipByFilter.Add(f);
            }
            // 對不到任何檔的 --only 是**輸入錯誤**，不是「那就都不報」：路徑打錯 → 0 筆 finding → exit 0，
            // 一個綠燈的假通過。（同 UnmatchedLayoutNames 的道理，但那個只是警告 —— 它不會讓稽核範圍縮到零。）
            for (var k = 0; k < onlys.Count; k++) if (!hit[k]) unmatchedOnly.Add(auditor._cfg.Only[k]);

            // root 底下的絕對路徑也要收（--only 吃得到 shell 展開出來的完整路徑）
            string Given(string given) => (Path.IsPathRooted(given) ? RelOf(Path.GetFullPath(given)) : given.Replace(Path.DirectorySeparatorChar, '/')).TrimEnd('/');
        }
        var files = all.Where(f => !IsPaletteFile(f) && !skipByFilter.Contains(f)).ToList();

        // 色盤檔不是畫面（不算進 files），但裡面的東西一樣要稽核：Style 在定義處檢查（鏈路徑看到「字與底出自
        // 同一個 Style 節點」就略過、交給 WalkStyles），DataTemplate／ControlTemplate 照樣走樹 —— 舊版整檔不走樹，
        // 同一份字典只因為多了一個 keyed brush，裡面的模板就從報告與所有計數器消失。
        int walked = 0, unparsed = 0;
        foreach (var f in all)
        {
            var paletteFile = IsPaletteFile(f);
            XDocument doc;
            // 報告用 repo 相對路徑（正斜線）：只給檔名的話，MVVM 專案的同名檔
            // （ItemView.xaml）無法定位，baseline 的鍵還會跨資料夾互相污染。
            // 正斜線讓 baseline 跨 OS 可攜（Windows 本機寫、Linux CI 讀）。
            var name = Path.GetRelativePath(root, f).Replace('\\', '/');
            // 被路徑篩選排掉的：連解析都不做。它不會進 ParseErrors、也不會進 NonWpfFiles ——
            // 「沒看」就不要在報告裡占一格，更不要記成「看過了沒問題」（憲法第 2 條的兩面）
            if (skipByFilter.Contains(f)) continue;
            // 不是這次稽核的方言：不稽核、點名（見 _nonWpf 的說明與 DialectScope）。
            // ⚠ 擺在**解析之前** —— 底下每一段（ThemeMode、色盤、走樹、WalkStyles、CountStateColors）
            //   讀的都是這次稽核那個方言的語意，先走掉哪一段都是拿別的框架的標記去餵它。
            // ⚠ 判定在 DialectScope 裡**一次算完整個專案**，不是逐檔各自判：色盤與四個索引
            //   在這個迴圈之前就建好了，它們要跟這裡看到的是同一份答案。1.12 逐檔判的時候
            //   那四個索引根本沒走到閘門，於是 Avalonia 專案自己的色票鍵一個都進不了色盤。
            if (!scope.Includes(f))
            {
                auditor._nonWpf.Add($"{name}: {scope.Others[Path.GetFullPath(f)]}");
                continue;
            }
            walked++;
            try { doc = scope.Load(f, LoadOptions.SetLineInfo); }
            catch (Exception ex)
            {
                // 解析失敗不能靜默跳過 —— 檔案從報告裡消失就是靜默退化（規劃書 8.1 規則 3）。
                // ⚠ 只列出來還不夠：讀不進來的檔不在配對也不在 unresolved 裡，覆蓋率看不到它 ——
                //   所以另外數（unparsed），讓剖析成功率那道門（exit 3）擋「幾乎全讀不進來還說全過」
                auditor._parseErrors.Add($"{name}: {ex.Message}");
                unparsed++;
                continue;
            }
            if (doc.Root is not null)
            {
                // WPF 自己的 Fluent 主題(.NET 9+ 的 ThemeMode):色票在框架裡,不在這個 repo 的 XAML 裡。
                // 記下來只為了讓覆蓋率提示講對話 —— 不然它會把人送去找第三方主題庫的 brush 鍵,
                // 而這種專案根本沒有那個鍵(Cornea 實例:5 個 XAML、0 組配對,提示叫他設 MahApps 的鍵)。
                if (auditor._themeMode is null &&
                    doc.Root.Name.LocalName is "Application" or "Window" &&
                    doc.Root.Attribute("ThemeMode")?.Value is { Length: > 0 } themeMode)
                {
                    auditor._themeMode = themeMode;
                }


                auditor._curFile = f;
                // 多 App repo:這個檔案屬於哪個 App,就用哪個 App 的色盤
                // (單 App 或無作用域資訊時 PaletteFor 回傳全域色盤,行為不變)
                // 只屬於一個主題的字典（色盤來自分開的深／淺 XAML 字典時）：兩欄都用那個主題的色票，
                // findings 標 Theme（那個主題）—— 拿 Dark.xaml 的 Style 配淺色色票是執行期不存在的組合。
                // 不限色盤檔：不含色票的主題檔（Themes/Dark/Styles.xaml）一樣只屬於那個主題
                var side = detection.SideOf(f);
                // 只有別的畫面定義的區域鍵，這個檔看不到
                var basePal = VisibleIn(detection.PaletteFor(f), f);
                auditor._pal = side is { } s ? auditor.SideView(basePal, s) : basePal;
                auditor._curSide = side;
                // 畫面檔自己的區域 brush 在那個畫面裡蓋過全域（見 MergedXamlPalette 的區域層）
                if (!paletteFile && PaletteDetector.LocalOverrides(f, basePal) is { Count: > 0 } local)
                    auditor._pal = WithLocalOverrides(auditor._pal, local);
                auditor.Walk(doc.Root, default, name, 1.0, suppressedBy: null);
                auditor.WalkStyles(doc, name);
                // 盲區的計數器：不評、只點名（整份文件掃一次 —— VSM 可以掛在元素上、Style 裡、模板裡）
                auditor.CountStateColors(doc, name);
            }
        }

        var result = new AuditResult
        {
            Detection = detection,
            ThemeMode = auditor._themeMode,
            // ⚠ 從色盤偵測那邊讀,不要自己再掃一次 —— 兩邊各掃各的會得到不同的答案
            //   (MaaAssistantArknights 同時用 MaterialDesign 與 HandyControl,色盤補了一個、提示說另一個)
            ThemeLibraries = detection.Libraries,
            FileCount = files.Count,
            UnmatchedOnly = unmatchedOnly,
            Findings = auditor._findings,
            Pairs = auditor._pairs,
            Unresolved = auditor._unresolved,
            UnresolvedBy = auditor._unresolvedBy,
            UnresolvedSites = auditor._unresolvedSites,
            TranslucentOverNothing = auditor._translucentOverNothing,
            Skipped = auditor._skipped,
            DeadForeground = auditor._deadFg,
            DisabledExempt = auditor._disabled,
            ParseErrors = auditor._parseErrors,
            XamlFilesWalked = walked,
            XamlFilesUnparsed = unparsed,
            NonWpfFiles = auditor._nonWpf,
            AuditedDialect = scope.AuditedName,
            Suppressed = auditor._suppressed,
            SuppressedReasons = auditor._suppressedReasons,
            ConverterPairs = auditor._converterPairs,
            UiComponentPairs = auditor._uiComponentPairs,
            ConvertersUsed = auditor._converters?.Used.Select(u => new ConverterUse(u.Key, u.Info)).ToList(),
            StateColors = auditor._stateColors,
            InvalidIgnores = auditor._invalidIgnores,
            Config = auditor._cfg,
            UnmatchedLayoutNames = auditor._cfg.Layout.Overlap.Concat(auditor._cfg.Layout.SideBySide)
                .Where(n => !auditor._walkedNames.Contains(n)).Distinct(StringComparer.Ordinal).ToList(),
        };
        Grader.Grade(result);
        return result;
    }

    // 遞迴走訪：bg 是目前生效的背景（最後一個非 transparent 的）。
    //
    // op = 累積的 Opacity。WPF 的 Opacity 會往下乘到所有子元素，所以要一路帶著走。
    //
    // ⚠ 2026-07-30 開 App 實測才發現的盲區：CelFlow 畫布的提示文字沒指定 Foreground
    //   （繼承 Fg0 #EEEEEE），但有 Opacity="0.3"，螢幕上取樣到的是 #535353（2.45:1）。
    //   工具當時只看 Foreground 的色票值，回報「Fg0 = 16.28 ✓」—— 完全漏掉。
    //   Opacity 是繼「Foreground 色票」「背景 alpha」之後第三種讓文字變暗的方式。
    private readonly Dictionary<UnresolvedReason, int> _unresolvedBy = new();
    private readonly List<UnresolvedSite> _unresolvedSites = new();
    private readonly List<StateColorSite> _stateColors = new();
    /// <summary>
    /// 祖先元素的 Style 鏈帶下來的 <c>&lt;Style.Resources&gt;</c> 隱含樣式（1.5）—— 最後一個是最內層。
    /// WPF 修「全域隱含樣式蓋掉按鈕字色」的標準手法就是這個，看不到它等於看不到那個修正
    /// （Kindling 的 AccentBtn 實例，見 StyleIndex.Record.ScopedImplicit）。
    /// </summary>
    private readonly List<(StyleIndex.Merged? Dark, StyleIndex.Merged? Light)> _scopedStyles = new();

    /// <summary>作用中的 scoped 隱含樣式裡，這個型別最內層的那一條（兩個主題各一條；都沒有是 (null, null)）。</summary>
    private (StyleIndex.Merged? Dark, StyleIndex.Merged? Light) ScopedImplicitFor(string typeName, ThemeSide? dark, ThemeSide? light)
    {
        for (var i = _scopedStyles.Count - 1; i >= 0; i--)
        {
            var (od, ol) = _scopedStyles[i];
            var d = od is null ? null : _styles.ScopedImplicitChain(od, typeName, dark);
            var l = ol is null ? null : _styles.ScopedImplicitChain(ol, typeName, light);
            if (d is not null || l is not null) return (d, l);
        }
        return (null, null);
    }

    /// <summary>作用中的 scoped 隱含樣式裡，這個型別最內層的那一條（指定主題，1.10）。</summary>
    private StyleIndex.Merged? ScopedImplicitOne(string typeName, ThemeSide? side)
    {
        for (var i = _scopedStyles.Count - 1; i >= 0; i--)
        {
            var (od, ol) = _scopedStyles[i];
            var owner = (side == ThemeSide.Light ? ol : od) ?? od ?? ol;
            if (owner is null) continue;
            if (_styles.ScopedImplicitChain(owner, typeName, side) is { } m) return m;
        }
        return null;
    }

    /// <summary>
    /// 宿主的「字串內容」真正畫在什麼字色上（1.10）。null ＝照舊用宿主自己的 Foreground。
    ///
    /// <c>Content</c> 是字串時，ContentPresenter 自己產生一顆 TextBlock 來畫它 —— 而那顆 TextBlock
    /// 套得到的隱含樣式，它的 <c>Foreground</c> Setter 是「設在元素上」的值，贏過從宿主繼承來的字色。
    /// 所以宣告在 Style（或元素）上的 <c>Foreground="White"</c> 在畫面上完全沒有作用。
    /// ⚠ 這也是為什麼要分 App 層與畫面層（<see cref="StyleIndex.AppImplicitChain"/>）：模板產生的元素
    /// 查隱含樣式時跳過視覺樹，放在 <c>Window.Resources</c> 的同一份 Style 對它沒有作用。
    ///
    /// 查找順序＝WPF 的資源查找方向，最近的那一個贏：模板裡的 → 這條鏈的 <c>&lt;Style.Resources&gt;</c>
    /// → 祖先帶下來的 → App 層。最近的那一個**沒設** <c>Foreground</c> 就是「沒有人蓋掉」，
    /// 照舊繼承宿主的（回 null）。
    /// </summary>
    private ContentText StringContentForeground(StyleIndex.Merged chain, ThemeSide? side)
    {
        // 「模板裡有放內容的位置」是這條規則的證據：看得到那個機制才動手。看不到的（控制項的框架預設模板、
        // 元素自己帶的模板）維持 1.9 的答案 —— 盲區明文留在 ROADMAP，不拿推論去蓋掉元素寫的值
        if (chain.ContentTextType is not { } textType) return default;
        var near = _styles.ChainOf(chain.ContentTextStyle, textType, side)
                   ?? _styles.ScopedImplicitChain(chain, textType, side)
                   ?? ScopedImplicitOne(textType, side)
                   ?? AppImplicit(textType, side);
        if (near is null) return default;
        // 那條鏈自己的觸發器也會換字色（1.11）→ 哪個狀態成立靜態不可知（條件多半是 Binding），不評分。
        // ⚠ 停用態不算：那是 WCAG 1.4.3 豁免的狀態，基礎狀態的字色照舊是「正常狀態」的答案。
        // ⚠ 這一格是回報 2 的第一件：ZeroCel 照 1.10 的建議用 DataTrigger 把字色翻成白色（畫出來 6.93:1），
        //   而只看觸發前那個 Setter 的話，工具對**已經修好**的程式碼照舊報 2.66:1 的 fail
        if (near.States.Any(st => !st.Disabled && st.Set.ContainsKey("Foreground")))
            return new ContentText(null, UnresolvedReason.ContentStyleTrigger, near.Label);
        return new ContentText(near.Props.TryGetValue("Foreground", out var v) ? v.V : null, null, near.Label);
    }

    /// <summary>字串內容畫出來的字色（1.10／1.11）。<see cref="Fg"/> 非 null ＝換成這個值；
    /// <see cref="Why"/> 非 null ＝這一組算不出來，記這個原因（點名 <see cref="Where"/>）。</summary>
    private readonly record struct ContentText(string? Fg, UnresolvedReason? Why, string? Where);

    /// <summary>App 層的隱含樣式（1.10）。深淺兩份字典各宣告一個、而且字色寫法不同
    /// （或只有一側有）時回 null —— 那是「不知道」，拿其中一側的值填兩欄就是編造（同 <c>Walk</c> 的 implicitSame）。</summary>
    private StyleIndex.Merged? AppImplicit(string typeName, ThemeSide? side)
    {
        var s = side ?? _curSide;
        if (s is not null || !_styles.HasThemeSides) return _styles.AppImplicitChain(typeName, s);
        var d = _styles.AppImplicitChain(typeName, ThemeSide.Dark);
        var l = _styles.AppImplicitChain(typeName, ThemeSide.Light);
        if (d is null || l is null) return null;
        return Fg(d) == Fg(l) ? d : null;
        static string? Fg(StyleIndex.Merged m) => m.Props.TryGetValue("Foreground", out var v) ? v.V : null;
    }

    private static int LineOf(XElement el) => el is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;

    /// <summary>無法解析要連「為什麼、在哪裡、卡在哪個值」一起記 —— 只給總數的話，
    /// 使用者看不出 1373 組裡有 1295 組是同一個可補救的原因,更不知道去哪個檔修;
    /// unknown-key 點名鍵名之後,還是免費的死引用／打字錯誤偵測器。</summary>
    private void Unres(UnresolvedReason why, string file, int line, string value)
    {
        if (_chainOnce is not null && !_chainOnce.Add((why, value))) return;
        UnresCore(why, file, line, value);
    }

    private void UnresCore(UnresolvedReason why, string file, int line, string value)
    {
        _unresolved++;
        _unresolvedBy[why] = _unresolvedBy.GetValueOrDefault(why) + 1;
        _unresolvedSites.Add(new UnresolvedSite(why, file, line, value));
    }

    /// <summary>依解析結果分類;UnknownKey 以「鍵名」當 value,其餘用原始屬性值。
    /// 底是 Alpha（半透明的一層、底下什麼都沒有）另外計數給求救指引：rootBackground 對它一樣有用。</summary>
    private void Unres(Resolved r, string file, int line, string raw)
    {
        var why = r.Kind switch
        {
            ColorKind.UnknownKey => UnresolvedReason.UnknownPaletteKey,
            ColorKind.Alpha => UnresolvedReason.TranslucentUncomposited,
            ColorKind.SiblingContent => UnresolvedReason.OverSiblingContent,
            ColorKind.SelectorPainted => UnresolvedReason.AvaloniaSelector,
            // ⚠ 用既有那個原因，不要另立名字：它就是 template-painted
            ColorKind.TemplateLayerPainted => UnresolvedReason.TemplatePainted,
            _ => UnresolvedReason.BoundOrGradient,
        };
        var value = r.Kind == ColorKind.UnknownKey && r.Key is not null ? r.Key : raw;
        // ⚠ 去重要排在計數之前：同一組在同一次 GradeChain 裡第二次出現時，「疊在什麼都沒有上面」也不能再數一次
        if (_chainOnce is not null && !_chainOnce.Add((why, value))) return;
        if (r.Kind == ColorKind.Alpha) _translucentOverNothing++;
        UnresCore(why, file, line, value);
    }

    private void Walk(XElement el, Backdrop bd, string file, double op, string? suppressedBy)
    {
        _walkedNames.Add(el.Name.LocalName);
        // 模板（DataTemplate、ControlTemplate…）的內容繼承的是「套用它的地方」的字型，不是定義處的祖先 —— 進模板就從不知道開始
        var outerFont = _inheritedFont;
        if (el.Name.LocalName.EndsWith("Template", StringComparison.Ordinal) && !el.Name.LocalName.Contains('.')) _inheritedFont = null;
        // 歸給「壓掉它的那個註解」：一進入被壓掉的子樹就不再看裡面的註解，所以是最外層那一個
        if (suppressedBy is null && SuppressionOf(el, file) is { } reason) suppressedBy = reason;
        var opRaw = el.Attribute("Opacity")?.Value;
        // Opacity 也可能是 Binding；只處理字面數值，其餘維持原值
        if (opRaw is not null && ParseDouble(opRaw, out var opVal)) op *= opVal;

        // 元素套用的 Style（具名引用或 <X.Style> 行內）：底色與觸發態的另一個來源。
        // 色盤來自分開的深／淺字典時，同 key 的 Style 依主題各自解析（StyleIndex.Build 的 sideOf）：Dark.xaml 與
        // Light.xaml 各定義一個 Chip，深色主題下用的是 Dark 的、淺色主題下是 Light 的 —— 拿 Dark 的 Chip 配淺色
        // 色票是執行期不存在的組合（審查素材 b4use）。兩個主題解析到不同的鏈時（perSide），各自只評自己那一側
        var splitThemes = _styles.HasThemeSides && _curSide is null;
        var chain = _styles.GetElementChain(el, _curFile, splitThemes ? ThemeSide.Dark : _curSide);
        var chainLight = splitThemes ? _styles.GetElementChain(el, _curFile, ThemeSide.Light) : chain;
        var perSide = splitThemes && (chain?.SideSpecific == true || chainLight?.SideSpecific == true);
        if (!perSide) chainLight = chain;

        // 逐狀態路徑的底要畫在「更新前」的祖先底上 —— 下面的更新會把元素自己的底先畫一次，
        // 逐狀態再畫就是疊兩層
        var ancestorBd = bd;

        // ── 隱含樣式（1.5）：無 x:Key、TargetType 是這個型別的 Style，自動套用到每個實例 ──
        // WPF 只在元素**沒有自己的 Style** 時套用隱含樣式，所以 chain 是 null 才查（兩個主題各自判斷）。
        // 1.4 之前只補「檔案根元素的背景」那一格（理由見 StyleIndex.ImplicitRootBackground）；1.5 起
        // 每個元素的底與字色都查得到它，1.6 起連觸發態都走同一條鏈路徑（見下面的評分分派）。
        // 查找順序 = WPF 的資源查找方向：祖先元素的 Style 帶下來的 <Style.Resources>（最內層優先）
        // 勝過檔案／全域的隱含樣式 —— 它離元素更近
        var darkSide = splitThemes ? ThemeSide.Dark : _curSide;
        var (scopedDark, scopedLight) = ScopedImplicitFor(el.Name.LocalName, darkSide, ThemeSide.Light);
        var implicitChain = chain is null
            ? scopedDark ?? _styles.GetImplicitChain(el.Name.LocalName, _curFile, LineOf(el), darkSide) : null;
        var implicitLight = splitThemes
            ? (chainLight is null ? scopedLight ?? _styles.GetImplicitChain(el.Name.LocalName, _curFile, LineOf(el), ThemeSide.Light) : null)
            : implicitChain;
        // 兩個主題解析到的是同一個隱含樣式嗎（Dark.xaml 與 Light.xaml 各宣告一個 → 不是，各評各的，
        // 同具名 Style 的 perSide）。⚠ 只有一側解析得到時兩邊都不走鏈路徑（見下面的評分分派）：
        // 「這個主題沒有隱含樣式」＝元素用控制項預設值，本工具不模擬那個，拿另一側的字色填就是編造
        var implicitSame = !splitThemes ||
            (implicitChain?.SideSpecific != true && implicitLight?.SideSpecific != true &&
             (implicitChain is null) == (implicitLight is null));

        var localBgRaw = XamlBrush.Read(el, "Background");
        var ownTemplateEl = HasOwnTemplate(el);
        // 元素自己那份模板的分層（1.13）。只在真的有 <X.Template> 時非空，算一次給下面用
        var ownLayers = ownTemplateEl ? _styles.OwnTemplateLayers(el, _curFile) : [];
        // 模板有一層畫在內容底下、而內容自己也畫底（2.3）：字落在哪一層靜態分不出來 → 不知道，不穿透
        var ownHidden = ownTemplateEl && ownLayers.Count == 0 && _styles.OwnTemplateHiddenByContent(el, _curFile);
        // 宿主自己的那個屬性（同 GradeChain 的 HostProp，少了觸發 Setter —— 樹走訪只看穩態）
        string? HostPropFor(StyleIndex.Merged? ch, string p) => XamlBrush.Read(el, p)
            ?? (ch is not null && ch.Props.TryGetValue(p, out var v) ? v.V : null);
        string? BackgroundOf(StyleIndex.Merged? ch, StyleIndex.Merged? im, ThemeSide? side)
        {
            // 優先序同 GradeChain：元素自己的 Background → Style 的 Setter → 模板裡放內容的那一層（1.6）
            // → 模板根。⚠ 模板那一層一定要排在宿主的 Background 後面，理由見 GradeChain 的同一段。
            var own = localBgRaw
                    ?? (ch is not null && ch.Props.TryGetValue("Background", out var chainBg) ? chainBg.V : null);
            if (own is not null) return own;
            // 標記裡的子元素放進模板的 ContentPresenter，所以它們的底是那一層（1.6）。
            // 元素自己換掉模板時 Style 那份模板沒在用（同 GradeChain 的 ownTemplate）
            if (!ownTemplateEl)
            {
                if (ch is { TemplateLayers.Count: > 0 }) return PrimaryTemplateLayer(ch, p => HostPropFor(ch, p));
                if (ch?.TemplateRootBg is { } rootBg) return rootBg; // 模板根的背景管到內容
            }
            // 元素自己寫在標記裡那份模板畫的底（1.13）。⚠ 這一步不能省：少了它，「Style 那份模板
            //   不算」之後就直接穿透到祖先，而元素自己那份模板明明就在標記裡 —— 實證會產生假綠燈
            //   （見 StyleIndex.OwnTemplateLayers）。模板裡沒有一層畫底時回空清單，照舊穿透。
            else if (ownLayers.Count > 0)
                return PrimaryTemplateLayer(ownLayers, p => XamlBrush.Read(el, p));
            // 模板那一層被內容擋掉了（StyleIndex.OwnTemplateHiddenByContent）。⚠ 2.2 之前這裡穿透到祖先，
            //   而祖先那一層執行期被模板整個蓋住 —— 拿它算出來的是一個很篤定、但螢幕上不存在的比值。
            //   內容自己畫底的那棵子樹照樣走到自己的底（樹走訪會在那顆 Border 上更新 bd），不受這一刀影響
            else if (ownHidden)
                return ColorResolver.TemplateLayerMark + el.Name.LocalName;
            // 隱含樣式的底（元素沒有自己的 Style 時才套 —— im 只在那種情況下非 null）。
            // ⚠ `{TemplateBinding Background}` 不算「一個看不懂的顏色」：它的意思是「控制項自己的 Background」，
            //   而那一格上面已經查過了（Props["Background"]）。沒設就是 WPF 的預設（實質上沒有底），
            //   所以要往祖先穿透，不是記成解析不出來。
            //   實測：少了這一條，ScreenToGif 的 Editor.xaml 有 163 處原本評得出來的配對變成 unresolved
            //   —— 數字看起來「誠實」，實際上是把算得出來的答案丟掉。
            var impl = NotTemplateBound(im is not null && im.Props.TryGetValue("Background", out var implBg) ? implBg.V : null);
            if (impl is not null) return impl;
            if (im is { TemplateLayers.Count: > 0 }) return PrimaryTemplateLayer(im, p => HostPropFor(im, p));
            impl = NotTemplateBound(im?.TemplateRootBg);
            if (impl is not null) return impl;
            // Avalonia 的選擇器樣式（<Style Selector="^.Flat">）—— **一定要排在穿透到祖先之前**。
            // ⚠ 這一刀擋的是實查到的假警報，不是補一個功能：讀不到選擇器樣式的時候，
            //   <Button Classes="Rounded Flat"> 被當成「沒有底」，裡面的白字就被配到祖父層的底，
            //   報出一個手算也對、但執行期不存在的 light 1.03:1（SukiUI TextBox.axaml:96 實例）。
            // ⚠ 排在元素自己的 Background、Style 鏈與模板分層**後面**：那些是事實，這個是索引推論。
            //   同「模板那一層一定要排在宿主的 Background 後面」的理由。
            var sp = _avStyles.For(el.Name.LocalName, AvaloniaStyles.ClassesOf(el), "Background");
            if (sp.Known) return sp.Value;
            // 可能被畫、算不出來 → 記號讓它走 unresolved（avalonia-selector），
            // **不穿透** —— 穿透得到的那個底在執行期不存在
            if (sp.Ambiguous)
                return (sp.Template ? ColorResolver.TemplateLayerMark : ColorResolver.SelectorPaintedMark)
                       + el.Name.LocalName;
            // 根元素保留 1.4 的路徑：有自己的 Style 但那個 Style 沒設底時也查隱含樣式。
            // ⚠ 不要「順手收斂」成只走上面那條 —— 那會讓這形狀的底消失，既有的 finding 跟著不見
            return el.Parent is null
                    ? _styles.ImplicitRootBackground(el.Name.LocalName, _curFile, LineOf(el), side)
                      // 最後一層地板：config 的 rootBackground —— 主題函式庫使用者的逃生口
                      // （視窗底色鍵在 repo、把它連到視窗的隱含樣式在 NuGet 套件裡:
                      //   工具看不到、使用者知道。使用者宣告的就是事實）
                      ?? NormalizedRootBackground
                    : null;
        }
        var bgVal = BackgroundOf(chain, implicitChain, splitThemes ? ThemeSide.Dark : _curSide);
        var bgValLight = splitThemes ? BackgroundOf(chainLight, implicitLight, ThemeSide.Light) : bgVal;
        bd = bgVal == bgValLight
            ? NextBackground(bgVal, _pal, bd, op)
            // 兩個主題的底來自不同的 Style（或不同的隱含樣式）：各自在自己的主題視圖裡算，再拼回深淺兩欄
            : BothThemes(NextBackground(bgVal, SideView(_pal, ThemeSide.Dark), OnSide(bd, ThemeSide.Dark), op),
                         NextBackground(bgValLight, SideView(_pal, ThemeSide.Light), OnSide(bd, ThemeSide.Light), op));

        // ── 元素 × Style 鏈的逐狀態檢查（具名 Style 底色盲區）──
        // CelFlow 實證：刪除鈕 Foreground=RedL 配 BasedOn=DarkBtn，DarkBtn 的底是
        // Bg3、hover Bg4 —— 樹走訪看不到 Style 的底色會誤落到祖先卡片的 Bg2，
        // 低估實況；「忽略」鈕（Fg1 疊 Border0/Border1）則整組漏掉。
        // Foreground 一律由這裡接手，避免與下面的舊路徑重複輸出。perSide 時某一個主題下沒有這個 Style
        // （StaticResource 在那個主題下根本解析不到）＝那個主題下這組不存在，不評
        var handledFg = chain is not null || chainLight is not null;
        if (perSide)
        {
            // 只在一個主題定義的 Style key：另一個主題下這個元素的樣子工具不知道（StaticResource 會丟例外、
            // DynamicResource 退回預設樣式）—— 不評，但要計數。⚠ 92520b2 那一側整組靜默消失（審查最後一輪 5）。
            // 兩種形狀：Style="{StaticResource K}" 的 K 在那個主題找不到（鏈是 null），或鏈上的 BasedOn 在那個主題找不到、
            // 在另一個主題找得到（行內 Style BasedOn K）。⚠ 1.2 之前後者照樣評：缺基底的鏈沒有底，字配到祖先的底 ——
            // 那個主題下根本不存在的組合。1.2 之前前者記 unknown-palette-key（K 不是色票的鍵）
            var missingDark = chain is null ? StyleKeyOf(el) : OnlyInOtherTheme(chain, chainLight);
            var missingLight = chainLight is null ? StyleKeyOf(el) : OnlyInOtherTheme(chainLight, chain);
            if (chain is not null && missingDark is null) GradeChain(el, chain, ThemeSide.Dark, bd, ancestorBd, localBgRaw, file, op, suppressedBy);
            if (chainLight is not null && missingLight is null) GradeChain(el, chainLight, ThemeSide.Light, bd, ancestorBd, localBgRaw, file, op, suppressedBy);
            if ((missingDark ?? missingLight) is { } styleKey)
                Unres(UnresolvedReason.UnknownStyleKey, file, LineOf(el), styleKey);
        }
        else if (chain is not null) GradeChain(el, chain, null, bd, ancestorBd, localBgRaw, file, op, suppressedBy);
        // ── 隱含樣式也走鏈路徑（1.6）──
        // 1.5 刻意只取基礎 Setter，理由是走鏈路徑會讓 finding 的 element 標籤從 `TextBlock` 變成
        // `TextBlock⊕Style[implicit TextBlock]/base`，也就是 baseline 的鍵變了。1.6 遞增
        // Baseline.KeyVersion 把這件事一次做完，所以隱含樣式的觸發態（hover、選取…）現在也評得到。
        // ⚠ 只有「真的會影響顏色」的隱含樣式才走這條：只設 Margin／FontSize 的隱含樣式不該讓每一筆
        //   finding 的 element 都掛上 ⊕Style[implicit …]，那只是噪音，而且白白動掉一批鍵
        else if (implicitSame ? AffectsColour(implicitChain)
                             : AffectsColour(implicitChain) && AffectsColour(implicitLight))
        {
            if (implicitSame) GradeChain(el, implicitChain!, null, bd, ancestorBd, localBgRaw, file, op, suppressedBy);
            else
            {
                GradeChain(el, implicitChain!, ThemeSide.Dark, bd, ancestorBd, localBgRaw, file, op, suppressedBy);
                GradeChain(el, implicitLight!, ThemeSide.Light, bd, ancestorBd, localBgRaw, file, op, suppressedBy);
            }
            handledFg = true;
        }

        // ── 字色是繼承來的（1.10）──
        // 文字元素有自己的 Style，而那條鏈一個 Foreground 都沒設、自己也沒寫：WPF 往祖先找繼承值，
        // 最後落到控制項的系統預設（<ToggleButton> 沒套樣式時是 ControlText 近黑）。本工具不模擬繼承、
        // 也不模擬控制項預設值 —— 但 1.9 之前這一組是**靜默消失**的：沒有 finding、沒有 unresolved、
        // 覆蓋率照樣 100%。ZeroCel 的圖層眼睛（深色主題下 1.21:1）就是這樣被漏掉的。
        // ⚠ 有自己的 Style 才算：元素沒有 Style 時隱含樣式還有機會給字色，而「連隱含樣式也沒有」
        //   是另一個量級的形狀（語料 7351 處），那要有繼承模型才評得出來，見 ROADMAP
        if (IsLeafText(el.Name.LocalName) && XamlBrush.Read(el, "Foreground") is null &&
            (chain ?? chainLight) is { } colourless &&
            NoForegroundAnywhere(chain) && NoForegroundAnywhere(chainLight))
            // 點名「元素 ⊕ 那個樣式」而不是只點元素：要去修的是那個樣式（它沒設字色），
            // 一個檔裡好幾個不同的樣式是不同的鍵。unresolved 的鍵是 file|reason|value
            Unres(UnresolvedReason.InheritedForeground, file, LineOf(el),
                $"{el.Name.LocalName}⊕{colourless.Label}");

        if (_cfg.NonText.UiComponents) GradeUiComponent(el, chain, chainLight, splitThemes, ancestorBd, localBgRaw, file, op, suppressedBy);

        // 這個元素的字型（WPF 優先序：本地 > Style > 隱含樣式 > 繼承）—— 它自己的 Foreground／Fill 用它評，子元素繼承它
        var elementFont = LocalFontFamily(el) ?? ChainFont(chain) ?? ChainFont(chainLight)
                          ?? ChainFont(implicitChain) ?? ChainFont(implicitLight) ?? _inheritedFont;
        // ⚠ 推在「走子元素之前」：Style.Resources 管的是套了這個 Style 的元素的**內容**，不是元素自己
        var pushed = (chain?.ScopedImplicit.Count > 0 || chainLight?.ScopedImplicit.Count > 0)
                     || (implicitChain?.ScopedImplicit.Count > 0 || implicitLight?.ScopedImplicit.Count > 0);
        if (pushed) _scopedStyles.Add((chain ?? implicitChain, chainLight ?? implicitLight));
        WalkForegroundAndChildren(el, bd, file, op, suppressedBy, handledFg, elementFont, implicitChain);
        if (pushed) _scopedStyles.RemoveAt(_scopedStyles.Count - 1);
        _inheritedFont = outerFont;
    }

    /// <summary>「Foreground 就是這個元素的文字本身」的元素（1.10）——
    /// Button／CheckBox 之類不算：它們的 Foreground 是給內容繼承的，內容自己會被走到。</summary>
    private static readonly string[] LeafTextEls =
        ["TextBlock", "Run", "AccessText", "Label", "TextBox", "PasswordBox", "RichTextBox", "Hyperlink"];

    /// <summary>後綴比對，同 <see cref="IsNonTextElement"/>（衍生控制項 MetroTextBox 之類也算）。</summary>
    private static bool IsLeafText(string localName) => LeafTextEls.Any(localName.EndsWith);

    /// <summary>這條鏈（含 BasedOn 與每個觸發態）一個 Foreground 都沒設；null 的鏈當成「沒設」。</summary>
    private static bool NoForegroundAnywhere(StyleIndex.Merged? m)
        => m is null || (!m.Props.ContainsKey("Foreground") && !m.States.Any(s => s.Set.ContainsKey("Foreground")));

    /// <summary>這個隱含樣式會不會改到顏色（1.6）：基礎 Setter 或任何觸發態動到 Foreground／Background，
    /// 或它帶模板（模板裡那幾層就是底）。只設 Margin／FontSize 的隱含樣式不走鏈路徑 ——
    /// 走了只會讓每一筆 finding 的 element 都掛上 ⊕Style[implicit …]，白白動掉一批 baseline 的鍵。</summary>
    private static bool AffectsColour(StyleIndex.Merged? m)
        => m is not null &&
           (m.Props.ContainsKey("Foreground") || m.Props.ContainsKey("Background") ||
            m.TemplateRootBg is not null || m.TemplateLayers.Count > 0 ||
            m.States.Any(s => s.Set.ContainsKey("Foreground") || s.Set.ContainsKey("Background")));

    /// <summary>這一側的鏈缺了一個 BasedOn 基底，而另一側找得到它（另一側沒缺、或缺的是別的）—— 那個基底只定義在另一個主題。
    /// 兩側缺同一個（外部函式庫的基底之類，哪個主題都找不到）不算：照舊略過缺的那一層。</summary>
    private static string? OnlyInOtherTheme(StyleIndex.Merged mine, StyleIndex.Merged? other)
        => mine.MissingBase is { } k && other is not null && other.MissingBase != k ? k : null;

    // ── 元素 Opacity 的群組 ──
    //
    // WPF 的 Opacity 是「整棵子樹先畫成一層、再以那個透明度整層疊到底下」。底（Background）畫在那一層裡時，
    // 它跟字一起變淡。⚠ 舊版只把字以累乘的 alpha 疊到底上、底仍當不透明 —— Opacity 寫在提供底色的元素上
    // 或更上層時算錯，而且會藏 fail：白底上 Opacity 0.5 的黑 Border 裡的白字，實際是白字配 #808080（3.95:1），
    // 報 5.32 ok（審查素材 math 第 6 行）。底只在 Opacity 群組外面（群組只包住字）時，舊算法才是對的。

    /// <summary>一個有畫東西的 Opacity 群組。Ratio：這一層相對上一層的透明度；
    /// Under：上一層在這一層底下的顏色（null = 上一層那裡還沒畫東西）。</summary>
    private sealed record OpacityGroup(double Ratio, Resolved? Under, OpacityGroup? Parent);

    /// <summary>目前的底：最內層群組裡畫到的顏色（null = 還沒畫東西），與它所在的群組鏈。
    /// 群組鏈是 null 時 Bg 就是螢幕上的顏色（與舊版的 bg 相同）。</summary>
    private readonly record struct Backdrop(Resolved? Bg, OpacityGroup? Group);

    private static double GroupOpacity(OpacityGroup? g)
    {
        var o = 1.0;
        for (; g is not null; g = g.Parent) o *= g.Ratio;
        return o;
    }

    private static bool IsOpaque(Resolved? r) => r is { Kind: ColorKind.Hard or ColorKind.Soft };
    private static bool IsUnknowable(Resolved? r) => r is { Kind: ColorKind.Other or ColorKind.UnknownKey or ColorKind.SiblingContent or ColorKind.SelectorPainted or ColorKind.TemplateLayerPainted };
    /// <summary>
    /// 背景在報告與 baseline 鍵裡的寫法，一套到底：色票 <c>{Key}</c>、字面色 <c>#RRGGBB</c>／<c>#AARRGGBB</c>、
    /// 合成的底 <c>A over B</c>（每一層用同一套寫法，不包外層大括號）、兩個主題不同 <c>A (dark) / B (light)</c>。
    /// ⚠ 1.0 之前合成的底把原始寫法與 {Key} 混用、外面再包一層（<c>{{DynamicResource SelectionHi} over {Bg1}}</c>、
    ///   <c>{#8000 over #FFFFFF}</c>）。這段描述屬稽核語意（凍結宣告不凍結它的格式），但寫法要一致。
    /// </summary>
    private static string LabelOf(Resolved r) => r.Composite
        ?? (r.Key is not null ? "{" + r.Key + "}"
            : r.Kind == ColorKind.Alpha && r.Rgb is not null ? HexWithAlpha(r.Alpha, r.Rgb)
            : r.Dark ?? r.Rgb ?? r.Raw ?? "?");

    private static string HexWithAlpha(double alpha, string rgb)
        => "#" + ((int)Math.Round(Math.Clamp(alpha, 0, 1) * 255)).ToString("X2", CultureInfo.InvariantCulture) + rgb.TrimStart('#')[^6..];

    /// <summary>一側的像素 (rgb, alpha)；null（沒畫東西）是透明。</summary>
    private static (string? Rgb, double A) Px(Resolved? r, bool dark) => r switch
    {
        null => (null, 0),
        { Kind: ColorKind.Alpha } => dark ? (r.Rgb, r.Alpha) : (r.RgbLight, r.AlphaLight),
        _ => dark ? (r.Dark, 1) : (r.Light, 1),
    };

    /// <summary>top（alpha 已含所有透明度）疊在 bottom 上 —— 標準的 over，sRGB 混合（與 Wcag.Composite 同一套）。</summary>
    private static (string? Rgb, double A) Over((string? Rgb, double A) top, (string? Rgb, double A) bottom)
    {
        if (top.Rgb is null || top.A <= 0) return bottom;
        if (bottom.Rgb is null || bottom.A <= 0) return (top.Rgb, Math.Min(top.A, 1));
        if (bottom.A >= 0.999) return (top.A >= 0.999 ? top.Rgb : Wcag.Composite(top.Rgb, top.A, bottom.Rgb), 1);
        var a = top.A + bottom.A * (1 - top.A);
        var t = top.Rgb.TrimStart('#');
        var b = bottom.Rgb.TrimStart('#');
        if (t.Length == 8) t = t[2..];
        if (b.Length == 8) b = b[2..];
        var sb = new System.Text.StringBuilder("#");
        for (var i = 0; i < 3; i++)
        {
            var ct = Convert.ToInt32(t.Substring(i * 2, 2), 16);
            var cb = Convert.ToInt32(b.Substring(i * 2, 2), 16);
            sb.Append(((int)Math.Round((ct * top.A + cb * bottom.A * (1 - top.A)) / a)).ToString("X2", CultureInfo.InvariantCulture));
        }
        return (sb.ToString(), Math.Min(a, 1));
    }

    private static Resolved? FromPx((string? Rgb, double A) dark, (string? Rgb, double A) light, string? composite)
    {
        if (dark.Rgb is null && light.Rgb is null) return null;
        if (dark.A >= 0.999 && light.A >= 0.999) return new Resolved(ColorKind.Hard, dark.Rgb, light.Rgb, Composite: composite);
        return new Resolved(ColorKind.Alpha, Alpha: dark.A, Rgb: dark.Rgb ?? light.Rgb,
            AlphaLight: light.A, RgbLight: light.Rgb ?? dark.Rgb, Composite: composite);
    }

    /// <summary>元素自己的底（bgVal）畫到目前的底上（at = 元素的累乘透明度，含它自己的 Opacity）。</summary>
    private Backdrop NextBackground(string? bgVal, Palette pal, Backdrop bd, double at)
    {
        if (bgVal is null) return bd;
        var r = ResolveColour(bgVal, pal);
        if (r is null) return bd;
        // 底色來自 Binding / TemplateBinding / 漸層 —— 執行期才知道實際顏色。
        // 關鍵：不能「往上繼承祖先背景」，那會把子元素的文字色配到錯的底色上
        // （例：標籤徽章的底色綁使用者選的顏色，白字是對的，但繼承祖先會誤判成白配白）。
        // 標記為無法判定，子元素一律跳過。
        if (r.Kind == ColorKind.Other) r = new Resolved(ColorKind.Other, Raw: bgVal, Candidates: r.Candidates);
        return Paint(bd, at, r, bgVal);
    }

    // ── 轉換器的固定顏色（1.2，config 的 converters.constantBrushes）──
    //
    // Binding 經過「每條回傳路徑都是固定 Brush」的轉換器時，Resolved 照舊是 Other（看不懂），另外帶著候選色（Candidates）
    // 與它畫上去時底下那一層（PaintedOver）。一路往下傳成子元素的底；評分處（BackdropVariants）把它展開成每個候選各一個底 ——
    // 候選色重新畫在記下來的那一層上，所以半透明、Transparent 的候選、Opacity 群組、兩個主題都用原本那一套算法。
    // 中間任何一步會丟掉資訊的（半透明的東西疊在它上面、它在 Opacity 群組裡被變淡、兩個主題的底不同）就把候選拿掉（Lost）：
    // 照舊看不懂，不編一個比值。

    /// <summary>ColorResolver.Resolve，加上轉換器的候選色（沒打開或不是固定顏色的轉換器時與 Resolve 相同）。</summary>
    private Resolved? ResolveColour(string? raw, Palette pal)
    {
        var r = ColorResolver.Resolve(raw, pal);
        if (r is { Kind: ColorKind.Other } && raw is not null && _converters?.CandidatesFor(raw, _curFile) is { Count: > 0 } candidates)
            return r with { Raw = raw, Candidates = candidates };
        return r;
    }

    private static readonly Palette NoPalette = new();

    /// <summary>一個候選色本身（Hard、Alpha 或 Transparent）；報告裡的寫法是候選的標籤（ActiveBrush→On）。</summary>
    private static Resolved CandidateColour(ConverterCandidate c)
    {
        var r = ColorResolver.Resolve(c.Value, NoPalette) ?? new Resolved(ColorKind.Other, Raw: c.Value);
        return r.Kind is ColorKind.Hard or ColorKind.Alpha ? r with { Composite = c.Label } : r;
    }

    /// <summary>轉換器的字色：每個候選一個。看不見的候選（Transparent、alpha ≈ 0）各記一筆 skipped —— 跟一般的字色同一套。</summary>
    private List<(Resolved Fg, string Label, bool FromConverter)> VisibleForegrounds(Resolved fg, double op)
    {
        var list = new List<(Resolved, string, bool)>();
        foreach (var c in fg.Candidates!)
        {
            var r = CandidateColour(c);
            if (r.Kind is ColorKind.Transparent || op * VisibleAlpha(r) < 0.01) { _skipped++; continue; }
            list.Add((r, c.Label, true));
        }
        return list;
    }

    /// <summary>
    /// 評分用的底：平常是一個（螢幕上的顏色，可能是 null 或看不懂）；底的結構裡（目前那一層，或某個 Opacity 群組底下那一層）
    /// 有一個固定顏色的轉換器時，每個候選色各一個 —— 候選畫回那一層、再照原本的算法一層一層疊出去（Screen），
    /// 所以疊在它上面的 Opacity 群組照樣算得對。兩個不同的轉換器（組合不知道），或每個候選都還是被別的東西卡住，就照舊一個。
    /// </summary>
    private static List<(Backdrop Bd, Resolved? Bg, bool FromConverter)> BackdropVariants(Backdrop bd)
    {
        var bg = Screen(bd);
        var found = new List<IReadOnlyList<ConverterCandidate>>();
        void Look(Resolved? r) { if (r?.Candidates is { } c && !found.Any(f => ReferenceEquals(f, c))) found.Add(c); }
        Look(bd.Bg);
        for (var g = bd.Group; g is not null; g = g.Parent) Look(g.Under);
        if (found is not [var candidates]) return [(bd, bg, false)];
        var list = new List<(Backdrop, Resolved?, bool)>(candidates.Count);
        foreach (var c in candidates)
        {
            var painted = CandidateColour(c);
            var variant = Substitute(bd, candidates, r => painted.Kind == ColorKind.Transparent
                ? r.PaintedOver
                : PaintOver(painted, c.Label, r.PaintedOver, r.PaintedInGroup));
            list.Add((variant, Screen(variant), true));
        }
        // 每個候選都還是看不懂（疊在別的 Binding 上之類）：展開沒有幫助，照舊記一筆，不是每個候選各記一筆
        return list.All(v => IsUnknowable(v.Item2)) ? [(bd, bg, false)] : list;
    }

    /// <summary>底裡面帶著這組候選的那一層（目前的底、或某一層 Opacity 群組底下的那一層）換成 repaint 的結果。</summary>
    private static Backdrop Substitute(Backdrop b, IReadOnlyList<ConverterCandidate> candidates, Func<Resolved, Resolved?> repaint)
    {
        Resolved? Map(Resolved? r) => r is not null && ReferenceEquals(r.Candidates, candidates) ? repaint(r) : r;
        OpacityGroup? MapGroup(OpacityGroup? g) => g is null ? null : g with { Under = Map(g.Under), Parent = MapGroup(g.Parent) };
        return new Backdrop(Map(b.Bg), MapGroup(b.Group));
    }

    /// <summary>候選色展開不了了（有東西以半透明疊在它上面、它被 Opacity 群組變淡、兩個主題的底不一樣）：拿掉候選，照舊看不懂。</summary>
    private static Resolved? Lost(Resolved? r) => r?.Candidates is null ? r : r with { Candidates = null, PaintedOver = null };

    /// <summary>在累乘透明度 at（含畫它的元素自己的 Opacity）的位置畫上 painted（元素的底、Style 狀態的底、兄弟背板）。</summary>
    private static Backdrop Paint(Backdrop under, double at, Resolved painted, string label)
    {
        if (painted.Kind == ColorKind.Transparent) return under; // 穿透
        var gOp = GroupOpacity(under.Group);
        if (at < gOp - 0.001)
            // 畫在新的 Opacity 群組裡：那一層從透明開始畫，整層疊到目前的底上
            return new Backdrop(IsUnknowable(painted)
                                    // 轉換器的候選：畫在新的一層裡，底下是空的（展開時候選色畫在空的那一層上，再整層疊出去）
                                    ? painted.Candidates is null ? painted : painted with { PaintedOver = null, PaintedInGroup = true }
                                    : painted with { Raw = label },
                                new OpacityGroup(at / gOp, under.Bg, under.Group));
        return new Backdrop(PaintOver(painted, label, under.Bg, inGroup: under.Group is not null), under.Group);
    }

    /// <summary>同一層裡畫上去：不透明的蓋掉、看不懂的照實帶下去；半透明的疊在那一層已有的顏色上。</summary>
    private static Resolved? PaintOver(Resolved painted, string label, Resolved? layer, bool inGroup)
    {
        if (painted.Kind != ColorKind.Alpha)
            // 轉換器的候選：記下底下那一層，展開時候選色重新畫在它上面（半透明、Transparent 的候選才算得對）
            return painted.Candidates is null ? painted : painted with { PaintedOver = layer, PaintedInGroup = inGroup };
        // 那一層還沒畫東西：群組裡是透明（整層之後疊出去）；不在群組裡 = 底下什麼都沒有 —— 半透明的那一層本身
        // 往下傳（Alpha），後面的字記 translucent-uncomposited、點名它的值。
        // ⚠ 1.0 之前這裡回 null（維持「沒有底」），字一律記 no-ancestor-background，列舉裡的 translucent-uncomposited
        //   永遠不會出現（決策檔 L2，選項 A）
        if (layer is null) return painted with { Raw = label };
        if (IsUnknowable(layer)) return Lost(layer); // 半透明的一層疊在轉換器的底上：展開時拿不回這一層 → 照舊看不懂
        // 半透明遮罩：疊在目前生效的背景上算出實際顏色（WPF 以 sRGB 混合；半透明「色票」深淺各帶自己的 alpha）
        if (IsOpaque(layer))
            return new Resolved(ColorKind.Hard,
                Dark: Wcag.Composite(painted.Rgb!, painted.Alpha, layer.Dark!),
                Light: Wcag.Composite(painted.RgbLight!, painted.AlphaLight, layer.Light!),
                Composite: $"{LabelOf(painted)} over {LabelOf(layer)}");
        // 那一層本身是半透明的（群組裡、底下還沒有不透明的東西）
        return FromPx(Over(Px(painted, true), Px(layer, true)), Over(Px(painted, false), Px(layer, false)),
            $"{LabelOf(painted)} over {LabelOf(layer)}");
    }

    /// <summary>一層（群組）裡的像素以群組的透明度疊到上一層的 under 上。</summary>
    private static Resolved? GroupOver(Resolved? pix, double ratio, Resolved? under)
    {
        if (pix is null) return under;         // 這一層那裡沒畫東西：上一層不變
        if (IsUnknowable(pix)) return Lost(pix);     // 被群組變淡的轉換器底：展開不了
        if (IsUnknowable(under)) return Lost(under); // 疊到看不懂的底上（Binding 的底之類）= 看不懂
        var (pd, pl) = (Px(pix, true), Px(pix, false));
        var composite = string.Create(CultureInfo.InvariantCulture,
            $"{LabelOf(pix)} ×{Math.Round(ratio, 2)} over {(under is null ? "nothing" : LabelOf(under))}");
        return FromPx(Over((pd.Rgb, pd.A * ratio), Px(under, true)), Over((pl.Rgb, pl.A * ratio), Px(under, false)), composite);
    }

    /// <summary>螢幕上實際看到的底：最內層的顏色一層一層疊出去。不透明 = 解得出來；
    /// 半透明（Alpha）= 最外面沒有不透明的底；看不懂的照實交出。群組鏈是 null 時就是 Bg 本身（舊行為）。</summary>
    private static Resolved? Screen(Backdrop b)
    {
        var pix = b.Bg;
        for (var g = b.Group; g is not null; g = g.Parent) pix = GroupOver(pix, g.Ratio, g.Under);
        return pix;
    }

    /// <summary>字在螢幕上實際的顏色（深淺各自）。底不在任何 Opacity 群組裡時就是 <see cref="EffectiveForeground"/>
    /// （字以累乘的 alpha 疊在底上）。底在群組裡時，字先在底那一層裡疊 —— 透明度只算底以下那幾層的 Opacity ——
    /// 再跟底一起一層一層疊出去。呼叫端要先確認 Screen(b) 是不透明的顏色。</summary>
    private static (string Dark, string Light) TextOnScreen(Resolved fg, double op, Backdrop b)
    {
        if (b.Group is null) return EffectiveForeground(fg, op, b.Bg!);
        var q = Math.Min(1, op / GroupOpacity(b.Group));
        var (td, tl) = (Px(fg, true), Px(fg, false));
        var pix = FromPx(Over((td.Rgb, td.A * q), Px(b.Bg, true)), Over((tl.Rgb, tl.A * q), Px(b.Bg, false)), null);
        for (var g = b.Group; g is not null; g = g.Parent) pix = GroupOver(pix, g.Ratio, g.Under);
        return pix!.Kind == ColorKind.Alpha ? (pix.Rgb!, pix.RgbLight!) : (pix.Dark!, pix.Light!);
    }

    /// <summary>色盤值的單一主題投影：兩欄都用指定主題那一欄（配 <see cref="SideView"/> 用）。</summary>
    private static Resolved? OnSide(Resolved? r, ThemeSide side) => r is null ? null : side == ThemeSide.Dark
        ? r with { Light = r.Dark, RgbLight = r.Rgb, AlphaLight = r.Alpha, PaintedOver = OnSide(r.PaintedOver, side) }
        : r with { Dark = r.Light, Rgb = r.RgbLight, Alpha = r.AlphaLight, PaintedOver = OnSide(r.PaintedOver, side) };

    private static OpacityGroup? OnSide(OpacityGroup? g, ThemeSide side)
        => g is null ? null : g with { Under = OnSide(g.Under, side), Parent = OnSide(g.Parent, side) };

    private static Backdrop OnSide(Backdrop b, ThemeSide side) => new(OnSide(b.Bg, side), OnSide(b.Group, side));

    /// <summary>兩個主題各自算出的底拼回深淺兩欄。兩邊在同一個 op 底下畫，群組鏈的形狀一樣；唯一可能的差別是
    /// 一邊沒畫（透明）、另一邊在新的 Opacity 群組裡畫了 —— 先替沒畫的那邊補一層空群組，再逐層拼。</summary>
    private static Backdrop BothThemes(Backdrop dark, Backdrop light)
    {
        static int Depth(OpacityGroup? g) { var n = 0; for (; g is not null; g = g.Parent) n++; return n; }
        if (Depth(dark.Group) == Depth(light.Group) + 1)
            light = new Backdrop(null, new OpacityGroup(dark.Group!.Ratio, light.Bg, light.Group));
        else if (Depth(light.Group) == Depth(dark.Group) + 1)
            dark = new Backdrop(null, new OpacityGroup(light.Group!.Ratio, dark.Bg, dark.Group));
        return new Backdrop(BothThemes(dark.Bg, light.Bg, inGroup: dark.Group is not null), BothThemes(dark.Group, light.Group));
    }

    private static OpacityGroup? BothThemes(OpacityGroup? dark, OpacityGroup? light)
        => dark is null || light is null ? null
         : new OpacityGroup(dark.Ratio, BothThemes(dark.Under, light.Under, inGroup: dark.Parent is not null),
                            BothThemes(dark.Parent, light.Parent));

    /// <summary>兩個主題各自的一個顏色拼回深淺兩欄。不在群組裡時，任一側算不出來（沒有底、執行期才知道、
    /// 不在色盤、半透明沒得疊）就交出那一側的狀態 —— 後面的字計入 unresolved，不拿另一個主題的值補；
    /// 群組裡「沒畫東西」是透明，跟半透明一樣以 alpha 表示。</summary>
    private static Resolved? BothThemes(Resolved? dark, Resolved? light, bool inGroup)
    {
        if (!inGroup && (dark is null || light is null)) return null;
        // 轉換器的候選只在兩個主題是同一個轉換器的底時保留（底下那一層深淺各自拼回兩欄）；另一邊是別的顏色時，
        // 展開會拿深色那邊的底去蓋淺色那一欄 → 拿掉候選，照舊看不懂
        if (IsUnknowable(dark))
            return dark!.Candidates is not null && ReferenceEquals(dark.Candidates, light?.Candidates) && dark.PaintedInGroup == light!.PaintedInGroup
                ? dark with { PaintedOver = BothThemes(dark.PaintedOver, light.PaintedOver, dark.PaintedInGroup) }
                : Lost(dark);
        if (IsUnknowable(light)) return Lost(light);
        if (dark is null && light is null) return null;
        // 兩側同一個色票 → 照舊是那個鍵；寫法相同的合成 → 那段描述；不同 → 「A (dark) / B (light)」
        var dl = dark is null ? "nothing" : LabelOf(dark);
        var ll = light is null ? "nothing" : LabelOf(light);
        var key = dark is { Key: { } k, Composite: null } && light is { Composite: null } && light.Key == k ? k : null;
        var composite = key is not null ? null
            : dl == ll ? dark?.Composite ?? light?.Composite
            : $"{dl} (dark) / {ll} (light)";
        if (IsOpaque(dark) && IsOpaque(light))
        {
            var same = dark!.Kind == ColorKind.Hard && light!.Kind == ColorKind.Hard && dark.Dark == light.Light;
            return new Resolved(same ? ColorKind.Hard : ColorKind.Soft, Dark: dark.Dark, Light: light!.Light, Key: key, Composite: composite);
        }
        if (!inGroup) return !IsOpaque(dark) ? dark : light;
        return FromPx(Px(dark, true), Px(light, false), composite ?? (key is null ? null : "{" + key + "}"));
    }

    /// <summary>
    /// 模板裡那一層底的值，解析到宿主身上（1.6）。
    ///
    /// <c>{TemplateBinding P}</c> 不是「一個看不懂的顏色」，它的意思是「宿主自己的 P」—— 所以要回到元素與
    /// Style 鏈上查（<paramref name="hostProp"/>）。
    /// <c>Background</c> 查不到 ＝ 宿主沒設底，那一層實質上是透明的 → 穿透到祖先，不是看不懂
    /// （1.5 的規則：少了它，ScreenToGif 的 Editor.xaml 有 163 組算得出來的配對變成 unresolved）。
    /// 其他屬性查不到 ＝ 控制項自己的預設值（函式庫寫在 C# metadata 裡），靜態不可知 → Unknown。
    /// </summary>
    private static (string? V, bool Unknown) TemplateLayerValue(string? raw, Func<string, string?> hostProp)
    {
        if (raw is null) return (null, false);
        if (TemplateBoundProp().Match(raw.Trim()) is not { Success: true } m) return (raw, false);
        var p = m.Groups["p"].Value;
        var dot = p.LastIndexOf('.');
        if (dot >= 0) p = p[(dot + 1)..]; // Control.Background → Background
        var v = hostProp(p);
        return (v, v is null && p != "Background");
    }

    /// <summary>這個狀態下，模板裡放內容的那幾層各自的底（1.6）：值、要點名的原始寫法、是不是看不懂、來源。
    /// 「TargetName=模板根」的觸發 Setter 換掉的是根那一層（規則 13），更裡面的層不受影響。
    ///
    /// <c>Src</c> 是同源判定要的（字與底都出自同一個 Style 節點 → 定義處已經檢過）：被 TargetName 觸發 Setter
    /// 換掉的那一層，來源就是那個 Setter 的 Style 節點；其餘是 "tmpl"（寫在模板裡，定義處看不到）。
    /// ⚠ 一律標 "tmpl" 的話，Kindling CellDeleteBtn 那個 hover 形狀會在定義處與使用處各報一次。</summary>
    private static List<TemplateChoice> TemplateChoices(
        IReadOnlyList<StyleIndex.TemplateLayer> layers, StyleIndex.State st, Func<string, string?> hostProp)
    {
        var rooted = st.Set.TryGetValue("Background", out var v) && st.RootTargeted.Contains("Background");
        var list = new List<TemplateChoice>();
        foreach (var layer in layers)
        {
            var fromTrigger = layer.Root && rooted;
            var raw = fromTrigger ? v : layer.Bg;
            object? src = fromTrigger ? st.SetSrc["Background"] : "tmpl";
            string? under = null;
            var offChain = false;
            // ── 觸發器重畫了模板內部那一層 ──
            // 1.5 之前把那個 Setter 丟掉、照舊拿基礎狀態的底評分（編出來的數字）。現在看重畫的是不是
            // 正好在這個內容位置底下：最靠近字的那一個贏（它蓋在原本那一層上面）。
            // ⚠ 重畫的元素不在這條鏈上時照舊不評：可能在別的分支（跟這個位置無關），也可能在這條鏈上
            //   但撐不滿那一格 —— 靜態分不出來，所以維持 1.6 的誠實不知道。
            // ⚠ 條件是 UnknownLayer 而不是「LayerPaints 有東西」：OpacityMask、整個換掉 Template、
            //   另一份模板畫的那三種都讓這一層變成不可知，而它們不會留下任何可查的底 —— 用後者當條件的話
            //   那三種會拿基礎狀態的底評分，正好是 1.6 修掉的那個編造。
            if (!fromTrigger && st.UnknownLayer)
            {
                var hit = layer.Above?.FirstOrDefault(st.LayerPaints.ContainsKey);
                if (hit is not null)
                {
                    // 重畫的那一層在原本那一層「上面」：半透明時要疊在原本那一層上，不是疊在祖先上
                    under = layer.Bg;
                    raw = st.LayerPaints[hit];
                }
                else if (layer.Name is { } ln && st.LayerPaints.ContainsKey(ln)) raw = st.LayerPaints[ln];
                // 這個狀態動到的那些元素，**一個都不在這一層這一疊上** → 跟這一層無關，照舊評（1.9）。
                // ⚠ 條件跟狀態層那一格同形狀，但用的是**這一層自己**的鏈，不是整份記錄的 union ——
                //   union 在 WinUI 風格的模板（開關、勾勾、文字同一個 Grid）會讓每一層都被判成可能被動到。
                // ⚠ UnknownBeyondLayers（換掉整份 Template、別的模板畫的）沒有可查的目標，照舊不評。
                else if (!st.UnknownBeyondLayers && st.LayerTouched.Count > 0
                         && layer.ChainNames is { } cn && !st.LayerTouched.Overlaps(cn)) { }
                else offChain = true;
                // ⚠ 來源照舊是 "tmpl"，不是那個 Setter 的 Style 節點：定義處（WalkStyles）看不到模板
                //   內部那一層，讓給它等於這一組在哪裡都沒被評分。規則 13 的「TargetName=模板根」不一樣
                //   —— 那等同設在宿主上，定義處真的評得到，所以它才帶 Style Id。
            }
            var (val, unknown) = TemplateLayerValue(raw, hostProp);
            // ⚠ offChain 的 Raw 刻意留 null，讓呼叫端點名**字色**（狀態層守門就是這樣點的）。
            //   指向那一層的原始寫法（多半是 {TemplateBinding Background}）看起來比較精確，其實沒資訊
            //   —— 它不會說是哪個元素被重畫了 —— 而且 unresolved 的鍵是 file|reason|value，
            //   換個寫法就得再遞增一次 Baseline.KeyVersion，叫使用者重寫兩次 baseline。
            list.Add(new TemplateChoice(unknown || offChain ? null : val,
                offChain ? null : raw, unknown || offChain, src, under));
        }
        return list;
    }

    /// <summary>這個狀態下、模板裡某一個放內容的位置的底（1.6）。
    /// <paramref name="Under"/> ＝這一層是觸發器畫上去的、而它底下原本那一層的寫法（半透明時要疊在它上面）。</summary>
    private readonly record struct TemplateChoice(
        string? V, string? Raw, bool Unknown, object? Src, string? Under = null);

    /// <summary>觸發器畫上去的那一層底下原本那一層當成底（1.6）。
    /// 透明＝沒遮住，看到的是祖先；不透明／半透明＝疊上去；看不懂＝null，由呼叫端記 template-painted
    /// （上面是半透明時，底下那一層的顏色就是答案的一部分，猜不得）。</summary>
    private Backdrop? UnderLayer(string under, Palette pal, Backdrop ancestorBd, double op)
    {
        var r = ResolveColour(under, pal);
        if (r is null) return null;
        if (r.Kind == ColorKind.Transparent) return ancestorBd;
        if (r.Kind is ColorKind.UnknownKey || r.Kind is ColorKind.Other) return null;
        return Paint(ancestorBd, op, r, under);
    }

    /// <summary>元素在標記裡的子元素落在模板的哪一層上（1.6）：ContentPresenter 那一層，沒有就第一層。
    /// 子元素（<c>&lt;Button&gt;&lt;TextBlock/&gt;&lt;/Button&gt;</c> 的 TextBlock）是放進 ContentPresenter 的，
    /// 所以它們的底是那一層，不是祖先。
    /// 解不開的 <c>{TemplateBinding P}</c> 照原樣回傳 —— 讓子元素走 unresolved，不是悄悄退回祖先。</summary>
    private static string? PrimaryTemplateLayer(StyleIndex.Merged chain, Func<string, string?> hostProp)
        => PrimaryTemplateLayer(chain.TemplateLayers, hostProp);

    /// <summary>分層清單裡那個「主要」位置的底。元素自己那份模板走這個多載（1.13）。</summary>
    private static string? PrimaryTemplateLayer(List<StyleIndex.TemplateLayer> layers, Func<string, string?> hostProp)
    {
        if (layers.Count == 0) return null;
        var layer = layers.FirstOrDefault(l => l.Primary) ?? layers[0];
        var (v, unknown) = TemplateLayerValue(layer.Bg, hostProp);
        return unknown ? layer.Bg : v;
    }

    /// <summary>元素 × Style 鏈的逐狀態檢查。<paramref name="side"/> 不是 null 時只評那一個主題
    /// （同 key 的 Style 依主題各自解析、兩個主題解析到不同的鏈）：色盤用那個主題的視圖、finding 標那個主題（Theme），
    /// 元素名的 Style 標籤帶 @dark／@light。</summary>
    /// <summary>一個元素在一次 <see cref="GradeChain"/> 裡最多評幾組（狀態展開後 × 模板裡放內容的層數）（2.6）。
    /// 超過就整組記一筆 <see cref="UnresolvedReason.TooManyStates"/>。數字的由來見那個列舉值。</summary>
    internal const int MaxGradedStatesPerElement = 1024;

    /// <summary>非 null 時，同一個（原因, 值）只記一次 —— 只在 <see cref="GradeChain"/> 執行期間設定（2.6，資安掃描 F28）。
    /// 逐狀態評分的每一個狀態都會撞到同一個讀不懂的字色或底（觸發器只換了別的屬性），
    /// 之前一個元素就記 T 筆一模一樣的 unresolved。跟 <see cref="GradeUiComponent"/> 的 <c>Once</c> 同一個做法，
    /// 但那邊是一個區域函式；這裡的記錄點散在十幾個地方（含 <c>Unres(Resolved)</c> 自己分類原因），
    /// 所以收在 Unres 這一層，不要改成每個呼叫點各包一次（漏一個不會有測試紅）。</summary>
    private HashSet<(UnresolvedReason, string)>? _chainOnce;

    private void GradeChain(XElement el, StyleIndex.Merged chain, ThemeSide? side, Backdrop bd, Backdrop ancestorBd,
        string? localBgRaw, string file, double op, string? suppressedBy)
    {
        var outer = _chainOnce;
        _chainOnce = [];
        try { GradeChainStates(el, chain, side, bd, ancestorBd, localBgRaw, file, op, suppressedBy); }
        finally { _chainOnce = outer; }
    }

    private void GradeChainStates(XElement el, StyleIndex.Merged chain, ThemeSide? side, Backdrop bd, Backdrop ancestorBd,
        string? localBgRaw, string file, double op, string? suppressedBy)
    {
        var pal = _pal;
        var label = chain.Label;
        var theme = side ?? _curSide;
        // 元素自己換掉了 Template（<Button.Template> 或 Template="{StaticResource …}"）：
        // Style 那份模板沒在用，所以它的 ControlTemplate.Triggers 與模板分層在執行期都不存在（1.6）。
        // ⚠ MergeChain 對 BasedOn 早就有這條（「模板被換掉」），但元素端沒有 —— 實測（Kindling）：
        //   <Button Background="Transparent"><Button.Template><ControlTemplate><ContentPresenter/>…
        //   的按鈕被套上 DarkBtn 模板裡 IsPressed 的白字，而本地 Background 又讓底穿透到視窗底色 ——
        //   報出兩筆「白字配淺色視窗底 1.2:1」的假 fail，而那個狀態根本不存在
        var ownTemplate = HasOwnTemplate(el);
        // _curFile，不是 file：file 是報告用的相對路徑，而索引的「同檔優先」用完整路徑當鍵（2.2 改成跟樹走訪那一處一樣）。
        // ⚠ 用 file 時這裡的同檔查找永遠落空，但**目前沒有看得到的差別**：落空之後退回樹走訪算好的底，那一處本來就用 _curFile
        //   （2026-12-22 變異過：換回 file，整套測試與一份最小重現的輸出都一樣）。所以沒有測試守這一行。
        var ownChainLayers = ownTemplate ? _styles.OwnTemplateLayers(el, _curFile) : [];
        if (side is { } s)
        {
            pal = SideView(_pal, s);
            bd = OnSide(bd, s);
            ancestorBd = OnSide(ancestorBd, s);
            label += s == ThemeSide.Dark ? "@dark" : "@light";
        }
        {
            var localFgRaw = XamlBrush.Read(el, "Foreground");
            // 宿主的字串內容真正的字色（1.10）—— 整個狀態迴圈共用一份。元素自己換掉模板時 Style 那份模板
            // 的 ContentPresenter 在執行期不存在（同 ownTemplate 的其他用法）
            // ⚠ 宿主指定了自己的 ContentTemplate（含 Style 設的）→ 內容由那份 DataTemplate 畫，
            //   ContentPresenter 不產生 TextBlock，這條規則整個不適用（1.11）
            var templated = StyleIndex.HasContentTemplate(el)
                            || StyleIndex.ContentTemplateProps.Any(chain.Props.ContainsKey);
            var literalContent = !ownTemplate && !templated && StyleIndex.HasStringContent(el);
            // 內容是 markup extension（1.11）：會不會產生那顆 TextBlock 靜態分不出來 —— 字色真的會被換掉時記 bound-content
            var markupContent = !ownTemplate && !templated && !literalContent && StyleIndex.MarkupContent(el) is not null;
            var content = literalContent || markupContent ? StringContentForeground(chain, side) : default;
            var contentFg = literalContent ? content.Fg : null;
            // 字面字串＋那條鏈有觸發 → content-style-trigger；內容本身不確定 → bound-content（更根本的那一個）
            var contentWhy = markupContent
                ? content.Fg is not null || content.Why is not null ? UnresolvedReason.BoundContent : null
                : content.Why;
            var emitted = new HashSet<string>();
            var allStates = new List<StyleIndex.State> { new() };
            // 元素自己換掉模板 → Style 模板裡的觸發器不存在（見上面 ownTemplate）
            allStates.AddRange(ownTemplate ? chain.States.Where(st => !st.FromTemplate) : chain.States);
            // 「狀態把某個放內容位置的字色換掉了」要展開（1.8）：同一個狀態下不同的位置可能有不同的字色，
            // 那是兩組不同的配對。⚠ 絕大多數狀態沒有這種 Setter，展開後就是原本那一組、Over 是 null，
            //   走的程式碼與 1.7 完全相同（語料與三個本機專案逐筆一致可以證明這件事）。
            IEnumerable<(StyleIndex.State St, string? Over, object? OverSrc, List<StyleIndex.TemplateLayer> Layers)>
                Expand(StyleIndex.State st)
            {
                var layers = chain.TemplateLayers;
                if (st.ElementFg.Count == 0 || layers.Count == 0)
                    return [(st, null, null, layers.ToList())];
                (string? V, object? Src) Of(StyleIndex.TemplateLayer l)
                {
                    foreach (var n in l.ContentNames ?? [])
                        if (st.ElementFg.TryGetValue(n, out var fg))
                            return (fg, st.ElementFgSrc.TryGetValue(n, out var sid) ? sid : null);
                    return (null, null);
                }
                return layers.GroupBy(Of).Select(g => (st, g.Key.V, g.Key.Src, g.ToList()));
            }
            // 上限（2.6，資安掃描 F27）：狀態數 × 模板裡放內容的層數。逐狀態、逐層各評一組，所以這就是
            // 這個元素最多會產生幾筆結果；E 個元素用到同一個樣式就是 E 倍。⚠ 用展開前的狀態數乘層數，
            // 不要先把 Expand 整個跑完再數：那一步本身就是要擋的那個量
            if ((long)allStates.Count * Math.Max(1, chain.TemplateLayers.Count) > MaxGradedStatesPerElement)
            { Unres(UnresolvedReason.TooManyStates, file, LineOf(el), label); return; }
            foreach (var (st, fgOver, fgOverSrc, stLayers) in allStates.SelectMany(Expand))
            {
                // WPF 優先序：元素屬性 > Style 觸發 > Style Setter。
                // ⚠ 模板內部那個元素自己的字色（TargetName Setter）贏過宿主的本地字色 ——
                //   執行期它是設在那個元素上的，不是繼承來的。
                string? fgV = null; object? fgSrc = null;
                if (fgOver is not null) { fgV = fgOver; fgSrc = fgOverSrc; }
                else if (localFgRaw is not null) { fgV = localFgRaw; fgSrc = "local"; }
                else if (st.Set.TryGetValue("Foreground", out var sf)) { fgV = sf; fgSrc = st.SetSrc["Foreground"]; }
                else if (chain.Props.TryGetValue("Foreground", out var pf)) { fgV = pf.V; fgSrc = pf.Src; }
                if (fgV is null) continue;
                // 字串內容的字色由套得到那顆 TextBlock 的隱含樣式決定，蓋過上面每一個「從宿主繼承」的來源
                // （含觸發 Setter 與 TargetName 改到放內容那一層的字色：那些都是繼承值）。
                // ⚠ fgSrc 刻意**不動**：它只管「這一組由定義處還是使用處評」的分工（SameSource），
                //   換了來源會讓同一組在兩邊各算一次。這一格只換值，不換歸屬
                if (contentFg is not null) fgV = contentFg;

                string? bgV = null; object? bgSrc = null;
                // 宿主自己的那個屬性（WPF 優先序：元素屬性 > Style 觸發 > Style Setter）——
                // 模板裡寫 {TemplateBinding P} 的那一層要回來查它
                string? HostProp(string p) => XamlBrush.Read(el, p)
                    ?? (st.Set.TryGetValue(p, out var sv) ? sv : null)
                    ?? (chain.Props.TryGetValue(p, out var pv) ? pv.V : null);
                // WPF 屬性優先序的分岔：觸發器「直接設在模板根」的底（TargetName=根）
                // 蓋過經 TemplateBinding 進來的宿主本地值；「設在宿主」的觸發 Setter
                // 則輸給宿主的本地屬性（CalendarView 日曆格實證：選取態 DayBorder
                // 直接換 PrimaryButtonBrush，蓋掉 local SurfaceBrush）
                List<TemplateChoice>? tmplLayers = null;
                if (st.Set.TryGetValue("Background", out var rootBg) && st.RootTargeted.Contains("Background"))
                { bgV = rootBg; bgSrc = st.SetSrc["Background"]; }
                else if (localBgRaw is not null) { bgV = localBgRaw; bgSrc = "local"; }
                else if (st.Set.TryGetValue("Background", out var sBg)) { bgV = sBg; bgSrc = st.SetSrc["Background"]; }
                else if (chain.Props.TryGetValue("Background", out var pb)) { bgV = pb.V; bgSrc = pb.Src; }
                // ── 模板裡放內容的那幾層（1.6）——取代「只看模板根」那一步 ──
                // 走到這裡表示宿主自己沒有底：那就看模板把內容放在哪一層上面。
                // ⚠ 這一步**在宿主的 Background 之後**，不能往前挪：元素自己寫了 Background 時那就是答案。
                //   實測（MaterialDesign 的 MenusAndToolBars）：挪到前面的話，
                //   `<MenuItem Background="{DynamicResource SecondaryHueMidBrush}">` 的字被配到外層選單的
                //   Primary 底上 —— 元素明寫的值被一個「模板某層是透明的」推論蓋掉，等於編造。
                // ⚠ 1.5 這一步只看模板根（TemplateRootBg），根沒設底就落到祖先 ——
                //   HandyControl 的 <hc:Shield Color="#1182c3"/> 證明那是編出來的（白字其實在藍色徽章上）。
                else if (!ownTemplate && stLayers.Count > 0)
                {
                    tmplLayers = TemplateChoices(stLayers, st, HostProp);
                    bgV = tmplLayers[0].V; bgSrc = tmplLayers[0].Src;
                }
                // 元素自己寫在標記裡那份模板畫的底（1.13，同樹走訪那一條路）。
                // ⚠ 兩條路一定要給同一個答案：同一段 XAML 寫在有 Style 的元素上與沒有 Style 的
                //   元素上不能解出不同的底，而那種漂開不會有任何測試會紅。
                else if (ownTemplate && ownChainLayers.Count > 0)
                {
                    bgV = PrimaryTemplateLayer(ownChainLayers, HostProp); bgSrc = "tmpl";
                }
                // ⚠ 模板那一層被內容擋掉的情形（樹走訪的 ownHidden，2.3）這裡**刻意不寫一個分支**：
                //   bgV 落空之後退回樹走訪算好的底，而那一處已經是 template-painted。2026-12-23 變異過：
                //   這裡另寫一個同樣回傳記號的分支，拿掉它整套測試照樣綠 —— 那是一條跑不出差別的死碼（1.8 的教訓）。
                //   結果由 AHiddenOwnTemplateLayerIsUnknownOnTheStylePathToo 守著（有 Style 的宿主）。
                else if (!ownTemplate && chain.TemplateRootBg is not null)
                {
                    // 模板根元素自帶的背景（CellDeleteBtn 形狀）—— 模板裡找不到放內容的位置時的退路
                    bgV = chain.TemplateRootBg; bgSrc = "tmpl";
                }

                // 模板分層時每一層各算一組（Shield 的兩個 Border：#555 與 {TemplateBinding Color}）——
                // 那是執行期真的同時存在的兩塊底，不是互斥的候選，所以兩組都要報
                var bgChoices = tmplLayers ?? new List<TemplateChoice> { new(bgV, bgV, false, bgSrc) };

                // 字與底都出自同一個 Style 節點 → WalkStyles 在定義處已檢過，不重複。
                // ⚠ 例外：底是透明／半透明時定義處沒有底下那層可疊（只能記 skipped），這組要在使用處
                //   對著祖先的底評 —— 否則它在哪裡都沒被評分，也不在覆蓋率裡
                bool SameSource(object? src, string? bg)
                    => fgSrc is int fi && src is int bi && fi == bi &&
                       ColorResolver.Resolve(bg, pal) is not { Kind: ColorKind.Transparent or ColorKind.Alpha };
                // 每一層都同源 → 整組讓給定義處（這也是分層前唯一的那一層的行為）
                if (bgChoices.All(c => SameSource(c.Src, c.V))) continue;
                // 停用態：WCAG 1.4.3 豁免，計數回報、不評分
                if (st.Disabled) { _disabled++; continue; }
                // 這個狀態把模板裡「看不到的那一層」重畫了，而且**自己沒給底**（1.6）：
                // 那就只剩基礎狀態或祖先的底可用，而那個顏色已經被蓋掉了 —— 拿它評分就是編造。
                // ⚠ 狀態自己設了 Background 時照舊評：那個值是這個狀態的，至少不是別的狀態的顏色
                //   （裡面那一層蓋在它上面仍是明文盲區，同 1.5）。這條界線是語料量出來的：
                //   不分這一刀的話 ScreenToGif 連同 76 筆算得出來的 ok 一起被丟掉
                // ⚠ 有模板分層可查時是逐層判定（下面那個 layerUnknown）—— 重畫的元素對得上
                //   這個位置的那一層時算得出來，對不上才記。整個狀態一起丟掉會連同算得出來的層一起丟。
                // ⚠ 1.7：重畫的那個元素**不在任何一個放內容的位置底下**時不算（量出來的：17 個公開專案裡，
                //   這一格擋掉的 2010 組有 1435 組是「宿主自己有底、模板也找得到放內容的位置」——
                //   把整組丟掉等於拿一個跟這段文字無關的觸發器，抹掉一個算得出來的答案）。
                //   只有名字指得出來的重畫能這樣放行：整個換掉 Template、視覺由另一份模板畫的那兩種
                //   沒有可查的目標（UnknownBeyondLayers）；元素自己換掉 Template 時 Style 那份模板的
                //   分層在執行期不存在，也不能拿來比；模板裡一個放內容的位置都找不到時更不能比。
                //   ContentChainNames 收的是所有內容位置的鏈，收多了只會讓更多狀態維持「不知道」。
                var repaintOffContent = !ownTemplate && !st.UnknownBeyondLayers
                                        && st.LayerTouched.Count > 0 && chain.TemplateLayers.Count > 0
                                        && !st.LayerTouched.Overlaps(chain.ContentChainNames);
                if (st.UnknownLayer && !st.Set.ContainsKey("Background") && tmplLayers is null && !repaintOffContent)
                { Unres(UnresolvedReason.TemplatePainted, file, LineOf(el), fgV); continue; }

                // 字串內容的字色算不出來（1.11）：拿宿主宣告的那個字色評分 ＝ 謊報健康。
                // ⚠ 排在 SameSource／停用態之後：那兩個先濾掉的話，停用態與「讓給定義處」的那些
                //   會在這裡變成 unresolved 的雜訊，而且同一組在定義處與使用處各記一次
                if (contentWhy is { } cwhy &&
                    (contentWhy != UnresolvedReason.BoundContent || !string.Equals(content.Fg, fgV, StringComparison.Ordinal)))
                { Unres(cwhy, file, LineOf(el), (cwhy == UnresolvedReason.BoundContent ? StyleIndex.MarkupContent(el) : content.Where)!); continue; }

                var fgAll = ResolveColour(fgV, pal);
                if (fgAll is null) continue;
                var fgConverter = fgAll.Candidates is not null;
                // 字色是 Binding／漸層／未知鍵 = 工具看不懂 → unresolved（盲區要誠實計數，
                // 之前全塞 skipped，把盲區藏進「合法豁免」桶）；透明字才是合法跳過。
                // 轉換器的固定候選色（converters.constantBrushes）等底解出來之後再決定展不展開
                if (fgAll.Kind is ColorKind.UnknownKey || fgAll.Kind is ColorKind.Other && !fgConverter)
                { Unres(fgAll, file, LineOf(el), fgV); continue; }
                if (!fgConverter)
                {
                    if (fgAll.Kind is ColorKind.Transparent) { _skipped++; continue; } // 半透明字色往下疊到底上評分（見 EffectiveForeground）
                    // 看不見的字（Opacity 0、alpha ≈ 0）排在底的判斷前面，理由同樹走訪那邊
                    if (op * VisibleAlpha(fgAll) < 0.01) { _skipped++; continue; }
                }

                foreach (var (layerV, layerRaw, layerUnknown, layerSrc, layerUnder) in bgChoices)
                {
                    if (SameSource(layerSrc, layerV)) continue; // 這一層與字同源 → 定義處檢
                    // 模板畫了一層底、而那一層的顏色靜態看不到 → 不退回祖先（祖先的顏色根本沒露出來）
                    if (layerUnknown) { Unres(UnresolvedReason.TemplatePainted, file, LineOf(el), layerRaw ?? fgV); continue; }
                    Backdrop stateBd;
                    var bgOwnRaw = layerV; // 卡住時要點名的底：透明的 Setter 只是穿透，卡住的是祖先那一層
                    if (layerV is not null)
                    {
                        var rb = ResolveColour(layerV, pal);
                        if (rb is null) continue;
                        // 模板裡那一層是透明的 → 看到的是控制項底下那一層。⚠ 不能用 bd：bd 已經把「主要那一層」
                        // （ContentPresenter 所在的那層）畫進去了，拿它當另一層的底就是把兩層疊起來
                        if (rb.Kind == ColorKind.Transparent) { stateBd = tmplLayers is not null ? ancestorBd : bd; bgOwnRaw = null; }
                        else if (rb.Kind is ColorKind.UnknownKey || rb.Kind is ColorKind.Other && rb.Candidates is null)
                        {
                            if (tmplLayers is not null) Unres(UnresolvedReason.TemplatePainted, file, LineOf(el), layerV);
                            else Unres(rb, file, LineOf(el), layerV);
                            continue;
                        }
                        // 這個狀態的底畫在元素自己身上：半透明的疊在祖先的底上；元素有 Opacity 時連底一起變淡
                        // ⚠ 這一層是觸發器畫上去的、而它底下原本還有一層（layerUnder）時，半透明要疊在
                        //   那一層上 —— 疊到祖先上就是跳過中間那一層，報一個執行期不存在的比值。
                        //   ScreenToGif 的 AwareTabItem 就是這形狀（選取態把 ContentBorder 畫成 #90FFFFFF）。
                        // 不透明的重畫層把底下那一層完全蓋住，所以底下讀不懂也不影響（Paint 會忽略底）
                        else if (layerUnder is null || rb.Kind is not ColorKind.Alpha)
                            stateBd = Paint(ancestorBd, op, rb, layerV);
                        else if (UnderLayer(layerUnder, pal, ancestorBd, op) is { } below)
                            stateBd = Paint(below, op, rb, layerV);
                        else
                        { Unres(UnresolvedReason.TemplatePainted, file, LineOf(el), layerUnder); continue; }
                    }
                    else stateBd = tmplLayers is not null ? ancestorBd : bd; // 沒設底 → 退回祖先背景
                    var backdrops = BackdropVariants(stateBd);
                    // 轉換器的字色：只在底是「一個解得出來的不透明顏色」時展開。底也來自轉換器（哪個字色配哪個底不知道 ——
                    // 全部組合裡有執行期不存在的）或底本身看不懂時，照舊記字色看不懂
                    if (fgConverter && (backdrops is not [{ FromConverter: false, Bg: { } onlyBg }] || !IsOpaque(onlyBg)))
                    { Unres(fgAll, file, LineOf(el), fgV); continue; }
                    var fgVariants = fgConverter ? VisibleForegrounds(fgAll, op) : [(fgAll, fgV, false)];

                    foreach (var (fgR, fgLabel, fgFromConverter) in fgVariants)
                        foreach (var (variantBd, bgObj, bgFromConverter) in backdrops)
                        {
                            if (bgObj is null) { Unres(UnresolvedReason.NoAncestorBackground, file, LineOf(el), fgV); continue; }
                            // 看不懂的底一定來自祖先或兄弟（這個狀態自己的看不懂的底上面已經記過）：點名卡住的那個值
                            // （半透明的 hover 底疊在 Background="{Binding …}" 的祖先上 → 點名那個 Binding，不是 hover 的色碼）
                            if (bgObj.Kind is ColorKind.Other or ColorKind.Alpha or ColorKind.UnknownKey or ColorKind.SiblingContent or ColorKind.SelectorPainted or ColorKind.TemplateLayerPainted)
                            {
                                Unres(bgObj, file, LineOf(el), IsUnknowable(bgObj) ? bgObj.Raw ?? bgObj.Key ?? fgV : bgOwnRaw ?? bgObj.Key ?? bgObj.Composite ?? bgObj.Raw ?? fgV);
                                continue;
                            }

                            var isTextC = !IsNonTextElement(el.Name.LocalName);
                            var fsC = 0.0;
                            var fsRawC = el.Attribute("FontSize")?.Value;
                            if (fsRawC is not null) ParseFontSize(fsRawC, out fsC);
                            else if (st.Set.TryGetValue("FontSize", out var sfs)) ParseFontSize(sfs, out fsC);
                            else if (chain.Props.TryGetValue("FontSize", out var pfs)) ParseFontSize(pfs.V, out fsC);
                            var fwV = el.Attribute("FontWeight")?.Value
                                      ?? (chain.Props.TryGetValue("FontWeight", out var pfw) ? pfw.V : null);
                            var boldC = IsBold(fwV);
                            var ptC = fsC * 0.75;
                            var isLargeC = ptC >= 18 || (boldC && ptC >= 14);
                            var needC = NeedFor(isTextC, isLargeC);
                            // 圖示字型：本地 > 這個狀態的觸發 Setter > Style Setter > 繼承
                            var fontC = LocalFontFamily(el)
                                        ?? (st.Set.TryGetValue("FontFamily", out var sff) ? sff : null)
                                        ?? ChainFont(chain)
                                        ?? _inheritedFont;
                            ApplyIconFont(fontC, ref isTextC, ref isLargeC, ref needC);

                            var (fgDC, fgLC) = TextOnScreen(fgR, op, variantBd);

                            // 觸發器只動了無關屬性（如停用態只設 Opacity）→ 與基礎同組，不重複。
                            // ⚠ 鍵是兩個主題合成後的實際顏色（加上門檻）：舊版只看深色值，hover 換成「深色同值、淺色不同」的色票時，
                            //   淺色 1.16:1 的真 fail 被當成重複丟掉（審查素材 dedup；半透明色票深色同 alpha、淺色不同 alpha 也一樣）
                            if (!emitted.Add($"{fgDC}|{fgLC}|{bgObj.Dark}|{bgObj.Light}|{needC}")) continue;

                            _pairs++;
                            if (fgFromConverter || bgFromConverter) _converterPairs++;
                            if (suppressedBy is not null) { Suppress(suppressedBy); continue; }
                            var lineC = el is IXmlLineInfo cli && cli.HasLineInfo() ? cli.LineNumber : 0;
                            var (ratioDC, colorsDC) = Wcag.Measure(fgDC, bgObj.Dark!);
                            var (ratioLC, colorsLC) = Wcag.Measure(fgLC, bgObj.Light!);
                            _findings.Add(new Finding
                            {
                                File = file,
                                Line = lineC,
                                Element = $"{el.Name.LocalName}⊕{label}/{(st.Cond is null && st.Set.Count == 0 ? "base" : "trigger")}",
                                Fg = op < 0.999 ? WithOpacityNote(fgLabel, op) : fgLabel,
                                Bg = LabelOf(bgObj),
                                Mixed = fgR.Kind != bgObj.Kind,
                                RatioDark = ratioDC,
                                RatioLight = ratioLC,
                                ColorsDark = colorsDC,
                                ColorsLight = colorsLC,
                                IsText = isTextC,
                                Need = needC,
                                Size = fsC > 0 ? $"{(int)Math.Round(fsC, MidpointRounding.ToEven)}px" : "",
                                FontSize = fsC > 0 ? fsC : null,
                                Large = isLargeC,
                                Theme = theme,
                            });
                        }
                }
            }
        }
    }

    // ── 非文字對比（1.4，WCAG 1.4.11，config 的 nonText.uiComponents）──
    /// <summary>靠框線或底色才認得出來的輸入控制項。按鈕不在裡面：有字的按鈕靠字就認得出來，條文不要求按鈕有邊界。
    /// 比對後綴（MetroTextBox、ExtendedCheckBox 之類的衍生控制項也算），同 <see cref="IsNonTextElement"/>。</summary>
    private static readonly string[] UiComponentEls =
        ["TextBox", "PasswordBox", "ComboBox", "CheckBox", "RadioButton", "DatePicker", "NumberBox", "AutoSuggestBox"];

    private static bool IsUiComponent(string localName) => UiComponentEls.Any(localName.EndsWith);

    /// <summary>觸發條件（StyleIndex 的條件簽名，<c>P:屬性=值</c> 以 &amp; 串接）裡為 True 的屬性名，去掉型別前綴
    /// （<c>UIElement.IsMouseOver</c> → <c>IsMouseOver</c>）；不是 <c>P:X=True</c> 的條件是 null。</summary>
    private static IEnumerable<string?> TrueProperties(string cond)
        => cond.Split('&').Select(c => c.StartsWith("P:", StringComparison.Ordinal) && c.LastIndexOf('=') is var eq and > 2 &&
                                       c[(eq + 1)..].Trim().Equals("True", StringComparison.OrdinalIgnoreCase)
            ? c[2..eq].Trim()[(c[2..eq].Trim().LastIndexOf('.') + 1)..] : null);

    /// <summary>焦點態的觸發條件（IsFocused、IsKeyboardFocused、IsKeyboardFocusWithin 為 True）。</summary>
    private static bool IsFocusCondition(string? cond)
        => cond is not null && TrueProperties(cond).Any(p => p is "IsFocused" or "IsKeyboardFocused" or "IsKeyboardFocusWithin");

    /// <summary>只跟指標有關的狀態（IsMouseOver、IsPressed 為 True 的條件，沒有別的）。</summary>
    private static bool IsPointerOnlyCondition(string? cond)
        => cond is not null && TrueProperties(cond).All(p => p is "IsMouseOver" or "IsPressed");

    /// <summary>BorderThickness 是不是字面的 0（"0"、"0,0,0,0"）—— 沒有框線。Binding、資源之類讀不出來的當成有。</summary>
    private static bool IsZeroThickness(string? v)
        => v is not null && v.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } parts &&
           parts.All(p => ParseDouble(p, out var d) && d == 0);

    /// <summary>
    /// 非文字對比：輸入控制項的框線或底色跟周圍的底（祖先畫出來的底）比，3:1。條文要的是「認得出這是一個控制項」，
    /// 所以框線與底色只要一個夠就算過：挑兩者裡最差主題比值最高的那個報（兩個都不夠就是那個比較好的也不夠）。
    /// 每個觸發態各評一次（hover、選取…）；焦點態（IsFocused 之類）的標籤是 focus —— 焦點指示是框線換色時，評的就是它。
    /// FocusVisualStyle 指向的 Style 畫的焦點框，對著控制項的底（沒有底就是周圍的底）另外評一組。
    /// 停用態不評（1.4.11 豁免停用的控制項），計進 disabledExempt。
    /// 控制項的 Style：元素自己的（Style= 或行內），沒有就是型別的隱含樣式 —— 框線幾乎都寫在主題的隱含樣式裡。
    /// 框線、底色、焦點框都沒寫的控制項不評：那是系統主題畫的，跟著作業系統走，從原始碼看不出來。
    /// </summary>
    private void GradeUiComponent(XElement el, StyleIndex.Merged? chain, StyleIndex.Merged? chainLight, bool splitThemes,
        Backdrop ancestorBd, string? localBgRaw, string file, double op, string? suppressedBy)
    {
        var name = el.Name.LocalName;
        var isComponent = IsUiComponent(name);
        var explicitStyle = el.Attribute("Style") is not null ||
                            el.Elements().Any(e => e.Name.LocalName == name + ".Style");
        StyleIndex.Merged? Effective(StyleIndex.Merged? ch, ThemeSide? side)
            => ch ?? (explicitStyle ? null : _styles.GetImplicitChain(name, _curFile, LineOf(el), side));
        var dark = Effective(chain, splitThemes ? ThemeSide.Dark : _curSide);
        var light = splitThemes ? Effective(chainLight, ThemeSide.Light) : dark;
        var perSide = splitThemes && (dark?.SideSpecific == true || light?.SideSpecific == true);
        if (perSide)
        {
            if (dark is not null) GradeComponent(el, dark, ThemeSide.Dark, isComponent, ancestorBd, localBgRaw, file, op, suppressedBy);
            if (light is not null) GradeComponent(el, light, ThemeSide.Light, isComponent, ancestorBd, localBgRaw, file, op, suppressedBy);
        }
        else GradeComponent(el, dark, null, isComponent, ancestorBd, localBgRaw, file, op, suppressedBy);
    }

    private void GradeComponent(XElement el, StyleIndex.Merged? chain, ThemeSide? side, bool isComponent, Backdrop ancestorBd,
        string? localBgRaw, string file, double op, string? suppressedBy)
    {
        var pal = _pal;
        var theme = side ?? _curSide;
        var label = chain?.Label;
        if (side is { } s)
        {
            pal = SideView(_pal, s);
            ancestorBd = OnSide(ancestorBd, s);
            label += s == ThemeSide.Dark ? "@dark" : "@light";
        }
        var name = el.Name.LocalName;
        var line = LineOf(el);
        var emitted = new HashSet<string>();
        // 同一個控制項卡在同一個值上只記一次：每個觸發態各記一筆，一個控制項就會在 unresolved 裡出現三四次
        var unresolvedOnce = new HashSet<string>();
        void Once(string key, Action record) { if (unresolvedOnce.Add(key)) record(); }
        // 模板根寫死的底（不是 {TemplateBinding Background}）：Style 的 Background 根本畫不到根上 —— wpfui 的 RadioButton
        // 把 Background 設成強調色，模板只拿它畫中間的圓點，根是 Transparent。框線同理（StyleIndex 已經濾掉 TemplateBinding）
        var tmplFill = chain?.TemplateRootBg is { } tb && !tb.TrimStart().StartsWith("{TemplateBinding", StringComparison.Ordinal) ? tb : null;
        // 控制項平常的底（焦點框的旁邊）：模板根寫死的 > 元素屬性 > Style Setter
        var baseFill = tmplFill ?? localBgRaw
                       ?? (chain is not null && chain.Props.TryGetValue("Background", out var cbg) ? cbg.V : null);

        if (isComponent)
        {
            var localBorder = XamlBrush.Read(el, "BorderBrush");
            var localThickness = el.Attribute("BorderThickness")?.Value;
            var states = new List<StyleIndex.State> { new() };
            if (chain is not null) states.AddRange(chain.States);
            foreach (var st in states)
            {
                // 觸發器直接設在模板根的 > 模板根寫死的（宿主的屬性畫不到根上）> 元素屬性 > 觸發 Setter > Style Setter
                string? Pick(string prop, string? local, string? tmpl)
                    => st.Set.TryGetValue(prop, out var rootV) && st.RootTargeted.Contains(prop) ? rootV
                       : tmpl ?? local ?? (st.Set.TryGetValue(prop, out var sv) ? sv : null)
                         ?? (chain is not null && chain.Props.TryGetValue(prop, out var pv) ? pv.V : null);
                var border = Pick("BorderBrush", localBorder, chain?.TemplateRootBorder);
                if (IsZeroThickness(Pick("BorderThickness", localThickness, chain?.TemplateRootBorderThickness))) border = null;
                var fill = Pick("Background", localBgRaw, tmplFill);
                var isBase = st.Cond is null && st.Set.Count == 0;
                if (border is null && fill is null) continue;
                if (st.Disabled)
                {
                    if (st.Set.Keys.Any(k => k is "BorderBrush" or "BorderThickness" or "Background")) _disabled++;
                    continue;
                }
                // 滑鼠移過、按下：條文不要求這兩個狀態看得出來（WCAG 1.4.11 的 Understanding），不評。
                // 巢狀 Style／模板裡的觸發器是別的元素的狀態（下拉清單的項目、內部的 ToggleButton）
                if (st.Nested || IsPointerOnlyCondition(st.Cond)) continue;
                var stateName = isBase ? "base" : IsFocusCondition(st.Cond) ? "focus" : "trigger";
                var parts = new List<(string Part, string Raw)>();
                if (border is not null) parts.Add(("border", border));
                if (fill is not null) parts.Add(("fill", fill));
                Measure(parts, ancestorBd, stateName);
            }
        }

        // FocusVisualStyle 的焦點框：畫在控制項上面，旁邊是控制項自己的底（沒有底就是周圍的底）
        var fvs = el.Attribute("FocusVisualStyle")?.Value
                  ?? (chain is not null && chain.Props.TryGetValue("FocusVisualStyle", out var pf) ? pf.V : null);
        if (_styles.FocusVisualStroke(fvs, _curFile, side ?? _curSide) is var (stroke, outside))
        {
            var under = ancestorBd;
            var fillR = baseFill is null || outside ? null : ResolveColour(baseFill, pal); // 畫在控制項外面（Margin 是負的）：旁邊是周圍的底
            if (fillR is { Kind: ColorKind.Hard or ColorKind.Soft or ColorKind.Alpha, Candidates: null })
                under = Paint(ancestorBd, op, fillR, baseFill!);
            Measure([("focus-visual", stroke)], under, "focus");
        }

        void Measure(List<(string Part, string Raw)> parts, Backdrop around, string stateName)
        {
            // 透明的框線／底色 = 沒有；全都沒有就沒什麼可評（不是「找不到底」）
            parts = [.. parts.Where(p => ResolveColour(p.Raw, pal) is { Kind: not ColorKind.Transparent })];
            if (parts.Count == 0) return;
            var bg = Screen(around);
            if (bg is null) { Once(UnresolvedReason.NoAncestorBackground.ToString(), () => Unres(UnresolvedReason.NoAncestorBackground, file, line, parts[0].Raw)); return; }
            if (bg.Candidates is not null || bg.Kind is ColorKind.Other or ColorKind.Alpha or ColorKind.UnknownKey or ColorKind.SiblingContent or ColorKind.SelectorPainted or ColorKind.TemplateLayerPainted)
            { var v = bg.Raw ?? bg.Key ?? bg.Composite ?? parts[0].Raw; Once("bg|" + v, () => Unres(bg, file, line, v)); return; }

            (string Part, string Raw, Resolved Shown, double RD, double RL, ContrastColors CD, ContrastColors CL)? best = null;
            (Resolved R, string Raw)? stuck = null;
            foreach (var (part, raw) in parts)
            {
                var r = ResolveColour(raw, pal);
                if (r is null || r.Kind == ColorKind.Transparent) continue; // 透明的框線／底色 = 沒有
                if (r.Candidates is not null || r.Kind is ColorKind.Other or ColorKind.UnknownKey)
                { stuck ??= (r, raw); continue; }
                // 半透明的框線／底色疊在周圍的底上；元素的 Opacity 照算
                var shown = Screen(Paint(around, op, r, raw));
                if (!IsOpaque(shown)) { stuck ??= (r, raw); continue; }
                var (rd, cd) = Wcag.Measure(shown!.Dark!, bg.Dark!);
                var (rl, cl) = Wcag.Measure(shown.Light!, bg.Light!);
                if (best is null || Math.Min(rd, rl) > Math.Min(best.Value.RD, best.Value.RL))
                    best = (part, raw, shown, rd, rl, cd, cl);
            }
            // 看不懂的那一個可能就是認得出控制項的那一個：評得到的那個不夠時，不下結論
            if (stuck is { } u && (best is null || Math.Min(best.Value.RD, best.Value.RL) < NonTextGraphic))
            { Once("part|" + u.Raw, () => Unres(u.R, file, line, u.Raw)); return; }
            if (best is not { } b) return;
            if (!emitted.Add($"{b.Part}|{b.Shown.Dark}|{b.Shown.Light}|{bg.Dark}|{bg.Light}")) return;

            _pairs++;
            _uiComponentPairs++;
            if (suppressedBy is not null) { Suppress(suppressedBy); return; }
            _findings.Add(new Finding
            {
                File = file,
                Line = line,
                Element = label is null ? $"{name} {b.Part}/{stateName}" : $"{name} {b.Part}⊕{label}/{stateName}",
                Fg = op < 0.999 ? WithOpacityNote(b.Raw, op) : b.Raw,
                Bg = LabelOf(bg),
                Mixed = b.Shown.Kind != bg.Kind,
                RatioDark = b.RD,
                RatioLight = b.RL,
                ColorsDark = b.CD,
                ColorsLight = b.CL,
                IsText = false,
                Need = NonTextGraphic,
                Theme = theme,
                Component = b.Part,
            });
        }
    }

    /// <summary>元素自己的 Foreground／Fill（沒有 Style 鏈接手時）與子元素（含規則 17 的兄弟背板）。
    /// <paramref name="implicitFg"/>／<paramref name="implicitStyle"/>：該型別隱含樣式的基礎 Setter（1.5）——
    /// 元素沒寫 Foreground／FontSize／FontWeight 時 WPF 用的就是它們。</summary>
    private void WalkForegroundAndChildren(XElement el, Backdrop bd, string file, double op, string? suppressedBy, bool handledFg,
        string? font, StyleIndex.Merged? implicitStyle = null)
    {
        // 螢幕上實際看到的底（Opacity 群組一層一層疊出去之後）；底來自固定顏色的轉換器時，每個候選色一個
        var backdrops = BackdropVariants(bd);
        foreach (var attrName in (ReadOnlySpan<string>)["Foreground", "Fill"])
        {
            if (attrName == "Foreground" && handledFg) continue;
            var fgRaw = XamlBrush.Read(el, attrName);
            if (fgRaw is null) continue;
            var fgAll = ResolveColour(fgRaw, _pal);
            if (fgAll is null) continue;
            // 同上：看不懂 → unresolved；透明 → skipped（與背景側同一套分桶標準）。轉換器的字色只在底是
            // 一個解得出來的不透明顏色時展開（見 GradeChain 同一段），否則照舊記字色看不懂
            var fgConverter = fgAll.Candidates is not null;
            if (fgAll.Kind is ColorKind.UnknownKey || fgAll.Kind is ColorKind.Other &&
                (!fgConverter || backdrops is not [{ FromConverter: false, Bg: { } onlyBg }] || !IsOpaque(onlyBg)))
            { Unres(fgAll, file, LineOf(el), fgRaw); continue; }
            var fgVariants = fgConverter ? VisibleForegrounds(fgAll, op) : [(fgAll, fgRaw, false)];
            foreach (var (fg, fgLabel, fgFromConverter) in fgVariants)
            {
                if (fg.Kind is ColorKind.Transparent) { _skipped++; continue; } // 半透明字色往下疊到底上評分（見 EffectiveForeground）
                // Opacity 0 = 元素當下完全隱形。XAML 裡寫 Opacity="0" 幾乎都是淡入動畫的
                // 初始狀態，穩態是 1。對「看不見的東西」算對比沒有意義，跳過而不是報 1:1。
                // ⚠ 要排在底的判斷前面：看不見的字不管底是什麼都看不見（審查最後一輪 4：Opacity 0 的群組疊到
                //   「什麼都沒有」或 Binding 的底上時，先被底的判斷攔成 unresolved）
                if (op * VisibleAlpha(fg) < 0.01) { _skipped++; continue; }
                foreach (var (variantBd, bg, bgFromConverter) in backdrops)
                {
                    if (bg is null) { Unres(UnresolvedReason.NoAncestorBackground, file, LineOf(el), fgRaw); continue; }
                    if (bg.Kind is ColorKind.Other or ColorKind.Alpha or ColorKind.UnknownKey or ColorKind.SiblingContent or ColorKind.SelectorPainted or ColorKind.TemplateLayerPainted) { Unres(bg, file, LineOf(el), bg.Key ?? bg.Composite ?? bg.Raw ?? fgRaw); continue; }

                    _pairs++;
                    if (fgFromConverter || bgFromConverter) _converterPairs++;

                    // ignore 壓掉的不進 findings，但一定要計數 —— 靜默退化等於謊報
                    if (suppressedBy is not null) { Suppress(suppressedBy); continue; }

                    var line = el is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;

                    // ── 這是文字還是裝飾？WCAG 的 4.5:1 只管文字 ──
                    var localName = el.Name.LocalName;
                    var isText = !IsNonTextElement(localName) &&
                                 (_textEls.Contains(localName) || localName.EndsWith("TextBlock") || attrName == "Foreground");

                    // ── WCAG 大字級豁免：≥18pt 或 ≥14pt 粗體只需 3:1 ──
                    // ⚠ WPF 的 FontSize 是「裝置獨立像素」(1/96 吋) 不是 point (1/72 吋)，
                    //    換算要 ×0.75。18pt = 24px、14pt = 18.67px —— 少了這一步會把
                    //    18px 的字誤判成大字級而放過它。
                    var fs = 0.0;
                    // 1.5：元素沒寫就看隱含樣式（WPF 的優先序）—— 隱含樣式把字放大到大字級時，
                    // 門檻是 3:1 不是 4.5:1；不看它就會報一筆站不住的 fail
                    var fsRaw = el.Attribute("FontSize")?.Value
                                ?? (implicitStyle is not null && implicitStyle.Props.TryGetValue("FontSize", out var isf) ? isf.V : null);
                    if (fsRaw is not null) ParseFontSize(fsRaw, out fs);
                    var fw = el.Attribute("FontWeight")?.Value
                             ?? (implicitStyle is not null && implicitStyle.Props.TryGetValue("FontWeight", out var isw) ? isw.V : null);
                    var bold = IsBold(fw);
                    var pt = fs * 0.75;
                    var isLarge = pt >= 18 || (bold && pt >= 14);
                    var need = NeedFor(isText, isLarge);
                    ApplyIconFont(font, ref isText, ref isLarge, ref need);

                    // Opacity < 1 或字色本身半透明時，螢幕上看到的是「文字色以 alpha 疊在背景上」的混色結果
                    // （底也在 Opacity 群組裡時，連底一起一層一層疊出去，見 TextOnScreen）
                    var (fgD, fgL) = TextOnScreen(fg, op, variantBd);
                    // 比值與報告的 colors 出自同一組輸入（合成之後的字色、螢幕上的底）
                    var (ratioD, colorsD) = Wcag.Measure(fgD, bg.Dark!);
                    var (ratioL, colorsL) = Wcag.Measure(fgL, bg.Light!);

                    _findings.Add(new Finding
                    {
                        File = file,
                        Line = line,
                        Element = localName,
                        Fg = op < 0.999 ? WithOpacityNote(fgLabel, op) : fgLabel,
                        Bg = LabelOf(bg),
                        Mixed = fg.Kind != bg.Kind,
                        RatioDark = ratioD,
                        RatioLight = ratioL,
                        ColorsDark = colorsD,
                        ColorsLight = colorsL,
                        IsText = isText,
                        Need = need,
                        Size = fs > 0 ? $"{(int)Math.Round(fs, MidpointRounding.ToEven)}px" : "",
                        FontSize = fs > 0 ? fs : null,
                        Large = isLarge,
                        Theme = _curSide,
                    });
                }
            }
        }

        // ── 規則 17:重疊容器內的兄弟背景 ──
        // Grid 同格子(Canvas/自訂 *Panel 全域)裡,文件順序在前的兄弟畫在下面。
        // 兩半,對應原型檔頭記載的「sibling 背景」盲區:
        //   (a) 兄弟是佔滿格子的純色底(Border/Rectangle 之類)→ 它才是文字真正的
        //       背板,不是祖先 —— 之前這形狀整批 no-ancestor-background 或誤配祖先
        //   (b) 兄弟是內容元素(Image 等)→ 底是一張圖,靜態不可知 —— 之前誤配祖先
        //       報假警報(HandyControl Carousel:白字疊照片被配 RegionBrush,light=1)
        // 防呆:有明確尺寸或非 Stretch 對齊的兄弟不算背板(強調色條 Width="4" 之類)。
        //   Canvas 只套 (b):它不把子元素撐滿,(a) 的「佔滿格子」前提不成立。
        var layout = Panels.LayoutOf(el.Name.LocalName, _cfg);
        var overlap = layout != Panels.Layout.SideBySide;
        Dictionary<(int Row, int Col), Backdrop>? cellBg = overlap ? new() : null;
        var parentFont = _inheritedFont;
        _inheritedFont = font; // 子元素繼承這個元素的字型
        foreach (var child in el.Elements())
        {
            // Style / Setter / Trigger 這些不是視覺樹，個別處理（WalkStyles），這裡跳過
            if (Panels.Styleish.Contains(child.Name.LocalName)) continue;
            // <Border.Background> 之類是屬性值（上面已由 XamlBrush 讀進來），不是視覺子樹
            if (XamlBrush.IsColorPropertyElement(el, child)) continue;
            var childBd = bd;
            (int, int) cell = default;
            if (overlap)
            {
                cell = Panels.CellOf(child, el.Name.LocalName == "Grid");
                if (cellBg!.TryGetValue(cell, out var sb)) childBd = sb;
            }
            Walk(child, childBd, file, op, suppressedBy);
            // 兄弟背板畫在容器那一層（容器的累乘透明度）；它自己的 Opacity 已折進 alpha（見 SiblingBackdrop）
            if (overlap && SiblingBackdrop(child, stretches: Panels.StretchesChildren(el.Name.LocalName)) is { } backdrop)
                cellBg![cell] = layout == Panels.Layout.Unknown
                    // 版面未知的自訂面板：它若是疊層，這就是後面兄弟的背板；若是排開，就不是 —— 靜態不可知，不猜
                    ? Paint(childBd, op, new Resolved(ColorKind.SiblingContent, Raw: $"<{child.Name.LocalName}> in <{el.Name.LocalName}>"), "")
                    : Paint(childBd, op, backdrop, backdrop.Raw ?? "");
        }
        _inheritedFont = parentFont;
    }

    /// <summary>這個兄弟元素會不會成為「後面同格子兄弟」的背板（Raw 帶著它的原始寫法，合成時當標籤）。
    /// 回傳 null = 不影響(既非佔滿格子的底、也非內容元素)。半透明的由呼叫端疊到底下那層（Paint）。</summary>
    private Resolved? SiblingBackdrop(XElement child, bool stretches)
    {
        var name = child.Name.LocalName;
        if (Panels.IsHidden(child)) return null; // 看不見的東西不是背板，也不遮字（1.8）
        // (b) 內容元素:底變成一張圖,不可知
        if (Panels.IsContentElement(name))
            return new Resolved(ColorKind.SiblingContent, Raw: "<" + name + ">");

        // (a) 純色背板候選:要佔滿格子 —— 有明確尺寸或非 Stretch 對齊的不算
        // ⚠ Canvas 不套 Stretch:沒內容、沒尺寸的 Border 在 Canvas 裡實際是 0×0。舊版照樣套 17(a),
        //   把一塊不存在的背板捏造出來(白字疊祖先白底 1:1,報成 21:1 合格)。有尺寸的也不行 ——
        //   Canvas.Left/Top 與文字範圍靜態不可知,它在不在字底下判定不了(同 Grid 裡的強調色條)。
        if (!Panels.FillsCell(child, stretches)) return null;
        var raw = Panels.BackdropBrush(child);
        if (raw is null) return null;
        var r = ColorResolver.Resolve(raw, _pal);
        // 透明（含 alpha 0 的色碼）的兄弟不管 Opacity 是多少都看不見 —— 先排除，再看 Opacity。
        // ⚠ 上一版先看 Opacity：<Border Background="Transparent" Opacity="{Binding Fade}"/> 讓後面的字全變成
        //   bound-or-gradient，exit 由 0 變 1（審查素材 m4t）
        if (r is null || r.Kind == ColorKind.Transparent || r.Kind == ColorKind.Alpha && VisibleAlpha(r) < 0.01) return null;
        // 背板元素自己的 Opacity 讓它變半透明（<Rectangle Fill="#000000" Opacity="0.2"/> 的遮罩寫法）——
        // 舊版當成不透明，20% 黑的遮罩被當成純黑。Opacity 與 brush 的 alpha 相乘；讀不懂的 Opacity（Binding）
        // = 執行期才知道；幾乎為 0 = 看不見，不影響
        if (r is not null && child.Attribute("Opacity")?.Value is { } opRaw)
        {
            if (!ParseDouble(opRaw, out var bop) || !double.IsFinite(bop))
                return new Resolved(ColorKind.Other, Raw: $"{raw} (Opacity={opRaw})");
            if (bop < 0.01) return null;
            if (bop < 0.999)
            {
                raw = WithOpacityNote(raw, bop);
                r = r.Kind switch
                {
                    ColorKind.Hard or ColorKind.Soft => new Resolved(ColorKind.Alpha, Key: r.Key,
                        Alpha: bop, Rgb: r.Dark, AlphaLight: bop, RgbLight: r.Light),
                    ColorKind.Alpha => r with { Alpha = r.Alpha * bop, AlphaLight = r.AlphaLight * bop },
                    _ => r,
                };
            }
        }
        // ⚠ 舊版只收確定的純色(Hard/Soft),其餘回傳 null「維持原判定」—— 字改配祖先的底,給出篤定的比值:
        //   白 Grid 裡 #CC000000 的兄弟加黑字報 21:1 ok(寫成巢狀是 1.66:1 fail);Binding 兄弟也報 21:1,
        //   跟同檔「Binding 底不可往上繼承」的規則矛盾。現在比照巢狀的處理(見 Walk 的 bg 更新塊):
        switch (r?.Kind)
        {
            case ColorKind.Hard or ColorKind.Soft:
                return r with { Raw = raw };
            case ColorKind.Alpha:
                // 半透明:呼叫端疊在它底下那層上合成(Paint);底下沒有可疊的顏色就維持原判定(同巢狀,不猜)
                return r with { Raw = raw };
            case ColorKind.Other:
                return new Resolved(ColorKind.Other, Raw: raw); // Binding／漸層:執行期才知道 → 後面的字計入 unresolved
            case ColorKind.UnknownKey:
                return r;                             // 不在色盤的鍵 → unknown-palette-key
            default:
                return null;                          // Transparent:穿透
        }
    }

    // Style 裡成對的 Setter（Background + Foreground 同時存在）
    /// <summary><c>{TemplateBinding X}</c> 的值 → null（那是宿主自己的屬性值，不是一個顏色）。</summary>
    /// <summary>元素自己換掉了 ControlTemplate（<c>&lt;Button.Template&gt;</c> 或 <c>Template="{StaticResource …}"</c>）。
    /// 換掉之後 Style 那份模板的 <c>ControlTemplate.Triggers</c> 與分層在執行期都不存在（1.6）。
    /// ⚠ <c>ItemTemplate</c>／<c>ContentTemplate</c> 這些不算：它們換的是資料的呈現，不是控制項的視覺。</summary>
    private static bool HasOwnTemplate(XElement el)
        => el.Attribute("Template") is not null ||
           el.Elements().Any(e => e.Name.LocalName.EndsWith(".Template", StringComparison.Ordinal));

    private static string? NotTemplateBound(string? v)
        => v is not null && v.TrimStart().StartsWith("{TemplateBinding", StringComparison.Ordinal) ? null : v;

    private static readonly XName XamlName = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");

    /// <summary>
    /// VisualStateManager 的狀態顏色：計數並點名，**不評**（明文盲區，見 <see cref="StateColorSite"/>）。
    ///
    /// 認兩種寫法：
    /// <list type="bullet">
    /// <item>WPF／Blend 方言：狀態 storyboard 裡的 <c>ColorAnimation</c>／<c>ColorAnimationUsingKeyFrames</c>，
    ///   或 <c>ObjectAnimationUsingKeyFrames</c> 而 TargetProperty 指到畫顏色的屬性（整個 brush 換掉）。</item>
    /// <item>WinUI／UWP：<c>&lt;VisualState.Setters&gt;</c> 裡 Target 指到畫顏色的屬性的 Setter。</item>
    /// </list>
    ///
    /// ⚠ 不認動 Opacity 的 <c>DoubleAnimation</c>：VSM 裡的 Opacity 動畫幾乎都是焦點框／陰影的淡入淡出，
    ///   全收會讓這個計數器變成雜訊（函式庫一個檔就幾十處），而雜訊計數器沒人看，等於沒有。
    ///   顏色先喊，Opacity 留在 README 的盲區清單裡。
    /// ⚠ 一個動畫／Setter 算一處，keyframe 不另計 —— 計數要跟「要去看幾個地方」同單位。
    /// ⚠ 壓抑註解不影響這個計數（跟 unresolved 同一條規矩）：這不是判定，是工具的邊界，壓不掉。
    /// </summary>
    private void CountStateColors(XDocument doc, string file)
    {
        foreach (var state in doc.Descendants().Where(e => e.Name.LocalName == "VisualState"))
        {
            // x:Name 是 WPF／WinUI 的寫法，Name 是舊的；兩個都沒有也要記（「不知道哪個狀態」好過不記）
            var stateName = state.Attribute(XamlName)?.Value ?? state.Attribute("Name")?.Value ?? "(unnamed)";
            foreach (var el in state.Descendants())
            {
                var kind = el.Name.LocalName;
                if (kind == "Setter")
                {
                    // VisualState.Setters：Target="Root.Background"（WinUI）
                    var target = el.Attribute("Target")?.Value;
                    if (target is not null && PaintsColor(target))
                    {
                        var dot = target.LastIndexOf('.');
                        _stateColors.Add(new StateColorSite(file, LineOf(el), stateName, "setter", target,
                            dot > 0 ? target[..dot] : null));
                    }
                    continue;
                }
                var prop = el.Attribute("Storyboard.TargetProperty")?.Value;
                var isColor = kind is "ColorAnimation" or "ColorAnimationUsingKeyFrames"
                    || (kind == "ObjectAnimationUsingKeyFrames" && prop is not null && PaintsColor(prop));
                if (!isColor) continue;
                _stateColors.Add(new StateColorSite(file, LineOf(el), stateName, "animation",
                    prop ?? $"({kind})", el.Attribute("Storyboard.TargetName")?.Value));
            }
        }
    }

    /// <summary>這個屬性路徑畫的是顏色嗎（<c>(Border.Background).(SolidColorBrush.Color)</c> 這種寫法也要算到）。</summary>
    private static bool PaintsColor(string prop)
        => prop.Contains("Background", StringComparison.OrdinalIgnoreCase)
        || prop.Contains("Foreground", StringComparison.OrdinalIgnoreCase)
        || prop.Contains("BorderBrush", StringComparison.OrdinalIgnoreCase)
        || prop.Contains("Fill", StringComparison.OrdinalIgnoreCase)
        || prop.Contains("Stroke", StringComparison.OrdinalIgnoreCase)
        || prop.Contains("Color", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Style 的 Template setter（含觸發器裡換模板的 setter）裡的 ControlTemplate：樹走訪不進 Style（Setter.Value 是屬性值），
    /// 模板裡自己帶 Foreground 的文字元素從來沒有被評過 —— 靜默退化（審查 1.0 最終驗證 S3）。
    /// 1.0 先計入 unresolved（in-style-template），點名位置與那個 Foreground；完整稽核屬稽核語意，留到 1.x。
    /// Foreground 是 TemplateBinding 的不算：那是宿主的字色，已經由元素 × Style 鏈評過。
    /// 跟樹走訪一樣，壓抑註解不影響 unresolved 的計數。模板裡出現的元素名也記成「見過」，
    /// config 的 layout 宣告不會因為那個容器只用在模板裡就被報成「matched no element」。
    /// </summary>
    private void CountStyleTemplateText(XElement style, string file)
    {
        var templates = style.Descendants()
            .Where(e => e.Name.LocalName == "ControlTemplate"
                        && e.Ancestors().FirstOrDefault(a => a.Name.LocalName == "Style") == style
                        && e.Ancestors().TakeWhile(a => a != style)
                            .Any(a => a.Name.LocalName == "Setter" && a.Attribute("Property")?.Value == "Template")
                        // 只取最外層：模板裡再套的模板（ToggleButton.Template）已經在外層的子孫裡，不能算兩次
                        && !e.Ancestors().TakeWhile(a => a != style).Any(a => a.Name.LocalName == "ControlTemplate"));
        foreach (var tmpl in templates)
            foreach (var el in tmpl.Descendants())
            {
                _walkedNames.Add(el.Name.LocalName);
                if (el.Name.LocalName.Contains('.') || IsNonTextElement(el.Name.LocalName)) continue; // 屬性元素、非文字元素
                if (XamlBrush.Read(el, "Foreground") is not { } fg || fg.TrimStart().StartsWith("{TemplateBinding")) continue;
                Unres(UnresolvedReason.InStyleTemplate, file, LineOf(el), fg);
            }
    }

    private void WalkStyles(XDocument doc, string file)
    {
        // 祖先的壓抑狀態每個元素只算一次（2026-12-25 資安掃描）：一個容器的 Resources 裡放 k 個 Style，
        // 舊版對每一個 Style 都把同一串祖先的前一個兄弟節點與註解重新讀一遍
        var ancestorIgnore = new Dictionary<XElement, string?>(ReferenceEqualityComparer.Instance);
        string? AncestorReason(XElement a)
        {
            if (!ancestorIgnore.TryGetValue(a, out var r)) ancestorIgnore[a] = r = IgnoreStateOf(a, file).Reason;
            return r;
        }
        foreach (var style in doc.Descendants().Where(e => e.Name.LocalName == "Style"))
        {
            // ignore 管「下一個元素連同整個子樹」—— 子樹裡的 Style 定義也算（1.0）。⚠ 0.x 只看緊鄰 <Style> 的註解：
            //   容器上的 ignore 壓得到容器內元素 × Style 鏈的配對，卻壓不到容器 Resources 裡 Style 定義處的配對
            //   歸給哪一個註解：與樹走訪一致，是最外層那一個（樹走訪一進入被壓掉的子樹就不再看裡面的註解）。
            //   自己的註解照舊先讀（無效的要記下來），祖先有壓掉的就歸祖先
            var ownSuppressedBy = SuppressionOf(style, file);
            var styleSuppressedBy = style.Ancestors().Reverse()
                                        .Select(AncestorReason)
                                        .FirstOrDefault(r => r is not null)
                                    ?? ownSuppressedBy;

            CountStyleTemplateText(style, file);

            // 合併鏈：BasedOn 逐層合併、同條件觸發器合併（與元素端的鏈路徑同一套，見 StyleIndex.DefinitionChain）。
            // 規則 13 也適用於定義處：觸發器只收「無 TargetName（套宿主）或指向模板根」的 Setter ——
            // 指向內部元素的換底配上宿主字色是錯的配對（內部元素的底不一定墊在宿主文字下面），不猜。
            var (chain, selfId) = _styles.DefinitionChain(style, _curFile);

            // ── 規則 8，誤報過濾：模板沒有 Foreground 消費者 → Style 層 Foreground 是死 setter ──
            // 2026-07-30 QuillNest DataGridCheckBoxStyle 實證：ControlTemplate 把 CheckBox
            // 視覺整個換掉，只剩 Border＋寫死白色的勾勾 Path，沒有 ContentPresenter →
            // Style 的 Foreground 不會被任何元素渲染，卻被拿去配模板觸發器裡勾選框的
            // Background，報出假警報。一個消費者都沒有時，這個 Style 所有含 Foreground
            // 的配對（基礎＋觸發態）都不成立 —— 但排除要計數回報，過濾不靜默。
            var tmpl = style.Descendants().FirstOrDefault(e => e.Name.LocalName == "ControlTemplate");
            var fgDead = false;
            if (tmpl is not null)
            {
                var hasConsumer = tmpl.Descendants().Any(e => StyleIndex.FgConsumers.Contains(e.Name.LocalName))
                                  || StyleIndex.TemplateBindingFg().IsMatch(tmpl.ToString());
                fgDead = !hasConsumer;
            }

            var key = style.Attribute(XKey)?.Value;
            var tt = style.Attribute("TargetType")?.Value;
            var label = key ?? tt ?? "(anonymous)";
            // TargetType 有 "Button" 與 "{x:Type Button}" 兩種寫法，取最後一個單字
            string? ttName = null;
            if (tt is not null) ttName = TypeNames.TargetTypeName(tt);   // 不用正則：見 TypeNames
            var line = style is IXmlLineInfo sli && sli.HasLineInfo() ? sli.LineNumber : 0;

            // 基礎 + 每個（合併後的）觸發器狀態各檢一次。字與底都出自這個 Style 才在定義處報；
            // 任一半來自 BasedOn 的基底 → 那一組由使用處（元素 × Style 鏈）評，兩邊不重複
            var states = new List<(string Name, StyleIndex.State? St)> { ("base", null) };
            states.AddRange(chain.States.Select(s => ("trigger", (StyleIndex.State?)s)));

            // ── 這個 Style 畫的是某個元素的「字串內容」嗎（1.10）──
            // 定義處看不到使用處的內容，所以反過來問索引：有沒有元素以這個 Style（或這個型別的隱含樣式）
            // 畫字面字串。有的話，那段文字的字色是隱含 TextBlock 樣式的，不是這個 Style 宣告的那個
            // （見 StringContentForeground）。⚠ 不猜「內容八成是字串」—— 問的是專案裡真的有沒有那種用法
            var usedOnStringContent = key is not null
                ? _styles.HasStringContentUser(key, _curFile)
                : style.Parent?.Name.LocalName.EndsWith(".Style", StringComparison.Ordinal) == true
                    ? style.Parent.Parent is { } styleOwner && StyleIndex.HasStringContent(styleOwner)
                    : ttName is not null && _styles.SomeStringContentElement(ttName, _curFile);
            // 內容是 markup extension 的使用處（1.11）—— 只在「沒有任何字面字串的使用處」時算：
            // 有字面字串的話那個答案是確定的（換值），定義處一筆報不出兩種答案
            var usedOnMarkupContent = !usedOnStringContent && (key is not null
                ? _styles.HasMarkupContentUser(key, _curFile)
                : style.Parent?.Name.LocalName.EndsWith(".Style", StringComparison.Ordinal) == true
                    ? style.Parent.Parent is { } mOwner && StyleIndex.MarkupContent(mOwner) is not null
                    : ttName is not null && _styles.SomeMarkupContentElement(ttName, _curFile));
            // 宿主自己指定內容模板（Style 的 Setter）→ 內容不是 ContentPresenter 產生的 TextBlock（1.11）
            var contentTemplated = StyleIndex.ContentTemplateProps.Any(chain.Props.ContainsKey);
            var content = !contentTemplated && (usedOnStringContent || usedOnMarkupContent)
                ? StringContentForeground(chain, _curSide) : default;
            var stringContentFg = usedOnStringContent ? content.Fg : null;
            var contentWhy = usedOnMarkupContent
                ? content.Fg is not null || content.Why is not null ? UnresolvedReason.BoundContent : null
                : content.Why;

            foreach (var (stateName, st) in states)
            {
                string? Prop(string p, out int src)
                {
                    // 狀態把模板裡放內容的那個元素的字色換掉了（1.8）—— 定義處也要看得到，
                    // 否則按下態的底換了、字色卻沿用基礎狀態的，報出執行期不存在的組合
                    // （wpfui 的 CardAction 實測 14.94:1 → 9.49:1）。
                    // ⚠ 只在「整條鏈上只有一個這樣的字色」時套用：好幾個放內容的位置各換各的時，
                    //   定義處一筆報不完，交給使用處逐層評（元素端的 Expand）。
                    if (p == "Foreground" && st is not null && st.ElementFg.Count > 0)
                    {
                        var hits = chain.TemplateLayers.SelectMany(l => l.ContentNames ?? [])
                            .Select(n => st.ElementFg.TryGetValue(n, out var v) ? (Name: n, V: v) : default)
                            .Where(x => x.V is not null).ToList();
                        if (hits.Select(x => x.V).Distinct(StringComparer.Ordinal).Count() == 1)
                        { src = st.ElementFgSrc[hits[0].Name]; return hits[0].V; }
                    }
                    if (st is not null && st.Set.TryGetValue(p, out var sv)) { src = st.SetSrc[p]; return sv; }
                    if (chain.Props.TryGetValue(p, out var pv)) { src = pv.Src; return pv.V; }
                    src = -1; return null;
                }
                var fgv = Prop("Foreground", out var fgSrc);
                var bgv = Prop("Background", out var bgSrc);
                if (fgv is null || bgv is null || fgSrc != selfId || bgSrc != selfId) continue;
                // 字串內容的字色由隱含 TextBlock 樣式決定（1.10）—— 同元素端，只換值不換歸屬
                if (stringContentFg is not null) fgv = stringContentFg;
                var stDisabled = st?.Disabled ?? false;
                if (fgDead) { _deadFg++; continue; }
                // 停用態（IsEnabled=False 觸發）：WCAG 1.4.3 豁免，計數回報、不評分
                if (stDisabled) { _disabled++; continue; }
                // 同元素端：狀態重畫了看不到的那一層、而且自己沒給底 → 不能拿基礎狀態的底去配
                if (st?.UnknownLayer == true && !st.Set.ContainsKey("Background"))
                { Unres(UnresolvedReason.TemplatePainted, file, line, fgv); continue; }
                // 字串內容的字色算不出來（1.11）—— 同元素端，排在停用態之後
                if (contentWhy is { } cwhy &&
                    (contentWhy != UnresolvedReason.BoundContent || !string.Equals(content.Fg, fgv, StringComparison.Ordinal)))
                { Unres(cwhy, file, line, content.Where!); continue; }
                var fgAll = ResolveColour(fgv, _pal);
                var bgAll = ResolveColour(bgv, _pal);
                if (fgAll is null || bgAll is null) continue;
                // 轉換器的固定候選色（1.2，converters.constantBrushes）：定義處沒有底下那一層 —— 底的候選要全部是不透明的顏色、
                // 字要解得出來；字的候選要底是一個不透明的顏色。兩邊都來自轉換器（哪個配哪個不知道）或另一邊看不懂時不展開，
                // 照舊記看不懂
                List<(Resolved Fg, string Label, bool FromConverter)> fgVariants =
                    fgAll.Candidates is { } fc && bgAll.Candidates is null && IsOpaque(bgAll)
                        ? [.. fc.Select(c => (CandidateColour(c), c.Label, true))]
                        : [(fgAll, fgv, false)];
                List<(Resolved Bg, bool FromConverter)> bgVariants =
                    bgAll.Candidates is { } bc && fgAll.Candidates is null && fgAll.Kind is not (ColorKind.Other or ColorKind.UnknownKey) &&
                    bc.All(c => CandidateColour(c).Kind == ColorKind.Hard)
                        ? [.. bc.Select(c => (CandidateColour(c), true))]
                        : [(bgAll, false)];
                foreach (var (fg, fgLabel, fgFromConverter) in fgVariants)
                    foreach (var (bgr, bgFromConverter) in bgVariants)
                    {
                        // 之前這裡是裸 continue —— 配對從報告徹底消失，連計數都沒有，
                        // 違反「靜默退化等於謊報」（同檔 ignore 註解那段的規矩）。
                        // 任一側看不懂 → unresolved；任一側透明/半透明 → skipped
                        if (fg.Kind is ColorKind.Other or ColorKind.UnknownKey ||
                            bgr.Kind is ColorKind.Other or ColorKind.UnknownKey)
                        {
                            var (bad, raw) = fg.Kind is ColorKind.Other or ColorKind.UnknownKey ? (fg, fgv) : (bgr, bgv);
                            Unres(bad, file, line, raw); continue;
                        }
                        // 透明（看不見）的字 → 合法跳過；半透明字色疊到 Style 自己的不透明底上評分
                        if (fg.Kind is ColorKind.Transparent || VisibleAlpha(fg) < 0.01) { _skipped++; continue; }
                        // 透明／半透明的底：定義處沒有底下那層可疊。
                        // - 會在使用處被評到的（有元素 Style= 引用的具名 Style、它們的 BasedOn 基底、行內 Style）：交給使用處
                        //   對著祖先的底評（見元素 × Style 鏈的同源判定），這裡不另外計 —— 再記一筆就是同一組算兩次
                        //   （審查最後一輪 3：QuillNest 的覆蓋率因此被多扣）
                        // - 使用處評不到的（隱含樣式、只透過 ItemContainerStyle 之類套用或沒用到的具名 Style）→ unresolved。
                        //   ⚠ 舊版記 skipped（不進覆蓋率分母），這組整個從報告消失、覆蓋率照樣 100%（審查素材 use 的 ToggleButton）
                        if (bgr.Kind is ColorKind.Alpha or ColorKind.Transparent)
                        {
                            var gradedWhereUsed = key is not null
                                ? _styles.IsUsedByAnElement(key, _curFile)
                                : style.Parent?.Name.LocalName.EndsWith(".Style", StringComparison.Ordinal) == true
                                  // 1.5：隱含樣式的基礎 Setter 現在在使用處評得到（元素 × 隱含樣式），所以這裡不再另外記 ——
                                  // 前提是專案裡真的有那個型別的元素；一個都沒有的話執行期套不到它，那一組不存在，照舊記 unresolved
                                  || (ttName is not null && _styles.AppliesToSomeElement(ttName, _curFile));
                            if (!gradedWhereUsed) Unres(UnresolvedReason.TranslucentUncomposited, file, line, bgv);
                            continue;
                        }
                        // 同一個 brush 同時當字色與底色 —— Material 系的模板不透明度慣用手法：
                        // 模板把 Background 以 10~12% Opacity 畫成暈染（VisualState 動畫），字全濃度。
                        // 字面上 1:1、執行期不是；Opacity 藏在模板動畫裡，靜態看不到 —— 不猜，
                        // 歸 unresolved 而不是報一筆必然假的 fail（MaterialDesign 抽驗實證，
                        // NavigationPrimaryListBoxItem 等三處全是這形狀）。
                        if (fg.Key is not null && fg.Key == bgr.Key)
                        { Unres(UnresolvedReason.SameBrushPair, file, line, fg.Key); continue; }

                        // ⚠ v0.1 的第 5 號 bug（規劃書 8.2）：這裡曾漏了 Need，而分級把
                        //   「沒有 Need」當裝飾 → 所有 Style 配對被靜默歸為裝飾、完全不受檢。
                        //   分類沿用排除清單：TargetType 是非文字控制項才免檢；
                        //   不確定（匿名、沒 TargetType）就當文字報出來 —— 不替使用者放過。
                        var isText = ttName is null || !IsNonTextElement(ttName);
                        var fs = 0.0;
                        if (Prop("FontSize", out _) is { } fsv) ParseFontSize(fsv, out fs);
                        var bold = IsBold(Prop("FontWeight", out _));
                        var pt = fs * 0.75; // WPF FontSize 是 DIP，換 point 要 ×0.75（規劃書 4.3）
                        var isLarge = pt >= 18 || (bold && pt >= 14);
                        var need = NeedFor(isText, isLarge);
                        // Style 自己（含這個狀態的觸發 Setter、BasedOn 基底）設的圖示字型；定義處沒有祖先可以繼承
                        ApplyIconFont(Prop("FontFamily", out _), ref isText, ref isLarge, ref need);

                        _pairs++;
                        if (fgFromConverter || bgFromConverter) _converterPairs++;
                        if (styleSuppressedBy is not null) { Suppress(styleSuppressedBy); continue; }
                        var (fgOnD, fgOnL) = EffectiveForeground(fg, 1.0, bgr);
                        var (ratioD, colorsD) = Wcag.Measure(fgOnD, bgr.Dark!);
                        var (ratioL, colorsL) = Wcag.Measure(fgOnL, bgr.Light!);
                        _findings.Add(new Finding
                        {
                            File = file,
                            Line = line,
                            Element = $"Style[{label}]/{stateName}",
                            Fg = fgLabel,
                            Bg = LabelOf(bgr),
                            Mixed = fg.Kind != bgr.Kind,
                            RatioDark = ratioD,
                            RatioLight = ratioL,
                            ColorsDark = colorsD,
                            ColorsLight = colorsL,
                            IsText = isText,
                            Need = need,
                            Size = fs > 0 ? $"{(int)Math.Round(fs, MidpointRounding.ToEven)}px" : "",
                            FontSize = fs > 0 ? fs : null,
                            Large = isLarge,
                            Theme = _curSide,
                        });
                    }
            }
        }
    }
}
