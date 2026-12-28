using System.Globalization;
using System.Text;
using XamlContrast.Core.Measured;

namespace XamlContrast.Core;

public static partial class Report
{
    /// <summary>
    /// 畫面量測入口的單檔 HTML 報告（<c>--screen … --html</c>，2.7）。版面屬 presentation、不凍結（同 console），
    /// 所以這一份可以有自己的形狀 —— 跟 <c>--json</c>／<c>--sarif</c>／<c>--md</c> 不一樣，那幾個是凍結面，
    /// 量測結果裝不進去（沒有 XAML 的 file／line、沒有色盤、沒有深淺兩欄），照舊 exit 2。
    ///
    /// <para>依**畫面資料**分組（一份畫面資料就是一個組合：平台／語言／主題／情境／控制項狀態／縮放…）：
    /// 每一組列出那一份量到的每一組配對（字色與底色的色塊、比值、門檻、那一份的判定），以及那一份沒評出比值的控制項
    /// （原因與取樣框）。配對的判定是跨主題取最差的那一側，而「只在某個組合不合格」要在這裡看得出來 ——
    /// 所以每一行印的是**那一份**的判定，跟配對的判定不同時另外註明。</para>
    ///
    /// <para>⚠ 安全規則跟靜態那一份一字不差（<see cref="ToHtml(AuditResult, ReportContext?, Lang?)"/>）：畫面資料是匯出端交的、
    /// 不可信，所有文字一律經 <see cref="H"/>；輸入的任何東西都不進屬性；<c>style</c> 只放 <see cref="CssHex"/> 驗過的
    /// <c>#RRGGBB</c>；檔頭（CSP）走同一支 <see cref="HtmlStart"/>。控制項 id、主題、情境在綱要裡有 pattern 擋著，
    /// 但這裡不靠它 —— 函式庫呼叫端可以自己建 <see cref="MeasuredResult"/>，而畫面資料的路徑本來就不受綱要管。</para>
    /// </summary>
    public static string ToMeasuredHtml(MeasuredResult r, ReportContext? context = null, Lang? lang = null)
    {
        var L = lang ?? Lang.En;
        var ctx = context ?? new ReportContext();
        var inv = CultureInfo.InvariantCulture;
        var fail = r.CountOf(Category.Fail);
        var warn = r.CountOf(Category.Warn);
        var failOn = ctx.FailOn ?? (r.GateWarn ? "warn" : "fail");
        var minCoverage = ctx.MinCoverage ?? r.Config.MinCoverage;
        var (verdict, verdictClass) = ctx.ExitCode switch
        {
            0 => (L.Note("PASS"), "v-pass"),
            1 => (L.Note("FAIL"), "v-fail"),
            3 => (L.Note("NOT TRUSTED"), "v-untrusted"),
            _ => ((string?)null, ""),
        };

        var sb = new StringBuilder();
        HtmlStart(sb, string.Create(inv, $"XamlContrast — {(verdict is null ? "" : verdict + " · ")}{fail} fail, {warn} warn"));

        // ── 結論 ──
        sb.Append("<header>\n<p class=\"tool\">XamlContrast · measured screen contrast (--screen)</p>\n");
        sb.Append(string.Create(inv, $"<h1>{(verdict is null ? "" : $"<span class=\"verdict {verdictClass}\">{H(verdict)}</span> ")}{fail} fail · {warn} warn</h1>\n"));
        sb.Append("<p class=\"lede\">").Append(H(MeasuredVerdictText(r, ctx, failOn, minCoverage, L)))
          .Append(H(L.Note(string.Create(inv,
              $" {r.Graded} pair(s) graded in {r.Screens.Count} recording(s), coverage {r.CoveragePercent:F1}% of the controls seen."))))
          .Append("</p>\n");
        sb.Append("</header>\n<main>\n");

        // ── 先知道這些，下面的數字才讀得對（同靜態那一份）──
        if (r.Graded == 0) Alert(sb, L.Note("Zero pairs graded"), L.Note("nothing was audited. An empty run is not a pass."));
        if (!r.Config.Thresholds.IsDefault)
        {
            var t = r.Config.Thresholds;
            Alert(sb, L.Note("Non-default thresholds"), L.Note(string.Create(inv,
                $"normal {t.NormalText}, large {t.LargeText}, fail-factor {t.FailFactor} — the audit standard for this run is not the WCAG default.")));
        }

        MeasuredSummary(sb, r, failOn, minCoverage, L);

        // ── 每一份畫面資料一節：配對一張表、沒評出的一張表 ──
        foreach (var screen in r.Screens)
        {
            var readings = r.Pairs
                .SelectMany(p => p.Readings.Where(x => string.Equals(x.Screen, screen, StringComparison.Ordinal)).Select(x => (Pair: p, Reading: x)))
                .OrderBy(e => Severity(e.Pair, e.Reading.Category)).ThenBy(e => e.Reading.Ratio)
                .ThenBy(e => e.Pair.ControlId, StringComparer.Ordinal).ToList();
            var gaps = r.GapSites.Where(g => string.Equals(g.Screen, screen, StringComparison.Ordinal)).ToList();
            var combination = readings.Select(e => (Combination?)e.Reading.Combination).Concat(gaps.Select(g => g.Combination)).FirstOrDefault(c => c is not null);

            sb.Append("<section>\n<h2>");
            sb.Append(H(combination is null ? screen : L.Note($"{combination.Scenario} · theme {combination.Theme}")));
            sb.Append("</h2>\n");
            if (combination is not null)
                sb.Append("<p class=\"f-meta\">").Append(H(L.Note(string.Create(inv,
                    $"platform {combination.Platform} · language {combination.Language} · control state {combination.ControlState} · " +
                    $"scale {combination.Scale} · size {combination.Width}×{combination.Height} · translation {combination.TranslationMode}"))))
                  .Append("</p>\n");
            sb.Append("<p class=\"f-meta\">").Append(H(L.Note($"recording {screen}"))).Append("</p>\n");

            if (readings.Count == 0) sb.Append("<p class=\"none\">").Append(H(L.Note("No pairs were graded in this recording."))).Append("</p>\n");
            else
            {
                sb.Append("<div class=\"scroll\"><table>\n<thead><tr><th>Control</th><th>Foreground on background</th><th>Ratio</th><th>Need</th>" +
                          "<th>Verdict</th><th>Sample</th><th>Note</th></tr></thead>\n<tbody>\n");
                foreach (var (pair, reading) in readings)
                {
                    sb.Append("<tr><td><code>").Append(H(pair.ControlId)).Append("</code></td><td class=\"num\">");
                    Swatches(sb, reading.Colors);
                    if (CssHex(reading.Colors.Fg) is { } fg && CssHex(reading.Colors.Bg) is { } bg)
                        sb.Append($"<span class=\"sample\" style=\"color:{fg};background:{bg}\">Aa</span> ");
                    sb.Append("<span class=\"hex mono\">").Append(H($"{reading.Colors.Fg} on {reading.Colors.Bg}")).Append("</span></td>");
                    sb.Append(string.Create(inv, $"<td class=\"num\"><span class=\"ratio\">{reading.Ratio:0.00}:1</span></td>"));
                    sb.Append("<td class=\"num\">").Append(pair.Need <= 0 ? "—" : string.Create(inv, $"{pair.Need}:1")).Append("</td>");
                    var label = MeasuredVerdict(pair, reading.Category);
                    sb.Append($"<td><span class=\"badge {VerdictBadge(pair, reading.Category)}\">{label}</span></td>");
                    sb.Append("<td class=\"num\">").Append(H(SampleText(reading.Sample))).Append("</td>");
                    sb.Append("<td class=\"f-meta\">").Append(H(string.Join(" · ", ReadingNotes(pair, reading, L)))).Append("</td></tr>\n");
                }
                sb.Append("</tbody></table></div>\n");
            }

            if (gaps.Count > 0)
            {
                sb.Append("<details open><summary>").Append(H(L.Note(string.Create(inv, $"{gaps.Count} control(s) not graded in this recording"))))
                  .Append("</summary>\n<div class=\"scroll\"><table>\n<thead><tr><th>Control</th><th>Reason</th><th>Sample</th></tr></thead>\n<tbody>\n");
                foreach (var g in gaps.OrderBy(g => g.Reason).ThenBy(g => g.ControlId, StringComparer.Ordinal))
                    sb.Append("<tr><td><code>").Append(H(g.ControlId)).Append("</code></td><td><code>").Append(MeasuredAudit.Slug(g.Reason))
                      .Append("</code></td><td class=\"num\">").Append(H(SampleText(g.Sample))).Append("</td></tr>\n");
                sb.Append("</tbody></table></div>\n</details>\n");
            }
            sb.Append("</section>\n");
        }

        sb.Append("</main>\n<footer>");
        sb.Append(H($"Generated by XamlContrast {ctx.ToolVersion ?? ""}".TrimEnd()));
        sb.Append(" · ").Append(H(L.Note("The colours shown are the composited foreground and background the exporter measured on screen; " +
                  "each ratio was computed on them. A pair's verdict is its worst reading across the themes of one screen.")));
        sb.Append(" https://github.com/HSU-YU-MING/cornhsu-xamlcontrast</footer>\n");
        sb.Append("</div>\n</body>\n</html>\n");
        return sb.ToString();
    }

    /// <summary>量測報告的結論說明（退出碼為什麼是這個）。順序同 CLI 的 <c>Measured.Decide</c>。</summary>
    private static string MeasuredVerdictText(MeasuredResult r, ReportContext ctx, string failOn, double minCoverage, Lang L)
    {
        var inv = CultureInfo.InvariantCulture;
        var warn = r.CountOf(Category.Warn);
        return ctx.ExitCode switch
        {
            0 when warn > 0 => L.Note(string.Create(inv, $"exit 0 — no fail; {warn} pair(s) below AA are let through by the gate (fail on: {failOn}).")),
            0 => L.Note("exit 0 — every pair meets the gate."),
            1 => failOn == "warn" ? L.Note("exit 1 — pairs below AA (the gate fails the run on any pair below AA).")
                                  : L.Note("exit 1 — pairs below the fail line (threshold × fail factor)."),
            3 when r.Graded == 0 => L.Note("exit 3 — the result cannot be trusted: 0 pairs graded, nothing was audited."),
            3 => L.Note(string.Create(inv, $"exit 3 — the result cannot be trusted: only {r.CoveragePercent:F1}% of the controls could be graded, below the {minCoverage}% floor.")),
            _ => "",
        };
    }

    private static void MeasuredSummary(StringBuilder sb, MeasuredResult r, string failOn, double minCoverage, Lang L)
    {
        var inv = CultureInfo.InvariantCulture;
        var t = r.Config.Thresholds;
        sb.Append("<section id=\"summary\">\n<h2>Summary</h2>\n<div class=\"cards\">\n");

        // 「沒評的」各有一格、是 0 也列（同靜態那一份的立場：不印 0 就分不出「沒有」與「沒算」）
        Card(sb, L.Note("Results"), [
            ("<span class=\"badge b-fail\">fail</span>", Num(r.CountOf(Category.Fail))),
            ("<span class=\"badge b-warn\">warn</span>", Num(r.CountOf(Category.Warn))),
            ("<span class=\"badge b-ok\">ok</span>", Num(r.CountOf(Category.Ok))),
            ("<span class=\"badge b-decorative\">exempt</span>", Num(r.Pairs.Count(p => !p.MeasuredDisabled && p.Category == Category.Decorative))),
            ("<span class=\"badge b-decorative\">skipped-disabled</span>", Num(r.SkippedDisabled)),
        ], L.Note("exempt = the scenario list declares no minimum for it; skipped-disabled = every recording measured the control as disabled (enabled: false)."));
        Card(sb, L.Note("Coverage"), [
            (L.Note("recordings"), Num(r.Screens.Count)),
            (L.Note("controls seen"), Num(r.Controls)),
            (L.Note("left out: no text, no colour measured"), Num(r.Textless)),
            (L.Note("graded in every recording"), Num(r.Covered)),
            (L.Note("coverage of controls seen"), string.Create(inv, $"{r.CoveragePercent:F1}%")),
            (L.Note("minimum coverage"), string.Create(inv, $"{minCoverage}%")),
        ]);
        Card(sb, L.Note("Gate"), [
            (L.Note("fail on"), H(failOn)),
            (L.Note("normal text"), string.Create(inv, $"{t.NormalText}:1")),
            (L.Note("large text"), string.Create(inv, $"{t.LargeText}:1")),
            (L.Note("fail factor"), string.Create(inv, $"{t.FailFactor}")),
            (L.Note("thresholds"), t.IsDefault ? "WCAG default" : "<strong>NON-DEFAULT</strong>"),
        ], failOn == "warn" ? L.Note("fail on warn: every pair below AA fails the run.")
                            : L.Note("fail on fail: only pairs below the fail line (threshold × fail factor) fail the run."));
        Card(sb, L.Note("Not graded"), Enum.GetValues<MeasuredGap>()
            .Select(g => ($"<code>{MeasuredAudit.Slug(g)}</code>", Num(r.GapsBy.TryGetValue(g, out var n) ? n : 0))).ToList(),
            L.Note("controls, not records: one control missing in two themes for the same reason counts once."));
        if (r.PolicyApplied > 0)
            Card(sb, L.Note("Declared policy"), r.PoliciesBy.OrderBy(e => MeasuredAudit.PolicySlug(e.Key), StringComparer.Ordinal)
                .Select(e => ($"<code>{MeasuredAudit.PolicySlug(e.Key)}</code>", Num(e.Value))).ToList(),
                L.Note("from the version-controlled scenario list: non-text is graded at 3:1, the exempt ones set no minimum."));
        sb.Append("</div>\n</section>\n");
    }

    /// <summary>一行的判定標籤（固定字彙，不經 <see cref="H"/> 也安全）。停用的不是 exempt：那是量到的，不是宣告的。</summary>
    private static string MeasuredVerdict(MeasuredPair pair, Category c) => pair.MeasuredDisabled ? "skipped-disabled" : c switch
    {
        Category.Fail => "fail",
        Category.Warn => "warn",
        Category.Ok => "ok",
        _ => "exempt",
    };

    private static string VerdictBadge(MeasuredPair pair, Category c) => pair.MeasuredDisabled ? "b-decorative" : c switch
    {
        Category.Fail => "b-fail",
        Category.Warn => "b-warn",
        Category.Ok => "b-ok",
        _ => "b-decorative",
    };

    /// <summary>排序用：不合格的先，跳過的最後。</summary>
    private static int Severity(MeasuredPair pair, Category c) => pair.MeasuredDisabled ? 4 : c switch
    {
        Category.Fail => 0,
        Category.Warn => 1,
        Category.Ok => 2,
        _ => 3,
    };

    private static IEnumerable<string> ReadingNotes(MeasuredPair pair, MeasuredReading reading, Lang L)
    {
        // 這一份的判定跟配對的判定不同：配對取的是最差那一側，那一側在別的主題
        if (reading.Category != pair.Category && !pair.MeasuredDisabled)
            yield return L.Note($"pair verdict {MeasuredVerdict(pair, pair.Category)}, from theme {pair.WorstTheme}");
        if (pair.OneThemeOnly) yield return L.Note("one theme only");
        if (pair.MeasuredDisabled) yield return L.Note("measured as disabled (enabled: false)");
        else if (pair.Policy != TextContrast.Required) yield return L.Note($"policy {MeasuredAudit.PolicySlug(pair.Policy)}");
        else if (!pair.SizeMeasured) yield return L.Note("font size not measured: graded at the normal-text threshold");
    }

    private static string SampleText(SampleBox? box) => box is null ? "—" : string.Create(CultureInfo.InvariantCulture,
        $"x {box.X:0.##}, y {box.Y:0.##}, {box.Width:0.##}×{box.Height:0.##}");
}
