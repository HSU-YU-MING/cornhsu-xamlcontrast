using System.Text.RegularExpressions;

namespace XamlContrast.Tests;

/// <summary>維護者自己的兩個 workflow（ci.yml、release.yml）的規矩。action.yml 的那一份在 <see cref="ActionContractTests"/>。</summary>
public class WorkflowContractTests
{
    private static string Yml(string workflow) => File.ReadAllText(Repo.PathOf(workflow)).Replace("\r\n", "\n");

    /// <summary>每一個 <c>run:</c> 區塊（單行、<c>|</c> 與 <c>&gt;</c> 都算）的內容。</summary>
    private static List<string> RunBlocks(string yml) => Regex.Matches(yml,
            @"^(?<indent> +)(?:- )?run: (?:[|>]\n(?<body>(?:\k<indent> {2,}.*\n|\n)*)|(?<line>.+)\n)", RegexOptions.Multiline)
        .Select(m => m.Groups["body"].Success && m.Groups["body"].Length > 0 ? m.Groups["body"].Value : m.Groups["line"].Value)
        .ToList();

    [Theory] // 2.5（2026-12-24 稽核）：step output、tag 名、事件欄位一律經 env: 進 run:，不直接 ${{ }} 內插。
             // 內插是 shell 看到指令之前的字串替換，而 release 這個 job 拿得到 NuGet 的臨時金鑰與 contents: write
    [InlineData(".github/workflows/release.yml", 6)]
    [InlineData(".github/workflows/ci.yml", 8)]
    public void RunBlocksNeverInterpolateOutputsOrEventFields(string workflow, int atLeast)
    {
        var blocks = RunBlocks(Yml(workflow));
        Assert.True(blocks.Count >= atLeast, $"{workflow}: 只找到 {blocks.Count} 個 run: 區塊，解析可能壞了");
        Assert.All(blocks, body => Assert.DoesNotMatch(@"\$\{\{\s*(steps\.|github\.event|github\.ref|github\.head_ref|inputs\.)", body));
    }

    [Fact] // 發版前的 demo 守門跟 CI 的同一組計數（2.5 之前 release 只看退出碼：少抓一組、豁免或壓掉的計數壞了，退出碼照樣是 1）
    public void TheReleaseDemoGateChecksTheSameCountsAsCi()
    {
        const string counts = ".exitCode == 1 and .summary.counts.fail == 3 and .summary.disabledExempt == 1 and .summary.suppressed == 1";
        Assert.Contains(counts, Yml(".github/workflows/ci.yml"), StringComparison.Ordinal);
        Assert.Contains(counts, Yml(".github/workflows/release.yml"), StringComparison.Ordinal);
    }

    [Fact] // Action 實跑的 job：本地 feed 寫進使用者層的 NuGet.Config，workspace 放一份會讓安裝失敗的 nuget.config ——
           // Action 還從 workspace 讀來源的話，這個 job 就紅（2.5，Action 改在 $RUNNER_TEMP 的空資料夾裡裝）。
           // 而且第一次呼叫的結果要在第二次之前核對（第二次會刪掉報告；outcome 是 failure 不代表 gate 擋了）
    public void TheActionJobProvesTheWorkspaceNugetConfigIsIgnored()
    {
        var ci = Yml(".github/workflows/ci.yml");
        Assert.Contains("--configfile \"$cfg\"", ci, StringComparison.Ordinal);
        Assert.Contains("$HOME/.nuget/NuGet/NuGet.Config", ci, StringComparison.Ordinal);
        Assert.Contains("$APPDATA/NuGet/NuGet.Config", ci, StringComparison.Ordinal);
        Assert.Matches(@"<clear />.*\.invalid/v3/index\.json.*> nuget\.config", ci);
        var first = ci.IndexOf("- name: First call", StringComparison.Ordinal);
        var check = ci.IndexOf("- name: The first call ran the audit", StringComparison.Ordinal);
        var second = ci.IndexOf("- name: Second call", StringComparison.Ordinal);
        Assert.True(first > 0 && first < check && check < second, "第一次呼叫的核對要夾在兩次呼叫中間");
    }
}
