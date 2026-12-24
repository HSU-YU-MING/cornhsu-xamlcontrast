using System.Text.Json;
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
///   - <c>$ref</c> 不是 <c>#/$defs/…</c> 或指到不存在的定義。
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

        Walk(root, "#");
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
}
