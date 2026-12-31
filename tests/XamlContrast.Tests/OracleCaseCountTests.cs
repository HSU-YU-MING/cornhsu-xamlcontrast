using System.Text.RegularExpressions;

namespace XamlContrast.Tests;

/// <summary>
/// `prototype/ContrastOracle` 有幾個案例，是 prototype/README.md 與 CHANGELOG 手寫的一個數字 ——
/// 而 oracle 不在 `XamlContrast.slnx` 裡，所以加一個案例不會讓任何東西紅。
/// 1.13 後半加了 `keyed-template` 兩案之後那個數字就停在 19，實際是 21（2026-12-15 查出來的）。
///
/// ⚠ 這一條守的跟 `verify-readme-sample.ps1` 是同一件事：**文件跟快照一樣會謊報健康**。
/// 差別在這裡沒有「跑一次再比對」的選項（oracle 要 Windows、要開真的視窗），
/// 所以比的是「原始碼裡有幾個案例」與「文件說有幾個」。
/// </summary>
public class OracleCaseCountTests
{
    [Fact]
    public void The_documents_say_how_many_oracle_cases_there_really_are()
    {
        var root = RepoRoot();
        var source = Path.Combine(root, "prototype", "ContrastOracle", "Program.cs");
        Assert.True(File.Exists(source), $"找不到 oracle 的原始碼：{source}");

        // 案例是 `new("name", "why", …)`，一個一行開頭。
        var cases = Regex.Matches(File.ReadAllText(source), @"^\s+new\(""[a-z][a-z-]*"",",
            RegexOptions.Multiline, TimeSpan.FromSeconds(1)).Count;
        Assert.True(cases > 15, $"只數到 {cases} 個案例 —— 數法大概壞了，不是真的少了那麼多");

        // ⚠ 兩份文件都要對：prototype/README.md 是給接手的人看的，CHANGELOG 是給使用者看的，
        // 只對一邊的話另一邊會繼續漂。
        foreach (var (file, pattern) in new[]
        {
            ("prototype/README.md", @"# (\d+) 案全跑"),
            ("CHANGELOG.md", @"compares\. (\d+) cases"),
            ("CHANGELOG.md", @"那一對顏色。(\d+) 案"),
        })
        {
            var text = File.ReadAllText(Path.Combine(root, file));
            var said = Regex.Match(text, pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
            Assert.True(said.Success, $"{file} 找不到案例數那句話（樣式 {pattern}）—— 改了措辭就要改這裡");
            Assert.Equal(cases.ToString(), said.Groups[1].Value);
        }
    }

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "samples", "shared-screens")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("samples/shared-screens");
    }
}
