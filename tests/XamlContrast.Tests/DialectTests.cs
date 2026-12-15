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
    [Theory] // ⚠ 根元素帶前綴的時候，根元素自己住在 clr-namespace: 那個命名空間裡，所以
             // NotOursNamespace 的三個記號一個都不中 → 判成 WPF，整個檔照 WPF 稽核。
             // 宣告的預設命名空間才是「這個檔裡沒有前綴的元素屬於哪個框架」。
             // ⚠ 兩個 InlineData 的內容逐字相同，只差根元素的前綴：差別只能是前綴造成的。
             // ⚠ **這支的 .axaml 那一刀擋掉了語料裡的每一個案例**（副檔名贏過命名空間），
             //   所以這個洞在 23 個語料專案的 3173 個 .xaml 裡只咬得到 **2 個檔**
             //   （avalonia 自己的 ControlCatalog：ButtonsPage.xaml 根是 <controls:SamplePage>、
             //   TextBoxPage.xaml 根是 <controls:SampleGalleryPage>）。
             //   XamlFit 與 XamlA11y 沒有副檔名那一刀，所以同一個洞在它們身上咬得深得多
             //   （XamlA11y 坑 99：5 筆 finding、2 個退出碼；XamlFit 坑 188：92 個文字位置）。
             //   **筆數小不是不修的理由** —— 方向是「別的框架的檔被當 WPF 稽核」，也就是假警報那一邊。
    [InlineData("<Window xmlns=\"https://github.com/avaloniaui\" xmlns:c=\"clr-namespace:A\"><StackPanel Background=\"#1A1A1A\"><TextBlock Foreground=\"#3A3A3A\" Text=\"low contrast\"/></StackPanel></Window>")]
    [InlineData("<c:BaseWindow xmlns=\"https://github.com/avaloniaui\" xmlns:c=\"clr-namespace:A\"><StackPanel Background=\"#1A1A1A\"><TextBlock Foreground=\"#3A3A3A\" Text=\"low contrast\"/></StackPanel></c:BaseWindow>")]
    public void TheDeclaredDefaultNamespaceNamesTheDialectWhateverPrefixTheRootCarries(string xaml)
    {
        var r = new Fixture().WithPalette().File("Main.xaml", xaml).Run();

        Assert.Equal("Main.xaml: Avalonia", Assert.Single(r.NonWpfFiles));
        Assert.Equal(0, r.Pairs);
        Assert.Empty(r.Findings);
        Assert.Empty(r.ParseErrors);
    }

    [Fact] // 另一半：根元素的**前綴**綁到框架的命名空間，而這個檔沒有宣告預設 xmlns。
           // ⚠ 這一條不是實查逼出來的（語料裡 0 個），留著的理由是方向：少了它，這種檔會被當 WPF 稽核。
           // ⚠ **沒有這條測試的話，DialectOfFile 的第一道讀取（根元素自己的命名空間）是沒人守的**：
           //   不帶前綴的根元素兩道都會中，所以拿掉第一道 1655 條一條都不紅（實際變異過）。
           //   XamlFit 與 XamlA11y 的同一條各自也補了一條，四支站在同一個位子。
    public void ARootWhoseOwnPrefixIsTheFrameworkNamespaceIsNamedToo()
    {
        var r = new Fixture().WithPalette()
            .File("Main.xaml", "<av:Window xmlns:av=\"https://github.com/avaloniaui\"><StackPanel Background=\"#1A1A1A\"><TextBlock Foreground=\"#3A3A3A\" Text=\"low contrast\"/></StackPanel></av:Window>")
            .Run();

        Assert.Equal("Main.xaml: Avalonia", Assert.Single(r.NonWpfFiles));
        Assert.Equal(0, r.Pairs);
        Assert.Empty(r.Findings);
    }

    [Fact] // ⚠ .axaml 是 Avalonia 的慣用副檔名。只收 *.xaml 的時候，一個真正的 Avalonia 專案
           // 在這支工具眼裡是「files 0」—— 而那句話跟「你把掃描根目錄打錯了」長得一模一樣。
           // 憲法第 2 條要分開的兩件事裡，「工具沒看到」也包括「工具沒去找」
    public void AvaloniasOwnExtensionIsScannedAndNamed()
    {
        var r = new Fixture().WithPalette()
            .File("Views/MainWindow.axaml", "<Window xmlns=\"https://github.com/avaloniaui\"><StackPanel Background=\"#1A1A1A\"><TextBlock Foreground=\"#3A3A3A\" Text=\"low contrast\"/></StackPanel></Window>")
            .Run();

        Assert.Equal("Views/MainWindow.axaml: Avalonia", Assert.Single(r.NonWpfFiles));
        Assert.Equal(0, r.Pairs);
        Assert.Empty(r.Findings);
        Assert.Empty(r.ParseErrors);
    }

    [Fact] // ⚠ 一份 .axaml 一律不稽核，連命名空間認不出來的時候也不稽核：色盤、具名 Style 與
           // 轉換器索引都是從 *.xaml 建起來的，拿一份不在那個世界裡的檔去對那些索引，
           // 算出來的覆蓋率與 unresolved 講不出意思。猜「它其實是 WPF」才是會算錯又不說的那一邊
    public void AnAxamlFileIsNeverAuditedEvenWithAnUnknownNamespace()
    {
        var r = new Fixture().WithPalette()
            .File("Odd.axaml", "<Window xmlns=\"urn:something-else\"><StackPanel Background=\"#1A1A1A\"><TextBlock Foreground=\"#3A3A3A\" Text=\"low contrast\"/></StackPanel></Window>")
            .Run();

        Assert.Equal("Odd.axaml: Avalonia", Assert.Single(r.NonWpfFiles));
        Assert.Equal(0, r.Pairs);
    }

    [Fact] // ⚠ 這一條守的是凍結面：多收一種副檔名不能動到 WPF 專案的任何一個數字。
           // 色盤、具名 Style、轉換器與主題庫索引照舊只收 *.xaml（Auditor 的 _nonWpf 註解把
           // 「混合專案裡 Avalonia 的 .xaml 字典還是會餵進色盤」寫成明文盲區，並說要補是
           // PaletteDetector 自己的一件事、不要夾帶 —— 這裡照做，沒有夾帶）
    public void AddingTheAvaloniaExtensionDoesNotChangeAWpfProject()
    {
        var r = Dialect("http://schemas.microsoft.com/winfx/2006/xaml/presentation").Run();

        Assert.Empty(r.NonWpfFiles);
        Assert.Equal(1, r.Pairs);
        Assert.Single(r.Findings);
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
