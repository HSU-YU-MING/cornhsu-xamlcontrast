using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XamlContrast.Core;

/// <summary>
/// Avalonia 的**選擇器樣式**（<c>&lt;Style Selector="Button.Flat"&gt;</c>）—— WPF 沒有對應的東西。
///
/// <para>為什麼一定要讀它（2026-12-10 在 SukiUI 上實查到的**假警報**，不是功能缺口）：
/// <c>SukiUI/Controls/Standard/TextInput/TextBox/TextBox.axaml:96</c> 的 <c>Foreground="White"</c> 住在
/// <c>&lt;Button Classes="Rounded Flat"&gt;</c> 裡面，而 <c>Button.axaml:330</c> 的
/// <c>&lt;Style Selector="^.Flat"&gt;</c> 把那顆按鈕的 <c>Background</c> 設成強調色。
/// 工具讀不到選擇器樣式，於是那顆按鈕被當成「沒有底」、字色被配到**祖父層**的
/// <c>{SukiStrongBackground}</c>，報出 light 1.03:1 的 <c>light-fails</c> ——
/// 手算過兩個比值都跟工具一致，<b>錯的不是算術，是它配到了一個執行期不存在的底</b>。</para>
///
/// <para>⚠ 所以這一段的門檻是**誠實**，不是能力：憲法容忍「漏看」，不容忍「謊報」。
/// 算不出來的時候要停下來記 unresolved，<b>不可以穿透到祖先</b> —— 穿透得到的那個數字是編的。</para>
///
/// <para><b>實查的形狀</b>（455 個檔、2066 個選擇器；SukiUI 219、Avalonia 內建主題 167、官方範例 69）：
/// 含 <c>/template/</c> 1404、以 <c>^</c> 開頭 1734、含偽類 1124、含 <c>#Name</c> 1248、
/// 含 <c>.Class</c> 312、含 <c>&gt;</c> 僅 35。真正**直接畫在主體上**的畫底／字色選擇器 254 個，
/// 而它們幾乎全是 <c>^.Class</c>（<c>.Accent</c> 14、<c>.Success</c>／<c>.Warning</c>／<c>.Danger</c> 各 9…）
/// 與 <c>^:pseudo</c>（<c>:pointerover</c>、<c>:pressed</c>、<c>:checked</c>…）兩族。</para>
///
/// <para>⚠ <b>偽類是「狀態」，不是基礎外觀，所以刻意不讓它把基礎狀態變成不可知。</b>
/// 1124 個選擇器帶偽類 —— 把它們算進不確定的話，幾乎每個控制項都會變成 unresolved，
/// 那就是「永遠開火的閘門會被關掉」（憲法第 4 條）。WPF 那邊的觸發態走的是逐狀態路徑，
/// 不是把基礎狀態丟掉，這裡照同一條規矩。</para>
/// </summary>
internal static partial class AvaloniaStyles
{
    /// <summary>
    /// 一個解析過的選擇器。<see cref="Resolvable"/> 是 false 代表這支工具**讀不懂它選到誰**
    /// （<c>/template/</c>、<c>#Name</c>、組合器、屬性選擇器、<c>:not()</c>）——
    /// 那種選擇器只能讓答案變成「不知道」，永遠不能拿來當一個確定的值。
    /// </summary>
    internal sealed record Selector(
        string? Type,
        string[] Classes,
        bool Resolvable,
        bool IsState,
        bool Template,
        string Raw)
    {
        /// <summary>沒有型別也沒有 class 的選擇器（例如整份 <c>/template/</c> 被剝掉之後）選到所有東西。</summary>
        internal bool Universal => Type is null && Classes.Length == 0;
    }

    // 型別名可以帶命名空間前綴（suki|SukiWindow）或點號命名空間（在 Avalonia 裡兩種都看得到）
    [GeneratedRegex(@"^(?:(?<ns>[A-Za-z_][\w.]*)\|)?(?<t>[A-Za-z_]\w*)")]
    private static partial Regex SubjectType();

    [GeneratedRegex(@"\.(?<c>[A-Za-z_][\w-]*)")]
    private static partial Regex ClassToken();

    /// <summary>
    /// 把一個 <c>Selector</c> 屬性解析成一到多個 <see cref="Selector"/>（逗號分隔是「或」）。
    ///
    /// <para><paramref name="parents"/> 是外層 <c>&lt;Style&gt;</c>／<c>&lt;ControlTheme&gt;</c> 的主體：
    /// Avalonia 的 <c>^</c> 指的就是它（1734 個選擇器這樣寫，是最常見的形狀）。外層有好幾個主體時
    /// 每一個各展開一次。</para>
    /// </summary>
    /// <para>⚠ 展開有上限（<see cref="MaxSubjects"/>，2026-12-25 資安掃描）：<c>^,^,^,^</c> 每一層把外層的主體乘一次，
    /// 九層巢狀、每層十個 <c>^</c> 就是十億個選擇器 —— 幾百 bytes 的檔把記憶體吃光。超過上限的整條選擇器記成
    /// **讀不懂**（<see cref="Selector.Resolvable"/> 是 false），往「不知道」那邊錯，不是挑前幾個。真實的主題一條選擇器只有幾個主體。</para>
    internal static List<Selector> Parse(string? selector, IReadOnlyList<Selector>? parents)
    {
        var outp = new List<Selector>();
        if (string.IsNullOrWhiteSpace(selector)) return outp;

        foreach (var oneRaw in SplitTopLevel(selector))
        {
            var one = oneRaw.Trim();
            if (one.Length == 0) continue;

            // ^ = 外層的主體。外層不知道是誰的話，這條選擇器就讀不懂
            if (one.StartsWith('^'))
            {
                var tail = one[1..];
                if (parents is null || parents.Count == 0)
                {
                    if (outp.Count + 1 > MaxSubjects) return [Unreadable(selector)];
                    outp.Add(Unreadable(one));
                    continue;
                }
                if (outp.Count + parents.Count > MaxSubjects) return [Unreadable(selector)];
                foreach (var p in parents)
                {
                    var s = ParseOne(tail, p);
                    outp.Add(s with { Raw = one });
                }
                continue;
            }
            if (outp.Count + 1 > MaxSubjects) return [Unreadable(selector)];
            outp.Add(ParseOne(one, null));
        }
        return outp;
    }

    /// <summary>一個 <c>Selector</c> 屬性最多展開成幾個主體（見 <see cref="Parse"/>）。</summary>
    internal const int MaxSubjects = 256;

    private static Selector Unreadable(string raw) => new(null, [], Resolvable: false, IsState: false, Template: false, raw);

    /// <summary>一條選擇器（已經去掉 <c>^</c>）。<paramref name="inherited"/> 是 <c>^</c> 帶進來的主體。</summary>
    private static Selector ParseOne(string text, Selector? inherited)
    {
        var template = text.Contains("/template/", StringComparison.Ordinal);
        // /template/ 之後講的是模板內部的元素，不是主體 —— 主體仍然是前半段
        var subject = template ? text[..text.IndexOf("/template/", StringComparison.Ordinal)] : text;
        subject = subject.Trim();

        // 偽類先剝掉再讀型別與 class（:pointerover 不是 class）
        var (bare, state) = StripPseudoClasses(subject);
        // 讀不懂選到誰的記號：#Name、屬性選擇器、:not()、組合器（> 或空白分隔的後代）
        var unreadable =
            subject.Contains('#', StringComparison.Ordinal) ||
            subject.Contains('[', StringComparison.Ordinal) ||
            subject.Contains(":not", StringComparison.Ordinal) ||
            subject.Contains('>', StringComparison.Ordinal) ||
            Descendant().IsMatch(subject);
        var type = inherited?.Type;
        var classes = new List<string>(inherited?.Classes ?? []);

        var m = SubjectType().Match(bare);
        if (m.Success) type = m.Groups["t"].Value;
        foreach (Match c in ClassToken().Matches(bare)) classes.Add(c.Groups["c"].Value);

        var inheritedBad = inherited is { Resolvable: false };
        return new Selector(
            type,
            classes.Distinct(StringComparer.Ordinal).ToArray(),
            // ⚠ /template/ 永遠不是「這個元素自己的 Background」：它畫的是模版內部某一層，
            //   而那一層跟內容位置的關係靜態看不到（WPF 那邊同一件事記 template-painted）。
            Resolvable: !unreadable && !inheritedBad && !template,
            IsState: state || (inherited?.IsState ?? false),
            Template: template || (inherited?.Template ?? false),
            text);
    }

    /// <summary>
    /// 剝掉偽類（<c>:name</c> 或 <c>:name(…)</c>），回剝完的字串與「有沒有偽類」。
    /// 結果等同舊的 <c>:[A-Za-z][\w-]*(?:\([^)]*\))?</c> 的 <c>Replace</c> 與 <c>IsMatch</c>。
    /// ⚠ 不用那條正則（2026-12-25 資安掃描）：每一個沒有收尾的 <c>:a(</c> 都讓 <c>[^)]*</c> 掃到字串尾，
    ///   一長串 <c>:a(:a(:a(…</c> 是二次方。這裡記住「下一個 <c>)</c> 在哪」，整條字串只往前掃一次。
    /// </summary>
    internal static (string Bare, bool Any) StripPseudoClasses(string s)
    {
        if (s.IndexOf(':') < 0) return (s, false);
        var sb = new System.Text.StringBuilder(s.Length);
        var any = false;
        var nextClose = -2;   // -2 = 還沒找過；-1 = 後面沒有 ')'；其餘 = 上次找到的 ')'（在它之前不會有別的 ')'）
        var i = 0;
        while (i < s.Length)
        {
            if (s[i] == ':' && i + 1 < s.Length && char.IsAsciiLetter(s[i + 1]))
            {
                var j = i + 2;
                while (j < s.Length && (TypeNames.IsWordChar(s[j]) || s[j] == '-')) j++;
                if (j < s.Length && s[j] == '(')
                {
                    if (nextClose == -2 || (nextClose >= 0 && nextClose < j)) nextClose = s.IndexOf(')', j);
                    if (nextClose >= 0) j = nextClose + 1;
                }
                any = true;
                i = j;
                continue;
            }
            sb.Append(s[i]);
            i++;
        }
        return (sb.ToString(), any);
    }

    // 「Button TextBlock」這種空白分隔的後代選擇器（剝掉偽類與 /template/ 之後還有空白）
    [GeneratedRegex(@"[A-Za-z_)\]]\s+[.#A-Za-z_]")]
    private static partial Regex Descendant();

    /// <summary>逗號分隔，但不切在括號裡面（<c>:is(Button, TextBlock)</c>）。</summary>
    private static List<string> SplitTopLevel(string s)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']') { if (depth > 0) depth--; }
            else if (c == ',' && depth == 0) { parts.Add(s[start..i]); start = i + 1; }
        }
        parts.Add(s[start..]);
        return parts;
    }

    /// <summary>
    /// 這個選擇器選得到這個元素嗎（只問基礎外觀：型別與 class）。
    /// ⚠ 只在 <see cref="Selector.Resolvable"/> 為真時才該拿來當確定的答案。
    /// </summary>
    internal static bool Matches(Selector s, string type, IReadOnlySet<string> classes)
    {
        if (s.Type is { } t && !type.Equals(t, StringComparison.Ordinal) && !type.EndsWith("." + t, StringComparison.Ordinal))
            return false;
        foreach (var c in s.Classes)
            if (!classes.Contains(c)) return false;
        return true;
    }

    /// <summary>
    /// 這個選擇器**有可能**選到這個元素嗎 —— 讀不懂的選擇器用這個問。
    /// 型別對得上（或它沒指定型別）就算可能：往「可能」那邊錯只會讓更多組變成不知道，
    /// 往另一邊錯會編造一個底（憲法：誠實的不確定勝過篤定的錯誤）。
    /// </summary>
    internal static bool CouldMatch(Selector s, string type)
        => s.Type is not { } t || type.Equals(t, StringComparison.Ordinal) || type.EndsWith("." + t, StringComparison.Ordinal);

    /// <summary>
    /// 元素身上的 class。Avalonia 有兩種寫法：<c>Classes="Rounded Flat"</c>（空白分隔）與
    /// <c>Classes.Flat="True"</c>（每個 class 一個屬性，值是布林）。
    /// ⚠ <c>Classes.Flat="{Binding X}"</c> 執行期才知道 —— 當成**有**那個 class（往「可能被畫」那邊錯）。
    /// </summary>
    internal static HashSet<string> ClassesOf(XElement el)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in el.Attributes())
        {
            var n = a.Name.LocalName;
            if (n == "Classes")
            {
                foreach (var c in a.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    set.Add(c);
            }
            else if (n.StartsWith("Classes.", StringComparison.Ordinal) && n.Length > 8)
            {
                // 寫死 false 的不算；讀不懂的值算有
                if (!a.Value.Equals("False", StringComparison.OrdinalIgnoreCase)) set.Add(n[8..]);
            }
        }
        return set;
    }
}
