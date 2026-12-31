namespace XamlContrast.Core;

/// <summary>
/// <c>--rules</c>（1.12）印的規則目錄。四件套對齊：四支都能一行問出「你到底在檢查什麼」。
///
/// 做成旗標而不是子指令，是因為裸的 <c>rules</c> 關鍵字會跟專案裡同名的資料夾撞
/// （第一個位置參數是掃描根），而且命令列語法是 1.x 的凍結面 —— 加關鍵字要升 major。
///
/// ⚠ 這份目錄的三段對應三件不同的事，不能併成一張表：
///   1. 判定（category）：這一組的對比夠不夠。只有一條規則，就是對比率。
///   2. 對稱（symmetry）：同一個問題換主題救不救得回來。**它不是「刻意低對比」的證據** ——
///      兩邊一樣糟就只是兩邊都糟（2026-07-30 在一個未發行 App 與 Kindling 上實證的那個缺陷）。
///   3. 看不到的原因（unresolved）：工具沒評到這一組，以及還有不有救。
///      憲法第 2 條 ——「工具沒看到」與「看到了沒問題」必須分得開，所以這一段的篇幅
///      跟前兩段一樣長，不是附註。
///
/// ⚠ 每一行的 slug 都是**對外名稱**（JSON、SARIF、baseline 鍵、CI 腳本在 match 它），
///   所以這裡只能引用 <see cref="Report"/> 的那幾個標籤函式，不能自己寫字串 ——
///   抄一份就會在某一次改名之後靜靜地跟報告對不上。<c>RulesTests</c> 釘著這件事。
/// </summary>
public static class Rules
{
    /// <summary>
    /// 一行的說明。長篇散文在 README 的表裡（故意不抄進來：兩份會漂）。
    /// ⚠ 中文寫在英文旁邊 —— 新增一個原因時兩種語言的位置都在眼前，漂不開。
    /// </summary>
    public static string Explain(UnresolvedReason r, Lang lang) => r switch
    {
        UnresolvedReason.NoAncestorBackground => lang.T(
            "nothing up the tree declares a background; often a theme library supplies the window background",
            "樹上沒有任何一層宣告背景；通常是主題函式庫給了視窗的底"),
        UnresolvedReason.BoundOrGradient => lang.T(
            "the colour comes from a binding, a gradient or an image brush: only knowable at runtime",
            "顏色來自 Binding、漸層或圖片筆刷：只有執行期才知道"),
        UnresolvedReason.UnknownPaletteKey => lang.T(
            "the resource key is not in the detected palette: a typo, or palette detection missed a file",
            "那個資源鍵不在偵測到的色盤裡：打字錯誤，或色盤偵測漏了某個檔"),
        UnresolvedReason.TranslucentUncomposited => lang.T(
            "a translucent background with nothing underneath to composite against",
            "半透明的底，而它下面沒有東西可以合成"),
        UnresolvedReason.SameBrushPair => lang.T(
            "a style sets Foreground and Background to the same brush: the template paints one of them faded",
            "某個樣式把 Foreground 與 Background 設成同一個筆刷：模板會把其中一個畫淡"),
        UnresolvedReason.OverSiblingContent => lang.T(
            "the text sits on a sibling image or media element: the real backdrop is a picture",
            "文字疊在兄弟的圖片或媒體元素上：真正的底是一張圖"),
        UnresolvedReason.InStyleTemplate => lang.T(
            "a text element with its own Foreground inside a style's Template setter",
            "樣式的 Template setter 裡，一個自己帶 Foreground 的文字元素"),
        UnresolvedReason.UnknownStyleKey => lang.T(
            "the element's style is defined in only one theme's dictionary, so the tool cannot follow it",
            "那個元素的樣式只在一個主題的字典裡有定義，所以工具追不下去"),
        UnresolvedReason.TemplatePainted => lang.T(
            "the text sits on a layer inside the control's template whose colour is not knowable statically",
            "文字疊在控制項模板裡的某一層上，而那一層的顏色靜態算不出來"),
        UnresolvedReason.InheritedForeground => lang.T(
            "the element has its own style and nothing in that chain sets Foreground: WPF inherits it",
            "那個元素有自己的樣式，而整條鏈上沒有人設 Foreground：WPF 是繼承來的"),
        UnresolvedReason.ContentStyleTrigger => lang.T(
            "the implicit style that paints this string has a trigger that changes the text colour",
            "畫這一句的隱含樣式上有一個觸發器會換掉字色"),
        UnresolvedReason.BoundContent => lang.T(
            "the host's content is a markup extension, so the tool cannot tell a string from a subtree",
            "宿主的內容是 markup extension，所以工具分不出那是一句字串還是一整棵子樹"),
        UnresolvedReason.AvaloniaSelector => lang.T(
            "an Avalonia selector style may paint this layer, but not which value: the selector cannot be read, several disagree, or it paints inside a template",
            "Avalonia 的選擇器樣式可能畫了這一層，但畫成什麼算不出來：選擇器讀不懂、好幾條的值不一致，或者它畫在模板裡面"),
        UnresolvedReason.TooManyStates => lang.T(
            "the style has more trigger states (times template layers) than the tool grades for one element (1024); real projects stay under 40",
            "這個樣式的觸發狀態（乘上模板層數）超過工具對一個元素評分的上限（1024）；真實專案都在 40 以下"),
        // ⚠ 這裡**刻意回空字串**，不是回一句通用的話。2026-12-10 修掉的那個缺陷就是
        //   `avalonia-selector`（#82 加的）落到這個 arm，於是目錄對它印了 `bound-content`
        //   的句子 —— 一句看起來很合理、但講的是另一回事的說明。空字串會讓
        //   `Every_unresolved_reason_is_in_the_catalogue` 立刻紅。
        _ => "",
    };

    /// <summary>
    /// 還有不有救。使用者要知道的不是「漏了 1373 組」，是「其中 1295 組只要宣告一個背景色就解得開」。
    /// ⚠ 這個分類只說「補得補不起來」，不說「嚴不嚴重」—— 硬邊界不是比較不重要，
    ///   是這台工具的靜態分析到此為止，要靠第二個入口（實際跑起來的畫面）才看得到。
    /// </summary>
    public static bool IsRemediable(UnresolvedReason r) => r is
        UnresolvedReason.NoAncestorBackground or
        UnresolvedReason.UnknownPaletteKey or
        UnresolvedReason.UnknownStyleKey or
        UnresolvedReason.TranslucentUncomposited;

    /// <summary>
    /// ⚠ 一段散文寫成**一個** <c>Lang.T</c>，裡面用 <c>\n</c> 自己斷行 —— 中文是雙寬字，
    /// 折點跟英文不一樣，一行一個 <c>T</c> 的話每一行都是半句話，翻出來會散掉。
    /// ⚠ 用 <c>"\n"</c> 跳脫，不要用 raw string literal：CRLF 的工作區會讓它的內容在本機
    /// 與 CI 上不一樣（PolyMigrate 踩過）。
    /// ⚠ 對齊的那幾欄（slug、<c>[fix]</c>／<c>[hard]</c>、框架名、退出碼、<c>XC0001</c>）**刻意不翻**：
    /// 那些是對外名稱，JSON、SARIF、baseline 鍵與 CI 腳本 match 的就是它們。
    /// ⚠ 左欄補到幾欄寬，兩種語言各自算過（中文一個字佔兩欄），不是同一個補法。
    /// ⚠ 這份目錄**不走 <see cref="Zh"/> 的樣式表**。那張表的前提是「報告裡大半的句子只在某個
    /// 計數器非零時才印，要掃原始碼才問得到」，而目錄每一次都整份印出來 —— 並排寫才對，
    /// 而且跟 XamlA11y、XamlKeys 的目錄同一個寫法（四支要站在同一個位子）。
    /// </summary>
    public static void Print(TextWriter o, ToolConfig.ThresholdSection t, Lang lang)
    {
        void Para(string text, string indent = "  ")
        {
            foreach (var line in text.Split('\n')) o.WriteLine(line.Length == 0 ? "" : indent + line);
        }
        void Head(string title) { o.WriteLine($"── {title} ──"); }

        Para(lang.T(
            "xamlcontrast checks one thing: the contrast ratio between a text colour and the\n"
            + "background behind it, in every theme the project has. Passing is not a claim of\n"
            + "WCAG conformance: https://github.com/HSU-YU-MING/cornhsu-xamlcontrast",
            "xamlcontrast 只檢查一件事：一個字色與它背後那個底之間的對比率 —— 專案有幾個主題就\n"
            + "各算一次。通過不等於宣稱符合 WCAG：\n"
            + "https://github.com/HSU-YU-MING/cornhsu-xamlcontrast"), indent: "");
        o.WriteLine();

        Head(lang.T("thresholds", "門檻"));
        // ⚠ WCAG 的條號只能掛在**沒有被改過**的門檻上。設定檔把 normalText 調到 7.0 之後
        //   還印「WCAG 1.4.3 (AA)」，是幫使用者宣告一個這次根本沒在量的標準 —— 7.0 是 AAA，
        //   而調低的那一種更糟：報告會掛著 AA 的名字，實際上比 AA 鬆。
        var wcag = t.IsDefault;
        var aa = wcag ? "        WCAG 1.4.3 (AA)" : "";
        Para(lang.T(
            $"normal text        {t.NormalText:0.0}:1{aa}\n"
            + $"large text         {t.LargeText:0.0}:1        18pt, or 14pt bold\n"
            + "decorative         unbounded     xamlcontrast-ignore, or a decorative element\n"
            + $"fail below         {t.FailFactor:0.00}x the threshold; between that and the threshold is a warning",
            $"一般文字           {t.NormalText:0.0}:1{aa}\n"
            + $"大字級             {t.LargeText:0.0}:1        18pt，或 14pt 粗體\n"
            + "裝飾性             不設上限     xamlcontrast-ignore，或一個裝飾性的元素\n"
            + $"低於門檻           門檻的 {t.FailFactor:0.00} 倍以下；介於它與門檻之間算 warn"));
        if (!wcag)
        {
            o.WriteLine();
            Para(lang.T(
                "⚠ the config file changed these, so they are NOT the WCAG 1.4.3 (AA) thresholds\n"
                + "  (4.5:1 and 3.0:1, fail below 0.67x). A report from this config is not an AA result.",
                "⚠ 設定檔改過這些，所以它們**不是** WCAG 1.4.3 (AA) 的門檻\n"
                + "  （4.5:1 與 3.0:1，低於 0.67 倍算 fail）。用這份設定跑出來的報告不是一個 AA 的結果。"));
        }
        o.WriteLine();

        Head(lang.T("category: is this pair's contrast enough", "判定（category）：這一組的對比夠不夠"));
        foreach (var (c, why) in new[]
                 {
                     (Category.Fail, lang.T("below the fail threshold; this is what the gate stops",
                         "低於 fail 門檻；這是 gate 會擋的那一種")),
                     (Category.Warn, lang.T("between the fail threshold and the full one",
                         "介於 fail 門檻與完整門檻之間")),
                     (Category.Ok, lang.T("at or above the threshold", "達到或超過門檻")),
                     (Category.Decorative, lang.T("no threshold applies", "沒有門檻適用")),
                 })
            o.WriteLine($"  {Report.CategoryLabel(c),-18} {why}");
        o.WriteLine();

        Head(lang.T("symmetry: would switching theme fix it", "對稱（symmetry）：換主題救不救得回來"));
        Para(lang.T(
            "⚠ NOT evidence of intent. Both themes being equally bad just means both are bad.",
            "⚠ 這**不是**設計意圖的證據。兩個主題一樣糟，就只是兩邊都糟。"));
        foreach (var (s, why) in new[]
                 {
                     (Symmetry.BothLow, lang.T("the swatches themselves are too close; no theme saves it",
                         "色票本身就太接近了，換哪個主題都救不了")),
                     (Symmetry.DarkFails, lang.T("the light theme holds up and the dark one does not",
                         "淺色主題撐得住，深色撐不住")),
                     (Symmetry.LightFails, lang.T("the dark theme holds up and the light one does not",
                         "深色主題撐得住，淺色撐不住")),
                     (Symmetry.SingleTheme, lang.T("the project has only one theme, or this pair exists in only one",
                         "專案只有一個主題，或這一組配對只存在於其中一個")),
                     (Symmetry.NotApplicable, lang.T("the pair passed, so there is nothing to rescue",
                         "這一組過了，沒有什麼要救的")),
                 })
            o.WriteLine($"  {Report.SymmetryLabel(s),-18} {why}");
        o.WriteLine();

        Head(lang.T("unresolved: pairs the tool did NOT grade", "未解析（unresolved）：工具**沒有**評分的那些"));
        Para(lang.T(
            "Not graded is not the same as fine. A run whose coverage falls below\n"
            + "--min-coverage exits 3: a pass over a fraction of the project is not a pass.\n"
            + "[fix] can be resolved in the project; [hard] is where static analysis stops.",
            "**沒有評分不等於沒問題。** 覆蓋率低於 --min-coverage 的那一跑是 exit 3：\n"
            + "在專案的一小部分上「通過」不算通過。\n"
            + "[fix] 是在專案裡補得起來的；[hard] 是靜態分析到此為止。"));
        foreach (UnresolvedReason r in Enum.GetValues<UnresolvedReason>())
            o.WriteLine($"  {Report.ReasonLabel(r),-26} {(IsRemediable(r) ? "[fix] " : "[hard]")} {Explain(r, lang)}");
        o.WriteLine();

        Head(lang.T("frameworks", "框架"));
        // ⚠ 左欄補到 28 欄寬。中文一個字佔兩欄，所以空白數不一樣：
        //   「讀取」4 欄、「找到、點名、不稽核」18 欄 —— 兩種語言各自算過
        Para(lang.T(
            "reads                       WPF, WinUI/UWP, Avalonia, .NET MAUI\n"
            + "found, named, not audited   Xamarin.Forms",
            "讀取                        WPF, WinUI/UWP, Avalonia, .NET MAUI\n"
            + "找到、點名、不稽核          Xamarin.Forms"));
        Para(lang.T(
            "Both .xaml and .axaml are scanned. .axaml is Avalonia's own extension, and a tool that\n"
            + "never looks at it reports 'files 0' for an Avalonia project — which reads exactly like\n"
            + "'you pointed me at the wrong folder'.",
            ".xaml 與 .axaml 都會掃。.axaml 是 Avalonia 自己的副檔名，而一支從來不看它的工具\n"
            + "會對一個 Avalonia 專案回報「files 0」—— 那句話跟「你把資料夾指錯了」長得一模一樣。"));
        o.WriteLine();
        Para(lang.T(
            "ONE dialect is audited per run, and the report says which. The dialect with more files\n"
            + "wins; a tie goes to WPF. Files in another dialect are listed one by one, so 'not\n"
            + "audited' never looks like 'audited and fine'. Declare it with \"dialect\": \"wpf\",\n"
            + "\"avalonia\" or \"maui\" in the config file when a mixed project guesses wrong.",
            "一跑只稽核**一種**方言，而報告會說是哪一種。檔案多的那一種贏；平手歸 WPF。\n"
            + "別的方言的檔會逐一列出來，所以「沒有稽核」永遠不會長得像「稽核過而且沒問題」。\n"
            + "混合專案猜錯的時候，在設定檔寫 \"dialect\": \"wpf\"、\"avalonia\" 或 \"maui\" 明講。"));
        o.WriteLine();
        Para(lang.T(
            "The contrast maths itself is framework-independent, so a hex colour would compute the\n"
            + "same anywhere. What is not portable is everything around it: Avalonia's selector styles\n"
            + "and ControlTheme are another system, and a run that quietly used WPF's would get those\n"
            + "positions wrong with nothing to tell you so. That is why one run audits one dialect.",
            "對比的算法本身不分框架，所以一個十六進位色碼在哪裡算都一樣。不能移植的是它周圍的\n"
            + "一切：Avalonia 的選擇器樣式與 ControlTheme 是另一套，而一跑默默用了 WPF 那一套的話，\n"
            + "那些位置會算錯，而且沒有任何東西會告訴你。這就是「一跑只稽核一種方言」的理由。"));
        o.WriteLine();
        Para(lang.T(
            "Avalonia: <Style Selector=\"...\"> is read, including ^ nesting, classes and ControlTheme.\n"
            + "Where the painted value cannot be determined — selectors disagree, the selector cannot be\n"
            + "read, it paints inside a template, or the ControlTheme is reached by name and not by type —\n"
            + "the pair is reported unresolved instead of graded, and is NEVER attributed to an ancestor's\n"
            + "background: that yields a confident ratio for a colour no one ever sees. Pseudo-classes\n"
            + "(:pointerover) are deliberately not unknowns — they are states, not the base appearance.\n"
            + "Expect low coverage on an Avalonia control library; that is the same shape as a WPF control\n"
            + "library (MahApps resolves 3.9%), not a failure. Avalonia's built-in Fluent and Simple\n"
            + "palettes are deliberately NOT bundled: measured key by key against six Avalonia projects,\n"
            + "such a table would supply 2 keys across all five third-party ones, and the key blocking the\n"
            + "most positions resolves to SystemAccentColor, which the OS supplies and the themes never\n"
            + "define. Keys only those themes define read as unknown-palette-key.",
            "Avalonia：<Style Selector=\"…\"> 讀得到，含 ^ 嵌套、Classes 與 ControlTheme。\n"
            + "畫上去的那個值算不出來的時候 —— 兩條選擇器不一致、選擇器讀不懂、它畫在模板裡面，\n"
            + "或者那個 ControlTheme 是靠名字而不是靠型別被引用到 —— 那一組配對記成未解析、不評分，\n"
            + "而且**絕對不會**算到祖先的底上：那樣會對一個沒有人看得到的顏色給出一個很篤定的比值。\n"
            + "偽類（:pointerover）刻意不算成不可知 —— 它們是狀態，不是基礎外觀。\n"
            + "Avalonia 的控制項函式庫覆蓋率低是正常的，跟 WPF 的控制項函式庫同一個形狀\n"
            + "（MahApps 解得開 3.9%），不是失敗。Avalonia 內建的 Fluent 與 Simple 色票表\n"
            + "**刻意不收**：拿它們的鍵跟六個 Avalonia 專案逐一對過，那張表對五個第三方專案合計\n"
            + "只補得到 2 個鍵，而阻擋最多位置的那個鍵指向 SystemAccentColor —— 那是作業系統給的，\n"
            + "主題檔從頭到尾沒有定義它。只有那些主題定義的鍵會記成 unknown-palette-key。"));
        o.WriteLine();
        Para(lang.T(
            ".NET MAUI: {AppThemeBinding} resolves per theme (Dark or Light, else Default); a side with\n"
            + "neither is the platform default and is unresolved, never borrowed from the other theme.\n"
            + "TextColor and BackgroundColor are the text and backdrop; a Background brush beats\n"
            + "BackgroundColor, and a page's BackgroundImageSource makes the backdrop a picture\n"
            + "(unresolved). A visual state's Normal colour beats the element's own value, except the\n"
            + "Normal state an implicit style declares itself (dotnet/maui#18103). An app that sets\n"
            + "UserAppTheme to one literal theme is graded in that theme only. Styles are scoped per\n"
            + "Application. Platform defaults differ per platform and are never filled in.",
            ".NET MAUI：{AppThemeBinding} 依主題各解一次（Dark 或 Light，沒寫就用 Default）；\n"
            + "兩個都沒寫的那一側是平台預設，記成未解析，不會拿另一個主題的值去填。\n"
            + "TextColor 與 BackgroundColor 就是字色與底色；Background 筆刷贏過 BackgroundColor，\n"
            + "頁面的 BackgroundImageSource 讓底變成一張圖（未解析）。視覺狀態 Normal 的顏色贏過\n"
            + "元素自己寫的值，例外是隱含樣式自己宣告的 Normal（dotnet/maui#18103）。程式碼裡把\n"
            + "UserAppTheme 寫死成某一個主題的 App 只評那一個主題。樣式以 Application 為範圍。\n"
            + "平台預設各平台不同，一律不補。"));
        o.WriteLine();

        Head(lang.T("exit codes", "退出碼"));
        Para(lang.T(
            "0 pass   1 findings at or above --fail-on   2 usage, config or input error\n"
            + "3 result not trustworthy (no pairs at all, a degraded palette under --strict-palette,\n"
            + "  coverage below --min-coverage, or fewer than --min-coverage % of the XAML files parsed)",
            "0 通過   1 有達到 --fail-on 的發現   2 用法、設定或輸入檔錯誤\n"
            + "3 結果不能信（一組配對都沒有、--strict-palette 下色盤退化、覆蓋率低於 --min-coverage，\n"
            + "  或讀得進來的 XAML 檔不到 --min-coverage %）"));
        o.WriteLine();
        Para(lang.T(
            "With --msbuild: XC0001 error (gated), XC0002 warning (not gated), XC0003 error (not trustworthy).",
            "加 --msbuild：XC0001 error（會擋）、XC0002 warning（不擋）、XC0003 error（結果不能信）。"), indent: "");
    }
}
