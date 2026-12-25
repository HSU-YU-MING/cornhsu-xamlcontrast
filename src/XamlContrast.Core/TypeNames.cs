using System.Globalization;

namespace XamlContrast.Core;

/// <summary>
/// 從 <c>TargetType</c> 取型別名的字串版（2026-12-25 資安掃描）。
///
/// <para>⚠ 為什麼不用正則：<c>Auditor</c> 與 <c>StyleIndex</c> 各有一份 <c>(?&lt;t&gt;\w+)\s*\}?\s*$</c>、
/// <c>AvaloniaStyleIndex</c> 有一份 <c>[A-Za-z_]\w*$</c>，都沒有開頭的錨點 —— 一個很長的字母串後面接一個不合的字元，
/// 每一個起點都把剩下的字母重掃一次，二次方，而且每個 Style（巢狀的 Style.Resources 還會一層重跑一次）都跑一遍。
/// 這裡從尾巴往前看一次，結果跟那兩條正則逐字相同（同樣的 <c>\w</c>、<c>\s</c> 定義），兩邊共用一份。</para>
/// </summary>
internal static class TypeNames
{
    /// <summary>
    /// <c>"Button"</c>、<c>"{x:Type Button}"</c>、<c>"{x:Type local:Button}"</c> → <c>Button</c>：最後一個字（後面只能有空白與一個 <c>}</c>）。
    /// 等同舊的 <c>(?&lt;t&gt;\w+)\s*\}?\s*$</c>；取不到回 null。
    /// </summary>
    internal static string? TargetTypeName(string tt)
    {
        var end = tt.Length;
        while (end > 0 && char.IsWhiteSpace(tt[end - 1])) end--;
        if (end > 0 && tt[end - 1] == '}')
        {
            end--;
            while (end > 0 && char.IsWhiteSpace(tt[end - 1])) end--;
        }
        var start = end;
        while (start > 0 && IsWordChar(tt[start - 1])) start--;
        return start < end ? tt[start..end] : null;
    }

    /// <summary>
    /// 結尾那一串字元裡、從第一個 ASCII 字母或底線開始的識別字（<c>"local:MyButton"</c> → <c>MyButton</c>）。
    /// 等同舊的 <c>[A-Za-z_]\w*$</c>（最後的換行之前也算結尾）；取不到回 null。
    /// </summary>
    internal static string? TrailingIdentifier(string s)
    {
        var end = s.Length;
        if (end > 0 && s[end - 1] == '\n') end--;   // 正則的 $ 也在最後一個換行之前成立
        var start = end;
        while (start > 0 && IsWordChar(s[start - 1])) start--;
        for (var i = start; i < end; i++)
            if (char.IsAsciiLetter(s[i]) || s[i] == '_') return s[i..end];
        return null;
    }

    /// <summary>
    /// 正則的 <c>\w</c>：<c>[\p{L}\p{Mn}\p{Nd}\p{Pc}]</c>。
    /// ⚠ 不含 ZWJ／ZWNJ（U+200D／U+200C）：.NET 只在 <c>\b</c> 的判斷裡把它們當字元，<c>\w</c> 不算 ——
    ///   <c>SecurityScanTests</c> 拿亂數字串跟舊的正則對答案時抓到的。
    /// </summary>
    internal static bool IsWordChar(char c)
    {
        if (char.IsAsciiLetterOrDigit(c) || c == '_') return true;
        if (c < 128) return false;
        return CharUnicodeInfo.GetUnicodeCategory(c) switch
        {
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
                or UnicodeCategory.NonSpacingMark or UnicodeCategory.DecimalDigitNumber
                or UnicodeCategory.ConnectorPunctuation => true,
            _ => false,
        };
    }
}
