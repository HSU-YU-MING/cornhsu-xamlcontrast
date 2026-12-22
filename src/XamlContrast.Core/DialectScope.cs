using System.Xml;

namespace XamlContrast.Core;

/// <summary>
/// 這一次執行要稽核**哪一個方言**，以及每個檔案屬於誰。
///
/// <para>為什麼需要這個東西（2026-12-10 實測出來的）：1.12 加了「不是 WPF／WinUI 的方言
/// 點名、不稽核」那道閘門，而那道閘門在 <see cref="Auditor"/> 的逐檔迴圈裡 —— 色盤
/// （<see cref="PaletteDetector"/>）、具名 Style（<see cref="StyleIndex"/>）、轉換器
/// （<see cref="ConverterIndex"/>）與主題庫（<see cref="ThemeLibraries"/>、<see cref="WinUiTheme"/>）
/// 四個索引在那之前就建好了，而且只收 <c>*.xaml</c>。後果是一個真正的 Avalonia 專案
/// （副檔名 <c>.axaml</c>）的資源字典**一個都進不了色盤**：拿 SukiUI 實測（219 個檔），
/// 它自己定義的 263 筆色票鍵全部是 <c>unknown-palette-key</c>，覆蓋率 1.7%。</para>
///
/// <para>做法是**把方言的判定移到四個索引前面**，而且一次執行只稽核一個方言。
/// 這比「每個索引各自過濾」強的地方是：新的消費端**沒辦法忘記** ——
/// <see cref="PaletteDetector.EnumerateFiles(string, DialectScope)"/> 要求傳這個東西，
/// 而那正是這個 bug 的成因（當初忘記的不是邏輯，是有一個索引沒走到閘門）。</para>
///
/// <para>⚠ <b>WPF 與 WinUI／UWP 算同一組</b>，因為這支工具兩種都讀（<c>{ThemeResource}</c>、
/// <c>ThemeDictionaries</c>、內建的 <see cref="WinUiTheme"/> 表）。要分的只有「這一組」對
/// 「Avalonia」對「.NET MAUI」（2.2 起；MAUI 的檔載入之後先經 <see cref="Core.Maui.Lower"/> 降成
/// WPF 的形狀，所以下游一個字都不必認得 MAUI）。Xamarin.Forms **永遠不會被選為稽核對象**，照舊被點名。</para>
///
/// <para>⚠ <b>讀不出根元素的檔算 WPF 這一組</b>，不是算「別的方言」。那條路上
/// <see cref="Auditor"/> 會喊 parse failed 並記進 <c>ParseErrors</c> —— 把壞檔排到「別的方言」
/// 去會讓那個錯誤**消失**，而檔案從報告裡消失正是這個工具最不該做的事。</para>
///
/// <para>⚠ <b>純 WPF 專案的結果必須逐位元組不變。</b>沒有任何 Avalonia 檔的時候
/// <see cref="Audited"/> 是 <c>null</c>、<see cref="Others"/> 只剩 MAUI／Xamarin（跟 1.12 一樣），
/// 而且 <c>*.axaml</c> 在那種專案裡不存在，所以四個索引看到的檔案清單一字不差。
/// <c>AddingAvaloniaDoesNotChangeAWpfProject</c> 與 20 個專案的零變動驗證守這一條。</para>
/// </summary>
public sealed class DialectScope
{
    /// <summary>Avalonia 的方言名（<see cref="Dialect.NotOursNamespace"/> 回傳的字樣）。</summary>
    public const string Avalonia = "Avalonia";

    /// <summary>.NET MAUI 的方言名（同上）。</summary>
    public const string Maui = ".NET MAUI";

    /// <summary>稽核 MAUI 時，載入文件之後要做的改名（<see cref="Core.Maui.Lower"/>）的專案資訊；其餘方言是 null。</summary>
    public Core.Maui.Context? MauiContext { get; private init; }

    /// <summary>載入一份這次稽核的 XAML：稽核 MAUI 時順便降成這支工具讀得懂的形狀，其餘原樣。</summary>
    internal System.Xml.Linq.XDocument Load(string file, System.Xml.Linq.LoadOptions options = System.Xml.Linq.LoadOptions.None)
    {
        var doc = System.Xml.Linq.XDocument.Load(file, options);
        if (MauiContext is not null && Includes(file)) Core.Maui.Lower(doc, MauiContext, file);
        return doc;
    }

    /// <summary>報告裡怎麼稱呼 WPF 這一組（兩種都讀，所以是一個名字）。</summary>
    public const string WpfGroup = "WPF or WinUI/UWP";

    /// <summary>
    /// 這次稽核的方言：<c>null</c> = WPF／WinUI（預設，也是 1.12 以前唯一的行為），
    /// 或 <see cref="Avalonia"/>。
    /// </summary>
    public string? Audited { get; private init; }

    /// <summary>報告裡要寫的「稽核的是哪一個」字樣。</summary>
    public string AuditedName => Audited ?? WpfGroup;

    /// <summary>點名、不稽核的檔：絕對路徑 → 方言名。</summary>
    public IReadOnlyDictionary<string, string> Others { get; private init; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>這個檔屬於這次稽核的方言嗎（絕對路徑）。</summary>
    public bool Includes(string file) => !Others.ContainsKey(Path.GetFullPath(file));

    /// <summary>
    /// 全部當成 WPF 這一組 —— 給測試與「只有一個檔」那種呼叫點用。
    /// ⚠ 不要拿它當正式路徑的預設值：那會把這個類別要修的 bug 原封不動放回去。
    /// </summary>
    public static DialectScope WpfOnly { get; } = new();

    /// <summary>
    /// 走一次專案，決定這次稽核哪一個方言。
    /// </summary>
    /// <param name="root">掃描根目錄。</param>
    /// <param name="forced">
    /// config 的 <c>dialect</c>：使用者說了算。混合專案（同一棵樹裡 WPF 與 Avalonia 都有）
    /// 靠檔案數多寡決定會讓結果跟著「今天哪一邊檔案多」漂，所以留一個宣告的出口。
    /// </param>
    public static DialectScope Survey(string root, string? forced = null)
    {
        // 這裡刻意不用 EnumerateFiles(root, scope)：那個多載要求先有 scope，而這就是在算它
        var files = PaletteDetector.EnumerateFiles(root, PaletteDetector.AuditPatterns).ToList();
        var of = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files) of[Path.GetFullPath(f)] = DialectOfFile(f);

        var avalonia = of.Values.Count(v => v == Avalonia);
        var maui = of.Values.Count(v => v == Maui);
        var wpf = of.Values.Count(v => v is null);

        // 使用者宣告的優先；沒宣告時看檔案數，**平手歸 WPF**（1.12 以前的行為），Avalonia 與 MAUI 平手歸 Avalonia
        // ⚠ Xamarin.Forms 永遠不會被選上：它有 AppThemeBinding（5.0 起），但預設控制項與樣式那一套沒查過
        var audited = forced is not null
            ? forced.Equals(Avalonia, StringComparison.OrdinalIgnoreCase) ? Avalonia
              : forced.Equals("maui", StringComparison.OrdinalIgnoreCase) ? Maui : null
            : avalonia > wpf && avalonia >= maui ? Avalonia
            : maui > wpf && maui > avalonia ? Maui : null;

        var others = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (f, d) in of)
            if (d != audited)
                others[f] = d ?? WpfGroup;

        return new DialectScope
        {
            Audited = audited,
            Others = others,
            MauiContext = audited == Maui ? Core.Maui.Context.Build(of.Where(p => p.Value == Maui).Select(p => p.Key)) : null,
        };
    }

    /// <summary>
    /// 一個檔的方言：<c>null</c> = WPF／WinUI 這一組（**讀不出根元素的壞檔也算這一組**，
    /// 理由見類別註解）。只讀到根元素就停，不解析整份。
    /// </summary>
    private static string? DialectOfFile(string file)
    {
        // .axaml 是 Avalonia 自己的副檔名，而且副檔名贏過命名空間 —— 跟
        // Dialect.NotOurs(root, file) 同一條規則，理由寫在那裡
        if (Path.GetExtension(file).Equals(".axaml", StringComparison.OrdinalIgnoreCase))
            return Avalonia;

        try
        {
            using var r = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            r.MoveToContent();
            if (r.NodeType != XmlNodeType.Element) return null;

            // ⚠ 根元素**自己**的命名空間不一定說得出這個檔屬於哪個框架。
            //   <cont:BaseWindow xmlns="https://github.com/avaloniaui" xmlns:cont="clr-namespace:…">
            //   的根元素住在 clr-namespace: 那個命名空間裡，所以三個記號一個都不中 → 判成 WPF，
            //   整個檔照 WPF 稽核。**宣告的預設命名空間**才是「這個檔裡沒有前綴的元素屬於哪個框架」。
            //   自訂根元素（UserControl 的子類別當基底頁面）在 Avalonia 很常見，不是邊角案例。
            // ⚠ 這支的 .axaml 那一刀（上面）擋掉了語料裡的每一個案例，所以這個洞在 23 個語料專案的
            //   3173 個 .xaml 裡只咬得到 2 個檔（avalonia 自己的 ControlCatalog）。XamlFit 與
            //   XamlA11y 沒有副檔名那一刀，同一個洞在它們身上咬得深得多 —— 三支是同一個形狀的副本。
            return Dialect.NotOursNamespace(r.NamespaceURI)
                ?? Dialect.NotOursNamespace(r.GetAttribute("xmlns") ?? string.Empty);
        }
        catch { return null; }   // 壞檔算 WPF，讓稽核端照舊喊 parse failed
    }
}
