using System.Xml.Linq;

namespace XamlContrast.Core;

/// <summary>這個元素的某個顏色屬性由選擇器樣式給了什麼。</summary>
/// <param name="Value">讀得出來的那個值（<c>{DynamicResource K}</c>、<c>#AARRGGBB</c>…）；null = 沒有人畫。</param>
/// <param name="Ambiguous">
/// true = <b>可能被畫，但這支工具算不出來是什麼</b>。
/// ⚠ 這一格是整段的重點：它為真的時候**絕對不可以穿透到祖先**。
/// 穿透得到的那個底在執行期不存在，而比值會看起來很篤定（SukiUI 的 light 1.03:1 就是這樣來的）。
/// </param>
/// <param name="Template">
/// true = 不確定的來源是 <c>/template/</c> 選擇器（畫的是控制項模板裡那一層）。
/// ⚠ 這一種**不是新概念**：它就是既有的 <c>template-painted</c> 盲區（WPF 那邊一樣有），
///   所以用既有那個原因回報，不要另立一個名字 —— 實測 SukiUI 的 109 筆不確定裡有 60 筆是
///   <c>GlassCard</c>，而它全部的變體都畫在 <c>/template/ Border.GlassCardBorderPartCard</c> 上。
///   混在一起會讓一個早就有名字的盲區看起來像這一版新增的問題。</param>
internal readonly record struct SelectorPaint(string? Value, bool Ambiguous, bool Template = false)
{
    internal static readonly SelectorPaint None = new(null, false);
    internal static readonly SelectorPaint Unknown = new(null, true);
    internal static readonly SelectorPaint UnknownTemplate = new(null, true, true);
    internal bool Known => Value is not null;
}

/// <summary>
/// Avalonia 選擇器樣式的索引：<c>型別 → 那些選擇器</c>，問的是「這個元素的底／字色被誰畫了」。
///
/// <para><b>為什麼是獨立一份、不是塞進 <see cref="StyleIndex"/></b>：Avalonia 的 <c>&lt;Style&gt;</c>
/// 不住在資源集合裡（它們在 <c>&lt;Styles&gt;</c> 或 <c>&lt;Control.Styles&gt;</c> 底下），
/// 所以 <c>StyleIndex</c> 的 <c>InResources</c> 那一刀本來就把它們全部濾掉 —— 要共用就得把那支
/// 一千多行、十幾個實測地雷的機器整台改掉，而 WPF 專案逐位元組不變是這一版的硬條件。
/// 這一份只在稽核 Avalonia 時建（<see cref="Empty"/> 是 WPF 專案拿到的東西，什麼都不做）。</para>
///
/// <para>⚠ <b>ControlTheme 要分兩種</b>（2026-12-10 實查 386 個）：
/// <c>x:Key="{x:Type Button}"</c> 是那個型別的**預設主題**（262 個），套用到每個實例；
/// 具名的 <c>x:Key</c>（117 個）只在 <c>Theme="{StaticResource …}"</c> 引用處生效，而引用得到誰
/// 靜態追不出來 —— 所以它們畫的東西一律記成 <see cref="SelectorPaint.Unknown"/>，
/// <b>不是</b>拿來當值。把具名主題當成預設來用會對沒有引用它的控制項編出一個顏色。</para>
/// </summary>
internal sealed class AvaloniaStyleIndex
{
    /// <summary>WPF 專案拿到的空索引：永遠回「沒有人畫」，所以 WPF 那條路一個位元都不變。</summary>
    internal static readonly AvaloniaStyleIndex Empty = new();

    private const string Bg = "Background";

    private sealed record Entry(AvaloniaStyles.Selector Sel, string Prop, string Value, bool TrustedScope);

    // 指定了型別的選擇器按型別分；沒指定型別的（.Accent 這種）全部放在一起
    private readonly Dictionary<string, List<Entry>> _byType = new(StringComparer.Ordinal);
    private readonly List<Entry> _anyType = new();

    internal static AvaloniaStyleIndex Build(string root, DialectScope scope)
    {
        if (scope.Audited != DialectScope.Avalonia) return Empty;
        var idx = new AvaloniaStyleIndex();
        foreach (var f in PaletteDetector.EnumerateXaml(root, scope))
        {
            XDocument doc;
            try { doc = SafeXml.Load(f, LoadOptions.SetLineInfo); }
            catch { continue; }   // 壞檔由 Auditor 喊 parse failed，這裡不重複
            if (doc.Root is null) continue;
            foreach (var el in doc.Descendants())
                if (el.Name.LocalName is "Style" or "ControlTheme")
                    idx.Take(el);
            idx._subjects.Clear();   // 只在一份文件裡有用；留著會把每一份讀過的文件都抓在記憶體裡
        }
        return idx;
    }

    /// <summary>
    /// 這個 <c>&lt;Style&gt;</c>／<c>&lt;ControlTheme&gt;</c> 的 Setter 收進索引。
    /// <c>^</c> 要往上找外層的主體，所以主體是從祖先鏈現算的（而不是靠遞迴時傳下來）——
    /// 同一個節點不管從哪裡被走到，答案都一樣。
    /// </summary>
    private void Take(XElement el)
    {
        var subjects = SubjectsOf(el);
        if (subjects.Count == 0) return;
        var trusted = IsTrustedScope(el);

        foreach (var set in el.Elements().Where(e => e.Name.LocalName == "Setter"))
        {
            var prop = set.Attribute("Property")?.Value;
            if (prop is null) continue;
            // 只收畫在這段內容底下／畫字的那幾個（同 WPF 那邊的 IsBackdropProp 與 Foreground）
            if (prop is not ("Background" or "Foreground" or "Fill")) continue;
            var value = set.Attribute("Value")?.Value;
            // 元素寫法的 <Setter.Value> 讀不懂（漸層、VisualBrush）—— 當成「可能被畫、算不出來」
            var known = value is { Length: > 0 };
            foreach (var s in subjects)
                Add(new Entry(s, prop == "Fill" ? Bg : prop, known ? value! : "", trusted));
        }
    }

    private void Add(Entry e)
    {
        if (e.Sel.Type is { } t)
        {
            if (!_byType.TryGetValue(t, out var l)) _byType[t] = l = new List<Entry>();
            l.Add(e);
        }
        else _anyType.Add(e);
    }

    /// <summary>
    /// 這個節點的主體。<c>&lt;ControlTheme TargetType="X"&gt;</c> 是 X；
    /// <c>&lt;Style Selector="…"&gt;</c> 照選擇器解析，<c>^</c> 用外層的主體。
    /// </summary>
    /// <remarks>
    /// ⚠ 每個節點只算一次（<see cref="_subjects"/>，2026-12-25 資安掃描）：舊版每個巢狀 <c>&lt;Style&gt;</c> 都把祖先鏈
    ///   從頭重算一次，k 個 <c>&lt;Style Selector="^"/&gt;</c> 子樣式就把外層的選擇器重新解析 k 次；
    ///   加上 <c>^,^,^</c> 一層乘一次的展開，幾百 bytes 的檔就能長出上億個選擇器。展開的上限在 <see cref="AvaloniaStyles.Parse"/>。
    /// ⚠ ControlTheme 的型別名不用正則（舊的 <c>[A-Za-z_]\w*$</c> 沒有開頭錨點，長字串是二次方），見 <see cref="TypeNames"/>。
    /// </remarks>
    private List<AvaloniaStyles.Selector> SubjectsOf(XElement el)
    {
        if (_subjects.TryGetValue(el, out var known)) return known;
        List<AvaloniaStyles.Selector> subjects;
        if (el.Name.LocalName == "ControlTheme")
        {
            var tt = el.Attribute("TargetType")?.Value;
            subjects = tt is not null && TypeNames.TrailingIdentifier(tt) is { } name
                ? [new AvaloniaStyles.Selector(name, [], Resolvable: true, IsState: false, Template: false, tt)]
                : [];
        }
        else
        {
            var parentEl = el.Ancestors().FirstOrDefault(a => a.Name.LocalName is "Style" or "ControlTheme");
            var parents = parentEl is null ? null : SubjectsOf(parentEl);
            subjects = AvaloniaStyles.Parse(el.Attribute("Selector")?.Value, parents);
        }
        _subjects[el] = subjects;
        return subjects;
    }

    private readonly Dictionary<XElement, List<AvaloniaStyles.Selector>> _subjects = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// 這個樣式真的套用到「那個型別的每個實例」嗎。
    ///
    /// <para>false 的兩種：具名 <c>x:Key</c> 的 <see cref="AvaloniaStyleIndex"/> ControlTheme
    /// （只在被引用處生效，引用得到誰靜態追不出來），以及寫在某個控制項的
    /// <c>&lt;Control.Styles&gt;</c> 裡的（只管那一棵子樹 —— 範圍要用行號收，那是另一件事）。
    /// 兩種都只能讓答案變成「不知道」。</para>
    /// </summary>
    private static bool IsTrustedScope(XElement el)
    {
        foreach (var a in el.AncestorsAndSelf())
        {
            if (a.Name.LocalName == "ControlTheme")
            {
                var key = a.Attributes().FirstOrDefault(x => x.Name.LocalName == "Key")?.Value;
                // x:Key="{x:Type Button}" 是預設主題（262/386）；具名的只在引用處生效（117/386）
                if (key is null || !key.StartsWith("{x:Type", StringComparison.Ordinal)) return false;
            }
            // <Button.Styles> 這種屬性元素 = 區域樣式，只管那一棵子樹
            if (a.Name.LocalName.EndsWith(".Styles", StringComparison.Ordinal)) return false;
        }
        return true;
    }

    /// <summary>
    /// 這個元素的 <paramref name="prop"/> 被選擇器樣式畫成什麼。
    ///
    /// <para>規則，由嚴到寬：</para>
    /// <list type="number">
    /// <item>讀得懂、而且作用範圍可信的選擇器，值**一致** → 回那個值。</item>
    /// <item>那些值**不一致** → 不知道（執行期看樣式的合併順序，靜態不可知 —— 同 WPF 那邊的 <c>Agree</c>）。</item>
    /// <item>有讀不懂、或作用範圍不可信、或畫在模板裡的選擇器**可能**選到它 → 不知道。</item>
    /// <item>一個都沒有 → 沒有人畫（可以照舊穿透到祖先）。</item>
    /// </list>
    ///
    /// <para>⚠ <b>狀態（偽類）刻意不算</b>：實查 1124 個選擇器帶偽類，算進來的話幾乎每個控制項的
    /// 基礎狀態都會變成不知道 —— 那就是「永遠開火的閘門會被關掉」（憲法第 4 條）。
    /// 基礎狀態的答案就是沒有偽類那一條，WPF 那邊的觸發態也是這樣處理的。</para>
    /// </summary>
    internal SelectorPaint For(string type, IReadOnlySet<string> classes, string prop)
    {
        if (_byType.Count == 0 && _anyType.Count == 0) return SelectorPaint.None;

        var values = new HashSet<string>(StringComparer.Ordinal);
        var unknown = false;
        var unknownTemplate = false;

        foreach (var e in Candidates(type))
        {
            if (e.Prop != prop) continue;
            if (e.Sel.IsState) continue;                       // 狀態不動基礎外觀

            if (e.Sel.Resolvable && e.TrustedScope && e.Value.Length > 0)
            {
                if (AvaloniaStyles.Matches(e.Sel, type, classes)) values.Add(e.Value);
                continue;
            }
            // 讀不懂選到誰／範圍不可信／值讀不懂／畫在模板裡 —— 可能選到它就是不知道
            if (!AvaloniaStyles.CouldMatch(e.Sel, type)) continue;
            // ⚠ 分清楚不確定是哪一種：/template/ 是既有的 template-painted 盲區，
            //   其餘才是選擇器本身讀不懂（兩者使用者的下一步不一樣）
            if (e.Sel.Template) unknownTemplate = true; else unknown = true;
        }

        if (values.Count == 1 && !unknown && !unknownTemplate) return new SelectorPaint(values.Single(), false);
        // 讀不懂的選擇器優先：它比「模板裡那一層」更不確定（連選到誰都不知道）
        if (values.Count > 1 || unknown) return SelectorPaint.Unknown;
        if (unknownTemplate) return SelectorPaint.UnknownTemplate;
        return SelectorPaint.None;
    }

    private IEnumerable<Entry> Candidates(string type)
    {
        if (_byType.TryGetValue(type, out var exact)) foreach (var e in exact) yield return e;
        // 帶命名空間的型別名（suki|SukiWindow 收成 SukiWindow）已經在解析時剝掉前綴，
        // 但元素的型別名可能帶點號命名空間 —— 取最後一段再找一次
        var dot = type.LastIndexOf('.');
        if (dot >= 0 && _byType.TryGetValue(type[(dot + 1)..], out var tail)) foreach (var e in tail) yield return e;
        foreach (var e in _anyType) yield return e;
    }
}
