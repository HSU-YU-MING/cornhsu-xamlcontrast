namespace XamlContrast.Core.Measured;

/// <summary>
/// 為什麼這個控制項**沒有**評出比值。開放集（同 <see cref="UnresolvedReason"/>）。
///
/// ⚠ 每一種都要有計數器而且一律印出來。這個 repo 的開工慣例寫著：新增任何「這組可以放過」的邏輯
/// 一定要有計數器 + 回歸測試，因為開發期間它產出過八份「看起來很健康但是錯的」報告。
/// 「更乾淨的報告」不是改進 —— 把沒看過的東西藏起來的報告是更糟的報告。
/// </summary>
public enum MeasuredGap
{
    /// <summary>匯出端沒有量顏色這一段。第 1.9 條：整段不在 ≠ 採集失敗，而是「這個產出端不量這個」。</summary>
    NoColourMeasurement,
    /// <summary>背景不是單一顏色（漸層、圖片）—— 沒有一個背景色可以寫。</summary>
    BackgroundNotUniform,
    /// <summary>同一個控制項裡的字講不同的話。格式一個控制項只放一組值，挑一組就是替別人做判斷。</summary>
    RunsDisagree,
    /// <summary>採集失敗。第三種狀態（不是「沒看到」也不是「看到了沒問題」），而且會讓結果不可信。</summary>
    ColourReadFailed,
    /// <summary>只有第 1.4 條那對舊欄位（<c>foreground</c>／<c>background</c>）。
    /// ⚠ 刻意不評分：那對欄位接受帶 alpha 的八位寫法，而且格式裡沒有任何欄位說得出「這個值合成過了沒有」。
    /// 合成兩次跟不合成都會算出一個看起來正常、實際是錯的比值，而「合成過了沒有」必須是必填欄位、不是靠猜
    /// （開工指令 2.1）。要評分請走 <c>colourMeasurement</c>，它有 <c>composited</c>。</summary>
    UncompositedColours,
    /// <summary>字級沒有量到（<c>controls[].text</c> 不在），而兩個門檻對「這一組過不過 gate」的答案**不一樣**。
    ///
    /// ⚠ 判準刻意是「過不過 gate」而不是「等級一不一樣」：WCAG 的大字級豁免只差在門檻（4.5 vs 3.0），
    /// 而等級不同不代表處置不同 —— 預設 gate（warn）底下 fail 與 warn 都會讓 CI 紅，所以
    /// 2.82:1 這種「一般文字算 fail、大字級算 warn」的組照樣評得出來（過不過 gate 兩個門檻都說「不過」）。
    /// 真的分歧的是 3.0~4.5 那一段：大字級合格、一般文字不合格，往哪邊錯都是錯 —— 那一種不猜。
    /// <c>--fail-on fail</c> 底下分歧的範圍會變大（fail 與 warn 的處置不同了），那是對的：門檻的不確定
    /// 在那個 gate 下真的會改變結論。匯出端把 <c>text</c> 那一段一起匯出來就全評得出來了。</summary>
    ThresholdNeedsFontSize,
}

/// <summary>一筆「沒評出比值」的位置：原因、哪一份畫面資料、哪個控制項。</summary>
public sealed record MeasuredGapSite(MeasuredGap Reason, string Screen, string ControlId)
{
    /// <summary>那一份畫面資料的組合（HTML 報告依它分組）。函式庫呼叫端自己建的可以是 null。</summary>
    public Combination? Combination { get; init; }
    /// <summary>取樣框（格式有就有：<c>backgroundNotUniform</c>／<c>runsDisagree</c> 帶、<c>readFailed</c> 不帶）。</summary>
    public SampleBox? Sample { get; init; }
}

/// <summary>
/// 一組配對在**一份**畫面資料裡量到的那一筆（合併前）。<see cref="MeasuredPair"/> 只記最差的那一側，
/// 而「只在某個組合不合格」要看得出來就得留著每一份（HTML 報告依組合分組印它們）。
/// <see cref="Category"/> 用的是配對的門檻（<see cref="MeasuredPair.Need"/>）—— 每一份各自再判一次字級
/// 會讓同一個控制項在兩個組合下用兩個門檻，跟配對本身的結論對不起來。
/// </summary>
public sealed record MeasuredReading(string Screen, Combination Combination, double Ratio, ContrastColors Colors,
    Category Category, SampleBox? Sample);

/// <summary>
/// 一組量到的對比。這裡刻意**不用** <see cref="Finding"/>：那個型別的 <c>File</c>／<c>Line</c> 指的是 XAML 的位置，
/// 而量測資料沒有 XAML 位置 —— 填畫面資料的檔名與行號 0 會讓吃報告的人以為那是原始碼位置（開工指令 3：
/// 不要用假的 File／Line 填實測 finding）。位置在這裡是「哪一份畫面資料的哪一個控制項」。
///
/// <see cref="Category"/> 由 <see cref="Grader.Rank"/> 算，跟靜態入口逐位相同 —— 兩個入口各寫一次那個梯子，
/// 就是遲早會分叉的兩套稽核標準。<see cref="Symmetry"/> 刻意不填：那是封閉集，而 <c>DarkFails</c>／
/// <c>LightFails</c> 假設主題只有深淺兩種，格式的 <c>combination.theme</c> 是自由字串。量到幾個主題記在
/// <see cref="Themes"/>。
/// </summary>
public sealed record MeasuredPair(string ControlId, double Worst, string WorstTheme, ContrastColors Colors,
    double Need, bool SizeMeasured, Category Category, IReadOnlyList<string> Themes, TextContrast Policy)
{
    /// <summary>只量到一個主題。另一個主題下這個控制項長什麼樣，這份資料沒說 ——
    /// 不是「另一個主題也量過而且過了」。</summary>
    public bool OneThemeOnly => Themes.Count < 2;

    /// <summary>
    /// 這個控制項量的時候是停用的（格式第 1.12 條 <c>enabled: false</c>），所以對比**不評**：<see cref="Need"/> 是 0、
    /// <see cref="Category"/> 是 <see cref="Category.Decorative"/>（不設門檻，同三種 exempt），照樣算一組評出來的。
    /// ⚠ 合併過的配對要**每一份**紀錄（連顏色沒讀到的那幾份）都說 <c>false</c> 才是 true：有一份沒寫或寫 <c>true</c>
    /// 就照常評 —— 往嚴格那邊錯。
    /// </summary>
    public bool MeasuredDisabled { get; init; }

    /// <summary>合併前每一份紀錄量到的那一筆（依畫面資料、主題排序）。函式庫呼叫端自己建的可以是空的。</summary>
    public IReadOnlyList<MeasuredReading> Readings { get; init; } = [];
}

/// <summary>讀畫面資料評出來的結果。</summary>
public sealed class MeasuredResult
{
    public required IReadOnlyList<string> Screens { get; init; }
    public required IReadOnlyList<MeasuredPair> Pairs { get; init; }
    public required IReadOnlyList<MeasuredGapSite> GapSites { get; init; }
    public required ToolConfig Config { get; init; }
    /// <summary>這次的 gate 是 warn（預設）還是 fail。字級沒量到時「評得出來」的範圍跟它有關，
    /// 所以結果要記著它 —— 不然讀報告的人看不出同一份資料換個 gate 會多出幾筆未評。</summary>
    public required bool GateWarn { get; init; }
    /// <summary>每一個畫面組合（除了主題以外全部相同的那一組）量到的主題。</summary>
    public required IReadOnlyDictionary<string, IReadOnlyList<string>> ThemesByScreen { get; init; }

    /// <summary>評出比值的控制項數。單位是「一個畫面上的一個控制項」：同一個控制項在幾個主題下量到都合併成一組。</summary>
    public int Graded => Pairs.Count;

    /// <summary>這次看到的控制項數（畫面不含主題 + id，同配對的合併條件；幾個主題都只算一個）。覆蓋率的分母。
    /// 不含 <see cref="Textless"/> 那幾個。</summary>
    public int Controls { get; init; }

    /// <summary>
    /// 沒有字、也沒有量顏色的控制項數（色塊、滑桿、只有圖的按鈕），不進覆蓋率的分母。<b>一律印出來</b>（大於 0 時）。
    ///
    /// <para>「沒有字」的認法：這份紀錄的產出端有量字（至少一個控制項帶 <c>text</c>），而這個控制項沒有 <c>text</c>，
    /// 也沒有 <c>colourMeasurement</c> 與舊的前景／背景欄位。產出端整份都沒量字的話，缺 <c>text</c> 只代表沒量（格式第 1.9 條），
    /// 不能讀成「沒有字」—— 那種照舊算進分母、記成缺口（嚴格那一邊）。</para>
    ///
    /// <para>⚠ 每一份紀錄都要這樣才算：只要有一個主題量到顏色、或帶了 <c>text</c>，它就是一般的控制項，
    /// 這個主題缺的照舊記成 <see cref="MeasuredGap.NoColourMeasurement"/>。情境清單點名的必要控制項不排除。</para>
    ///
    /// <para>ZeroCel 接進打包時回報（2026-12-28）：只有圖的畫面覆蓋率掉到 50% 以下、整份 exit 3。</para>
    /// </summary>
    public int Textless { get; init; }

    /// <summary>
    /// **每一份**有它的紀錄裡都評出比值的控制項數。覆蓋率的分子，跟 <see cref="Controls"/> 同一個單位。
    ///
    /// <para>⚠ 「每一份」是重點，不要放寬成「任何一份」。放寬的話，一份全部量到的主題加一份全部
    /// <c>readFailed</c> 的主題會拿到覆蓋率 100% —— 那個主題整個沒看到，門卻是開的（2026-12-24 資安審查，
    /// 擋在這一版的上一稿）。在某個主題評不出的控制項照樣出配對（標 <see cref="MeasuredPair.OneThemeOnly"/>、
    /// 照樣過 gate），只是不算進「評到了」。</para>
    ///
    /// <para>⚠ 也不要回到 2.5 之前的算法：分子是跨主題合併過的配對、分母加逐份紀錄的缺口 —— 單位混用，
    /// 多量一個**全部量到**的主題覆蓋率反而下降（共用樣本 50.0% → 33.3%、exit 1 變 exit 3）。</para>
    /// </summary>
    public int Covered { get; init; }

    /// <summary>
    /// 沒有在每一份紀錄裡都評出比值的控制項數（<see cref="Controls"/> − <see cref="Covered"/>）。
    /// ⚠ 不是 <see cref="GapSites"/> 的筆數：那份是逐份紀錄記的，給細目用。
    /// </summary>
    public int Gaps => Controls - Covered;

    /// <summary>沒評出比值的原因 → 有這個原因的控制項數（同 <see cref="Gaps"/> 的單位：同一個控制項在兩個主題下同一個原因只算一個）。
    /// 一律印出來。</summary>
    public IReadOnlyDictionary<MeasuredGap, int> GapsBy { get; init; } = new Dictionary<MeasuredGap, int>();

    public int CountOf(Category c) => Pairs.Count(p => p.Category == c);

    /// <summary>情境清單替它宣告了非預設政策的配對數（<c>non-text</c> 或三種 exempt）。
    /// 量到停用而跳過的不算在這裡（算在 <see cref="SkippedDisabled"/>）：那一組不是照政策評的，一組只進一個計數器。</summary>
    public int PolicyApplied => Pairs.Count(p => !p.MeasuredDisabled && p.Policy != TextContrast.Required);

    /// <summary>非預設政策的配對，依宣告的值分組。<b>一律印出來</b> —— 版本控制裡的豁免沒有被看見，
    /// 等於沒有人在 review 的時候會注意到它。</summary>
    public IReadOnlyDictionary<TextContrast, int> PoliciesBy => Pairs
        .Where(p => !p.MeasuredDisabled && p.Policy != TextContrast.Required)
        .GroupBy(p => p.Policy).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>量到停用（<c>enabled: false</c>）而沒評對比的配對數。<b>一律印出來</b>（大於 0 時），同政策那一行的理由：
    /// 看不見的跳過等於沒有人會問「這個控制項真的該是停用的嗎」。</summary>
    public int SkippedDisabled => Pairs.Count(p => p.MeasuredDisabled);

    /// <summary>這一組會不會讓 CI 紅。<c>Decorative</c>（不設門檻）與 <c>Ok</c> 不會。</summary>
    public bool IsGated(Category c) => MeasuredAudit.Gated(c, GateWarn);

    /// <summary>採集失敗的筆數。<b>這不是「沒看到」</b>（第三種狀態），有就讓結果不可信。</summary>
    public int CaptureFailed => GapSites.Count(s => s.Reason == MeasuredGap.ColourReadFailed);

    /// <summary>覆蓋率：評出比值的佔「看到的控制項」的比例（0~1）。跟靜態入口同一個定義與同一道門。</summary>
    public double Coverage => Controls == 0 ? 0 : (double)Covered / Controls;

    /// <summary>覆蓋率百分比，四捨五入到一位（.5 進位）—— 印的與跟下限比的都是這一個值，同靜態入口。</summary>
    public double CoveragePercent => Math.Round(Coverage * 100, 1, MidpointRounding.AwayFromZero);
}

/// <summary>
/// 讀畫面資料評對比（續）。這裡量的是**螢幕上實際畫出來的顏色**，而靜態入口讀的是樣式宣告的顏色 ——
/// 兩者的落差就是這個入口存在的理由：ZeroCel 2026-11-25 回報過一個畫面，這支工具說 757 組全過，
/// 真 App 裡是黑字疊紫底 2.66。工具沒算錯，它是拿一個**畫不上去的顏色**在評分。
/// </summary>
public static class MeasuredAudit
{
    /// <summary>
    /// 跨主題合併的條件**很嚴**：平台、語言、畫面尺寸、情境、控制項狀態、縮放、翻譯模式全部對得上，
    /// 而且是同一個控制項 id，才算同一個東西的兩個主題（<see cref="Combination.WithoutTheme"/>）。
    /// 放寬一點就會把不同情境、不同縮放的量測混成一組，然後說「這個畫面兩個主題都量過了」。
    /// 只量到一個主題時保留那一側的判定並標記 <see cref="MeasuredPair.OneThemeOnly"/> ——
    /// 不要因為只有深色就當作兩個主題都測了。
    /// </summary>
    /// <summary>這個等級會不會讓 CI 紅。gate 是 warn（預設）時 fail 與 warn 都會。</summary>
    /// <summary>非文字（WCAG 1.4.11）的固定門檻。⚠ **不跟 config 的 thresholds 走** ——
    /// 那兩格是文字的門檻，1.4.11 是另一條準則（同靜態入口的 <c>IconFonts</c>）。</summary>
    internal const double NonTextNeed = 3.0;
    internal static bool Gated(Category c, bool gateWarn) =>
        c == Category.Fail || (gateWarn && c == Category.Warn);

    /// <summary>報告裡的政策標籤（主控台與 HTML 同一份，所以放在 Core）。跟上游情境清單綱要裡的值逐字相同 —— 兩邊寫法不一樣的話，
    /// 讀報告的人沒辦法把它貼回清單裡去改。</summary>
    internal static string PolicySlug(TextContrast policy) => policy switch
    {
        TextContrast.NonText => "non-text",
        TextContrast.ExemptInactive => "exempt-inactive",
        TextContrast.ExemptDecorative => "exempt-decorative",
        TextContrast.ExemptLogotype => "exempt-logotype",
        _ => "required",
    };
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


    public static MeasuredResult Run(IReadOnlyList<ScreenRecording> screens, ToolConfig config, bool gateWarn,
        Func<string, TextContrast> policies, IReadOnlyCollection<string>? requiredControls = null)
    {
        var required = new HashSet<string>(requiredControls ?? [], StringComparer.Ordinal);
        var normal = config.Thresholds.NormalText;
        var large = config.Thresholds.LargeText;
        var factor = config.Thresholds.FailFactor;

        var gaps = new List<MeasuredGapSite>();
        // 覆蓋率的單位：一個畫面上的一個控制項（不分主題），同配對的合併條件。
        // 任何一份紀錄裡評不出 = 這個控制項不算評到（見 MeasuredResult.Covered）
        var seen = new HashSet<(ScreenKey Screen, string Id)>();
        var incomplete = new HashSet<(ScreenKey Screen, string Id)>();
        var gapControls = new Dictionary<MeasuredGap, HashSet<(ScreenKey Screen, string Id)>>();
        void Gap(MeasuredGap reason, ScreenRecording screen, string id, SampleBox? sample)
        {
            gaps.Add(new MeasuredGapSite(reason, screen.Path, id) { Combination = screen.Combination, Sample = sample });
            var key = (screen.Combination.WithoutTheme, id);
            incomplete.Add(key);
            if (!gapControls.TryGetValue(reason, out var set)) gapControls[reason] = set = [];
            set.Add(key);
        }
        // 同一個東西在不同主題下量到的那幾組（連同哪一份紀錄，字級不夠判時只記那幾份）
        var byControl = new Dictionary<(ScreenKey Screen, string Id),
            List<(string Theme, double Ratio, ContrastColors Colors, double? FontSize, int? Weight, ScreenRecording Screen,
                SampleBox? Sample)>>();
        // 這個控制項的**每一份**紀錄都說 enabled: false（格式第 1.12 條）。⚠ 看的是每一份，連顏色沒讀到的那幾份也算：
        //   一份說停用、另一份沒寫（= 當成啟用）就照常評 —— 往嚴格那邊錯。只看量到顏色的那幾份的話，
        //   顏色讀不到的那個主題說的「它是啟用的」就被丟掉了。
        var allDisabled = new Dictionary<(ScreenKey Screen, string Id), bool>();

        // 沒有字也沒有顏色的那幾份（見 MeasuredResult.Textless）。先記著：要看完每一份才知道它是不是每一份都這樣
        var textlessSites = new List<(ScreenRecording Screen, string Id)>();
        var notTextless = new HashSet<(ScreenKey Screen, string Id)>();

        foreach (var screen in screens)
        {
            var measuresText = screen.Controls.Any(c => c.FontSizeDip is not null);
            foreach (var control in screen.Controls)
            {
                seen.Add((screen.Combination.WithoutTheme, control.Id));
                var id = (screen.Combination.WithoutTheme, control.Id);
                allDisabled[id] = (!allDisabled.TryGetValue(id, out var before) || before) && control.Enabled == false;
                if (measuresText && control.Colour is null && !control.HasUncompositedColours && control.FontSizeDip is null
                    && !required.Contains(control.Id))
                {
                    textlessSites.Add((screen, control.Id));
                    continue;
                }
                notTextless.Add(id);
                if (control.Colour is null)
                {
                    Gap(control.HasUncompositedColours
                        ? MeasuredGap.UncompositedColours
                        : MeasuredGap.NoColourMeasurement, screen, control.Id, null);
                    continue;
                }
                if (control.Colour.State != ColourState.Measured)
                {
                    Gap(control.Colour.State switch
                    {
                        ColourState.BackgroundNotUniform => MeasuredGap.BackgroundNotUniform,
                        ColourState.RunsDisagree => MeasuredGap.RunsDisagree,
                        _ => MeasuredGap.ColourReadFailed,
                    }, screen, control.Id, control.Colour.Sample);
                    continue;
                }

                var key = (screen.Combination.WithoutTheme, control.Id);
                if (!byControl.TryGetValue(key, out var readings))
                    byControl[key] = readings = [];
                readings.Add((screen.Combination.Theme,
                    Wcag.Contrast(control.Colour.Foreground!, control.Colour.Background!),
                    new ContrastColors(Wcag.Opaque(control.Colour.Foreground!), Wcag.Opaque(control.Colour.Background!)),
                    control.FontSizeDip, control.FontWeight, screen, control.Colour.Sample));
            }
        }

        // 別的主題量到了的：這一份照舊是缺口（不是「沒有字」）
        var textless = new HashSet<(ScreenKey Screen, string Id)>();
        foreach (var (screen, id) in textlessSites)
        {
            var key = (screen.Combination.WithoutTheme, id);
            if (notTextless.Contains(key)) Gap(MeasuredGap.NoColourMeasurement, screen, id, null);
            else textless.Add(key);
        }

        var pairs = new List<MeasuredPair>();
        var graded = new HashSet<(ScreenKey Screen, string Id)>();
        foreach (var (key, readings) in byControl.OrderBy(e => e.Key.Id, StringComparer.Ordinal))
        {
            var worst = readings.OrderBy(r => r.Ratio).ThenBy(r => r.Theme, StringComparer.Ordinal).First();
            var themes = readings.Select(r => r.Theme).Distinct(StringComparer.Ordinal)
                .OrderBy(t => t, StringComparer.Ordinal).ToList();

            // 情境清單宣告的對比政策。⚠ 三種「沒寫」（缺檔、缺控制項、缺欄位）都回 Required，
            //   所以漏掉任何一層都不會放鬆閘門。
            var policy = policies(key.Id);

            // 字級量到了就知道門檻；沒量到就**可能**不知道 —— 只有兩個門檻給出同一個等級時才評得出來。
            var sizeMeasured = worst.FontSize is not null;
            var disabled = allDisabled[key];
            double need;
            Category category;
            if (disabled)
            {
                // 量的時候是停用的（每一份紀錄都說 enabled: false）：WCAG 1.4.3 與 1.4.11 都不要求停用的控制項有對比，
                // 同靜態入口的停用態觸發器（IsEnabled=False）。⚠ 這一支排在政策前面，而且也走掉字級那整段：
                //   non-text 也不評（1.4.11 一樣豁免停用的元件），字級沒量到在這裡也不是不確定。
                //   照樣算一組評出來的（不進 gaps，覆蓋率不因此下降），計數另外記、一律印（SkippedDisabled）。
                need = 0;
                category = Grader.Rank(worst.Ratio, need, factor);
            }
            else if (policy != TextContrast.Required)
            {
                // ⚠ 這一支走掉字級那整段，而且不是圖方便：non-text 的門檻固定 3:1（WCAG 1.4.11，
                //   **不跟 config 的 thresholds 走**，同靜態入口的圖示字型），三種 exempt 根本不設門檻 ——
                //   兩種都跟字級無關，所以「字級沒量到」在這裡**不是**不確定。
                //   不分這一刀的話，一個宣告成 non-text 的圖示會因為沒量到字級而變成
                //   threshold-needs-font-size（一筆未評），而那個「不知道」是假的。
                need = policy == TextContrast.NonText ? NonTextNeed : 0;
                // need 是 0 時 Rank 回 Decorative（不設門檻）—— 那個梯子已經有這一格，不要在這裡再寫一次。
                category = Grader.Rank(worst.Ratio, need, factor);
            }
            else if (sizeMeasured)
            {
                // WPF 的 FontSize 是裝置獨立像素（1/96 吋）不是 point（1/72 吋），換算要 ×0.75 ——
                // 18pt = 24 DIP、14pt = 18.67 DIP。少這一步會把 18 DIP 的字當大字級放過（同 Auditor）。
                var pt = worst.FontSize!.Value * 0.75;
                // 格式的 fontWeight 是 1~1000 的數字（WPF 的 FontWeights.Bold 是 700）。
                // ⚠ SemiBold／DemiBold 是 600，不算粗體 —— 放寬到 600 會漏掉 3.0~4.5 之間真正不合格的文字（同 BoldWeight）。
                var bold = worst.Weight >= 700;
                need = pt >= 18 || (bold && pt >= 14) ? large : normal;
                category = Grader.Rank(worst.Ratio, need, factor);
            }
            else
            {
                // 字級沒量到：兩個門檻各算一次。兩邊對「過不過 gate」同意的話結論就是確定的，
                // 報的是一般文字那個（較嚴）的等級，而且那一行會印「font size not measured」——
                // 不讓任何人把它讀成「字級量過了」。
                var strict = Grader.Rank(worst.Ratio, normal, factor);
                var lenient = Grader.Rank(worst.Ratio, large, factor);
                if (Gated(strict, gateWarn) != Gated(lenient, gateWarn))
                {
                    // 只記有量到顏色的那幾份：顏色本來就讀不到的那份已經以自己的原因記過一筆，不要同一份記兩筆
                    foreach (var reading in readings.DistinctBy(r => r.Screen))
                        Gap(MeasuredGap.ThresholdNeedsFontSize, reading.Screen, key.Id, reading.Sample);
                    continue;
                }
                (need, category) = (normal, strict);
            }

            pairs.Add(new MeasuredPair(key.Id, worst.Ratio, worst.Theme, worst.Colors, need, sizeMeasured, category, themes, policy)
            {
                MeasuredDisabled = disabled,
                Readings = readings
                    .OrderBy(r => r.Screen.Path, StringComparer.Ordinal).ThenBy(r => r.Theme, StringComparer.Ordinal)
                    .Select(r => new MeasuredReading(r.Screen.Path, r.Screen.Combination, r.Ratio, r.Colors,
                        Grader.Rank(r.Ratio, need, factor), r.Sample))
                    .ToList(),
            });
            graded.Add(key);
        }

        return new MeasuredResult
        {
            GateWarn = gateWarn,
            Screens = screens.Select(s => s.Path).ToList(),
            Pairs = pairs,
            Controls = seen.Count - textless.Count,
            Textless = textless.Count,
            Covered = graded.Count(k => !incomplete.Contains(k)),
            GapsBy = gapControls.ToDictionary(e => e.Key, e => e.Value.Count),
            GapSites = gaps.OrderBy(g => g.ControlId, StringComparer.Ordinal).ThenBy(g => g.Screen, StringComparer.Ordinal).ToList(),
            Config = config,
            ThemesByScreen = screens.GroupBy(s => s.Combination.Scenario, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(s => s.Combination.Theme)
                    .Distinct(StringComparer.Ordinal).OrderBy(t => t, StringComparer.Ordinal).ToList(), StringComparer.Ordinal),
        };
    }
}
