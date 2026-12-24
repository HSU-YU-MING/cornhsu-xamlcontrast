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
            // 新增一個原因而只寫了英文，這裡會紅：那一行會默默照英文印，而只有讀中文的
            // 使用者看得到，他們會以為那一行本來就是英文
            Assert.NotEqual("", Rules.Explain(reason, Lang.En));
            Assert.NotEqual("", Rules.Explain(reason, Lang.ZhHant));
            Assert.NotEqual(Rules.Explain(reason, Lang.En), Rules.Explain(reason, Lang.ZhHant));
        }

        // ⚠ 兩個原因共用同一句說明 = 其中一個落到了 `_` 這個 arm。2026-12-10 真的發生過：
        //   #82 加了 `avalonia-selector` 而沒寫它的說明，目錄對它印了 `bound-content` 的句子。
        //   「非空」擋不住那種錯 —— 一句看起來很合理但講的是另一回事的說明，比空白更難發現。
        foreach (var lang in new[] { Lang.En, Lang.ZhHant })
        {
            var said = Enum.GetValues<UnresolvedReason>().Select(r => Rules.Explain(r, lang)).ToArray();
            Assert.Equal(said.Length, said.Distinct(StringComparer.Ordinal).Count());
        }
    }

    /// <summary>
    /// 目錄逐行都要翻到。
    ///
    /// 做法是**比對兩種語言的輸出**，而不是挑幾句來看：兩邊一模一樣的那些行，必須全部是
    /// 對齊的那幾欄（slug、[fix]／[hard]、框架名）—— 那些刻意不翻，因為它們是對外名稱
    /// （JSON、SARIF、baseline 鍵與 CI 腳本 match 的就是它們）。
    ///
    /// ⚠ 這個形狀是刻意選的：加一段英文而忘了中文，那一段在兩邊會**一模一樣**，於是這條紅。
    /// 寫成「挑幾句英文確認不見了」的話，新加的那一段永遠不在那張清單上。
    /// ⚠ 也不要改成「行數要一樣」：兩種語言各自折行，行數本來就可以不同。
    /// </summary>
    [Fact]
    public void The_catalogue_is_translated_line_by_line()
    {
        static List<string> Lines(string lang)
        {
            var r = Cli.Run("--rules", "--lang", lang);
            Assert.Equal(0, r.Exit);
            Assert.Equal("", r.Err);
            return [.. r.Out.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0)];
        }

        var english = Lines("en");
        var chinese = Lines("zh-Hant");
        Assert.True(english.Count > 30, $"目錄只有 {english.Count} 行 -- 接線是不是變了？");

        // 不翻的那幾欄：三組 slug，加上框架那兩列的右半（框架名本身）
        string[] keep =
        [
            .. Enum.GetValues<Category>().Select(Report.CategoryLabel),
            .. Enum.GetValues<Symmetry>().Select(Report.SymmetryLabel),
            .. Enum.GetValues<UnresolvedReason>().Select(Report.ReasonLabel),
            "Xamarin.Forms", "WinUI/UWP",
        ];
        foreach (var line in english.Intersect(chinese, StringComparer.Ordinal))
            Assert.True(keep.Any(k => line.Contains(k, StringComparison.Ordinal)),
                $"這一行兩種語言一模一樣，而它不是對齊的那幾欄 —— 中文漏了：{line}");

        // 對外名稱在中文那一份照舊是它們本來的樣子
        var zh = string.Join("\n", chinese);
        foreach (var k in keep) Assert.Contains(k, zh, StringComparison.Ordinal);
        Assert.Contains("[fix]", zh, StringComparison.Ordinal);
        Assert.Contains("[hard]", zh, StringComparison.Ordinal);
        Assert.Contains("--min-coverage", zh, StringComparison.Ordinal);
        Assert.Contains("XC0001", zh, StringComparison.Ordinal);
        Assert.Contains("xamlcontrast-ignore", zh, StringComparison.Ordinal);
        Assert.Contains("SystemAccentColor", zh, StringComparison.Ordinal);
    }

    [Fact] // ⚠ 認不得的語言代號不能默默退回英文：那會讓使用者以為翻譯沒做
    public void An_unknown_language_is_a_usage_error()
    {
        var r = Cli.Run("--rules", "--lang", "de");
        Assert.Equal(2, r.Exit);
        Assert.Equal("", r.Out);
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

    [Theory] // 設定檔讀得到、內容不合法：一樣是 exit 2 而且說出哪裡錯 —— 不能印一份預設門檻的目錄然後 exit 0
             // （那份目錄會掛著 WCAG 的條號，而使用者的設定檔其實沒被讀進來）。2026-12-24 稽核補的
    [InlineData("""{ "bogus": 1 }""", "unknown property 'bogus'")]
    [InlineData("""{ "thresholds": { "normalText": 3.0, "largeText": 4.5 } }""", "largeText")]
    [InlineData("{ not json", "is not valid JSON")]
    public void A_config_that_cannot_be_used_is_an_error(string content, string says)
    {
        var dir = Directory.CreateTempSubdirectory("xc-rules-badcfg");
        try
        {
            var cfg = Path.Combine(dir.FullName, "c.json");
            File.WriteAllText(cfg, content);

            var r = Cli.Run("--rules", "--config", cfg);
            Assert.True(r.Exit == 2, r.ToString());
            Assert.Contains(says, r.Err, StringComparison.Ordinal);
            Assert.DoesNotContain("Unhandled exception", r.Err, StringComparison.Ordinal);
            Assert.DoesNotContain("WCAG 1.4.3", r.Out, StringComparison.Ordinal);
        }
        finally { dir.Delete(true); }
    }

    [Fact] // 改過的門檻在中文目錄裡一樣要說「不是 WCAG 的門檻」，而且不掛條號
    public void A_changed_threshold_does_not_claim_wcag_in_chinese_either()
    {
        var dir = Directory.CreateTempSubdirectory("xc-rules-cfg-zh");
        try
        {
            var cfg = Path.Combine(dir.FullName, "c.json");
            File.WriteAllText(cfg, """{ "thresholds": { "normalText": 7.0, "largeText": 4.5 } }""");

            var zh = Cli.Run("--rules", "--config", cfg, "--lang", "zh-Hant");
            var en = Cli.Run("--rules", "--config", cfg);
            Assert.Equal(0, zh.Exit);
            Assert.Contains("7.0:1", zh.Out, StringComparison.Ordinal);
            // 英文那份有警告、條號不在門檻那一行；中文那份的警告行數與英文一樣，而且不是英文原句
            Assert.Contains("NOT the WCAG 1.4.3 (AA) thresholds", en.Out, StringComparison.Ordinal);
            Assert.DoesNotContain("NOT the WCAG 1.4.3 (AA) thresholds", zh.Out, StringComparison.Ordinal);
            Assert.DoesNotContain("7.0:1        WCAG", zh.Out, StringComparison.Ordinal);
            Assert.Equal(en.Out.Count(c => c == '⚠'), zh.Out.Count(c => c == '⚠'));
        }
        finally { dir.Delete(true); }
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

    [Theory] // README 寫「每一個稽核輸入都拒收」，舊版只擋輸出與目標：gate 類旗標照樣 exit 0，
             // 印出來的目錄也沒反映它們（2026-12-24 稽核；--push 那條拒收的清單本來就有這些）
    [InlineData("--fail-on", "fail")]
    [InlineData("--min-coverage", "90")]
    [InlineData("--strict-palette", null)]
    [InlineData("--fail-on-new-unresolved", null)]
    [InlineData("--show-ok", null)]
    [InlineData("--show-unresolved", null)]
    [InlineData("--expectations", "x.json")]
    [InlineData("--expect-fingerprint", "x.json")]
    [InlineData("--server", "http://127.0.0.1:1")]
    [InlineData("--commit", "abc123")]
    [InlineData("--branch", "main")]
    [InlineData("--", null)]
    public void It_rejects_every_audit_input_not_just_the_outputs(string flag, string? value)
    {
        var r = value is null ? Cli.Run("--rules", flag) : Cli.Run("--rules", flag, value);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("audits nothing", r.Err, StringComparison.Ordinal);
        Assert.Contains(flag, r.Err, StringComparison.Ordinal);
        Assert.Equal("", r.Out);
    }

    [Fact] // 只收 --config 與 --lang（四件套同一個做法）
    public void Config_and_lang_are_the_only_companions()
    {
        var dir = Directory.CreateTempSubdirectory("xc-rules-companions");
        try
        {
            var cfg = Path.Combine(dir.FullName, "c.json");
            File.WriteAllText(cfg, "{}");
            var r = Cli.Run("--rules", "--config", cfg, "--lang", "zh-Hant");
            Assert.True(r.Exit == 0, r.ToString());
        }
        finally { dir.Delete(true); }
    }

    [Fact] // 沒給 --config 時讀**目前資料夾**的設定檔 —— 行為刻意不改，改的是文件（README、--help、註解原本都說印預設值）。
           // 這條釘住行為，免得文件與程式再分開一次
    public void Without_config_it_reads_the_config_in_the_working_directory()
    {
        var dir = Directory.CreateTempSubdirectory("xc-rules-cwd");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "xamlcontrast.config.json"),
                """{ "thresholds": { "normalText": 7.0, "largeText": 4.5 } }""");
            var r = Cli.RunIn(dir.FullName, "--rules");
            Assert.True(r.Exit == 0, r.ToString());
            Assert.Contains("7.0:1", r.Out, StringComparison.Ordinal);
            Assert.Contains("NOT the WCAG 1.4.3 (AA) thresholds", r.Out, StringComparison.Ordinal);

            var help = Cli.Run("--help").Out;
            Assert.Contains("xamlcontrast.config.json in the current folder", help, StringComparison.Ordinal);
        }
        finally { dir.Delete(true); }
    }

    [Theory] // 整份設定檔是 JSON 的 null：舊版當成預設值、exit 0（區段給 null 早就是錯誤）。三個入口都要擋
    [InlineData("rules")]
    [InlineData("static")]
    [InlineData("cwd")]
    public void A_config_that_is_json_null_is_an_error(string entry)
    {
        using var fx = CliProjects.Passing();
        var cfg = Path.Combine(fx.Root, entry == "cwd" ? "xamlcontrast.config.json" : "c.json");
        File.WriteAllText(cfg, "null");
        var r = entry switch
        {
            "rules" => Cli.Run("--rules", "--config", cfg),
            "static" => Cli.Run(fx.Root, "--config", cfg),
            _ => Cli.Run(fx.Root),
        };
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("must be a JSON object, got null", r.Err, StringComparison.Ordinal);
    }

    [Fact] // --rules 的退出碼段落要跟 DecideExit 一致：--strict-palette 下的色盤退化與剖析成功率（2.5）也是 exit 3
    public void The_exit_codes_section_lists_every_untrustworthy_case()
    {
        foreach (var lang in new[] { "en", "zh-Hant" })
        {
            var r = Cli.Run("--rules", "--lang", lang);
            var codes = r.Out[r.Out.IndexOf(lang == "en" ? "exit codes" : "退出碼", StringComparison.Ordinal)..];
            Assert.Contains("--strict-palette", codes, StringComparison.Ordinal);
            Assert.Contains("XAML", codes, StringComparison.Ordinal);
        }
    }
}
