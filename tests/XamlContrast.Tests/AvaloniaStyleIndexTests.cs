using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// Avalonia 選擇器樣式接上稽核之後的行為（<see cref="AvaloniaStyleIndex"/>）。
/// 解析本身由 <see cref="AvaloniaSelectorTests"/> 守，這一組走的是**真的稽核**。
///
/// <para><b>這一段的門檻是誠實，不是能力。</b>2026-12-10 在 SukiUI 上實查到的假警報：
/// <c>TextBox.axaml:96</c> 的 <c>Foreground="White"</c> 住在 <c>&lt;Button Classes="Rounded Flat"&gt;</c> 裡，
/// 而 <c>Button.axaml:330</c> 的 <c>&lt;Style Selector="^.Flat"&gt;</c> 把那顆按鈕的底設成強調色。
/// 讀不到選擇器樣式的時候那顆按鈕被當成「沒有底」，字色被配到**祖父層**，報出 light 1.03:1 的
/// light-fails —— 兩個比值手算都跟工具一致，<b>錯的不是算術，是它配到了一個執行期不存在的底</b>。</para>
///
/// <para>⚠ 所以**算不出來的時候絕對不可以穿透到祖先**。那是這一整組測試真正在守的事：
/// 每一條「不知道」的斷言都在擋一個會被編造出來的比值。</para>
///
/// <para>實測代價（SukiUI 219 個檔）：配對 201 → 95、覆蓋率 59.1% → 27.9%、exit 1 → exit 3，
/// 而且<b>一筆新的 fail 都沒有</b> —— 純粹是把配到祖先的那些撤回來（同 1.11 的 <c>bound-content</c>）。
/// 手動驗過撤掉的那些：<c>CardsView.axaml:88</c> 的 TextBlock 直接住在 <c>&lt;suki:GlassCard&gt;</c> 裡面，
/// 舊答案說它的底是視窗的 <c>{SukiStrongBackground}</c>，那是錯的。
/// 27.9% 對一個控制項函式庫來說不是異常：這支工具在 WPF 的控制項函式庫上本來就是
/// MahApps 3.9%、QuickLook 1.8%、v2rayN 0%。</para>
/// </summary>
public class AvaloniaStyleIndexTests
{
    private const string Av = "https://github.com/avaloniaui";
    private const string X = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>一個 Avalonia 專案：深淺色盤 ＋ 一份樣式檔 ＋ 一個畫面。</summary>
    private static Fixture Project(string styles, string view) => new Fixture().WithAvaloniaPalette()
        .File("Styles/Controls.axaml", $"""
            <Styles xmlns="{Av}" xmlns:x="{X}">
            {styles}
            </Styles>
            """)
        .File("Views/Main.axaml", $$"""
            <Window xmlns="{{Av}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
            {{view}}
            </Window>
            """);

    private static AuditResult Run(string styles, string view)
    {
        using var fx = Project(styles, view);
        return fx.Run();
    }

    [Fact] // ⚠ 這一條就是那個假警報的最小重现。按鈕被兩條選擇器打到（基礎的
           // Button 跟嵌套的 ^.Flat），而兩條的值不一樣。
           // ⚠ 「主體上兩條 setter 誰贏」沒有一份真的主題證得出來：Avalonia 自己的
           //   Fluent 不用這個形状 —— Button.xaml:14 把基礎 Background 設在**主體**上，
           //   accent 變體却畫在 ^ /template/ ContentPresenter 上（:72）。所以誠實的答案是**不知道**。
           // 重點不在「解得出 Flat 那個值」，而是**沒有穿透到祖先**：
           //   穿透得到的那個 light 1.03:1 手算也對，而它在執行期不存在。
    public void TwoSelectorsThatBothMatchStopTheWalkInsteadOfReachingTheAncestor()
    {
        var r = Run(
            styles: """
              <Style Selector="Button">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
                <Style Selector="^.Flat">
                  <Setter Property="Background" Value="{DynamicResource Fg}"/>
                </Style>
              </Style>
              """,
            view: """
              <Button Classes="Rounded Flat">
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
        // 沒有一筆配到視窗的 Dim —— 那是編造的那一個
        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.NoAncestorBackground));
    }

    [Fact] // class 沒帶的按鈕走的是無條件那一條，不是 .Flat
    public void WithoutTheClassTheUnconditionalSelectorWins()
    {
        var r = Run(
            styles: """
              <Style Selector="Button">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
                <Style Selector="^.Flat">
                  <Setter Property="Background" Value="{DynamicResource Fg}"/>
                </Style>
              </Style>
              """,
            view: """
              <Button Classes="Rounded">
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Equal("{Bg}", Assert.Single(r.Findings).Bg);
    }

    [Fact] // ⚠ 整段的重點：讀不懂選到誰的時候要記 unresolved，**不是**穿透到視窗的底。
           // 穿透得到的那個比值會看起來很篤定，而它在執行期不存在
    public void AnUnreadableSelectorStopsTheWalkInsteadOfFallingThrough()
    {
        var r = Run(
            styles: """
              <Style Selector="Button#PART_Special">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
              </Style>
              """,
            view: """
              <Button>
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
        // 絕對不能變成「配到祖先」或「祖先沒有底」那兩種 —— 那是編造與誤導
        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.NoAncestorBackground));
    }

    [Fact] // ⚠ 偽類是狀態、不是基礎外觀。實查 2066 個選擇器裡 1124 個帶偽類 ——
           // 算進「不可知」的話幾乎每個控制項都會變 unresolved，那就是永遠開火的閘門（憲法第 4 條）
    public void APseudoClassDoesNotPoisonTheBaseState()
    {
        var r = Run(
            styles: """
              <Style Selector="Button">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
                <Style Selector="^:pointerover">
                  <Setter Property="Background" Value="{DynamicResource Dim}"/>
                </Style>
              </Style>
              """,
            view: """
              <Button>
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Equal("{Bg}", Assert.Single(r.Findings).Bg);
        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
    }

    [Fact] // ⚠ /template/ 畫的是控制項模板裡那一層 —— 那是**既有的** template-painted 盲區，
           // 不是這一版新增的原因。混在一起會讓一個早就有名字的盲區看起來像新問題
           // （實測 SukiUI 的 GlassCard 全部變體都畫在 /template/ Border 上）
    public void ATemplateSelectorReportsTheExistingTemplatePaintedReason()
    {
        var r = Run(
            styles: """
              <Style Selector="Button /template/ Border">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
              </Style>
              """,
            view: """
              <Button>
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.TemplatePainted));
        Assert.Equal(0, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
    }

    [Fact] // 兩條讀得懂的選擇器給不同的值 → 執行期看樣式的合併順序，靜態不可知
           // （同 WPF 那邊 Agree 的規矩：候選不一致就不套用，不是挑第一個）
    public void SelectorsThatDisagreeAreNotResolved()
    {
        var r = Run(
            styles: """
              <Style Selector="Button">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
              </Style>
              <Style Selector=".Flat">
                <Setter Property="Background" Value="{DynamicResource Dim}"/>
              </Style>
              """,
            view: """
              <Button Classes="Flat">
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
    }

    [Fact] // ⚠ x:Key="{x:Type …}" 的 ControlTheme 是那個型別的**預設主題**（實查 262/386），套用到每個實例
    public void TheDefaultControlThemeIsApplied()
    {
        using var fx = new Fixture().WithAvaloniaPalette()
            .File("Themes/Button.axaml", $$"""
                <ResourceDictionary xmlns="{{Av}}" xmlns:x="{{X}}">
                  <ControlTheme x:Key="{x:Type Button}" TargetType="Button">
                    <Setter Property="Background" Value="{DynamicResource Bg}"/>
                  </ControlTheme>
                </ResourceDictionary>
                """)
            .File("Views/Main.axaml", $$"""
                <Window xmlns="{{Av}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
                  <Button><TextBlock Foreground="{DynamicResource Fg}" Text="hi"/></Button>
                </Window>
                """);
        var r = fx.Run();

        Assert.Equal("{Bg}", Assert.Single(r.Findings).Bg);
    }

    [Fact] // ⚠ 具名 x:Key 的 ControlTheme（實查 117/386）只在 Theme="{StaticResource …}" 引用處生效，
           // 而引用得到誰靜態追不出來 —— 拿它當預設會對沒有引用它的控制項編出一個顏色
    public void ANamedControlThemeIsNotTreatedAsTheDefault()
    {
        using var fx = new Fixture().WithAvaloniaPalette()
            .File("Themes/Button.axaml", $$"""
                <ResourceDictionary xmlns="{{Av}}" xmlns:x="{{X}}">
                  <ControlTheme x:Key="FancyButton" TargetType="Button">
                    <Setter Property="Background" Value="{DynamicResource Bg}"/>
                  </ControlTheme>
                </ResourceDictionary>
                """)
            .File("Views/Main.axaml", $$"""
                <Window xmlns="{{Av}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
                  <Button><TextBlock Foreground="{DynamicResource Fg}" Text="hi"/></Button>
                </Window>
                """);
        var r = fx.Run();

        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
    }

    [Fact] // ⚠ 寫在控制項自己的 <Control.Styles> 裡的只管那一棵子樹，不是全專案 ——
           // 當成全域會對別的地方的同型別元素換掉一個沒被換掉的底
    public void StylesInsideAControlAreNotGlobal()
    {
        using var fx = new Fixture().WithAvaloniaPalette()
            .File("Views/Main.axaml", $$"""
                <Window xmlns="{{Av}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
                  <StackPanel>
                    <StackPanel.Styles>
                      <Style Selector="Button">
                        <Setter Property="Background" Value="{DynamicResource Bg}"/>
                      </Style>
                    </StackPanel.Styles>
                    <Button><TextBlock Foreground="{DynamicResource Fg}" Text="hi"/></Button>
                  </StackPanel>
                </Window>
                """);
        var r = fx.Run();

        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
    }

    [Fact] // ⚠ 元素自己寫的 Background 是**事實**，選擇器樣式是推論 —— 事實優先。
           // 倒過來的話元素明寫的值會被一個推論蓋掉（同 1.6 模板分層那條的教訓）
    public void TheElementsOwnBackgroundBeatsTheSelector()
    {
        var r = Run(
            styles: """
              <Style Selector="Button">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
              </Style>
              """,
            view: """
              <Button Background="{DynamicResource Dim}">
                <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
              </Button>
              """);

        Assert.Equal("{Dim}", Assert.Single(r.Findings).Bg);
    }

    [Fact] // ⚠ WPF 專案拿到的是 AvaloniaStyleIndex.Empty —— 那條路一個位元都不變。
           // 一份 WPF 的 <Style Selector> （不合法、但寫得出來）不該改變任何數字
    public void AWpfProjectIsNotTouchedByTheSelectorIndex()
    {
        const string Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        static AuditResult Go(string extra)
        {
            using var fx = new Fixture().WithPalette()
                .File("Views/Main.xaml", $$"""
                    <Window xmlns="{{Wpf}}" xmlns:x="{{X}}" Background="{DynamicResource Dim}">
                      <Button><TextBlock Foreground="{DynamicResource Fg}" Text="hi"/></Button>
                    </Window>
                    """)
                .File("Styles/Extra.xaml", extra);
            return fx.Run();
        }

        var plain = Go($"<ResourceDictionary xmlns=\"{Wpf}\" xmlns:x=\"{X}\"/>");
        var withSelector = Go($$"""
            <ResourceDictionary xmlns="{{Wpf}}" xmlns:x="{{X}}">
              <Style Selector="Button">
                <Setter Property="Background" Value="{DynamicResource Bg}"/>
              </Style>
            </ResourceDictionary>
            """);

        Assert.Equal(DialectScope.WpfGroup, withSelector.AuditedDialect);
        Assert.Equal(plain.Pairs, withSelector.Pairs);
        Assert.Equal(
            plain.Findings.Select(f => $"{f.File}:{f.Line} {f.Fg} {f.Bg}"),
            withSelector.Findings.Select(f => $"{f.File}:{f.Line} {f.Fg} {f.Bg}"));
        Assert.Equal(0, withSelector.UnresolvedBy.GetValueOrDefault(UnresolvedReason.AvaloniaSelector));
    }

    [Fact] // 一個選擇器都沒有的 Avalonia 專案照舊穿透到祖先（純加法，不是把答案丟掉）
    public void WithNoSelectorsTheAncestorIsStillUsed()
    {
        var r = Run(styles: "", view: """
            <Button>
              <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
            </Button>
            """);

        Assert.Equal("{Dim}", Assert.Single(r.Findings).Bg);
    }

    [Fact] // ⚠ Avalonia 內建的 Fluent／Simple 色票表**刻意沒有收**，不是漏掉 ——
           // 同 MahApps 刻意沒有表（LibraryThemeTests.MahAppsHasNoTableOnPurpose）。
           //
           // ⚠ 這個決定是量出來的，而且推翻了工作清單上的原始判斷（「最便宜的一格：缺的是色票表」）。
           //   2026-12-10 拿六個語料專案逐鍵對過內建主題的 1206 個 x:Key，內建表補得到的鍵：
           //     sukiui 0／25、ursa 0／21、fluentavalonia 1／23、semi-avalonia 1／2、
           //     avalonia（框架自己）15／21、avsamples 0／0。
           //   **五個第三方專案合計 2 個鍵**，而 SukiUI 那 25 個查不到的鍵是它自己 demo 的插圖鍵
           //   （CamAluH、SkAxle、FnBlurDisc），內建表一個都補不到。
           //
           // ⚠ 而 avalonia 那 15 個裡最大的 SystemControlHighlightAccentBrush（阻擋 107 處）指向
           //   {DynamicResource SystemAccentColor}，主題檔從頭到尾沒定義它 —— 那是作業系統給的
           //   使用者強調色。照這支工具既有的規則（WinUiTheme／LibraryThemes 的 runtime 桶）它不給值，
           //   **所以那 107 處加了表照樣解不出來**。扣掉強調色衍生的，真正會解開的大約 20 處，
           //   而且幾乎全在 Avalonia 自己的 repo 裡。
           //
           // ⚠ Avalonia 的 app 卡住的不是內建色票，是 ControlTheme 與模板的結構
           //   （avalonia-selector 那一桶）。收一張表要付的是兩份內嵌 JSON、THIRD-PARTY-NOTICES 的
           //   維護義務（相依換版要跟著改）與一條重產測試 —— 換到大約 0 組配對。
           //   形狀跟 repo 裡記了三次「量了三次都說不要接」的 VSM 一樣。
           //
           // 這條測試釘住的是**行為**不是旗標：哪天有人「順手補齊」那張表，這裡會紅。
    public void AvaloniaBuiltInPalettesAreNotBundledOnPurpose()
    {
        var r = Run(styles: "", view: """
            <Button Background="{DynamicResource ButtonBackgroundPointerOver}">
              <TextBlock Foreground="{DynamicResource Fg}" Text="hi"/>
            </Button>
            """);

        // ButtonBackgroundPointerOver 是 Avalonia Fluent 定義的鍵，這個專案沒有定義它
        Assert.Empty(r.Findings);
        Assert.Equal(1, r.UnresolvedBy.GetValueOrDefault(UnresolvedReason.UnknownPaletteKey));
    }

}
