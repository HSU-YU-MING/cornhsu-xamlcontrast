using System.Text.Json;
using System.Text.Json.Nodes;
using XamlContrast.Core.Measured;

namespace XamlContrast.Tests;

/// <summary>
/// 內嵌的共用畫面綱要（<c>XamlContrast.Core.screen.schema.json</c>）只能用 <c>ScreenSchema</c> 實作了的關鍵字。
///
/// ⚠ 這條守的是一個**假綠燈**：那支驗證器是手寫的，**沒實作的關鍵字會被安靜跳過**（CLAUDE.md
///   「畫面量測入口」那一節記著）。上游哪天在格式裡加一條 <c>allOf</c>／<c>if</c>／<c>then</c>／<c>not</c>／
///   <c>additionalProperties</c>，副本照抄、逐位元組比對照樣綠、這支照樣讀 —— 而那條規則在這裡等於沒有，
///   不合格的畫面資料會被當成合格的拿去評分。共用樣本擋不到它：樣本本來就是合格的。
///
/// 同一件事的另外幾種形狀也一起擋（都是「綱要合法、這支驗證器讀起來不是那個意思」）：
///   - <c>type</c> 寫成陣列或 <c>"null"</c> -> 驗證器丟 <see cref="InvalidOperationException"/>，那不在 CLI 接的例外清單裡；
///   - <c>type: array</c> 沒有 <c>items</c> -> <c>GetProperty("items")</c> 丟 <see cref="KeyNotFoundException"/>，同上；
///   - 布林綱要 <c>true</c> -> 對一個 True 元素 TryGetProperty 會丟例外（只實作了 <c>false</c>）；
///   - <c>minLength</c>／<c>pattern</c> 不在 string 底下、<c>minimum</c> 系列不在數字底下、<c>minItems</c> 不在 array 底下
///     -> 驗證器只在對應的 type 分支裡看它們，其他地方寫了等於沒寫；
///   - <c>$ref</c> 不是 <c>#/$defs/…</c> 或指到不存在的定義；
///   - **根上**除了 <c>type: object</c>／<c>required</c>／<c>properties</c> 以外的任何規則（包括巢狀規則裡有實作的
///     <c>anyOf</c>／<c>oneOf</c>／<c>$ref</c>／<c>const</c>）-> <c>CheckScreen</c> 從不對根呼叫 <c>Matches</c>，那些在根上等於沒有。
///
/// 要讓這條變綠的正確做法是**兩份驗證器（這支與 XamlA11y）一起實作那個關鍵字**，然後加進下面的清單 ——
/// 不是把關鍵字加進清單了事。
/// </summary>
public class ScreenSchemaKeywordTests
{
    /// <summary><c>ScreenSchema.Matches</c> 會看的關鍵字。</summary>
    private static readonly HashSet<string> Implemented = new(StringComparer.Ordinal)
    {
        "$ref", "const", "enum", "oneOf", "anyOf", "required", "properties", "type",
        "items", "minItems", "minLength", "pattern", "minimum", "exclusiveMinimum", "maximum",
    };

    /// <summary><c>ScreenSchema.CheckScreen</c> 在**根**上會看的關鍵字（它不對根呼叫 <c>Matches</c>）。</summary>
    private static readonly HashSet<string> RootImplemented = new(StringComparer.Ordinal)
    {
        "type", "required", "properties",
    };

    /// <summary>不影響驗證的註解欄位，與根上那幾格。</summary>
    private static readonly HashSet<string> Annotations = new(StringComparer.Ordinal)
    {
        "$schema", "$id", "$comment", "title", "description", "examples", "default", "$defs",
    };

    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "object", "array", "string", "integer", "number", "boolean",
    };

    private static JsonElement Embedded()
    {
        using var resource = typeof(Expectations).Assembly
            .GetManifestResourceStream("XamlContrast.Core.screen.schema.json");
        Assert.NotNull(resource);   // 讀不到的話每一格驗證都會「通過」
        using var doc = JsonDocument.Parse(resource);
        return doc.RootElement.Clone();
    }

    private static List<string> Problems(JsonElement root)
    {
        var defs = root.GetProperty("$defs");
        var problems = new List<string>();

        void Walk(JsonElement rule, string at)
        {
            if (rule.ValueKind == JsonValueKind.False) return;
            if (rule.ValueKind != JsonValueKind.Object)
            {
                problems.Add($"{at}: a {rule.ValueKind} schema (only objects and `false` are implemented)");
                return;
            }

            string? type = null;
            if (rule.TryGetProperty("type", out var t))
            {
                if (t.ValueKind != JsonValueKind.String || !Types.Contains(t.GetString()!))
                    problems.Add($"{at}: type {t.GetRawText()} is not one the validator handles");
                else type = t.GetString();
            }

            foreach (var keyword in rule.EnumerateObject())
            {
                var name = keyword.Name;
                if (!Implemented.Contains(name) && !Annotations.Contains(name))
                    problems.Add($"{at}: keyword '{name}' is silently skipped by ScreenSchema");

                string[]? needs = name switch
                {
                    "minLength" or "pattern" => new[] { "string" },
                    "minimum" or "exclusiveMinimum" or "maximum" => ["integer", "number"],
                    "minItems" or "items" => ["array"],
                    _ => null,
                };
                if (needs is not null && (type is null || !needs.Contains(type)))
                    problems.Add($"{at}: '{name}' only takes effect under type {string.Join("/", needs)}, here type is {type ?? "absent"}");
            }

            if (type == "array" && !rule.TryGetProperty("items", out _))
                problems.Add($"{at}: type array without items throws KeyNotFoundException in the validator");

            if (rule.TryGetProperty("$ref", out var reference))
            {
                var r = reference.GetString() ?? "";
                if (!r.StartsWith("#/$defs/", StringComparison.Ordinal) || !defs.TryGetProperty(r["#/$defs/".Length..], out _))
                    problems.Add($"{at}: $ref '{r}' is not a #/$defs/ entry that exists");
            }

            if (rule.TryGetProperty("properties", out var properties))
                foreach (var p in properties.EnumerateObject()) Walk(p.Value, $"{at}.properties.{p.Name}");
            if (rule.TryGetProperty("items", out var items)) Walk(items, $"{at}.items");
            foreach (var combinator in new[] { "oneOf", "anyOf" })
                if (rule.TryGetProperty(combinator, out var branches))
                {
                    var i = 0;
                    foreach (var b in branches.EnumerateArray()) Walk(b, $"{at}.{combinator}[{i++}]");
                }
        }

        // 根不是一般規則：CheckScreen 在根上只看 ValueKind 是不是物件、required、properties（逐欄 Matches），
        // **從不對根呼叫 Matches** —— 根上的 $ref／const／enum／oneOf／anyOf／minItems 在這裡等於沒有。
        // 所以根要用比 Implemented 更窄的清單走，不能跟巢狀規則共用一個 Walk。
        foreach (var keyword in root.EnumerateObject())
            if (!RootImplemented.Contains(keyword.Name) && !Annotations.Contains(keyword.Name))
                problems.Add($"#: keyword '{keyword.Name}' at the root is silently skipped by ScreenSchema.CheckScreen (it applies only type/required/properties there)");
        if (root.TryGetProperty("type", out var rootType)
            && !(rootType.ValueKind == JsonValueKind.String && rootType.GetString() == "object"))
            problems.Add($"#: root type {rootType.GetRawText()} — CheckScreen only accepts an object");
        foreach (var needed in new[] { "required", "properties" })
            if (!root.TryGetProperty(needed, out _))
                problems.Add($"#: no root '{needed}' — CheckScreen reads it unconditionally and would throw");
        if (root.TryGetProperty("properties", out var rootProperties))
            foreach (var p in rootProperties.EnumerateObject()) Walk(p.Value, $"#.properties.{p.Name}");

        foreach (var d in defs.EnumerateObject()) Walk(d.Value, $"#/$defs/{d.Name}");
        return problems;
    }

    [Fact]
    public void TheEmbeddedSchemaUsesOnlyKeywordsTheValidatorImplements()
    {
        var problems = Problems(Embedded());
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Theory] // 檢查本身會開火：每一種形狀各給一份最小的綱要，一定要被點名（不然上面那條的綠沒有意義）
    [InlineData("""{ "$defs": {}, "properties": { "a": { "allOf": [] } } }""", "keyword 'allOf'")]
    [InlineData("""{ "$defs": {}, "properties": { "a": { "type": "object", "additionalProperties": false } } }""", "keyword 'additionalProperties'")]
    [InlineData("""{ "$defs": { "d": { "if": {}, "then": {} } }, "properties": {} }""", "keyword 'if'")]
    [InlineData("""{ "$defs": {}, "properties": { "a": { "type": ["string", "null"] } } }""", "is not one the validator handles")]
    [InlineData("""{ "$defs": {}, "properties": { "a": { "type": "array" } } }""", "without items")]
    [InlineData("""{ "$defs": {}, "properties": { "a": true } }""", "a True schema")]
    [InlineData("""{ "$defs": {}, "properties": { "a": { "pattern": "^x$" } } }""", "'pattern' only takes effect")]
    [InlineData("""{ "$defs": {}, "properties": { "a": { "$ref": "#/$defs/gone" } } }""", "$ref '#/$defs/gone'")]
    [InlineData("""{ "$defs": {}, "properties": { "a": { "oneOf": [ { "not": {} } ] } } }""", "keyword 'not'")]
    // 根：巢狀規則裡實作了的關鍵字，放在根上 CheckScreen 一樣不看
    [InlineData("""{ "$defs": {}, "required": [], "properties": {}, "anyOf": [ { "required": ["x"] } ] }""", "keyword 'anyOf' at the root")]
    [InlineData("""{ "$defs": {}, "required": [], "properties": {}, "oneOf": [ { "required": ["x"] } ] }""", "keyword 'oneOf' at the root")]
    [InlineData("""{ "$defs": { "s": {} }, "required": [], "properties": {}, "$ref": "#/$defs/s" }""", "keyword '$ref' at the root")]
    [InlineData("""{ "$defs": {}, "required": [], "properties": {}, "type": "array", "items": {} }""", "root type \"array\"")]
    [InlineData("""{ "$defs": {}, "properties": {} }""", "no root 'required'")]
    public void TheCheckNamesEachShapeItGuards(string schema, string says)
    {
        var problems = Problems(JsonDocument.Parse(schema).RootElement);
        Assert.Contains(problems, p => p.Contains(says, StringComparison.Ordinal));
    }

    [Fact] // 走訪本身不能是空的：一個什麼都沒走到的檢查永遠是綠的
    public void TheWalkReallyVisitsTheSchema()
    {
        var root = Embedded();
        Assert.True(root.GetProperty("$defs").EnumerateObject().Count() >= 10, "the embedded schema has almost no definitions");
        Assert.True(root.GetProperty("properties").TryGetProperty("controls", out _));
        Assert.Contains("\"oneOf\"", root.GetRawText(), StringComparison.Ordinal);
    }

    [Fact] // 內嵌的那份就是 repo 裡那份（同一個檔，行尾除外）：不然上面那條驗的是別的東西
    public void TheEmbeddedSchemaIsTheCommittedCopy()
    {
        var onDisk = JsonDocument.Parse(File.ReadAllText(Repo.PathOf("schemas/screen.schema.json"))).RootElement;
        Assert.True(JsonElement.DeepEquals(onDisk, Embedded()));
    }
    // ── 實作了的關鍵字真的在擋 ──
    // 上面只證明「驗證器認得這個關鍵字」。minItems、exclusiveMinimum、maximum 三個一個失敗的例子都沒有
    // （2026-12-24 稽核）：上限或下限寫反、比較寫成 >= 的話，共用樣本照樣合格、這裡照樣綠。
    // 每一組都配一個「剛好在邊界上、要收」的對照，不然「什麼都擋」也會綠。

    private static JsonObject Sample(string name) =>
        JsonNode.Parse(File.ReadAllText(Repo.PathOf($"samples/shared-screens/{name}.json")))!.AsObject();

    private static void Read(JsonObject screen)
    {
        using var input = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(screen.ToJsonString()));
        ScreenRecording.Read(input, "screen.json");
    }

    public static TheoryData<string, string, double, bool> Bounds() => new()
    {
        // (樣本, 欄位路徑, 值, 要不要收)
        { "colours-measured", "combination.scale", 0, false },                  // exclusiveMinimum 0：0 不收
        { "colours-measured", "combination.scale", 0.01, true },
        { "colours-measured", "combination.size.width", 0, false },
        { "colours-measured", "combination.size.width", -1, false },
        { "pass", "controls.0.text.fontSize", 0, false },
        { "pass", "controls.0.text.fontSize", 0.5, true },
        { "pass", "controls.0.text.fontWeight", 1001, false },                 // maximum 1000：1000 收、1001 不收
        { "pass", "controls.0.text.fontWeight", 1000, true },
        { "pass", "controls.0.text.fontWeight", 0, false },                    // minimum 1
    };

    [Theory]
    [MemberData(nameof(Bounds))]
    public void NumericBoundsAreEnforced(string sample, string path, double value, bool accepted)
    {
        var screen = Sample(sample);
        var parts = path.Split('.');
        JsonNode node = screen;
        foreach (var part in parts[..^1]) node = int.TryParse(part, out var i) ? node[i]! : node[part]!;
        node[parts[^1]] = value == Math.Floor(value) ? JsonValue.Create((long)value) : JsonValue.Create(value);

        if (accepted) Read(screen);
        else Assert.Throws<InvalidDataException>(() => Read(screen));
    }

    [Fact] // minItems 1：指紋的 inputs 至少一筆（空的指紋說不出「哪一份輸入」）。跟獨立供應的期望指紋走同一條規則
    public void AnEmptyFingerprintInputListIsRefused()
    {
        var screen = Sample("colours-measured");
        var inputs = screen["fingerprint"]!["inputs"]!.AsArray();
        while (inputs.Count > 1) inputs.RemoveAt(inputs.Count - 1);
        Read(screen);   // 一筆：收

        inputs.Clear();
        Assert.Throws<InvalidDataException>(() => Read(screen));

        var fingerprint = screen["fingerprint"]!.DeepClone();
        using var alone = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(fingerprint.ToJsonString()));
        Assert.Throws<InvalidDataException>(() => ScreenRecording.ReadFingerprint(alone));
    }
}
