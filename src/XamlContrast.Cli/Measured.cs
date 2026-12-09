using XamlContrast.Core;
using XamlContrast.Core.Measured;

namespace XamlContrast.Cli;

/// <summary>
/// 畫面量測入口（<c>--screen</c>）：讀別人的測試匯出的畫面資料，評**螢幕上實際畫出來的**對比。
///
/// 靜態入口讀的是樣式宣告的顏色，這裡量的是畫出來的顏色 —— 兩者的落差就是這個入口存在的理由：
/// ZeroCel 2026-11-25 回報過一個畫面，這支工具說 757 組全過，真 App 裡是黑字疊紫底 2.66。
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
    internal static int Run(IReadOnlyList<string> paths, string fingerprintPath, ToolConfig config,
        double minCoverage, bool gateWarn, bool showOk)
    {
        ScreenFingerprint expected;
        var screens = new List<ScreenRecording>();
        try
        {
            using var fingerprint = File.OpenRead(fingerprintPath);
            expected = ScreenRecording.ReadFingerprint(fingerprint);
            foreach (var path in paths)
            {
                using var input = File.OpenRead(path);
                screens.Add(ScreenRecording.Read(input, path));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or System.Text.Json.JsonException or InvalidDataException)
        {
            // 讀不了、JSON 壞了、版本不認得、已知欄位不合法 —— 全是輸入檔錯誤（第 1.7 條說讀取端回 2）
            Say($"could not read the screen data: {e.Message}");
            return 2;
        }

        // 指紋對不上 → 不可信。沒有這一步，說不出「這次數字變了是因為工具改了，還是因為被稽核的 App 改了」
        foreach (var screen in screens.Where(s => !s.Fingerprint.Matches(expected)))
        {
            Say($"exit 3: {Report.ConsoleSafe(screen.Path)} does not match the expected fingerprint — " +
                "the app, the exporter or one of the audited inputs is not the one this run expects");
            return 3;
        }

        var result = MeasuredAudit.Run(screens, config, gateWarn);
        Print(result, showOk);
        return Decide(result, minCoverage, gateWarn);
    }

    private static int Decide(MeasuredResult result, double minCoverage, bool gateWarn)
    {
        // 0 組就「達標」無意義 —— 空掃綠燈就是謊報健康（同靜態入口的第一道保險）
        if (result.Graded == 0)
        {
            Say("exit 3: graded 0 pairs — nothing was audited, this result does not mean the screens pass");
            return 3;
        }
        if (result.CoveragePercent < minCoverage)
        {
            Say(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"exit 3: only {result.CoveragePercent:F1}% of the controls could be graded " +
                $"({result.Graded} of {result.Graded + result.Gaps}), below the {minCoverage}% floor — " +
                $"this result does not represent the screens. See the breakdown above; " +
                $"pass --min-coverage 0 to proceed anyway."));
            return 3;
        }
        if (result.CountOf(Category.Fail) > 0) return 1;
        return gateWarn && result.CountOf(Category.Warn) > 0 ? 1 : 0;
    }

    private static void Print(MeasuredResult result, bool showOk)
    {
        foreach (var (scenario, themes) in result.ThemesByScreen.OrderBy(e => e.Key, StringComparer.Ordinal))
            Console.WriteLine($"screen {Report.ConsoleSafe(scenario)}: {themes.Count} theme(s) measured " +
                              $"({string.Join(", ", themes.Select(Report.ConsoleSafe))})");

        Console.WriteLine($"measured: {result.Graded} pair(s) graded, {result.Gaps} not graded");

        foreach (var pair in result.Pairs
            .Where(p => showOk || p.Category is Category.Fail or Category.Warn)
            .OrderBy(p => p.Worst))
        {
            var label = pair.Category switch
            {
                Category.Fail => "!! FAIL",
                Category.Warn => " ! WARN",
                Category.Decorative => "   deco",
                _ => "     ok",
            };
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"  {label} {Report.ConsoleSafe(pair.ControlId)}  {pair.Worst:F2}:1 (needs {pair.Need:F1})  " +
                $"{pair.Colors.Fg} on {pair.Colors.Bg}  [{Report.ConsoleSafe(pair.WorstTheme)}]" +
                $"{(pair.OneThemeOnly ? "  one theme only" : "")}" +
                $"{(pair.SizeMeasured ? "" : "  font size not measured")}"));
        }

        if (result.Gaps == 0) return;
        Console.WriteLine("  not graded:");
        foreach (var (reason, count) in result.GapsBy.OrderByDescending(e => e.Value).ThenBy(e => e.Key.ToString(), StringComparer.Ordinal))
        {
            var ids = result.GapSites.Where(s => s.Reason == reason).Select(s => s.ControlId)
                .Distinct(StringComparer.Ordinal).Take(6).Select(Report.ConsoleSafe);
            Console.WriteLine($"    {Slug(reason),-26} {count,4}  {string.Join(", ", ids)}");
        }
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"coverage: {result.CoveragePercent:F1}% of the controls were graded ({result.Graded} of {result.Graded + result.Gaps})"));
    }

    /// <summary>報告裡的原因標籤。開放集（同靜態入口的 unresolved 原因）—— 消費端要忽略不認得的值。</summary>
    internal static string Slug(MeasuredGap reason) => reason switch
    {
        MeasuredGap.NoColourMeasurement => "no-colour-measurement",
        MeasuredGap.BackgroundNotUniform => "background-not-uniform",
        MeasuredGap.RunsDisagree => "runs-disagree",
        MeasuredGap.ColourReadFailed => "colour-read-failed",
        MeasuredGap.UncompositedColours => "uncomposited-colours",
        MeasuredGap.ThresholdNeedsFontSize => "threshold-needs-font-size",
        _ => "other",
    };

    private static void Say(string line) => Console.WriteLine(line);
}
