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
///      兩邊一樣糟就只是兩邊都糟（2026-07-30 在 CelFlow 與 Kindling 上實證的那個缺陷）。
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
    /// <summary>一行的說明。長篇散文在 README 的表裡（故意不抄進來：兩份會漂）。</summary>
    public static string Explain(UnresolvedReason r) => r switch
    {
        UnresolvedReason.NoAncestorBackground =>
            "nothing up the tree declares a background; often a theme library supplies the window background",
        UnresolvedReason.BoundOrGradient =>
            "the colour comes from a binding, a gradient or an image brush: only knowable at runtime",
        UnresolvedReason.UnknownPaletteKey =>
            "the resource key is not in the detected palette: a typo, or palette detection missed a file",
        UnresolvedReason.TranslucentUncomposited =>
            "a translucent background with nothing underneath to composite against",
        UnresolvedReason.SameBrushPair =>
            "a style sets Foreground and Background to the same brush: the template paints one of them faded",
        UnresolvedReason.OverSiblingContent =>
            "the text sits on a sibling image or media element: the real backdrop is a picture",
        UnresolvedReason.InStyleTemplate =>
            "a text element with its own Foreground inside a style's Template setter",
        UnresolvedReason.UnknownStyleKey =>
            "the element's style is defined in only one theme's dictionary, so the tool cannot follow it",
        UnresolvedReason.TemplatePainted =>
            "the text sits on a layer inside the control's template whose colour is not knowable statically",
        UnresolvedReason.InheritedForeground =>
            "the element has its own style and nothing in that chain sets Foreground: WPF inherits it",
        UnresolvedReason.ContentStyleTrigger =>
            "the implicit style that paints this string has a trigger that changes the text colour",
        _ => "the host's content is a markup extension, so the tool cannot tell a string from a subtree",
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

    public static void Print(TextWriter o, ToolConfig.ThresholdSection t)
    {
        o.WriteLine("xamlcontrast checks one thing: the contrast ratio between a text colour and the");
        o.WriteLine("background behind it, in every theme the project has. Passing is not a claim of");
        o.WriteLine("WCAG conformance: https://github.com/HSU-YU-MING/cornhsu-xamlcontrast");
        o.WriteLine();

        o.WriteLine("── thresholds ──");
        // ⚠ WCAG 的條號只能掛在**沒有被改過**的門檻上。設定檔把 normalText 調到 7.0 之後
        //   還印「WCAG 1.4.3 (AA)」，是幫使用者宣告一個這次根本沒在量的標準 —— 7.0 是 AAA，
        //   而調低的那一種更糟：報告會掛著 AA 的名字，實際上比 AA 鬆。
        var wcag = t.IsDefault;
        o.WriteLine($"  normal text        {t.NormalText:0.0}:1{(wcag ? "        WCAG 1.4.3 (AA)" : "")}");
        o.WriteLine($"  large text         {t.LargeText:0.0}:1        18pt, or 14pt bold");
        o.WriteLine("  decorative         unbounded     xamlcontrast-ignore, or a decorative element");
        o.WriteLine($"  fail below         {t.FailFactor:0.00}x the threshold; between that and the threshold is a warning");
        if (!wcag)
        {
            o.WriteLine();
            o.WriteLine("  ⚠ the config file changed these, so they are NOT the WCAG 1.4.3 (AA) thresholds");
            o.WriteLine("    (4.5:1 and 3.0:1, fail below 0.67x). A report from this config is not an AA result.");
        }
        o.WriteLine();

        o.WriteLine("── category: is this pair's contrast enough ──");
        foreach (var (c, why) in new[]
                 {
                     (Category.Fail, "below the fail threshold; this is what the gate stops"),
                     (Category.Warn, "between the fail threshold and the full one"),
                     (Category.Ok, "at or above the threshold"),
                     (Category.Decorative, "no threshold applies"),
                 })
            o.WriteLine($"  {Report.CategoryLabel(c),-18} {why}");
        o.WriteLine();

        o.WriteLine("── symmetry: would switching theme fix it ──");
        o.WriteLine("  ⚠ NOT evidence of intent. Both themes being equally bad just means both are bad.");
        foreach (var (s, why) in new[]
                 {
                     (Symmetry.BothLow, "the swatches themselves are too close; no theme saves it"),
                     (Symmetry.DarkFails, "the light theme holds up and the dark one does not"),
                     (Symmetry.LightFails, "the dark theme holds up and the light one does not"),
                     (Symmetry.SingleTheme, "the project has only one theme, or this pair exists in only one"),
                     (Symmetry.NotApplicable, "the pair passed, so there is nothing to rescue"),
                 })
            o.WriteLine($"  {Report.SymmetryLabel(s),-18} {why}");
        o.WriteLine();

        o.WriteLine("── unresolved: pairs the tool did NOT grade ──");
        o.WriteLine("  Not graded is not the same as fine. A run whose coverage falls below");
        o.WriteLine("  --min-coverage exits 3: a pass over a fraction of the project is not a pass.");
        o.WriteLine("  [fix] can be resolved in the project; [hard] is where static analysis stops.");
        foreach (UnresolvedReason r in Enum.GetValues<UnresolvedReason>())
            o.WriteLine($"  {Report.ReasonLabel(r),-26} {(IsRemediable(r) ? "[fix] " : "[hard]")} {Explain(r)}");
        o.WriteLine();

        o.WriteLine("── frameworks ──");
        o.WriteLine("  reads                       WPF, WinUI/UWP, Avalonia");
        o.WriteLine("  found, named, not audited   .NET MAUI, Xamarin.Forms");
        o.WriteLine("  Both .xaml and .axaml are scanned. .axaml is Avalonia's own extension, and a tool that");
        o.WriteLine("  never looks at it reports 'files 0' for an Avalonia project — which reads exactly like");
        o.WriteLine("  'you pointed me at the wrong folder'.");
        o.WriteLine();
        o.WriteLine("  ONE dialect is audited per run, and the report says which. The dialect with more files");
        o.WriteLine("  wins; a tie goes to WPF. Files in another dialect are listed one by one, so 'not");
        o.WriteLine("  audited' never looks like 'audited and fine'. Declare it with \"dialect\": \"wpf\" or");
        o.WriteLine("  \"avalonia\" in the config file when a mixed project guesses wrong.");
        o.WriteLine();
        o.WriteLine("  The contrast maths itself is framework-independent, so a hex colour would compute the");
        o.WriteLine("  same anywhere. What is not portable is everything around it: Avalonia's selector styles");
        o.WriteLine("  and ControlTheme are another system, and a run that quietly used WPF's would get those");
        o.WriteLine("  positions wrong with nothing to tell you so. That is why one run audits one dialect.");
        o.WriteLine();
        o.WriteLine("  Avalonia: <Style Selector=\"...\"> is read, including ^ nesting, classes and ControlTheme.");
        o.WriteLine("  Where the painted value cannot be determined — selectors disagree, the selector cannot be");
        o.WriteLine("  read, it paints inside a template, or the ControlTheme is reached by name and not by type —");
        o.WriteLine("  the pair is reported unresolved instead of graded, and is NEVER attributed to an ancestor's");
        o.WriteLine("  background: that yields a confident ratio for a colour no one ever sees. Pseudo-classes");
        o.WriteLine("  (:pointerover) are deliberately not unknowns — they are states, not the base appearance.");
        o.WriteLine("  Expect low coverage on an Avalonia control library; that is the same shape as a WPF control");
        o.WriteLine("  library (MahApps resolves 3.9%), not a failure. Avalonia's built-in Fluent and Simple");
        o.WriteLine("  palettes are deliberately NOT bundled: measured key by key against six Avalonia projects,");
        o.WriteLine("  such a table would supply 2 keys across all five third-party ones, and the key blocking the");
        o.WriteLine("  most positions resolves to SystemAccentColor, which the OS supplies and the themes never");
        o.WriteLine("  define. Keys only those themes define read as unknown-palette-key.");
        o.WriteLine("  .NET MAUI needs AppThemeBinding first — a different mechanism from ThemeDictionaries —");
        o.WriteLine("  before dark and light even mean anything there.");
        o.WriteLine();
        o.WriteLine("── exit codes ──");
        o.WriteLine("  0 pass   1 findings at or above --fail-on   2 usage, config or input error");
        o.WriteLine("  3 result not trustworthy (no pairs at all, or coverage below --min-coverage)");
        o.WriteLine();
        o.WriteLine("With --msbuild: XC0001 error (gated), XC0002 warning (not gated), XC0003 error (not trustworthy).");
    }
}
