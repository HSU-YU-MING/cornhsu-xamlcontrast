using System.Xml;
using System.Xml.Linq;

namespace XamlContrast.Core;

/// <summary>
/// 讀被掃專案的 XML 的唯一入口：**禁止 DTD**、不解析外部資源、開檔案流而不是把路徑交給 XmlReader。
///
/// ⚠ 為什麼要有這一支（2026-12-24 稽核）：<c>XDocument.Load(path)</c> 的預設是 <c>DtdProcessing.Parse</c> ——
///   外部實體因為 resolver 是 null 讀不到，但**內部實體照樣展開**，一份幾百 bytes 的「billion laughs」
///   就能把 CI 的記憶體與時間吃掉；而 SECURITY.md 說「DTD processing is prohibited」，那句話對一半的讀法不成立。
///   一份 XAML 沒有任何理由帶 DOCTYPE，所以帶了就是解析錯誤（照樣點名、計進 parseErrors）。
/// ⚠ 開檔案流、不要把路徑交給 XmlReader：它會把路徑當 URI 解（<c>A%41.xaml</c> 讀成 <c>AA.xaml</c>）—— 同 XamlA11y SafeXml。
/// ⚠ <see cref="Load"/> 的空白處理要跟 <c>XDocument.Load(path, options)</c> 一樣（沒給 PreserveWhitespace 就忽略空白），
///   不然換了入口，每一份文件的節點都多出空白文字節點，行為跟著變。
/// </summary>
internal static class SafeXml
{
    private static XmlReaderSettings Settings(bool ignoreWhitespace = false) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreWhitespace = ignoreWhitespace,
    };

    /// <summary>
    /// 元素巢狀的上限。超過的文件是解析錯誤（照樣點名、計進 parseErrors）。
    /// ⚠ 為什麼要有（2026-12-25 資安掃描）：<c>XDocument.Load</c> 建很深的樹不會遞迴，但稽核的走樹
    ///   （<c>Auditor.Walk</c> → <c>WalkForegroundAndChildren</c> → <c>Walk</c>）每一層遞迴一次，幾萬層就把堆疊撐爆 ——
    ///   .NET 的 StackOverflow 接不住，行程直接死掉、什麼報告都沒有（MSBuild 整合那條路上還會被當成通過）。
    ///   幾個「巢狀深度的平方／三次方」的路徑（MAUI 的 VSM、巢狀模板、巢狀 Style.Resources）也一併有了上限。
    ///   真實的 XAML 深度是幾十層，256 遠在那之上。
    /// </summary>
    internal const int MaxDepth = 256;

    /// <summary><c>XDocument.Load(path, options)</c> 的安全版。</summary>
    public static XDocument Load(string path, LoadOptions options = LoadOptions.None)
    {
        using var stream = File.OpenRead(path);
        using var reader = XmlReader.Create(stream, Settings(!options.HasFlag(LoadOptions.PreserveWhitespace)));
        var doc = XDocument.Load(reader, options);
        RequireDepth(doc);
        return doc;
    }

    /// <summary>樹比 <see cref="MaxDepth"/> 深就丟 <see cref="XmlException"/>（呼叫端本來就把它當解析錯誤）。不遞迴。</summary>
    internal static void RequireDepth(XDocument doc)
    {
        if (doc.Root is null) return;
        var stack = new Stack<(XElement El, int Depth)>();
        stack.Push((doc.Root, 1));
        while (stack.Count > 0)
        {
            var (el, depth) = stack.Pop();
            if (depth > MaxDepth)
                throw new XmlException($"elements are nested more than {MaxDepth} levels deep", null,
                    ((IXmlLineInfo)el).LineNumber, ((IXmlLineInfo)el).LinePosition);
            foreach (var child in el.Elements()) stack.Push((child, depth + 1));
        }
    }

    /// <summary>只要看根元素時用的 reader（呼叫端負責 Dispose；檔案流跟著 reader 一起關）。</summary>
    public static XmlReader Reader(string path)
    {
        var settings = Settings();
        settings.CloseInput = true;
        return XmlReader.Create(File.OpenRead(path), settings);
    }
}
