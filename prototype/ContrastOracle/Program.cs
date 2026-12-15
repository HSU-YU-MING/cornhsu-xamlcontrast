// 拿真的 WPF 視窗畫出來的像素，對照靜態解析出來的那一對顏色。
//
// 為什麼要有這一支（2026-12-15，四件套工作清單第 7 項）：
// 這支工具唯一的 Fail 級判定是 `fail`（對比不足），而它靠兩件事 ——
//   1. WCAG 的算術：`WcagTests` 釘著 21.0、1.0 與邊界的 4.54，**有真值**
//   2. **「這個元素最後用到哪兩個顏色」：沒有任何東西撐著**
// 第 2 件才是這支工具真正在做的事（樣式鏈、隱含樣式、BasedOn、觸發器、繼承、模板分層
// 一路推出來的那一對顏色），而在這之前它只有自己的單元測試 —— 測的是工具自己的邏輯。
//
// ⚠ 量測入口（--screen）當不了它的真值，這件事查過了：共用格式的 colourMeasurement 只有兩個
//   十六進位色、**沒有比值**，所以沒有第二個答案可以對帳；而畫出來的顏色跟宣告的顏色本來就
//   會不一樣（不透明度、觸發器、主題），拿去對會製造假紅燈。詳見四件套工作清單第 4 項。
//   所以真值只能從這裡來：**同一份 XAML，載進真的 WPF 視窗，讀畫出來的像素。**
//
// 怎麼比（一案一組配對，所以不必把 id 接回 x:Name）：
//   1. 把案例的 XAML 寫成一個暫存專案，跑真的 Auditor → 拿它解析出來的 fg/bg
//   2. 同一份 XAML 載進真的 WPF 視窗、顯示、算版面、讀像素
//   3. 兩邊都給得出一對顏色的時候 **必須一致**；靜態說不知道 = 漏看（算 unknown，不是錯）
//
// ⚠ 判準刻意是「兩邊都有答案才比」。靜態不宣稱知道的那些是憲法第 2 條容忍的「工具沒看到」，
//   而這支工具唯一不容忍的方向是**宣稱知道而且說錯**。
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using XamlContrast.Core;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var only = args.FirstOrDefault(a => !a.StartsWith('-'));
        return Resolve.Run(only);
    }
}

internal static class Resolve
{
    private const string Ns =
        "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
        "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    /// <summary>一個案例。<paramref name="Body"/> 放進 Window 裡，<paramref name="Resources"/> 放進
    /// <c>&lt;Window.Resources&gt;</c>。要量的那個文字元素一律叫 <c>t</c>。</summary>
    /// <param name="Why">這個案例在逼哪一條解析路徑 —— 紅的時候要看得出來是哪一塊壞了。</param>
    /// <param name="KnownGap">
    /// 非 null = **已知而且刻意**的盲區，理由寫在這裡。靜態說不知道是預期中的。
    ///
    /// ⚠ 這一格存在的理由是反過來的：沒有它的話「解析得好好的那一條哪天退化成不知道」
    /// 會印成 <c>-- static says it does not know</c>，看起來跟盲區一模一樣 —— 而那是**退化**。
    /// 所以 KnownGap 是 null 的案例一旦變成不知道，這支程式算它是錯的。
    /// 憲法第 2 條（「沒看到」與「看了沒問題」要分得開）對 oracle 自己也成立。
    /// </param>
    private sealed record Case(string Name, string Why, string Body, string Resources = "", string? KnownGap = null);

    /// <summary>
    /// ⚠ 字級刻意很大而且粗體：glyph 的核心要有**整個像素被字色填滿**，不然讀到的全是反鋸齒
    /// 的混色，而那會讓每一案都差幾階。96 級粗體實測核心是乾淨的。
    /// </summary>
    private const string T = "FontSize=\"96\" FontWeight=\"Bold\" Text=\"MMMM\"";

    private static Case[] Cases() =>
    [
        new("direct", "元素自己寫 Foreground／Background —— 最基本的一條，它錯的話底下全部不用看",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T} Foreground=\"#000000\"/></Border>"),

        new("inherited", "字色從祖先繼承下來（元素自己沒寫）",
            $"<Border Background=\"#FFFFFF\" TextElement.Foreground=\"#1A1A1A\">" +
            $"<TextBlock x:Name=\"t\" {T}/></Border>",
            KnownGap: "1.10 明文盲區：字色純粹靠繼承、而且元素連自己的樣式都沒有的那一類還沒計。"
                + " 實跑確認這一案是 0 配對、0 unresolved、0 skipped —— 整個元素從報告裡消失，"
                + "連計數器都沒提它。要評得出來得先有繼承模型（ROADMAP）。"),

        new("ancestor-bg", "底來自更外面那一層，中間那層沒有底",
            $"<Border Background=\"#FFFFFF\"><Grid><TextBlock x:Name=\"t\" {T} Foreground=\"#333333\"/></Grid></Border>"),

        new("implicit-style", "隱含樣式給字色（1.5 那一整段的核心路徑）",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T}/></Border>",
            "<Style TargetType=\"TextBlock\"><Setter Property=\"Foreground\" Value=\"#2E2E2E\"/></Style>"),

        new("implicit-beaten-by-local", "元素自己寫的值贏過隱含樣式 —— 弄反的話報告會指著一個畫不上去的顏色",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T} Foreground=\"#111111\"/></Border>",
            "<Style TargetType=\"TextBlock\"><Setter Property=\"Foreground\" Value=\"#CCCCCC\"/></Style>"),

        new("basedon", "BasedOn 鏈：基底給字色、衍生只加別的屬性",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T} Style=\"{{StaticResource D}}\"/></Border>",
            "<Style x:Key=\"B\" TargetType=\"TextBlock\">" +
            "<Setter Property=\"Foreground\" Value=\"#262626\"/></Style>" +
            "<Style x:Key=\"D\" TargetType=\"TextBlock\" BasedOn=\"{StaticResource B}\">" +
            "<Setter Property=\"Margin\" Value=\"4\"/></Style>"),

        new("basedon-override", "衍生樣式蓋掉基底的字色",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T} Style=\"{{StaticResource D}}\"/></Border>",
            "<Style x:Key=\"B\" TargetType=\"TextBlock\">" +
            "<Setter Property=\"Foreground\" Value=\"#CCCCCC\"/></Style>" +
            "<Style x:Key=\"D\" TargetType=\"TextBlock\" BasedOn=\"{StaticResource B}\">" +
            "<Setter Property=\"Foreground\" Value=\"#1C1C1C\"/></Style>"),

        new("brush-resource", "字色與底都走 StaticResource 的 brush",
            $"<Border Background=\"{{StaticResource Bg}}\">" +
            $"<TextBlock x:Name=\"t\" {T} Foreground=\"{{StaticResource Fg}}\"/></Border>",
            "<SolidColorBrush x:Key=\"Fg\" Color=\"#202020\"/>" +
            "<SolidColorBrush x:Key=\"Bg\" Color=\"#FFFFFF\"/>"),

        new("trigger-not-active", "樣式有觸發器會換字色，但條件沒成立 —— 基礎狀態才是畫面上的那一個",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T} Style=\"{{StaticResource S}}\"/></Border>",
            "<Style x:Key=\"S\" TargetType=\"TextBlock\">" +
            "<Setter Property=\"Foreground\" Value=\"#242424\"/>" +
            "<Style.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\">" +
            "<Setter Property=\"Foreground\" Value=\"#EEEEEE\"/></Trigger></Style.Triggers></Style>"),

        new("sibling-panel-bg", "同一個 Grid 格子裡，底是排在前面的兄弟畫的",
            $"<Grid Background=\"#808080\"><Border Background=\"#FFFFFF\"/>" +
            $"<TextBlock x:Name=\"t\" {T} Foreground=\"#2A2A2A\"/></Grid>"),

        new("transparent-passthrough", "中間那層是 Transparent，底穿透到外面那一層",
            $"<Border Background=\"#FFFFFF\"><Border Background=\"Transparent\">" +
            $"<TextBlock x:Name=\"t\" {T} Foreground=\"#303030\"/></Border></Border>"),

        new("named-colour", "具名色（WPF 的 140 色表）",
            $"<Border Background=\"White\"><TextBlock x:Name=\"t\" {T} Foreground=\"DarkSlateGray\"/></Border>"),

        new("shorthand-hex", "#RGB 縮寫要逐位展開",
            $"<Border Background=\"#FFF\"><TextBlock x:Name=\"t\" {T} Foreground=\"#234\"/></Border>"),

        // ── 底下這一批是會「算」的路徑。上面那些錯了會給錯色碼，這些錯了會給一個
        //    **看起來很合理的比值**，而那是憲法唯一不容忍的方向。
        new("opacity-group", "元素 Opacity 把整棵子樹畫成一層再疊 —— 底跟字一起變淡",
            $"<Border Background=\"#FFFFFF\"><Border Background=\"#000000\" Opacity=\"0.5\">" +
            $"<TextBlock x:Name=\"t\" {T} Foreground=\"#FFFFFF\"/></Border></Border>"),

        new("translucent-foreground", "半透明字色要疊到已解析的底上（#AARRGGBB）",
            $"<Border Background=\"#FFFFFF\"><TextBlock x:Name=\"t\" {T} Foreground=\"#80000000\"/></Border>"),

        new("translucent-background", "半透明的底要疊到它後面那一層上",
            $"<Border Background=\"#FFFFFF\"><Border Background=\"#80000000\">" +
            $"<TextBlock x:Name=\"t\" {T} Foreground=\"#FFFFFF\"/></Border></Border>"),

        new("template-layer", "底畫在模板裡那一層，不是宿主也不是祖先（1.6 的整段）",
            $"<Border Background=\"#FFFFFF\"><Button Foreground=\"#2B2B2B\">" +
            "<Button.Template><ControlTemplate TargetType=\"Button\">" +
            "<Border Background=\"#C0C0C0\"><ContentPresenter/></Border>" +
            "</ControlTemplate></Button.Template>" +
            $"<TextBlock x:Name=\"t\" {T}/></Button></Border>"),

        new("keyed-template", "底畫在 Template=\"{StaticResource K}\" 指向的那份模板裡那一層（1.13 後半）",
            $"<Border Background=\"#FFFFFF\"><Button Foreground=\"#2B2B2B\" Template=\"{{StaticResource Tmpl}}\">" +
            $"<TextBlock x:Name=\"t\" {T}/></Button></Border>",
            "<ControlTemplate x:Key=\"Tmpl\" TargetType=\"Button\">" +
            "<Border Background=\"#C0C0C0\"><ContentPresenter/></Border></ControlTemplate>"),

        new("keyed-template-no-paint", "那份模板一層底都沒畫 —— 照舊穿透到祖先（這一格證明它是純加法）",
            $"<Border Background=\"#E4E4E4\"><Button Foreground=\"#333333\" Template=\"{{StaticResource Bare}}\">" +
            $"<TextBlock x:Name=\"t\" {T}/></Button></Border>",
            "<ControlTemplate x:Key=\"Bare\" TargetType=\"Button\"><ContentPresenter/></ControlTemplate>"),
        new("style-setter-bg", "底由樣式的 Setter 給",
            $"<Border Background=\"#FFFFFF\"><Border Style=\"{{StaticResource S}}\">" +
            $"<TextBlock x:Name=\"t\" {T} Foreground=\"#1F1F1F\"/></Border></Border>",
            "<Style x:Key=\"S\" TargetType=\"Border\">" +
            "<Setter Property=\"Background\" Value=\"#D8D8D8\"/></Style>"),

        new("window-scope-not-app", "視窗層的隱含 TextBlock 樣式**不該**換掉按鈕字串內容的字色" +
            "（1.10 那條規則只認 Application 作用域）",
            $"<Border Background=\"#FFFFFF\"><Button Foreground=\"#1D1D1D\" BorderThickness=\"0\" " +
            $"Background=\"Transparent\"><TextBlock x:Name=\"t\" {T}/></Button></Border>",
            "<Style TargetType=\"TextBlock\"><Setter Property=\"Foreground\" Value=\"#1D1D1D\"/></Style>"),
    ];

    public static int Run(string? only)
    {
        var cases = Cases();
        if (only is not null)
        {
            cases = [.. cases.Where(c => c.Name == only)];
            // ⚠ 名字打錯一律 exit 2，不要當成「沒有符合的案例」靜靜跑完 0 個然後綠 ——
            //   那個綠燈長得跟「全部都過了」一模一樣（XamlA11y check-export 的同一條教訓）。
            if (cases.Length == 0) { Console.Error.WriteLine($"no such case: {only}"); return 2; }
        }

        Console.WriteLine($"{"case",-26} {"static fg/bg",-19} {"painted fg/bg",-19} verdict");
        Console.WriteLine(new string('-', 86));

        int ok = 0, unknown = 0, gaps = 0, wrong = 0;
        foreach (var c in cases)
        {
            var painted = Painted(c);
            var stat = Static(c);

            string verdict;
            if (painted is null)
            {
                // 真值讀不到就什麼都不能說。這不是「靜態對了」。
                verdict = "?? cannot read the screen";
                if (_why is { } why) verdict += $" ({why})";
                unknown++;
            }
            else if (stat is null)
            {
                // 靜態不宣稱知道。宣告過的盲區是憲法第 2 條容忍的那一種（漏看）；
                // 沒宣告的則是**退化** —— 本來解析得出來的一條路不見了。
                if (c.KnownGap is null)
                {
                    verdict = "!! REGRESSED to unknown";
                    wrong++;
                }
                else
                {
                    verdict = "-- known gap";
                    gaps++;
                }
            }
            else if (Same(stat.Value.Fg, painted.Value.Fg) && Same(stat.Value.Bg, painted.Value.Bg))
            {
                verdict = "ok";
                ok++;
            }
            else
            {
                verdict = "!! WRONG";
                wrong++;
            }

            Console.WriteLine($"{c.Name,-26} {Show(stat),-19} {Show(painted),-19} {verdict}");
            if (verdict.StartsWith("!!", StringComparison.Ordinal))
                Console.WriteLine($"{"",-26} ⤷ {c.Why}");
            else if (c.KnownGap is { } gap && painted is not null && stat is null)
                Console.WriteLine($"{"",-26} ⤷ {gap}");
        }

        Console.WriteLine();
        Console.WriteLine($"ok {ok}, known gaps {gaps}, unreadable {unknown}, WRONG {wrong}");
        if (wrong > 0)
            Console.WriteLine(
                "任何一個 WRONG 都不能放過：不是靜態宣稱知道而畫面證明它說錯了（編造），"
                + "就是一條本來解析得出來的路退化成「不知道」。");
        return wrong > 0 ? 1 : 0;
    }

    private static string Show((string Fg, string Bg)? p) => p is null ? "-" : $"{p.Value.Fg}/{p.Value.Bg}";

    /// <summary>四捨五入與 gamma 的餘裕。<b>刻意很小</b>：這裡比的是兩邊都宣稱精確的色碼，
    /// 放寬就等於把「差一點點」的解析錯誤蓋掉。</summary>
    private static bool Same(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        var (x, y) = (Parse(a), Parse(b));
        if (x is null || y is null) return false;
        return Math.Abs(x.Value.R - y.Value.R) <= 2
            && Math.Abs(x.Value.G - y.Value.G) <= 2
            && Math.Abs(x.Value.B - y.Value.B) <= 2;
    }

    /// <summary>
    /// 讀一個顏色的寫法。**刻意用 WPF 自己的 ColorConverter** —— 它就是執行期真的在用的那一個，
    /// 所以 #RGB 的展開、具名色表、#AARRGGBB 的順序都不會跟畫面上的不一致。
    /// （Core 的 <c>NormalizeHex</c> 是 internal，而且在這裡拿工具自己的解析器去驗工具
    /// 等於用同一個答案驗自己。）
    ///
    /// ⚠ 讀不懂就回 null，由呼叫端算成 unknown：工具的 fg 可能是
    /// 「<c>#80FFFFFF</c> 疊在 <c>#202020</c> 上」這種合成描述，那不是一個色碼。
    /// </summary>
    private static (int R, int G, int B)? Parse(string value)
    {
        try
        {
            if (ColorConverter.ConvertFromString(value.Trim()) is Color c) return (c.R, c.G, c.B);
        }
        catch { /* 不是單一顏色的寫法 */ }
        return null;
    }

    // ── 靜態那一側 ────────────────────────────────────────────────────────
    /// <summary>把案例寫成一個暫存專案，跑真的 Auditor。回 null = 這一案它不宣稱知道。</summary>
    private static (string Fg, string Bg)? Static(Case c)
    {
        var dir = Path.Combine(Path.GetTempPath(), "xc-oracle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "p.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>" +
                "<TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF>" +
                "</PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(dir, "MainWindow.xaml"), Document(c));

            var scope = DialectScope.Survey(dir, null);
            var result = Auditor.Run(dir, scope, PaletteDetector.Detect(dir, scope, null), null);

            // ⚠ 一個案例可以產生**好幾筆** finding：帶觸發器的樣式是一個狀態一筆
            //   （`…/base`、`…/trigger`）。畫面上的是沒有觸發的那個，所以要挑 base。
            //   第一版寫「不是剛好一筆就回 null」，於是 trigger-not-active 整案被靜靜丟掉 ——
            //   oracle 自己把要驗的那條路跳過了，而輸出長得跟「工具不知道」一模一樣。
            var f = result.Findings.Count == 1
                ? result.Findings[0]
                : result.Findings.FirstOrDefault(x => x.Element.EndsWith("/base", StringComparison.Ordinal));
            if (f is null) return null;

            // ⚠ `Fg`／`Bg` 是**宣告的寫法**（`{StaticResource Fg}`、`{Bg}`）—— 那是 baseline 的鍵，
            //   不是解析出來的顏色。解析出來的在 `ColorsDark`／`ColorsLight`（1.1 加的）。
            //   第一版比錯欄位：寫死色碼的案例剛好兩者相同所以是綠的，而走資源引用的案例
            //   變成「工具不知道」—— 也就是**把工具真的算出來的答案當成它沒算**。
            var colors = f.ColorsLight ?? f.ColorsDark;
            if (colors is null) return null;
            return Parse(colors.Fg) is null || Parse(colors.Bg) is null ? null : (colors.Fg, colors.Bg);
        }
        catch { return null; }
        finally { try { Directory.Delete(dir, recursive: true); } catch { /* 暫存目錄 */ } }
    }

    private static string Document(Case c) =>
        $"<Window {Ns} Width=\"900\" Height=\"320\">" +
        (c.Resources.Length > 0 ? $"<Window.Resources>{c.Resources}</Window.Resources>" : "") +
        c.Body +
        "</Window>";

    // ── 真值那一側：畫出來的像素 ──────────────────────────────────────────
    /// <summary>
    /// 同一份 XAML 載進真的視窗，讀 <c>t</c> 那塊區域畫出來的字色與底色。
    ///
    /// 底色：把 <c>t</c> 藏起來再畫一次（同匯出端的 backgroundFromTextHiddenCapture，坑 81）。
    /// 字色：亮的那一張裡，離底色**最遠**的那個像素 —— glyph 的核心。
    /// ⚠ 不要取「第一個跟底色不一樣的」：那是反鋸齒的邊緣，混了底色（坑 80 的同一條）。
    /// </summary>
    /// <summary>上一次 <see cref="Painted"/> 讀不到真值時，是哪一步讀不到。</summary>
    private static string? _why;

    private static (string Fg, string Bg)? Painted(Case c)
    {
        Window? w = null;
        _why = null;
        (string, string)? No(string why) { _why = why; return null; }
        try
        {
            if (XamlReader.Parse(Document(c)) is not Window win) return No("XAML 的根不是 Window");
            w = win;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -4000;          // 畫面外，不搶使用者的螢幕
            w.Top = -4000;
            w.ShowActivated = false;
            w.Show();
            Pump();

            if (w.FindName("t") is not FrameworkElement t) return No("找不到名叫 t 的元素");
            var root = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
            var box = Box(t, root);
            if (box is null) return No("量不到 t 的位置或大小");

            var lit = Snap(root);
            t.Visibility = Visibility.Hidden;
            Pump();
            var bare = Snap(root);
            if (lit is null || bare is null) return No("視窗畫不出來");

            var bg = Dominant(bare.Value, box.Value);
            if (bg is null) return No("藏起字之後框裡一個不透明的像素都沒有");
            var fg = Farthest(lit.Value, box.Value, bg.Value);
            return fg is null
                ? No($"框裡沒有一個像素離底色（{Hex(bg.Value)}）夠遠 —— 字沒畫出來，或字跟底同色")
                : (Hex(fg.Value), Hex(bg.Value));
        }
        catch (Exception ex) { return No(ex.GetType().Name + ": " + ex.Message); }
        finally { try { w?.Close(); } catch { /* 關不掉就算了 */ } Pump(); }
    }

    private static (int X, int Y, int W, int H)? Box(FrameworkElement t, FrameworkElement root)
    {
        try
        {
            var p = t.TransformToAncestor(root).Transform(new Point(0, 0));
            var (wd, ht) = ((int)t.ActualWidth, (int)t.ActualHeight);
            if (wd <= 0 || ht <= 0) return null;
            return ((int)p.X, (int)p.Y, wd, ht);
        }
        catch { return null; }
    }

    private static (byte[] Px, int W, int H)? Snap(FrameworkElement root)
    {
        var (w, h) = ((int)root.RenderSize.Width, (int)root.RenderSize.Height);
        if (w <= 0 || h <= 0) return null;
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
        bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
        return (px, bmp.PixelWidth, bmp.PixelHeight);
    }

    /// <summary>框裡出現最多次的顏色。底色那一塊是整片同色，所以最多的那個就是它。
    /// 讀的是**藏起字**的那一張，整框都是不透明的底，所以只收滿 alpha 的像素是對的。</summary>
    private static (int R, int G, int B)? Dominant((byte[] Px, int W, int H) img, (int X, int Y, int W, int H) box)
    {
        var count = new Dictionary<(int, int, int), int>();
        foreach (var p in Pixels(img, box))
        {
            if (p.A != 255) continue;
            count[(p.R, p.G, p.B)] = count.GetValueOrDefault((p.R, p.G, p.B)) + 1;
        }
        if (count.Count == 0) return null;
        var best = count.OrderByDescending(kv => kv.Value).First();
        return best.Key;
    }

    /// <summary>
    /// 離底色最遠的那個像素 —— glyph 的核心。整框都是底色（字沒畫出來）時回 null。
    ///
    /// ⚠ **每個像素都要先疊回底色**（坑 82）：<c>RenderTargetBitmap</c> 是 Pbgra32，字的像素是
    /// 預乘而且**不滿 alpha** 的，所以畫面上看到的 = 預乘值 + 底色 ×（1 − alpha）。
    /// 這一段原本寫「視窗有不透明的底，所以框裡每個像素 alpha 都是 255」，然後直接跳過不滿 alpha 的 ——
    /// 半透明字色（<c>Foreground="#80000000"</c>）當場證明那句話是錯的：整個 glyph 都被跳過，
    /// 於是 oracle 說「讀不到真值」，而靜態那一側其實算對了（#7F7F7F）。
    /// **真值那一側讀錯的方向是讓錯誤看起來像盲區**，所以這一條比看起來重要。
    /// </summary>
    private static (int R, int G, int B)? Farthest((byte[] Px, int W, int H) img,
                                                   (int X, int Y, int W, int H) box, (int R, int G, int B) bg)
    {
        (int R, int G, int B)? best = null;
        var far = 0;
        foreach (var p in Pixels(img, box))
        {
            var k = 1.0 - p.A / 255.0;
            var c = ((int)Math.Round(p.R + bg.R * k),
                     (int)Math.Round(p.G + bg.G * k),
                     (int)Math.Round(p.B + bg.B * k));
            var d = Math.Abs(c.Item1 - bg.R) + Math.Abs(c.Item2 - bg.G) + Math.Abs(c.Item3 - bg.B);
            if (d > far) { far = d; best = c; }
        }
        // 差距太小就是「沒有字」或「字跟底同色」—— 兩種都沒有東西可以驗。
        return far < 24 ? null : best;
    }

    /// <summary>框裡的像素，Pbgra32 的原樣（B G R A，<b>預乘過的</b>）。要不要疊回底色由呼叫端決定。</summary>
    private static IEnumerable<(int R, int G, int B, int A)> Pixels(
        (byte[] Px, int W, int H) img, (int X, int Y, int W, int H) box)
    {
        for (var y = Math.Max(0, box.Y); y < Math.Min(img.H, box.Y + box.H); y++)
            for (var x = Math.Max(0, box.X); x < Math.Min(img.W, box.X + box.W); x++)
            {
                var i = (y * img.W + x) * 4;
                yield return (img.Px[i + 2], img.Px[i + 1], img.Px[i], img.Px[i + 3]);
            }
    }

    private static string Hex((int R, int G, int B) c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static void Pump(DispatcherPriority at = DispatcherPriority.ContextIdle)
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(at, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
