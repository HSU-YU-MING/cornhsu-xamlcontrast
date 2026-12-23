using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// WinUI／UWP（1.4）：<c>{ThemeResource K}</c> 與 <c>&lt;ResourceDictionary.ThemeDictionaries&gt;</c>。
/// 之前 ThemeResource 落到 bound-or-gradient（「執行期才知道」）、同一個檔裡的深淺兩份字典被當成同名鍵衝突
/// （先出現的贏，另一個主題整欄是編的）。GitHub 上約 134,000 個 XAML 檔用 ThemeResource、約 13,000 個有 ThemeDictionaries。
/// </summary>
public class ThemeDictionaryTests
{
    private const string WinUiColors = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ResourceDictionary.ThemeDictionaries>
            <ResourceDictionary x:Key="Default">
              <SolidColorBrush x:Key="PageBg" Color="#1E1E1E"/>
              <SolidColorBrush x:Key="Fg" Color="#F0F0F0"/>
              <SolidColorBrush x:Key="Muted" Color="#5A5A5A"/>
            </ResourceDictionary>
            <ResourceDictionary x:Key="Light">
              <SolidColorBrush x:Key="PageBg" Color="#FFFFFF"/>
              <SolidColorBrush x:Key="Fg" Color="#1B1B1B"/>
              <SolidColorBrush x:Key="Muted" Color="#767676"/>
            </ResourceDictionary>
            <ResourceDictionary x:Key="HighContrast">
              <SolidColorBrush x:Key="Fg" Color="{ThemeResource SystemColorWindowTextColor}"/>
            </ResourceDictionary>
          </ResourceDictionary.ThemeDictionaries>
          <SolidColorBrush x:Key="Accent" Color="#0078D4"/>
        </ResourceDictionary>
        """;

    private const string WinUiPage = """
        <Page xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Grid Background="{ThemeResource PageBg}">
            <TextBlock Foreground="{ThemeResource Fg}" Text="a"/>
            <TextBlock Foreground="{ThemeResource Muted}" Text="b"/>
          </Grid>
        </Page>
        """;

    [Fact]
    public void ThemeDictionariesInOneFileBecomeADarkLightPair()
    {
        using var fx = new Fixture();
        fx.File("Themes/Colors.xaml", WinUiColors).File("MainPage.xaml", WinUiPage);

        var d = PaletteDetector.Detect(fx.Root, DialectScope.Survey(fx.Root));

        Assert.Equal(PaletteMode.Pair, d.Mode);
        Assert.False(d.IsDegraded);
        Assert.Equal(("#1E1E1E", "#FFFFFF"), d.Palette.Entries["PageBg"]);   // Default = 深色主題
        Assert.Equal(("#F0F0F0", "#1B1B1B"), d.Palette.Entries["Fg"]);       // HighContrast 那一份不評
        Assert.Equal(("#0078D4", "#0078D4"), d.Palette.Entries["Accent"]);   // ThemeDictionaries 以外的兩個主題共用
        Assert.DoesNotContain("conflict", d.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThemeResourceIsResolvedPerTheme()
    {
        using var fx = new Fixture();
        fx.File("Themes/Colors.xaml", WinUiColors).File("MainPage.xaml", WinUiPage);

        var r = fx.Run();

        Assert.Equal(0, r.Unresolved);
        var fg = Assert.Single(r.Findings, f => f.ColorsDark!.Fg == "#F0F0F0");
        Assert.Equal(Wcag.Contrast("#F0F0F0", "#1E1E1E"), fg.RatioDark);
        Assert.Equal(Wcag.Contrast("#1B1B1B", "#FFFFFF"), fg.RatioLight);
        // 只有深色主題不合格：舊版只看得到其中一份字典，這種「一個主題壞掉」根本報不出來
        var muted = Assert.Single(r.Findings, f => f.ColorsDark!.Fg == "#5A5A5A");
        Assert.True(muted.RatioDark < 4.5);
        Assert.True(muted.RatioLight >= 4.5);
    }

    [Theory] // 缺 Dark 或 Light 時那個主題用 Default；只有 Dark／Light 時各用各的
    [InlineData("Dark", "Light", "#111111", "#EEEEEE")]
    [InlineData("Default", "Light", "#111111", "#EEEEEE")]
    [InlineData("Dark", "Default", "#111111", "#EEEEEE")]
    public void DefaultFillsTheThemeThatIsMissing(string first, string second, string dark, string light)
    {
        var text = $"""
            <ResourceDictionary.ThemeDictionaries>
              <ResourceDictionary x:Key="{first}"><SolidColorBrush x:Key="A" Color="#111111"/></ResourceDictionary>
              <ResourceDictionary x:Key="{second}"><SolidColorBrush x:Key="A" Color="#EEEEEE"/></ResourceDictionary>
            </ResourceDictionary.ThemeDictionaries>
            """;

        var s = PaletteDetector.ThemeDictionarySections(text)!.Value;

        Assert.Contains(dark, s.Dark);
        Assert.Contains(light, s.Light);
    }

    [Fact] // 主題字典裡合併進來的檔（自我結束的 <ResourceDictionary Source="…"/>）不是主題字典本身；沒有 ThemeDictionaries 就是 null
    public void SectionsIgnoreMergedSourcesAndPlainFiles()
    {
        var text = """
            <ResourceDictionary.ThemeDictionaries>
              <ResourceDictionary x:Key="Light">
                <ResourceDictionary.MergedDictionaries><ResourceDictionary Source="Extra.xaml"/></ResourceDictionary.MergedDictionaries>
                <SolidColorBrush x:Key="A" Color="#EEEEEE"/>
              </ResourceDictionary>
            </ResourceDictionary.ThemeDictionaries>
            <SolidColorBrush x:Key="B" Color="#123456"/>
            """;

        var s = PaletteDetector.ThemeDictionarySections(text)!.Value;

        Assert.Null(s.Dark);
        Assert.Contains("#EEEEEE", s.Light);
        Assert.Contains("#123456", s.Neutral);
        Assert.DoesNotContain("#EEEEEE", s.Neutral);
        Assert.Null(PaletteDetector.ThemeDictionarySections("""<SolidColorBrush x:Key="B" Color="#123456"/>"""));
    }

    [Fact] // 專案與 WinUI 預設主題都沒有的 ThemeResource 鍵（外部函式庫的鍵之類）跟 DynamicResource 一樣是 unknown-palette-key
    public void ThemeResourceToAKeyTheProjectDoesNotDefineIsAnUnknownKey()
    {
        using var fx = new Fixture();
        fx.File("Themes/Colors.xaml", WinUiColors).File("MainPage.xaml", """
            <Page><Grid Background="{ThemeResource PageBg}"><TextBlock Foreground="{ThemeResource SomeLibraryTextBrush}" Text="a"/></Grid></Page>
            """);

        var r = fx.Run();

        Assert.Equal(1, r.UnresolvedBy[UnresolvedReason.UnknownPaletteKey]);
        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.BoundOrGradient));
    }

    [Fact]
    public void APagesOwnThemeDictionariesAreSplitPerTheme()
    {
        // WinUI Gallery 的 XamlResourcesPage 實測抓到（2026-11-10）：畫面自己的資源裡放 ThemeDictionaries。
        // 不拆的話整份一起解、同鍵先出現的贏 —— 深色欄拿到 Default 那一份的顏色，比值是編的。
        // 這裡刻意讓兩個主題不對稱（Gallery 那一頁剛好深淺互換、比值相同，看不出錯）
        using var fx = new Fixture();
        fx.File("MainPage.xaml", """
            <Page xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <StackPanel>
                <StackPanel.Resources>
                  <ResourceDictionary>
                    <ResourceDictionary.ThemeDictionaries>
                      <ResourceDictionary x:Key="Default">
                        <SolidColorBrush x:Key="Back" Color="#FFFFFF"/>
                        <SolidColorBrush x:Key="Text" Color="#767676"/>
                      </ResourceDictionary>
                      <ResourceDictionary x:Key="Dark">
                        <SolidColorBrush x:Key="Back" Color="#202020"/>
                        <SolidColorBrush x:Key="Text" Color="#5A5A5A"/>
                        <SolidColorBrush x:Key="OnlyDark" Color="#FFFFFF"/>
                      </ResourceDictionary>
                    </ResourceDictionary.ThemeDictionaries>
                  </ResourceDictionary>
                </StackPanel.Resources>
                <Border Background="{ThemeResource Back}">
                  <StackPanel>
                    <TextBlock Foreground="{ThemeResource Text}" Text="a"/>
                    <TextBlock Foreground="{ThemeResource OnlyDark}" Text="b"/>
                  </StackPanel>
                </Border>
              </StackPanel>
            </Page>
            """);

        var r = fx.Run();

        var text = Assert.Single(r.Findings);
        Assert.Equal(new ContrastColors("#5A5A5A", "#202020"), text.ColorsDark);
        Assert.Equal(new ContrastColors("#767676", "#FFFFFF"), text.ColorsLight);
        Assert.True(text.RatioDark < 4.5);    // 只有深色主題不合格
        Assert.True(text.RatioLight >= 4.5);
        // 只有深色主題定義的鍵：淺色主題下往外層找、工具不知道 —— 不拿深色的值補
        Assert.Equal(1, r.Unresolved);
    }

    [Fact] // {ui:ThemeResource K}：wpfui 把 ThemeResource 宣告在自己的命名空間裡（1.7）。
           // 不認前綴的話整個專案的底與字色全是「執行期才知道」—— Bloxstrap 實測 0 組配對、
           // exit 3「什麼都沒稽核到」，補上之後 18 組配對、6 筆 WinUI 三級文字色的真 warn。
    public void APrefixedResourceExtensionResolvesLikeThePlainOne()
    {
        using var fx = new Fixture()
            .File("Themes/Dark.xaml", """
                <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                  <SolidColorBrush x:Key="PageBg" Color="#202020"/>
                  <SolidColorBrush x:Key="Text" Color="#5A5A5A"/>
                  <SolidColorBrush x:Key="Extra" Color="#303030"/>
                </ResourceDictionary>
                """)
            .File("Themes/Light.xaml", """
                <ResourceDictionary xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                  <SolidColorBrush x:Key="PageBg" Color="#FFFFFF"/>
                  <SolidColorBrush x:Key="Text" Color="#767676"/>
                  <SolidColorBrush x:Key="Extra" Color="#F0F0F0"/>
                </ResourceDictionary>
                """)
            .File("Main.xaml", """
                <Page xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                      xmlns:ui="http://schemas.lepo.co/wpfui/2022/xaml"
                      Background="{ui:ThemeResource PageBg}">
                  <TextBlock Foreground="{ui:ThemeResource Text}" Text="a"/>
                </Page>
                """);

        var r = fx.Run();

        var text = Assert.Single(r.Findings);
        Assert.Equal(new ContrastColors("#5A5A5A", "#202020"), text.ColorsDark);
        Assert.Equal(new ContrastColors("#767676", "#FFFFFF"), text.ColorsLight);
        Assert.Equal(0, r.Unresolved);
    }

    [Theory] // 2.2：Avalonia 的 x:Static 寫法（可以帶前綴、大括號內可以有空白）跟字串寫法是同一個主題
    [InlineData("{x:Static ThemeVariant.Dark}", "Dark")]
    [InlineData("{x:Static ThemeVariant.Light}", "Light")]
    [InlineData("{x:Static ThemeVariant.Default}", "Default")]
    [InlineData("{x:Static styling:ThemeVariant.Dark}", "Dark")]
    [InlineData("{ x:Static ThemeVariant.Light }", "Light")]
    [InlineData("Dark", "Dark")]                                              // 字串寫法原樣
    [InlineData("{x:Static pages:ThemePage.Pink}", "{x:Static pages:ThemePage.Pink}")] // 自訂主題：認不得、不評
    [InlineData("{x:Static ThemeVariant.Darker}", "{x:Static ThemeVariant.Darker}")]   // 錨定：不是前綴比對
    public void AvaloniaStaticThemeVariantKeysNameTheTheme(string key, string expected) =>
        Assert.Equal(expected, PaletteDetector.ThemeKey(key));

    /// <summary>
    /// 2.1 的假綠燈（2026-12-23 實跑）：<c>x:Key="{x:Static ThemeVariant.Dark}"</c> 兩份都對不上，深色那一份整個不見，
    /// 深色 1.23:1 報 ok、exit 0。同一份內容只把鍵換成字串寫法就正確地報 dark-fails —— 兩個寫法要給同一個答案。
    /// </summary>
    [Theory]
    [InlineData("{x:Static ThemeVariant.Dark}", "{x:Static ThemeVariant.Light}")]
    [InlineData("Dark", "Light")]
    public void AvaloniaThemeDictionariesKeyedByThemeVariantArePaired(string darkKey, string lightKey)
    {
        using var fx = new Fixture();
        fx.File("App.axaml", $$"""
            <Application xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Application.Resources>
                <ResourceDictionary>
                  <ResourceDictionary.ThemeDictionaries>
                    <ResourceDictionary x:Key="{{darkKey}}">
                      <SolidColorBrush x:Key="Bg" Color="#202020"/>
                      <SolidColorBrush x:Key="Fg" Color="#303030"/>
                      <SolidColorBrush x:Key="Muted" Color="#404040"/>
                    </ResourceDictionary>
                    <ResourceDictionary x:Key="{{lightKey}}">
                      <SolidColorBrush x:Key="Bg" Color="#FFFFFF"/>
                      <SolidColorBrush x:Key="Fg" Color="#000000"/>
                      <SolidColorBrush x:Key="Muted" Color="#EEEEEE"/>
                    </ResourceDictionary>
                  </ResourceDictionary.ThemeDictionaries>
                </ResourceDictionary>
              </Application.Resources>
            </Application>
            """).File("MainWindow.axaml", """
            <Window xmlns="https://github.com/avaloniaui">
              <Border Background="{DynamicResource Bg}">
                <TextBlock Foreground="{DynamicResource Fg}" Text="hello"/>
              </Border>
            </Window>
            """);

        var r = fx.Run();

        Assert.Equal(PaletteMode.Pair, r.Detection.Mode);
        var f = Assert.Single(r.Findings);
        Assert.Equal(new ContrastColors("#303030", "#202020"), f.ColorsDark);
        Assert.Equal(new ContrastColors("#000000", "#FFFFFF"), f.ColorsLight);
        Assert.Equal(Wcag.Contrast("#303030", "#202020"), f.RatioDark);
        Assert.True(f.RatioDark < 4.5);
    }
}
