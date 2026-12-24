namespace XamlContrast.Tests;

/// <summary>
/// 重產內建主題表的那幾條（<see cref="LibraryThemeTests"/>、<see cref="WinUiThemeTests"/>）：指定的環境變數
/// 指向上游的 checkout 才跑，沒設就**略過並說明**。
///
/// ⚠ 2.5 之前它們是普通的 [Fact]、開頭一行 <c>if (string.IsNullOrEmpty(src)) return;</c> —— 每一次
///   <c>dotnet test</c> 都把它們算成「通過」，但它們什麼都沒做（2026-12-24 稽核）。通過數因此多算四條，
///   而真的有人要重產、卻把變數名打錯時，看到的也是綠燈。略過才是它們真正的狀態。
/// </summary>
public sealed class RegenerateFactAttribute : FactAttribute
{
    public RegenerateFactAttribute(string sourceVariable)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(sourceVariable)))
            Skip = $"重產內建主題表用：設 {sourceVariable}（上游 checkout）才跑，見 CLAUDE.md";
    }
}
