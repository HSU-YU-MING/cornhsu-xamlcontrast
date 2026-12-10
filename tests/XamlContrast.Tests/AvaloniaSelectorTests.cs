using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// Avalonia 選擇器的解析（<see cref="AvaloniaStyles"/>）。
///
/// <para>每一條都對著 2026-12-10 實查到的寫法：SukiUI 219 個檔、Avalonia 內建主題 167、
/// 官方範例 69，合計 2066 個選擇器。分佈見 <c>AvaloniaStyles</c> 的註解。</para>
///
/// <para>⚠ 這一組的重點不是「選擇器引擎做得多完整」，是**讀不懂的時候有沒有誠實地說不知道**。
/// 往「可能選到」那邊錯只會讓更多組變成 unresolved；往另一邊錯會編造一個執行期不存在的底。</para>
/// </summary>
public class AvaloniaSelectorTests
{
    private static AvaloniaStyles.Selector One(string sel, string? parent = null)
    {
        var parents = parent is null ? null : AvaloniaStyles.Parse(parent, null);
        return Assert.Single(AvaloniaStyles.Parse(sel, parents));
    }

    private static bool Hit(string sel, string type, string classes, string? parent = null)
        => AvaloniaStyles.Matches(One(sel, parent), type, AvaloniaStyles.ClassesOf(
            System.Xml.Linq.XElement.Parse($"<{type} Classes=\"{classes}\"/>")));

    [Fact] // 最單純的：型別選擇器 = WPF 的隱含樣式
    public void ATypeSelectorIsAnImplicitStyle()
    {
        var s = One("TextBlock");
        Assert.Equal("TextBlock", s.Type);
        Assert.Empty(s.Classes);
        Assert.True(s.Resolvable);
        Assert.False(s.IsState);
        Assert.True(Hit("TextBlock", "TextBlock", ""));
        Assert.False(Hit("TextBlock", "Button", ""));
    }

    [Fact] // ⚠ 這一條就是那個假警報：Button.axaml 的 ^.Flat 畫了 Classes="Rounded Flat" 那顆按鈕的底
    public void TheNestedClassSelectorFromTheRealFalseAlarm()
    {
        var s = One("^.Flat", parent: "Button");

        Assert.Equal("Button", s.Type);
        Assert.Equal(["Flat"], s.Classes);
        Assert.True(s.Resolvable);
        Assert.True(Hit("^.Flat", "Button", "Rounded Flat", parent: "Button"));
        // class 沒帶的按鈕不該被它畫到
        Assert.False(Hit("^.Flat", "Button", "Rounded", parent: "Button"));
    }

    [Fact] // 多個 class 要全部對上（AND，不是 OR）
    public void EveryClassInTheSelectorMustBePresent()
    {
        Assert.True(Hit(".Rounded.Flat", "Button", "Rounded Flat Extra"));
        Assert.False(Hit(".Rounded.Flat", "Button", "Flat"));
    }

    [Fact] // 沒有型別的 class 選擇器選到任何帶那個 class 的元素
    public void AClassOnlySelectorHasNoType()
    {
        var s = One(".Accent");
        Assert.Null(s.Type);
        Assert.Equal(["Accent"], s.Classes);
        Assert.True(Hit(".Accent", "Border", "Accent"));
        Assert.True(Hit(".Accent", "TextBlock", "Accent"));
    }

    [Theory] // 逗號是「或」—— 實查第二多的寫法（^:pointerover, ^:flyout-open 13 處）
    [InlineData("^:pointerover, ^:flyout-open", 2)]
    [InlineData("TextBlock, Button, Border", 3)]
    public void ACommaMeansSeveralSelectors(string sel, int count)
        => Assert.Equal(count, AvaloniaStyles.Parse(sel, AvaloniaStyles.Parse("Button", null)).Count);

    [Fact] // ⚠ 括號裡的逗號不切（:is(Button, TextBlock)）
    public void ACommaInsideParenthesesIsNotASeparator()
        => Assert.Single(AvaloniaStyles.Parse(":is(Button, TextBlock)", null));

    [Theory] // ⚠ 偽類是**狀態**，不是基礎外觀 —— 1124 個選擇器帶偽類，把它們算進
             // 「不可知」的話幾乎每個控制項都會變 unresolved，那就是永遠開火的閘門
    [InlineData("^:pointerover")]
    [InlineData("^:pressed:pointerover")]
    [InlineData("^:checked")]
    [InlineData("^:disabled")]
    public void APseudoClassIsAState(string sel)
    {
        var s = One(sel, parent: "Button");
        Assert.True(s.IsState);
        // 型別照樣讀得出來（狀態是這個型別的狀態）
        Assert.Equal("Button", s.Type);
    }

    [Fact] // 偽類剝掉之後 class 還讀得到，而且不會把 :pointerover 當成 class
    public void APseudoClassIsNotAClass()
    {
        var s = One("^.Flat:pointerover", parent: "Button");
        Assert.Equal(["Flat"], s.Classes);
        Assert.True(s.IsState);
    }

    [Theory] // ⚠ 這幾種讀不懂選到誰 —— 一律只能讓答案變成「不知道」，不能當確定的值
    [InlineData("^ /template/ Border", true)]            // 1404 處：畫的是模板內部
    [InlineData("^ /template/ ContentPresenter#PART_X", true)]
    [InlineData("#PART_Background", false)]              // 1248 處帶 #Name
    [InlineData("Button > TextBlock", false)]            // 35 處組合器
    [InlineData("Button TextBlock", false)]              // 空白後代
    [InlineData("Button[IsVisible=True]", false)]        // 屬性選擇器
    [InlineData("Button:not(.Flat)", false)]
    public void TheSelectorsThisToolCannotResolve(string sel, bool template)
    {
        var s = One(sel, parent: "Button");
        Assert.False(s.Resolvable);
        Assert.Equal(template, s.Template);
    }

    [Fact] // /template/ 的**主體**仍然讀得出來：那是「這個型別的模板內部被畫了」
    public void ATemplateSelectorKeepsItsSubject()
    {
        var s = One("^ /template/ Border", parent: "Button");
        Assert.Equal("Button", s.Type);
        Assert.True(s.Template);
    }

    [Fact] // ⚠ 外層不知道是誰的時候，^ 讀不懂 —— 不可以當成「選到所有東西」
    public void ACaretWithNoParentIsUnreadable()
    {
        var s = One("^.Flat");
        Assert.False(s.Resolvable);
    }

    [Fact] // ⚠ 外層讀不懂的話，巢狀的也讀不懂（不確定會傳染，確定不會）
    public void AnUnreadableParentPoisonsItsNesting()
    {
        var parents = AvaloniaStyles.Parse("Button > Border", null);
        var s = Assert.Single(AvaloniaStyles.Parse("^.Flat", parents));
        Assert.False(s.Resolvable);
    }

    [Fact] // 帶命名空間前綴的型別（suki|SukiWindow）—— SukiUI 到處這樣寫
    public void ANamespacePrefixOnTheTypeIsStripped()
    {
        Assert.Equal("SukiWindow", One("suki|SukiWindow").Type);
        Assert.True(Hit("suki|SukiWindow", "SukiWindow", ""));
    }

    [Fact] // Classes.Flat="True" 是第二種寫法
    public void ClassesCanBeWrittenOneAttributeEach()
    {
        var el = System.Xml.Linq.XElement.Parse("<Button Classes.Flat=\"True\" Classes.Round=\"False\"/>");
        var c = AvaloniaStyles.ClassesOf(el);
        Assert.Contains("Flat", c);
        Assert.DoesNotContain("Round", c);
    }

    [Fact] // ⚠ Classes.Flat="{Binding X}" 執行期才知道 —— 當成**有**那個 class：
           // 往「可能被畫」那邊錯只會讓它變成不知道，往另一邊錯會配到祖先的底
    public void ABoundClassCountsAsPresent()
    {
        var el = System.Xml.Linq.XElement.Parse("<Button Classes.Flat=\"{Binding IsFlat}\"/>");
        Assert.Contains("Flat", AvaloniaStyles.ClassesOf(el));
    }

    [Fact] // CouldMatch 比 Matches 寬：讀不懂的選擇器用它問，而且沒指定型別時一律算可能
    public void CouldMatchIsDeliberatelyGenerous()
    {
        Assert.True(AvaloniaStyles.CouldMatch(One("#PART_X"), "Button"));
        Assert.True(AvaloniaStyles.CouldMatch(One("Button > TextBlock", parent: "Button"), "Button"));
        Assert.False(AvaloniaStyles.CouldMatch(One("TextBlock"), "Button"));
    }
}
