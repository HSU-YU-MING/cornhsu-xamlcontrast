using System.Xml.Linq;

namespace XamlContrast.Core;

/// <summary>
/// 這份 XAML 是哪一種方言 —— 而這支工具只讀 WPF 與 WinUI／UWP。
///
/// ⚠ 2026-12-09 實跑查出來的：一份 Avalonia 的 <c>MainWindow.xaml</c>，這支工具照 WPF 走完、
///   報出 1 筆 fail、exit 1，而且整份報告沒有一個字提到那是 Avalonia。十六進位色碼的對比算法
///   本身不分框架，所以那一筆數字剛好是對的 —— 但 Avalonia 的 <c>{DynamicResource}</c> 主題、
///   預設色票、選擇器語法都是另一套，那些位置會算錯，而使用者沒有任何線索知道工具讀錯了框架。
///   **憲法第 2 條：「工具沒看到」與「看到了沒問題」必須分得開。**
///   XamlFit（它的坑 45：WinUI-Gallery 被當成 WPF 在算，還報出「可解析率 99.2%」）與 XamlA11y
///   早就這樣做了，這支是四件套裡最後一支。
///
/// **這支比那兩支簡單一層，而且是刻意的。** 它們要分 WPF 與 WinUI，而那兩者的預設命名空間是
/// 同一個 URI，唯一的記號是 <c>xmlns:x="using:…"</c> 對 <c>clr-namespace:</c>，兩種記號都沒有的
/// 小檔案還要看鄰居猜（XamlFit 的 <c>ResolveAmbiguousDialects</c>）。這支**兩種都支援**
/// （<c>{ThemeResource}</c>、<c>ThemeDictionaries</c>、內建的 <c>WinUiTheme.json</c>），所以那個
/// 模稜兩可的情況對它沒有差別 —— 它只需要認出 Avalonia／MAUI／Xamarin.Forms，而那三種
/// **一律由根元素的命名空間 URI 明確宣告**，沒有猜的空間。不要為了「跟另外兩支長得一樣」
/// 把看鄰居那段搬過來：那是在解一個這裡不存在的問題，而且會引進它們的誤判。
/// </summary>
internal static class Dialect
{
    /// <summary>
    /// 不是這支工具讀的方言時回傳它的名字（報告裡顯示的字樣），是 WPF 或 WinUI／UWP 時回傳 null。
    /// </summary>
    /// <summary>
    /// 同上，但也看副檔名。
    ///
    /// ⚠ **<c>.axaml</c> 是 Avalonia 自己的副檔名**（它的範本產生的就是這個）。一份 <c>.axaml</c>
    ///   一律不稽核 —— 連「命名空間認不出來」的時候也不稽核，因為這支工具的色盤、具名 Style 與
    ///   轉換器索引都是從 <c>*.xaml</c> 建起來的，拿一份不在那個世界裡的檔案去對那些索引，
    ///   得到的覆蓋率與 unresolved 都講不出意思。認不出命名空間時就報它的副檔名代表的框架：
    ///   猜一個「它其實是 WPF」才是會算錯又不說的那一邊。
    /// </summary>
    internal static string? NotOurs(XElement root, string file) =>
        Path.GetExtension(file).Equals(".axaml", StringComparison.OrdinalIgnoreCase)
            ? NotOurs(root) ?? "Avalonia"
            : NotOurs(root);

    internal static string? NotOurs(XElement root)
    {
        var ns = root.Name.NamespaceName;
        if (ns.Contains("avaloniaui", StringComparison.OrdinalIgnoreCase)) return "Avalonia";
        if (ns.Contains("/dotnet/2021/maui", StringComparison.OrdinalIgnoreCase)) return ".NET MAUI";
        if (ns.Contains("xamarin.com/schemas", StringComparison.OrdinalIgnoreCase)) return "Xamarin.Forms";
        return null;
    }
}
