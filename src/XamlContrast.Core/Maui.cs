using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XamlContrast.Core;

/// <summary>
/// .NET MAUI：<c>AppThemeBinding</c> 與「把 MAUI 的標記降成這支工具讀得懂的形狀」。
///
/// <para><b>為什麼是「降」而不是另寫一套稽核</b>：對比的算法不分框架，MAUI 跟 WPF 不一樣的只有三件事 ——
/// 字色叫 <c>TextColor</c>、底色叫 <c>BackgroundColor</c>（另外還有 <c>Background</c> 筆刷），以及
/// 深淺色走 <c>AppThemeBinding</c>。前兩件在載入時改名（只在記憶體裡、只在稽核 MAUI 的那一次），
/// 第三件在 <see cref="ColorResolver"/> 解值的時候拆成深淺兩側 —— 跟 WinUI 的 <c>ThemeDictionaries</c>
/// 走到同一組深／淺兩欄。其餘（樹、樣式鏈、色盤、合成）一行都不用改。</para>
///
/// <para>⚠ 兩件**不能**照字面改名的事，都是讀 MAUI 原始碼確認的（2026-12-22，dotnet/maui main）：</para>
/// <list type="bullet">
/// <item><c>VisualElement</c> 的 <c>IView.Background</c>：<c>Background</c> 筆刷非空就用它，**否則**才看
///   <c>BackgroundColor</c>。兩個是不同的屬性，所以「樣式設 <c>Background</c>、元素自己設 <c>BackgroundColor</c>」
///   的時候**樣式贏** —— 照字面把 <c>BackgroundColor</c> 改名成 <c>Background</c> 會讓本地值反過來贏，
///   算出一個執行時不存在的底色。語料上 TimePicker（72 處）、RadioButton（71 處）的樣式就是設 <c>Background</c>。</item>
/// <item><c>Page</c> 還多一層：<c>BackgroundImageSource</c> 排在 <c>BackgroundColor</c> 前面 → 底是一張圖，讀不準。</item>
/// </list>
///
/// <para>⚠ <b>沒寫的就是平台預設，而平台預設各平台不同</b>（Android、iOS、Windows 的預設字色與頁面底色都不一樣）。
/// 所以這裡**不補任何預設值**：沒有底色的照舊是「找不到祖先的底」、沒有字色的照舊不評 —— 跟 XamlFit 把
/// MAUI 明文不做是同一個理由，只是對比這邊大多數專案自己就寫滿了（範本的 <c>Styles.xaml</c>）。</para>
/// </summary>
public static partial class Maui
{
    /// <summary>MAUI 的預設命名空間（<see cref="Dialect.NotOursNamespace"/> 認的那一個）。</summary>
    internal const string Namespace = "http://schemas.microsoft.com/dotnet/2021/maui";

    private const string X2009 = "http://schemas.microsoft.com/winfx/2009/xaml";
    private const string X2006 = "http://schemas.microsoft.com/winfx/2006/xaml";

    // ── AppThemeBinding ──

    /// <summary>
    /// <c>{AppThemeBinding Light=…, Dark=…, Default=…}</c> 拆成深淺兩側要用的值。
    /// 照 <c>AppThemeBinding.GetValue</c>：深色主題用 <c>Dark</c>（沒寫就 <c>Default</c>），其餘用 <c>Light</c>（沒寫就 <c>Default</c>）。
    /// 第一個沒有名字的引數是 <c>Default</c>（那個延伸標記的內容屬性）。
    /// 不是 AppThemeBinding 回 null；是但讀不懂（括號不成對、不認得的引數）回 <c>(null, null, false)</c>。
    /// 某一側是 null 的意思是「那一側沒有值」= 屬性的預設值 = 平台預設，讀不準。
    /// </summary>
    internal static (string? Dark, string? Light, bool Ok)? AppTheme(string value)
    {
        var v = value.Trim();
        const string head = "{AppThemeBinding";
        if (!v.StartsWith(head, StringComparison.Ordinal) || !v.EndsWith('}')) return null;
        if (v.Length > head.Length && !char.IsWhiteSpace(v[head.Length]) && v[head.Length] != '}') return null;
        var body = v[head.Length..^1];
        string? light = null, dark = null, dflt = null;
        foreach (var part in SplitTopLevel(body))
        {
            if (part is null) return (null, null, false);
            var p = part.Trim();
            if (p.Length == 0) continue;
            var eq = EqualsAtTopLevel(p);
            if (eq < 0) { if (dflt is not null) return (null, null, false); dflt = p; continue; }
            var name = p[..eq].Trim();
            var val = p[(eq + 1)..].Trim();
            switch (name)
            {
                case "Light": light = val; break;
                case "Dark": dark = val; break;
                case "Default": dflt = val; break;
                default: return (null, null, false);
            }
        }
        return (dark ?? dflt, light ?? dflt, true);
    }

    /// <summary>逗號分段，但大括號裡面的逗號不算（<c>{OnPlatform WinUI=…, Android=…}</c>）。括號不成對時那一段回 null。</summary>
    private static IEnumerable<string?> SplitTopLevel(string s)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '{') depth++;
            else if (s[i] == '}') { depth--; if (depth < 0) { yield return null; yield break; } }
            else if (s[i] == ',' && depth == 0) { yield return s[start..i]; start = i + 1; }
        }
        yield return depth == 0 ? s[start..] : null;
    }

    private static int EqualsAtTopLevel(string s)
    {
        var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '{') depth++;
            else if (s[i] == '}') depth--;
            else if (s[i] == '=' && depth == 0) return i;
        }
        return -1;
    }

    /// <summary>
    /// 深淺各自解，再拼回一個 <see cref="Resolved"/>。任一側讀不準就整個讀不準（<see cref="ColorKind.Other"/>）——
    /// 拿另一側的值去補是捏造。任一側是找不到的色票鍵就回那個鍵（照舊報 <c>unknown-palette-key</c>）。
    /// </summary>
    internal static Resolved ResolveAppTheme((string? Dark, string? Light, bool Ok) atb, Palette palette, int depth)
    {
        if (!atb.Ok || atb.Dark is null || atb.Light is null || depth > 4) return new Resolved(ColorKind.Other, Raw: "AppThemeBinding");
        var d = ColorResolver.Resolve(atb.Dark, palette, depth + 1);
        var l = ColorResolver.Resolve(atb.Light, palette, depth + 1);
        if (d is null || l is null) return new Resolved(ColorKind.Other, Raw: "AppThemeBinding");
        if (d.Kind == ColorKind.UnknownKey) return d;
        if (l.Kind == ColorKind.UnknownKey) return l;
        if (d.Kind == ColorKind.Transparent && l.Kind == ColorKind.Transparent) return new Resolved(ColorKind.Transparent);
        if (Side(d, dark: true) is not { } ds || Side(l, dark: false) is not { } ls)
            return new Resolved(ColorKind.Other, Raw: "AppThemeBinding");
        var key = d.Key ?? l.Key;
        if (ds.Alpha >= 1 && ls.Alpha >= 1)
            return ds.Rgb == ls.Rgb && d.Kind == ColorKind.Hard && l.Kind == ColorKind.Hard
                ? new Resolved(ColorKind.Hard, ds.Rgb, ls.Rgb)
                : new Resolved(ColorKind.Soft, ds.Rgb, ls.Rgb, Key: key ?? "AppThemeBinding");
        return new Resolved(ColorKind.Alpha, Key: key, Alpha: ds.Alpha, Rgb: ds.Rgb, AlphaLight: ls.Alpha, RgbLight: ls.Rgb);
    }

    /// <summary>一個已解的值在某一側是什麼顏色、多不透明。透明 = 不透明度 0（底下那一層透上來）。</summary>
    private static (string Rgb, double Alpha)? Side(Resolved r, bool dark) => r.Kind switch
    {
        ColorKind.Hard or ColorKind.Soft => (dark ? r.Dark : r.Light) is { } c ? (c, 1.0) : null,
        ColorKind.Alpha => (dark ? r.Rgb : r.RgbLight) is { } c ? (c, dark ? r.Alpha : r.AlphaLight) : null,
        ColorKind.Transparent => ("#000000", 0.0),
        _ => null,
    };

    // ── 降：改名，只在記憶體裡 ──

    /// <summary>
    /// 專案裡哪些樣式設了 <c>Background</c> 筆刷（連 <c>BasedOn</c> 一起算）：隱含樣式記型別名、具名樣式記鍵。
    /// 元素自己的 <c>BackgroundColor</c> 碰到這些樣式時讓位 —— 見類別註解的第一條。
    /// </summary>
    ///
    /// <para>⚠ <b>一律以 App 為範圍</b>（最近的那個 <c>App.xaml</c> 的資料夾；不在任何 App 底下的檔算共用區，每個 App 都看得到）。
    /// 語料實查：maui-samples 一個 repo 裡有上百個範例 App，不分範圍的話別的 App 的隱含 <c>ContentPage</c> 樣式設了
    /// <c>Background</c>，這個 App 的頁面就會丟掉自己的 <c>BackgroundColor</c>，換成別人的顏色 —— 單獨跑那個 App 時沒有那筆 fail，
    /// 整個 repo 一起跑才有，那就是編的。</para>
    public sealed class Context
    {
        private sealed class Scope
        {
            public HashSet<string> ImplicitBackground { get; } = new(StringComparer.Ordinal);
            public HashSet<string> KeyedBackground { get; } = new(StringComparer.Ordinal);
            /// <summary>有自己的隱含樣式的型別（<c>ApplyToDerivedTypes</c> 的複製品不蓋掉它們）。</summary>
            public HashSet<string> ImplicitTypes { get; } = new(StringComparer.Ordinal);
            /// <summary>樣式的視覺狀態 <c>Normal</c> 設了哪些顏色屬性（MAUI 原名），具名樣式記鍵、隱含樣式記型別。</summary>
            public Dictionary<string, HashSet<string>> KeyedNormal { get; } = new(StringComparer.Ordinal);
            public Dictionary<string, HashSet<string>> ImplicitNormal { get; } = new(StringComparer.Ordinal);
        }

        private readonly Dictionary<string, Scope> _scopes = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _appDirs = [];

        /// <summary>這個檔屬於哪個 App（資料夾的完整路徑）；不屬於任何 App 是空字串。
        /// <see cref="StyleIndex"/> 的全域表也用它分 App（見那邊的 <c>_appOf</c>）。</summary>
        internal string ScopeOf(string? file)
        {
            if (file is null) return "";
            var full = Path.GetFullPath(file);
            var best = "";
            foreach (var dir in _appDirs)
                if (full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && dir.Length > best.Length)
                    best = dir;
            return best;
        }

        private bool Any(string? file, Func<Scope, bool> test)
        {
            var s = ScopeOf(file);
            return (_scopes.TryGetValue(s, out var own) && test(own)) || (s != "" && _scopes.TryGetValue("", out var shared) && test(shared));
        }

        internal bool ImplicitSetsBackground(string? file, string type) => Any(file, s => s.ImplicitBackground.Contains(type));
        internal bool KeyedSetsBackground(string? file, string key) => Any(file, s => s.KeyedBackground.Contains(key));
        internal bool HasImplicit(string? file, string type) => Any(file, s => s.ImplicitTypes.Contains(type));

        /// <summary>這個元素套到的樣式，視覺狀態 <c>Normal</c> 設了哪些顏色屬性（同一個 App 加共用區，聯集）。</summary>
        internal HashSet<string> NormalProps(string? file, string? key, string type)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var s = ScopeOf(file);
            foreach (var name in s == "" ? new[] { "" } : [s, ""])
                if (_scopes.TryGetValue(name, out var sc)
                    && (key is null ? sc.ImplicitNormal.TryGetValue(type, out var props) : sc.KeyedNormal.TryGetValue(key, out props)))
                    result.UnionWith(props);
            return result;
        }

        /// <summary>
        /// App 的資料夾（MAUI 的 <c>App.xaml</c> 所在處，完整路徑）→ 那個 App 在程式碼裡**寫死**的主題。
        /// ⚠ <c>Application.Current.UserAppTheme = AppTheme.Dark</c> 會讓那個 App 永遠只有深色 ——
        ///   照兩欄評的話，淺色那一欄全是執行時不存在的顏色，報出來就是假紅燈。語料實查：maui-samples 的
        ///   PointOfSale 就是這樣（2026-12-22）。只認**唯一一個字面值**：寫了兩種（設定頁切換）、或寫的是變數
        ///   （<c>UserAppTheme = PlatformAppTheme</c>）都代表執行時才決定，兩欄照評。
        /// </summary>
        internal Dictionary<string, string> ForcedThemes { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>這個檔所屬的 App 寫死的主題（"Light"／"Dark"），沒有就是 null。看最近的那個 App 資料夾。</summary>
        internal string? ForcedThemeOf(string file)
        {
            var full = Path.GetFullPath(file);
            string? best = null;
            foreach (var dir in ForcedThemes.Keys)
                if (full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && (best is null || dir.Length > best.Length))
                    best = dir;
            return best is null ? null : ForcedThemes[best];
        }

        public static Context Empty { get; } = new();

        public static Context Build(IEnumerable<string> files)
        {
            var ctx = new Context();
            var docs = new List<(string File, XDocument Doc)>();
            foreach (var f in files)
            {
                try { docs.Add((f, SafeXml.Load(f))); }
                catch { continue; }
            }
            ctx._appDirs.AddRange(docs.Where(d => d.Doc.Root?.Name.LocalName == "Application")
                .Select(d => Path.GetDirectoryName(Path.GetFullPath(d.File))!).Distinct(StringComparer.OrdinalIgnoreCase));

            var keyed = new Dictionary<string, Dictionary<string, (bool Sets, string? BasedOn, HashSet<string>? Normal)>>(StringComparer.OrdinalIgnoreCase);
            var implicitStyles = new List<(string Scope, string Type, bool Sets, string? BasedOn, HashSet<string>? Normal)>();
            Scope ScopeNamed(string s) => ctx._scopes.TryGetValue(s, out var x) ? x : ctx._scopes[s] = new Scope();
            foreach (var (f, doc) in docs)
            {
                var scope = ctx.ScopeOf(f);
                foreach (var s in doc.Descendants().Where(e => e.Name.LocalName == "Style"))
                {
                    var type = TypeName(s.Attribute("TargetType")?.Value);
                    var sets = SetsBackground(s);
                    var basedOn = StaticKey(s.Attribute("BasedOn")?.Value);
                    var normal = NormalSetters(StyleVsm(s))?.Select(n => n.Property).Where(ColourProps.Contains).ToHashSet(StringComparer.Ordinal);
                    if ((s.Attribute(XName.Get("Key", X2009)) ?? s.Attribute(XName.Get("Key", X2006))) is { } key)
                    {
                        if (!keyed.TryGetValue(scope, out var map)) keyed[scope] = map = new(StringComparer.Ordinal);
                        map[key.Value] = (sets, basedOn, normal);
                    }
                    else if (type is not null)
                    {
                        implicitStyles.Add((scope, type, sets, basedOn, normal));
                        ScopeNamed(scope).ImplicitTypes.Add(type);
                    }
                }
            }
            // BasedOn 先找自己的 App，再找共用區
            (bool Sets, string? BasedOn, HashSet<string>? Normal)? Base(string scope, string key)
                => keyed.TryGetValue(scope, out var own) && own.TryGetValue(key, out var b) ? b
                 : keyed.TryGetValue("", out var shared) && shared.TryGetValue(key, out b) ? b : null;
            // BasedOn 鏈的深度有上限（2026-12-26 攻擊面分析 F303）：每一個樣式都各自往上走一次，N 層的鏈是 N² 步，
            // 被掃的分支寫一條幾萬層的鏈就能讓稽核跑很久。上限跟 WPF 那條路同一個（StyleIndex.MaxBasedOnDepth），
            // 超過的部分當成「專案外的基底」—— 跟 Base 找不到時同一個答案（往「不知道」那邊錯，同 MergeChain）。
            // seen 收的正是走過的鍵，所以它的大小就是深度；真實專案的鏈是個位數層
            bool Chain(string scope, bool sets, string? basedOn)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                while (!sets && basedOn is not null && seen.Count < StyleIndex.MaxBasedOnDepth && seen.Add(basedOn)
                       && Base(scope, basedOn) is { } b)
                    (sets, basedOn) = (b.Sets, b.BasedOn);
                return sets;
            }
            // 視覺狀態整組是一個屬性：鏈上第一份宣告了 VisualStateGroups 的樣式說了算
            HashSet<string>? NormalChain(string scope, HashSet<string>? normal, string? basedOn)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                while (normal is null && basedOn is not null && seen.Count < StyleIndex.MaxBasedOnDepth && seen.Add(basedOn)
                       && Base(scope, basedOn) is { } b)
                    (normal, basedOn) = (b.Normal, b.BasedOn);
                return normal;
            }
            foreach (var (scope, map) in keyed)
                foreach (var (k, (sets, basedOn, normal)) in map)
                {
                    if (Chain(scope, sets, basedOn)) ScopeNamed(scope).KeyedBackground.Add(k);
                    if (NormalChain(scope, normal, basedOn) is { Count: > 0 } n) ScopeNamed(scope).KeyedNormal[k] = n;
                }
            foreach (var (scope, type, sets, basedOn, normal) in implicitStyles)
            {
                if (Chain(scope, sets, basedOn)) ScopeNamed(scope).ImplicitBackground.Add(type);
                // 隱含樣式自己宣告的視覺狀態被降級（輸給元素自己寫的值），只有 BasedOn 來的保有全權 —— 見 NormalSetters
                if (normal is null && NormalChain(scope, null, basedOn) is { Count: > 0 } n)
                {
                    var sc = ScopeNamed(scope);
                    if (!sc.ImplicitNormal.TryGetValue(type, out var all)) sc.ImplicitNormal[type] = all = new(StringComparer.Ordinal);
                    all.UnionWith(n);
                }
            }
            foreach (var dir in ctx._appDirs)
                if (ForcedThemeIn(dir) is { } forced) ctx.ForcedThemes[dir] = forced;
            return ctx;
        }

        /// <summary>這個 App 資料夾底下的 C# 寫死了哪一個主題（見 <see cref="ForcedThemes"/>）。</summary>
        private static string? ForcedThemeIn(string appDir)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            IEnumerable<string> cs;
            // ⚠ 不進連結、不讀連結的檔（同 PaletteDetector.EnumerateFiles 的理由：指到 repo 外面的 junction）
            try { cs = PaletteDetector.EnumerateFiles(appDir, "*.cs").ToList(); }
            catch { return null; }
            foreach (var f in cs)
            {
                var rel = Path.GetRelativePath(appDir, f).Replace('\\', '/');
                if (rel.Split('/').Any(seg => seg is "bin" or "obj" or ".git")) continue;
                string text;
                try { text = File.ReadAllText(f); }
                catch { return null; }   // 讀不到的程式碼可能正是設主題的那一支：不猜
                // 「這一行在比對點之前有沒有 //」一路往前掃著記，不每一筆都把行首到比對點複製一份（2026-12-25 資安掃描：
                // 一整行重複 k 次的指派是 k × 行長）。判斷跟舊版逐字相同：兩個斜線都要在比對點之前、同一行
                var scanned = 0;
                var lineStart = 0;
                var commented = false;
                foreach (Match m in UserAppThemeAssignment().Matches(text))
                {
                    for (; scanned < m.Index; scanned++)
                    {
                        if (text[scanned] == '\n') { lineStart = scanned + 1; commented = false; }
                        else if (!commented && text[scanned] == '/' && scanned > lineStart && text[scanned - 1] == '/') commented = true;
                    }
                    if (commented) continue;   // 註解掉的
                    seen.Add(m.Groups["v"].Success ? m.Groups["v"].Value : "?");
                    if (seen.Count > 1) break;   // 兩種以上就是「不知道」，後面不用再看
                }
                if (seen.Count > 1) break;
            }
            return seen.Count == 1 && seen.Single() is "Light" or "Dark" ? seen.Single() : null;
        }

        private static bool SetsBackground(XElement style) => Setters(style).Any(s =>
            s.Attribute("Property")?.Value.Trim() == "Background" && s.Attribute("Value")?.Value.Trim() is not ("{x:Null}" or ""));
    }

    private static readonly HashSet<string> ColourProps = new(StringComparer.Ordinal) { "TextColor", "BackgroundColor", "Background" };

    /// <summary>樣式自己宣告的 <c>VisualStateManager.VisualStateGroups</c>（那個 Setter），沒有就是 null。</summary>
    private static XElement? StyleVsm(XElement style)
        => Setters(style).FirstOrDefault(s => s.Attribute("Property")?.Value.Trim().EndsWith("VisualStateGroups", StringComparison.Ordinal) == true);

    /// <summary>元素自己寫的 <c>&lt;VisualStateManager.VisualStateGroups&gt;</c>，沒有就是 null。</summary>
    private static XElement? ElementVsm(XElement e)
        => e.Elements().FirstOrDefault(c => c.Name.LocalName.EndsWith(".VisualStateGroups", StringComparison.Ordinal));

    /// <summary>
    /// 視覺狀態 <c>Normal</c> 裡設在元素自己身上的 Setter（有 <c>TargetName</c> 的是別的元素，不算）。
    /// <paramref name="vsm"/> 是 null（根本沒宣告視覺狀態）回 null；宣告了但 Normal 什麼都沒設回空的。
    ///
    /// <para>⚠ 為什麼 Normal 要算進「平常的樣子」：MAUI 的 <c>SetterSpecificity</c>（dotnet/maui main，2026-12-22 讀過）
    /// 把視覺狀態設的值放在最高的位元組，**高過元素自己寫的值** —— 元素自己寫的視覺狀態、具名樣式（<c>Style="{StaticResource …}"</c>）
    /// 的、以及隱含樣式從 <c>BasedOn</c> 繼承來的都是這樣。</para>
    /// <para>⚠ **隱含樣式自己宣告的那一份例外**（同一個檔，dotnet/maui#18103）：它被降到元素自己寫的值底下，只贏過樣式的一般 Setter。
    /// 第一版一律當成贏，dotnet/maui 的語料一口氣少了 310 組配對（元素自己寫的 <c>BackgroundColor="Red"</c> 被丟掉）。</para>
    /// <para>語料實查：maui-samples 的 PointOfSale 把按鈕的底色只寫在 Normal 狀態裡，不讀它的話字被配到頁面的底色上。</para>
    /// </summary>
    /// <para>⚠ 一次走完，不重掃（2026-12-25 資安掃描）：舊版先列出底下**每一個** Normal 狀態、再把每一個的整棵子樹各走一遍，
    /// 而 Lower 對每一個元素與每一個樣式都問一次 —— 一層套一層的視覺狀態是立方。現在找到一個 Normal 之後只收它自己的 Setter：
    /// 不往裡面再找 Normal，也不進巢狀的 <c>*.VisualStateGroups</c> 與 <c>Style</c>（那是別的元素的狀態，不是這個元素的）。</para>
    private static List<(string Property, string Value)>? NormalSetters(XElement? vsm)
    {
        if (vsm is null) return null;
        var result = new List<(string Property, string Value)>();
        var stack = new Stack<XElement>();
        PushChildren(stack, vsm);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (d.Name.LocalName == "VisualState"
                && ((d.Attribute(XName.Get("Name", X2009)) ?? d.Attribute(XName.Get("Name", X2006)) ?? d.Attribute("Name"))?.Value.Trim() == "Normal"))
            {
                OwnSettersOf(d, result);
                continue;
            }
            PushChildren(stack, d);
        }
        return result;
    }

    /// <summary>一個 Normal 狀態裡設在元素自己身上的 Setter（文件順序），不進別的元素的視覺狀態與樣式。</summary>
    private static void OwnSettersOf(XElement state, List<(string Property, string Value)> into)
    {
        var stack = new Stack<XElement>();
        PushChildren(stack, state);
        while (stack.Count > 0)
        {
            var s = stack.Pop();
            var name = s.Name.LocalName;
            if (name == "Setter" && s.Attribute("TargetName") is null
                && (s.Attribute("Property")?.Value.Trim() ?? "") is { Length: > 0 } p && (s.Attribute("Value")?.Value ?? "") is { Length: > 0 } v)
                into.Add((p, v));
            if (name == "Style" || name.EndsWith(".VisualStateGroups", StringComparison.Ordinal)) continue;
            PushChildren(stack, s);
        }
    }

    /// <summary>子元素倒著推進堆疊，彈出來就是文件順序。</summary>
    private static void PushChildren(Stack<XElement> stack, XElement parent)
    {
        var children = parent.Elements().ToList();
        for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
    }

    /// <summary>樣式自己的 Setter（直接子元素與 <c>Style.Setters</c> 裡的）—— 不含視覺狀態裡的。</summary>
    private static IEnumerable<XElement> Setters(XElement style)
        => style.Elements().SelectMany(c => c.Name.LocalName.EndsWith(".Setters", StringComparison.Ordinal) ? c.Elements() : [c])
                .Where(s => s.Name.LocalName == "Setter");

    private static string? TypeName(string? targetType)
    {
        if (string.IsNullOrWhiteSpace(targetType)) return null;
        var t = targetType.Trim();
        if (t.StartsWith('{')) t = t.TrimStart('{').TrimEnd('}').Replace("x:Type", "", StringComparison.Ordinal).Trim();
        var colon = t.LastIndexOf(':');
        return colon >= 0 ? t[(colon + 1)..] : t;
    }

    private static string? StaticKey(string? value)
    {
        if (value is null) return null;
        var v = value.Trim();
        foreach (var head in new[] { "{StaticResource ", "{DynamicResource " })
            if (v.StartsWith(head, StringComparison.Ordinal) && v.EndsWith('}'))
                return v[head.Length..^1].Trim();
        return null;
    }

    /// <summary>
    /// <c>ApplyToDerivedTypes="True"</c> 的隱含樣式套到哪些衍生型別。只列範本與語料上真的靠它上底色的那一個：
    /// 範本的 <c>Styles.xaml</c> 是 <c>&lt;Style TargetType="Page" ApplyToDerivedTypes="True"&gt;</c> 設頁面底色，
    /// 而畫面幾乎都是 <c>ContentPage</c>。⚠ 不展開成「所有 View」：那會讓一份 <c>VisualElement</c> 的樣式蓋到每一個元素，
    /// 而這支工具的隱含樣式只按型別名找，蓋錯了就是拿別人的顏色評分。
    /// </summary>
    private static readonly Dictionary<string, string[]> DerivedTypes = new(StringComparer.Ordinal)
    {
        ["Page"] = ["ContentPage"],
    };

    /// <summary><c>UserAppTheme = …</c> 的指派（<c>==</c> 不算）；值是 <c>AppTheme.Light／Dark／Unspecified</c> 時抓出名字，其餘（變數、運算式）抓不到。</summary>
    [GeneratedRegex(@"\bUserAppTheme\s*=(?!=)\s*(?:(?:global::)?(?:Microsoft\.Maui\.)?(?:ApplicationModel\.)?AppTheme\.(?<v>Light|Dark|Unspecified)\b)?")]
    private static partial Regex UserAppThemeAssignment();

    /// <summary>
    /// 把一份 MAUI 文件就地改成這支工具讀得懂的形狀。只在稽核 MAUI 的那一次呼叫。
    /// <paramref name="file"/> 用來找它所屬的 App 有沒有寫死主題。
    /// </summary>
    private static bool HasImage(XElement e) =>
        e.Attribute("BackgroundImageSource") is { Value.Length: > 0 }
        || e.Element(XName.Get(e.Name.LocalName + ".BackgroundImageSource", e.Name.NamespaceName)) is not null;

    public static void Lower(XDocument doc, Context ctx, string? file = null)
    {
        if (doc.Root is null) return;
        var forced = file is null ? null : ctx.ForcedThemeOf(file);
        // ApplyToDerivedTypes 的複製等整份處理完才做：父元素比子元素先走到，太早複製會拿到還沒改好的 Setter
        var derivedCopies = new List<(XElement Style, string Type)>();
        var all = doc.Root.DescendantsAndSelf().ToList();
        // 哪些元素在某個 Style 裡面：一次算完（父元素一定先出現），不對每個 Setter 往上走到根（2026-12-25 資安掃描：
        // 一長串巢狀的 Setter 是 D²）。在任何改動之前算，Style 這個名字在下面的迴圈裡不會被改
        var inStyle = new HashSet<XElement>(ReferenceEqualityComparer.Instance);
        foreach (var e in all)
            if (e.Parent is { } par && (par.Name.LocalName == "Style" || inStyle.Contains(par))) inStyle.Add(e);
        foreach (var e in all)
        {
            // 寫死主題的 App：AppThemeBinding 只剩那一側（另一側執行時不存在）
            if (forced is not null)
                foreach (var a in e.Attributes())
                    if (AppTheme(a.Value) is { Ok: true } atb && (forced == "Dark" ? atb.Dark : atb.Light) is { } only)
                        a.Value = only;

            // x: 是 2009 版的 URI；這支工具到處用 2006 版的 XName 找 x:Key／x:Name
            foreach (var a in e.Attributes().Where(a => a.Name.NamespaceName == X2009).ToList())
            {
                a.Remove();
                e.SetAttributeValue(XName.Get(a.Name.LocalName, X2006), a.Value);
            }
            foreach (var a in e.Attributes().Where(a => a.IsNamespaceDeclaration && a.Value == X2009).ToList())
                a.Value = X2006;

            // 屬性元素：<Label.TextColor>、<Grid.BackgroundColor>
            var local = e.Name.LocalName;
            var dot = local.IndexOf('.');
            if (dot > 0)
            {
                var prop = local[(dot + 1)..];
                if (prop == "TextColor") e.Name = XName.Get(local[..dot] + ".Foreground", e.Name.NamespaceName);
                else if (prop == "BackgroundColor" && e.Parent is { } owner)
                {
                    if (owner.Attribute("Background") is null && owner.Element(XName.Get(local[..dot] + ".Background", e.Name.NamespaceName)) is null
                        && !HasImage(owner) && !StyleSetsBackground(owner, ctx, file))
                        e.Name = XName.Get(local[..dot] + ".Background", e.Name.NamespaceName);
                    else e.Remove();
                }
                continue;
            }

            if (local == "Style") { LowerStyle(e, ctx, file, derivedCopies); continue; }
            if (local == "Setter")
            {
                // 樣式裡的 Setter 由 LowerStyle 處理；這裡只剩元素自己的視覺狀態那幾個
                if (!inStyle.Contains(e) && e.Attribute("Property") is { } sp)
                    sp.Value = sp.Value.Trim() switch { "TextColor" => "Foreground", "BackgroundColor" => "Background", var o => o };
                continue;
            }

            // 視覺狀態 Normal 贏過元素自己寫的值（見 NormalSetters）
            if (NormalSetters(ElementVsm(e)) is { } own)
            {
                foreach (var (prop, value) in own.Where(n => ColourProps.Contains(n.Property)))
                    e.SetAttributeValue(prop, value);
            }
            else
            {
                var styleKey = e.Attribute("Style")?.Value is { } st ? StaticKey(st) ?? "\0unreadable" : null;
                var normal = ctx.NormalProps(file, styleKey, local);
                if (normal.Contains("TextColor")) e.Attribute("TextColor")?.Remove();
                if (normal.Contains("Background")) { e.Attribute("Background")?.Remove(); e.Attribute("BackgroundColor")?.Remove(); }
                else if (normal.Contains("BackgroundColor")) e.Attribute("BackgroundColor")?.Remove();
            }

            Rename(e, "TextColor", "Foreground");
            // Page：Background 筆刷 > 圖片 > BackgroundColor。要在 BackgroundColor 改名之前判斷 ——
            // 改名之後 Background 就有值了，圖片會被當成沒寫（第一版就是這樣，測試抓到的）
            var image = HasImage(e) && e.Attribute("Background") is null && !StyleSetsBackground(e, ctx, file);
            if (e.Attribute("BackgroundColor") is { } bc)
            {
                bc.Remove();
                if (!image && e.Attribute("Background") is null && !StyleSetsBackground(e, ctx, file))
                    e.SetAttributeValue("Background", bc.Value);
            }
            if (image) e.SetAttributeValue("Background", "{Binding BackgroundImageSource}");
        }
        foreach (var (style, type) in derivedCopies)
        {
            var copy = new XElement(style);
            copy.SetAttributeValue("TargetType", type);
            copy.SetAttributeValue("ApplyToDerivedTypes", null);
            style.AddAfterSelf(copy);
        }
    }

    private static void Rename(XElement e, string from, string to)
    {
        if (e.Attribute(from) is not { } a) return;
        a.Remove();
        if (e.Attribute(to) is null) e.SetAttributeValue(to, a.Value);
    }

    /// <summary>這個元素套到的樣式（具名的，或沒寫 Style 時的隱含樣式）有沒有設 <c>Background</c> 筆刷。</summary>
    private static bool StyleSetsBackground(XElement e, Context ctx, string? file)
    {
        if (e.Attribute("Style")?.Value is { } style)
            return StaticKey(style) is { } k ? ctx.KeyedSetsBackground(file, k) : true;   // 讀不懂的 Style：當成可能設了（讓位，往讀不準那邊）
        return ctx.ImplicitSetsBackground(file, e.Name.LocalName);
    }

    private static void LowerStyle(XElement style, Context ctx, string? file, List<(XElement Style, string Type)> derivedCopies)
    {
        // 視覺狀態 Normal 的顏色就是平常的樣子：搬成樣式的基礎 Setter（蓋過同名的那一個）
        if (NormalSetters(StyleVsm(style)) is { } normal)
            foreach (var (prop, value) in normal.Where(n => ColourProps.Contains(n.Property)))
            {
                foreach (var old in Setters(style).Where(s => s.Attribute("Property")?.Value.Trim() is { } p
                             && (p == prop || (prop == "Background" && p == "BackgroundColor"))).ToList())
                    old.Remove();
                style.Add(new XElement(XName.Get("Setter", style.Name.NamespaceName), new XAttribute("Property", prop), new XAttribute("Value", value)));
            }
        var setsBackground = Setters(style).Any(s => s.Attribute("Property")?.Value.Trim() == "Background")
            || StaticKey(style.Attribute("BasedOn")?.Value) is { } b && ctx.KeyedSetsBackground(file, b);
        // 樣式裡每一個 Setter（含視覺狀態裡的）：Property 改名
        foreach (var s in style.Descendants().Where(d => d.Name.LocalName == "Setter").ToList())
        {
            if (s.Attribute("Property") is not { } p) continue;
            var name = p.Value.Trim();
            if (name == "TextColor") p.Value = "Foreground";
            else if (name == "BackgroundColor")
            {
                // 同一份樣式（或它的 BasedOn）設了 Background 筆刷 → BackgroundColor 從來不會被用到
                if (setsBackground && IsStyleSetter(s, style)) s.Remove();
                else p.Value = "Background";
            }
        }
        // ApplyToDerivedTypes：複製一份給衍生型別（那個型別自己有隱含樣式的不蓋）。
        // ⚠ 只收直接放在資源集合裡的（2026-12-25 資安掃描）：隱含樣式本來就只有那種；舊版連巢狀在別的 Style 裡的也收，
        //   D 層巢狀就把整串子樹複製 D 次（D²/2 個元素留在文件裡，下游每一段再各掃一次）
        if (style.Parent is { } holder
            && (holder.Name.LocalName == "ResourceDictionary" || holder.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal))
            && style.Attribute(XName.Get("Key", X2006)) is null && style.Attribute(XName.Get("Key", X2009)) is null
            && style.Attribute("ApplyToDerivedTypes")?.Value.Trim().Equals("True", StringComparison.OrdinalIgnoreCase) == true
            && TypeName(style.Attribute("TargetType")?.Value) is { } type
            && DerivedTypes.TryGetValue(type, out var derived))
        {
            foreach (var d in derived.Where(d => !ctx.HasImplicit(file, d)))
                derivedCopies.Add((style, d));
        }
    }

    private static bool IsStyleSetter(XElement setter, XElement style)
        => setter.Parent == style || (setter.Parent?.Parent == style && setter.Parent.Name.LocalName.EndsWith(".Setters", StringComparison.Ordinal));
}
