using System.Text.Json;

namespace XamlContrast.Core.Measured;

/// <summary>一份畫面資料的指紋：哪個 commit、哪個匯出器、每個輸入檔的雜湊、四支工具各是哪一版。
/// 對不上就是不可信（exit 3）—— 沒有它，說不出「這次數字變了是因為工具改了，還是因為被稽核的 App 改了」。</summary>
public sealed record ScreenFingerprint(string Raw)
{
    /// <summary>逐位元組比。指紋是「整組對得上才算對」，欄位各自比會讓某一欄悄悄漂掉。
    /// 比的是正規化之後的 JSON 文字（鍵排序、空白拿掉），所以排版不同不算不一樣。</summary>
    public bool Matches(ScreenFingerprint other) => string.Equals(Raw, other.Raw, StringComparison.Ordinal);

    internal static ScreenFingerprint From(JsonElement value) => new(Canonical(value));

    private static string Canonical(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", value.EnumerateObject()
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => JsonSerializer.Serialize(p.Name) + ":" + Canonical(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(",", value.EnumerateArray().Select(Canonical)) + "]",
        _ => value.GetRawText(),
    };
}

/// <summary>畫面資料裡的一個組合：平台、語言、主題、尺寸、情境、控制項狀態、縮放、翻譯模式。
/// 跨主題合併的條件就是「除了主題以外全部對得上」（<see cref="WithoutTheme"/>）。</summary>
public sealed record Combination(string Platform, string Language, string Theme, string Scenario,
    string ControlState, string TranslationMode, double Width, double Height, double Scale)
{
    /// <summary>除了主題以外的那一組。兩份畫面資料只有在這一組**完全相同**時才算同一個畫面的兩個主題 ——
    /// 條件放寬一點就會把不同情境、不同縮放的量測混成一組，然後說「這個畫面兩個主題都量過了」。</summary>
    public ScreenKey WithoutTheme =>
        new(Platform, Language, Scenario, ControlState, TranslationMode, Width, Height, Scale);

    internal static Combination From(JsonElement value) => new(
        value.GetProperty("platform").GetString()!,
        value.GetProperty("language").GetString()!,
        value.GetProperty("theme").GetString()!,
        value.GetProperty("scenario").GetString()!,
        value.GetProperty("controlState").GetString()!,
        value.GetProperty("translationMode").GetString()!,
        value.GetProperty("size").GetProperty("width").GetDouble(),
        value.GetProperty("size").GetProperty("height").GetDouble(),
        value.GetProperty("scale").GetDouble());
}

/// <summary>一個畫面的身分，主題以外的全部。跨主題合併就是拿這個當鍵（<see cref="Combination.WithoutTheme"/>）。</summary>
public sealed record ScreenKey(string Platform, string Language, string Scenario, string ControlState,
    string TranslationMode, double Width, double Height, double Scale);

/// <summary>量到的顏色：四種狀態，而且只有 <c>Measured</c> 有顏色值（格式用 oneOf 擋著，見第 1.10 條）。</summary>
public enum ColourState { Measured, BackgroundNotUniform, RunsDisagree, ReadFailed }

/// <summary>
/// 一個控制項量到的顏色。<see cref="Foreground"/>／<see cref="Background"/> 只在
/// <see cref="State"/> 是 <see cref="ColourState.Measured"/> 時非 null —— 格式保證這件事，
/// 所以讀取端不必自己判「有狀態但沒有值」這種半套資料。
/// </summary>
public sealed record ColourMeasurement(ColourState State, string? Foreground, string? Background)
{
    /// <summary>取樣的那一塊（螢幕像素，格式的 <c>sample</c>）。<c>readFailed</c> 沒有這一段（格式用 <c>false</c> 擋著）。
    /// 只拿來給人找位置（HTML 報告），不進任何判定。</summary>
    public SampleBox? Sample { get; init; }
}

/// <summary>取樣框（格式的 <c>samplePoint</c>）。⚠ 用 double 存不是手滑：格式的 <c>integer</c> 收 <c>12.0</c>，
/// 而 <c>JsonElement.GetInt32</c> 對那種寫法丟 <see cref="FormatException"/> —— 那不在讀檔的 catch 裡，會變成未處理例外。</summary>
public sealed record SampleBox(double X, double Y, double Width, double Height);

/// <summary>一個控制項：id、量到的顏色（可能沒有這一段）、字級與字重（可能沒有量）。</summary>
public sealed record RecordedControl(string Id, ColourMeasurement? Colour, double? FontSizeDip, int? FontWeight,
    bool HasUncompositedColours)
{
    /// <summary>
    /// 量的時候這個控制項能不能操作（格式第 1.12 條的 <c>enabled</c>）：<c>false</c> = 執行期是停用的。
    /// <c>null</c> = 匯出端沒讀這一格 —— 消費端當成啟用（嚴格那一邊）。
    /// ⚠ 這是**觀察**，不是政策：跟靜態入口認的停用態觸發器（<c>IsEnabled=False</c>）同一件事，只是這邊是 App 跑起來量到的。
    /// 怎麼用見 <see cref="MeasuredAudit"/> 的合併規則（每一份紀錄都說 false 才跳過）。
    /// </summary>
    public bool? Enabled { get; init; }
}

/// <summary>一份讀進來的畫面資料。</summary>
public sealed class ScreenRecording
{
    public required string Path { get; init; }
    public required string RunId { get; init; }
    public required Combination Combination { get; init; }
    public required ScreenFingerprint Fingerprint { get; init; }
    public required IReadOnlyList<RecordedControl> Controls { get; init; }

    /// <summary>讀一份畫面資料。格式、版本或已知欄位不合法一律丟 <see cref="InvalidDataException"/>
    /// （呼叫端轉成 exit 2 —— 那是「輸入檔錯誤」，不是「有違規」）。</summary>
    public static ScreenRecording Read(Stream input, string path)
    {
        using var document = ScreenSchema.Parse(input);
        var screen = document.RootElement;
        ScreenSchema.CheckScreen(screen);
        var controls = screen.GetProperty("controls").EnumerateArray().Select(ReadControl).ToList();
        ScreenSchema.CheckUnique(controls.Select(c => c.Id), "controls.id");
        return new ScreenRecording
        {
            Path = path,
            RunId = screen.GetProperty("runId").GetString()!,
            Combination = Combination.From(screen.GetProperty("combination")),
            Fingerprint = ScreenFingerprint.From(screen.GetProperty("fingerprint")),
            Controls = controls,
        };
    }

    /// <summary>讀一份獨立供應的期望指紋。<b>獨立</b>是重點：跟畫面資料同一條管線產生的指紋
    /// 對得上只證明那條管線自己一致。</summary>
    public static ScreenFingerprint ReadFingerprint(Stream input)
    {
        using var document = ScreenSchema.Parse(input);
        ScreenSchema.CheckFingerprint(document.RootElement);
        return ScreenFingerprint.From(document.RootElement);
    }

    /// <summary>
    /// 格式的 <c>integer</c>（綱要已經驗過是有限的整數值）讀成 <see cref="int"/>。
    /// ⚠ 不能直接 <c>GetInt32</c>：JSON 的 <c>700.0</c>、<c>7e2</c> 都是合法的整數值，綱要照收，而 <c>GetInt32</c>
    /// 對它們丟 <see cref="FormatException"/> —— 那不在讀檔的 catch 裡，整支程式當掉，不是 exit 2。
    /// 超出 <see cref="int"/> 範圍（綱要只給了下限的欄位寫 <c>1e12</c>）是輸入錯誤，不是截斷。
    /// </summary>
    private static int WholeNumber(JsonElement value, string field)
    {
        if (value.TryGetInt32(out var exact)) return exact;
        var number = value.GetDouble();
        if (number >= int.MinValue && number <= int.MaxValue && number == Math.Truncate(number)) return (int)number;
        throw new InvalidDataException($"invalid {field}");
    }

    private static RecordedControl ReadControl(JsonElement control)
    {
        var colour = control.TryGetProperty("colourMeasurement", out var ink)
            ? new ColourMeasurement(
                ink.GetProperty("state").GetString() switch
                {
                    "measured" => ColourState.Measured,
                    "backgroundNotUniform" => ColourState.BackgroundNotUniform,
                    "runsDisagree" => ColourState.RunsDisagree,
                    "readFailed" => ColourState.ReadFailed,
                    var other => throw new InvalidDataException($"unknown colourMeasurement.state {other}"),
                },
                ink.TryGetProperty("foreground", out var fg) ? fg.GetString() : null,
                ink.TryGetProperty("background", out var bg) ? bg.GetString() : null)
            {
                Sample = ink.TryGetProperty("sample", out var box)
                    ? new SampleBox(box.GetProperty("x").GetDouble(), box.GetProperty("y").GetDouble(),
                        box.GetProperty("width").GetDouble(), box.GetProperty("height").GetDouble())
                    : null,
            }
            : null;

        // 字級與字重在 controls[].text 裡（兩個都是那一段的必填欄位）。那一段是 XamlFit 的地盤，
        // 這裡只借它判「這段字算不算 WCAG 的大字級」—— 沒量到就是不知道門檻，不猜（見 MeasuredAudit）。
        var text = control.TryGetProperty("text", out var measured) ? measured : default;
        return new RecordedControl(
            control.GetProperty("id").GetString()!,
            colour,
            text.ValueKind == JsonValueKind.Object ? text.GetProperty("fontSize").GetDouble() : null,
            text.ValueKind == JsonValueKind.Object ? WholeNumber(text.GetProperty("fontWeight"), "fontWeight") : null,
            // 第 1.4 條那對舊欄位。⚠ 刻意**不評分**：它接受帶 alpha 的八位寫法，而且沒有任何欄位說得出
            // 「這個值合成過了沒有」。合成兩次跟不合成都會算出一個看起來正常、實際是錯的比值（開工指令 2.1）。
            control.TryGetProperty("foreground", out _) || control.TryGetProperty("background", out _))
        {
            // 綱要已經驗過是布林（不是布林 = InvalidDataException = exit 2），所以這裡不必再防字串
            Enabled = control.TryGetProperty("enabled", out var enabled) ? enabled.GetBoolean() : null,
        };
    }
}
