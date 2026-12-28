using System.Text.Json;
using System.Text.Json.Nodes;
using XamlContrast.Core;
using XamlContrast.Core.Measured;

namespace XamlContrast.Tests;

/// <summary>
/// 畫面量測入口（--screen）。這裡量的是**螢幕上實際畫出來的顏色**，而靜態入口讀的是樣式宣告的顏色 ——
/// 兩者的落差就是這個入口存在的理由：ZeroCel 2026-11-25 回報過一個畫面，這支工具說 757 組全過，
/// 真 App 裡是黑字疊紫底 2.66。工具沒算錯，它是拿一個畫不上去的顏色在評分。
///
/// 樣本不是這裡捏的：`samples/shared-screens/` 是 XamlAudit 的樣本抄過來的（第 1.7 條說那是格式自己的
/// 回歸資料），`scripts/verify-shared-format.sh` 盯著它們跟上游逐位元組相同。**這些測試真的拿它們跑判定** ——
/// 不是只比位元組，所以格式改了而這支工具沒跟上，這裡會紅。
/// </summary>
public class MeasuredColourTests
{
    private static string SharedDir { get; } = Path.Combine(RepoRoot(), "samples", "shared-screens");

    private static string Sample(string name) => Path.Combine(SharedDir, name + ".json");

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "samples", "shared-screens")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("samples/shared-screens");
    }

    private static JsonObject Read(string name) =>
        JsonNode.Parse(File.ReadAllText(Sample(name)))!.AsObject();

    private static ScreenRecording Load(JsonObject screen, string path = "screen.json")
    {
        using var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(screen.ToJsonString()));
        return ScreenRecording.Read(input, path);
    }

    /// <summary>「清單一條政策都沒宣告」。⚠ 具名，不要在呼叫點寫裸的 <c>_ => TextContrast.Required</c> ——
    /// 這個參數刻意沒有預設值（漏傳就是靜靜關掉政策），所以每個呼叫點都要看得出它傳了什麼。</summary>
    internal static readonly Func<string, TextContrast> NoPolicy = _ => TextContrast.Required;

    /// <summary>只替一個控制項宣告政策，其餘照預設。</summary>
    internal static Func<string, TextContrast> PolicyOn(string id, TextContrast policy) =>
        control => control == id ? policy : TextContrast.Required;

    private static MeasuredResult Audit(JsonObject screen, bool gateWarn = true, ToolConfig? config = null,
        Func<string, TextContrast>? policies = null) =>
        MeasuredAudit.Run([Load(screen)], config ?? new ToolConfig(), gateWarn, policies ?? NoPolicy);

    // ── 格式自己的回歸資料跑出來的判定 ──
    /// <summary>
    /// 每一個共用樣本（現在七個；清單從 <c>expectations.json</c> 的 <c>samples</c> 讀，不寫死），答案一律讀那一格的 <c>text-contrast</c>。
    /// ⚠ 舊版是七個手寫的 InlineData，註解還寫「八個」—— 上游加一個樣本、這裡不會紅（2026-12-24 稽核）。
    ///   現在樣本清單跟著表走，而 <see cref="TheTableNamesEverySampleInTheFolder"/> 盯著「表」跟「資料夾」是同一組。
    ///
    /// 上面那幾條 Fact 把每個樣本判出來的細節釘得很緊，但它們的預期是**我寫的**，表只出現在註解裡 ——
    /// 註解不會紅。這一條反過來：預期從那張表讀出來，所以上游改了表（或改了樣本），這裡就會紅。
    /// 那張表是四支工具共同的答案，誰單方面漂走都要有人知道。
    ///
    /// ⚠ 五個樣本本來沒抄進來（只抄了 expectations、colours-only、colours-measured），理由是
    ///   「沒有東西會拿它們跑判定，抄了只會放著漂」。那個理由在這個入口寫完之後就不成立了：
    ///   `pass`、`violation`、`missing`、`operation-*` 這五個都有文字、**都沒有 colourMeasurement**，
    ///   而「有字、沒量到顏色」要出來的答案正是這支工具最該守住的那一個 —— 不是通過，是沒量到。
    /// </summary>
    public static TheoryData<string> SharedSamples()
    {
        var data = new TheoryData<string>();
        foreach (var name in TableSamples()) data.Add(Path.GetFileNameWithoutExtension(name));
        return data;
    }

    /// <summary><c>expectations.json</c> 的 <c>samples</c> 鍵（檔名，有序）。</summary>
    private static List<string> TableSamples() =>
        Read("expectations")["samples"]!.AsObject().Select(e => e.Key).Order(StringComparer.Ordinal).ToList();

    [Fact] // 資料夾裡每一份畫面資料（情境清單與期望指紋以外的 .json）表上都要有一格，表上的每一格也都要有檔。
           // 少一邊的話，上面那條 Theory 會靜靜少跑一個樣本
    public void TheTableNamesEverySampleInTheFolder()
    {
        var files = Directory.EnumerateFiles(SharedDir, "*.json").Select(Path.GetFileName)
            .Where(n => n is not ("expectations.json" or "expected-fingerprint.json"))
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(files, TableSamples());
        Assert.True(files.Count >= 7, $"只有 {files.Count} 個樣本 —— 資料夾對嗎？");
    }

    [Theory]
    [MemberData(nameof(SharedSamples))]
    public void EverySharedSampleMatchesTheTablesTextContrastVerdict(string sample)
    {
        var want = Read("expectations")["samples"]![sample + ".json"]!["text-contrast"]!.GetValue<string>();
        var result = Audit(Read(sample));

        switch (want)
        {
            case "pass":
                Assert.True(result.Graded > 0, $"{sample}：表說通過，但一組都沒評到 —— 那是沒量到，不是通過");
                Assert.Equal(0, result.CountOf(Category.Fail));
                break;
            case "rule-violation":
                Assert.True(result.CountOf(Category.Fail) > 0, $"{sample}：表說有違規，工具沒報");
                break;
            case "missing-measurement":
                Assert.Equal(0, result.Graded);
                break;
            default:
                Assert.Fail($"{sample} 的 text-contrast 寫了這支工具不認得的預期：{want}");
                break;
        }
    }

    /// <summary>
    /// `colours-measured.json`（第 1.10 條的樣本）：四個控制項，一組過、一組不合格、兩組讀不到。
    /// XamlAudit 的 `samples/screens/expectations.json` 說這個樣本對 `text-contrast` 的預期是
    /// **rule-violation** —— 這條測試就是那句話對這支工具成立的證據。
    /// </summary>
    [Fact]
    public void TheMeasuredSampleHasOneRealViolation()
    {
        var result = Audit(Read("colours-measured"));

        Assert.Equal(2, result.Graded);
        Assert.Equal(1, result.CountOf(Category.Fail));
        Assert.Equal(1, result.CountOf(Category.Ok));

        var bad = Assert.Single(result.Pairs, p => p.Category == Category.Fail);
        Assert.Equal("cancel", bad.ControlId);
        Assert.Equal("#9A9A9A", bad.Colors.Fg);
        Assert.Equal("#FFFFFF", bad.Colors.Bg);
        // 比值是 Wcag.Contrast 算的（四捨五入到小數兩位），跟靜態入口逐位相同
        Assert.Equal(Wcag.Contrast("#9A9A9A", "#FFFFFF"), bad.Worst);
        Assert.True(bad.Worst < 4.5);

        Assert.Equal("light", bad.WorstTheme);
        Assert.True(bad.OneThemeOnly, "一份畫面資料只有一個主題：不能當成兩個主題都量過了");
        Assert.False(bad.SizeMeasured, "這個樣本沒有 controls[].text，所以字級沒量到");
    }

    /// <summary>
    /// 讀不到的兩種各記自己的原因、各有計數器，而且**不會變成通過**。
    /// 「更乾淨的報告」不是改進 —— 把沒看過的東西藏起來的報告是更糟的報告。
    /// </summary>
    [Fact]
    public void WhatCouldNotBeMeasuredIsCountedByReason()
    {
        var result = Audit(Read("colours-measured"));

        Assert.Equal(2, result.Gaps);
        Assert.Equal(new Dictionary<MeasuredGap, int>
        {
            [MeasuredGap.BackgroundNotUniform] = 1,
            [MeasuredGap.ColourReadFailed] = 1,
        }, result.GapsBy);
        Assert.Equal("hero", Assert.Single(result.GapSites, s => s.Reason == MeasuredGap.BackgroundNotUniform).ControlId);
        Assert.Equal("legend", Assert.Single(result.GapSites, s => s.Reason == MeasuredGap.ColourReadFailed).ControlId);

        // 評出比值的 2 組佔看到的 4 個控制項
        Assert.Equal(50.0, result.CoveragePercent);
    }

    /// <summary>
    /// `colours-only.json` 用的是第 1.4 條那對舊欄位（`foreground`／`background`）。
    /// **刻意一組都不評**：那對欄位接受帶 alpha 的八位寫法，而格式裡沒有任何欄位說得出
    /// 「這個值合成過了沒有」。合成兩次跟不合成都會算出一個看起來正常、實際是錯的比值，
    /// 而「合成過了沒有」必須是必填欄位、不是靠猜（開工指令 2.1）。`colourMeasurement` 有
    /// `composited`，所以走那一段才評。
    ///
    /// ⚠ 這跟 XamlAudit 的 `expectations.json` 原本寫的 `text-contrast: pass` 不一樣 ——
    /// 那張表是格式 1.4 時代寫的，那時還沒有帶旗標的那一段。改的是那張表（本輪一起改成
    /// `missing-measurement`），不是這條規則：拿一個不知道合成過沒有的值算出比值再說「通過」，
    /// 正是這支工具唯一不能做的事。
    /// </summary>
    [Fact]
    public void TheOldColourFieldsAreNeverGraded()
    {
        var result = Audit(Read("colours-only"));

        Assert.Equal(0, result.Graded);
        Assert.Empty(result.Pairs);
        Assert.Equal(2, result.Gaps);
        Assert.All(result.GapSites, s => Assert.Equal(MeasuredGap.UncompositedColours, s.Reason));
        Assert.Equal(0.0, result.CoveragePercent);
    }

    // ── 門檻：字級沒量到的時候能不能評 ──

    /// <summary>
    /// 字級沒量到時，判準是「兩個門檻對**過不過 gate** 是不是同一個答案」，不是「等級一不一樣」。
    /// 2.81:1 在一般文字是 fail、在大字級是 warn，而預設 gate（warn）底下兩者都讓 CI 紅 ——
    /// 結論是確定的，所以評得出來。
    /// </summary>
    [Fact]
    public void AnUnmeasuredFontSizeStillGradesWhenBothThresholdsGateTheSameWay()
    {
        var warn = Audit(Read("colours-measured"));
        Assert.Contains(warn.Pairs, p => p.ControlId == "cancel" && p.Category == Category.Fail);
        Assert.DoesNotContain(warn.GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize);

        // --fail-on fail 底下 fail 與 warn 的處置不同了，所以同一組變成「門檻會改變結論」→ 不評
        var strict = Audit(Read("colours-measured"), gateWarn: false);
        Assert.DoesNotContain(strict.Pairs, p => p.ControlId == "cancel");
        Assert.Equal("cancel", Assert.Single(strict.GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize).ControlId);
    }

    /// <summary>
    /// 3.0~4.5 那一段是真的分歧：大字級合格、一般文字不合格。往哪邊錯都是錯，所以不猜 ——
    /// 連預設 gate 底下也不評。
    /// </summary>
    [Fact]
    public void TheBandBetweenTheTwoThresholdsIsNeverGuessed()
    {
        var screen = Read("colours-measured");
        // #767676 疊白底 ≈ 4.54 落在 4.5 以上（過）；#8A8A8A ≈ 3.4 落在兩個門檻之間
        Colour(screen, "cancel", "#8A8A8A", "#FFFFFF");
        Assert.InRange(Wcag.Contrast("#8A8A8A", "#FFFFFF"), 3.0, 4.5);

        var result = Audit(screen);
        Assert.DoesNotContain(result.Pairs, p => p.ControlId == "cancel");
        Assert.Equal("cancel", Assert.Single(result.GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize).ControlId);
    }

    /// <summary>
    /// 字級量到了就知道門檻。WPF 的 FontSize 是裝置獨立像素（1/96 吋）不是 point（1/72 吋），
    /// 換算要 ×0.75：18pt = 24 DIP。少這一步會把 18 DIP 的字當大字級放過（同 Auditor 的三處）。
    /// </summary>
    [Theory]
    [InlineData(24.0, 400, 3.0)]   // 18pt，大字級
    [InlineData(18.0, 400, 4.5)]   // 13.5pt，不是大字級 —— 少了 ×0.75 這一格會變成 3.0
    [InlineData(18.67, 700, 3.0)]  // 14pt 粗體，大字級
    [InlineData(18.67, 600, 4.5)]  // SemiBold 是 600，不算粗體
    public void AMeasuredFontSizePicksTheThreshold(double sizeDip, int weight, double expectedNeed)
    {
        var screen = Read("colours-measured");
        Text(screen, "cancel", sizeDip, weight);

        var pair = Assert.Single(Audit(screen).Pairs, p => p.ControlId == "cancel");
        Assert.True(pair.SizeMeasured);
        Assert.Equal(expectedNeed, pair.Need);
    }

    // ── 跨主題合併 ──

    /// <summary>
    /// 合併的條件**很嚴**：主題以外全部對得上才算同一個東西的兩個主題，而且取最差的那一側。
    /// 放寬一點就會把不同情境、不同縮放的量測混成一組，然後說「這個畫面兩個主題都量過了」。
    /// </summary>
    [Fact]
    public void TwoThemesOfTheSameScreenMergeAndTakeTheWorstSide()
    {
        var light = Read("colours-measured");
        var dark = Read("colours-measured");
        dark["combination"]!["theme"] = "dark";
        Colour(dark, "save", "#444444", "#000000");   // 深色那側差得多

        var result = MeasuredAudit.Run([Load(light, "light.json"), Load(dark, "dark.json")], new ToolConfig(), true, NoPolicy);

        var save = Assert.Single(result.Pairs, p => p.ControlId == "save");
        Assert.Equal(["dark", "light"], save.Themes);
        Assert.False(save.OneThemeOnly);
        Assert.Equal("dark", save.WorstTheme);
        Assert.Equal(Wcag.Contrast("#444444", "#000000"), save.Worst);
    }

    /// <summary>情境不同就不是同一個畫面的兩個主題 —— 各自保留單側判定並標記覆蓋不完整。</summary>
    [Fact]
    public void ADifferentScenarioNeverMergesAcrossThemes()
    {
        var light = Read("colours-measured");
        var other = Read("colours-measured");
        other["combination"]!["theme"] = "dark";
        other["combination"]!["scenario"] = "settings";

        var result = MeasuredAudit.Run([Load(light, "a.json"), Load(other, "b.json")], new ToolConfig(), true, NoPolicy);

        Assert.Equal(2, result.Pairs.Count(p => p.ControlId == "save"));
        Assert.All(result.Pairs, p => Assert.True(p.OneThemeOnly));
    }

    // ── 指紋與輸入檔錯誤 ──

    /// <summary>指紋逐位元組比，但比的是正規化之後的 JSON —— 只是排版不同不算不一樣。</summary>
    [Fact]
    public void TheFingerprintIgnoresFormattingButNotValues()
    {
        var screen = Read("colours-measured");
        var same = JsonNode.Parse(JsonSerializer.Serialize(screen["fingerprint"],
            new JsonSerializerOptions { WriteIndented = true }))!;
        using var pretty = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(same.ToJsonString()));
        Assert.True(Load(screen).Fingerprint.Matches(ScreenRecording.ReadFingerprint(pretty)));

        screen["fingerprint"]!["appCommit"] = new string('b', 40);
        using var changed = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(screen["fingerprint"]!.ToJsonString()));
        Assert.False(Load(Read("colours-measured")).Fingerprint.Matches(ScreenRecording.ReadFingerprint(changed)));
    }

    /// <summary>
    /// README 的示範與 CI 那一步餵的是 repo 裡那份指紋檔。它不是從上游抄來的（上游的
    /// `samples/screens/` 沒有這個檔），所以沒有漂移把關盯著它 —— 它跟樣本對不上的時候，
    /// 示範會變成「指紋不符、exit 3」，而那看起來像工具壞了。
    /// </summary>
    [Theory]
    [InlineData("colours-measured")]
    [InlineData("colours-only")]
    public void TheCommittedFingerprintMatchesTheSamples(string sample)
    {
        using var file = File.OpenRead(Sample("expected-fingerprint"));
        Assert.True(Load(Read(sample)).Fingerprint.Matches(ScreenRecording.ReadFingerprint(file)));
    }

    /// <summary>
    /// 格式驗證真的跑在這條路上：已知欄位不合法就是輸入檔錯誤，不是「有違規」。
    /// ⚠ 這條同時是「驗證器讀得到內嵌的那份綱要」的證據 —— 讀不到的話下面每一格都會通過。
    /// </summary>
    [Theory]
    [InlineData("screenFormatVersion", 2)]
    [InlineData("runId", "")]
    public void InvalidKnownFieldsAreAnInputError(string field, object value)
    {
        var screen = Read("colours-measured");
        screen[field] = JsonValue.Create(value);
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    /// <summary>
    /// 一個控制項至少要有一段量測（格式用 control 的 anyOf 擋，第 1.9 條）。
    /// 這條測試是那個關鍵字真的被讀到的證據。
    /// </summary>
    [Fact]
    public void AControlWithNoMeasurementAtAllIsAnInputError()
    {
        var screen = Read("colours-measured");
        screen["controls"]![0]!.AsObject().Remove("colourMeasurement");
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    /// <summary>量到的那一段必須帶著「合成過了」與「背景來自隱去文字的那一張」兩個旗標（格式的 const）。
    /// 少任何一個就不是這一段 —— 擋在格式，不是靠讀取端自律。</summary>
    [Theory]
    [InlineData("composited")]
    [InlineData("backgroundFromTextHiddenCapture")]
    public void AMeasuredColourMustCarryItsFlags(string flag)
    {
        var screen = Read("colours-measured");
        screen["controls"]![0]!["colourMeasurement"]!.AsObject().Remove(flag);
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    /// <summary>讀不到的那三種狀態**不准**帶顏色值（格式用 oneOf 的 false 擋）。
    /// 帶了就是半套資料，而半套資料最後會變成一個編出來的比值。</summary>
    [Fact]
    public void AnUnreadColourMustNotCarryValues()
    {
        var screen = Read("colours-measured");
        var hero = screen["controls"]!.AsArray().Single(c => (string?)c!["id"] == "hero")!["colourMeasurement"]!.AsObject();
        Assert.Equal("backgroundNotUniform", (string?)hero["state"]);
        hero["foreground"] = "#202020";
        hero["background"] = "#FFFFFF";
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    // ── 門檻設定與靜態入口共用 ──

    /// <summary>
    /// 門檻走 config，跟靜態入口同一組值、同一個梯子（`Grader.Rank`）。兩個入口各寫一次那個梯子，
    /// 就是遲早會分叉的兩套稽核標準。
    /// </summary>
    [Fact]
    public void TheThresholdsComeFromTheSameConfigAsTheStaticEntry()
    {
        var screen = Read("colours-measured");
        Text(screen, "save", 14.0, 400);
        Colour(screen, "save", "#777777", "#FFFFFF");   // ≈ 4.48，預設 4.5 不過

        Assert.Equal(Category.Warn, Assert.Single(Audit(screen).Pairs, p => p.ControlId == "save").Category);

        var relaxed = new ToolConfig { Thresholds = new ToolConfig.ThresholdSection { NormalText = 4.0 } };
        Assert.Equal(Category.Ok, Assert.Single(Audit(screen, config: relaxed).Pairs, p => p.ControlId == "save").Category);
    }


    // ── 情境清單宣告的對比政策（controls[id].textContrast，1.14）──

    /// <summary>
    /// <c>non-text</c> 的門檻固定 3:1（WCAG 1.4.11），**不跟 config 的 thresholds 走** ——
    /// 那兩格是**文字**的門檻，1.4.11 是另一條準則（同靜態入口的圖示字型）。
    ///
    /// ⚠ **不要歸成 decorative。** 非文字也有門檻，歸成不設門檻的話 1.2:1 的圖示會整個消失 ——
    /// 靜態入口的 <c>NeedFor</c> 踩過這一格（CLAUDE.md 的圖示字型那一條）。
    /// </summary>
    [Fact]
    public void NonTextGetsTheFixedThreeToOne()
    {
        var screen = Read("colours-measured");
        Colour(screen, "save", "#949494", "#FFFFFF");   // ≈ 3.03，過 3:1、不過 4.5
        Assert.InRange(Wcag.Contrast("#949494", "#FFFFFF"), 3.0, 4.5);
        // ⚠ 字級要量到，文字那一側才是確定的：3.03 落在兩個文字門檻之間，沒量到字級的話它根本不評
        //    （threshold-needs-font-size），那就比不出「門檻是哪一個」這件事。
        Text(screen, "save", 16.0, 400);   // 12pt，不是大字級 → 門檻 4.5

        var plain = Assert.Single(Audit(screen).Pairs, p => p.ControlId == "save");
        Assert.Equal(4.5, plain.Need);
        Assert.Equal(Category.Warn, plain.Category);           // 3.03 ÷ 4.5 高於 failFactor 0.67，所以是 warn
        Assert.True(Audit(screen).IsGated(plain.Category));    // 預設 gate 底下照樣擋

        var declared = Assert.Single(
            Audit(screen, policies: PolicyOn("save", TextContrast.NonText)).Pairs, p => p.ControlId == "save");
        Assert.Equal(3.0, declared.Need);
        Assert.Equal(Category.Ok, declared.Category);
        Assert.Equal(TextContrast.NonText, declared.Policy);
    }

    /// <summary>
    /// ⚠ <c>non-text</c> 的門檻**不會**被 config 的 thresholds 改掉。把它接成「照 config 的大字級門檻」
    /// 看起來很合理（3.0 剛好是預設值），但那會讓調過門檻的專案裡的圖示跟著漂 ——
    /// 1.4.11 的 3:1 不是 config 的事。
    /// </summary>
    [Fact]
    public void ConfigThresholdsDoNotMoveTheNonTextThreshold()
    {
        var screen = Read("colours-measured");
        Colour(screen, "save", "#949494", "#FFFFFF");   // ≈ 3.03
        var strict = new ToolConfig { Thresholds = new ToolConfig.ThresholdSection { NormalText = 7.0, LargeText = 4.5 } };

        var pair = Assert.Single(
            Audit(screen, config: strict, policies: PolicyOn("save", TextContrast.NonText)).Pairs,
            p => p.ControlId == "save");
        Assert.Equal(3.0, pair.Need);           // 不是 4.5（config 的大字級），也不是 7.0
        Assert.Equal(Category.Ok, pair.Category);
    }

    /// <summary>三種 exempt 都不設門檻（<c>need</c> 0 → <see cref="Category.Decorative"/>），所以不擋 CI。</summary>
    [Theory]
    [InlineData(TextContrast.ExemptInactive)]
    [InlineData(TextContrast.ExemptDecorative)]
    [InlineData(TextContrast.ExemptLogotype)]
    public void AnExemptControlSetsNoThreshold(TextContrast policy)
    {
        var screen = Read("colours-measured");
        Colour(screen, "save", "#FEFEFE", "#FFFFFF");   // ≈ 1.01，慘到不能再慘

        var pair = Assert.Single(Audit(screen, policies: PolicyOn("save", policy)).Pairs, p => p.ControlId == "save");
        Assert.Equal(0, pair.Need);
        Assert.Equal(Category.Decorative, pair.Category);
        Assert.Equal(policy, pair.Policy);
        Assert.False(Audit(screen, policies: PolicyOn("save", policy)).IsGated(Category.Decorative));
    }

    /// <summary>
    /// ⚠ **豁免掉的配對照樣算一組評出來的，而且一律印得出來。**
    ///
    /// 「把它當成沒評出來」兩個方向都錯：進 gaps 會讓覆蓋率下降，而那會讓一個把東西宣告成豁免的
    /// 專案看起來像量測變差了；整筆丟掉則是把版本控制裡的豁免藏起來 —— 而 PR review 是這整件事
    /// **唯一的執行機制**，看不見的豁免等於沒有人在 review 的時候會注意到它。
    /// </summary>
    [Fact]
    public void AnExemptPairIsStillCountedAndVisible()
    {
        var screen = Read("colours-measured");
        Colour(screen, "save", "#FEFEFE", "#FFFFFF");

        var before = Audit(screen);
        var after = Audit(screen, policies: PolicyOn("save", TextContrast.ExemptLogotype));

        Assert.Equal(before.Graded, after.Graded);          // 沒有變成「沒評出來」
        Assert.Equal(before.Gaps, after.Gaps);
        Assert.Equal(before.CoveragePercent, after.CoveragePercent);
        Assert.Equal(1, after.PolicyApplied);
        Assert.Equal(1, after.PoliciesBy[TextContrast.ExemptLogotype]);
    }

    /// <summary>
    /// ⚠ **宣告了政策的控制項，「字級沒量到」不再是不確定** —— 而這是這一版最容易寫錯的一格。
    ///
    /// <c>non-text</c> 的門檻固定、三種 exempt 根本沒門檻，兩種都跟字級無關。不分這一刀的話，
    /// 一個宣告成 <c>non-text</c> 的圖示會因為沒量到字級而變成 <c>threshold-needs-font-size</c>
    /// （一筆未評）—— 而那個「不知道」是**假的**：兩個文字門檻在那一筆上根本不適用。
    /// </summary>
    [Fact]
    public void ADeclaredPolicyNeedsNoFontSize()
    {
        var screen = Read("colours-measured");
        Colour(screen, "cancel", "#8A8A8A", "#FFFFFF");   // ≈ 3.4，落在兩個文字門檻之間
        Assert.InRange(Wcag.Contrast("#8A8A8A", "#FFFFFF"), 3.0, 4.5);

        // 沒有政策：兩個門檻給出不同的 gate 答案 → 不評（上一條測試釘住的那個行為）
        Assert.Equal("cancel",
            Assert.Single(Audit(screen).GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize).ControlId);

        // 宣告成 non-text：3.4 過 3:1，字級完全不影響這個結論
        var nonText = Audit(screen, policies: PolicyOn("cancel", TextContrast.NonText));
        Assert.DoesNotContain(nonText.GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize);
        Assert.Equal(Category.Ok, Assert.Single(nonText.Pairs, p => p.ControlId == "cancel").Category);

        // 宣告成 exempt：同理
        var exempt = Audit(screen, policies: PolicyOn("cancel", TextContrast.ExemptInactive));
        Assert.DoesNotContain(exempt.GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize);
        Assert.Equal(Category.Decorative, Assert.Single(exempt.Pairs, p => p.ControlId == "cancel").Category);
    }

    /// <summary>政策只套在它指名的那個控制項上，別的控制項一個位元都不變。</summary>
    [Fact]
    public void APolicyTouchesOnlyTheControlItNames()
    {
        var screen = Read("colours-measured");
        var before = Audit(screen);
        var after = Audit(screen, policies: PolicyOn("save", TextContrast.ExemptDecorative));

        // ⚠ 逐欄比，不要用 record 的 == ：Themes 是 List<string>，record 的相等性對它走**參考**比較，
        //    所以兩次跑出來的配對永遠不相等 —— 那個 Assert 會紅得讓人以為行為真的變了（第一版就是這樣）。
        foreach (var pair in before.Pairs.Where(p => p.ControlId != "save"))
        {
            var same = Assert.Single(after.Pairs, p => p.ControlId == pair.ControlId);
            Assert.Equal(TextContrast.Required, same.Policy);
            Assert.Equal(pair.Worst, same.Worst);
            Assert.Equal(pair.Need, same.Need);
            Assert.Equal(pair.Category, same.Category);
            Assert.Equal(pair.SizeMeasured, same.SizeMeasured);
            Assert.Equal(pair.WorstTheme, same.WorstTheme);
            Assert.Equal(pair.Colors, same.Colors);
            Assert.Equal(pair.Themes, same.Themes);
        }
        Assert.Equal(before.Gaps, after.Gaps);
        Assert.Equal(before.Graded, after.Graded);
    }

    // ── 量到停用（格式第 1.12 條的 enabled）──

    /// <summary>
    /// 量的時候控制項是停用的（<c>enabled: false</c>）→ 對比不評（WCAG 1.4.3 不要求停用的控制項有對比），
    /// 而且**照樣算一組評出來的、另外計數**：同三種 exempt 的理由 —— 進 gaps 會讓覆蓋率下降，整筆丟掉則是把
    /// 「這個控制項被跳過了」藏起來。樣本的 cancel 是 2.81:1，本來是確定的 fail。
    /// </summary>
    [Fact]
    public void AControlMeasuredAsDisabledIsSkippedAndCounted()
    {
        var screen = Read("colours-measured");
        var before = Audit(screen);
        Assert.Equal(Category.Fail, Assert.Single(before.Pairs, p => p.ControlId == "cancel").Category);

        Enabled(screen, "cancel", false);
        var after = Audit(screen);

        var cancel = Assert.Single(after.Pairs, p => p.ControlId == "cancel");
        Assert.True(cancel.MeasuredDisabled);
        Assert.Equal(0, cancel.Need);
        Assert.Equal(Category.Decorative, cancel.Category);
        Assert.Equal(0, after.CountOf(Category.Fail));
        Assert.Equal(1, after.SkippedDisabled);
        // 不是政策：那一行數的是版本控制裡宣告的，這一行數的是匯出端量到的，一組只進一個計數器
        Assert.Equal(0, after.PolicyApplied);
        Assert.Equal(before.Graded, after.Graded);          // 沒有變成「沒評出來」
        Assert.Equal(before.Gaps, after.Gaps);
        Assert.Equal(before.CoveragePercent, after.CoveragePercent);
        // 字級沒量到在這裡也不是不確定（同宣告了政策的控制項）
        Assert.DoesNotContain(after.GapSites, s => s.Reason == MeasuredGap.ThresholdNeedsFontSize);
    }

    /// <summary>沒寫（匯出端沒讀這一格）與寫 <c>true</c> 都照常評 —— 缺的時候當成啟用，嚴格那一邊。</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void AnEnabledOrUnreadControlIsGraded(bool? enabled)
    {
        var screen = Read("colours-measured");
        if (enabled is { } value) Enabled(screen, "cancel", value);

        var result = Audit(screen);
        var cancel = Assert.Single(result.Pairs, p => p.ControlId == "cancel");
        Assert.False(cancel.MeasuredDisabled);
        Assert.Equal(Category.Fail, cancel.Category);
        Assert.Equal(0, result.SkippedDisabled);
    }

    /// <summary>
    /// 跨主題合併的那一組，要**每一份**紀錄都說 <c>false</c> 才跳過。一份說停用、另一份沒寫 → 照常評；
    /// 連顏色沒讀到的那一份說的也算（它沒寫 = 當成啟用），只看量到顏色的那幾份的話，那句話就被丟掉了。
    /// </summary>
    [Fact]
    public void MergedThemesAreSkippedOnlyWhenEveryRecordSaysDisabled()
    {
        var light = Read("colours-measured");
        Enabled(light, "cancel", false);

        // 另一個主題沒寫 enabled → 照常評，而且是確定的 fail
        var dark = Read("colours-measured");
        dark["combination"]!["theme"] = "dark";
        var mixed = MeasuredAudit.Run([Load(light, "light.json"), Load(dark, "dark.json")], new ToolConfig(), true, NoPolicy);
        var cancel = Assert.Single(mixed.Pairs, p => p.ControlId == "cancel");
        Assert.False(cancel.MeasuredDisabled);
        Assert.Equal(Category.Fail, cancel.Category);
        Assert.Equal(0, mixed.SkippedDisabled);

        // 另一個主題顏色讀不到、也沒寫 enabled → 照樣評（量到的那一份），不因為「量到顏色的每一份都說停用」就跳過
        var unread = Read("colours-measured");
        unread["combination"]!["theme"] = "dark";
        Control(unread, "cancel")["colourMeasurement"] = new JsonObject { ["state"] = "readFailed" };
        var partly = MeasuredAudit.Run([Load(light, "light.json"), Load(unread, "dark.json")], new ToolConfig(), true, NoPolicy);
        Assert.Equal(Category.Fail, Assert.Single(partly.Pairs, p => p.ControlId == "cancel").Category);
        Assert.Equal(0, partly.SkippedDisabled);

        // 兩個主題都說停用 → 跳過，只算一組
        Enabled(dark, "cancel", false);
        var both = MeasuredAudit.Run([Load(light, "light.json"), Load(dark, "dark.json")], new ToolConfig(), true, NoPolicy);
        Assert.True(Assert.Single(both.Pairs, p => p.ControlId == "cancel").MeasuredDisabled);
        Assert.Equal(1, both.SkippedDisabled);
    }

    /// <summary><c>enabled</c> 不是布林 = 輸入檔錯誤（綱要的 <c>type: boolean</c> 真的被讀到的證據）。</summary>
    [Theory]
    [InlineData("no")]
    [InlineData(0)]
    public void AnEnabledThatIsNotABooleanIsAnInputError(object value)
    {
        var screen = Read("colours-measured");
        Control(screen, "cancel")["enabled"] = JsonValue.Create(value);
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    /// <summary>光有 <c>enabled</c> 不算一段量測（格式的 anyOf 不收它）：它自己沒給任何工具東西可判。</summary>
    [Fact]
    public void EnabledAloneIsNotAMeasurement()
    {
        var screen = Read("colours-measured");
        var cancel = Control(screen, "cancel");
        cancel.Remove("colourMeasurement");
        cancel["enabled"] = false;
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    /// <summary>格式第 1.12 條：平台多一個 <c>linux</c>。認得的照收，不認得的照舊是輸入錯誤。</summary>
    [Fact]
    public void LinuxIsAPlatform()
    {
        var screen = Read("colours-measured");
        screen["combination"]!["platform"] = "linux";
        Assert.Equal("linux", Load(screen).Combination.Platform);
        screen["combination"]!["platform"] = "android";
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }

    /// <summary>HTML 報告要的每一份量測：合併前的每一筆（哪一份、哪個組合、取樣框），以及沒評出那一筆的組合與取樣框。</summary>
    [Fact]
    public void EveryReadingKeepsItsRecordingAndSample()
    {
        var light = Read("colours-measured");
        var dark = Read("colours-measured");
        dark["combination"]!["theme"] = "dark";
        Colour(dark, "save", "#444444", "#000000");
        var result = MeasuredAudit.Run([Load(light, "light.json"), Load(dark, "dark.json")], new ToolConfig(), true, NoPolicy);

        var save = Assert.Single(result.Pairs, p => p.ControlId == "save");
        Assert.Equal(["dark.json", "light.json"], save.Readings.Select(r => r.Screen));
        var darkReading = save.Readings[0];
        Assert.Equal("dark", darkReading.Combination.Theme);
        Assert.Equal(Category.Fail, darkReading.Category);
        Assert.Equal(Category.Ok, save.Readings[1].Category);   // 「只在深色不合格」看得出來
        Assert.Equal(new SampleBox(412, 286, 34, 15), darkReading.Sample);

        var hero = Assert.Single(result.GapSites, g => g.ControlId == "hero" && g.Screen == "light.json");
        Assert.Equal("light", hero.Combination!.Theme);
        Assert.Equal(new SampleBox(24, 40, 300, 28), hero.Sample);
        Assert.Null(Assert.Single(result.GapSites, g => g.ControlId == "legend" && g.Screen == "light.json").Sample);
    }

    /// <summary>
    /// 沒有字、也沒有量顏色的控制項（色塊、滑桿）不進覆蓋率的分母，另外數（ZeroCel 接進打包時回報，2026-12-28：
    /// 只有圖的畫面覆蓋率掉到 50% 以下、整份 exit 3）。「沒有字」只在產出端有量字的時候才認得出來；
    /// 必要控制項、別的主題量到顏色的，照舊算進分母（嚴格那一邊）。
    /// </summary>
    [Fact]
    public void AControlWithNoTextAndNoColourIsLeftOutOfCoverageAndCounted()
    {
        JsonObject Screen()
        {
            var screen = Read("colours-measured");
            Text(screen, "save", 14, 400);
            screen["controls"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "swatch",
                ["accessibility"] = new JsonObject { ["state"] = "observed", ["name"] = "Red", ["role"] = "button" },
            });
            return screen;
        }

        var before = Audit(Read("colours-measured"));
        var result = Audit(Screen());
        Assert.Equal(1, result.Textless);
        Assert.Equal(before.Controls, result.Controls);
        Assert.Equal(before.Covered, result.Covered);
        Assert.DoesNotContain(result.GapSites, g => g.ControlId == "swatch");

        // 產出端整份都沒量字：缺 text 只代表沒量，不能讀成「沒有字」
        var noText = Screen();
        Control(noText, "save").Remove("text");
        var strict = Audit(noText);
        Assert.Equal(0, strict.Textless);
        Assert.Equal(before.Controls + 1, strict.Controls);
        Assert.Contains(strict.GapSites, g => g.ControlId == "swatch" && g.Reason == MeasuredGap.NoColourMeasurement);

        // 情境清單點名的必要控制項不排除
        var required = MeasuredAudit.Run([Load(Screen())], new ToolConfig(), true, NoPolicy, ["swatch"]);
        Assert.Equal(0, required.Textless);
        Assert.Contains(required.GapSites, g => g.ControlId == "swatch");

        // 另一個主題量到顏色：它是一般的控制項，這個主題缺的照舊是缺口
        var dark = Screen();
        dark["combination"]!["theme"] = "dark";
        var swatch = Control(dark, "swatch");
        swatch["colourMeasurement"] = Control(dark, "save")["colourMeasurement"]!.DeepClone();
        var both = MeasuredAudit.Run([Load(Screen(), "light.json"), Load(dark, "dark.json")], new ToolConfig(), true, NoPolicy);
        Assert.Equal(0, both.Textless);
        Assert.Contains(both.GapSites, g => g.ControlId == "swatch" && g.Screen == "light.json");
    }

    private static JsonObject Control(JsonObject screen, string id) =>
        screen["controls"]!.AsArray().Single(c => (string?)c!["id"] == id)!.AsObject();

    private static void Enabled(JsonObject screen, string id, bool enabled) => Control(screen, id)["enabled"] = enabled;

    private static void Colour(JsonObject screen, string id, string fg, string bg)
    {
        var ink = screen["controls"]!.AsArray().Single(c => (string?)c!["id"] == id)!["colourMeasurement"]!.AsObject();
        ink["foreground"] = fg;
        ink["background"] = bg;
    }

    private static void Text(JsonObject screen, string id, double sizeDip, int weight)
    {
        screen["controls"]!.AsArray().Single(c => (string?)c!["id"] == id)!.AsObject()["text"] = new JsonObject
        {
            ["text"] = "Cancel",
            ["fontFamily"] = "Segoe UI",
            ["fontSize"] = sizeDip,
            ["fontWeight"] = weight,
            ["resolvedFontRuns"] = new JsonArray(new JsonObject { ["family"] = "Segoe UI", ["utf16Length"] = 6 }),
            ["requiredWidth"] = 40.0,
            ["actualWidth"] = 46.0,
            ["actualHeight"] = 15.0,
            ["lineCount"] = 1,
            ["clipped"] = false,
        };
    }

    /// <summary>
    /// 格式的 <c>integer</c> 收 <c>700.0</c> 與 <c>7e2</c>（JSON 的整數值不限寫法），綱要也照收。
    /// 之前 <c>fontWeight</c> 用 <c>GetInt32</c> 讀，那兩種寫法丟 <see cref="FormatException"/>，
    /// 不在讀檔的 catch 裡 —— 整支程式當掉，不是 exit 2。現在照字面值讀成 700。
    /// </summary>
    [Theory]
    [InlineData("700")]
    [InlineData("700.0")]
    [InlineData("7e2")]
    public void AWholeFontWeightIsReadHoweverItIsWritten(string written)
    {
        var screen = Read("pass");
        Control(screen, "save")["text"]!["fontWeight"] = JsonNode.Parse(written);
        Assert.Equal(700, Assert.Single(Load(screen).Controls, c => c.Id == "save").FontWeight);
    }

    /// <summary>不是整數的字重照舊是輸入錯誤（綱要擋的），不會被截成整數。</summary>
    [Fact]
    public void AFractionalFontWeightIsStillAnInputError()
    {
        var screen = Read("pass");
        Control(screen, "save")["text"]!["fontWeight"] = JsonNode.Parse("700.5");
        Assert.Throws<InvalidDataException>(() => Load(screen));
    }
}
