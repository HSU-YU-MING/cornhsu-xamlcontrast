namespace XamlContrast.Core;

/// <summary>
/// 報告的語言（主控台、Markdown、HTML）。**JSON、SARIF、MSBuild 與用法錯誤訊息一律英文**：
/// 給程式讀的輸出不隨設定變：消費端不該需要先知道跑這支工具的人挑了哪個語言。
/// 那四支寫手連收語言的參數都沒有，`ChineseTests` 看的就是它們的**簽章** ——
/// 以後有人為了「對齊」給它們加一個 Lang 參數會先紅。
///
/// 形狀與 XamlA11y、XamlKeys 的 `Lang` 一致（同樣的 id、同樣只翻三種輸出）—— 四支工具的旗標要站在同一個位子。
/// </summary>
public sealed record Lang(string Id)
{
    public static readonly Lang En = new("en");
    public static readonly Lang ZhHant = new("zh-Hant");

    /// <summary>認不得的 id 回 null，呼叫端轉成 exit 2 —— 不要默默退回英文，那會讓使用者以為翻譯沒做。</summary>
    public static Lang? ById(string id) => id switch { "en" => En, "zh-Hant" => ZhHant, _ => null };
    public static string Ids => "en, zh-Hant";

    public bool IsZh => Id == "zh-Hant";

    public string T(string en, string zh) => IsZh ? zh : en;

    /// <summary>一筆 finding 的訊息片段（由 `Report` 組一次，翻譯不進規則）。</summary>
    public string Message(string m) => IsZh ? Zh.Message(m) : m;

    /// <summary>工具自己寫的整句（主控台、Markdown、HTML）。</summary>
    public string Note(string n) => IsZh ? Zh.Note(n) : n;
}
