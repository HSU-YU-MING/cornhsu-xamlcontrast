namespace XamlContrast.Core;

/// <summary>等級（絕對對比）—— 與對稱是兩個獨立維度，不可混為一談。</summary>
public enum Category { Ok, Warn, Fail, Decorative }

/// <summary>
/// 對稱（跨主題）。⚠ 對稱不是意圖的證據 —— 兩邊一樣糟就只是兩邊都糟。
/// 舊版把「兩主題都低」判成『刻意低對比』並藏起來，吃掉了 Kindling 52 組、
/// CelFlow 96 組真實問題（規劃書 4.4／8.1）。
///
/// ⚠ 這個維度只在「沒過」的配對上有意義：BothLow 的語意是「色票本身不夠亮，
/// 換主題救不了」，套在 21:1 的合格配對上是胡說。ok/decorative 一律 NotApplicable，
/// JSON 輸出 null —— 人看的報告本來就只印 fail/warn，錯的標籤只會流到
/// 吃 JSON 的下游手上。
/// </summary>
public enum Symmetry { BothLow, DarkFails, LightFails, SingleTheme, NotApplicable }

/// <summary>
/// 一個主題下「比值是拿哪兩個顏色算的」：都是不透明的 #RRGGBB（大寫）。字色已經以自己的 alpha 與累乘的 Opacity
/// 疊到底上，底已經把半透明的層、Opacity 群組一層一層合成完 —— 也就是螢幕上實際看到的字色與底色。
/// <see cref="Wcag.Contrast"/> 拿這兩個值算出來的就是 finding 的比值（逐位相同，測試釘住）。
/// ⚠ 只放算過的值：fg／bg 欄（原始寫法）讀不出顏色的配對根本不會成為 finding，這裡不編造。
/// </summary>
public sealed record ContrastColors(string Fg, string Bg);

public sealed class Finding
{
    public required string File { get; init; }
    public int Line { get; init; }
    public required string Element { get; init; }
    public required string Fg { get; init; }
    public required string Bg { get; init; }
    /// <summary>字與底一個是色票一個是寫死（跨主題時寫死那邊不會跟著換）</summary>
    public bool Mixed { get; init; }
    /// <summary>深色主題下的比值。⚠ 只存在於淺色主題的配對（<see cref="Theme"/> 是 Light），這一欄內部填的是淺色的值 ——
    /// 對外一律經 <see cref="RatioIn"/>，不印一個不存在的主題的比值。</summary>
    public double RatioDark { get; init; }
    /// <summary>淺色主題下的比值（只存在於深色主題的配對，同上）。</summary>
    public double RatioLight { get; init; }

    /// <summary>那個主題下的比值；這組配對在那個主題不存在（<see cref="Theme"/> 是另一個主題）時是 null。
    /// JSON、console、Markdown、SARIF 都經這裡（審查 1.0 B3：1.0 之前兩欄都填那個主題的值，讀的人會以為另一個主題也量過）。</summary>
    public double? RatioIn(ThemeSide side) => Theme is { } t && t != side ? null
        : side == ThemeSide.Dark ? RatioDark : RatioLight;

    /// <summary>深色主題下算出 <see cref="RatioDark"/> 的那一對顏色（同 RatioDark：只存在於淺色主題的配對，內部填的是淺色的值 ——
    /// 對外一律經 <see cref="ColorsIn"/>）。稽核產的 finding 一律有；函式庫呼叫端自己建的可以沒有（null）。</summary>
    public ContrastColors? ColorsDark { get; init; }
    /// <summary>淺色主題下算出 <see cref="RatioLight"/> 的那一對顏色（同上）。</summary>
    public ContrastColors? ColorsLight { get; init; }

    /// <summary>那個主題下算比值的那一對顏色；這組配對在那個主題不存在時是 null —— 與 <see cref="RatioIn"/> 同一套規則，
    /// 不印一個不存在的主題的顏色。JSON 的 findings[].colors 與 HTML 報告的色塊都經這裡。</summary>
    public ContrastColors? ColorsIn(ThemeSide side) => Theme is { } t && t != side ? null
        : side == ThemeSide.Dark ? ColorsDark : ColorsLight;
    public bool IsText { get; init; }
    /// <summary>門檻：一般文字 4.5、大字級 3.0、裝飾 0</summary>
    public double Need { get; init; }
    /// <summary>給人看的字級標籤（"12px"，取整；沒設是空字串）—— console 用。JSON 用 <see cref="FontSize"/>。</summary>
    public string Size { get; init; } = "";
    /// <summary>FontSize（DIP），照寫的值不取整；沒設字級是 null。</summary>
    public double? FontSize { get; init; }
    public bool Large { get; init; }
    /// <summary>這組配對只存在於哪一個主題（Dark.xaml 裡的 Style、依主題解析到的 @dark／@light 鏈）；兩個主題都有是 null。
    /// 不是 null 時另一個主題的比值不存在（<see cref="RatioIn"/> 是 null），對稱欄標 single-theme。</summary>
    public ThemeSide? Theme { get; init; }
    /// <summary>只屬於一個主題的配對（<see cref="Theme"/> 不是 null）</summary>
    public bool OneThemeOnly => Theme is not null;

    /// <summary>非文字對比的配對（1.4，config 的 nonText.uiComponents）：這組比的是控制項的哪一部分 ——
    /// <c>border</c>（框線）、<c>fill</c>（底色）、<c>focus-visual</c>（FocusVisualStyle 的焦點框）；跟周圍的底比，門檻 3:1。
    /// 文字與圖示的配對是 null。</summary>
    public string? Component { get; init; }

    // 分級後填入
    public Category Category { get; set; }
    public Symmetry Symmetry { get; set; }
    public double Gap { get; set; }

    /// <summary>最差比值：只存在於一個主題的配對就是那個主題的比值（baseline 的 worst、分級都用它）。</summary>
    public double Worst => Theme switch
    {
        ThemeSide.Dark => RatioDark,
        ThemeSide.Light => RatioLight,
        _ => Math.Min(RatioDark, RatioLight),
    };
}

/// <summary>
/// 無法解析的原因。總數告訴你「漏了多少」，但沒告訴你「能不能補救」——
/// 一個無法行動的計數器只誠實了一半。外部專案實測：ScreenToGif 的 1373 組 unresolved
/// 有 1295 組是同一個原因（根容器沒宣告背景），而使用者從總數上完全看不出這件事。
/// </summary>
public enum UnresolvedReason
{
    /// <summary>祖先鏈上沒有任何一層宣告背景色 —— 通常是根容器靠隱含樣式給底。可補救。</summary>
    NoAncestorBackground,
    /// <summary>顏色來自 Binding / TemplateBinding / 漸層 —— 執行期才知道。靜態分析的硬邊界。</summary>
    BoundOrGradient,
    /// <summary>資源鍵不在偵測到的色盤裡 —— 打字錯誤，或色盤偵測漏了某個檔。可補救。</summary>
    UnknownPaletteKey,
    /// <summary>背景是半透明但底下沒有可疊的顏色 —— 合成不出實際色值。</summary>
    TranslucentUncomposited,
    /// <summary>Style 把 Foreground 與 Background 設成同一個 brush —— Material 系的
    /// 模板不透明度慣用手法（模板把背景以 10~12% Opacity 畫成暈染，字用全濃度）。
    /// 字面上是 1:1，執行期不是；模板的 Opacity 動畫靜態看不到 —— 不猜。</summary>
    SameBrushPair,
    /// <summary>文字墊在同格子的兄弟「內容」元素上（Image 等）—— 實際背景是圖片，
    /// 靜態不可知；配祖先背景會產生假警報。</summary>
    OverSiblingContent,
    /// <summary>Style 的 Template setter 裡（&lt;Setter.Value&gt;&lt;ControlTemplate&gt;）自己帶 Foreground 的文字元素 ——
    /// 樹走訪不進 Style，這些從來沒有被評過，也不在任何計數器裡（審查 1.0 最終驗證 S3）。完整稽核屬稽核語意、留到 1.x；
    /// 1.0 先讓它不靜默：計入 unresolved、點名位置與那個 Foreground。</summary>
    InStyleTemplate,
    /// <summary>元素引用的 Style（<c>Style="{StaticResource K}"</c>，或行內 Style 的 BasedOn 鏈上的 K）在某一個主題找不到、
    /// 在另一個主題找得到 —— 色盤來自分開的深／淺字典、K 只定義在其中一個主題的字典裡。那個主題下這個元素長什麼樣，
    /// 工具不知道（StaticResource 在執行期會丟例外、DynamicResource 退回預設樣式），不評、點名 K。
    /// ⚠ 1.2 之前算成 unknown-palette-key（K 是 Style 的鍵，不是色票的鍵），還混進 summary.unknownKeys；
    ///   BasedOn 的那一種甚至不計：缺基底的鏈照樣評，字配到祖先的底 —— 一個編出來的比值。</summary>
    UnknownStyleKey,
    /// <summary>字畫在控制項模板裡某一層上，而那一層的顏色靜態看不到（1.6）：來自宿主自己的屬性而沒人設過
    /// （函式庫控制項的預設值寫在 C# metadata 裡）、或那一層的底本身是 Binding／漸層。
    /// ⚠ 這一類**不能**退回祖先的底 —— 模板畫了一層底在中間，祖先的顏色根本沒露出來。
    /// 實例：HandyControl 的 <c>&lt;hc:Shield/&gt;</c> 沒寫 Color 時，徽章的底是控制項的預設強調色。</summary>
    TemplatePainted,
    /// <summary>文字元素有自己的 Style，而那條鏈（連同 BasedOn 與觸發器）一個 <c>Foreground</c> 都沒設、
    /// 元素自己也沒寫（1.10）—— WPF 這時往祖先找繼承值，最後落到控制項的系統預設色。
    ///
    /// ⚠ 元素有自己的 Style 就**完全不套**隱含樣式，所以「專案宣告了隱含 TextBlock 樣式」救不了這一格。
    /// 本工具不模擬繼承、也不模擬控制項預設值，所以這一組算不出來 —— 但 1.9 之前是**靜默消失**：
    /// 連 unresolved 都沒有，覆蓋率照樣 100%。實例：ZeroCel 的圖層眼睛（ToggleButton 模板裡的 TextBlock
    /// 自帶一個只設 Text 的 Style），執行期是黑字疊近黑底 1.21:1，而工具回報「757 組全過」。</summary>
    InheritedForeground,
    /// <summary>字串內容畫出來的那顆 TextBlock，套得到的隱含樣式**自己的觸發器**也會換字色（1.11）——
    /// 哪一個狀態在執行期成立靜態不可知（條件多半是 Binding），所以這一組不評分。
    ///
    /// ⚠ 這是「看懂正確的修法」的另一半：ZeroCel 照 1.10 的建議，在 ContentPresenter 的隱含樣式上
    /// 用 DataTrigger 把字色翻成白色（畫出來是白字疊紫底 6.93:1），而 1.10 只看觸發前的那個 Setter，
    /// 對**已經修好**的程式碼照舊報 2.66:1 的 fail —— 守門員看不懂正確的修法，就是在逼人寫多餘的程式碼。</summary>
    ContentStyleTrigger,
    /// <summary>宿主的 <c>Content</c>／<c>Header</c> 是 markup extension（<c>{Binding}</c>、
    /// <c>{x:Static res:Strings.Go}</c>、<c>{DynamicResource K}</c>），而專案有一個會換掉字串內容字色的
    /// 隱含樣式（1.11）—— 靜態分不出那個值是「字串」（ContentPresenter 自己產生 TextBlock，隱含樣式生效）
    /// 還是「一整棵子樹」（隱含樣式不生效，字色照舊從宿主繼承），兩種的字色不一樣。
    ///
    /// ⚠ 1.10 這一格拿宿主宣告的字色評分 ＝ **謊報健康**：多語言專案的字全在 <c>{x:Static res:Strings.…}</c>
    /// 裡，ZeroCel 11-19 之後整批漏判（真 App 量到 2.66:1，工具說 6.93:1 過關）。
    /// 猜「八成是字串」會往另一邊錯（把元素寫的字色蓋掉），所以兩邊都不猜、改成誠實地點名。</summary>
    BoundContent,
    /// <summary>
    /// Avalonia 的**選擇器樣式**可能畫了這一層的底（或換掉了字色），但算不出來是什麼
    /// （讀不懂選到誰、好幾條選擇器的值不一致、或畫在模板裡）。
    ///
    /// <para>⚠ 這一格是 2026-12-10 實查到的**假警報**換來的，不是功能缺口：
    /// SukiUI 的 <c>TextBox.axaml:96</c> 的 <c>Foreground="White"</c> 住在
    /// <c>&lt;Button Classes="Rounded Flat"&gt;</c> 裡，而 <c>Button.axaml:330</c> 的
    /// <c>&lt;Style Selector="^.Flat"&gt;</c> 把那顆按鈕的底設成強調色。讀不到選擇器樣式的話
    /// 那顆按鈕被當成「沒有底」，字色配到**祖父層**，報出 light 1.03:1 的 light-fails ——
    /// 兩個比值手算都跟工具一致，<b>錯的不是算術，是它配到了一個執行期不存在的底</b>。</para>
    ///
    /// <para>⚠ <b>偽類（<c>:pointerover</c> 之類）刻意不算進這一格。</b>實查 2066 個選擇器裡
    /// 1124 個帶偽類 —— 那些是**狀態**，不是基礎外觀，算進來的話幾乎每個控制項都會變成
    /// unresolved，而那就是「永遠開火的閘門會被關掉」（憲法第 4 條）。</para></summary>
    AvaloniaSelector,
    /// <summary>
    /// 一個元素套到的樣式，狀態（觸發器展開之後）乘上模板裡放內容的層數超過
    /// <see cref="Auditor.MaxGradedStatesPerElement"/>，這一組整個不評、只記這一筆（2.6）。
    ///
    /// <para>這是**被掃的分支是不可信的輸入**那一類的上限（2026-12-25 資安掃描 F27），不是盲區：
    /// 一個帶 T 個觸發器的樣式被 E 個元素用到，逐狀態評分會產生 E×T 筆結果，一份幾 MB 的 PR
    /// 就能讓報告與記憶體變成平方級。上限是語料量出來的：25 個公開專案最大是 33（MahApps 的
    /// MultiSelectionComboBox，11 個狀態 × 3 層），1024 留了三十倍的餘裕。</para>
    ///
    /// <para>⚠ **往「不知道」那邊錯，不是挑前幾個狀態評**：挑前幾個的話，後面那些狀態的 fail
    /// 會安靜地消失，而報告看起來是完整的。記成 unresolved 會進覆蓋率的分母，整個專案都是這種樣式時
    /// 由覆蓋率下限那道門變成 exit 3 —— 不另外加一個退出碼（退出碼表是凍結面）。</para></summary>
    TooManyStates,
}

/// <summary>XAML 裡以資源鍵 Key 用到的轉換器，與它的分析結果。</summary>
public sealed record ConverterUse(string Key, ConverterInfo Info);

/// <summary>一筆無法解析的配對「在哪裡、為什麼、卡在哪個值」。
/// 只有原因分類還不夠 —— 使用者知道「57 組找不到底色」,但不知道在哪幾個檔;
/// unknown-key 更是只要點名鍵就是免費的死引用/打字錯誤偵測器。</summary>
public sealed record UnresolvedSite(UnresolvedReason Reason, string File, int Line, string Value);

/// <summary>
/// VisualStateManager 的狀態把顏色換掉的一處（1.5）：哪個檔、哪一行、哪個狀態、怎麼換的、換的是哪個屬性、目標元素是誰。
///
/// 這是**明文的盲區**，不是找到的問題：狀態下那個元素長什麼樣只有執行期才畫得出來，
/// 照「不猜」的規矩不評。但 1.4 之前連**計數器都沒有**：第四輪外部實查測得數十處／專案等級，
/// 而報告裡一個字都沒有 —— 等於把工具的邊界藏起來（CLAUDE.md「已知盲區」第一條）。
///
/// <para><see cref="Kind"/> 兩種，刻意都收：
/// <c>animation</c> 是 Blend 時代的 WPF 方言（狀態 storyboard 裡的 <c>ColorAnimation</c>、
/// brush 的 <c>ObjectAnimationUsingKeyFrames</c>）；<c>setter</c> 是 WinUI／UWP 現在的寫法
/// （<c>&lt;VisualState.Setters&gt;&lt;Setter Target="Root.Background" …&gt;</c>）。
/// ⚠ 只收 animation 的話，WinUI 專案的狀態顏色全在 Setters 裡 → 計數器報 0 →
/// 「這個專案沒有這種盲區」是假的安心，正好是本工具最怕的那種謊報。</para>
///
/// ⚠ 刻意**不**併進 unresolved：unresolved 的語意是「看到一組配對、解不出顏色」，它進覆蓋率的分母、
/// 而覆蓋率是 exit 3 的那道門。狀態顏色不是一組解不出來的配對（基礎態照舊評得到），
/// 把它塞進分母會讓每個用 VSM 的專案覆蓋率無聲下降、有人直接變紅，而換到的資訊是零。
/// 所以它自己一個計數器 + 自己一份位置清單，不動任何既有數字。
/// </summary>
public sealed record StateColorSite(string File, int Line, string State, string Kind, string Property, string? Target);

public sealed class AuditResult
{
    public required PaletteDetection Detection { get; init; }
    public required int FileCount { get; init; }
    public required List<Finding> Findings { get; init; }
    public required int Pairs { get; init; }
    public required int Unresolved { get; init; }
    /// <summary>unresolved 的原因細目（總和 = Unresolved）—— 讓「漏了多少」變成「該修哪裡」。</summary>
    public required Dictionary<UnresolvedReason, int> UnresolvedBy { get; init; }
    /// <summary>逐筆的無法解析位置（file:line＋卡住的值）。</summary>
    public required List<UnresolvedSite> UnresolvedSites { get; init; }
    /// <summary>translucent-uncomposited 裡「半透明的一層、底下什麼都沒有」的那些（不含 Style 定義處的透明底）——
    /// rootBackground 救得回來，求救指引要算進去。</summary>
    internal int TranslucentOverNothing { get; init; }
    public required int Skipped { get; init; }
    /// <summary>死 setter 過濾排除的 Style 配對數（過濾不靜默）</summary>
    public required int DeadForeground { get; init; }
    /// <summary>停用態豁免數（IsEnabled=False 觸發；WCAG 1.4.3 豁免，放行憑據是條文不是啟發法）</summary>
    public required int DisabledExempt { get; init; }
    /// <summary>XAML 解析失敗的檔案（檔名: 錯誤）。解析失敗不能讓檔案靜默消失。</summary>
    public required List<string> ParseErrors { get; init; }
    /// <summary>
    /// 這次真的要走樹的 XAML 檔數（這次稽核的方言、沒被路徑篩選排掉；色盤檔也算，它們一樣走樹）與其中讀不進來的數目。
    ///
    /// <para>⚠ 剖析成功率那道門（exit 3，2.5）看的是這兩個數，不是 <see cref="ParseErrors"/> 的長度：那份清單還收了
    /// 色盤偵測時讀不到的檔（被鎖住的 <c>.cs</c> 之類），拿它當分子會把不是 XAML 的檔算進「XAML 讀不進來」。</para>
    ///
    /// <para>⚠ 讀不進來的檔不在 <see cref="Pairs"/> 也不在 <see cref="Unresolved"/> 裡（兩邊都沒有它），所以
    /// 覆蓋率那道門結構上看不到它 —— 實測 21 個檔 20 個壞，覆蓋率照樣 100%、exit 0「all pairs meet AA」。</para>
    /// </summary>
    public int XamlFilesWalked { get; init; }
    /// <inheritdoc cref="XamlFilesWalked"/>
    public int XamlFilesUnparsed { get; init; }
    /// <summary>讀得進來的 XAML 檔佔要走樹的 XAML 檔的百分比，四捨五入到一位；一個都沒有時是 100（沒有東西讀失敗 ——
    /// 「什麼都沒有」由 0 組配對那道門接住）。</summary>
    public double ParsedPercent => XamlFilesWalked == 0
        ? 100
        : Math.Round(100.0 * (XamlFilesWalked - XamlFilesUnparsed) / XamlFilesWalked, 1, MidpointRounding.AwayFromZero);
    /// <summary>
    /// 這次稽核的方言的名字（<see cref="DialectScope.AuditedName"/>：<c>WPF or WinUI/UWP</c> 或 <c>Avalonia</c>）。
    ///
    /// <para>⚠ 一定要進報告：少了這一格，一份 Avalonia 專案的報告跟一份 WPF 專案的報告長得一模一樣，
    /// 而使用者沒有任何線索知道工具是用哪一套語意讀他的檔（1.12 之前的那個 bug 正是這樣沒被發現的）。
    /// <see cref="NonWpfFiles"/> 說的是「沒看哪些」，這一格說的是「看的是什麼」—— 憲法第 2 條的兩面。</para>
    /// </summary>
    public string AuditedDialect { get; init; } = DialectScope.WpfGroup;
    /// <summary>不是這次稽核那個方言的 XAML（`檔名: 它的方言`）—— 沒有稽核。
    /// 跟 <see cref="ParseErrors"/> 同一個理由：檔案不能從報告裡靜默消失，而「沒看」與「看了沒問題」
    /// 不是同一件事。整份專案都是別的框架時配對數是 0，由 exit 3 那道門接住。</summary>
    public List<string> NonWpfFiles { get; init; } = new();
    /// <summary>ignore 註解壓掉的數量 —— 壓掉不進 findings，但一定要計數</summary>
    public int Suppressed { get; init; }
    /// <summary>壓掉的配對依「壓掉它的那個註解」的理由原文計數（總和 = <see cref="Suppressed"/>；requireReason 關掉、
    /// 沒寫理由的是空字串）。只給匿名統計分類用（<see cref="UsageStats.SuppressedBy"/> 只取第一個詞、對到固定的五個鍵）——
    /// 理由原文不進報告、也絕對不送出去。</summary>
    internal IReadOnlyDictionary<string, int> SuppressedReasons { get; init; } = new Dictionary<string, int>();
    /// <summary>沒附理由的 ignore（無效，不壓）—— 要警告</summary>
    public required List<string> InvalidIgnores { get; init; }
    /// <summary>--only 給了、但專案裡沒有任何 XAML 對得到的那幾個值（空 = 都對到了）。
    /// 空集合不是「都不報」而是輸入錯誤：路徑打錯會得到 0 筆 finding 與 exit 0，一個假通過。</summary>
    public IReadOnlyList<string> UnmatchedOnly { get; init; } = [];

    /// <summary>config 的 layout 宣告了、但這次稽核走過的元素沒有一個叫這個名字的（多半是拼錯或大小寫不對）——
    /// 宣告靜默失效，要點名（審查 1.0 B8）。不是錯誤：那個容器可能只是不在這次的掃描範圍裡。</summary>
    public IReadOnlyList<string> UnmatchedLayoutNames { get; init; } = [];
    /// <summary>經轉換器的候選色評出來的配對數（1.2，config 的 converters.constantBrushes；含壓掉的）。一個候選色一組 ——
    /// 跟觸發態一樣，每個狀態各算一組。沒打開是 0。</summary>
    public int ConverterPairs { get; init; }
    /// <summary>非文字對比評出來的配對數（1.4，config 的 nonText.uiComponents；含壓掉的、含在 Pairs 裡）。沒打開是 0。</summary>
    public int UiComponentPairs { get; init; }
    /// <summary>這次稽核拿來當顏色的轉換器（資源鍵 → 分析結果）：哪些是固定顏色、哪些不是、為什麼。沒打開是 null。</summary>
    public IReadOnlyList<ConverterUse>? ConvertersUsed { get; init; }
    /// <summary>VisualStateManager 的狀態把顏色換掉的位置（1.5）—— 明文的盲區，不評、只點名。
    /// 不進 <see cref="Pairs"/>／<see cref="Unresolved"/>／覆蓋率，見 <see cref="StateColorSite"/>。</summary>
    public IReadOnlyList<StateColorSite> StateColors { get; init; } = [];
    /// <summary>`Application` 或 `Window` 上宣告的 WPF `ThemeMode`（.NET 9+ 的內建 Fluent 主題）的值；
    /// 沒宣告是 null。只用在覆蓋率提示上 —— 見 <see cref="Report.CoverageHint"/>：
    /// 這種專案的色票在框架裡而不在 repo 裡，叫人去找第三方主題庫的 brush 鍵是找不到的。</summary>
    public string? ThemeMode { get; init; }
    /// <summary>這個專案引用到的第三方 WPF 主題函式庫（<see cref="ThemeLibraries"/> 的常數；可能不只一個）。
    /// 跟 <see cref="ThemeMode"/> 同一個用途：只用在覆蓋率提示上，讓它說得出「你用的是哪些、該設哪個鍵」。
    /// ⚠ 與補色票讀的是同一份（<c>PaletteDetection.Libraries</c>）—— 兩邊各自偵測會說出互相矛盾的話。</summary>
    public IReadOnlyList<string> ThemeLibraries { get; init; } = [];

    /// <summary>本次生效的設定（分級門檻等；預設值 = 沒有 config 檔）</summary>
    public ToolConfig Config { get; init; } = new();

    public int CountOf(Category c) => Findings.Count(f => f.Category == c);

    /// <summary>
    /// 覆蓋率：解析成功的配對佔「看到的配對總數」的比例（0~1）。
    ///
    /// 「0 組配對就 exit 1」一直是不可設定的預設，理由是「空掃綠燈就是謊報健康」。
    /// 但那條線是二元的 —— 八個公開專案實測發現三個在 0.2% / 1.7% / 10.2% 的
    /// 覆蓋率下照樣亮綠燈（HandyControl 342 個檔只看懂 7 組，然後說「通過」）。
    /// 「幾乎什麼都沒看」和「看過了都沒問題」在退出碼上分不出來，等於同一種謊報。
    /// </summary>
    public double Coverage => Pairs + Unresolved == 0 ? 0 : (double)Pairs / (Pairs + Unresolved);

    /// <summary>覆蓋率百分比，四捨五入到一位（.5 進位）—— console、JSON、Markdown 印的與覆蓋率下限比的都是這一個值。</summary>
    public double CoveragePercent => Math.Round(Coverage * 100, 1, MidpointRounding.AwayFromZero);
}
