using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 方言（1.12）：這支工具讀 WPF 與 WinUI／UWP，**其他 XAML 方言不稽核、但要點名**。
///
/// 2026-12-09 實跑查出來的：一份 Avalonia 的 `MainWindow.xaml`，這支工具照 WPF 走完、
/// 報出 1 筆 fail、exit 1，而且整份報告沒有一個字提到那是 Avalonia。十六進位色碼的對比算法
/// 本身不分框架，所以那一筆數字剛好是對的 —— 但 Avalonia 的資源主題、預設色票、選擇器語法
/// 都是另一套，那些位置會算錯，而使用者沒有任何線索知道工具讀錯了框架。
///
/// 這幾條釘的是三件事：
///   1. **認得出來**（三種方言都由根元素的命名空間明確宣告，沒有猜的空間）。
///   2. **點名**，不是靜默跳過 —— 跟 `ParseErrors` 同一條規矩：檔案不能從報告裡消失。
///      整份都是別的方言時配對數 0，由 exit 3 那道門接住（`CliExitDecisionTests` 守退出碼）。
///   3. **WPF 與 WinUI 一個都不能被誤判掉。** 這是這條規則唯一真正的風險：誤判成別的方言
///      等於整個檔從稽核裡消失，而那是「謊報健康」那一邊的錯。所以 WinUI 的判準刻意**不**抄
///      XamlFit 與 XamlA11y 那套「看有沒有 `using:` 記號、沒記號就看鄰居猜」——
///      這支兩種都支援，根本不需要分，也就沒有猜錯的機會。
/// </summary>
public class DialectTests
{
    private static Fixture Dialect(string xmlns) => new Fixture().WithPalette()
        .File("Main.xaml", $"""
            <Window xmlns="{xmlns}"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <StackPanel Background="#1A1A1A">
                <TextBlock Foreground="#3A3A3A" Text="low contrast"/>
              </StackPanel>
            </Window>
            """);

    [Theory]
    [InlineData("https://github.com/avaloniaui", "Avalonia")]
    [InlineData("http://schemas.microsoft.com/dotnet/2021/maui", ".NET MAUI")]
    [InlineData("http://xamarin.com/schemas/2014/forms", "Xamarin.Forms")]
    public void AnotherDialectIsNamedAndNotAudited(string xmlns, string expected)
    {
        var r = Dialect(xmlns).Run();

        // 點名，而且說得出是哪一種
        Assert.Equal($"Main.xaml: {expected}", Assert.Single(r.NonWpfFiles));
        // 沒有稽核 —— 那一組 1.53:1 的配對不該出現在任何計數器裡
        Assert.Equal(0, r.Pairs);
        Assert.Empty(r.Findings);
        Assert.Equal(0, r.Unresolved);
        // 也不算成「解析失敗」：那會讓人去修一個沒壞的檔案
        Assert.Empty(r.ParseErrors);
    }

    [Fact] // 這條是上面那條的另一半：認錯方言 = 整個檔靜默消失，所以 WPF 要照稽核
    public void WpfIsStillAudited()
    {
        var r = Dialect("http://schemas.microsoft.com/winfx/2006/xaml/presentation").Run();

        Assert.Empty(r.NonWpfFiles);
        Assert.Equal(1, r.Pairs);
        Assert.Single(r.Findings);
    }

    [Fact] // WinUI／UWP 跟 WPF 共用同一個預設命名空間，而這支工具兩種都支援 —— 不能因為有 `using:` 就被擋掉
    public void WinUiIsStillAudited()
    {
        var r = new Fixture().WithPalette()
            .File("Main.xaml", """
                <Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                      xmlns:local="using:MyApp.Views">
                  <StackPanel Background="#1A1A1A">
                    <TextBlock Foreground="#3A3A3A" Text="low contrast"/>
                  </StackPanel>
                </Page>
                """).Run();

        Assert.Empty(r.NonWpfFiles);
        Assert.Equal(1, r.Pairs);
        Assert.Single(r.Findings);
    }

    [Fact] // 混合專案：WPF 那邊照稽核，別的方言那邊點名 —— 不是「有一個就整個放棄」
    public void AMixedProjectAuditsTheWpfFilesAndNamesTheRest()
    {
        var r = new Fixture().WithPalette()
            .File("Wpf.xaml", """
                <Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                  <StackPanel Background="#1A1A1A">
                    <TextBlock Foreground="#3A3A3A" Text="low contrast"/>
                  </StackPanel>
                </Window>
                """)
            .File("Avalonia.xaml", """
                <Window xmlns="https://github.com/avaloniaui"
                        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                  <StackPanel Background="#1A1A1A">
                    <TextBlock Foreground="#3A3A3A" Text="low contrast"/>
                  </StackPanel>
                </Window>
                """).Run();

        Assert.Equal("Avalonia.xaml: Avalonia", Assert.Single(r.NonWpfFiles));
        Assert.Equal(1, r.Pairs);
        Assert.Single(r.Findings);
        Assert.Equal("Wpf.xaml", Assert.Single(r.Findings).File);
    }
}
