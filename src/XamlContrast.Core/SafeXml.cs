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

    /// <summary><c>XDocument.Load(path, options)</c> 的安全版。</summary>
    public static XDocument Load(string path, LoadOptions options = LoadOptions.None)
    {
        using var stream = File.OpenRead(path);
        using var reader = XmlReader.Create(stream, Settings(!options.HasFlag(LoadOptions.PreserveWhitespace)));
        return XDocument.Load(reader, options);
    }

    /// <summary>只要看根元素時用的 reader（呼叫端負責 Dispose；檔案流跟著 reader 一起關）。</summary>
    public static XmlReader Reader(string path)
    {
        var settings = Settings();
        settings.CloseInput = true;
        return XmlReader.Create(File.OpenRead(path), settings);
    }
}
