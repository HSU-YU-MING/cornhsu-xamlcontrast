using XamlContrast.Core;
using XamlContrast.Core.Measured;

namespace XamlContrast.Cli;

/// <summary>
/// 畫面量測入口（<c>--screen</c>）：讀別人的測試匯出的畫面資料，評**螢幕上實際畫出來的**對比。
///
/// 靜態入口讀的是樣式宣告的顏色，這裡量的是畫出來的顏色 —— 兩者的落差就是這個入口存在的理由：
/// 外部試用的 App 2026-11-25 回報過一個畫面，這支工具說 757 組全過，真 App 裡是黑字疊紫底 2.66。
/// 工具沒算錯，它是拿一個畫不上去的顏色在評分。
///
/// 這支工具**自己不啟動、不驅動任何 App**（跟 XamlFit、XamlA11y 同一套說法）：只讀匯出的資料，
/// 而且資料一律要帶指紋，對不上就不可信。
/// </summary>
internal static class Measured
{
    /// <summary>
    /// 退出碼沿用同一份契約（1.0 凍結）：0 通過 ／ 1 低於 gate ／ 2 輸入檔錯誤 ／ 3 結果不可信。
    ///
    /// ⚠ 「採集失敗」刻意**不是**一條獨立的、永遠開火的 exit 3，而是計進覆蓋率的分母、由覆蓋率下限那道門決定。
    /// 實測三個真 App（Cornea 4/20、Kindling 19/99、QuillNest 282/350 沒評出比值）說得很清楚：任何真實畫面
    /// 都有一些讀不到的，一筆就 exit 3 的閘門會天天紅，然後被關掉（憲法第 4 條）。覆蓋率是比例而不是二元，
    /// 正是為這件事設計的。⚠ 這跟 XamlA11y 的紀錄入口不一樣（那邊採集失敗直接不可信），差別在**單位**：
    /// 那邊的單位是情境裡版本控制的那張節點清單（少一個就是真的沒收到），這邊的單位是畫面上的每一段字。
    /// 兩邊各自記在自己的文件裡，不要為了「一致」把其中一邊改成另一邊。
    /// </summary>
    /// <param name="writeHtml">有給 <c>--html</c> 時，寫 HTML 報告的那一支（CLI 的 <c>TryWrite</c>：連結檢查、寫不出去說人話）。
    /// 回 false = 寫不出去 → exit 2（同靜態入口判定表的第 15 列）。</param>
    internal static int Run(IReadOnlyList<string> paths, string fingerprintPath, string expectationsPath,
        ToolConfig config, double minCoverage, bool gateWarn, bool showOk, Lang? lang = null,
        Func<string, bool>? writeHtml = null, string? toolVersion = null)
    {
        var L = lang ?? Lang.En;
        // 讀不了、JSON 壞了、版本不認得、已知欄位不合法 —— 全是輸入檔錯誤（第 1.7 條說讀取端回 2）。
        // ⚠ 三種檔分開讀、分開說：舊版一個 catch 包三種，情境清單寫錯也說「could not read the screen data」，
        //   使用者會去翻畫面資料（2026-12-24 稽核）。訊息後面本來就帶路徑，這裡補的是「哪一種檔」
        if (Read("the expected fingerprint", fingerprintPath, s => ScreenRecording.ReadFingerprint(s)) is not { } expected)
            return 2;
        if (Read("the scenario list", expectationsPath, s => Expectations.Read(s, expectationsPath)) is not { } list)
            return 2;
        var screens = new List<ScreenRecording>();
        foreach (var path in paths)
        {
            if (Read("the screen data", path, s => ScreenRecording.Read(s, path)) is not { } screen) return 2;
            screens.Add(screen);
        }

        // 清單點名的規則這個版本給不出來 —— 清單與工具版本對不上，是輸入錯誤。
        if (list.UnsupportedRules() is { Count: > 0 } unsupported)
        {
            Say($"exit 2: the scenario list asks {Expectations.ToolName} for rule(s) this version does not have: " +
                string.Join(", ", unsupported.Select(Report.ConsoleSafe)) +
                $" (this version has {Expectations.RuleName})");
            return 2;
        }

        // 清單與畫面資料講的不是同一個情境 —— 檔案都讀得起來，只是配錯了對（exit 2，不是 3）。
        foreach (var screen in screens
            .Where(s => !string.Equals(s.Combination.Scenario, list.Scenario, StringComparison.Ordinal)))
        {
            Say($"exit 2: {Report.ConsoleSafe(screen.Path)} records scenario " +
                $"{Report.ConsoleSafe(screen.Combination.Scenario)}, but " +
                $"{Report.ConsoleSafe(expectationsPath)} is the list for " +
                Report.ConsoleSafe(list.Scenario));
            return 2;
        }

        // 指紋對不上 → 不可信。沒有這一步，說不出「這次數字變了是因為工具改了，還是因為被稽核的 App 改了」
        // ⚠ exit 3 的理由走 L.Note（--lang zh-Hant 翻成中文），同靜態入口的結論行；exit 2 的輸入錯誤照舊英文（給程式讀的那一類）
        foreach (var screen in screens.Where(s => !s.Fingerprint.Matches(expected)))
        {
            Say(L.Note($"exit 3: {Report.ConsoleSafe(screen.Path)} does not match the expected fingerprint — " +
                "the app, the exporter or one of the audited inputs is not the one this run expects"));
            return 3;
        }

        // 必要控制項整個不在這份紀錄裡 = exit 3。
        // ⚠ 這**不違反**上面那條「採集失敗計進覆蓋率、不獨立 exit 3」，因為單位不一樣：
        //   那條講「某一段字的顏色量不到」（任何真實畫面都有一些，所以是比例）；
        //   這條講「版本控制裡指名要有的控制項沒交」。兩件都放寬的話，一份只交了一個控制項的
        //   紀錄會拿到「覆蓋率 100%、exit 0」。
        foreach (var screen in screens)
        {
            var missing = list.MissingFrom(screen.Controls.Select(c => c.Id));
            if (missing.Count == 0) continue;
            var ids = string.Join(", ", missing.Select(Report.ConsoleSafe));
            Say(L.Note($"exit 3: {Report.ConsoleSafe(screen.Path)} is missing {missing.Count} control(s) that " +
                $"{Report.ConsoleSafe(expectationsPath)} requires: {ids}" +
                $" -- this recording does not cover the scenario, so it does not mean the screens pass"));
            return 3;
        }

        // ⚠ 清單宣告了政策、但這次紀錄裡沒有那個控制項 —— 不是錯誤（一張清單涵蓋多份紀錄是正常的），
        //   但要說出來：一條沒人用到的豁免，等於一條 review 的時候沒有人會注意到它該不該移除的豁免。
        var stale = list.PoliciesNotInRecording(screens.SelectMany(s => s.Controls).Select(c => c.Id));
        if (stale.Count > 0)
            Say($"info: {Report.ConsoleSafe(expectationsPath)} declares a contrast policy for " +
                $"{stale.Count} control(s) that this recording does not contain: " +
                string.Join(", ", stale.Take(6).Select(Report.ConsoleSafe)) +
                $"{(stale.Count > 6 ? ", …" : "")} -- those declarations did nothing here");

        var result = MeasuredAudit.Run(screens, config, gateWarn, list.PolicyFor, list.RequiredControls);
        Print(result, list, showOk, L);
        var exit = Decide(result, minCoverage, gateWarn, L);

        // --html（2.7）：判定之後才寫（報告上要印結論），寫不出去 → 2，同靜態入口。⚠ 只有 HTML 開放：
        //   它是給人看的、不凍結；--json／--sarif／--md／baseline 照舊 exit 2（凍結的形狀，量測結果裝不進去）。
        //   上面那幾個提早 return 的（輸入錯誤、指紋、少交控制項）沒有稽核結果，所以不寫 —— 寫一份空報告比不寫糟。
        if (writeHtml is not null && !writeHtml(Report.ToMeasuredHtml(result, new ReportContext
        {
            ToolVersion = toolVersion,
            ExitCode = exit,
            FailOn = gateWarn ? "warn" : "fail",
            MinCoverage = minCoverage,
        }, L))) return 2;
        return exit;
    }

    private static int Decide(MeasuredResult result, double minCoverage, bool gateWarn, Lang L)
    {
        // 0 組就「達標」無意義 —— 空掃綠燈就是謊報健康（同靜態入口的第一道保險）
        if (result.Graded == 0)
        {
            Say(L.Note("exit 3: graded 0 pairs — nothing was audited, this result does not mean the screens pass"));
            return 3;
        }
        if (result.CoveragePercent < minCoverage)
        {
            Say(L.Note(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"exit 3: only {result.CoveragePercent:F1}% of the controls could be graded " +
                $"({result.Covered} of {result.Controls}), below the {minCoverage}% floor — " +
                $"this result does not represent the screens. See the breakdown above; " +
                $"pass --min-coverage 0 to proceed anyway.")));
            return 3;
        }
        if (result.CountOf(Category.Fail) > 0) return 1;
        return gateWarn && result.CountOf(Category.Warn) > 0 ? 1 : 0;
    }

    private static void Print(MeasuredResult result, Expectations list, bool showOk, Lang L)
    {
        // ⚠ 清單的 requiredControls 是空陣列時一定要說出來。缺那一段是輸入錯誤（2.5 起照上游綱要，exit 2），
        //   空陣列則是綱要允許的「這個情境刻意不點名」—— 但那樣就沒有任何東西在擋「匯出端少交控制項」。
        //   不說的話，使用者會以為上面那道門有在守。⚠ 不要改成 exit 3：綱要明文允許空陣列，
        //   擋它等於拒收合法的清單（憲法第 4 條）。
        Console.WriteLine(list.NamesNoRequiredControls
            ? L.Note($"scenario {Report.ConsoleSafe(list.Scenario)}: the list names no required controls, " +
              "so nothing here checks for a short recording")
            : L.Note($"scenario {Report.ConsoleSafe(list.Scenario)}: {list.RequiredControls.Count} required " +
              "control(s) present in every recording"));

        foreach (var (scenario, themes) in result.ThemesByScreen.OrderBy(e => e.Key, StringComparer.Ordinal))
            Console.WriteLine(L.Note($"screen {Report.ConsoleSafe(scenario)}: {themes.Count} theme(s) measured " +
                              $"({string.Join(", ", themes.Select(Report.ConsoleSafe))})"));

        Console.WriteLine(L.Note($"measured: {result.Graded} pair(s) graded, {result.Gaps} not graded"));

        // ⚠ 非預設政策一律印出來，即使一筆都沒擋到。版本控制裡的豁免沒有被看見，等於沒有人在
        //   review 的時候會注意到它 —— 而 review 是這整件事唯一的執行機制（上游定這個欄位時的理由）。
        //   「更乾淨的報告」不是改進：把沒看過的東西藏起來的報告是更糟的報告。
        if (result.PolicyApplied > 0)
            Console.WriteLine(L.Note($"policy: {result.PolicyApplied} pair(s) graded under a declared policy " +
                $"from {Report.ConsoleSafe(list.Scenario)} (" +
                string.Join(", ", result.PoliciesBy.OrderBy(e => e.Key.ToString(), StringComparer.Ordinal)
                    .Select(e => $"{MeasuredAudit.PolicySlug(e.Key)} {e.Value}")) + ")"));

        // ⚠ 量到停用而跳過的也一律印出來（格式第 1.12 條，上游那一格寫明了「always prints how many it skipped」），
        //   跟政策那一行分開數：那是版本控制裡宣告的，這是匯出端量到的 —— 可信度不一樣，該問的問題也不一樣
        //   （「這個控制項真的該是停用的嗎」）。同政策那一行，0 不印。
        if (result.SkippedDisabled > 0)
            Console.WriteLine(L.Note($"disabled: {result.SkippedDisabled} pair(s) skipped -- the control was measured " +
                "as disabled (enabled: false), and WCAG 1.4.3 sets no contrast minimum for an inactive control"));

        foreach (var pair in result.Pairs
            .Where(p => showOk || p.Category is Category.Fail or Category.Warn)
            .OrderBy(p => p.Worst))
        {
            var label = pair.MeasuredDisabled ? "   skip" : pair.Category switch
            {
                Category.Fail => "!! FAIL",
                Category.Warn => " ! WARN",
                Category.Decorative => "   deco",
                _ => "     ok",
            };
            // ⚠ 這一列與下面原因那一列**不翻**：等寬對齊（中文是雙寬字）而且判定／原因代號是識別字
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"  {label} {Report.ConsoleSafe(pair.ControlId)}  {pair.Worst:F2}:1 (needs {pair.Need:F1})  " +
                $"{pair.Colors.Fg} on {pair.Colors.Bg}  [{Report.ConsoleSafe(pair.WorstTheme)}]" +
                $"{(pair.OneThemeOnly ? "  one theme only" : "")}" +
                $"{(pair.MeasuredDisabled ? "  measured as disabled" : "")}" +
                $"{(pair.MeasuredDisabled || pair.Policy == TextContrast.Required ? "" : "  policy " + MeasuredAudit.PolicySlug(pair.Policy))}"
                // ⚠ 政策非預設時不印這一句：non-text 的門檻固定、exempt 根本沒門檻，字級在那裡
                //    跟結論無關 —— 印出來會讓人以為那一筆有一個因為字級而來的不確定，而那是假的。停用的同理
                + $"{(pair.SizeMeasured || pair.MeasuredDisabled || pair.Policy != TextContrast.Required ? "" : "  font size not measured")}"));
        }

        // 沒有字也沒有顏色的不進分母，但一定要說出來：看不見的排除等於沒人會問「這個真的沒有字嗎」
        if (result.Textless > 0)
            Console.WriteLine(L.Note($"left out of coverage: {result.Textless} control(s) with no text and no colour measurement (colour swatches, sliders, image-only)"));
        // ⚠ 看的是逐份紀錄的筆數，不是 Gaps：只有某個主題量不到的控制項算評出來了（Gaps 不數它），細目照樣要印
        if (result.GapSites.Count == 0) return;
        Console.WriteLine(L.Note("  not graded:"));
        foreach (var (reason, count) in result.GapsBy.OrderByDescending(e => e.Value).ThenBy(e => e.Key.ToString(), StringComparer.Ordinal))
        {
            var ids = result.GapSites.Where(s => s.Reason == reason).Select(s => s.ControlId)
                .Distinct(StringComparer.Ordinal).Take(6).Select(Report.ConsoleSafe);
            Console.WriteLine($"    {MeasuredAudit.Slug(reason),-26} {count,4}  {string.Join(", ", ids)}");
        }
        Console.WriteLine(L.Note(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"coverage: {result.CoveragePercent:F1}% of the controls were graded ({result.Covered} of {result.Controls})")));
    }

    private static void Say(string line) => Console.WriteLine(line);

    /// <summary>讀一份輸入檔；讀不了就說是**哪一種檔**、回 null（呼叫端 exit 2）。</summary>
    private static T? Read<T>(string what, string path, Func<Stream, T> parse) where T : class
    {
        try
        {
            using var input = File.OpenRead(path);
            return parse(input);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or System.Text.Json.JsonException or InvalidDataException)
        {
            // 畫面資料與指紋的驗證訊息不帶路徑（「missing runId」），找不到檔與情境清單的訊息帶 —— 沒帶的補上
            var message = e.Message.Contains(path, StringComparison.Ordinal) ? e.Message : $"{path}: {e.Message}";
            Say($"could not read {what}: {Report.ConsoleSafe(message)}");
            return null;
        }
    }
}
