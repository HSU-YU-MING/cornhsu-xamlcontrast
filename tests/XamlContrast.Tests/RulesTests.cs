using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// <c>--rules</c>（1.12）：規則目錄。四件套對齊那一項。
///
/// 守三件事：
///   1. 目錄不能跟報告漂開 —— 每一個 slug 都要出現，而且是 Report 的標籤函式吐出來的
///      那一份（抄一份字串就會在某次改名之後靜靜對不上）。新增一個 UnresolvedReason
///      而忘了寫說明，這裡會紅。
///   2. 不能宣告一個這次沒在量的標準：設定檔改過門檻之後不印 WCAG 條號。
///   3. 它不稽核，所以任何稽核的輸入都是用法錯誤 —— 默默忽略的人會以為報告寫出來了。
/// </summary>
public class RulesTests
{
    [Fact]
    public void It_prints_and_exits_zero_without_a_project_root()
    {
        var r = Cli.Run("--rules");
        Assert.Equal(0, r.Exit);
        Assert.Contains("contrast ratio", r.Out, StringComparison.Ordinal);
        Assert.Equal("", r.Err);
    }

    [Fact] // ⚠ 新增一個原因而忘了寫說明，這條會紅。那正是它存在的理由
    public void Every_unresolved_reason_is_in_the_catalogue()
    {
        var text = Cli.Run("--rules").Out;
        foreach (UnresolvedReason reason in Enum.GetValues<UnresolvedReason>())
        {
            Assert.Contains(Report.ReasonLabel(reason), text, StringComparison.Ordinal);
            Assert.NotEqual("", Rules.Explain(reason));
        }
    }

    [Fact]
    public void Every_category_and_symmetry_slug_is_in_the_catalogue()
    {
        var text = Cli.Run("--rules").Out;
        foreach (Category c in Enum.GetValues<Category>())
            Assert.Contains(Report.CategoryLabel(c), text, StringComparison.Ordinal);
        foreach (Symmetry s in Enum.GetValues<Symmetry>())
            Assert.Contains(Report.SymmetryLabel(s), text, StringComparison.Ordinal);
    }

    [Fact] // 「還有不有救」才是使用者要的那一刀：漏了 1373 組，其中幾組只要宣告一個背景色
    public void Each_reason_says_whether_it_can_be_fixed_in_the_project()
    {
        var text = Cli.Run("--rules").Out;
        Assert.Contains("[fix]", text, StringComparison.Ordinal);
        Assert.Contains("[hard]", text, StringComparison.Ordinal);

        // 兩邊都要有成員，不然這一刀等於沒分
        var all = Enum.GetValues<UnresolvedReason>();
        Assert.Contains(all, Rules.IsRemediable);
        Assert.Contains(all, r => !Rules.IsRemediable(r));
    }

    [Fact] // 憲法第 2 條：「工具沒看到」與「看到了沒問題」必須分得開
    public void It_says_that_unresolved_is_not_a_pass()
    {
        var text = Cli.Run("--rules").Out;
        Assert.Contains("Not graded is not the same as fine", text, StringComparison.Ordinal);
        Assert.Contains("--min-coverage", text, StringComparison.Ordinal);
    }

    [Fact] // 2026-07-30 的那個缺陷：對稱被當成「刻意低對比」的證據，於是整批藏起來
    public void Symmetry_is_marked_as_not_being_evidence_of_intent()
        => Assert.Contains("NOT evidence of intent", Cli.Run("--rules").Out, StringComparison.Ordinal);

    [Fact]
    public void The_default_thresholds_name_the_wcag_criterion()
    {
        var text = Cli.Run("--rules").Out;
        Assert.Contains("4.5:1", text, StringComparison.Ordinal);
        Assert.Contains("3.0:1", text, StringComparison.Ordinal);
        Assert.Contains("WCAG 1.4.3 (AA)", text, StringComparison.Ordinal);
    }

    [Fact] // ⚠ 這條是重點：門檻被改過之後還掛 WCAG 的條號，等於幫使用者宣告一個
           // 這次根本沒在量的標準。調高（7.0 是 AAA）錯得明顯，調低錯得危險 ——
           // 報告會掛著 AA 的名字，實際上比 AA 鬆
    public void A_changed_threshold_does_not_claim_wcag()
    {
        var dir = Directory.CreateTempSubdirectory("xc-rules-cfg");
        try
        {
            var cfg = Path.Combine(dir.FullName, "c.json");
            File.WriteAllText(cfg, """{ "thresholds": { "normalText": 7.0, "largeText": 4.5 } }""");

            var r = Cli.Run("--rules", "--config", cfg);
            Assert.Equal(0, r.Exit);
            Assert.Contains("7.0:1", r.Out, StringComparison.Ordinal);
            Assert.Contains("NOT the WCAG 1.4.3 (AA) thresholds", r.Out, StringComparison.Ordinal);
            // 條號不能出現在門檻那一行上
            Assert.DoesNotContain("7.0:1        WCAG", r.Out, StringComparison.Ordinal);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void A_config_path_that_does_not_exist_is_still_an_error()
    {
        var r = Cli.Run("--rules", "--config", Path.Combine(Path.GetTempPath(), "xc-no-such-config.json"));
        Assert.Equal(2, r.Exit);
        Assert.Contains("config file not found", r.Err, StringComparison.Ordinal);
    }

    [Theory] // 默默忽略更糟：打 `. --rules --json r.json` 的人會以為報告寫出來了
    [InlineData("--json", "r.json")]
    [InlineData("--sarif", "r.sarif")]
    [InlineData("--baseline", "b.json")]
    public void It_rejects_audit_inputs(string flag, string value)
    {
        var r = Cli.Run("--rules", flag, value);
        Assert.Equal(2, r.Exit);
        Assert.Contains("audits nothing", r.Err, StringComparison.Ordinal);
        Assert.Contains(flag, r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_root_with_rules_is_an_error_too()
    {
        var r = Cli.Run("--rules", Directory.GetCurrentDirectory());
        Assert.Equal(2, r.Exit);
        Assert.Contains("a project root", r.Err, StringComparison.Ordinal);
    }
}
