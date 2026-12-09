using System.Text.Json.Nodes;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// DecideExit 的判定（Program.cs）：0 組配對、色盤退化、覆蓋率下限、fail、fail-on warn，
/// 以及旗標與 config 的優先序。
///
/// ⚠ 判定順序是地雷（CLAUDE.md「退出碼契約與檢查順序」）：--strict-palette 與覆蓋率下限
///   曾擺在 --baseline／--write-baseline 分支之後，baseline 兩個分支都直接 return，
///   於是永遠走不到 —— 主題檔被搬走 → 配對全變 unresolved → ratchet 判成「已還債」→ 綠燈。
/// </summary>
public class CliExitDecisionTests
{
    [Fact] // 乾淨通過 → 0；fail → 1 並說出幾組
    public void PassAndFailMapToZeroAndOne()
    {
        using var ok = CliProjects.Passing();
        var r0 = Cli.Run(ok.Root);
        Assert.True(r0.Exit == 0, r0.ToString());
        Assert.Contains("exit 0: all pairs meet AA", r0.Out);

        using var bad = CliProjects.Failing();
        var r1 = Cli.Run(bad.Root);
        Assert.True(r1.Exit == 1, r1.ToString());
        Assert.Contains("exit 1: 1 pair(s) below threshold x 0.67 (0 warn)", r1.Out);
    }

    [Fact] // 結論行印實際生效的 failFactor：舊版寫死「x 2/3」—— 改了 thresholds.failFactor（0.9）之後 console 同時印
           // "fail-factor 0.9" 與 "below threshold x 2/3"；預設值本身也是 0.67 不是 2/3（3.00～3.01 會被判成 fail）
    public void ExitLineNamesTheFailFactorActuallyInEffect()
    {
        using var fx = CliProjects.Failing();
        fx.File("xamlcontrast.config.json", """{ "thresholds": { "failFactor": 0.9 } }""");
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 1, r.ToString());
        Assert.Contains("exit 1: 1 pair(s) below threshold x 0.9 (0 warn)", r.Out);
        Assert.DoesNotContain("2/3", r.Out);
        Assert.DoesNotContain("2/3", Cli.Run("--help").Out); // help 不寫死係數
    }

    [Fact] // 0 組配對、而且全是 no-ancestor-background（整個視窗沒有底）：最需要 rootBackground 提示的情況。
           // 舊版 0 配對那個分支先 return，走不到求救提示 —— 只印 "resolved 0 pairs"
    public void ZeroPairsCaseStillPrintsTheRootBackgroundHint()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Window><TextBlock Foreground="#FFFFFF" Text="no ancestor background"/></Window>
            """);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: resolved 0 pairs", r.Out);
        Assert.Contains("hint: 1 of them are 'no-ancestor-background'", r.Out);
        Assert.Contains("rootBackground", r.Out);
    }

    [Fact] // 0 組配對不可設定 —— 空掃綠燈就是謊報健康。「結果不可信」是 exit 3（1.0），與「找到違規」的 1 分開
    public void ZeroPairsExitsThree()
    {
        using var fx = CliProjects.ZeroPairs();
        var r = Cli.Run(fx.Root, "--min-coverage", "0");
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: resolved 0 pairs", r.Out);
    }

    [Theory] // 1.0 的預設 gate 是「沒達到 AA 就算失敗」：warn 預設就擋。--fail-on 是真正的覆寫 ——
             // 優先序 旗標 > config > 預設，所以 --fail-on fail 能把 config 的 warn 放寬回「只擋 fail」
             // （0.x 是旗標只能加嚴：預設 fail、flag || config）
    [InlineData(null, new string[0], 1)]
    [InlineData(null, new[] { "--fail-on", "warn" }, 1)]
    [InlineData(null, new[] { "--fail-on", "fail" }, 0)]
    [InlineData("""{ "failOn": "fail" }""", new string[0], 0)]
    [InlineData("""{ "failOn": "fail" }""", new[] { "--fail-on", "warn" }, 1)]
    [InlineData("""{ "failOn": "warn" }""", new[] { "--fail-on", "fail" }, 0)]
    public void FailOnDefaultsToWarnAndTheFlagOverridesTheConfig(string? config, string[] flags, int expectedExit)
    {
        using var fx = CliProjects.WarnOnly();
        if (config is not null) fx.File("xamlcontrast.config.json", config);
        var r = Cli.Run([fx.Root, .. flags]);
        Assert.True(r.Exit == expectedExit, r.ToString());
        // 放寬的 gate 從哪裡來要說對：config 設的不能印成「(--fail-on fail)」—— 使用者沒下那個旗標（審查 1.0 C5）
        Assert.Contains(expectedExit == 1 ? "exit 1: 1 pair(s) below AA"
            : flags.Length > 0 ? "exit 0: no fail, but 1 pair(s) below AA (--fail-on fail)"
            : "exit 0: no fail, but 1 pair(s) below AA (\"failOn\": \"fail\" in xamlcontrast.config.json)", r.Out);
    }

    [Theory] // 色盤退化：預設只喊（!! palette），--strict-palette 或 config strictPalette 才擋；
             // config 明選 mode:none 是使用者的決定，不算退化
    [InlineData(null, false, 0)]
    [InlineData(null, true, 3)]
    [InlineData("""{ "strictPalette": true }""", false, 3)]
    [InlineData("""{ "palette": { "mode": "none" } }""", true, 0)]
    public void StrictPaletteFailsOnlyOnDegradedDetection(string? config, bool strictFlag, int expectedExit)
    {
        using var fx = CliProjects.Passing(); // 寫死色碼、沒有色盤
        if (config is not null) fx.File("xamlcontrast.config.json", config);
        var r = strictFlag ? Cli.Run(fx.Root, "--strict-palette") : Cli.Run(fx.Root);
        Assert.True(r.Exit == expectedExit, r.ToString());
        if (expectedExit == 3) Assert.Contains("exit 3: palette detection failed and --strict-palette is set", r.Out);
        else Assert.Contains("exit 0: all pairs meet AA", r.Out);
    }

    [Fact] // 覆蓋率下限預設 50：只看懂 25% 的「通過」不是通過（exit 3：結果不可信）
    public void CoverageBelowDefaultFloorExitsThree()
    {
        using var fx = CliProjects.QuarterCoverage();
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: only 25.0% of colour pairs could be resolved (1 of 4), below the 50% floor", r.Out);
        Assert.Contains("pass --min-coverage 0 to proceed anyway", r.Out);
        // bound-or-gradient 是硬邊界，rootBackground 救不了 —— 不印求救指引
        Assert.DoesNotContain("hint:", r.Out);
    }

    [Theory] // --min-coverage 的邊界：恰等於下限算通過（< 而非 <=）；接受指數記法；0 = 關閉。
             // （程式用 InvariantCulture 解析，但這裡驗不到：zh-TW／en-US 下 CurrentCulture 解析 "25"、"2.5e1"
             //  的結果相同，而 Windows 上無法替子行程指定 culture）
    [InlineData("25", 0)]
    [InlineData("2.5e1", 0)]
    [InlineData("0", 0)]
    [InlineData("25.01", 3)]
    [InlineData("100", 3)]
    public void MinCoverageFlagBoundary(string value, int expectedExit)
    {
        using var fx = CliProjects.QuarterCoverage();
        var r = Cli.Run(fx.Root, "--min-coverage", value);
        Assert.True(r.Exit == expectedExit, r.ToString());
        if (expectedExit == 3) Assert.Contains("exit 3: only 25.0% of colour pairs could be resolved", r.Out);
    }

    [Theory] // config minCoverage 生效；旗標兩個方向都能覆寫 config（唯一能放寬 config 的項目）
    [InlineData("""{ "minCoverage": 20 }""", new string[0], 0)]
    [InlineData("""{ "minCoverage": 30 }""", new string[0], 3)]
    [InlineData("""{ "minCoverage": 100 }""", new[] { "--min-coverage", "0" }, 0)]
    [InlineData("""{ "minCoverage": 0 }""", new[] { "--min-coverage", "30" }, 3)]
    public void MinCoverageFlagOverridesConfigBothWays(string config, string[] flags, int expectedExit)
    {
        using var fx = CliProjects.QuarterCoverage();
        fx.File("xamlcontrast.config.json", config);
        var r = Cli.Run([fx.Root, .. flags]);
        Assert.True(r.Exit == expectedExit, r.ToString());
    }

    [Fact] // 求救指引：no-ancestor-background 過半時，exit 1 那一刻要指出 rootBackground 這個逃生口
    public void CoverageHintIsPrintedWhenRootBackgroundWouldHelp()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Window>
              <Grid Background="#000000"><TextBlock Foreground="#FFFFFF" Text="resolved"/></Grid>
              <TextBlock Foreground="#FFFFFF" Text="no ancestor background 1"/>
              <TextBlock Foreground="#EEEEEE" Text="no ancestor background 2"/>
            </Window>
            """);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: only 33.3% of colour pairs could be resolved (1 of 3)", r.Out);
        Assert.Contains("hint: 2 of them are 'no-ancestor-background'", r.Out);
        Assert.Contains("rootBackground", r.Out);
    }

    // ── 判定順序：「這份結果不可信」的三道保險必須擋在 baseline 兩個模式之前 ──
    //   每一組都準備一個「如果保險被跳過就會綠燈」的 baseline（空的 entries、或要寫出的新檔），
    //   所以 exit 1 只可能來自保險本身。

    [Theory]
    [InlineData("zero-pairs", "--baseline", "exit 3: resolved 0 pairs")]
    [InlineData("zero-pairs", "--write-baseline", "exit 3: resolved 0 pairs")]
    [InlineData("degraded-strict", "--baseline", "exit 3: palette detection failed and --strict-palette is set")]
    [InlineData("degraded-strict", "--write-baseline", "exit 3: palette detection failed and --strict-palette is set")]
    [InlineData("low-coverage", "--baseline", "exit 3: only 25.0% of colour pairs could be resolved")]
    [InlineData("low-coverage", "--write-baseline", "exit 3: only 25.0% of colour pairs could be resolved")]
    public void UntrustworthyResultGuardsRunBeforeBaselineModes(string shape, string mode, string expectInStdout)
    {
        using var fx = shape switch
        {
            "zero-pairs" => CliProjects.ZeroPairs(),
            "low-coverage" => CliProjects.QuarterCoverage(),
            _ => CliProjects.Passing(), // 寫死色碼 → 色盤退化
        };
        var baselineFile = Path.Combine(fx.Root, "baseline.json");
        string[] args = [fx.Root, mode, baselineFile];
        if (mode == "--baseline") fx.File("baseline.json", $$"""{ "schemaVersion": 1, "keyVersion": {{Baseline.KeyVersion}}, "entries": [] }"""); // 沒有已知債 → 單看 ratchet 會過
        if (shape == "degraded-strict") args = [.. args, "--strict-palette"];

        var r = Cli.Run(args);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains(expectInStdout, r.Out);
        Assert.DoesNotContain("baseline:", r.Out); // 根本沒進 baseline 分支
        if (mode == "--write-baseline")
            Assert.False(File.Exists(baselineFile), "不可信的結果不能被凍成已知債");
    }

    // ── 1.0 的判定順序：輸入錯誤（2）→ 結果不可信（3）→ 找到違規（1）──

    [Fact] // baseline 檔壞掉是輸入錯誤：在稽核之前就驗，所以就算結果不可信（0 組配對）也是 exit 2 —— 先修好輸入
    public void BrokenBaselineIsAnInputErrorBeforeTheTrustChecks()
    {
        using var fx = CliProjects.ZeroPairs();
        fx.File("baseline.json", """{ "nope": [] }""");
        var r = Cli.Run(fx.Root, "--baseline", Path.Combine(fx.Root, "baseline.json"));
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("baseline is not valid", r.Err);
        Assert.DoesNotContain("resolved 0 pairs", r.Out);
    }

    [Fact] // 結果不可信（3）優先於找到違規（1）：覆蓋率不足時就算有 fail 也是 3 —— 那些 fail 只是看得到的一小部分
    public void UntrustworthyResultWinsOverFindings()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail"/>
              <Border Background="{Binding A}"><TextBlock Foreground="#FFFFFF" Text="1"/></Border>
              <Border Background="{Binding B}"><TextBlock Foreground="#FFFFFF" Text="2"/></Border>
              <Border Background="{Binding C}"><TextBlock Foreground="#FFFFFF" Text="3"/></Border>
            </Grid>
            """);
        var r = Cli.Run(fx.Root);
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: only 25.0%", r.Out);
    }

    [Fact] // 覆蓋率下限比的是「報告上那個數字」（四捨五入到一位）：2/3 = 66.666…% 印成 66.7%，下限 66.7 就算過。
           // 舊版拿未取整的值比，JSON 與 console 寫 66.7、退出碼卻說不到 66.7（盤點 4.7 第 9 點）
    public void CoverageFloorComparesTheReportedValue()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="1"/>
              <TextBlock Foreground="#EEEEEE" Text="2"/>
              <Border Background="{Binding A}"><TextBlock Foreground="#FFFFFF" Text="3"/></Border>
            </Grid>
            """);
        var r = Cli.Run(fx.Root, "--min-coverage", "66.7");
        Assert.True(r.Exit == 0, r.ToString());
        Assert.Contains("coverage 66.7% of pairs seen", r.Out);
    }

    [Fact] // 下限照使用者給的值印：舊版印 {minCov:F0}，--min-coverage 33.35 時寫「only 33.3% … below the 33% floor」——
           // 33.3 低於 33 是自相矛盾（審查 1.0 C5）。比的是報告上的覆蓋率與使用者給的下限，印的也是這兩個數
    public void CoverageFloorMessagePrintsTheFloorItCompared()
    {
        using var fx = new Fixture().File("Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="1"/>
              <Border Background="{Binding A}"><TextBlock Foreground="#FFFFFF" Text="2"/></Border>
              <Border Background="{Binding B}"><TextBlock Foreground="#FFFFFF" Text="3"/></Border>
            </Grid>
            """);
        var below = Cli.Run(fx.Root, "--min-coverage", "33.35");
        Assert.True(below.Exit == 3, below.ToString());
        Assert.Contains("only 33.3% of colour pairs could be resolved (1 of 3), below the 33.35% floor", below.Out);
        var at = Cli.Run(fx.Root, "--min-coverage", "33.3");
        Assert.True(at.Exit == 0, at.ToString());
    }

    [Fact] // CHANGELOG 0.6.0 修掉的失效鏈本身：主題檔被搬走 → 色票配對全變 unresolved →
           // 從 findings 消失 → ratchet 印「paid off 1」→ 綠燈。--strict-palette 必須在這裡擋下。
    public void MovingThemeFilesAwayCannotLookLikePayingOffDebt()
    {
        using var fx = new Fixture().WithPalette().File("Main.xaml", """
            <Grid Background="#000000">
              <TextBlock Foreground="#FFFFFF" Text="寫死色碼 1"/>
              <TextBlock Foreground="#FFFFFF" Text="寫死色碼 2"/>
              <Border Background="{DynamicResource Bg}">
                <TextBlock Foreground="{DynamicResource Dim}" Text="色票配對：兩主題都破"/>
              </Border>
            </Grid>
            """);
        var baselineFile = Path.Combine(fx.Root, "baseline.json");
        var write = Cli.Run(fx.Root, "--write-baseline", baselineFile);
        Assert.True(write.Exit == 0, write.ToString());
        Assert.Contains("(1 known pair(s) below AA)", write.Out);

        Directory.Delete(Path.Combine(fx.Root, "Themes"), recursive: true);

        // 前提：沒有 --strict-palette 時，這正是那條會綠燈的鏈（覆蓋率 2/3 過了下限）
        var lenient = Cli.Run(fx.Root, "--baseline", baselineFile);
        Assert.True(lenient.Exit == 0, lenient.ToString());
        Assert.Contains("paid off 1", lenient.Out);

        var strict = Cli.Run(fx.Root, "--baseline", baselineFile, "--strict-palette");
        Assert.True(strict.Exit == 3, strict.ToString());
        Assert.Contains("exit 3: palette detection failed and --strict-palette is set", strict.Out);
        Assert.DoesNotContain("paid off", strict.Out);
    }

    [Fact] // samples/demo 是刻意做壞的示範：exit 1 + 計數與 CI（ci.yml 的 jq）一致。
           // 本機 dotnet test 也守得到，不必等 push 上去被 CI 打回來
    public void DemoProjectFailsWithTheCountsCiExpects()
    {
        using var tmp = new Fixture();
        var json = Path.Combine(tmp.Root, "demo.json");
        var r = Cli.Run(Repo.PathOf("samples/demo"), "--json", json);
        Assert.True(r.Exit == 1, r.ToString());
        var summary = Cli.ReadJson(json).GetProperty("summary");
        Assert.Equal(3, summary.GetProperty("counts").GetProperty("fail").GetInt32());
        Assert.Equal(1, summary.GetProperty("disabledExempt").GetInt32());
        Assert.Equal(1, summary.GetProperty("suppressed").GetInt32());
    }

    // ── 畫面量測入口（--screen，1.12）：同一份退出碼契約 ──

    private static string Fingerprint(Fixture fx)
    {
        var screen = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Repo.PathOf("samples/shared-screens/colours-measured.json")));
        var path = Path.Combine(fx.Root, "fingerprint.json");
        File.WriteAllText(path, screen.RootElement.GetProperty("fingerprint").GetRawText());
        return path;
    }

    /// <summary>上游那份情境清單的副本。`--screen` 必填，所以每個案例都要帶。</summary>
    private static string Expect() => Repo.PathOf("samples/shared-screens/expectations.json");

    [Fact] // 共用樣本裡那一組真的不合格（#9A9A9A 疊白底）→ exit 1。
           // XamlAudit 的 expectations.json 對這個樣本的 text-contrast 預期就是 rule-violation
    public void TheMeasuredSampleFailsTheGate()
    {
        using var fx = new Fixture();
        var r = Cli.Run("--screen", Repo.PathOf("samples/shared-screens/colours-measured.json"),
            "--expect-fingerprint", Fingerprint(fx), "--expectations", Expect());
        Assert.True(r.Exit == 1, r.ToString());
        Assert.Contains("!! FAIL cancel", r.Out);
        Assert.Contains("#9A9A9A on #FFFFFF", r.Out);
        Assert.Contains("font size not measured", r.Out);
    }

    [Fact] // 一組都沒評出來就「達標」無意義 —— 空掃綠燈就是謊報健康（同靜態入口的第一道保險）
    public void GradingNothingIsNotAPass()
    {
        using var fx = new Fixture();
        var r = Cli.Run("--screen", Repo.PathOf("samples/shared-screens/colours-only.json"),
            "--expect-fingerprint", Fingerprint(fx), "--expectations", Expect());
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("exit 3: graded 0 pairs", r.Out);
        Assert.Contains("uncomposited-colours", r.Out);
    }

    [Fact] // 覆蓋率下限：讀不到的佔太多就不可信（--fail-on fail 底下門檻的不確定會多擋一組）
    public void TheCoverageFloorAppliesToMeasuredData()
    {
        using var fx = new Fixture();
        var fingerprint = Fingerprint(fx);
        var screen = Repo.PathOf("samples/shared-screens/colours-measured.json");

        var low = Cli.Run("--screen", screen, "--expect-fingerprint", fingerprint, "--expectations", Expect(),
            "--fail-on", "fail");
        Assert.True(low.Exit == 3, low.ToString());
        Assert.Contains("below the 50% floor", low.Out);
        Assert.Contains("threshold-needs-font-size", low.Out);

        // --min-coverage 0 是逃生口，然後才看 gate（那個 gate 底下沒有 fail 了）
        var anyway = Cli.Run("--screen", screen, "--expect-fingerprint", fingerprint, "--expectations", Expect(),
            "--fail-on", "fail", "--min-coverage", "0");
        Assert.True(anyway.Exit == 0, anyway.ToString());
    }

    [Fact] // 情境清單：少交一個必要控制項 = exit 3，而**覆蓋率那道門抓不到它**
    public void AShortRecordingIsNotTrustworthyEvenWhenCoverageLooksBetter()
    {
        // 這一條是整個情境清單存在的理由，而它的證明是：同一份短紀錄，沒有 requiredControls 時
        // **覆蓋率反而上升**。砍掉的 hero 本來就量不到（background-not-uniform），所以分母少一個
        // 讀不到的 -> 50% 變 66.7%，覆蓋率下限永遠不會因為紀錄變短而開火。
        using var fx = new Fixture();
        var fingerprint = Fingerprint(fx);

        var full = JsonNode.Parse(
            File.ReadAllText(Repo.PathOf("samples/shared-screens/colours-measured.json")))!;
        var controls = full["controls"]!.AsArray();
        for (var i = controls.Count - 1; i >= 0; i--)
            if ((string?)controls[i]!["id"] == "hero") controls.RemoveAt(i);
        var shortScreen = Path.Combine(fx.Root, "short.json");
        File.WriteAllText(shortScreen, full.ToJsonString());

        // (1) 清單沒點名必要控制項 = 這個旗標加進來之前的行為。覆蓋率看起來更好，而且報告第一行要說實話。
        var silent = Path.Combine(fx.Root, "no-required.json");
        File.WriteAllText(silent, "{\"scenario\":\"preferences\"}");
        var before = Cli.Run("--screen", shortScreen, "--expect-fingerprint", fingerprint,
            "--expectations", silent);
        Assert.Contains("66.7%", before.Out);
        Assert.Contains("names no required controls", before.Out);
        Assert.DoesNotContain("below the 50% floor", before.Out);

        // (2) 清單點名 hero 必須在 -> exit 3，而且點名少了哪一個。
        var strict = Path.Combine(fx.Root, "needs-hero.json");
        File.WriteAllText(strict,
            "{\"scenario\":\"preferences\",\"requiredControls\":[\"save\",\"hero\"]}");
        var after = Cli.Run("--screen", shortScreen, "--expect-fingerprint", fingerprint,
            "--expectations", strict);
        Assert.True(after.Exit == 3, after.ToString());
        Assert.Contains("is missing 1 control(s)", after.Out);
        Assert.Contains("hero", after.Out);
    }

    [Fact] // 清單與紀錄配錯了對 = exit 2（檔案都讀得起來），不是 exit 3
    public void AListForAnotherScenarioIsAnInputError()
    {
        using var fx = new Fixture();
        var other = Path.Combine(fx.Root, "other.json");
        File.WriteAllText(other, "{\"scenario\":\"main-window\",\"requiredControls\":[\"save\"]}");
        var r = Cli.Run("--screen", Repo.PathOf("samples/shared-screens/colours-measured.json"),
            "--expect-fingerprint", Fingerprint(fx), "--expectations", other);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("is the list for main-window", r.Out);
    }

    [Fact] // 指紋對不上 → 不可信，而且不是「有違規」：CI 上這兩件事的處置不同
    public void AFingerprintMismatchIsNotTrustworthy()
    {
        using var fx = new Fixture();
        var path = Path.Combine(fx.Root, "other.json");
        var screen = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Repo.PathOf("samples/shared-screens/colours-measured.json")));
        var fingerprint = System.Text.Json.Nodes.JsonNode.Parse(
            screen.RootElement.GetProperty("fingerprint").GetRawText())!;
        fingerprint["appCommit"] = new string('b', 40);
        File.WriteAllText(path, fingerprint.ToJsonString());

        var r = Cli.Run("--screen", Repo.PathOf("samples/shared-screens/colours-measured.json"),
            "--expect-fingerprint", path, "--expectations", Expect());
        Assert.True(r.Exit == 3, r.ToString());
        Assert.Contains("does not match the expected fingerprint", r.Out);
    }

    [Fact] // JSON 壞了、版本不認得、已知欄位不合法 → 輸入檔錯誤（2），不是判定
    public void BrokenScreenDataIsAnInputError()
    {
        using var fx = new Fixture();
        var path = Path.Combine(fx.Root, "broken.json");
        File.WriteAllText(path, "{ not json");
        var r = Cli.Run("--screen", path, "--expect-fingerprint", Fingerprint(fx), "--expectations", Expect());
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("could not read the screen data", r.Out);
    }
}
