using System.Text.Json;

namespace XamlContrast.Core.Measured;

/// <summary>
/// 版本控制裡的那張情境清單（上游樣本是 <c>samples/screens/expectations.json</c>）。
///
/// 為什麼量測入口需要它：畫面資料是**匯出端**交出來的，而匯出端自己說它交了幾個控制項。
/// 少交一個，這支工具只會看到「沒有那個控制項的量測」—— 也就是什麼都沒看到，
/// 然後 0 筆 finding、0 組配對以外的一切看起來都正常。
/// <b>讓匯出端決定要稽核什麼，漏掉一個就能讓檢查通過。</b>
/// 所以必要控制項由版本控制中的清單指定（共用格式文件 §關卡 5），不是由被稽核的資料自己指定。
///
/// ⚠ **這不違反「採集失敗計進覆蓋率、不獨立 exit 3」那條規矩，因為單位不一樣。**
/// 那條講的是「某一段字的顏色量不到」—— 任何真實畫面都有一些，所以它是比例、由覆蓋率下限那道門決定。
/// 這裡講的是「版本控制裡指名要有的控制項**整個不在這份紀錄裡**」，那不是量不到，是沒交。
/// 兩件事都放寬的話，一份只交了一個控制項的紀錄會拿到「覆蓋率 100%、exit 0」。
///
/// ⚠ 上游 2026-12-15 給了這份檔一份綱要（`schemas/scenario.schema.json`，`scenarioFormatVersion` 1），
/// 而這支**沒有拿整份綱要驗**：欄位在這裡手驗，不走 <see cref="ScreenSchema"/>。綱要的三個必填欄位
/// （<c>scenarioFormatVersion</c> 只認 1、<c>scenario</c>、<c>requiredControls</c>）2.5 起照綱要擋。讀不懂就丟
/// <see cref="InvalidDataException"/>，呼叫端轉成 exit 2（輸入檔錯誤）。
///
/// ⚠ <c>controls</c> 那一段（每個控制項的政策）這支**還沒讀**，而這一版起原因變了：
/// 前一版寫「沒有任何一格是講對比的」，那句話**已經不成立** —— 上游定了
/// <c>controls[id].textContrast</c>：<c>required</c>／<c>non-text</c>／<c>exempt-inactive</c>／
/// <c>exempt-decorative</c>／<c>exempt-logotype</c>，而且缺檔、缺控制項、缺欄位三種都回
/// <c>required</c>（漏掉哪一層都不會放鬆閘門）。它補的正是這個入口的洞：量測入口只拿得到像素與
/// 一個控制項 id，所以分不出圖示字型與文字、看不到停用態觸發器、也看不到壓抑註解。
/// ⚠ **上游定了欄位不等於這支讀了它。** 讀它是另外一件事（把分級跟那五個值接起來，而且認不得的
/// 值要是 exit 2）。在那之前這支只讀 <c>scenario</c> 與 <c>requiredControls</c>。
/// ⚠ 拿別人的欄位硬掰一個對比政策出來，比不讀糟 —— 這一條沒變。
/// </summary>
/// <summary>
/// 情境清單替一個控制項宣告的對比要求（<c>controls[id].textContrast</c>，上游 2026-12-15 定的）。
///
/// 為什麼量測入口需要它：這個入口只拿得到**像素與一個控制項 id**，所以靜態入口認得的三種豁免
/// 在這裡一格都寫不出來 —— 分不出圖示字型與文字（看不到字型）、看不到停用態觸發器
/// （<c>controlState</c> 是整個畫面的）、也看不到壓抑註解（看不到原始碼）。
/// 量過：兩個真 App 光靠停用態觸發器豁免的就有 37（kindling）與 20（quillnest）組，
/// 走這個入口每一組都會變成硬 fail。
///
/// ⚠ **三種 exempt 刻意不收斂成一個。** 該做的事一樣（不設門檻），**可信度不一樣** ——
/// 商標字樣寫 <c>exempt-logotype</c> 講得通，按鈕文字寫 <c>exempt-decorative</c> 就該在
/// PR review 被擋下來，而 **review 是這整件事唯一的執行機制**。
///
/// ⚠ **這一格在畫面資料裡是被擋掉的**（綱要寫 <c>false</c>）：政策進得了執行資料，
/// 匯出端自己就能關掉守門。
/// </summary>
public enum TextContrast
{
    /// <summary>照一般的對比要求評（預設，也是三種「沒寫」的答案）。</summary>
    Required,

    /// <summary>非文字（圖示、狀態指示）：門檻固定 3:1（WCAG 1.4.11），**不跟 config 的 thresholds 走**。</summary>
    NonText,

    /// <summary>停用態：WCAG 1.4.3 明文豁免。</summary>
    ExemptInactive,

    /// <summary>純裝飾、不傳達資訊。</summary>
    ExemptDecorative,

    /// <summary>商標／標誌字樣：WCAG 1.4.3 明文豁免。</summary>
    ExemptLogotype,
}

public sealed class Expectations
{
    /// <summary>這支工具在 <c>requiredRules</c> 裡的名字。</summary>
    public const string ToolName = "XamlContrast";

    /// <summary>這支工具在量測入口的判定規則。<c>requiredRules</c> 要別的，就是這個版本給不出來。</summary>
    public const string RuleName = "text-contrast";

    /// <summary>這份清單是講哪一個情境的。要跟畫面資料的 <c>combination.scenario</c> 對得上。</summary>
    public required string Scenario { get; init; }

    /// <summary>必要控制項的 id。每一份畫面資料裡都要有，少一個就是這次採集不完整。</summary>
    public required IReadOnlyList<string> RequiredControls { get; init; }

    /// <summary>清單點名要這支工具跑的規則（<c>requiredRules.XamlContrast</c>）。沒有那一欄就是空的。</summary>
    public required IReadOnlyList<string> RequiredRules { get; init; }

    /// <summary>清單的 <c>requiredControls</c> 是空陣列 —— 等於沒有東西在擋「少交控制項」（缺那一段則是輸入錯誤）。</summary>
    public required bool NamesNoRequiredControls { get; init; }

    /// <summary>
    /// 每個控制項宣告的對比政策（<c>controls[id].textContrast</c>）。沒寫的控制項不在這張表裡。
    /// ⚠ 不要直接索引它 —— 用 <see cref="PolicyFor"/>，那裡才有「三種沒寫都回 Required」那條規則。
    /// </summary>
    public required IReadOnlyDictionary<string, TextContrast> ControlPolicies { get; init; }

    /// <summary>
    /// 清單宣告了政策、但這次紀錄裡沒有的控制項 id（有序）。
    /// ⚠ 這**不是錯誤**（清單涵蓋多份紀錄是正常的），但要說得出來：一條沒人用到的豁免，
    /// 等於一條沒有人在 review 的時候會注意到它該不該移除的豁免。
    /// </summary>
    public IReadOnlyList<string> PoliciesNotInRecording(IEnumerable<string> recorded)
    {
        var seen = new HashSet<string>(recorded, StringComparer.Ordinal);
        return ControlPolicies.Keys.Where(id => !seen.Contains(id))
            .OrderBy(id => id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 這個控制項的對比政策。**缺檔、缺控制項、缺欄位三種都回 <see cref="TextContrast.Required"/>** ——
    /// 漏掉任何一層都不會放鬆閘門，而那是這個預設值唯一的理由。
    /// </summary>
    public TextContrast PolicyFor(string controlId) =>
        ControlPolicies.TryGetValue(controlId, out var p) ? p : TextContrast.Required;

    /// <summary>讀一份情境清單。</summary>
    public static Expectations Read(Stream input, string path)
    {
        using var document = JsonDocument.Parse(input, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
        });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{path}: the scenario list must be a JSON object");

        // ⚠ 版本必填、而且只認 1（上游 scenario.schema.json 從第一版就定成必填：選填的版本欄位沒有消費端能依賴，
        //   認不得版本的消費端會讀錯而不是拒收）。缺了或不是 1 → exit 2（2.5；之前沒檢查）。
        //   比的是數值（JSON Schema 的 const 1 也收 1.0），不是字面
        if (!root.TryGetProperty("scenarioFormatVersion", out var version))
            throw new InvalidDataException($"{path}: the scenario list needs \"scenarioFormatVersion\": 1");
        if (version.ValueKind != JsonValueKind.Number || version.GetDouble() != 1)
            throw new InvalidDataException(
                $"{path}: scenarioFormatVersion is {version.GetRawText()}, and this version reads only 1");

        if (!root.TryGetProperty("scenario", out var scenario) || scenario.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"{path}: the scenario list needs a string 'scenario'");
        var name = scenario.GetString()!;
        if (name.Length == 0) throw new InvalidDataException($"{path}: 'scenario' is empty");

        // ⚠ 這一段必填（2.5，上游綱要的 required）。之前缺了照收、只在報告第一行說「沒有東西在擋短紀錄」——
        //   當時的理由是「上游沒有綱要、也沒宣告它必填，拒收等於拒收合法的清單」，上游 2026-12-15 定了綱要之後
        //   那個理由已經不成立。**空陣列照收**（綱要 minItems 0）：那是明寫出來的「這個情境不點名」，
        //   呼叫端照舊在第一行說出來。四件套同一個做法。
        if (!root.TryGetProperty("requiredControls", out var required))
            throw new InvalidDataException(
                $"{path}: the scenario list needs 'requiredControls' -- the controls every recording must carry " +
                "(write [] to name none on purpose)");
        var requiredIds = ReadStrings(required, $"{path}: requiredControls");

        var policies = root.TryGetProperty("controls", out var controls)
            ? ReadPolicies(controls, path)
            : [];

        var rules = root.TryGetProperty("requiredRules", out var byTool)
            ? ReadToolRules(byTool, path)
            : [];

        return new Expectations
        {
            Scenario = name,
            RequiredControls = requiredIds,
            RequiredRules = rules,
            ControlPolicies = policies,
            NamesNoRequiredControls = requiredIds.Count == 0,
        };
    }

    /// <summary>這份清單裡，<paramref name="recorded"/> 沒交出來的必要控制項（有序、去重）。</summary>
    public IReadOnlyList<string> MissingFrom(IEnumerable<string> recorded)
    {
        var seen = new HashSet<string>(recorded, StringComparer.Ordinal);
        return RequiredControls.Where(id => !seen.Contains(id)).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>清單點名的規則裡，這個版本給不出來的那些。</summary>
    public IReadOnlyList<string> UnsupportedRules() =>
        RequiredRules.Where(r => r != RuleName).Distinct(StringComparer.Ordinal).ToList();

    private static List<string> ReadStrings(JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"{where} must be an array of strings");
        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"{where} must be an array of strings");
            var id = item.GetString()!;
            if (id.Length == 0) throw new InvalidDataException($"{where} has an empty entry");
            list.Add(id);
        }
        return list;
    }

    private static Dictionary<string, TextContrast> ReadPolicies(JsonElement controls, string path)
    {
        if (controls.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{path}: controls must be a JSON object");

        var policies = new Dictionary<string, TextContrast>(StringComparer.Ordinal);
        foreach (var control in controls.EnumerateObject())
        {
            if (control.Value.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"{path}: controls.{control.Name} must be a JSON object");

            // ⚠ 這個控制項的政策物件裡**別的鍵一律不碰**（`ellipsisAllowed`、`singleLine` 是 XamlFit 的）。
            //   同 ReadToolRules 的理由：讀不懂就拒收會讓四支共用一張表變成不可能。
            //   ⚠ 所以「政策鍵打錯字」在這裡是**看不見**的（會被當成沒寫 → Required，往嚴格那邊錯）。
            //      擋它的是上游的 `scripts/scenario.mjs`（它認得全部四支的鍵，所以它分得出打錯字與別支的鍵），
            //      而上游的 tests/run.sh 有一條專門釘這件事。**不要在這裡複製一份鍵的白名單** ——
            //      那份名單會在這支工具不知道別支加了新鍵的時候，把合法的清單判成輸入錯誤。
            if (!control.Value.TryGetProperty("textContrast", out var value)) continue;

            if (value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException(
                    $"{path}: controls.{control.Name}.textContrast must be a string");

            // ⚠ 認不得的值是 exit 2，不是「當成沒寫」。往嚴格那邊錯在這裡**不是**沒事：
            //   審查者核准的豁免被安靜丟掉、閘門照樣開火 = 關不掉的假警報，而那種閘門會被關掉
            //   （憲法第 4 條）。而且打錯一個字就退回最嚴的門檻，使用者沒有任何線索知道發生了什麼。
            policies[control.Name] = value.GetString() switch
            {
                "required" => TextContrast.Required,
                "non-text" => TextContrast.NonText,
                "exempt-inactive" => TextContrast.ExemptInactive,
                "exempt-decorative" => TextContrast.ExemptDecorative,
                "exempt-logotype" => TextContrast.ExemptLogotype,
                var other => throw new InvalidDataException(
                    $"{path}: controls.{control.Name}.textContrast is '{other}', which this version does not know" +
                    " (required, non-text, exempt-inactive, exempt-decorative, exempt-logotype)"),
            };
        }
        return policies;
    }

    private static List<string> ReadToolRules(JsonElement byTool, string path)
    {
        if (byTool.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{path}: requiredRules must be a JSON object");

        // ⚠ 別的工具那幾欄刻意不碰：這支讀不懂 XamlFit 的規則名，而「讀不懂就拒收」會讓
        //   四支共用一張表變成不可能 —— 一張表加一條別支的規則，這支就整個不跑了。
        return byTool.TryGetProperty(ToolName, out var mine)
            ? ReadStrings(mine, $"{path}: requiredRules.{ToolName}")
            : [];
    }
}
