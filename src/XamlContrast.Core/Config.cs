using System.Text.Json;
using System.Text.Json.Serialization;

namespace XamlContrast.Core;

/// <summary>config 檔內容不合法 —— CLI 層轉成 exit 2 與好訊息，不裸拋堆疊。</summary>
public sealed class ConfigException(string message) : Exception(message);

/// <summary>
/// xamlcontrast.config.json（schema 見 docs/config-schema.md）。
/// 原則：config 是逃生口，不是必經之路 —— 全部欄位都有預設值，
/// 零設定路徑完全不需要這個檔。優先序：CLI 旗標 &gt; config &gt; 內建預設。
/// </summary>
public sealed class ToolConfig
{
    public PaletteSection Palette { get; init; } = new();
    public ThresholdSection Thresholds { get; init; } = new();
    public ClassificationSection Classification { get; init; } = new();
    /// <summary>自訂容器的版面（規則 17 的兄弟背板）：疊層或排開。工具認不得的容器版面靜態不可知 →
    /// over-sibling-content；使用者知道自己的容器怎麼排，宣告的就是事實（決策檔 m7 的逃生口）。</summary>
    public LayoutSection Layout { get; init; } = new();
    public string FailOn { get; init; } = "warn"; // 1.0 的預設 gate：沒達到 AA 就算失敗
    public bool StrictPalette { get; init; }
    /// <summary>--baseline 模式下，比 baseline 多出來的 unresolved 也擋（1.3，與 --fail-on-new-unresolved 取 OR）。
    /// 預設關：改預設要等 2.0。沒有 --baseline 時不作用（CLI 會說一聲）。</summary>
    public bool FailOnNewUnresolved { get; init; }

    /// <summary>覆蓋率下限（百分比）。低於此值視為「這份結果不足以代表專案」而 exit 1。
    /// 預設 50 —— 解析不到一半就給過，那個「過」沒有意義。設 0 可完全關閉
    /// （0 組配對的保險仍在，那條不可設定）。</summary>
    public double MinCoverage { get; init; } = 50;

    /// <summary>
    /// 文件根元素的預設背景 —— 色票鍵（"MahApps.Brushes.Window.Background"）或
    /// 字面色碼（"#FF202020"）。只在根元素自己、Style 鏈、隱含樣式都沒給背景時生效。
    ///
    /// 為誰而設（三個新公開專案實查出的最大共同形狀）：**主題函式庫的使用者**。
    /// NETworkManager 的 726 筆、QuickLook 的 269 筆 no-ancestor-background 全是
    /// 同一回事 —— 視窗底色鍵就在 repo 的主題檔裡（深淺兩套俱全），但把
    /// 「MetroWindow → 那個鍵」連起來的隱含樣式住在 MahApps 的 NuGet 套件裡。
    /// 工具不猜（憲法）；使用者宣告的就是事實 —— 這正是 config 的角色。
    /// 鍵不在偵測到的色盤裡時是設定錯誤（exit 2），不是靜默忽略。
    /// </summary>
    public string? RootBackground { get; init; }

    /// <summary>
    /// 這個專案要稽核哪一個方言：<c>"wpf"</c>（含 WinUI／UWP，預設）或 <c>"avalonia"</c>。
    ///
    /// <para>一個專案裡 WPF 與 Avalonia 的檔都有的時候，<see cref="DialectScope"/> 靠檔案數多寡決定
    /// 要稽核哪一邊 —— 而那會讓結果跟著「今天哪一邊檔案多」漂：搬進一批 <c>.axaml</c> 就讓整批
    /// WPF 的檔從稽核裡消失，報告上只有一行「not audited」。這一格是使用者的宣告，而宣告就是事實
    /// （同 <see cref="RootBackground"/> 的角色，憲法：工具不猜）。</para>
    ///
    /// <para>⚠ 單一方言的專案<b>不需要設這一格</b>，設了也只會得到同一個答案。</para>
    /// </summary>
    public string? Dialect { get; init; }
    public IgnoreSection Ignore { get; init; } = new();
    /// <summary>匿名使用統計（1.1，協定在 stats-collector 的 PROTOCOL.md）：share 寫 false 就不送；projectId 是使用者自己決定要不要加的專案 ID。</summary>
    public StatsSection Stats { get; init; } = new();
    /// <summary>轉換器回傳的固定顏色（1.2）：constantBrushes 打開時讀 *.cs 找 IValueConverter，每條回傳路徑都是固定 Brush 的，
    /// 每個顏色各評一次（ConverterIndex）。⚠ 預設關：讀 *.cs 找轉換器是擴大稽核範圍（凍結面第 9 面），改預設要等 2.0。</summary>
    public ConvertersSection Converters { get; init; } = new();
    /// <summary>非文字對比（1.4，WCAG 1.4.11）：uiComponents 打開時，輸入控制項（TextBox、ComboBox、CheckBox…）的框線或底色
    /// 要跟周圍的底有 3:1，焦點態（IsFocused 之類的觸發）與 FocusVisualStyle 的焦點框也一樣。
    /// ⚠ 預設關：多評一類配對是擴大稽核範圍，改預設要等 2.0。</summary>
    public NonTextSection NonText { get; init; } = new();
    /// <summary>不稽核的 XAML：專案內相對路徑**含有**這幾段字的檔案（不分大小寫）。1.12 起；--exclude 會再加上來。
    /// ⚠ 「不稽核」不等於「不讀」：色盤、具名 Style 與轉換器索引照舊掃全專案 ——
    ///   排除一份主題字典就讓它定義的顏色全部解不出來，覆蓋率無聲崩掉，那是比沒有這個旗標更糟的事。
    ///   所以這裡只從**走樹的清單**裡拿掉，配對數、unresolved、覆蓋率跟著只算剩下的檔。</summary>
    public List<string> Exclude { get; init; } = [];

    /// <summary>--exclude 加上來的（命令列是當下的意圖，跟 config 的 exclude 取聯集）。config 讀不到這一格。</summary>
    internal List<string> ExcludeFlag { get; } = [];

    /// <summary>--only：只稽核這些檔案或資料夾底下的 XAML（專案內相對路徑）。空 = 全部。config 讀不到這一格 ——
    /// 「這次只看哪裡」是當下的意圖，寫進設定檔會變成一個長期生效、而且在報告裡看不出來的縮水。</summary>
    internal List<string> Only { get; } = [];

    /// <summary>這次實際生效的排除字串（config 的 exclude ∪ --exclude）。</summary>
    internal IEnumerable<string> Excludes => Exclude.Concat(ExcludeFlag);

    /// <summary>載入來源路徑；null = 沒有 config 檔（純預設值）</summary>
    [JsonIgnore] public string? SourcePath { get; private set; }

    public sealed class PaletteSection
    {
        public string Mode { get; init; } = "auto"; // auto | pair | csharp | single | none
        public string? DarkFile { get; init; }
        public string? LightFile { get; init; }
        public string? CsharpFile { get; init; }
        /// <summary>具名群組 key / dark / light 的 regex；null = 內建三元組樣式</summary>
        public string? CsharpPattern { get; init; }
    }

    public sealed class ThresholdSection
    {
        public double NormalText { get; init; } = 4.5;
        public double LargeText { get; init; } = 3.0;
        public double FailFactor { get; init; } = 0.67;

        [JsonIgnore]
        public bool IsDefault => NormalText == 4.5 && LargeText == 3.0 && FailFactor == 0.67;
    }

    public sealed class ClassificationSection
    {
        public string[] ExtraText { get; init; } = [];
        public string[] ExtraNonText { get; init; } = [];
    }

    public sealed class LayoutSection
    {
        /// <summary>子元素疊在一起的容器（當成只有一格的 Grid：佔滿的純色兄弟是後面字的底）。比對元素名（不含前綴），分大小寫。</summary>
        public string[] Overlap { get; init; } = [];
        /// <summary>子元素排開的容器（兄弟不是彼此的底）。</summary>
        public string[] SideBySide { get; init; } = [];
    }

    public sealed class ConvertersSection
    {
        public bool ConstantBrushes { get; init; }
    }

    public sealed class NonTextSection
    {
        public bool UiComponents { get; init; }
    }

    public sealed class IgnoreSection
    {
        public bool RequireReason { get; init; } = true;
    }

    public sealed class StatsSection
    {
        /// <summary>false = 不送（協定第 3 節第 3 條）。沒寫（null）與 true = 不表態，照工具的預設 ——
        /// 刻意不是「預設 true」：預設值哪天因倫理審查改成主動同意（CLI 的 Stats.ShareByDefault），這一格的意思不必跟著改。</summary>
        public bool? Share { get; init; }
        /// <summary>專案 ID：只來自這裡，16–64 個 A-Z a-z 0-9 _ -。不能、也不會從 repo 名稱、路徑或機器資訊算出來 ——
        /// 沒有它的資料對應不到任何人。格式不對是設定錯誤（exit 2），不是安靜丟掉。</summary>
        public string? ProjectId { get; init; }
    }

    /// <summary>projectId 的格式（協定第 7.1 節）。⚠ 不用正則的 <c>$</c>：它在結尾的換行前面也成立，
    /// "…\n" 會被放行，而收集站拒收整筆。逐字檢查。</summary>
    internal static string? ProjectIdProblem(string id)
    {
        if (id.Length is < 16 or > 64)
            return $"must be 16-64 characters, got {id.Length}";
        for (var i = 0; i < id.Length; i++)
            if (!(char.IsAsciiLetterOrDigit(id[i]) || id[i] is '_' or '-'))
                return $"may only contain A-Z, a-z, 0-9, '_' and '-', got {(char.IsControl(id[i]) || char.IsWhiteSpace(id[i]) ? $"U+{(int)id[i]:X4}" : $"'{id[i]}'")} at position {i + 1}";
        return null;
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public const string FileName = "xamlcontrast.config.json";

    /// <summary>從專案根目錄載入 config；沒有檔案就回傳純預設值。
    /// 壞掉或不合法的 config 擲 <see cref="ConfigException"/> —— 設定檔寫錯卻被
    /// 靜默忽略，等於使用者以為改了稽核標準而其實沒有（謊報健康的親戚）。</summary>
    public static ToolConfig Load(string root, string? explicitPath = null)
    {
        // --config 指的檔案不在是**輸入錯誤**，不是「那就用預設值」：使用者以為自己換了一套標準，
        // 而實際上整份設定靜默失效（謊報健康的親戚）。旁邊那份沒有則是正常的。
        if (explicitPath is not null && !File.Exists(explicitPath))
            throw new ConfigException($"config file not found: {explicitPath}");
        var path = explicitPath ?? Path.Combine(root, FileName);
        // 旁邊那份（跟著被掃的分支走的）不穿過連結讀（2026-12-25 資安掃描）：PR 可以把它換成指到任何檔的連結，
        // 而錯誤訊息會印出那個檔的頂層鍵名或第一個讀不懂的字元。走樹早就不進連結，這一份是漏網的。
        // 指不到東西的連結也擋（File.Exists 是 false，會被當成「沒有設定檔」靜靜放過）。--config 是跑的人自己指的，照讀
        if (explicitPath is null && IsLink(path))
            throw new ConfigException($"{FileName} in {root} is a symbolic link — the config is not read through links; " +
                                      "commit the file itself, or pass --config");
        if (!File.Exists(path)) return new ToolConfig();
        // 訊息裡要寫使用者真的指到的那個檔，不是預設檔名 —— --config 指到 ../shared/x.json 卻說
        // 「xamlcontrast.config.json 不是合法的 JSON」，人會去看錯的檔案
        var shown = explicitPath ?? FileName;

        ToolConfig cfg;
        string text;
        // 讀不到（被鎖、沒權限）也是設定錯誤 → exit 2；舊版只接 JsonException，IOException 直接逃出契約
        // 最多讀檔案系統回報的長度：--config /dev/zero 不會讀到記憶體用完（讀到空字串 → JSON 錯誤，exit 2）
        try { text = PaletteDetector.ReadAllTextBounded(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new ConfigException($"cannot read {shown}: {ex.Message}"); }
        // ⚠ 整份檔是 JSON 的 null 時 Deserialize 回 null —— 舊版接成「預設值」、exit 0，使用者以為設定生效了。
        //   區段給 null 早就是錯誤（下面那一串），整份給 null 沒有理由比較寬（2026-12-24 稽核）
        try { cfg = JsonSerializer.Deserialize<ToolConfig>(text, JsonOpts) ?? throw new ConfigException($"{shown} must be a JSON object, got null"); }
        catch (JsonException ex) { throw new ConfigException(DescribeJsonError(ex, text, shown)); }

        // 未知屬性是設定錯誤（1.0，決策檔 H5）。⚠ 0.x 靜默忽略：{"strictPallete": true} 載入時沒有任何錯誤，
        //   色盤退化保險其實沒開 —— 使用者以為改了稽核標準而其實沒有。全部點名（含區段內的，以 palette.mdoe 的形式）；
        //   $schema 是 JSON 編輯器的慣例，放行
        if (FindUnknown(text) is { Count: > 0 } unknown)
            throw new ConfigException(
                $"unknown propert{(unknown.Count == 1 ? "y" : "ies")} {string.Join(", ", unknown.Select(u => $"'{u}'"))} " +
                "— check the spelling against docs/config-schema.md");

        // ⚠ 區段、陣列、陣列元素給 null 時 System.Text.Json 照單全收 —— 舊版接著就是
        //   NullReferenceException／ArgumentNullException 的 .NET 堆疊，退出碼跳出 0/1/2 契約。
        //   寫錯的 config 一律 exit 2 並點名欄位
        if (cfg.Palette is null) throw new ConfigException("palette must be an object, got null");
        if (cfg.Thresholds is null) throw new ConfigException("thresholds must be an object, got null");
        if (cfg.Classification is null) throw new ConfigException("classification must be an object, got null");
        if (cfg.Ignore is null) throw new ConfigException("ignore must be an object, got null");
        if (cfg.Layout is null) throw new ConfigException("layout must be an object, got null");
        if (cfg.Exclude is null) throw new ConfigException("exclude must be an array of strings, got null");
        if (cfg.Exclude.Any(string.IsNullOrWhiteSpace))
            // 空字串的 Contains 恆真 → 一個 "" 把整個專案排掉、報告說「0 組配對」，看起來像工具壞了
            throw new ConfigException("exclude may not contain an empty string (it would exclude every file)");
        if (cfg.Stats is null) throw new ConfigException("stats must be an object, got null");
        if (cfg.Converters is null) throw new ConfigException("converters must be an object, got null");
        if (cfg.NonText is null) throw new ConfigException("nonText must be an object, got null");
        // ⚠ 方言是**封閉集**，認不得的值一律 exit 2、不默默退回 wpf：退回去的話
        //   {"dialect": "avalonai"} 會讓整個 Avalonia 專案被當成「別的方言」點名、0 組配對，
        //   而使用者以為自己已經宣告過了（同 --lang 認不得的代號不退回英文那條）
        if (cfg.Dialect is { } dia && !DialectNames.Contains(dia, StringComparer.OrdinalIgnoreCase))
            throw new ConfigException(
                $"dialect must be one of {string.Join(", ", DialectNames.Select(n => $"'{n}'"))}, got '{dia}'");
        if (cfg.Stats.ProjectId is { } projectId && ProjectIdProblem(projectId) is { } problem)
            throw new ConfigException($"stats.projectId {problem} — it is your own anonymous project ID (or leave it out)");
        RequireNames(cfg.Layout.Overlap, "layout.overlap");
        RequireNames(cfg.Layout.SideBySide, "layout.sideBySide");
        // 比對的是不帶命名空間前綴的元素名（XElement.Name.LocalName）：l:CardGrid 永遠不會命中，宣告靜默失效。
        // 現在就拒絕（審查 1.0 B8：1.0 之後再擋就是收緊）
        foreach (var (names, field) in new[] { (cfg.Layout.Overlap, "layout.overlap"), (cfg.Layout.SideBySide, "layout.sideBySide") })
            if (names.FirstOrDefault(n => n.Contains(':')) is { } prefixed)
                throw new ConfigException($"{field}: '{prefixed}' has a namespace prefix — declare the element name without it ('{prefixed[(prefixed.LastIndexOf(':') + 1)..]}')");
        if (cfg.Layout.Overlap.Intersect(cfg.Layout.SideBySide, StringComparer.Ordinal).FirstOrDefault() is { } both)
            throw new ConfigException($"layout: '{both}' is declared both overlap and sideBySide");
        RequireNames(cfg.Classification.ExtraText, "classification.extraText");
        RequireNames(cfg.Classification.ExtraNonText, "classification.extraNonText");

        if (cfg.Palette.Mode is not ("auto" or "pair" or "csharp" or "single" or "none"))
            throw new ConfigException($"palette.mode must be auto|pair|csharp|single|none, got '{cfg.Palette.Mode}'");
        if (cfg.FailOn is not ("fail" or "warn"))
            throw new ConfigException($"failOn must be fail|warn, got '{cfg.FailOn}'");
        if (cfg.Palette.Mode == "pair" && (cfg.Palette.DarkFile is null || cfg.Palette.LightFile is null))
            throw new ConfigException("palette.mode 'pair' requires darkFile and lightFile");
        if (cfg.Palette.Mode == "single" && cfg.Palette.DarkFile is null)
            throw new ConfigException("palette.mode 'single' requires darkFile");
        if (cfg.Palette.Mode == "csharp" && cfg.Palette.CsharpFile is null)
            throw new ConfigException("palette.mode 'csharp' requires csharpFile");
        foreach (var (value, field) in new[] { (cfg.Palette.DarkFile, "darkFile"), (cfg.Palette.LightFile, "lightFile"), (cfg.Palette.CsharpFile, "csharpFile") })
            RequireLocalPath(value, field);
        if (cfg.Thresholds.NormalText <= 1 || cfg.Thresholds.LargeText <= 1 ||
            cfg.Thresholds.FailFactor is <= 0 or > 1)
            throw new ConfigException("thresholds out of range (contrast ratios > 1, failFactor in (0,1])");
        // 大字級的門檻不能比一般文字嚴（1.0）：0.x 照單全收，大字反而要更高的對比 —— 幾乎一定是兩個值寫反了
        if (cfg.Thresholds.LargeText > cfg.Thresholds.NormalText)
            throw new ConfigException(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"thresholds.largeText ({cfg.Thresholds.LargeText}) must not exceed thresholds.normalText ({cfg.Thresholds.NormalText})"));
        if (cfg.MinCoverage is < 0 or > 100)
            throw new ConfigException($"minCoverage must be between 0 and 100, got {cfg.MinCoverage.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

        cfg.SourcePath = path;
        return cfg;
    }

    /// <summary>
    /// 型別錯誤 → 「欄位 must be 期望的型別」；JSON 本身壞掉才說不是合法的 JSON（審查 1.0 C5）。
    /// ⚠ 舊版一律「is not valid JSON: The JSON value could not be converted to System.Boolean. Path: …」——
    ///   JSON 本身沒錯，訊息卻這樣說，還帶出 .NET 的型別名。
    /// </summary>
    private static string DescribeJsonError(JsonException ex, string text, string shown)
    {
        // 根不是物件（[]、42、"warn"）：舊版說「is not valid JSON … could not be converted to XamlContrast.Core.ToolConfig」
        if (ex.Path == "$")
        {
            try
            {
                using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                var got = doc.RootElement.ValueKind switch
                {
                    JsonValueKind.Array => "an array",
                    JsonValueKind.String => "a string",
                    JsonValueKind.Number => "a number",
                    JsonValueKind.True or JsonValueKind.False => "a boolean",
                    JsonValueKind.Null => "null",
                    _ => null,
                };
                if (got is not null) return $"{shown} must be a JSON object, got {got}";
            }
            catch (JsonException) { }
        }
        var type = System.Text.RegularExpressions.Regex.Match(ex.Message, @"could not be converted to (?<t>\S+?)\.?(\s|$)");
        if (type.Success && ex.Path is { Length: > 2 } path && path.StartsWith("$."))
        {
            var t = type.Groups["t"].Value;
            var expected = t.EndsWith("[]") ? "an array of strings"
                : t.Contains("Boolean") ? "true or false"
                : t.Contains("Double") || t.Contains("Int32") ? "a number"
                : t.Contains("String") ? "a string"
                : "an object";
            return $"{path[2..]} must be {expected}";
        }
        return $"{shown} is not valid JSON: {ex.Message}";
    }

    /// <summary>元素名清單：不能是 null，也不能含 null／空白名 —— 分類用後綴比對，
    /// EndsWith("") 恆真：extraNonText 裡一個 "" 會把所有不在內建表的元素都判成裝飾、
    /// 不受文字門檻檢查（靜默放行），跟 null 一樣當設定錯誤。</summary>
    private static void RequireNames(string[]? names, string field)
    {
        if (names is null) throw new ConfigException($"{field} must be an array of element names, got null");
        if (names.Any(string.IsNullOrWhiteSpace))
            throw new ConfigException($"{field} must not contain null or empty element names");
    }

    /// <summary>
    /// 色盤檔的路徑不能是網路或裝置路徑（<c>\\server\share</c>、<c>//server/share</c>，以及 <c>\\?\</c>、<c>\\.\</c>、<c>\??\</c> 開頭的形式）。
    ///
    /// ⚠ 為什麼要擋：設定檔跟著被掃的 repo 走，而被掃的常常是陌生人推的分支。路徑指到網路共用，
    ///   CI 機器光是檢查檔案在不在（<c>File.Exists</c>）就會對那台主機發 SMB 連線，Windows 上會順手送出
    ///   這台機器的 NTLM 認證（2026-12-24 稽核）。本機的絕對路徑與 <c>../</c> 照收 —— 那是 monorepo 的正常用法，
    ///   而且讀的是 CI 自己的磁碟。2.5 起擋；四件套同一條。
    /// ⚠ 比的是「開頭是斜線或反斜線，而且第二個字也是斜線、反斜線或 <c>?</c>」，不分作業系統：同一份設定檔在
    ///   Linux 的 CI 上也要被同樣拒收，不然它換一台機器就換一個答案。
    /// ⚠ <c>?</c> 那一半是自動資安審查抓到的：NT 物件前綴 <c>\??\UNC\server\share\…</c> 開頭只有一個反斜線，
    ///   繞得過「開頭兩個分隔符」，.NET 在 Windows 上照樣把它當裝置路徑、連到那台主機。
    /// ⚠ 本機磁碟的裝置寫法（<c>\\?\C:\…</c>、<c>\\.\C:\…</c>、<c>\??\C:\…</c>）也一併擋，是刻意的：
    ///   裝置路徑跳過正規化（<c>..</c>、結尾的點與空白都不處理），而且 <c>\\.\</c> 後面可以接任何裝置（具名管道、
    ///   串列埠、實體磁碟）—— 要在裡面分出「哪些是本機檔案」就是在重寫一次 Windows 的路徑解析，而設定檔寫
    ///   <c>C:/…</c> 就讀得到同一個檔。這三種在 2.5 的上一稿裡前兩種本來就擋了（開頭兩個分隔符）。
    /// </summary>
    internal static void RequireLocalPath(string? value, string field)
    {
        if (value is not null && IsNetworkOrDevicePath(value))
            throw new ConfigException(
                $"palette.{field} is a network or device path ({value}) — use a path on this machine, relative to the project root or absolute");
    }

    /// <summary>開頭是分隔符，而且第二個字是分隔符或 <c>?</c>：UNC（<c>\\server</c>、<c>//server</c>）與裝置路徑
    /// （<c>\\?\</c>、<c>\\.\</c>、<c>\??\</c>）。見 <see cref="RequireLocalPath"/>。</summary>
    internal static bool IsNetworkOrDevicePath(string path) =>
        path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/' or '?';

    /// <summary>
    /// 組完的完整路徑再看一次：設定檔裡的值過了 <see cref="RequireLocalPath"/>，不代表跟專案根目錄組起來、
    /// 正規化之後不會變成網路或裝置路徑。根目錄本身就在網路共用上時不擋 —— 那是跑的人自己選的，
    /// 設定檔沒有把任何東西帶到別的地方。
    /// </summary>
    internal static void RequireLocalResolved(string root, string full, string field)
    {
        // 根目錄看原字串也看完整路徑：Unix 的 GetFullPath 會把開頭的 // 併成一個
        if (IsNetworkOrDevicePath(full) && !IsNetworkOrDevicePath(root) && !IsNetworkOrDevicePath(Path.GetFullPath(root)))
            throw new ConfigException(
                $"palette.{field} resolves to a network or device path ({full}) — use a path on this machine, relative to the project root or absolute");
    }

    private static bool IsLink(string path)
    {
        try { return new FileInfo(path).LinkTarget is not null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>config 的 <c>dialect</c> 收得的值（不分大小寫；封閉集）。</summary>
    internal static readonly string[] DialectNames = ["wpf", "avalonia", "maui"];

    private static List<string> FindUnknown(string json)
    {
        var unknown = new List<string>();
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        Walk(doc.RootElement, typeof(ToolConfig), "");
        return unknown;

        void Walk(JsonElement obj, Type type, string path)
        {
            if (obj.ValueKind != JsonValueKind.Object) return;
            foreach (var p in obj.EnumerateObject())
            {
                if (path.Length == 0 && p.Name == "$schema") continue;
                // 與反序列化同一套規則：不分大小寫、只認可寫入且沒有 [JsonIgnore] 的公開屬性
                var prop = type.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                    .FirstOrDefault(pi => pi.SetMethod is not null &&
                                          !pi.IsDefined(typeof(JsonIgnoreAttribute), inherit: true) &&
                                          string.Equals(pi.Name, p.Name, StringComparison.OrdinalIgnoreCase));
                if (prop is null) { unknown.Add(path + p.Name); continue; }
                if (prop.PropertyType.DeclaringType == typeof(ToolConfig))
                    Walk(p.Value, prop.PropertyType, path + p.Name + ".");
            }
        }
    }
}
