using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>暫存專案目錄：擺幾個 XAML/C# 檔，跑偵測＋稽核，用完即丟。</summary>
internal sealed class Fixture : IDisposable
{
    public string Root { get; }

    public Fixture(string? dirName = null)
    {
        Root = Path.Combine(Path.GetTempPath(), dirName ?? ("xc-test-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Root);
    }

    public Fixture File(string relPath, string content)
    {
        var full = Path.Combine(Root, relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content);
        return this;
    }

    /// <summary>
    /// 調查這個專案的方言。—— 測試刻意走**真的 Survey**而不是
    /// <see cref="DialectScope.WpfOnly"/>：全部測試於是都跑過那一次調查，WPF 素材要是被它判錯
    /// 方言，測試就會紅。傳 <c>WpfOnly</c> 等於把要驗的那一段短路掉。
    /// </summary>
    public DialectScope Scope(ToolConfig? cfg = null) => DialectScope.Survey(Root, cfg?.Dialect);

    /// ⚠ 調查**只做一次**，色盤與稽核讀同一份 —— 算兩次就有兩個答案，
    ///   而「色盤看到的檔」跟「稽核走的檔」不一致的專案，報告會自相矛皾。
    public AuditResult Run(ToolConfig? cfg = null)
    {
        var scope = Scope(cfg);
        return Auditor.Run(Root, scope, PaletteDetector.Detect(Root, scope, cfg), cfg);
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch { /* 暫存目錄，清不掉就算了 */ }
    }
}
