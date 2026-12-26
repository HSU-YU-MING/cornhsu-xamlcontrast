using System.Text.RegularExpressions;

namespace XamlContrast.Core;

public enum PaletteMode { Pair, CSharp, Single, None }

/// <summary>主題字典屬於哪一個主題（色盤來自分開的深／淺 XAML 字典時才有意義）。</summary>
public enum ThemeSide { Dark, Light }

/// <summary>一個應用程式作用域：RootDir 是 App.xaml 所在目錄（"" = 共用區），
/// Palette 是「該目錄子樹 ∪ 共用區」合併出來的色盤。</summary>
public sealed record PaletteScope(string RootDir, Palette Palette);

public sealed class PaletteDetection
{
    public required Palette Palette { get; init; }
    public required PaletteMode Mode { get; init; }

    /// <summary>
    /// 應用程式層作用域（repo 裡有 ≥2 個 &lt;Application&gt; 根元素時才有值）。
    ///
    /// ⚠ 沒有它的代價（八專案抽驗實證的假警報第 2 類）：ScreenToGif 的 repo 裡
    /// 有第二個 App（Other/Translator），Playnite 有 Desktop 與 Fullscreen 兩套 ——
    /// 鍵名相同、值不同，單一全域色盤會把 A App 的字配上 B App 的底
    /// （Desktop 的 TextBrushDark 疊到 Fullscreen 的 ControlBackground 值）。
    /// App.xaml 就是現成的作用域邊界：各 App 用「自己子樹 ∪ 共用區」的色盤，
    /// 共用區（不屬於任何 App 目錄的檔案，通常是函式庫本體）只用共用區自己的。
    /// 單 App 的 repo 完全走原路徑，行為不變。完整的詞法作用域（元素層
    /// Resources、合併順序）仍不做 —— 這裡只切「不同應用程式」這一刀。
    /// </summary>
    public List<PaletteScope>? Scopes { get; init; }

    /// <summary>
    /// 色盤裡「不是專案自己定義、而是工具補進來的框架／函式庫預設值」的鍵（1.5）——
    /// WinUI 的 Fluent 預設色（<see cref="WinUiTheme"/>）或 WPF-UI 的內建色票（<see cref="WpfUiTheme"/>）。
    ///
    /// ⚠ 存在的理由是「不要說謊」：覆蓋率提示會告訴使用者「你的主題檔有這個鍵、設上去就好」，
    /// 而如果那個鍵其實是工具補的，那句話是假的（Bloxstrap 實測：它一個鍵都沒自己定義）。
    /// 建議照樣給 —— 那一行設定真的有效 —— 但要說清楚值是從哪裡來的。
    /// </summary>
    internal HashSet<string> FrameworkKeys { get; } = new(StringComparer.Ordinal);

    /// <summary>這個專案引用到的第三方主題函式庫（1.5，<see cref="ThemeLibraries.DetectInProject"/>）。
    /// ⚠ 這是**唯一的真相源**：補色票與覆蓋率提示都讀它。之前兩邊各自偵測一次，
    /// 於是色盤補了 MaterialDesign 的值、提示卻說「你用的是 HandyControl」（MaaAssistantArknights 實測）。</summary>
    internal IReadOnlyList<string> Libraries { get; set; } = [];

    /// <summary>檔案該用哪個色盤：最深的包含它的 App 目錄；都不包含 → 共用區；
    /// 沒有作用域資訊 → 全域色盤。</summary>
    public Palette PaletteFor(string fullPath)
    {
        if (Scopes is null) return Palette;
        fullPath = Path.GetFullPath(fullPath); // 分隔線正規化(見 ApplicationScopeRoots 的教訓)
        PaletteScope? best = null;
        foreach (var s in Scopes)
            if (s.RootDir.Length > 0 &&
                fullPath.StartsWith(s.RootDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                (best is null || s.RootDir.Length > best.RootDir.Length))
                best = s;
        best ??= Scopes.FirstOrDefault(s => s.RootDir.Length == 0);
        // ⚠ 不屬於任何 App、共用區又沒有自己的字典 → 空色盤，不是退回全域色盤。全域色盤是各 App 合併
        //   （同鍵先出現的贏）—— 退回它等於借用某個 App 的值，而共用元件實際的值由執行期的宿主決定，
        //   那是在猜；也跟「有共用字典時 App 的鍵看不到」不一致。看不到的鍵計入 unknown-palette-key
        return best?.Palette ?? EmptyPalette;
    }
    private static readonly Palette EmptyPalette = new();

    /// <summary>合併式色盤因為定義讀不懂（或那個主題找不到引用的 Color）而剔除的鍵 —— 使用處是
    /// unknown-palette-key，但原因不是打字錯誤或死引用，報告點名時要分開講。</summary>
    public IReadOnlySet<string> DroppedKeys { get; init; } = new HashSet<string>();

    /// <summary>
    /// 只屬於一個主題的字典檔（完整路徑 → 深或淺）：色盤來自分開的深／淺 XAML 字典（合併式 pair、主題配對、
    /// config 強制 pair）時，Dark.xaml 裡的 Style 只在深色主題下存在。
    /// ⚠ 拿 Dark.xaml 的 Style 配淺色色票算出的那一欄是執行期不存在的組合 —— Dark.xaml 與 Light.xaml 各定義
    ///   一個 Chip 時，舊版各報一筆編造的 fail（light=1.16、dark=1.1）。C#／單一主題模式沒有這張表：
    ///   那裡的 XAML 主題檔是兩個主題共用的（Kindling 的 DarkTheme.xaml 是 C# 色盤的靜態複本）。
    /// </summary>
    public IReadOnlyDictionary<string, ThemeSide> ThemeFileSides { get; init; } =
        new Dictionary<string, ThemeSide>(StringComparer.OrdinalIgnoreCase);

    /// <summary>檔案只屬於哪一個主題（比對前 GetFullPath）；兩個主題共用回傳 null。</summary>
    public ThemeSide? SideOf(string file)
        => ThemeFileSides.Count > 0 && ThemeFileSides.TryGetValue(Path.GetFullPath(file), out var s) ? s : null;

    /// <summary>被認定為色盤檔、且根元素是 ResourceDictionary 的 XAML：不算進 summary.files（字典檔不是畫面），
    /// 但照樣走樹與 WalkStyles（裡面的模板與 Style 一樣要稽核）。
    /// 色盤來源是畫面檔（Window.Resources 裡的區域 brush）時照樣稽核，見 <see cref="PaletteDetector.IsResourceDictionaryFile"/>。</summary>
    public required HashSet<string> ExcludedFiles { get; init; }
    /// <summary>偵測結果的人話描述，一律印出來（偵測結果不靜默）。</summary>
    // set 而不是 init:WinUI 的框架預設主題色在偵測之後補進來,描述要跟著加一句(WinUiTheme.Apply)
    public required string Description { get; set; }
    /// <summary>偵測時讀不到的檔（"相對路徑: 訊息"）。稽核端併進 parse errors —— 檔案不能從報告裡靜默消失。
    /// ⚠ 自動偵測會讀樹裡每一個 .cs 找 C# 色盤；舊版 File.ReadLines 沒有 try，任何一個被 IDE／建置
    ///   鎖住的 .cs（跟色盤有沒有關係都一樣）都讓整支程式以未處理的 IOException 結束、退出碼跳出契約。</summary>
    public List<string> ReadErrors { get; } = new();
    /// <summary>自動偵測找不到色盤、退回只算寫死色碼 —— 退化要喊（規劃書 8.1 規則 3）。
    /// config 明選 mode "none" 不算退化：那是使用者的決定，不是工具的失敗。</summary>
    public bool IsDegraded { get; init; }
}

/// <summary>
/// M1 色盤自動偵測。
///
/// 2026-07-30 用四個真實專案探測出來的四種形狀，決定了偵測順序：
///   QuillNest：Dark+Light 兩檔配對（鍵集重疊）           → 配對模式
///   Kindling ：單一 Dark XAML（只有深色值）＋ C# 三元組   → C# 勝出
///   CelFlow  ：單一 Dark XAML，無配對無 C#               → 單一主題模式
///   Cornea   ：什麼都沒有                                → 退回只算寫死色碼，喊出來
///
/// ⚠ Kindling 那格是關鍵教訓：它的 Themes\DarkTheme.xaml 有 33 個 brush 但只有深色值
///   （真相源是 C# 陣列，執行期換值）。天真地選 XAML 檔，淺色值就全是錯的。
///   規則：**提供兩套主題的來源，優先於只有一套的。**
/// </summary>
public static partial class PaletteDetector
{
    // ── 色彩定義的解析 ──
    // ⚠ 舊版三條正則假設「屬性順序固定、且寫在同一行」，兩個假設在外部專案上都不成立：
    //   HandyControl 寫 <SolidColorBrush o:Freeze="True" x:Key="X" Color="..."/>（x:Key 不在第一個），
    //   MahApps 的 <Color x:Key="..."> 與色值分屬不同行。兩者都會整份漏掉。
    //   改成「先抓元素、再從屬性字串裡取值」，順序與換行都不影響。
    // 內容除了 #hex 也可能是具名色（White／Black…）—— HandyControl 的深色檔就這樣寫
    //
    // ⚠ 屬性那一段一律寫 [^<>]，不是 [^>]（2026-12-25 資安掃描）：[^>] 會越過下一個 '<'，一份壞掉的檔裡
    //   一長串沒有 '>' 的 <SolidColorBrush 每一個都從自己掃到下一個 '>'（或檔尾）—— 開頭數 × 檔長，二次方。
    //   合法的 XML 屬性值裡不會有裸的 '<'（要寫 &lt;），所以對讀得懂的檔沒有差別；每一段掃描停在下一個 '<'，總長是線性的。
    //   本檔與 ScopedTag、AliasElement、ThemeDictionaries 的開頭標籤同一條規矩。
    [GeneratedRegex("""<Color\b(?<attrs>[^<>]*)>\s*(?<v>#?\w+)\s*</Color>""")]
    private static partial Regex ColorElement();

    [GeneratedRegex("""<SolidColorBrush\b(?<attrs>[^<>]*?)/?>""")]
    private static partial Regex BrushElement();

    [GeneratedRegex("""\bx:Key\s*=\s*"(?<k>[^"]+)"\s*""")]
    private static partial Regex KeyAttr();

    [GeneratedRegex("""\bColor\s*=\s*"(?<v>[^"]+)"\s*""")]
    private static partial Regex ColorAttr();

    /// <summary>色票值引用另一個 Color 資源。⚠ 舊版只認 StaticResource ——
    /// HandyControl 全用 DynamicResource 跨檔引用，色盤偵測因此完全失敗。</summary>
    [GeneratedRegex("""^\{(?:\w+:)?(?:Static|Dynamic|Theme)Resource\s+(?<c>[\w.]+)\}$""")] // ThemeResource：WinUI／UWP（1.4）；前綴：wpfui 的 {ui:ThemeResource K}（1.7）
    private static partial Regex ResourceRefValue();

    /// <summary>C# 真相源：("Key", "#深色", "#淺色") 三元組。
    /// ⚠「第一個是深、第二個是淺」是假設（Kindling 如此）；之後改由 config 指定。</summary>
    [GeneratedRegex("""\("(?<k>\w+)"\s*,\s*"(?<d>#[0-9A-Fa-f]{6,8})"\s*,\s*"(?<l>#[0-9A-Fa-f]{6,8})"\)""")]
    private static partial Regex CsTuple();

    internal sealed record XamlCandidate(
        string File, string Rel, Dictionary<string, string> Brushes, bool HintDark, bool HintLight);

    internal sealed record CsCandidate(string File, string Rel, Dictionary<string, (string Dark, string Light)> Pal);

    /// <summary>
    /// 色票值只有 #RRGGBB 與 #AARRGGBB 兩種長度有意義（含 '#' 是 7 或 9）。
    /// ⚠ 上面幾條正則寫的是 {6,8}，七位數的打字錯誤（#FF0000A）也會被吃下來，
    /// 而 <see cref="Wcag.Luminance"/> 只讀前六位 —— 等於收下一個畸形色碼、
    /// 默默猜它的前半段，然後回報一個看起來很篤定的對比值。
    /// 與「看不懂就要喊」的原則相反，所以長度不對就不收進色盤；
    /// 用到該鍵的地方自然變成 UnknownKey，走既有的 unresolved 計數喊出來。
    /// </summary>
    /// ⚠ 也要全是十六進位數字：XAML 那兩條正則吃的是 \w，#GGGGGG 長度對、字元不對，
    ///   收進色盤之後 Wcag.Luminance 的 Convert.ToInt32 直接丟例外 —— 整支稽核崩潰、退出碼跳出契約。
    private static bool IsValidHex(string v) => v.Length is 7 or 9 && v[0] == '#' && !v.AsSpan(1).ContainsAnyExcept(HexDigits);

    private static readonly System.Buffers.SearchValues<char> HexDigits =
        System.Buffers.SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>「有定義、但值讀不懂」的標記 —— 只在合併式色盤內部流通，見 <see cref="MergedXamlPalette"/>。</summary>
    private const string InvalidValue = "!invalid";

    /// <summary><c>Color="Transparent"</c> 的色票值（1.11）。
    ///
    /// 透明就是 alpha 0，而 <c>Color="#00FFFFFF"</c> 這個寫法色盤本來就收 —— 所以把具名的
    /// Transparent 折成同一個值，兩種寫法一致。
    /// ⚠ 1.10 之前是**剔除**它（跟具名色表同一套，那張表刻意沒有 Transparent）：於是一個讀得懂的值
    ///   被列進「!! N key(s) dropped —— 色票讀壞了」的名單，用到它的地方記 unknown-palette-key，
    ///   而它其實該穿透到祖先。野外代價是量過的：Playnite 的 `ControlBackgroundBrush`（Desktop 預設主題裡
    ///   就是 <c>Color="Transparent"</c>）一個鍵就有 219 處用到。</summary>
    private const string TransparentValue = "#00FFFFFF";

    /// <summary>字面色值（#hex 或具名色）→ 正規化色碼（#RRGGBB／#AARRGGBB）；讀不懂回傳 null。
    /// WPF 也吃 #RGB／#ARGB 與完整的具名色表 —— 跟 ColorResolver 同一套（色票與使用處的標準要一致）。</summary>
    private static string? LiteralColor(string v)
    {
        if (v.StartsWith('#')) return ColorResolver.NormalizeHex(v);
        if (v.Trim().Equals("Transparent", StringComparison.OrdinalIgnoreCase)) return TransparentValue;
        // {x:Static Colors.Red}（1.4）：色票寫成 Color="{x:Static Colors.Red}" 也是同一個具名色
        return ColorResolver.NamedHex(v)
               ?? (ColorResolver.StaticNamedColour(v) is { } s ? s == "Transparent" ? TransparentValue : s : null);
    }

    /// <summary>
    /// 專案內的檔案，排除建置輸出（bin／obj）與點開頭的目錄（.git、.vs、.claude…）。
    /// ⚠ 只看 root 以下的相對路徑、整段比對、不分大小寫。舊版比對的是含 root 的完整路徑：專案本身放在
    ///   叫 bin 或 obj 的目錄底下（root 用絕對路徑）就整個專案 0 個檔 → 「resolved 0 pairs」exit 1，
    ///   訊息誤導；改傳相對路徑又正常 —— 跟「dark／light 提示只看專案內相對路徑」同一類地雷。
    ///   大小寫敏感則讓 Windows 上的 Bin\ 照掃。
    /// </summary>
    internal static IEnumerable<string> EnumerateFiles(string root, string pattern)
        => EnumerateFiles(root, [pattern]);

    /// <summary>
    /// 同上，一次收好幾種萬用字元、最後一起排序。
    ///
    /// ⚠ **只有稽核的「走檔清單」用兩種萬用字元**（<c>*.xaml</c> 加 <c>*.axaml</c>）。色盤、具名
    ///   Style、轉換器與主題庫索引照舊只收 <c>*.xaml</c>，而那是刻意的：那四個索引讀的全是 WPF
    ///   的語意，把 Avalonia 的字典餵進去會改到色盤的鍵數與偵測描述。<see cref="Auditor"/> 的
    ///   <c>_nonWpf</c> 註解把那個盲區寫成明文（混合專案裡 Avalonia 的 <c>.xaml</c> 字典還是會
    ///   餵進色盤），並且說「要補的話是 PaletteDetector 自己的一件事，不要夾帶」—— 這裡照做。
    ///
    /// ⚠ 不要改成「每種萬用字元各走一趟再接起來」：排序是在最後一次做的，分兩趟會得到兩段
    ///   各自排好的清單，而「同名定義取第一個」這類規則跟著順序走。
    /// </summary>
    internal static IEnumerable<string> EnumerateFiles(string root, IReadOnlyList<string> patterns)
        => Walk(root, patterns)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(f => !IsExcluded(Path.GetRelativePath(root, f)))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 走 <paramref name="root"/> 底下的目錄樹，**不進連結**（符號連結、junction），也不讀連結的檔案。
    ///
    /// ⚠ 舊版是 <c>Directory.EnumerateFiles(root, p, SearchOption.AllDirectories)</c>，會跟著連結走：
    ///   公開 repo 的 PR 可以放一個指到 repo 外面（家目錄、別的專案）的 junction，這支就去讀那裡的
    ///   XAML 與 C#，檔名與內容的片段進到報告、PR 留言與 SARIF；指回自己的連結則讓走樹繞圈子
    ///   （2026-12-24 稽核；SECURITY.md 把「讀到根目錄外面」列為漏洞）。做法照 XamlA11y 的 XamlFiles.Enumerate：
    ///   自己的堆疊、走過的目錄記完整路徑、目錄是連結就不進、檔案是連結就不讀。
    /// ⚠ 萬用字元的比對**刻意沿用** <c>Directory.EnumerateFiles</c>（逐目錄、TopDirectoryOnly）：
    ///   自己寫比對的話大小寫與萬用字元的細節在 Windows／Linux 上會跟以前不一樣，檔案清單就變了。
    /// ⚠ 讀不了的目錄照舊丟例外（跟以前一樣），不要在這裡吞掉 —— 吞掉 = 少看一塊而且沒人知道。
    /// </summary>
    private static IEnumerable<string> Walk(string root, IReadOnlyList<string> patterns)
    {
        var visited = new HashSet<string>(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<string>();
        // 起點自己是連結也不進（2026-12-25 資安掃描）：舊版只查走到的子目錄，PR 把 root 那個資料夾換成連結就整棵樹
        // 改道到 repo 外面。CLI 在這之前就用 LinkOnTheWayTo 喊 exit 2；這一道給沒走 CLI 的呼叫端
        if (IsRealLink(root)) yield break;
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            if (!visited.Add(Path.GetFullPath(dir))) continue;
            foreach (var pattern in patterns)
                foreach (var file in Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly))
                    if (!IsLink(new FileInfo(file))) yield return file;
            foreach (var sub in Directory.EnumerateDirectories(dir))
                if (!IsLink(new DirectoryInfo(sub))) stack.Push(sub);
        }
    }

    /// <summary>
    /// 掃描根目錄自己、或它在目前目錄底下的上層資料夾，有沒有一個是連結（符號連結、junction）—— 回傳第一個，沒有就 null。
    ///
    /// ⚠ 為什麼（2026-12-25 資安掃描）：<see cref="Walk"/> 只對走到的子目錄問 <see cref="IsLink"/>，起點本身不問。
    ///   PR 可以把 Action 的 <c>root</c> 指的那個資料夾（或它的上一層）換成指到 repo 外面的連結，整次掃描就去讀那裡。
    /// ⚠ 只查目前目錄**底下**那一段（那一段在被掃的 checkout 裡）；root 不在目前目錄底下時只查 root 自己。
    ///   往上查到檔案系統的根會誤殺正常的機器設定（macOS 的 <c>/var</c>、<c>/tmp</c> 本身就是連結）。
    /// ⚠ **由外往內查**（提交後的審查第三輪）：先問最深的那一層的話，作業系統解析它的路徑時已經穿過上面那個連結了 ——
    ///   上一層指到 <c>\\host\share</c> 的時候，那一下就連出去了。
    /// </summary>
    internal static string? LinkOnTheWayTo(string root)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var cwd = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory.GetCurrentDirectory()));
        var underCwd = full.StartsWith(cwd + Path.DirectorySeparatorChar, comparison);
        var chain = new List<string>();
        for (var dir = full; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (underCwd ? string.Equals(dir, cwd, comparison) : !string.Equals(dir, full, comparison)) break;
            chain.Add(dir);
        }
        for (var i = chain.Count - 1; i >= 0; i--)
            if (IsRealLink(chain[i])) return chain[i];
        return null;
    }

    /// <summary>
    /// 設定檔指名的檔案本身是連結（含指不到東西的），或它經過的資料夾是連結 → 回那一個。
    /// 提交後的資安審查改了三輪，每一條都有理由：
    /// <list type="bullet">
    /// <item>**查到它跟根目錄的共同上層為止**：第一版只查根目錄底下、第二版多查目前目錄底下，兩版都在
    /// 「cwd 是 app、root 是 <c>.</c>、檔案是 <c>../Colors/A.xaml</c>」時直接放行。共同上層以上不查
    /// （那是跑的人的機器，不是被掃的分支；同 <see cref="LinkOnTheWayTo"/>）。</item>
    /// <item>**由外往內查，檔案本身最後**：先問檔案的話，解析它的路徑時已經穿過上面的連結（指到網路分享就連出去了）。</item>
    /// <item>**讀不出來的那一層當成拒絕**，不是放行。</item>
    /// <item>**只有 macOS 才跳過檔案系統根目錄底下那一層**（<c>/tmp</c>、<c>/var</c>、<c>/etc</c> 本身是系統的連結，
    /// 共同上層退到 <c>/</c> 時會碰到）。第二輪對每個系統都跳過，checkout 放在磁碟根目錄（<c>D:\app</c>、
    /// 色盤在 <c>D:\Colors</c>）時 <c>D:\Colors</c> 就沒人查。</item>
    /// </list>
    /// </summary>
    internal static string? LinkOnTheWayToFile(string root, string full)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var stop = CommonAncestor(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)), full, comparison);
        var fsRoot = Path.GetPathRoot(full);
        var chain = new List<string>();
        for (var p = full; p is not null; p = Path.GetDirectoryName(p))
        {
            if (stop is not null && string.Equals(p, stop, comparison)) break;
            if (string.Equals(p, fsRoot, comparison)) break;
            if (OperatingSystem.IsMacOS() && !string.Equals(p, full, comparison)
                && string.Equals(Path.GetDirectoryName(p), fsRoot, comparison)) break;
            chain.Add(p);
        }
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            try
            {
                FileSystemInfo info = i == 0 ? new FileInfo(chain[i]) : new DirectoryInfo(chain[i]);
                if (info.LinkTarget is not null) return chain[i];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return chain[i]; }
        }
        return null;
    }

    /// <summary>兩個完整路徑逐段比對的共同上層；連根都不同（另一顆磁碟）時 null。</summary>
    private static string? CommonAncestor(string a, string b, StringComparison comparison)
    {
        for (var dir = a; dir is not null; dir = Path.GetDirectoryName(dir))
            if (string.Equals(b, dir, comparison) || b.StartsWith(Path.TrimEndingDirectorySeparator(dir) + Path.DirectorySeparatorChar, comparison))
                return dir;
        return null;
    }

    /// <summary>
    /// 路徑在目前目錄**外面**時（<c>../src/App</c>、<c>../reports/x.json</c>），從它跟目前目錄的共同上層往內、到它的上一層為止，
    /// 有沒有一層是連結 —— 回第一個，沒有就 null。路徑本身不查（根目錄與輸出檔本身今天就擋了），在目前目錄底下的也不查
    /// （那一段今天也擋了）。
    ///
    /// ⚠ 為什麼要這一格（2026-12-26 攻擊面分析 F301、F302）：只查目前目錄底下的話，路徑離開目前目錄時只看到最後一段，所以
    ///   <c>working-directory: tools</c> ＋ <c>root: ../src/App</c> 而 <c>src</c> 是被掃的分支放的連結時，整次掃描改道。
    ///   2.6.0 起呼叫端拒絕（exit 2）—— 收緊驗證本來要等 major，維護者同意當安全修正在 2.x 做（CHANGELOG 的 Upgrading）。
    /// ⚠ 由外往內查、碰到第一個就停（同 <see cref="LinkOnTheWayToFile"/>）：後面那幾層不解析，指到網路分享的連結不會被穿過去。
    ///   所以呼叫端要先問這一格、再問目前目錄底下那一段。
    /// ⚠ 讀不出來的那一層**不**當成連結（跟 <see cref="LinkOnTheWayToFile"/> 相反）：這一段在目前目錄外面，多半是 runner 自己的資料夾，
    ///   被掃的分支改不了它的權限；當成連結的話讀不到屬性的機器會無故 exit 2。
    /// ⚠ 只有 macOS 跳過檔案系統根目錄底下那一層（<c>/tmp</c>、<c>/var</c> 本身是系統的連結），同 <see cref="LinkOnTheWayToFile"/>。
    /// </summary>
    internal static string? LinkAboveOutsideCwd(string path)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var cwd = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory.GetCurrentDirectory()));
        if (string.Equals(full, cwd, comparison) || full.StartsWith(cwd + Path.DirectorySeparatorChar, comparison)) return null;
        var stop = CommonAncestor(cwd, full, comparison);
        if (stop is null) return null;   // 另一顆磁碟：那是跑的人的機器，不是被掃的分支
        if (string.Equals(stop, full, comparison)) return null;   // 路徑是目前目錄的上層（root 寫 ..）：它到目前目錄之間不在它的路上
        var fsRoot = Path.GetPathRoot(full);
        var chain = new List<string>();
        for (var p = Path.GetDirectoryName(full); p is not null; p = Path.GetDirectoryName(p))
        {
            if (string.Equals(p, stop, comparison) || string.Equals(p, fsRoot, comparison)) break;
            if (OperatingSystem.IsMacOS() && string.Equals(Path.GetDirectoryName(p), fsRoot, comparison)) break;
            chain.Add(p);
        }
        for (var i = chain.Count - 1; i >= 0; i--)
            if (IsRealLink(chain[i])) return chain[i];
        return null;
    }

    /// <summary>
    /// 這個資料夾**真的**是連結（有連結目標：符號連結或 junction）。⚠ 只看 ReparsePoint 屬性的話，OneDrive 同步的資料夾
    /// 也會中 —— 子目錄那一關（<see cref="IsLink"/>）寧可錯殺，起點這一關錯殺的代價是整次 exit 2，所以要準。
    /// </summary>
    private static bool IsRealLink(string dir)
    {
        try { return new DirectoryInfo(dir).LinkTarget is not null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// 是不是連結。目錄：有 LinkTarget 或帶 ReparsePoint 屬性就算（junction 與符號連結都是）。
    /// 檔案：要**兩個都有**才算 —— OneDrive 的雲端檔也帶 ReparsePoint，那不是連結，跳過它等於少讀真的檔（同 XamlA11y）。
    /// 讀不到屬性的當成連結：不確定就不進去。
    /// </summary>
    private static bool IsLink(FileSystemInfo info)
    {
        try
        {
            var reparse = info.Attributes.HasFlag(FileAttributes.ReparsePoint);
            return info is DirectoryInfo ? reparse || info.LinkTarget is not null : reparse && info.LinkTarget is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// 稽核要走的 XAML 檔的萬用字元。<c>.axaml</c> 收進來是為了**看得見** —— 只收 <c>*.xaml</c>
    /// 的時候，一個真正的 Avalonia 專案在這支工具眼裡是「files 0」，而那句話跟「掃描根目錄
    /// 打錯了」長得一模一樣。收進來之後它們走 <see cref="DialectScope"/>
    /// 那條路：點名、不稽核。**憲法第 2 條要分開的兩件事裡，「工具沒看到」也包括「工具沒去找」。**
    /// </summary>
    internal static readonly string[] AuditPatterns = ["*.xaml", "*.axaml"];

    /// <summary>
    /// 這次稽核的方言的 XAML 檔 —— **色盤與四個索引都走這一個**。
    ///
    /// <para>⚠ <paramref name="scope"/> <b>刻意沒有預設值</b>。1.12 的 bug 不是邏輯寫錯，是
    /// <see cref="PaletteDetector"/>、<see cref="StyleIndex"/>、<see cref="ConverterIndex"/>、
    /// <see cref="ThemeLibraries"/> 與 <see cref="WinUiTheme"/> 五個消費端裡**有人沒走到方言閘門** ——
    /// 於是一個 Avalonia 專案自己定義的色票鍵一個都進不了色盤（SukiUI 實測 263 筆
    /// <c>unknown-palette-key</c>、覆蓋率 1.7%）。必填的參數讓下一個消費端**沒辦法忘記**。</para>
    ///
    /// <para>⚠ 純 WPF 專案拿到的清單與 1.12 逐位元組相同：沒有 Avalonia 檔的時候
    /// <see cref="DialectScope.Others"/> 只剩 MAUI／Xamarin（那兩種本來就被點名），而
    /// <c>*.axaml</c> 在那種專案裡不存在。</para>
    /// </summary>
    internal static IEnumerable<string> EnumerateXaml(string root, DialectScope scope)
        => EnumerateFiles(root, AuditPatterns).Where(scope.Includes);

    /// <summary>
    /// ⚠ 點開頭的目錄要一起排除，理由跟 bin／obj 不同：那底下可能放著整個專案的**複本**。
    ///   實測 `.claude/worktrees/` 的三份副本讓 Kindling 的 1 個 fail 報成 3 個、QuillNest 的 2 個報成 10 個，
    ///   數字直接失真。更糟的是 --write-baseline：baseline 的鍵裡會寫進 `clever-curran-d23c1c` 這種
    ///   暫時性的 worktree 名字，worktree 一清掉 baseline 立刻過期，下一次跑就把每一筆真實 pair 都報成 NEW。
    ///   影響範圍是所有用 git worktree、Claude Code worktree 或 vendored 副本的人。
    /// </summary>
    private static bool IsExcluded(string rel)
    {
        var segments = rel.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        // 最後一段是檔名，只看目錄段
        return segments.Take(segments.Length - 1)
            .Any(s => s.StartsWith('.')
                      || s.Equals("bin", StringComparison.OrdinalIgnoreCase)
                      || s.Equals("obj", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 根元素是 ResourceDictionary 的檔，才是可以排除出 UI 掃描的「色盤／資源字典」。
    ///
    /// ⚠ 「當色盤來源」與「排除出 UI 掃描」是兩件事。舊版綁在一起：合併式色盤收了任何含
    ///   keyed brush／Color 的 XAML，於是在 Window.Resources 放一個區域 brush 的視窗、在
    ///   Application.Resources 放色票的 App.xaml，整檔從稽核消失 —— files 少算、沒有任何提示，
    ///   裡面真實的不合格就這樣不見了。區域 brush 照樣當色盤來源（畫面上引用得到它），
    ///   但只有字典檔才不是畫面。讀不出根元素的壞檔不排除，交給稽核端喊 parse failed。
    /// </summary>
    internal static bool IsResourceDictionaryFile(string file)
    {
        try
        {
            using var r = SafeXml.Reader(file);
            r.MoveToContent();
            return r.LocalName == "ResourceDictionary";
        }
        catch { return false; }
    }

    /// <summary>
    /// 主題字典的歸屬（色盤來自分開的深／淺字典時才建）：專案裡每個帶主題提示的字典檔（與合併式色盤同一套
    /// <see cref="ThemeHint"/>），加上明確指定的深／淺兩檔（主題配對、config 強制 pair；指定的優先）。
    /// 只收根元素是 ResourceDictionary 的檔（畫面檔不是「某個主題的字典」），測試素材不算。
    /// ⚠ 舊版只看「貢獻了色票的檔」：Style 放在不含色票的主題檔（Themes/Dark/Styles.xaml 搭配
    ///   Themes/Dark/Colors.xaml）時被當成兩個主題共用，Dark 的 Chip 配淺色底照樣編出 1.16:1（審查素材 b4split）。
    /// ⚠ 但只評單欄認錯會藏 fail：兩個主題共用的 Styles/DarkButton.xaml（按鈕叫 DarkButton）被判成只屬於深色，
    ///   淺色 1.36:1 的 fail 消失（審查素材 hint-falsepos）。所以：
    ///   - 定義了色票的字典：嚴格提示（<see cref="ThemeHint"/>）就算 —— 它的色票在合併式色盤裡本來就只算那一側；
    ///   - 只放 Style 的字典：要有對應檔（同一路徑、dark↔light 互換後的檔存在）才算；
    ///   - 有對應檔時，寬鬆提示（<see cref="GroupHint"/>，例 darktheme.xaml ↔ lighttheme.xaml）也算。
    /// </summary>
    private static Dictionary<string, ThemeSide> ThemeSides(string root, DialectScope scope, string? darkFile = null, string? lightFile = null)
    {
        var sides = new Dictionary<string, ThemeSide>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in EnumerateXaml(root, scope))
        {
            var rel = Path.GetRelativePath(root, f);
            if (LooksLikeFixture(rel) || !IsResourceDictionaryFile(f)) continue;
            if (ThemeHint(rel) is { } side && (DefinesColours(f) || CounterpartExists(root, rel, side)))
                sides[Path.GetFullPath(f)] = side;
            else if (GroupHint(rel) is { } loose && CounterpartExists(root, rel, loose))
                sides[Path.GetFullPath(f)] = loose;
        }
        if (darkFile is not null && IsResourceDictionaryFile(darkFile)) sides[Path.GetFullPath(darkFile)] = ThemeSide.Dark;
        if (lightFile is not null && IsResourceDictionaryFile(lightFile)) sides[Path.GetFullPath(lightFile)] = ThemeSide.Light;
        return sides;
    }

    private static bool DefinesColours(string file)
    {
        if (ParseColorDefs(file, keepInvalid: true).Count > 0) return true;
        var (lit, refs) = ParseBrushDefs(file, keepInvalid: true);
        return lit.Count + refs.Count > 0;
    }

    /// <summary>
    /// 另一個主題的對應檔存在嗎：相對路徑裡的某一段把 dark 換成 light（或反過來，保留大小寫）之後的檔。
    /// 一次只換一段（資料夾叫 Starlight/ 的話，Starlight/Themes/Light.xaml 的對應檔是 Starlight/Themes/Dark.xaml，
    /// 不是 Stardark/…）。
    /// </summary>
    internal static bool CounterpartExists(string root, string rel, ThemeSide side)
    {
        var segments = rel.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var (from, to) = side == ThemeSide.Dark ? ("dark", "light") : ("light", "dark");
        for (var i = 0; i < segments.Length; i++)
        {
            var swapped = Regex.Replace(segments[i], from, m =>
                m.Value == m.Value.ToUpperInvariant() ? to.ToUpperInvariant() :
                char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(to[0]) + to[1..] : to,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (swapped == segments[i]) continue;
            var candidate = segments.ToArray();
            candidate[i] = swapped;
            var path = Path.GetFullPath(Path.Combine(root, Path.Combine(candidate)));
            // 不穿過連結探測（2026-12-26 攻擊面分析 F203）：換掉的那一段是走樹時沒看過的路徑（走樹不進連結，所以這個檔
            // 不在檔案清單裡），PR 可以把 Light/ 換成指到 \\host\share 的連結 —— File.Exists 一碰就連出去，預設設定就會發生。
            // 經過連結的對應檔當成不存在：走樹本來也看不到它
            if (LinkOnTheWayToFile(root, path) is not null) continue;
            if (File.Exists(path)) return true;
        }
        return false;
    }

    /// <summary>
    /// 嚴格的檔名提示（只給「只評單欄」的 <see cref="ThemeSides"/> 用）：這個檔只屬於深色或淺色主題嗎？
    /// 看「檔名（不含副檔名）」與「最後一段目錄」，切成詞（與 <see cref="LooksLikeFixture"/> 同一套詞邊界：
    /// . - _ 與大小寫轉換），有一個詞恰好是 dark 或 light。兩種都有、或都沒有 → null。
    /// ⚠ 舊版對整條相對路徑做子字串比對：Highlight、Lightweight、Spotlight 都命中 light，資料夾叫 Starlight/
    ///   的話整個專案每個檔都帶 light 提示 —— 中性檔被當成只屬於淺色主題、只評淺色那欄，深色主題下的真 fail
    ///   消失（審查素材 b4hl、b4dir）。認錯一個「只屬於某主題」的檔會藏 fail，所以這裡要嚴。
    /// ⚠ 色盤分組不能用這個：認不得的寫法（darktheme.xaml、Dark2.xaml、深色Dark.xaml、Themes/Dark/Colors/Palette.xaml）
    ///   會讓兩個主題的字典都變成中性、整個色盤塌成單一主題（審查最後一輪 1）。分組用寬鬆的 <see cref="GroupHint"/>。
    /// </summary>
    internal static ThemeSide? ThemeHint(string rel)
    {
        var segments = rel.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return null;
        bool dark = false, light = false;
        void Scan(string segment)
        {
            foreach (var w in WordBoundary().Split(segment))
            {
                if (w.Equals("dark", StringComparison.OrdinalIgnoreCase)) dark = true;
                else if (w.Equals("light", StringComparison.OrdinalIgnoreCase)) light = true;
            }
        }
        Scan(Path.GetFileNameWithoutExtension(segments[^1]));
        if (segments.Length >= 2) Scan(segments[^2]);
        return dark == light ? null : dark ? ThemeSide.Dark : ThemeSide.Light;
    }

    /// <summary>
    /// 寬鬆的檔名提示（色盤分組、主題配對的候選用）：嚴格提示認得就用它，否則退回 v0.6.1 的子字串比對
    /// （專案內相對路徑含 dark 或 light、只含其一）。分組認錯的代價是某個鍵只剩一側有值、缺的一側退回另一側
    /// （v0.6.1 起一直如此）；分組認不得的代價是兩套主題塌成一套、整欄淺色值消失 —— 後者大得多。
    /// </summary>
    internal static ThemeSide? GroupHint(string rel)
    {
        if (ThemeHint(rel) is { } side) return side;
        var n = rel.ToLowerInvariant();
        bool d = n.Contains("dark"), l = n.Contains("light");
        return d == l ? null : d ? ThemeSide.Dark : ThemeSide.Light;
    }


    /// <summary>畫面檔：根元素讀得出來、而且不是 ResourceDictionary 或 Application（App.xaml 的
    /// Application.Resources 是整個 App 的範圍，照全域處理）。它的區域資源只在那個畫面裡生效。</summary>
    internal static bool IsScreenFile(string file) => RootKindOf(file) == RootKind.Screen;

    internal enum RootKind { Unreadable, ResourceDictionary, Application, Screen }

    /// <summary>
    /// XAML 檔的根元素是哪一種。Application 包含它的子類別：根元素名稱以 Application 結尾
    /// （Prism 的 &lt;prism:PrismApplication&gt;），或根元素底下有 &lt;…Application.Resources&gt;
    /// （&lt;local:App&gt;&lt;Application.Resources&gt; 這種以自訂子類別當根元素的寫法）。
    /// ⚠ 舊判定只認名稱恰為 Application：PrismApplication 的 App.xaml 被當成畫面，Application.Resources 的鍵
    ///   全變成那個「畫面」的區域鍵，其他畫面一律 unknown-palette-key（審查素材 loc-prism2：真 fail 消失、exit 1 → 0）。
    /// </summary>
    internal static RootKind RootKindOf(string file)
    {
        try
        {
            using var r = SafeXml.Reader(file);
            r.MoveToContent();
            if (r.LocalName == "ResourceDictionary") return RootKind.ResourceDictionary;
            if (r.LocalName.EndsWith("Application", StringComparison.Ordinal)) return RootKind.Application;
            if (r.IsEmptyElement) return RootKind.Screen;
            var depth = r.Depth;
            r.Read();
            while (!r.EOF && !(r.NodeType == System.Xml.XmlNodeType.EndElement && r.Depth == depth))
            {
                if (r.NodeType == System.Xml.XmlNodeType.Element && r.Depth == depth + 1)
                {
                    if (r.LocalName.EndsWith("Application.Resources", StringComparison.Ordinal)) return RootKind.Application;
                    r.Skip();
                }
                else r.Read();
            }
            return RootKind.Screen;
        }
        catch { return RootKind.Unreadable; }
    }

    /// <summary>同 <see cref="RootKindOf(string)"/>，給已經載入的文件用（具名 Style 索引的全域判定）。</summary>
    internal static bool IsApplicationRoot(System.Xml.Linq.XElement root)
        => root.Name.LocalName.EndsWith("Application", StringComparison.Ordinal) ||
           root.Elements().Any(e => e.Name.LocalName.EndsWith("Application.Resources", StringComparison.Ordinal));

    /// <summary>畫面檔區域 brush 的值：深淺兩欄。兩欄都是 null 時，<see cref="MissingColor"/> 是 null = 讀不懂
    /// （執行期才知道，例如 Color="{Binding …}"）；不是 null = 引用的 Color 在畫面與全域都找不到（點名它）。</summary>
    internal sealed record LocalBrush(string? Dark, string? Light, string? MissingColor = null);

    /// <summary>
    /// 畫面檔自己的區域 brush 在那個畫面裡蓋過全域色盤（WPF 的資源查找先找近的）。
    /// 字面色深淺同值；引用 Color 鍵的對 <paramref name="global"/> 的 Color 表逐側解析（跟著主題走）。
    /// </summary>
    internal static Dictionary<string, LocalBrush> LocalOverrides(string file, Palette global)
    {
        var overrides = new Dictionary<string, LocalBrush>();
        if (!IsScreenFile(file)) return overrides;
        // 畫面自己的 ThemeDictionaries（WinUI，1.4）：深淺各用自己那一份。⚠ 不拆的話整份檔一起解，同鍵先出現的贏 ——
        //   深色欄拿到 Default／Light 那一份的值，是編出來的比值（WinUI Gallery 的 XamlResourcesPage 實測抓到）
        // ⚠ 這一層**不遮** <Style>／模板裡的資源（1.11）：畫面檔自己寫在 <Button.Resources>（哪怕在
        //   DataTemplate 深處）的 brush 在執行期真的蓋過全域，而這一層的可見範圍本來就只有這個檔。
        //   遮掉的話 MaterialDesign 的 DataGrids.xaml 那三顆按鈕會從「本地的 Orange」退回全域主題色 ——
        //   兩種都不精確（本地層是整個檔，不是子樹），但那是 1.0 就在的既有近似，不在這一版的範圍內。
        //   1.11 遮的是**全域色盤**那幾條路：區域資源不該讓一個只放樣式的檔變成主題色票來源。
        if (ReadTextOrNull(file, maskScoped: false) is not { } text) return overrides;
        if (ThemeDictionarySections(text) is { } td)
        {
            var neutral = LocalOverridesOf(td.Neutral, global);
            var dark = td.Dark is null ? null : LocalOverridesOf(td.Dark, global);
            var light = td.Light is null ? null : LocalOverridesOf(td.Light, global);
            foreach (var (k, v) in neutral) overrides[k] = v;
            foreach (var k in (dark?.Keys ?? Enumerable.Empty<string>()).Concat(light?.Keys ?? Enumerable.Empty<string>()).Distinct())
            {
                // 只有一個主題定義的鍵：另一個主題下往外層找（app 層、框架），工具不知道 —— 讀不懂，不拿另一個主題的值補
                var d = dark?.GetValueOrDefault(k)?.Dark;
                var l = light?.GetValueOrDefault(k)?.Light;
                overrides[k] = d is null || l is null ? new LocalBrush(null, null) : new LocalBrush(d, l);
            }
            return overrides;
        }
        return LocalOverridesOf(text, global);
    }

    /// <summary>一段區域定義（Color 表＋brush 表＋別名）→ 區域 brush。字面色深淺同值；引用 Color 的逐側解析。</summary>
    private static Dictionary<string, LocalBrush> LocalOverridesOf(string text, Palette global)
    {
        var overrides = new Dictionary<string, LocalBrush>();
        var own = ParseColorDefsText(text, keepInvalid: true);
        var (lit, refs) = ParseBrushDefsText(text, keepInvalid: true);
        foreach (var (k, v) in lit) overrides[k] = v is InvalidValue ? new LocalBrush(null, null) : new LocalBrush(v, v);
        foreach (var (k, c) in refs)
        {
            // Color 引用對「這個畫面自己的 Color ∪ 全域 Color 表」逐側解析（畫面自己的優先）。
            // ⚠ 舊版只收字面值：區域 Accent 引用 WarnColor（黃），報告卻用全域 Accent 的藍（審查素材 m3）
            var d = ResolveRef(c, key => own.GetValueOrDefault(key) ?? global.DarkColors.GetValueOrDefault(key));
            var l = ResolveRef(c, key => own.GetValueOrDefault(key) ?? global.LightColors.GetValueOrDefault(key));
            overrides[k] =
                d is InvalidValue || l is InvalidValue ? new LocalBrush(null, null) :          // 讀不懂
                d is null || l is null ? new LocalBrush(null, null, c.Split('@')[0]) :         // 找不到那個 Color（任一主題）
                new LocalBrush(d, l);
        }
        // 別名（1.4）：先找這個畫面自己的，再找全域的 brush 與 Color（全域在稽核時已含框架預設色與解好的別名）
        foreach (var (k, target) in ParseAliasDefsText(text))
        {
            if (overrides.ContainsKey(k)) continue;
            overrides[k] =
                overrides.TryGetValue(target, out var ownTarget) ? ownTarget :
                global.Entries.TryGetValue(target, out var g) ? new LocalBrush(g.Dark, g.Light) :
                global.DarkColors.GetValueOrDefault(target) is { } cd && cd.StartsWith('#') &&
                global.LightColors.GetValueOrDefault(target) is { } cl && cl.StartsWith('#') ? new LocalBrush(cd, cl) :
                global.RuntimeKeys.Contains(target) ? new LocalBrush(null, null) :                 // 指向執行期才知道的鍵
                new LocalBrush(null, null, target);                                                 // 找不到：點名它指向的鍵
        }
        return overrides;
    }

    /// <summary>
    /// 資源別名（1.4）：<c>&lt;StaticResource x:Key="A" ResourceKey="B"/&gt;</c>（DynamicResource、ThemeResource 元素同）。
    /// WinUI 常用它把自己的鍵指到框架的主題資源；WPF 也有人這樣寫。回傳 A → B。
    /// </summary>
    internal static Dictionary<string, string> ParseAliasDefsText(string text)
    {
        var aliases = new Dictionary<string, string>();
        foreach (Match m in AliasElement().Matches(text))
        {
            var attrs = m.Groups["attrs"].Value;
            if (Attr(KeyAttr(), attrs) is { } key && Attr(ResourceKeyAttr(), attrs) is { } target && key != target)
                aliases.TryAdd(key, target);
        }
        return aliases;
    }

    [GeneratedRegex(@"<(?:\w+:)?(?:Static|Dynamic|Theme)Resource\b(?<attrs>[^<>]*?)/?>")] // [^<>]：見 ColorElement
    private static partial Regex AliasElement();

    [GeneratedRegex("""\bResourceKey\s*=\s*"(?<v>[^"{}]+)"\s*""")]
    private static partial Regex ResourceKeyAttr();

    /// <summary>專案字典（不含畫面檔、測試素材）裡的別名，依主題分側：主題檔各佔自己那側、ThemeDictionaries 依 x:Key、中性的兩側都給。</summary>
    internal static Dictionary<string, (string? Dark, string? Light)> CollectAliases(string root, DialectScope scope)
    {
        var dark = new Dictionary<string, string>();
        var light = new Dictionary<string, string>();
        var neutral = new List<Dictionary<string, string>>();
        foreach (var f in EnumerateXaml(root, scope))
        {
            var rel = Path.GetRelativePath(root, f);
            if (LooksLikeFixture(rel) || IsScreenFile(f) || ReadTextOrNull(f) is not { } text) continue;
            var hint = GroupHint(rel);
            void Add(Dictionary<string, string> aliases, ThemeSide? side)
            {
                if (side == ThemeSide.Dark) foreach (var (k, t) in aliases) dark.TryAdd(k, t);
                else if (side == ThemeSide.Light) foreach (var (k, t) in aliases) light.TryAdd(k, t);
                else neutral.Add(aliases);
            }
            if (ThemeDictionarySections(text) is { } td)
            {
                Add(ParseAliasDefsText(td.Neutral), hint);
                if (td.Dark is not null) Add(ParseAliasDefsText(td.Dark), ThemeSide.Dark);
                if (td.Light is not null) Add(ParseAliasDefsText(td.Light), ThemeSide.Light);
            }
            else Add(ParseAliasDefsText(text), hint);
        }
        foreach (var aliases in neutral) foreach (var (k, t) in aliases) { dark.TryAdd(k, t); light.TryAdd(k, t); }
        return dark.Keys.Concat(light.Keys).Distinct()
            .ToDictionary(k => k, k => (dark.GetValueOrDefault(k), light.GetValueOrDefault(k)));
    }

    /// <summary>
    /// 把色盤裡的別名解成色票（1.4）。在偵測最後做（框架預設主題色補進來之後）：別名常指向框架的鍵。
    /// 別名可以串（A → B → C），一輪解不完就再一輪。解得出來的進 <see cref="Palette.Entries"/>；
    /// 指向執行期才知道的鍵 → 跟著執行期才知道；找不到 → unknown-palette-key，點名它指向的鍵。
    /// 只在一個主題定義的別名，另一個主題沒有值：不拿另一個主題的補，整個算找不到。
    /// </summary>
    internal static void ResolveAliases(Palette pal)
    {
        string? Lookup(string? target, bool dark)
        {
            if (target is null) return null;
            if (pal.Entries.TryGetValue(target, out var e)) return dark ? e.Dark : e.Light;
            var c = (dark ? pal.DarkColors : pal.LightColors).GetValueOrDefault(target);
            return c is not null && c.StartsWith('#') ? c : null;
        }
        bool Done(string k) => pal.Entries.ContainsKey(k) || pal.RuntimeKeys.Contains(k);
        for (var pass = 0; pass < 16; pass++)
        {
            var changed = false;
            foreach (var (k, (td, tl)) in pal.Aliases)
            {
                if (Done(k)) continue;
                if (Lookup(td, true) is { } d && Lookup(tl, false) is { } l) { pal.Entries[k] = (d, l); changed = true; }
                else if (td is not null && pal.RuntimeKeys.Contains(td) || tl is not null && pal.RuntimeKeys.Contains(tl))
                { pal.RuntimeKeys.Add(k); changed = true; }
            }
            if (!changed) break;
        }
        foreach (var (k, (td, tl)) in pal.Aliases)
            if (!Done(k)) pal.MissingRefs.TryAdd(k, td ?? tl!);
    }

    /// <summary>色盤來源檔 → 不算進 files 的「字典檔」（只留根元素是 ResourceDictionary 的；照樣稽核）。</summary>
    private static HashSet<string> UiExclusions(IEnumerable<string> paletteFiles)
        => new(paletteFiles.Where(IsResourceDictionaryFile), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 色盤檔是用正則掃原始文字的 —— 先把 XML 註解拿掉。
    /// ⚠ 舊版直接掃：註解掉的舊定義（&lt;!-- 舊值：&lt;SolidColorBrush x:Key="Fg" Color="#333333"/&gt; --&gt;）
    ///   也被收進色盤，而且同鍵後者覆蓋前者 —— 報告用一個已經失效的值算出篤定的比值，
    ///   舊值比較亮時就藏掉真實的 fail；被註解掉的 brush 也會讓畫面檔看起來像色盤來源。
    /// </summary>
    private static string ReadXamlWithoutComments(string file, bool maskScoped = true)
    {
        var text = StripXmlComments(ReadAllTextBounded(file));
        return maskScoped ? MaskScopedResources(text) : text;
    }

    /// <summary>
    /// 每個 <c>&lt;!-- … --&gt;</c> 換成一個空白（同舊版的 <c>&lt;!--.*?--&gt;</c> 取代）。
    /// ⚠ 不用正則（2026-12-25 資安掃描）：惰性的 <c>.*?</c> 在沒有收尾的時候，每一個 <c>&lt;!--</c> 都從自己掃到檔尾 ——
    ///   一份重複 <c>&lt;!--</c> 的壞檔是二次方。這裡找不到 <c>--&gt;</c> 就停（後面的開頭也找不到），結果跟正則一樣。
    /// </summary>
    internal static string StripXmlComments(string text)
    {
        var open = text.IndexOf("<!--", StringComparison.Ordinal);
        if (open < 0) return text;
        var sb = new System.Text.StringBuilder(text.Length);
        var from = 0;
        while (open >= 0)
        {
            var close = text.IndexOf("-->", open + 4, StringComparison.Ordinal);
            if (close < 0) break;
            sb.Append(text, from, open - from).Append(' ');
            from = close + 3;
            open = text.IndexOf("<!--", from, StringComparison.Ordinal);
        }
        return sb.Append(text, from, text.Length - from).ToString();
    }

    /// <summary>
    /// <c>File.ReadAllText</c>，但最多只讀檔案系統回報的長度（2026-12-25 資安掃描）。
    /// ⚠ 設定檔可以指名機器上的任何檔（<c>palette.darkFile</c>…），而 Unix 上 <c>/dev/zero</c>、<c>/dev/urandom</c> 這種
    ///   裝置也算「存在的檔案」：讀全部 = 讀不完或把記憶體吃光。一般檔案的長度就是它的內容，結果逐位元組相同；
    ///   裝置回報的長度是 0，讀到的就是空的（跟一份空檔一樣處理，不會卡住）。
    /// 編碼跟 <c>File.ReadAllText</c> 一樣：UTF-8，看 BOM。
    /// </summary>
    internal static string ReadAllTextBounded(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length;
        try { length = fs.Length; }
        catch (NotSupportedException) { length = 0; }   // 不能定位的串流（管線之類）：沒有長度可信，當成空的
        if (length > int.MaxValue) throw new IOException($"{file} is too large to read ({length} bytes)");
        var bytes = new byte[length];
        var read = 0;
        while (read < bytes.Length)
        {
            var n = fs.Read(bytes, read, bytes.Length - read);
            if (n == 0) break;
            read += n;
        }
        using var reader = new StreamReader(new MemoryStream(bytes, 0, read), System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 把 <c>&lt;Style&gt;</c> 與各種模板的整個子樹換成空白（1.11）。
    ///
    /// 它們裡面的 <c>&lt;Style.Resources&gt;</c>／<c>&lt;ContentPresenter.Resources&gt;</c> 是
    /// **區域資源**：只有「用到這個樣式的地方」看得到，不是主題色票。
    /// ⚠ 不遮的話，只放樣式的檔案會因為裡面一個 brush 就被當成色盤來源 —— 鍵數與檔數虛胖
    ///   （而那正是「挑哪個檔當色盤」的判準），而且那個值讀不懂時偵測描述會印
    ///   「!! 1 key(s) dropped —— 色票讀壞了」，對著一個根本不是色票的東西喊。
    ///   實例（ZeroCel 回報 2）：<c>&lt;Style TargetType="ScrollViewer"&gt;</c> 的 Style.Resources 裡
    ///   一個 <c>{x:Static SystemColors.ControlBrushKey}</c> 的透明 brush，就讓 Styles/Controls.xaml
    ///   從畫面檔變成色盤檔（2 個檔 → 3 個檔 ＋ 一句假警報）。
    ///
    /// ⚠ 不成對的開始標籤（XAML 本身壞了）一律遮到檔尾：寧可少收色票（色盤退化會喊 exit 3），
    ///   不要把區域資源收進全域色盤 —— 那是安靜地用錯值算出一個篤定的比值。
    /// </summary>
    private static string MaskScopedResources(string text)
    {
        var tags = ScopedTag().Matches(text);
        if (tags.Count == 0) return text;
        var sb = new System.Text.StringBuilder(text);
        for (var i = 0; i < tags.Count; i++)
        {
            var open = tags[i];
            if (open.Groups["close"].Length > 0 || open.Groups["tail"].Value.EndsWith('/')) continue;
            var name = open.Groups["name"].Value;
            var end = text.Length;
            for (int j = i + 1, depth = 1; j < tags.Count; j++)
            {
                if (tags[j].Groups["name"].Value != name) continue; // XML 正確巢狀：同名的才配對
                if (tags[j].Groups["close"].Length > 0) { if (--depth == 0) { end = tags[j].Index + tags[j].Length; break; } }
                else if (!tags[j].Groups["tail"].Value.EndsWith('/')) depth++;
            }
            for (var k = open.Index; k < end; k++) if (sb[k] is not ('\n' or '\r')) sb[k] = ' ';
            while (i + 1 < tags.Count && tags[i + 1].Index < end) i++; // 遮掉的範圍裡的標籤不用再看
        }
        return sb.ToString();
    }

    /// <summary>區域資源的外殼標籤：<c>&lt;Style&gt;</c> 與任何 <c>…Template</c>（可帶命名空間前綴）。
    /// ⚠ 名字後面一定要接空白／<c>/</c>／<c>&gt;</c>，否則 <c>&lt;Style.Resources&gt;</c> 自己也會中。</summary>
    [GeneratedRegex("""<(?<close>/?)(?<name>(?:\w+:)?(?:Style|\w*Template))(?=[\s/>])(?<tail>[^<>]*)>""")] // [^<>]：見 ColorElement
    private static partial Regex ScopedTag();

    /// <summary>C# 三元組同一個根因：整行被 // 註解掉的舊列不是色盤。</summary>
    private static bool IsCSharpCommentLine(string line) => line.AsSpan().TrimStart().StartsWith("//");

    private static string? Attr(Regex re, string attrs)
    {
        var m = re.Match(attrs);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>單一檔案裡的 &lt;Color x:Key&gt; 定義（供跨檔解析 brush 引用）。
    /// <paramref name="keepInvalid"/>：讀不懂的值記成 <see cref="InvalidValue"/> 而不是略過（合併式色盤用）。</summary>
    internal static Dictionary<string, string> ParseColorDefs(string file, bool keepInvalid = false, bool maskScoped = true)
    {
        string text;
        try { text = ReadXamlWithoutComments(file, maskScoped); } catch { return new Dictionary<string, string>(); }
        return ParseColorDefsText(text, keepInvalid);
    }

    /// <summary>剔除註解後的檔案內容；讀不到回傳 null（呼叫端照舊走讀檔失敗的路徑）。</summary>
    private static string? ReadTextOrNull(string file, bool maskScoped = true)
    {
        try { return ReadXamlWithoutComments(file, maskScoped); } catch { return null; }
    }

    /// <summary>同上，對一段已讀進來（已剔除註解）的 XAML 文字 —— ThemeDictionaries 的每一個主題字典各解一次。</summary>
    internal static Dictionary<string, string> ParseColorDefsText(string text, bool keepInvalid)
    {
        var colors = new Dictionary<string, string>();
        foreach (Match m in ColorElement().Matches(text))
        {
            var key = Attr(KeyAttr(), m.Groups["attrs"].Value);
            if (key is null) continue;
            if (LiteralColor(m.Groups["v"].Value) is { } hex) colors[key] = hex;
            else if (keepInvalid) colors[key] = InvalidValue;
        }
        return colors;
    }

    /// <summary>
    /// 解析單一 XAML 檔的 brush 定義。
    ///
    /// <paramref name="globalColors"/> 是「全專案的 &lt;Color&gt; 定義」——
    /// ⚠ 舊版只在**同一個檔案內**解析 brush 對 Color 的引用，但把 Color 與 Brush
    /// 分成兩個字典是 WPF 生態的常見組織方式（HandyControl：Theme.xaml 放 Brush、
    /// 引用另一個檔的 Color，結果 8 個色彩定義檔一個都認不出來，色盤偵測完全失敗）。
    /// 同檔優先於全域，模擬 WPF 的資源查找順序。
    /// </summary>
    internal static Dictionary<string, string> ParseXamlPalette(
        string file, IReadOnlyDictionary<string, string>? globalColors = null)
    {
        var colors = ParseColorDefs(file);
        var (lit, refs) = ParseBrushDefs(file); // 讀不懂的值不收：這條路沒有「退回另一側」，鍵缺了就是 UnknownKey
        var brushes = new Dictionary<string, string>(lit);

        // brush 引用 Color 定義 → 解成實際色值。同檔優先，其次全專案。
        foreach (var (k, c) in refs)
        {
            if (ResolveRef(c, key => colors.GetValueOrDefault(key) ?? globalColors?.GetValueOrDefault(key)) is { } v and not InvalidValue)
                brushes[k] = v;
        }
        // 純 <Color> 字典（整份沒有任何 SolidColorBrush）才把 Color 鍵當色票。
        // ⚠ 不能無條件加：Color 鍵通常是 brush 的中介值（BgColor → Bg），
        //   一起灌進色盤會讓鍵數虛胖，還會影響「挑哪個檔當色盤」的判斷。
        if (brushes.Count == 0)
            foreach (var (k, v) in colors) brushes[k] = v;
        return brushes;
    }

    /// <summary>
    /// 測試素材／範例不是專案的色盤。⚠ ILSpy 實證：偵測器挑中的「色盤」是
    /// <c>ILSpy.BamlDecompiler.Tests.Windows\Cases\…</c> —— 一個反編譯測試的假資料檔。
    /// 只影響「能不能當色盤候選」（XAML 與 C# 兩條路都套用），不影響這些檔案本身要不要被稽核。
    ///
    /// ⚠ 判準只看**整段**路徑名（目錄名，以及不含副檔名的檔名）：
    ///   - 整段就是 test(s)／sample(s)／demo(s)／example(s)／spec(s)，可帶數字（Test1、Tests2）；
    ///   - 或切成詞之後**最後一個詞**是 test(s)／spec(s) —— .NET 的測試專案命名：MyApp.Tests、MyApp.Specs、
    ///     UnitTests、MyApp_IntegrationTests、e2e-tests（詞的邊界是 . - _ 空白與大小寫轉換）；
    ///   - 第二層以下另外認 fixture(s)／mock(s)（整段，或最後一個詞：TestFixtures）。
    /// ⚠ 舊判準「路徑段裡有這個詞」太寬：ExampleCorp.Core、LabSampleTracker、TestRunner.UI、DemoScene、SampleRate
    ///   被當成範例路徑，唯一的色盤被排除，整個專案 0 組配對、exit 3（審查 1.0 最終驗證 S4）；更早的「詞以 test 開頭」
    ///   連 Contoso.Demographics、Testimonials.Module 都中。漏判（測試檔被當成色盤）有 --strict-palette 與描述點名兜底，
    ///   誤判（真的色盤被排除）只剩一行描述 —— 所以寧可窄。
    /// 這是稽核語意（1.0 凍結宣告的演進規則 3），不是凍結的語法：判準改進屬 minor。
    /// </summary>
    internal static bool LooksLikeFixture(string rel)
    {
        var segments = rel.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            var seg = i == segments.Length - 1 ? Path.GetFileNameWithoutExtension(segments[i]) : segments[i];
            if (FixtureSegment().IsMatch(seg)) return true;
            var words = WordBoundary().Split(seg).Where(w => w.Length > 0).ToList();
            if (words.Count >= 2 && FixtureSuffixWord().IsMatch(words[^1])) return true;
            if (i > 0 && (FixtureDataSegment().IsMatch(seg) || words.Count >= 2 && FixtureDataSegment().IsMatch(words[^1])))
                return true;
        }
        return false;
    }

    [GeneratedRegex(@"^(tests?|samples?|demos?|examples?|specs?)\d*$", RegexOptions.IgnoreCase)]
    private static partial Regex FixtureSegment();

    [GeneratedRegex(@"^(tests?|specs?)\d*$", RegexOptions.IgnoreCase)]
    private static partial Regex FixtureSuffixWord();

    [GeneratedRegex(@"^(fixtures?|mocks?)\d*$", RegexOptions.IgnoreCase)]
    private static partial Regex FixtureDataSegment();

    /// <summary>因為在測試／範例路徑裡而沒當成色盤候選的檔（定義了具 x:Key 的顏色的 XAML、有 C# 三元組的 .cs），
    /// root 相對、正斜線。找不到色盤時點名它們 —— 不然描述說「no ResourceDictionary color keys」，
    /// 使用者看著自己的 Dark.xaml 不知道為什麼（審查 1.0 最終驗證 S4）。</summary>
    internal static List<string> SkippedFixtureCandidates(string root, DialectScope scope)
    {
        var skipped = new List<string>();
        foreach (var f in EnumerateXaml(root, scope))
        {
            var rel = Path.GetRelativePath(root, f);
            if (!LooksLikeFixture(rel)) continue;
            var (lit, refs) = ParseBrushDefs(f, keepInvalid: true);
            if (ParseColorDefs(f, keepInvalid: true).Count > 0 || lit.Count > 0 || refs.Count > 0) skipped.Add(rel.Replace('\\', '/'));
        }
        foreach (var f in EnumerateFiles(root, "*.cs"))
        {
            var rel = Path.GetRelativePath(root, f);
            if (!LooksLikeFixture(rel)) continue;
            try { if (File.ReadLines(f).Count(l => CsTuple().IsMatch(l)) >= 3) skipped.Add(rel.Replace('\\', '/')); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return skipped;
    }

    [GeneratedRegex(@"[._\-\s]+|(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex WordBoundary();

    /// <summary>全專案的 &lt;Color x:Key&gt; 索引 —— 讓 brush 能引用別的檔案裡的 Color。</summary>
    internal static Dictionary<string, string> GlobalColors(string root, DialectScope scope)
    {
        var all = new Dictionary<string, string>();
        foreach (var f in EnumerateXaml(root, scope))
        {
            if (LooksLikeFixture(Path.GetRelativePath(root, f))) continue;
            foreach (var (k, v) in ParseColorDefs(f)) all.TryAdd(k, v);
        }
        return all;
    }

    internal static List<XamlCandidate> XamlCandidates(string root, DialectScope scope)
    {
        var cands = new List<XamlCandidate>();
        var globalColors = GlobalColors(root, scope);
        foreach (var f in EnumerateXaml(root, scope))
        {
            var relPath = Path.GetRelativePath(root, f);
            if (LooksLikeFixture(relPath)) continue;
            var brushes = ParseXamlPalette(f, globalColors);
            if (brushes.Count < 3) continue;

            // ⚠ 提示只看「專案內的相對路徑」。看完整路徑的話，專案放在
            //   D:\dark-projects\ 底下會讓所有候選都染上 dark 提示、配對整個失效。
            var rel = Path.GetRelativePath(root, f);
            var hint = GroupHint(rel);
            cands.Add(new XamlCandidate(f, rel, brushes, hint == ThemeSide.Dark, hint == ThemeSide.Light));
        }
        return cands;
    }

    /// <summary>
    /// 合併式色盤：把整個專案的色彩字典當成一份色盤，而不是挑其中一個檔。
    ///
    /// ⚠ 「挑一個檔」是四個受測專案養出來的啟發法（它們的色票剛好集中在單一檔案），
    /// 在外部專案上普遍失效 —— 八個公開專案實測：
    ///   HandyControl  色彩定義分散在 8 個檔，brush 名稱與主題無關、顏色值分主題，
    ///                 兩者還在不同檔案（Themes/Theme.xaml 的 brush 引用
    ///                 Colors/ColorsDark.xaml 的 Color）→ 舊版完全找不到色盤
    ///   MaterialDesign 154 個檔含色彩定義，舊版只抓到 1 個（34 鍵）
    ///   MahApps       挑中建置期樣板檔 Theme.Template.xaml（值是 {{佔位符}}）
    ///
    /// 模型（貼近 WPF 的合併字典語意）：
    ///   1. 色彩字典依檔名提示分成 dark／light／中性三組
    ///   2. darkColors = 中性 ∪ dark（dark 覆蓋）；lightColors = 中性 ∪ light
    ///      只有 dark 提示而無 light 時，中性即淺色 —— HandyControl 的形狀
    ///      （預設檔 Colors.xaml 不帶 light 字樣，只有深色變體被標記）
    ///   3. brush 字典**同樣分三組**：字面值 brush 住在 dark 檔就只提供深色值、
    ///      住在 light 檔就只提供淺色值、中性檔兩邊都給；引用型 brush 對兩張
    ///      Color 表各解一次。最後同鍵跨組合併、缺的一側退回另一側。
    ///      ⚠ 第 3 點是修過的：第一版把字面值 brush 一律當「深淺同值」收，
    ///      Dark.xaml 字典序排在 Light.xaml 前 → 深色值佔據兩欄、淺色檔整份被忽略。
    ///      ScreenToGif 實測 456 筆 findings 全部 dark==light —— 淺色欄整欄是編造的。
    ///      QuillNest 抓不到這個回歸：它的配對走 Color 引用（第 2 點的路），
    ///      字面值配對（ScreenToGif 的形狀）在四個受測專案裡一個都沒有。
    /// 鍵衝突一律「先出現的贏」，檔案順序固定（字典序），結果可重現。
    /// </summary>
    /// <summary>找出所有 &lt;Application&gt; 根元素的檔案所在目錄（App.xaml = 作用域邊界）。</summary>
    internal static List<string> ApplicationScopeRoots(string root, DialectScope scope)
    {
        var dirs = new List<string>();
        foreach (var f in EnumerateXaml(root, scope))
        {
            if (LooksLikeFixture(Path.GetRelativePath(root, f))) continue;
            // ⚠ 一律 GetFullPath 正規化:GetDirectoryName 會把分隔線轉成反斜線,
            //   但 EnumerateFiles 的結果沿用呼叫端傳入的 root 寫法(可能是正斜線)。
            //   混用的話 StartsWith 永遠不成立 → 每個檔都被當共用區 → 作用域
            //   **靜默**退化成全域色盤 —— 探針實測抓到的,正是本專案最忌諱的形狀。
            // Application 含子類別（PrismApplication 之類），見 RootKindOf；解析失敗的檔案由稽核端負責喊,這裡跳過
            if (RootKindOf(f) == RootKind.Application) dirs.Add(Path.GetDirectoryName(Path.GetFullPath(f))!);
        }
        return dirs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static (Palette Pal, bool IsPair, HashSet<string> Files, SortedSet<string> Conflicts, SortedSet<string> Invalid)? MergedXamlPalette(
        string root, DialectScope scope, Func<string, bool>? include = null, int minKeys = 3)
    {
        // ⚠「缺的一側退回另一側」只適用於**沒有定義**的那一側。有定義、但值讀不懂（七位數打字錯誤、
        //   Color="{Binding …}"、#GGGGGG）的一側舊版也一樣被丟掉，看起來像「沒定義」，於是拿另一個主題的值
        //   補上 —— 比值是編出來的（demo 的 Fg 深色值打成 #EEEEEEE：深色欄拿到淺色的 #1B1B1B、報 1.09:1；
        //   unresolved 0，跟文件承諾的「長度不對就走 UnknownKey 喊出來」相反）。
        //   現在讀不懂的值以 InvalidValue 佔住那一側，整個鍵剔除並在偵測描述點名，使用處走 unknown-palette-key。
        var invalid = new SortedSet<string>(StringComparer.Ordinal);
        var colorFiles = new List<(string File, Dictionary<string, string> Colors, bool D, bool L)>();
        var brushFiles = new List<(string File, Dictionary<string, string> Lit, Dictionary<string, string> Ref, bool D, bool L)>();
        // 畫面檔（Window／UserControl…）的區域定義另成最低一層，見下面「區域層」
        var localColorFiles = new List<(string File, Dictionary<string, string> Colors)>();
        var localBrushFiles = new List<(string File, Dictionary<string, string> Lit, Dictionary<string, string> Ref)>();
        // 別名（1.4）：<StaticResource x:Key="A" ResourceKey="B"/>。跟 brush 一樣依主題分側；偵測最後才解（ResolveAliases）
        var aliasFiles = new List<(Dictionary<string, string> Aliases, bool D, bool L)>();

        foreach (var f in EnumerateXaml(root, scope))
        {
            var rel = Path.GetRelativePath(root, f);
            if (LooksLikeFixture(rel)) continue;
            if (include is not null && !include(f)) continue;
            var hint = GroupHint(rel); // 寬鬆的分組提示，見 GroupHint
            var isDark = hint == ThemeSide.Dark;
            var isLight = hint == ThemeSide.Light;
            var screen = IsScreenFile(f);
            var fileText = ReadTextOrNull(f);

            // WinUI／UWP 的 ThemeDictionaries（1.4）：一個檔裡分好的深淺兩份字典，各佔自己那側；其他部分照舊依檔名分組。
            // 只在字典檔與 App.xaml 讀（畫面檔的區域定義另成一層，在 LocalOverrides 拆）
            if (!screen && fileText is { } text && ThemeDictionarySections(text) is { } td)
            {
                AddSection(td.Neutral, isDark, isLight);
                if (td.Dark is not null) AddSection(td.Dark, true, false);
                if (td.Light is not null) AddSection(td.Light, false, true);
                continue;

                void AddSection(string section, bool d, bool l)
                {
                    var sectionColors = ParseColorDefsText(section, keepInvalid: true);
                    var (sectionLit, sectionRefs) = ParseBrushDefsText(section, keepInvalid: true);
                    if (sectionColors.Count > 0) colorFiles.Add((f, sectionColors, d, l));
                    if (sectionLit.Count + sectionRefs.Count > 0) brushFiles.Add((f, sectionLit, sectionRefs, d, l));
                    if (ParseAliasDefsText(section) is { Count: > 0 } sectionAliases) aliasFiles.Add((sectionAliases, d, l));
                }
            }

            // 畫面檔的區域層不遮（同 LocalOverrides 的理由）；字典檔與 App.xaml 遮
            var colors = ParseColorDefs(f, keepInvalid: true, maskScoped: !screen);
            var (lit, refs) = ParseBrushDefs(f, keepInvalid: true, maskScoped: !screen);
            if (screen)
            {
                if (colors.Count > 0) localColorFiles.Add((f, colors));
                if (lit.Count + refs.Count > 0) localBrushFiles.Add((f, lit, refs));
                continue; // 畫面的區域別名在 LocalOverrides 解
            }
            if (colors.Count > 0) colorFiles.Add((f, colors, isDark, isLight));
            if (lit.Count + refs.Count > 0) brushFiles.Add((f, lit, refs, isDark, isLight));
            if (fileText is not null && ParseAliasDefsText(fileText) is { Count: > 0 } aliases) aliasFiles.Add((aliases, isDark, isLight));
        }
        if (colorFiles.Count + brushFiles.Count + localColorFiles.Count + localBrushFiles.Count == 0) return null;
        IEnumerable<string> SourceFiles() => colorFiles.Select(c => c.File).Concat(brushFiles.Select(b => b.File))
            .Concat(localColorFiles.Select(c => c.File)).Concat(localBrushFiles.Select(b => b.File));

        // ── Color 表：主題檔先進（各佔自己那側），中性檔補洞、兩側都給 ──
        var darkColors = new Dictionary<string, string>();
        var lightColors = new Dictionary<string, string>();
        var colorConflicts = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var c in colorFiles.Where(c => c.D && !c.L))
            foreach (var (k, v) in c.Colors) Put(darkColors, k, v, colorConflicts);
        foreach (var c in colorFiles.Where(c => c.L && !c.D))
            foreach (var (k, v) in c.Colors) Put(lightColors, k, v, colorConflicts);
        foreach (var c in colorFiles.Where(c => !(c.D ^ c.L)))
            foreach (var (k, v) in c.Colors) { Put(darkColors, k, v, colorConflicts); Put(lightColors, k, v, colorConflicts); }

        // ── Brush 表：同樣依主題分側，且**主題檔先進、中性檔只補洞** ──
        // ⚠ 第一版照檔案順序 TryAdd（Color 表是三段式、brush 表卻忘了）。
        //   ScreenToGif 實證：repo 裡有第二個 App（Other/Translator，自帶淺色的
        //   Panel.Background、檔名中性），Other/ 字典序排在 ScreenToGif/ 前 →
        //   中性檔搶走主題檔的值，深色欄拿到白底，報出 1.23:1 的假 fail
        //   （實際 ~13:1 合格）。這同時是規劃書 4.2「資源作用域」簡化的實例 ——
        //   同鍵衝突要明講，見下面的 conflicts。
        var darkB = new Dictionary<string, string>();
        var lightB = new Dictionary<string, string>();
        var darkR = new Dictionary<string, string>();
        var lightR = new Dictionary<string, string>();
        var conflicts = new SortedSet<string>(StringComparer.Ordinal);

        static void Put(Dictionary<string, string> map, string k, string v, SortedSet<string> conflicts)
        {
            if (map.TryGetValue(k, out var existing)) { if (existing != v) conflicts.Add(k); }
            else map[k] = v;
        }
        foreach (var b in brushFiles.Where(b => b.D && !b.L))
        {
            foreach (var (k, v) in b.Lit) Put(darkB, k, v, conflicts);
            foreach (var (k, c) in b.Ref) Put(darkR, k, c, conflicts);
        }
        foreach (var b in brushFiles.Where(b => b.L && !b.D))
        {
            foreach (var (k, v) in b.Lit) Put(lightB, k, v, conflicts);
            foreach (var (k, c) in b.Ref) Put(lightR, k, c, conflicts);
        }
        foreach (var b in brushFiles.Where(b => !(b.D ^ b.L)))
        {
            foreach (var (k, v) in b.Lit) { Put(darkB, k, v, conflicts); Put(lightB, k, v, conflicts); }
            foreach (var (k, c) in b.Ref) { Put(darkR, k, c, conflicts); Put(lightR, k, c, conflicts); }
        }

        // ── 區域層：畫面檔的 Window.Resources／UserControl.Resources 只在那個畫面裡生效 ──
        // ⚠ 第一版把它當成中性檔灌進全域：區域的字面值蓋掉主題用 Color 引用定義的同名鍵（字面值優先），讀不懂的
        //   區域值（Color="{Binding …}"）更把整個專案的同名鍵剔除 —— 一個畫面的區域 brush 污染了全部畫面。
        // ⚠ 第二版改成「只補字典沒定義的鍵」，仍是全域可見：B.xaml 自己的區域 Badge 拿到的是 A 畫面的 Badge，
        //   只有 Badge.xaml 定義的鍵在 Main.xaml 也評得出比值（執行期 Main 查不到它）；區域 brush 引用外部函式庫的
        //   Color 時更被描述成「主題定義了讀不懂的值」（審查素材 m3、m3lib）。
        // 現在：區域定義一律不進全域的 Color／brush 表。字典沒定義、只有畫面定義的鍵記下「誰定義了它」（LocalOnly）：
        //   照樣算進偵測（只在畫面裡放色票的專案照樣偵測得到色盤），稽核端只讓定義它的畫面看得到；
        //   畫面自己的值（字面值與 Color 引用）由 LocalOverrides 對「這個畫面的 Color ∪ 全域 Color 表」逐側解析
        bool DefinedGlobally(string k) => darkB.ContainsKey(k) || lightB.ContainsKey(k) || darkR.ContainsKey(k) || lightR.ContainsKey(k);
        var localOnly = new Dictionary<string, HashSet<string>>();
        var localEntries = new Dictionary<string, (string Dark, string Light)>();
        foreach (var b in localBrushFiles)
        {
            var own = localColorFiles.Where(c => c.File == b.File).Select(c => c.Colors).FirstOrDefault();
            foreach (var k in b.Lit.Keys.Concat(b.Ref.Keys).Where(k => !DefinedGlobally(k)))
            {
                if (!localOnly.TryGetValue(k, out var defs)) localOnly[k] = defs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                defs.Add(Path.GetFullPath(b.File));
                // 偵測用的代表值：第一個定義它的畫面（稽核時每個畫面用自己的，見 LocalOverrides）
                if (localEntries.ContainsKey(k)) continue;
                if (b.Lit.TryGetValue(k, out var lv)) { if (lv is not InvalidValue) localEntries[k] = (lv, lv); continue; }
                var d = ResolveRef(b.Ref[k], c => own?.GetValueOrDefault(c) ?? darkColors.GetValueOrDefault(c));
                var l = ResolveRef(b.Ref[k], c => own?.GetValueOrDefault(c) ?? lightColors.GetValueOrDefault(c));
                if (d is not (null or InvalidValue) && l is not (null or InvalidValue)) localEntries[k] = (d, l);
            }
        }

        var pal = new Palette();
        foreach (var k in darkB.Keys.Concat(lightB.Keys).Concat(darkR.Keys).Concat(lightR.Keys).Distinct())
        {
            // 每側：字面值優先，其次引用解析（引用對自己那側的 Color 表解；那一側找不到引用的 Color = 解不出顏色，
            // 跟讀不懂同一個處理 —— 不能拿另一個主題的值補）
            var d = darkB.GetValueOrDefault(k)
                    ?? (darkR.TryGetValue(k, out var dc) ? (ResolveRef(dc, darkColors.GetValueOrDefault) ?? InvalidValue) : null);
            var l = lightB.GetValueOrDefault(k)
                    ?? (lightR.TryGetValue(k, out var lc) ? (ResolveRef(lc, lightColors.GetValueOrDefault) ?? InvalidValue) : null);
            if (d is InvalidValue || l is InvalidValue) { invalid.Add(k); continue; } // 讀不懂 ≠ 沒定義：不補
            if (d is null && l is null) continue;
            pal.Entries.TryAdd(k, (d ?? l!, l ?? d!)); // 缺的一側（沒有定義）退回另一側
        }
        foreach (var (k, v) in localEntries) pal.Entries.TryAdd(k, v);
        // 別名：主題檔先進（各佔自己那側）、中性檔補洞兩側都給 —— 跟 brush 表同一個先後。值留到偵測最後才解（ResolveAliases）
        var aliasDark = new Dictionary<string, string>();
        var aliasLight = new Dictionary<string, string>();
        foreach (var a in aliasFiles.Where(a => a.D && !a.L)) foreach (var (k, t) in a.Aliases) aliasDark.TryAdd(k, t);
        foreach (var a in aliasFiles.Where(a => a.L && !a.D)) foreach (var (k, t) in a.Aliases) aliasLight.TryAdd(k, t);
        foreach (var a in aliasFiles.Where(a => !(a.D ^ a.L))) foreach (var (k, t) in a.Aliases) { aliasDark.TryAdd(k, t); aliasLight.TryAdd(k, t); }
        foreach (var k in aliasDark.Keys.Concat(aliasLight.Keys).Distinct())
            if (!pal.Entries.ContainsKey(k) && !invalid.Contains(k)) pal.Aliases[k] = (aliasDark.GetValueOrDefault(k), aliasLight.GetValueOrDefault(k));
        foreach (var (k, v) in localOnly) pal.LocalOnly[k] = v;
        foreach (var (k, v) in darkColors) pal.DarkColors[k] = v;
        foreach (var (k, v) in lightColors) pal.LightColors[k] = v;
        // 沒有任何 brush 字典 → 直接把 Color 鍵當色票（有些專案就這樣用）
        // （brush 有定義、只是全部讀不懂時不退回 Color 表：那些 brush 才是色盤，讀不懂要照實喊出來）
        if (pal.Count == 0 && invalid.Count == 0)
        {
            foreach (var (k, v) in darkColors)
            {
                var lv = lightColors.GetValueOrDefault(k, v);
                if (v is InvalidValue || lv is InvalidValue) { invalid.Add(k); continue; }
                pal.Entries.TryAdd(k, (v, lv));
            }
        }

        // ≥ 3 是「偵測到色盤」的門檻；作用域用 1（小字典也是它自己的）。
        // ⚠ 門檻算「定義了的鍵」：讀不懂而剔除的鍵也算一個。只算剩下的鍵的話，剔除一個就可能掉到門檻以下、
        //   放棄合併式色盤，落到「單一主題檔」那條路 —— 整欄深色值改用淺色檔的值，比原本的編造更大，而且不算退化。
        //   一個鍵都沒剩（全部讀不懂）才放棄：剩下的路只會喊「找不到色盤」，不會編
        if (pal.Count == 0 && invalid.Count >= minKeys)
            // 定義了夠多的鍵、卻一個都讀不懂：回傳空色盤＋點名，讓 Detect 判成退化，而不是交給「挑一個檔」去編
            return (pal, false, new HashSet<string>(SourceFiles(), StringComparer.OrdinalIgnoreCase),
                    new SortedSet<string>(StringComparer.Ordinal), invalid);
        if (pal.Count == 0 || pal.Count + invalid.Count < minKeys) return null;
        var anyDark = colorFiles.Any(c => c.D && !c.L) || brushFiles.Any(b => b.D && !b.L);
        var anyLight = colorFiles.Any(c => c.L && !c.D) || brushFiles.Any(b => b.L && !b.D);
        var files = new HashSet<string>(
            SourceFiles(),
            StringComparer.OrdinalIgnoreCase);
        conflicts.UnionWith(colorConflicts);
        return (pal, anyDark && anyLight || !pal.IsSingleTheme, files, conflicts, invalid);
    }

    /// <summary>同鍵不同值的衝突要明講（規劃書 4.2：「不可默默取其一」）——
    /// 這通常代表 repo 裡有多個 App／子專案各自的色盤（ScreenToGif 的 Translator 形狀），
    /// 共用鍵名的配對可能配到錯的那套值。</summary>
    private static string ConflictNote(SortedSet<string> conflicts)
        => conflicts.Count == 0 ? "" :
           $"; !! {conflicts.Count} key(s) defined with conflicting values (resource scoping not modelled" +
           $" — first themed definition wins): {string.Join(", ", conflicts.Take(5))}{(conflicts.Count > 5 ? ", …" : "")}";

    /// <summary>單一檔案的 brush 定義，分成「字面色值」與「引用其他 Color 鍵」兩類。
    /// <paramref name="keepInvalid"/>：有 x:Key 但色值讀不懂（七位數、Binding、Color 寫成屬性元素…）
    /// 的 brush 記成 <see cref="InvalidValue"/> 而不是略過（合併式色盤用）。</summary>
    internal static (Dictionary<string, string> Literal, Dictionary<string, string> Ref) ParseBrushDefs(
        string file, bool keepInvalid = false, bool maskScoped = true)
    {
        string text;
        try { text = ReadXamlWithoutComments(file, maskScoped); } catch { return (new Dictionary<string, string>(), new Dictionary<string, string>()); }
        return ParseBrushDefsText(text, keepInvalid);
    }

    /// <summary>同上，對一段已讀進來（已剔除註解）的 XAML 文字。</summary>
    internal static (Dictionary<string, string> Literal, Dictionary<string, string> Ref) ParseBrushDefsText(string text, bool keepInvalid)
    {
        var lit = new Dictionary<string, string>();
        var refs = new Dictionary<string, string>();
        foreach (Match m in BrushElement().Matches(text))
        {
            var attrs = m.Groups["attrs"].Value;
            var key = Attr(KeyAttr(), attrs);
            if (key is null) continue;
            var val = Attr(ColorAttr(), attrs);
            // Opacity：整個 brush 變半透明。舊版只取 x:Key 與 Color —— Opacity="0.2" 的白字 brush
            // 被當成不透明白色評分（疊黑底實際約 1.66:1，報 21:1 ok）。讀不懂的 Opacity 等同讀不懂的色值
            var opRaw = Attr(OpacityAttr(), attrs);
            double op = 1;
            var opOk = opRaw is null ||
                       double.TryParse(opRaw, System.Globalization.NumberStyles.Float,
                                       System.Globalization.CultureInfo.InvariantCulture, out op) && double.IsFinite(op);
            if (!opOk) { if (keepInvalid) lit[key] = InvalidValue; continue; }
            if (val is not null && LiteralColor(val) is { } hex) lit[key] = WithOpacity(hex, op); // Color="White" 也是合法寫法
            else if (val is not null && ResourceRefValue().Match(val) is { Success: true } rm)
                refs[key] = rm.Groups["c"].Value + (op < 0.999 ? "@" + op.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "");
            else if (keepInvalid) lit[key] = InvalidValue;
        }
        return (lit, refs);
    }

    [GeneratedRegex("""\bOpacity\s*=\s*"(?<v>[^"]+)"\s*""")]
    private static partial Regex OpacityAttr();

    /// <summary>
    /// WinUI／UWP 的 <c>&lt;ResourceDictionary.ThemeDictionaries&gt;</c>（1.4）：同一個檔裡依 x:Key 分主題的字典 ——
    /// <c>Dark</c>、<c>Light</c>、<c>Default</c>（缺 Dark 或 Light 時那個主題用它）、<c>HighContrast…</c>（不評）。
    /// 檔名看不出主題，舊版把兩個主題的同名鍵當成同一個字典裡的衝突（先出現的贏）：只評到其中一個主題，另一個主題整欄是編的。
    /// GitHub 上約 13,000 個 XAML 檔有 ThemeDictionaries（2026-11-10 程式碼搜尋）。
    /// 回傳 null = 這段文字沒有 ThemeDictionaries；有的話，Dark／Light 是那個主題看得到的定義（沒有就是 null），
    /// Neutral 是 ThemeDictionaries 以外的部分（兩個主題共用，照舊）。
    /// </summary>
    internal static (string? Dark, string? Light, string Neutral)? ThemeDictionarySections(string text)
    {
        var blocks = Blocks(text, 0, text.Length, ThemeDictionariesOpen(), ThemeDictionariesClose());
        if (blocks.Count == 0) return null;
        System.Text.StringBuilder? dark = null, light = null, fallback = null;
        foreach (var block in blocks)
            foreach (var d in Blocks(text, block.BodyStart, block.BodyEnd, KeyedDictionaryOpen(), KeyedDictionaryClose()))
            {
                var key = ThemeKey(Attr(KeyAttr(), d.Open.Groups["attrs"].Value));
                if (string.Equals(key, "Dark", StringComparison.OrdinalIgnoreCase)) (dark ??= new()).Append(text, d.BodyStart, d.BodyEnd - d.BodyStart);
                else if (string.Equals(key, "Light", StringComparison.OrdinalIgnoreCase)) (light ??= new()).Append(text, d.BodyStart, d.BodyEnd - d.BodyStart);
                else if (string.Equals(key, "Default", StringComparison.OrdinalIgnoreCase)) (fallback ??= new()).Append(text, d.BodyStart, d.BodyEnd - d.BodyStart);
                // HighContrast、HighContrastBlack、HighContrastWhite：高對比主題是使用者的系統色，不評
            }
        var neutral = new System.Text.StringBuilder(text.Length);
        var from = 0;
        foreach (var b in blocks)
        {
            neutral.Append(text, from, b.Open.Index - from);
            from = b.End;
        }
        neutral.Append(text, from, text.Length - from);
        return ((dark ?? fallback)?.ToString(), (light ?? fallback)?.ToString(), neutral.ToString());
    }

    /// <summary>一段「開頭標籤 … 收尾標籤」：開頭那個 match、內容的範圍、收尾標籤之後的位置。</summary>
    private readonly record struct Block(Match Open, int BodyStart, int BodyEnd, int End);

    /// <summary>
    /// <c>開頭(?&lt;body&gt;.*?)收尾</c>（Singleline）的線性版：在 <c>[from, to)</c> 裡找開頭，內容到它之後的**第一個**收尾為止，
    /// 從收尾後面接著找下一個 —— 跟惰性正則的結果一樣。
    /// ⚠ 為什麼不用那條正則（2026-12-25 資安掃描）：沒有收尾的時候，惰性的 <c>.*?</c> 讓每一個開頭都掃到檔尾，
    ///   一份重複開頭標籤的壞檔是二次方。這裡一找不到收尾就停：後面的開頭只會更晚，也不會有收尾。
    /// ⚠ 開頭標籤的 match 一定要是唯一的（屬性段是 <c>[^&lt;&gt;]</c>，停在第一個 <c>&gt;</c>），等價才成立。
    /// </summary>
    private static List<Block> Blocks(string text, int from, int to, Regex open, Regex close)
    {
        var found = new List<Block>();
        var pos = from;
        while (pos < to)
        {
            var o = open.Match(text, pos, to - pos);
            if (!o.Success) break;
            var c = close.Match(text, o.Index + o.Length, to - (o.Index + o.Length));
            if (!c.Success) break;
            found.Add(new Block(o, o.Index + o.Length, c.Index, c.Index + c.Length));
            pos = c.Index + c.Length;
        }
        return found;
    }

    /// <summary>
    /// 主題字典的鍵 → <c>Dark</c>／<c>Light</c>／<c>Default</c>（2.2）。WinUI 只有字串寫法；Avalonia 另外有
    /// <c>x:Key="{x:Static ThemeVariant.Dark}"</c>（它的文件兩種都用，可以帶命名空間前綴）。
    /// ⚠ 2.1 只認字串：那種寫法的深淺兩份都對不上，整段 ThemeDictionaries 被剔除、兩個主題的色票一起消失 ——
    /// 實跑（2026-12-23）一份最小重現對深色 1.23:1 的真 fail 報 ok、exit 0（假綠燈），
    /// LittleBigMouse 的 App.axaml 兩個主題各 10 多個鍵只讀到 1 個。
    /// 自訂主題（<c>{x:Static pages:ThemePage.Pink}</c>）與高對比照舊不評：認不得的鍵原樣回傳，落到不比對的那一格。
    /// </summary>
    internal static string? ThemeKey(string? key) =>
        key is not null && ThemeVariantKey().Match(key) is { Success: true } m ? m.Groups["v"].Value : key;

    [GeneratedRegex(@"^\{\s*x:Static\s+(?:\w+:)?ThemeVariant\.(?<v>Dark|Light|Default)\s*\}$")]
    private static partial Regex ThemeVariantKey();

    // 舊版是一條 開頭(?<body>.*?)收尾 的正則，拆成兩半交給 Blocks（見那裡）
    [GeneratedRegex(@"<(?:\w+:)?ResourceDictionary\.ThemeDictionaries\b[^<>]*>")]
    private static partial Regex ThemeDictionariesOpen();

    [GeneratedRegex(@"</(?:\w+:)?ResourceDictionary\.ThemeDictionaries\s*>")]
    private static partial Regex ThemeDictionariesClose();

    // 主題字典本身：帶 x:Key、不是自我結束（<ResourceDictionary Source="…"/> 是合併進來的檔，不是主題字典）
    [GeneratedRegex(@"<(?:\w+:)?ResourceDictionary\b(?<attrs>[^<>]*?)(?<!/)>")]
    private static partial Regex KeyedDictionaryOpen();

    [GeneratedRegex(@"</(?:\w+:)?ResourceDictionary\s*>")]
    private static partial Regex KeyedDictionaryClose();

    private static string WithOpacity(string hex, double op)
        => op >= 0.999 ? hex : ColorResolver.ApplyOpacity(hex, op) ?? InvalidValue;

    /// <summary>brush 對 Color 鍵的引用（"Key" 或帶 brush Opacity 的 "Key@0.5"）→ 實際色值。
    /// 找不到回傳 null（那一側沒有定義）；讀不懂回傳 <see cref="InvalidValue"/>。</summary>
    private static string? ResolveRef(string refVal, Func<string, string?> lookup)
    {
        var at = refVal.IndexOf('@');
        var v = lookup(at < 0 ? refVal : refVal[..at]);
        if (v is null or InvalidValue || at < 0) return v;
        return WithOpacity(v, double.Parse(refVal[(at + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>值讀不懂而剔除的鍵要明講 —— 它們在使用處會變成 unknown-palette-key。</summary>
    private static string InvalidNote(SortedSet<string> invalid)
        => invalid.Count == 0 ? "" :
           $"; !! {invalid.Count} key(s) dropped — a theme defines them with a colour value the tool cannot read" +
           " or a Color reference it cannot find for that theme" +
           $" (uses are counted as unknown-palette-key): {string.Join(", ", invalid.Take(5))}{(invalid.Count > 5 ? ", …" : "")}";

    internal static List<CsCandidate> CsCandidates(string root, List<string>? readErrors = null)
    {
        var cands = new List<CsCandidate>();
        foreach (var f in EnumerateFiles(root, "*.cs"))
        {
            // 測試檔的 [InlineData("Bg", "#..", "#..")] 正好符合三元組格式 —— 會搶走色盤、報出 1:1 的假 fail，
            // 還讓偵測看起來沒有退化（--strict-palette 不會觸發）。與 XAML 端同一個判準
            if (LooksLikeFixture(Path.GetRelativePath(root, f))) continue;
            var map = new Dictionary<string, (string, string)>();
            try
            {
                foreach (var line in File.ReadLines(f))
                {
                    if (IsCSharpCommentLine(line)) continue;
                    var m = CsTuple().Match(line);
                    if (m.Success && IsValidHex(m.Groups["d"].Value) && IsValidHex(m.Groups["l"].Value))
                        map[m.Groups["k"].Value] =
                            (m.Groups["d"].Value.ToUpperInvariant(), m.Groups["l"].Value.ToUpperInvariant());
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 讀不到（被 IDE／建置鎖住）：跳過，但要喊 —— 稽核端併進 parse errors
                readErrors?.Add($"{Path.GetRelativePath(root, f).Replace(Path.DirectorySeparatorChar, '/')}: {ex.Message}");
                continue;
            }
            if (map.Count >= 3)
                cands.Add(new CsCandidate(f, Path.GetRelativePath(root, f), map));
        }
        return cands;
    }

    /// <summary>config 強制模式共用：解析 C# 檔的 (key, dark, light) 三元組。</summary>
    internal static Palette ParseCsPalette(string file, Regex pattern, TimeSpan? budget = null)
    {
        var pal = new Palette();
        // 最多讀檔案系統回報的長度（見 ReadAllTextBounded：設定檔指名 /dev/urandom 的話 File.ReadLines 永遠讀不完）
        using var lines = new StringReader(ReadAllTextBounded(file));
        // 單行的時限擋不住「每一行都跑 0.9 秒」：整個檔另外有一個總時限（2026-12-25 提交後的資安審查）
        var spent = System.Diagnostics.Stopwatch.StartNew();
        for (var line = lines.ReadLine(); line is not null; line = lines.ReadLine())
        {
            if (IsCSharpCommentLine(line)) continue;
            if (spent.Elapsed > (budget ?? CsharpPatternFileBudget))
                throw new ConfigException($"palette.csharpPattern took too long over {Path.GetFileName(file)} as a whole — simplify the pattern (nested repetition such as (\\w+\\s?)* backtracks without end)");
            Match m;
            // 使用者給的 csharpPattern 有比對時限（見 DetectCore）。超時 = 這條樣式沒辦法拿來用，是設定錯誤
            try { m = pattern.Match(line); }
            catch (RegexMatchTimeoutException)
            { throw new ConfigException($"palette.csharpPattern took too long to match a line of {Path.GetFileName(file)} — simplify the pattern (nested repetition such as (\\w+\\s?)* backtracks without end)"); }
            if (!m.Success) continue;
            var dark = (m.Groups["dark"].Success ? m.Groups["dark"] : m.Groups["d"]).Value;
            var light = (m.Groups["light"].Success ? m.Groups["light"] : m.Groups["l"]).Value;
            // 使用者自訂的 csharpPattern 也走同一道長度驗證 —— 畸形值一律不收
            if (!IsValidHex(dark) || !IsValidHex(light)) continue;
            pal.Entries[m.Groups["key"].Success ? m.Groups["key"].Value : m.Groups["k"].Value] =
                (dark.ToUpperInvariant(), light.ToUpperInvariant());
        }
        return pal;
    }

    /// <summary>config 的 <c>palette.csharpPattern</c> 每一次比對的時限（見 DetectCore 的 csharp 模式）。internal：測試要量它。</summary>
    internal static readonly TimeSpan CsharpPatternTimeout = TimeSpan.FromSeconds(1);

    /// <summary><c>palette.csharpPattern</c> 掃一整個檔的總時限：單行時限的 10 倍，正常的樣式掃一個檔是毫秒級。</summary>
    internal static readonly TimeSpan CsharpPatternFileBudget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 設定檔指名的色盤檔要是它該是的那一種檔：<c>csharpFile</c> 是 <c>.cs</c>，<c>darkFile</c>／<c>lightFile</c> 是
    /// <c>.xaml</c> 或 <c>.axaml</c>（不分大小寫）。其他副檔名是設定錯誤（exit 2）。
    ///
    /// ⚠ 為什麼（2026-12-26 攻擊面分析 F103、F104）：設定檔跟著被掃的分支走，而它**刻意**可以指到根目錄外面
    ///   （monorepo 的共用色盤，維護者 2026-12-26 決定保留）。不限副檔名的話，PR 可以叫 CI 去讀機器上任何一個檔
    ///   （<c>.git/config</c>、SSH 金鑰、<c>.env</c>）：從退出碼與訊息知道它在不在，配上自訂的 <c>csharpPattern</c>
    ///   還能每跑一次漏出它內容的幾個位元。限副檔名之後，那些檔一個都指不到，monorepo 的寫法照舊能用。
    /// ⚠ 看的是組好的完整路徑（<see cref="Path.GetExtension(string)"/>），不是使用者寫的字串，而且一律在碰檔案系統之前。
    /// ⚠ 這是收緊驗證（凍結規則寫的是 2.0），維護者同意當成安全修正在 2.x 先上 —— CHANGELOG 的 Upgrading 有寫。
    /// </summary>
    internal static void RequirePaletteExtension(string full, string field)
    {
        var ext = Path.GetExtension(full);
        var allowed = field == "csharpFile" ? CsharpPaletteExtensions : XamlPaletteExtensions;
        if (!allowed.Contains(ext, StringComparer.OrdinalIgnoreCase))
            throw new ConfigException($"palette.{field} must name a {string.Join(" or ", allowed)} file" +
                                      (ext.Length == 0 ? "" : $", not {ext}") +
                                      " — the config file travels with the scanned branch, so it may only point at palette sources");
    }

    private static readonly string[] CsharpPaletteExtensions = [".cs"];
    private static readonly string[] XamlPaletteExtensions = [".xaml", ".axaml"];

    private static string RequireFile(string root, string rel, string field)
    {
        string full;
        // 網路路徑在碰檔案系統之前擋（File.Exists 本身就會連線）。Config.Load 已經擋過一次，這裡擋的是
        // 沒走 Load 建出來的設定（程式庫的呼叫端自己 new 一個 ToolConfig）
        ToolConfig.RequireLocalPath(rel, field);
        // 路徑含 NUL 之類的字元：GetFullPath 丟 ArgumentException —— 設定錯誤，不是 .NET 堆疊
        try { full = Path.GetFullPath(Path.Combine(root, rel)); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        { throw new ConfigException($"palette.{field} is not a valid path: {ex.Message}"); }
        ToolConfig.RequireLocalResolved(root, full, field);   // 同樣在 File.Exists 之前
        RequirePaletteExtension(full, field);                  // 也在碰檔案系統之前（只看字串）
        // 不穿過連結讀（2026-12-25 資安掃描）：上面兩道只看路徑字串。repo 裡一個指到 \\host\share\x 的符號連結
        // 兩道都過得去，File.Exists 一碰就連到那台主機（Windows 上還會遞出認證）。檔案本身、以及它在專案根目錄底下
        // 經過的每一層資料夾，是連結就是設定錯誤 —— 跟走樹不進連結同一條規矩
        if (LinkOnTheWayToFile(root, full) is { } link)
            throw new ConfigException($"palette.{field} goes through a symbolic link or junction ({link}) — name the real file");
        if (!File.Exists(full))
            throw new ConfigException($"palette.{field} not found: {rel}");
        return full;
    }

    public static PaletteDetection Detect(string root, DialectScope scope, ToolConfig? config = null)
    {
        var readErrors = new List<string>();
        var d = DetectCore(root, scope, config, readErrors);
        d.ReadErrors.AddRange(readErrors);
        FillColorTables(root, scope, d);
        // 別名也收沒有走合併式色盤的模式（只放別名、沒有 brush 的字典 —— WinUI 很常見 —— 合併式色盤會放棄）。
        // 要在框架預設色之前收：專案用別名定義的鍵優先於框架的同名鍵
        foreach (var (k, v) in CollectAliases(root, scope))
            if (!d.Palette.Entries.ContainsKey(k) && !d.DroppedKeys.Contains(k)) d.Palette.Aliases.TryAdd(k, v);
        // 第三方主題函式庫的內建色票當最底層(1.5,見 LibraryThemes)。排在 WinUiTheme 前面 ——
        // 鍵名彼此大量重疊但值不一樣,引用哪個函式庫就該拿那個函式庫的值
        LibraryThemes.Apply(root, scope, d);
        // WinUI／UWP 專案:框架的預設主題色當最底層(專案自己定義的優先)。WPF 專案不碰(見 WinUiTheme)
        WinUiTheme.Apply(root, scope, d);
        // 別名最後解：它常指向框架的預設主題色（上一步才補進來）
        ResolveAliases(d.Palette);
        foreach (var sc in d.Scopes ?? []) ResolveAliases(sc.Palette);
        return d;
    }

    /// <summary>
    /// 全域 Color 表（深淺各一，畫面的區域 brush 引用 Color 時用）。合併式色盤自己建好了；其他模式在這裡補：
    /// 主題字典（<see cref="PaletteDetection.SideOf"/>，沒有就看 <see cref="ThemeHint"/>）各佔自己那側、中性檔補洞，
    /// 先出現的贏。畫面檔（區域定義只在那個畫面裡生效）與測試素材不算。
    /// </summary>
    private static void FillColorTables(string root, DialectScope scope, PaletteDetection d)
    {
        var pal = d.Palette;
        if (pal.DarkColors.Count > 0 || pal.LightColors.Count > 0) return;
        var files = new List<(Dictionary<string, string> Colors, ThemeSide? Side)>();
        foreach (var f in EnumerateXaml(root, scope))
        {
            var rel = Path.GetRelativePath(root, f);
            if (LooksLikeFixture(rel) || IsScreenFile(f)) continue;
            var colors = ParseColorDefs(f, keepInvalid: true);
            if (colors.Count > 0) files.Add((colors, d.SideOf(f) ?? GroupHint(rel)));
        }
        foreach (var (colors, side) in files.Where(x => x.Side is not null))
            foreach (var (k, v) in colors)
                (side == ThemeSide.Dark ? pal.DarkColors : pal.LightColors).TryAdd(k, v);
        foreach (var (colors, _) in files.Where(x => x.Side is null))
            foreach (var (k, v) in colors) { pal.DarkColors.TryAdd(k, v); pal.LightColors.TryAdd(k, v); }
    }

    private static PaletteDetection DetectCore(string root, DialectScope scope, ToolConfig? config, List<string> readErrors)
    {
        // ── config 強制模式：使用者說了算，檔案不存在是錯誤而不是退化 ──
        switch (config?.Palette.Mode)
        {
            case "pair":
                {
                    var dFile = RequireFile(root, config.Palette.DarkFile!, "darkFile");
                    var lFile = RequireFile(root, config.Palette.LightFile!, "lightFile");
                    var d = ParseXamlPalette(dFile);
                    var l = ParseXamlPalette(lFile);
                    var pal = new Palette();
                    foreach (var (k, v) in d)
                        if (l.TryGetValue(k, out var lv)) pal.Entries[k] = (v, lv);
                    return new PaletteDetection
                    {
                        Palette = pal,
                        Mode = PaletteMode.Pair,
                        ExcludedFiles = UiExclusions([dFile, lFile]),
                        ThemeFileSides = ThemeSides(root, scope, dFile, lFile),
                        Description = $"config-forced theme pair: {config.Palette.DarkFile} + {config.Palette.LightFile} ({pal.Count} keys)",
                    };
                }
            case "csharp":
                {
                    var cFile = RequireFile(root, config.Palette.CsharpFile!, "csharpFile");
                    Regex pattern;
                    try
                    {
                        // ⚠ 使用者的樣式一定要有比對時限（2026-12-25 資安掃描）：config 跟著被掃的分支走，
                        //   一條 ^(\w+\s?)*$ 配上一行 60 個字母加一個 '!' 就是指數時間，整個 CI job 卡到逾時。
                        //   一行一秒綽綽有餘；超時在 ParseCsPalette 變成設定錯誤（exit 2）
                        pattern = config.Palette.CsharpPattern is null
                            ? CsTuple()
                            : new Regex(config.Palette.CsharpPattern, RegexOptions.None, CsharpPatternTimeout);
                    }
                    catch (ArgumentException ex) { throw new ConfigException($"palette.csharpPattern is not a valid regex: {ex.Message}"); }
                    Palette pal;
                    // 使用者指定的真相源讀不到 = 設定沒辦法生效 → exit 2（不是退化成別的色盤）
                    try { pal = ParseCsPalette(cFile, pattern); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { throw new ConfigException($"palette.csharpFile cannot be read: {ex.Message}"); }
                    var excl = XamlCandidates(root, scope)
                        .Where(c => c.Brushes.Count > 0 &&
                                    (double)c.Brushes.Keys.Count(pal.Entries.ContainsKey) / c.Brushes.Count >= 0.5)
                        .Select(c => c.File);
                    return new PaletteDetection
                    {
                        Palette = pal,
                        Mode = PaletteMode.CSharp,
                        ExcludedFiles = UiExclusions(excl),
                        Description = $"config-forced C# source: {config.Palette.CsharpFile} ({pal.Count} keys)",
                    };
                }
            case "single":
                {
                    var sFile = RequireFile(root, config.Palette.DarkFile!, "darkFile");
                    var brushes = ParseXamlPalette(sFile);
                    var pal = new Palette();
                    foreach (var (k, v) in brushes) pal.Entries[k] = (v, v);
                    return new PaletteDetection
                    {
                        Palette = pal,
                        Mode = PaletteMode.Single,
                        ExcludedFiles = UiExclusions([sFile]),
                        Description = $"config-forced single-theme palette: {config.Palette.DarkFile} ({pal.Count} keys)",
                    };
                }
            case "none":
                // 明選 none = 使用者的決定，不算退化（不觸發 --strict-palette）
                return new PaletteDetection
                {
                    Palette = new Palette(),
                    Mode = PaletteMode.None,
                    ExcludedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    Description = "config-forced: no palette — auditing hardcoded colors only",
                };
        }

        var xaml = XamlCandidates(root, scope);
        var cs = CsCandidates(root, readErrors);
        var merged = MergedXamlPalette(root, scope);

        // ── 應用程式層作用域：≥2 個 App.xaml 才啟動;單 App repo 行為完全不變 ──
        var scopeDirs = ApplicationScopeRoots(root, scope);
        List<PaletteScope>? scopes = null;
        if (scopeDirs.Count >= 2 && merged is not null)
        {
            bool UnderAny(string f)
            {
                var full = Path.GetFullPath(f); // 分隔線正規化,理由同 ApplicationScopeRoots
                return scopeDirs.Any(d => full.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            }
            scopes = new List<PaletteScope>();
            foreach (var d in scopeDirs)
            {
                // 各 App 看得到:自己子樹 ∪ 共用區(函式庫本體之類,不屬於任何 App 目錄)
                // ⚠ 「自己子樹」要扣掉更深一層的 App 目錄:巢狀 App 的字典屬於內層,舊版會漏進外層,
                //   同鍵衝突時看路徑字典序決定用誰(資料夾叫 Plugins 還是 Tools 會得到不同結論)
                bool InThisApp(string f)
                {
                    var full = Path.GetFullPath(f);
                    return full.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                           !scopeDirs.Any(o => o.Length > d.Length &&
                                               o.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                                               full.StartsWith(o + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
                }
                var m = MergedXamlPalette(root, scope, f => InThisApp(f) || !UnderAny(f), minKeys: 1);
                if (m is { } sm && sm.Pal.Count > 0) scopes.Add(new PaletteScope(d, sm.Pal));
            }
            var shared = MergedXamlPalette(root, scope, f => !UnderAny(f), minKeys: 1);
            if (shared is { } sh && sh.Pal.Count > 0) scopes.Add(new PaletteScope("", sh.Pal));
            if (scopes.Count == 0) scopes = null;
        }
        var scopeNote = scopes is null ? "" :
            $"; {scopes.Count(s => s.RootDir.Length > 0)} application scope(s) resolved separately" +
            (scopes.Any(s => s.RootDir.Length == 0) ? " + shared" : "");

        // 0) 合併式色盤且深淺兩套值俱全 —— 優先於任何「挑單一檔」的路徑
        if (merged is { IsPair: true } mp)
            return new PaletteDetection
            {
                Palette = mp.Pal,
                Mode = PaletteMode.Pair,
                ExcludedFiles = UiExclusions(mp.Files),
                ThemeFileSides = ThemeSides(root, scope),
                DroppedKeys = mp.Invalid,
                Scopes = scopes,
                Description = $"merged colour dictionaries: {mp.Files.Count} file(s), {mp.Pal.Count} keys (dark + light)"
                              + scopeNote + ConflictNote(mp.Conflicts) + InvalidNote(mp.Invalid),
            };

        // 1) 深淺配對：dark 檔 × light 檔，brush 鍵集重疊 ≥ 50%
        (XamlCandidate D, XamlCandidate L, List<string> Common)? bestPair = null;
        foreach (var d in xaml.Where(c => c.HintDark && !c.HintLight))
            foreach (var l in xaml.Where(c => c.HintLight && !c.HintDark))
            {
                var common = d.Brushes.Keys.Where(l.Brushes.ContainsKey).ToList();
                var minCount = Math.Min(d.Brushes.Count, l.Brushes.Count);
                if (minCount > 0 && (double)common.Count / minCount >= 0.5 &&
                    (bestPair is null || common.Count > bestPair.Value.Common.Count))
                    bestPair = (d, l, common);
            }
        if (bestPair is { } p)
        {
            var pal = new Palette();
            foreach (var k in p.Common)
                pal.Entries[k] = (p.D.Brushes[k], p.L.Brushes[k]);
            return new PaletteDetection
            {
                Palette = pal,
                Mode = PaletteMode.Pair,
                ExcludedFiles = UiExclusions([p.D.File, p.L.File]),
                ThemeFileSides = ThemeSides(root, scope, p.D.File, p.L.File),
                Description = $"auto-detected theme pair: {p.D.Rel} + {p.L.Rel} ({pal.Count} keys)",
            };
        }

        // 2) C# 三元組（深淺都有）—— 優先於只有一套值的單一 XAML 檔
        if (cs.Count > 0)
        {
            var best = cs.OrderByDescending(c => c.Pal.Count).First();
            var pal = new Palette();
            foreach (var (k, v) in best.Pal) pal.Entries[k] = v;
            // 鍵集與 C# 高度重疊的 XAML 候選視為同一色盤的靜態複本，一併排除出 UI 掃描
            var excl = xaml
                .Where(c => c.Brushes.Count > 0 &&
                            (double)c.Brushes.Keys.Count(pal.Entries.ContainsKey) / c.Brushes.Count >= 0.5)
                .Select(c => c.File);
            return new PaletteDetection
            {
                Palette = pal,
                Mode = PaletteMode.CSharp,
                ExcludedFiles = UiExclusions(excl),
                Description = $"auto-detected C# source of truth: {best.Rel} ({pal.Count} keys; assuming tuple = key, dark, light)",
            };
        }

        // 2.4) 字典裡定義了鍵、卻一個都讀不懂：這是偵測失敗，不能往下交給「挑一個檔」——
        //      那會讓另一個主題的值佔據兩欄。標成退化（--strict-palette 擋得住）並點名
        if (merged is { Pal.Count: 0, Invalid.Count: > 0 } mi)
            return new PaletteDetection
            {
                Palette = new Palette(),
                Mode = PaletteMode.None,
                IsDegraded = true,
                ExcludedFiles = UiExclusions(mi.Files),
                DroppedKeys = mi.Invalid,
                Description = "no usable palette — every colour key the dictionaries define has a value the tool cannot read; auditing hardcoded colors only"
                              + InvalidNote(mi.Invalid),
            };

        // 2.5) 合併式色盤（單一主題）—— 仍優於「挑一個檔」，鍵集是所有字典的聯集
        // ⚠ 檔名看不出主題（Ocean.xaml／Nord.xaml、純中文檔名）時兩套主題分不了組，同鍵先出現的贏 = 只評其中一套，
        //   另一套整欄消失（v0.6.1 起一直如此）。同一批鍵（≥ 3，與色盤門檻同一個數）在不同字典裡值不同，就是
        //   「看不出來的兩套主題」：判成退化並點名，--strict-palette 擋得住。多 App 作用域時各 App 的色盤本來就各自不同，
        //   全域合併的衝突是預期內的（作用域各自解析），不算
        if (merged is { } ms && ms.Pal.Count > 0)
        {
            var indistinct = scopes is null && ms.Conflicts.Count >= 3;
            return new PaletteDetection
            {
                Palette = ms.Pal,
                Mode = PaletteMode.Single,
                IsDegraded = indistinct,
                ExcludedFiles = UiExclusions(ms.Files),
                DroppedKeys = ms.Invalid,
                Scopes = scopes,
                Description = $"merged colour dictionaries: {ms.Files.Count} file(s), {ms.Pal.Count} keys (single theme)"
                              + scopeNote + ConflictNote(ms.Conflicts) + InvalidNote(ms.Invalid)
                              + (indistinct
                                  ? "; !! these look like separate themes the file names don't tell apart (no 'dark'/'light' in them)"
                                    + " — only the first definition of each key is graded; name the files *Dark*/*Light*"
                                    + " or set palette.mode \"pair\" in xamlcontrast.config.json"
                                  : ""),
            };
        }

        // 3) 單一 XAML 色盤檔：深淺同值（單一主題專案）
        if (xaml.Count > 0)
        {
            var best = xaml.OrderByDescending(c => c.Brushes.Count).First();
            var pal = new Palette();
            foreach (var (k, v) in best.Brushes) pal.Entries[k] = (v, v);
            var others = xaml.Where(c => c.File != best.File).Select(c => c.Rel).ToList();
            var note = others.Count > 0 ? $"; unused candidates: {string.Join(", ", others)}" : "";
            return new PaletteDetection
            {
                Palette = pal,
                Mode = PaletteMode.Single,
                ExcludedFiles = UiExclusions([best.File]),
                Description = $"auto-detected single-theme palette: {best.Rel} ({pal.Count} keys){note}",
            };
        }

        // 4) 什麼都沒找到 → 退回只算寫死色碼。這是退化，要喊。色盤候選若是因為在測試／範例路徑裡才被排除，點名並說怎麼指定
        var skipped = SkippedFixtureCandidates(root, scope);
        return new PaletteDetection
        {
            Palette = new Palette(),
            Mode = PaletteMode.None,
            IsDegraded = true,
            ExcludedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            Description = skipped.Count == 0
                ? "no palette found (no ResourceDictionary color keys, no C# tuples) — auditing hardcoded colors only"
                : $"no palette found outside test/sample paths — skipped {skipped.Count} candidate file(s) under test/sample paths: " +
                  $"{string.Join(", ", skipped.Take(5))}{(skipped.Count > 5 ? ", …" : "")}. If they are the app's palette, name them in " +
                  $"{ToolConfig.FileName} (palette.mode \"pair\" with darkFile/lightFile, or \"single\" with darkFile) — auditing hardcoded colors only",
        };
    }
}
