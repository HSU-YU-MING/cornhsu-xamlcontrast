using System.Xml.Linq;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// .NET MAUI（2.2）。每一條規則的來源寫在 <c>Maui.cs</c>，量的是 dotnet/maui 的原始碼：
/// <c>AppThemeBinding.GetValue</c>（缺一邊退回 Default）、<c>VisualElement</c> 的 <c>IView.Background</c>
/// （非空的 <c>Background</c> 筆刷贏過 <c>BackgroundColor</c>）、<c>SetterSpecificity</c>（視覺狀態的優先序，
/// 隱含樣式自己那一份例外）。
/// </summary>
public class MauiTests
{
    private const string M = "http://schemas.microsoft.com/dotnet/2021/maui";
    private const string X = "http://schemas.microsoft.com/winfx/2009/xaml";

    /// <summary>範本那種寫法：一份 <c>Colors.xaml</c>，x: 是 2009 版的 URI。</summary>
    private static Fixture App(string dir = "")
    {
        var p = dir.Length == 0 ? "" : dir + "/";
        return new Fixture()
            .File(p + "Resources/Styles/Colors.xaml", $$"""
                <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">
                  <Color x:Key="White">#FFFFFF</Color>
                  <Color x:Key="Black">#000000</Color>
                  <Color x:Key="Gray900">#212121</Color>
                  <Color x:Key="Primary">#512BD4</Color>
                  <Color x:Key="Gray100">#E1E1E1</Color>
                </ResourceDictionary>
                """)
            .File(p + "App.xaml", $$"""
                <Application xmlns="{{M}}" xmlns:x="{{X}}" x:Class="A.App">
                  <Application.Resources>
                    <ResourceDictionary>
                      <ResourceDictionary.MergedDictionaries>
                        <ResourceDictionary Source="Resources/Styles/Colors.xaml"/>
                      </ResourceDictionary.MergedDictionaries>
                    </ResourceDictionary>
                  </Application.Resources>
                </Application>
                """);
    }

    private static string Page(string body, string attrs = "", string resources = "") => $$"""
        <ContentPage xmlns="{{M}}" xmlns:x="{{X}}" x:Class="A.P" {{attrs}}>
          {{(resources.Length == 0 ? "" : "<ContentPage.Resources>" + resources + "</ContentPage.Resources>")}}
          {{body}}
        </ContentPage>
        """;

    private static Finding Only(AuditResult r, string file) => Assert.Single(r.Findings, f => f.File == file);

    // ── AppThemeBinding 的語法 ──

    [Theory]
    [InlineData("{AppThemeBinding Light=Red, Dark=Blue}", "Blue", "Red")]
    [InlineData("{AppThemeBinding Red, Dark=Blue}", "Blue", "Red")]                  // 位置引數是 Default
    [InlineData("{AppThemeBinding Default=Red, Dark=Blue}", "Blue", "Red")]
    [InlineData("{AppThemeBinding Default=Red}", "Red", "Red")]
    [InlineData("{AppThemeBinding Light={StaticResource A}, Dark={StaticResource B}}", "{StaticResource B}", "{StaticResource A}")]
    [InlineData("{AppThemeBinding Light={OnPlatform iOS=Red, Default=Blue}, Dark=White}", "White", "{OnPlatform iOS=Red, Default=Blue}")]
    public void AppThemeBindingFallsBackToDefault(string value, string dark, string light)
    {
        var atb = Maui.AppTheme(value);
        Assert.NotNull(atb);
        Assert.True(atb!.Value.Ok);
        Assert.Equal(dark, atb.Value.Dark);
        Assert.Equal(light, atb.Value.Light);
    }

    [Fact] // 缺一邊、又沒有 Default：那一邊是平台預設值，不知道
    public void AMissingSideWithoutDefaultIsUnknown()
    {
        var atb = Maui.AppTheme("{AppThemeBinding Light=Red}")!.Value;
        Assert.Equal("Red", atb.Light);
        Assert.Null(atb.Dark);
    }

    [Theory]
    [InlineData("{AppThemeBinding Ligth=Red, Dark=Blue}")]   // 打錯字：不當成沒寫
    [InlineData("{AppThemeBinding Light={StaticResource A, Dark=Blue}")]
    [InlineData("{AppThemeBinding Red, Blue}")]
    public void AnUnreadableAppThemeBindingIsNotGuessed(string value) => Assert.False(Maui.AppTheme(value)!.Value.Ok);

    [Theory]
    [InlineData("Red")]
    [InlineData("{StaticResource AppThemeBindingKey}")]
    [InlineData("{Binding AppThemeBinding}")]
    public void OtherValuesAreNotAppThemeBindings(string value) => Assert.Null(Maui.AppTheme(value));

    // ── 方言 ──

    [Fact]
    public void AMauiProjectIsAuditedAsMaui()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Label Text="hi" TextColor="{AppThemeBinding Light={StaticResource Black}, Dark={StaticResource White}}"/>
            """, """BackgroundColor="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource Black}}" """));
        var r = fx.Run();

        Assert.Equal(DialectScope.Maui, r.AuditedDialect);
        var f = Only(r, "MainPage.xaml");
        Assert.Equal(Category.Ok, f.Category);
        Assert.Equal(new ContrastColors("#FFFFFF", "#000000"), f.ColorsDark);
        Assert.Equal(new ContrastColors("#000000", "#FFFFFF"), f.ColorsLight);
    }

    [Fact] // mauisland 的形狀：字色跟著主題換、底是寫死的深色 —— 淺色主題下深灰字疊近黑底
    public void AThemedForegroundOnAFixedBackgroundFailsInOneTheme()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Border BackgroundColor="#0a0c10">
              <Label Text="hi" TextColor="{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}"/>
            </Border>
            """));
        var f = Only(fx.Run(), "MainPage.xaml");

        Assert.Equal(Category.Fail, f.Category);
        Assert.True(f.RatioDark > 15);
        Assert.True(f.RatioLight < 1.5);
    }

    [Fact] // 缺一邊的 AppThemeBinding 不拿另一邊去填
    public void AOneSidedAppThemeBindingIsUnresolved()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Label Text="hi" TextColor="{AppThemeBinding Light={StaticResource Black}}"/>
            """, """BackgroundColor="White" """));
        var r = fx.Run();

        Assert.DoesNotContain(r.Findings, f => f.File == "MainPage.xaml");
        Assert.NotEmpty(r.UnresolvedBy);
    }

    [Fact] // 一個 WPF 專案旁邊多一個 MAUI 檔：多數決留在 WPF，MAUI 那個點名
    public void AWpfProjectStaysWpf()
    {
        using var fx = new Fixture().WithPalette()
            .File("Views/Main.xaml", """
                <Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="{DynamicResource Dim}">
                  <TextBlock Foreground="{DynamicResource Fg}" Text="hello"/>
                </Window>
                """)
            .File("Maui/MainPage.xaml", Page("""<Label Text="hi" TextColor="White"/>"""));
        var r = fx.Run();

        Assert.Equal(DialectScope.WpfGroup, r.AuditedDialect);
        Assert.Single(r.NonWpfFiles);
    }

    [Fact]
    public void TheConfigCanForceMaui()
    {
        using var fx = new Fixture().WithPalette()
            .File("Views/Main.xaml", """<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"/>""")
            .File("Views/Other.xaml", """<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"/>""")
            .File("Maui/MainPage.xaml", Page("""<Label Text="hi" TextColor="White"/>""", """BackgroundColor="Black" """))
            .File(ToolConfig.FileName, """{ "dialect": "maui" }""");
        var r = fx.Run(ToolConfig.Load(fx.Root));

        Assert.Equal(DialectScope.Maui, r.AuditedDialect);
        Assert.Equal(Category.Ok, Only(r, "Maui/MainPage.xaml").Category);
    }

    // ── Background 與 BackgroundColor ──

    [Fact] // 非空的 Background 筆刷贏過 BackgroundColor
    public void ABackgroundBrushBeatsBackgroundColor()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Grid Background="White" BackgroundColor="Black">
              <Label Text="hi" TextColor="Black"/>
            </Grid>
            """));
        var f = Only(fx.Run(), "MainPage.xaml");

        Assert.Equal(Category.Ok, f.Category);
        Assert.Equal("#FFFFFF", f.ColorsDark!.Bg);
    }

    [Fact] // 樣式設了 Background 筆刷：元素自己寫的 BackgroundColor 從來不會被用到
    public void AStyleBackgroundBrushBeatsALocalBackgroundColor()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Grid BackgroundColor="Black" Style="{StaticResource Card}">
              <Label Text="hi" TextColor="Black"/>
            </Grid>
            """, resources: """<Style x:Key="Card" TargetType="Grid"><Setter Property="Background" Value="White"/></Style>"""));
        var f = Only(fx.Run(), "MainPage.xaml");

        Assert.Equal("#FFFFFF", f.ColorsDark!.Bg);
    }

    [Fact] // 範本的 Styles.xaml：Page 的隱含樣式 ApplyToDerivedTypes，套到 ContentPage
    public void APageStyleReachesContentPages()
    {
        using var fx = App()
            .File("Resources/Styles/Styles.xaml", $$$"""
                <ResourceDictionary xmlns="{{{M}}}" xmlns:x="{{{X}}}">
                  <Style TargetType="Page" ApplyToDerivedTypes="True">
                    <Setter Property="BackgroundColor" Value="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource Black}}"/>
                  </Style>
                </ResourceDictionary>
                """)
            .File("MainPage.xaml", Page("""
                <Label Text="hi" TextColor="{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}"/>
                """));
        var f = Only(fx.Run(), "MainPage.xaml");

        Assert.Equal(Category.Ok, f.Category);
        Assert.Equal("#000000", f.ColorsDark!.Bg);
        Assert.Equal("#FFFFFF", f.ColorsLight!.Bg);
    }

    [Fact] // 頁面的底是一張圖：不知道
    public void ABackgroundImageIsUnresolved()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Label Text="hi" TextColor="White"/>
            """, """BackgroundImageSource="bg.png" BackgroundColor="Black" """));
        var r = fx.Run();

        Assert.DoesNotContain(r.Findings, f => f.File == "MainPage.xaml");
        Assert.True(r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.BoundOrGradient) > 0);
    }

    // ── 寫死的主題 ──

    [Theory]
    [InlineData("UserAppTheme = AppTheme.Dark;", true)]
    [InlineData("Application.Current.UserAppTheme = Microsoft.Maui.ApplicationModel.AppTheme.Dark;", true)]
    [InlineData("// UserAppTheme = AppTheme.Dark;", false)]                                   // 註解掉的
    [InlineData("UserAppTheme = AppTheme.Dark; void L() { UserAppTheme = AppTheme.Light; }", false)] // 兩種都有
    [InlineData("UserAppTheme = PlatformAppTheme;", false)]                                   // 變數
    [InlineData("if (UserAppTheme == AppTheme.Dark) { }", false)]                             // 比較不是指派
    public void ACodeForcedThemeGradesOnlyThatSide(string code, bool forced)
    {
        using var fx = App()
            .File("App.xaml.cs", $"namespace A; partial class App {{ void M() {{ {code} }} }}")
            .File("MainPage.xaml", Page("""
                <Label Text="hi" TextColor="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource Black}}"/>
                """, """BackgroundColor="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource Gray100}}" """));
        var f = Only(fx.Run(), "MainPage.xaml");

        // 深色那一側是黑字疊淺灰（合格），淺色那一側是白字疊白（不合格）
        Assert.Equal(forced ? Category.Ok : Category.Fail, f.Category);
        if (forced) Assert.Equal(f.ColorsDark, f.ColorsLight);
    }

    // ── 一個 repo 裡好幾個 App ──

    [Fact] // maui-samples 的形狀：別的 App 的隱含 ContentPage 樣式設了 Background，不能讓這個 App 的頁面丟掉自己的底色
    public void AnotherAppsStylesDoNotLeakIn()
    {
        using var fx = App("A");
        fx.File("B/Resources/Styles/Colors.xaml", File.ReadAllText(Path.Combine(fx.Root, "A/Resources/Styles/Colors.xaml")))
          .File("B/App.xaml", File.ReadAllText(Path.Combine(fx.Root, "A/App.xaml")))
          .File("B/Resources/Styles/Styles.xaml", $$"""
              <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">
                <Style TargetType="ContentPage"><Setter Property="Background" Value="{StaticResource Gray900}"/></Style>
              </ResourceDictionary>
              """)
          .File("A/MainPage.xaml", Page("""<Label Text="hi" TextColor="White"/>""", """BackgroundColor="{StaticResource Primary}" """));
        var f = Only(fx.Run(), "A/MainPage.xaml");

        Assert.Equal("#512BD4", f.ColorsDark!.Bg);
    }

    [Fact]
    public void AnAppsOwnStylesStillApply()
    {
        using var fx = App("A");
        fx.File("A/Resources/Styles/Styles.xaml", $$"""
              <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">
                <Style TargetType="ContentPage"><Setter Property="Background" Value="{StaticResource Gray900}"/></Style>
              </ResourceDictionary>
              """)
          .File("A/MainPage.xaml", Page("""<Label Text="hi" TextColor="White"/>""", """BackgroundColor="{StaticResource Primary}" """));
        var f = Only(fx.Run(), "A/MainPage.xaml");

        Assert.Equal("#212121", f.ColorsDark!.Bg);
    }

    /// <summary>別的 App 的 Styles.xaml，內容自訂（同一個 repo 的另一個 App）。</summary>
    private static void OtherApp(Fixture fx, string dir, string styles)
    {
        fx.File(dir + "/Resources/Styles/Colors.xaml", File.ReadAllText(Path.Combine(fx.Root, "Z/Resources/Styles/Colors.xaml")))
          .File(dir + "/App.xaml", File.ReadAllText(Path.Combine(fx.Root, "Z/App.xaml")))
          .File(dir + "/Resources/Styles/Styles.xaml", $$"""
              <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">{{styles}}</ResourceDictionary>
              """);
    }

    [Fact] // PointOfSale 的形狀（2.2）：兩個 App 都有 Headline，別的 App 那一份不能蓋掉自己的
    public void ANamedStyleIsLookedUpInItsOwnAppFirst()
    {
        // 別的 App 排在前面（A < Z）：全域表「先到先贏」的時候，Z 的 Label 會拿到 A 的黑字
        using var fx = App("Z");
        OtherApp(fx, "A", """<Style x:Key="Headline" TargetType="Label"><Setter Property="TextColor" Value="Black"/></Style>""");
        fx.File("Z/Resources/Styles/Styles.xaml", $$"""
              <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">
                <Style x:Key="Headline" TargetType="Label"><Setter Property="TextColor" Value="White"/></Style>
              </ResourceDictionary>
              """)
          .File("Z/MainPage.xaml", Page("""<Label Text="hi" Style="{StaticResource Headline}"/>""", """BackgroundColor="{StaticResource Primary}" """));
        var f = Only(fx.Run(), "Z/MainPage.xaml");

        Assert.Equal("#FFFFFF", f.ColorsDark!.Fg);
    }

    [Fact] // 共用區（不在任何 App 底下）的樣式每個 App 都看得到
    public void ASharedNamedStyleIsStillFound()
    {
        using var fx = App("Z");
        fx.File("Shared/Styles.xaml", $$"""
              <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">
                <Style x:Key="Headline" TargetType="Label"><Setter Property="TextColor" Value="White"/></Style>
              </ResourceDictionary>
              """)
          .File("Z/MainPage.xaml", Page("""<Label Text="hi" Style="{StaticResource Headline}"/>""", """BackgroundColor="{StaticResource Primary}" """));
        var f = Only(fx.Run(), "Z/MainPage.xaml");

        Assert.Equal("#FFFFFF", f.ColorsDark!.Fg);
    }

    [Fact] // maui-samples 每個 App 都差 6～8 筆（2.2）：別的 App 有 Entry，不代表這個 App 的隱含 Entry 樣式有人用
    public void AnImplicitStyleIsOnlyUsedByItsOwnAppsElements()
    {
        using var fx = App("Z");
        OtherApp(fx, "A", "");
        fx.File("A/MainPage.xaml", Page("""<Entry Text="hi"/>"""))
          .File("Z/Resources/Styles/Styles.xaml", $$"""
              <ResourceDictionary xmlns="{{M}}" xmlns:x="{{X}}">
                <Style TargetType="Entry">
                  <Setter Property="TextColor" Value="Black"/>
                  <Setter Property="BackgroundColor" Value="Transparent"/>
                </Style>
              </ResourceDictionary>
              """);
        var r = fx.Run();

        var site = Assert.Single(r.UnresolvedSites, u => u.File == "Z/Resources/Styles/Styles.xaml");
        Assert.Equal(UnresolvedReason.TranslucentUncomposited, site.Reason);
    }

    // ── 視覺狀態 Normal ──

    private const string NormalWhiteOnPrimary = """
        <Setter Property="VisualStateManager.VisualStateGroups">
          <VisualStateGroupList>
            <VisualStateGroup x:Name="CommonStates">
              <VisualState x:Name="Normal">
                <VisualState.Setters>
                  <Setter Property="BackgroundColor" Value="{StaticResource Primary}"/>
                </VisualState.Setters>
              </VisualState>
            </VisualStateGroup>
          </VisualStateGroupList>
        </Setter>
        """;

    [Fact] // PointOfSale 的形狀：底色只寫在 Normal 狀態裡
    public void ANormalStateColourIsTheBaseAppearance()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Button Text="Go"/>
            """, """BackgroundColor="White" """,
            resources: $$"""<Style TargetType="Button"><Setter Property="TextColor" Value="White"/>{{NormalWhiteOnPrimary}}</Style>"""));
        var r = fx.Run();

        Assert.Contains(r.Findings, f => f.ColorsDark == new ContrastColors("#FFFFFF", "#512BD4"));
    }

    [Fact] // dotnet/maui#18103：隱含樣式自己的視覺狀態輸給元素自己寫的值
    public void AnImplicitStylesNormalStateLosesToALocalValue()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Button Text="Go" BackgroundColor="Black"/>
            """, """BackgroundColor="White" """,
            resources: $$"""<Style TargetType="Button"><Setter Property="TextColor" Value="White"/>{{NormalWhiteOnPrimary}}</Style>"""));
        var r = fx.Run();

        Assert.Contains(r.Findings, f => f.File == "MainPage.xaml" && f.ColorsDark == new ContrastColors("#FFFFFF", "#000000"));
    }

    [Fact] // 具名樣式的視覺狀態保有全權：贏過元素自己寫的值
    public void AKeyedStylesNormalStateBeatsALocalValue()
    {
        using var fx = App().File("MainPage.xaml", Page("""
            <Button Text="Go" BackgroundColor="Black" Style="{StaticResource Go}"/>
            """, """BackgroundColor="White" """,
            resources: $$"""<Style x:Key="Go" TargetType="Button"><Setter Property="TextColor" Value="White"/>{{NormalWhiteOnPrimary}}</Style>"""));
        var r = fx.Run();

        Assert.DoesNotContain(r.Findings, f => f.ColorsDark?.Bg == "#000000");
        Assert.Contains(r.Findings, f => f.ColorsDark == new ContrastColors("#FFFFFF", "#512BD4"));
    }

    // ── 降轉本身 ──

    [Fact] // x: 的 2009 版 URI 改成 2006 版：這支工具到處用 2006 版找 x:Key
    public void TheTwoThousandNineNamespaceIsRewritten()
    {
        var doc = XDocument.Parse($$"""<ContentPage xmlns="{{M}}" xmlns:x="{{X}}"><Label x:Name="a" TextColor="Red"/></ContentPage>""");
        Maui.Lower(doc, Maui.Context.Empty);
        var label = doc.Root!.Elements().Single();

        Assert.NotNull(label.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")));
        Assert.Equal("Red", label.Attribute("Foreground")?.Value);
        Assert.Null(label.Attribute("TextColor"));
    }
}
