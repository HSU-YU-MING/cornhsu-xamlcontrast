namespace XamlContrast.Tests;

/// <summary>
/// CLI 的輸出面：--json／--sarif／--md／baseline 檔的寫出、寫檔失敗、--show-*，
/// 以及 baseline 模式在 console 上的結論行。
/// </summary>
public class CliOutputTests
{
    [Theory] // 輸出寫檔失敗必須落在退出碼契約內（CHANGELOG 0.6.0：之前裸 File.WriteAllText，
             // 目錄不存在就噴 .NET 堆疊、exit 127）。不代建目錄 —— 安靜生一個目錄比報錯更難查
    [InlineData("--json", "json")]
    [InlineData("--sarif", "sarif")]
    [InlineData("--md", "markdown")]
    [InlineData("--write-baseline", "baseline")]
    public void UnwritableOutputPathExitsTwoWithoutStackTrace(string flag, string label)
    {
        using var fx = CliProjects.Failing();
        var target = Path.Combine(fx.Root, "no-such-dir", "out.txt");
        var r = Cli.Run(fx.Root, flag, target);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains($"cannot write {label} to ", r.Err);
        Assert.DoesNotContain("   at ", r.Err);
        Assert.DoesNotContain("Unhandled exception", r.Err);
        Assert.False(Directory.Exists(Path.Combine(fx.Root, "no-such-dir")));
    }

    [Theory] // 寫檔失敗的其他形狀：空字串路徑（ArgumentException）、路徑指到既有目錄（拒絕存取）——
             // TryWrite 的 catch 一收窄成「只接目錄不存在」，這些就漏回 .NET 堆疊、退出碼落到契約外
    [InlineData("--json", "json", "")]
    [InlineData("--sarif", "sarif", "")]
    [InlineData("--md", "markdown", "")]
    [InlineData("--write-baseline", "baseline", "")]
    [InlineData("--json", "json", "{root}")]
    [InlineData("--write-baseline", "baseline", "{root}")]
    public void OutputPathThatCannotBeAFileExitsTwo(string flag, string label, string target)
    {
        using var fx = CliProjects.Failing();
        var r = Cli.Run(fx.Root, flag, target.Replace("{root}", fx.Root));
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains($"cannot write {label} to ", r.Err);
        Assert.DoesNotContain("   at ", r.Err);
        Assert.DoesNotContain("Unhandled exception", r.Err);
    }

    [Theory] // --md 在判定「之後」才寫（報告要標 PASS/FAIL）—— 寫不出去時，已決定的 0 或 1 都要被蓋成 2
    [InlineData(true)]
    [InlineData(false)]
    public void MarkdownWriteFailureOverridesTheDecidedExitCode(bool failing)
    {
        using var fx = failing ? CliProjects.Failing() : CliProjects.Passing();
        var r = Cli.Run(fx.Root, "--md", Path.Combine(fx.Root, "no-such-dir", "report.md"));
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains(failing ? "exit 1: " : "exit 0: ", r.Out); // 判定本身照常印出
        Assert.Contains("cannot write markdown to ", r.Err);
    }

    [Fact] // --json／--sarif 在判定之前寫出：exit 1 的執行也拿得到報告（Action 的註記與上傳靠這個）
    public void JsonAndSarifAreWrittenEvenWhenTheRunFails()
    {
        using var fx = CliProjects.Failing();
        var json = Path.Combine(fx.Root, "report.json");
        var sarif = Path.Combine(fx.Root, "report.sarif");
        var r = Cli.Run(fx.Root, "--json", json, "--sarif", sarif);
        Assert.True(r.Exit == 1, r.ToString());
        Assert.Matches(@"json written: .*report\.json", r.Out);   // 路徑可能含非 ASCII，只比檔名
        Assert.Matches(@"sarif written: .*report\.sarif", r.Out);

        var report = Cli.ReadJson(json);
        Assert.Equal(6, report.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(1, report.GetProperty("exitCode").GetInt32());
        Assert.Equal(1, report.GetProperty("summary").GetProperty("counts").GetProperty("fail").GetInt32());

        // SARIF 的 driver.version 就是 --version 印的那個（去掉 +sha）—— 兩處自稱的版本不能分家
        var version = Cli.Run("--version").Out.Trim();
        var run = Cli.ReadJson(sarif).GetProperty("runs")[0];
        Assert.Equal(version, run.GetProperty("tool").GetProperty("driver").GetProperty("version").GetString());
        Assert.Equal(1, run.GetProperty("results").GetArrayLength());
    }

    [Theory] // Markdown 的 PASS/FAIL 跟著「最終」退出碼走 —— --write-baseline 把現況凍成已知債、exit 0，報告就是 PASS
    [InlineData(new string[0], 1, "**FAIL**")]
    [InlineData(new[] { "--write-baseline", "{root}/baseline.json" }, 0, "**PASS**")]
    public void MarkdownVerdictFollowsTheFinalExitCode(string[] extra, int expectedExit, string verdict)
    {
        using var fx = CliProjects.Failing();
        var md = Path.Combine(fx.Root, "report.md");
        var r = Cli.Run([fx.Root, "--md", md, .. extra.Select(a => a.Replace("{root}", fx.Root))]);
        Assert.True(r.Exit == expectedExit, r.ToString());
        Assert.Contains(verdict, File.ReadAllText(md));
    }

    [Theory] // exit 3 是「結果不可信」，不是 FAIL：寫成 FAIL 讀的人會去找不存在的違規（2026-12-24 稽核）
    [InlineData("en", "⚠️ **NOT TRUSTWORTHY**")]
    [InlineData("zh-Hant", "⚠️ **結果不可信**")]
    public void MarkdownForAnUntrustworthyRunDoesNotSayFail(string lang, string verdict)
    {
        using var fx = CliProjects.ZeroPairs();
        var md = Path.Combine(fx.Root, "report.md");
        var r = Cli.Run(fx.Root, "--md", md, "--lang", lang);
        Assert.True(r.Exit == 3, r.ToString());
        var text = File.ReadAllText(md);
        Assert.Contains(verdict, text);
        Assert.DoesNotContain("**FAIL**", text);
        Assert.DoesNotContain("**不通過**", text);
    }

    [Fact] // --baseline 模式的 Markdown：已知的債不能寫成「PASS · 1 fail」—— 讀的人分不出那 1 筆是新的還是早就知道的
    public void MarkdownInBaselineModeCountsWhatIsNew()
    {
        using var fx = CliProjects.Failing();
        var (baseline, md) = (Path.Combine(fx.Root, "baseline.json"), Path.Combine(fx.Root, "report.md"));
        Assert.Equal(0, Cli.Run(fx.Root, "--write-baseline", baseline).Exit);

        var known = Cli.Run(fx.Root, "--baseline", baseline, "--md", md);
        Assert.True(known.Exit == 0, known.ToString());
        var lines = File.ReadAllLines(md);
        Assert.StartsWith("✅ **PASS** · **0 new or worse** than the baseline, 1 known · ", lines[2]);
        Assert.DoesNotContain("fail", lines[2]);
        Assert.Contains("| baseline | Location |", string.Join('\n', lines));
        Assert.Single(lines, l => l.StartsWith("| known | ", StringComparison.Ordinal));

        // 新的排在已知的前面，結論說幾筆是新的
        fx.File("New.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#CFCFCF" Text="new"/>
            </Grid>
            """);
        var added = Cli.Run(fx.Root, "--baseline", baseline, "--md", md);
        Assert.True(added.Exit == 1, added.ToString());
        lines = File.ReadAllLines(md);
        Assert.StartsWith("❌ **FAIL** · **1 new or worse** than the baseline, 1 known · ", lines[2]);
        var rows = lines.Where(l => l.StartsWith("| new | ", StringComparison.Ordinal) || l.StartsWith("| known | ", StringComparison.Ordinal)).ToList();
        Assert.Equal(["| new |", "| known |"], rows.Select(l => l[..(l.IndexOf('|', 2) + 1)]));
        Assert.Contains("New.xaml:2", rows[0]);
    }

    [Fact] // 這個 gate 不擋的 warn 不判新增或惡化，也不算進「新的」；多出來的 unresolved 擋下來時，結論要說是它
    public void MarkdownInBaselineModeSaysWhyItFailed()
    {
        using var fx = CliProjects.Failing();
        var (baseline, md) = (Path.Combine(fx.Root, "baseline.json"), Path.Combine(fx.Root, "report.md"));
        Assert.Equal(0, Cli.Run(fx.Root, "--write-baseline", baseline).Exit);

        fx.File("Warn.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#7F7F7F" Text="just below AA"/>
            </Grid>
            """);
        var r = Cli.Run(fx.Root, "--baseline", baseline, "--fail-on", "fail", "--md", md);
        Assert.True(r.Exit == 0, r.ToString());
        Assert.StartsWith("✅ **PASS** · **0 new or worse** than the baseline, 1 known · 1 not gated · ", File.ReadAllLines(md)[2]);
        Assert.Single(File.ReadAllLines(md), l => l.StartsWith("| not gated | ", StringComparison.Ordinal));

        fx.File("Warn.xaml", "<Grid/>");
        fx.File("Bound.xaml", """
            <Grid Background="{Binding B}">
              <TextBlock Foreground="#FFFFFF" Text="bound"/>
            </Grid>
            """);
        r = Cli.Run(fx.Root, "--baseline", baseline, "--fail-on-new-unresolved", "--min-coverage", "0", "--md", md);
        Assert.True(r.Exit == 1, r.ToString());
        Assert.StartsWith("❌ **FAIL** · **0 new or worse** than the baseline, 1 known · **more unresolved than the baseline** · ", File.ReadAllLines(md)[2]);
        // 只是多了、沒有要擋：不寫成原因
        r = Cli.Run(fx.Root, "--baseline", baseline, "--min-coverage", "0", "--md", md);
        Assert.True(r.Exit == 0, r.ToString());
        Assert.DoesNotContain("more unresolved", File.ReadAllText(md));
    }

    [Fact] // --show-unresolved 逐筆列出工具沒看到的地方；沒給旗標就不印；沒有 unresolved 時連標題都不印
    public void ShowUnresolvedListsBlindSpotsOnlyWhenAskedAndPresent()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="resolved"/>
              <Border Background="{Binding UserColour}"><TextBlock Foreground="#FFFFFF" Text="bound"/></Border>
            </Grid>
            """);
        var shown = Cli.Run(fx.Root, "--show-unresolved");
        Assert.True(shown.Exit == 0, shown.ToString()); // 50% 恰等於下限 → 過
        Assert.Contains("===== unresolved (1) =====", shown.Out);
        Assert.Contains("Main.xaml:3", shown.Out);
        Assert.Contains("bound-or-gradient", shown.Out);

        Assert.DoesNotContain("===== unresolved", Cli.Run(fx.Root).Out);

        using var clean = CliProjects.Passing();
        Assert.DoesNotContain("===== unresolved", Cli.Run(clean.Root, "--show-unresolved").Out);
    }

    [Fact] // --show-ok 由 CLI 傳到報告層（原型時代 -ShowOk 曾是 exit 後的死碼）
    public void ShowOkListsPassingPairs()
    {
        using var fx = CliProjects.Passing();
        Assert.Contains("===== ok (1), grouped by pair", Cli.Run(fx.Root, "--show-ok").Out);
        Assert.DoesNotContain("===== ok", Cli.Run(fx.Root).Out);
    }

    // ── baseline：預設路徑相對 CWD、兩個模式的優先序、ratchet 的結論行 ──

    [Fact] // 相對路徑相對「執行時的工作目錄」而不是 root（與 --json 一致）
    public void BaselinePathIsRelativeToWorkingDirectory()
    {
        using var proj = CliProjects.Failing();
        using var cwd = new Fixture();

        var write = Cli.RunIn(cwd.Root, proj.Root, "--write-baseline", "xamlcontrast-baseline.json", "--show-ok");
        Assert.True(write.Exit == 0, write.ToString());
        Assert.Contains("baseline written: xamlcontrast-baseline.json (1 known pair(s) below AA)", write.Out);
        Assert.Contains("===== ok (0)", write.Out);
        Assert.True(File.Exists(Path.Combine(cwd.Root, "xamlcontrast-baseline.json")));
        Assert.False(File.Exists(Path.Combine(proj.Root, "xamlcontrast-baseline.json")));

        var check = Cli.RunIn(cwd.Root, proj.Root, "--baseline", "xamlcontrast-baseline.json");
        Assert.True(check.Exit == 0, check.ToString());
        Assert.Contains("baseline: known debt 1, paid off 0 (debt may only shrink)", check.Out);
        Assert.Contains("exit 0: no new or worsened failures vs baseline", check.Out);
    }


    [Fact] // ratchet 的三種結論：新增 → 逐處點名、惡化（同鍵處數變多）→ 點名、修好 → paid off 看得見
    public void BaselineRatchetReportsNewWorsenedAndPaidOff()
    {
        using var fx = CliProjects.Failing();
        var baseline = Path.Combine(fx.Root, "baseline.json");
        Assert.Equal(0, Cli.Run(fx.Root, "--write-baseline", baseline).Exit);

        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail"/>
              <TextBlock Foreground="#DDDDDD" Text="new fail"/>
            </Grid>
            """);
        var added = Cli.Run(fx.Root, "--baseline", baseline);
        Assert.True(added.Exit == 1, added.ToString());
        Assert.Contains("NEW failure: Main.xaml:3 TextBlock fg=#DDDDDD bg=#FFFFFF", added.Out);
        Assert.Contains("exit 1: 1 new / 0 worsened failure(s) vs baseline", added.Out);

        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail"/>
              <TextBlock Foreground="#EEEEEE" Text="same pair, second place"/>
            </Grid>
            """);
        var worsened = Cli.Run(fx.Root, "--baseline", baseline);
        Assert.True(worsened.Exit == 1, worsened.ToString());
        Assert.Contains("WORSENED: Main.xaml TextBlock fg=#EEEEEE bg=#FFFFFF (now 2 occurrence(s))", worsened.Out);
        Assert.Contains("exit 1: 0 new / 1 worsened failure(s) vs baseline", worsened.Out);

        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#111111" Text="fixed"/>
            </Grid>
            """);
        var paid = Cli.Run(fx.Root, "--baseline", baseline);
        Assert.True(paid.Exit == 0, paid.ToString());
        Assert.Contains("baseline: known debt 0, paid off 1 (debt may only shrink)", paid.Out);
    }

    [Fact] // 1.0 起 gate 預設擋 warn，所以 warn 也是已知債：baseline 收「低於 AA」的每一組（fail＋warn），
           // ratchet 對 gate 擋的那些生效。0.x 的 baseline 只收 fail，--fail-on warn 會連既有的 warn 一起擋 ——
           // 預設 gate 改成 warn 之後，那等於 baseline 對 warn 完全沒用
    public void BelowAaPairsAreKnownDebtToo()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail (known debt)"/>
              <TextBlock Foreground="#8A8A8A" Text="warn (known debt)"/>
            </Grid>
            """);
        var baseline = Path.Combine(fx.Root, "baseline.json");
        var write = Cli.Run(fx.Root, "--write-baseline", baseline);
        Assert.True(write.Exit == 0, write.ToString());
        Assert.Contains("(2 known pair(s) below AA)", write.Out);

        var known = Cli.Run(fx.Root, "--baseline", baseline);
        Assert.True(known.Exit == 0, known.ToString());
        Assert.Contains("baseline: known debt 2, paid off 0", known.Out);

        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail (known debt)"/>
              <TextBlock Foreground="#8A8A8A" Text="warn (known debt)"/>
              <TextBlock Foreground="#888888" Text="a new warn"/>
            </Grid>
            """);
        var added = Cli.Run(fx.Root, "--baseline", baseline);
        Assert.True(added.Exit == 1, added.ToString());
        Assert.Contains("NEW failure: Main.xaml:4 TextBlock fg=#888888", added.Out);
        // --fail-on fail：只有 fail 算數，新的 warn 不擋
        var lenient = Cli.Run(fx.Root, "--baseline", baseline, "--fail-on", "fail");
        Assert.True(lenient.Exit == 0, lenient.ToString());

        // 既有的 warn 惡化成 fail：比值變差 → WORSENED（兩種 gate 都擋）
        fx.File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail (known debt)"/>
              <TextBlock Foreground="#8A8A8A" Opacity="0.6" Text="the known warn, now faded"/>
            </Grid>
            """);
        var faded = Cli.Run(fx.Root, "--baseline", baseline, "--fail-on", "fail");
        Assert.True(faded.Exit == 1, faded.ToString());
        Assert.Contains("1 new", faded.Out); // fg 帶上 ×0.6 是新的鍵
    }
}
