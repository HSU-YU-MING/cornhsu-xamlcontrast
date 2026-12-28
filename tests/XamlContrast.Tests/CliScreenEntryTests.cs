using System.Text.Json.Nodes;

namespace XamlContrast.Tests;

/// <summary>
/// 畫面量測入口（<c>--screen</c>）在 CLI 這一層還沒人守的幾條路（2026-12-24 全面稽核補的）：
/// <c>--config</c> 真的接到量測的分級、三個輸入檔各自讀不到、<c>--show-ok</c>、<c>--lang zh-Hant</c>、
/// 覆蓋率下限的邊界，以及清單點名這個版本沒有的規則。
///
/// ⚠ <c>CliExitDecisionTests</c> 守的是退出碼的順序；這裡守的是**旗標真的有接上**。
///   <c>MeasuredColourTests</c> 直接呼叫 <c>MeasuredAudit.Run</c> 並自己傳 config 與 gate，
///   所以「CLI 讀了 config 卻沒傳下去」在那邊一條都不會紅。
/// </summary>
public class CliScreenEntryTests
{
    private static string Screen => Repo.PathOf("samples/shared-screens/colours-measured.json");
    private static string Fingerprint => Repo.PathOf("samples/shared-screens/expected-fingerprint.json");
    private static string Expect => Repo.PathOf("samples/shared-screens/expectations.json");

    private static Cli.Result RunScreen(params string[] extra) =>
        Cli.Run(["--screen", Screen, "--expect-fingerprint", Fingerprint, "--expectations", Expect, .. extra]);

    // ── --config 接到量測入口 ──

    [Fact] // 樣本的 cancel 是 2.81:1：預設門檻（4.5／3.0）兩個都擋 -> exit 1。
           // 設定檔把門檻降到 2.5／2.0 -> 兩個都過 -> exit 0，而且印的 needs 是設定檔那一個。
           // 這條紅了 = --screen 讀了設定檔卻沒拿它分級（或根本沒讀）
    public void TheConfigThresholdsReachTheMeasuredGrader()
    {
        using var fx = new Fixture().File("low.json", """{ "thresholds": { "normalText": 2.5, "largeText": 2.0 } }""");

        var before = RunScreen();
        Assert.True(before.Exit == 1, before.ToString());

        var after = RunScreen("--config", Path.Combine(fx.Root, "low.json"), "--show-ok");
        Assert.True(after.Exit == 0, after.ToString());
        Assert.Contains("ok cancel  2.81:1 (needs 2.5)", after.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("FAIL", after.Out, StringComparison.Ordinal);
    }

    [Fact] // 設定檔的 minCoverage 也走到量測入口；旗標蓋過設定檔（同靜態入口的優先序）
    public void TheConfigCoverageFloorAppliesAndTheFlagOverridesIt()
    {
        using var fx = new Fixture().File("floor.json", """{ "minCoverage": 60 }""");
        var cfg = Path.Combine(fx.Root, "floor.json");

        var strict = RunScreen("--config", cfg);
        Assert.True(strict.Exit == 3, strict.ToString());
        Assert.Contains("below the 60% floor", strict.Out, StringComparison.Ordinal);

        var flag = RunScreen("--config", cfg, "--min-coverage", "0");
        Assert.True(flag.Exit == 1, flag.ToString());   // 下限放掉之後照舊報那一組真的 fail
    }

    [Fact] // 設定檔的 failOn 也走到量測入口：fail 的 gate 底下 2.81 落在兩個門檻之間 -> 字級不確定 -> 覆蓋率掉到下限以下。
           // 旗標 --fail-on warn 蓋過設定檔 -> 回到 exit 1
    public void TheConfigGateAppliesAndTheFlagOverridesIt()
    {
        using var fx = new Fixture().File("gate.json", """{ "failOn": "fail" }""");
        var cfg = Path.Combine(fx.Root, "gate.json");

        var byConfig = RunScreen("--config", cfg);
        Assert.True(byConfig.Exit == 3, byConfig.ToString());
        Assert.Contains("threshold-needs-font-size", byConfig.Out, StringComparison.Ordinal);

        var byFlag = RunScreen("--config", cfg, "--fail-on", "warn");
        Assert.True(byFlag.Exit == 1, byFlag.ToString());
    }

    // ── 設定檔用不了：一律 exit 2（舊版的 catch 接的是 Load 從來不丟的三種例外，任何設定錯誤都是未處理例外）──

    [Fact]
    public void AConfigPathThatDoesNotExistIsExitTwoNotACrash()
    {
        using var fx = new Fixture();
        var r = RunScreen("--config", Path.Combine(fx.Root, "nope.json"));
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("config file not found", r.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", r.Err, StringComparison.Ordinal);
    }

    [Theory] // 沒給 --config 時讀的是目前資料夾那一份 —— 那一份壞了也是 exit 2
    [InlineData("""{ "bogus": 1 }""", "unknown property 'bogus'")]
    [InlineData("{ not json", "is not valid JSON")]
    [InlineData("null", "must be a JSON object, got null")]
    public void ABadConfigInTheWorkingDirectoryIsExitTwo(string content, string says)
    {
        using var fx = new Fixture().File("xamlcontrast.config.json", content);
        var r = Cli.RunIn(fx.Root, "--screen", Screen, "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains(says, r.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", r.Err, StringComparison.Ordinal);
    }

    [Fact] // 行為刻意不改（目前資料夾的設定檔會套用），改的是 --help 與 README：釘住兩邊說的是同一件事
    public void TheWorkingDirectoryConfigAppliesAndTheHelpSaysSo()
    {
        using var fx = new Fixture().File("xamlcontrast.config.json", """{ "thresholds": { "normalText": 2.5, "largeText": 2.0 } }""");
        var r = Cli.RunIn(fx.Root, "--screen", Screen, "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(r.Exit == 0, r.ToString());
        var help = Cli.Run("--help").Out;
        Assert.Contains("--min-coverage, --show-ok, --lang and", help, StringComparison.Ordinal);
        Assert.Contains("--html (each pair per screen combination", help, StringComparison.Ordinal);
        Assert.Contains("Takes --config (else xamlcontrast.config.json in the current", help, StringComparison.Ordinal);
    }

    [Fact] // 同一個檔換一種寫法還是同一個檔：舊版比的是參數字串，`a.json` 與 `./a.json` 被當成兩份，
           // 缺口數兩次、覆蓋率被拉低、exit 1 變 exit 3
    public void TheSameScreenUnderAnotherSpellingIsStillTheSameFile()
    {
        var other = Path.Combine(Path.GetDirectoryName(Screen)!, ".", Path.GetFileName(Screen));
        var r = Cli.Run("--screen", Screen, "--screen", other,
            "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("the same file twice", r.Err, StringComparison.Ordinal);

        var relative = Cli.RunIn(Repo.Root, "--screen", "samples/shared-screens/colours-measured.json",
            "--screen", Screen, "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(relative.Exit == 2, relative.ToString());
    }

    // ── 三個輸入檔各自讀不到：一律 exit 2，而且不是堆疊 ──

    [Theory] // 訊息要說是**哪一種檔**讀不到（2.5 之前三種都說「could not read the screen data」，
             // 情境清單寫錯的人會去翻畫面資料 —— 2026-12-24 稽核）
    [InlineData("screen", "could not read the screen data")]
    [InlineData("fingerprint", "could not read the expected fingerprint")]
    [InlineData("expectations", "could not read the scenario list")]
    public void AnInputFileThatDoesNotExistIsExitTwo(string which, string says)
    {
        using var fx = new Fixture();
        var missing = Path.Combine(fx.Root, "no-such-file.json");
        var r = Cli.Run("--screen", which == "screen" ? missing : Screen,
            "--expect-fingerprint", which == "fingerprint" ? missing : Fingerprint,
            "--expectations", which == "expectations" ? missing : Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains(says, r.Out, StringComparison.Ordinal);
        Assert.Contains("no-such-file.json", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", r.Err, StringComparison.Ordinal);
    }

    [Theory] // 讀得到、內容不對：一樣要說是哪一種檔，而且帶路徑（驗證訊息本身不帶）
    [InlineData("fingerprint", "{}", "could not read the expected fingerprint")]
    [InlineData("expectations", "{}", "could not read the scenario list")]
    public void AnInvalidFileIsNamedByKindAndPath(string which, string content, string says)
    {
        using var fx = new Fixture().File("bad.json", content);
        var bad = Path.Combine(fx.Root, "bad.json");
        var r = Cli.Run("--screen", Screen,
            "--expect-fingerprint", which == "fingerprint" ? bad : Fingerprint,
            "--expectations", which == "expectations" ? bad : Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains(says, r.Out, StringComparison.Ordinal);
        Assert.Contains("bad.json", r.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("could not read the screen data", r.Out, StringComparison.Ordinal);
    }

    [Theory] // 空檔、不是物件、物件但缺必填欄位：都是輸入檔錯誤，不是「0 組評出」的 exit 3
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("null")]
    public void AScreenFileThatIsNotAScreenIsExitTwo(string content)
    {
        using var fx = new Fixture().File("s.json", content);
        var r = Cli.Run("--screen", Path.Combine(fx.Root, "s.json"),
            "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("could not read the screen data", r.Out, StringComparison.Ordinal);
    }

    [Fact] // 同一個控制項交兩次：合併邏輯分不出哪一筆才是真的，拒收
    public void DuplicateControlIdsAreAnInputError()
    {
        var screen = JsonNode.Parse(File.ReadAllText(Screen))!;
        var controls = screen["controls"]!.AsArray();
        controls.Add(controls[0]!.DeepClone());
        using var fx = new Fixture().File("dup.json", screen.ToJsonString());

        var r = Cli.Run("--screen", Path.Combine(fx.Root, "dup.json"),
            "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("duplicate controls.id", r.Out, StringComparison.Ordinal);
    }

    [Theory] // 控制項 id 在共用格式裡只能是 ASCII（nodeId 的 pattern）。中文、emoji、換行都要在讀的時候擋下來，
             // 不是吞掉那一筆（吞掉 = 少一個控制項，而覆蓋率那道門結構上抓不到短紀錄）
    [InlineData("儲存")]
    [InlineData("save💾")]
    [InlineData("save\n")]
    public void AControlIdOutsideTheSharedPatternIsAnInputError(string id)
    {
        var screen = JsonNode.Parse(File.ReadAllText(Screen))!;
        screen["controls"]![0]!["id"] = id;
        using var fx = new Fixture().File("bad-id.json", screen.ToJsonString());

        var r = Cli.Run("--screen", Path.Combine(fx.Root, "bad-id.json"),
            "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("could not read the screen data", r.Out, StringComparison.Ordinal);
    }

    // ── 情境清單 ──

    [Fact] // 清單點名這支要跑一條這個版本沒有的規則 = 清單與工具版本對不上 -> exit 2，而且說出這版有哪一條。
           // ExpectationsTests 只守到 UnsupportedRules() 的回傳值；這條守 CLI 真的拿它擋
    public void AListAskingForARuleThisVersionDoesNotHaveIsExitTwo()
    {
        using var fx = new Fixture().File("rules.json",
            """{ "scenarioFormatVersion": 1, "scenario": "preferences", "requiredControls": [], "requiredRules": { "XamlContrast": ["text-contrast", "focus-contrast"] } }""");
        var r = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint,
            "--expectations", Path.Combine(fx.Root, "rules.json"));
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("focus-contrast", r.Out, StringComparison.Ordinal);
        Assert.Contains("this version has text-contrast", r.Out, StringComparison.Ordinal);
    }

    [Fact] // 別支工具的規則不能讓這支拒收清單（四支共用同一張表）
    public void AnotherToolsUnknownRuleDoesNotStopThisTool()
    {
        using var fx = new Fixture().File("rules.json",
            """{ "scenarioFormatVersion": 1, "scenario": "preferences", "requiredControls": [], "requiredRules": { "XamlFit": ["a-rule-from-the-future"] } }""");
        var r = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint,
            "--expectations", Path.Combine(fx.Root, "rules.json"));
        Assert.True(r.Exit == 1, r.ToString());   // 照舊報樣本裡那一組真的 fail
    }

    [Fact] // 清單點名的必要控制項是中文與 emoji：訊息要原樣點名（UTF-8 輸出、代理對不能被切壞）
    public void AMissingRequiredControlWithAChineseNameIsNamedIntact()
    {
        using var fx = new Fixture().File("zh.json",
            """{ "scenarioFormatVersion": 1, "scenario": "preferences", "requiredControls": ["save", "儲存🔒"] }""");
        var r = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint,
            "--expectations", Path.Combine(fx.Root, "zh.json"), "--lang", "zh-Hant");
        Assert.True(r.Exit == 3, r.ToString());
        // 結論行點名了它、字沒被切壞，而且結論行本身是中文（2.5 起 --screen 的 exit 3 理由跟靜態入口一樣走 L.Note）
        var verdict = r.Out.Split('\n').Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith("exit 3", StringComparison.Ordinal)).ToList();
        Assert.True(verdict.Count == 1, r.ToString());
        Assert.Contains("儲存🔒", verdict[0], StringComparison.Ordinal);
        Assert.Contains("少了 1 個", verdict[0], StringComparison.Ordinal);
        Assert.DoesNotContain("is missing", verdict[0], StringComparison.Ordinal);
    }

    [Fact] // 其餘三種 exit 3 理由（指紋不符、0 組評出、覆蓋率低於下限）在 zh-Hant 下也是中文
    public void EveryExitThreeReasonIsTranslated()
    {
        var other = JsonNode.Parse(File.ReadAllText(Fingerprint))!;
        other["appCommit"] = new string('b', 40);
        using var fx = new Fixture().File("fp.json", other.ToJsonString());

        var mismatch = Cli.Run("--screen", Screen, "--expect-fingerprint", Path.Combine(fx.Root, "fp.json"),
            "--expectations", Expect, "--lang", "zh-Hant");
        Assert.True(mismatch.Exit == 3, mismatch.ToString());
        Assert.Contains("跟期望的指紋對不上", mismatch.Out, StringComparison.Ordinal);

        var floor = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint,
            "--expectations", Expect, "--min-coverage", "90", "--lang", "zh-Hant");
        Assert.True(floor.Exit == 3, floor.ToString());
        Assert.Contains("的控制項評得出來（", floor.Out, StringComparison.Ordinal);
        Assert.Contains("低於 90% 的下限", floor.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("below the", floor.Out, StringComparison.Ordinal);

        var none = Cli.Run("--screen", Repo.PathOf("samples/shared-screens/missing.json"),
            "--expect-fingerprint", Fingerprint, "--expectations", Expect, "--lang", "zh-Hant");
        Assert.True(none.Exit == 3, none.ToString());
        Assert.Contains("exit 3：0 組配對評得出來", none.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("graded 0 pairs", none.Out, StringComparison.Ordinal);
    }

    [Fact] // 缺 requiredControls 或 scenarioFormatVersion、版本不是 1：照上游綱要是輸入錯誤（2.5 之前照收）
    public void AListMissingWhatTheSchemaRequiresIsExitTwo()
    {
        using var fx = new Fixture()
            .File("no-required.json", """{ "scenarioFormatVersion": 1, "scenario": "preferences" }""")
            .File("no-version.json", """{ "scenario": "preferences", "requiredControls": ["save"] }""")
            .File("v2.json", """{ "scenarioFormatVersion": 2, "scenario": "preferences", "requiredControls": ["save"] }""")
            .File("other-tools.json", """
                { "scenarioFormatVersion": 1, "scenario": "preferences", "requiredControls": ["save"],
                  "controls": { "save": { "ellipsisAllowed": true, "singleLine": true } } }
                """);
        foreach (var (file, says) in new[]
                 {
                     ("no-required.json", "needs 'requiredControls'"),
                     ("no-version.json", "needs \"scenarioFormatVersion\": 1"),
                     ("v2.json", "scenarioFormatVersion is 2"),
                 })
        {
            var r = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint,
                "--expectations", Path.Combine(fx.Root, file));
            Assert.True(r.Exit == 2, $"{file}: {r}");
            Assert.Contains("could not read the scenario list", r.Out, StringComparison.Ordinal);
            Assert.Contains(says, r.Out, StringComparison.Ordinal);
        }

        // 只寫了別支工具欄位的 entry 不是錯誤：缺的那一格取最嚴的預設，照舊報樣本裡那一組真的 fail
        var ok = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint,
            "--expectations", Path.Combine(fx.Root, "other-tools.json"));
        Assert.True(ok.Exit == 1, ok.ToString());
    }

    [Fact] // 覆蓋率的分子分母要同一個單位：多量一個主題不能讓覆蓋率變低（2.5 之前分子數控制項、分母多加一次每份紀錄的缺口）
    public void MeasuringASecondThemeDoesNotLowerCoverage()
    {
        var dark = JsonNode.Parse(File.ReadAllText(Screen))!;
        dark["combination"]!["theme"] = "dark";
        dark["runId"] = "colours-measured-dark";
        using var fx = new Fixture().File("dark.json", dark.ToJsonString());

        var one = Cli.Run("--screen", Screen, "--expect-fingerprint", Fingerprint, "--expectations", Expect);
        var two = Cli.Run("--screen", Screen, "--screen", Path.Combine(fx.Root, "dark.json"),
            "--expect-fingerprint", Fingerprint, "--expectations", Expect);

        string Coverage(Cli.Result r) => r.Out.Split('\n').Select(line => line.TrimEnd('\r'))
            .Single(line => line.StartsWith("coverage:", StringComparison.Ordinal));
        Assert.Equal(one.Exit, two.Exit);
        Assert.Equal(Coverage(one), Coverage(two));
    }

    /// <summary>
    /// 反過來那一刀：一個主題整個讀不到，不能被另一個主題「評到了」蓋掉。
    /// 這一版的上一稿把「任何一個主題評到」算成評到，一份全部量到的主題 + 一份全部 <c>readFailed</c>
    /// 的主題就拿到覆蓋率 100%（2026-12-24 資安審查抓到的假綠燈）。現在要每一份都評到才算。
    /// </summary>
    [Fact]
    public void AThemeThatCouldNotBeReadAtAllIsNotCoveredByTheOtherTheme()
    {
        // 淺色：只留量得到的 save、cancel（100%）；深色：同兩個控制項，全部 readFailed
        var light = JsonNode.Parse(File.ReadAllText(Screen))!;
        var kept = light["controls"]!.AsArray();
        for (var i = kept.Count - 1; i >= 0; i--)
            if ((string?)kept[i]!["id"] is "hero" or "legend") kept.RemoveAt(i);
        var dark = light.DeepClone();
        dark["combination"]!["theme"] = "dark";
        dark["runId"] = "colours-measured-dark-failed";
        foreach (var control in dark["controls"]!.AsArray())
            control!["colourMeasurement"] = new JsonObject { ["state"] = "readFailed" };
        // 深色只有 cancel 讀不到、save 量到了：覆蓋率掉一半，不是不動
        var partial = light.DeepClone();
        partial["combination"]!["theme"] = "dark";
        partial["runId"] = "colours-measured-dark-partial";
        foreach (var control in partial["controls"]!.AsArray())
            if ((string?)control!["id"] == "cancel")
                control["colourMeasurement"] = new JsonObject { ["state"] = "readFailed" };

        using var fx = new Fixture()
            .File("light.json", light.ToJsonString())
            .File("dark.json", dark.ToJsonString())
            .File("partial.json", partial.ToJsonString());
        Cli.Result Run(params string[] files) => Cli.Run([
            .. files.SelectMany(f => new[] { "--screen", Path.Combine(fx.Root, f) }),
            "--expect-fingerprint", Fingerprint, "--expectations", Expect]);

        var alone = Run("light.json");
        Assert.True(alone.Exit == 1, alone.ToString());   // cancel 2.81:1 那一組真的 fail
        Assert.Contains("measured: 2 pair(s) graded, 0 not graded", alone.Out, StringComparison.Ordinal);   // 100%：沒有細目、不印覆蓋率

        var failed = Run("light.json", "dark.json");
        Assert.True(failed.Exit == 3, failed.ToString());
        Assert.Contains("coverage: 0.0% of the controls were graded (0 of 2)", failed.Out, StringComparison.Ordinal);
        Assert.Contains("colour-read-failed", failed.Out, StringComparison.Ordinal);

        var half = Run("light.json", "partial.json");
        Assert.True(half.Exit == 1, half.ToString());     // 50% 沒有低於 50% 的下限
        Assert.Contains("coverage: 50.0% of the controls were graded (1 of 2)", half.Out, StringComparison.Ordinal);
    }

    // ── 輸出 ──

    [Fact] // --show-ok 才印通過的那幾列；不帶時只印 gate 擋的。兩種都要有「沒評分」的明細與覆蓋率
    public void ShowOkAddsThePassingRowsAndNothingElseChanges()
    {
        var plain = RunScreen();
        var all = RunScreen("--show-ok");
        Assert.Equal(plain.Exit, all.Exit);

        Assert.DoesNotContain("ok save", plain.Out, StringComparison.Ordinal);
        Assert.Contains("     ok save  16.29:1 (needs 4.5)", all.Out, StringComparison.Ordinal);
        foreach (var r in new[] { plain, all })
        {
            Assert.Contains("!! FAIL cancel", r.Out, StringComparison.Ordinal);
            Assert.Contains("background-not-uniform", r.Out, StringComparison.Ordinal);
            Assert.Contains("colour-read-failed", r.Out, StringComparison.Ordinal);
            Assert.Contains("coverage: 50.0% of the controls were graded (2 of 4)", r.Out, StringComparison.Ordinal);
        }
    }

    [Fact] // 不進分母的控制項一律說出來（主控台兩種語言、HTML 的覆蓋率卡片）：沒說的話覆蓋率看起來就是把東西藏起來了
    public void ControlsLeftOutOfCoverageAreCountedOutLoud()
    {
        var screen = JsonNode.Parse(File.ReadAllText(Screen))!;
        var save = screen["controls"]!.AsArray().Single(c => (string?)c!["id"] == "save")!;
        save["text"] = new JsonObject
        {
            ["text"] = "Save",
            ["fontFamily"] = "Segoe UI",
            ["fontSize"] = 14.0,
            ["fontWeight"] = 400,
            ["resolvedFontRuns"] = new JsonArray(new JsonObject { ["family"] = "Segoe UI", ["utf16Length"] = 4 }),
            ["requiredWidth"] = 30.0,
            ["actualWidth"] = 46.0,
            ["actualHeight"] = 15.0,
            ["lineCount"] = 1,
            ["clipped"] = false,
        };
        screen["controls"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "swatch",
            ["accessibility"] = new JsonObject { ["state"] = "observed", ["name"] = "Red", ["role"] = "button" },
        });
        using var fx = new Fixture().File("s.json", screen.ToJsonString());
        var path = Path.Combine(fx.Root, "s.json");
        var html = Path.Combine(fx.Root, "r.html");

        var en = Cli.Run("--screen", path, "--expect-fingerprint", Fingerprint, "--expectations", Expect, "--html", html);
        var zh = Cli.Run("--screen", path, "--expect-fingerprint", Fingerprint, "--expectations", Expect, "--lang", "zh-Hant");
        Assert.Equal(RunScreen().Exit, en.Exit);
        Assert.Contains("coverage: 50.0% of the controls were graded (2 of 4)", en.Out, StringComparison.Ordinal);
        Assert.Contains("left out of coverage: 1 control(s) with no text and no colour measurement", en.Out, StringComparison.Ordinal);
        Assert.Contains("不算進覆蓋率：1 個控制項沒有字、也沒有量顏色", zh.Out, StringComparison.Ordinal);
        Assert.Contains("left out: no text, no colour measured", File.ReadAllText(html), StringComparison.Ordinal);

        // 情境清單點名它是必要控制項：照舊進分母、照舊算缺口（CLI 要把清單傳下去，只測函式庫的話這一半沒人守）
        var expect = JsonNode.Parse(File.ReadAllText(Expect))!;
        expect["requiredControls"]!.AsArray().Add("swatch");
        File.WriteAllText(Path.Combine(fx.Root, "e.json"), expect.ToJsonString());
        var required = Cli.Run("--screen", path, "--expect-fingerprint", Fingerprint, "--expectations", Path.Combine(fx.Root, "e.json"));
        Assert.Contains("coverage: 40.0% of the controls were graded (2 of 5)", required.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("left out of coverage", required.Out, StringComparison.Ordinal);

        // 沒有這種控制項的時候不印（凍結的示範輸出靠這一條不動）
        Assert.DoesNotContain("left out of coverage", RunScreen().Out, StringComparison.Ordinal);
    }

    [Fact] // --lang zh-Hant：說明的句子翻成中文；判定列、原因代號、色碼不翻（識別字，CI 腳本 match 的就是它們）
    public void TheChineseOutputTranslatesTheNotesAndKeepsTheIdentifiers()
    {
        var zh = RunScreen("--lang", "zh-Hant", "--show-ok");
        var en = RunScreen("--show-ok");
        Assert.Equal(en.Exit, zh.Exit);

        Assert.Contains("量測：2 組配對評得出來，2 組沒有", zh.Out, StringComparison.Ordinal);
        Assert.Contains("覆蓋率：50.0% 的控制項評得出來（2／4）", zh.Out, StringComparison.Ordinal);
        Assert.Contains("沒有評分：", zh.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("measured: 2 pair(s) graded", zh.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("coverage: 50.0%", zh.Out, StringComparison.Ordinal);

        // 不翻的那幾欄，兩種語言逐字一樣
        foreach (var same in new[]
        {
            "!! FAIL cancel  2.81:1 (needs 4.5)  #9A9A9A on #FFFFFF  [light]",
            "     ok save  16.29:1 (needs 4.5)",
            "background-not-uniform",
            "colour-read-failed",
        })
        {
            Assert.Contains(same, en.Out, StringComparison.Ordinal);
            Assert.Contains(same, zh.Out, StringComparison.Ordinal);
        }
    }

    // ── 覆蓋率下限的邊界 ──

    [Theory] // 印的與跟下限比的是同一個值（四捨五入到一位）：50.0% 剛好等於下限 50 -> 不算低於
    [InlineData("50", 1)]
    [InlineData("50.1", 3)]
    [InlineData("100", 3)]
    [InlineData("0", 1)]
    public void TheCoverageFloorIsInclusiveAtTheBoundary(string floor, int exit)
    {
        var r = RunScreen("--min-coverage", floor);
        Assert.True(r.Exit == exit, r.ToString());
    }

    [Fact] // 2/3 = 66.666…%，印 66.7%。下限給 66.7 不能 exit 3：拿未四捨五入的值去比，
           // 會印出「only 66.7% … below the 66.7% floor」這種自相矛盾的話
    public void TheRoundedCoverageIsWhatTheFloorCompares()
    {
        var screen = JsonNode.Parse(File.ReadAllText(Screen))!;
        var controls = screen["controls"]!.AsArray();
        for (var i = controls.Count - 1; i >= 0; i--)
            if ((string?)controls[i]!["id"] == "hero") controls.RemoveAt(i);
        using var fx = new Fixture().File("short.json", screen.ToJsonString());

        var r = Cli.Run("--screen", Path.Combine(fx.Root, "short.json"), "--expect-fingerprint", Fingerprint,
            "--expectations", Expect, "--min-coverage", "66.7");
        Assert.Contains("66.7%", r.Out, StringComparison.Ordinal);
        Assert.True(r.Exit == 1, r.ToString());
    }
}
