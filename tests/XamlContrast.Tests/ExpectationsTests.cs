using System.Text;
using System.Text.Json;
using XamlContrast.Core.Measured;

namespace XamlContrast.Tests;

/// <summary>
/// 情境清單（`--expectations`，1.12）。
///
/// **這裡真正要守的只有一條：匯出端少交一個必要控制項，不能看起來像稽核過了。**
///
/// ⚠ **覆蓋率那道門結構上抓不到它**，而這一點是實跑量出來的（2026-12-09）：拿共用樣本
/// `colours-measured.json`，砍掉 `hero`（它本來就量不到），覆蓋率從 50% **上升**到 66.7%，
/// 這一跑是 exit 1（報它找到的那筆真 fail）。少交一個量不到的控制項會讓覆蓋率看起來更好 ——
/// 所以「覆蓋率低於下限就 exit 3」永遠不會因為紀錄變短而開火。
///
/// 這也是為什麼「採集失敗計進覆蓋率、不獨立 exit 3」跟「少交必要控制項 = exit 3」不衝突：
/// 前者的單位是「某一段字的顏色量不到」（任何真實畫面都有一些，所以是比例），
/// 後者的單位是「版本控制裡指名要有的控制項整個沒交」。
/// </summary>
public class ExpectationsTests
{
    private const string Full = """
        {"scenarioFormatVersion":1,"scenario":"preferences","requiredControls":["save","cancel"],
         "requiredRules":{"XamlContrast":["text-contrast"],"XamlFit":["text-fits"]}}
        """;

    /// <summary>一份只替 <c>save</c> 宣告 <c>textContrast</c> 的清單。</summary>
    private static string ListWith(string value) =>
        "{\"scenarioFormatVersion\":1,\"scenario\":\"s\",\"requiredControls\":[],\"controls\":{\"save\":{\"textContrast\":\"" + value + "\"}}}";

    private static Expectations Read(string json) =>
        Expectations.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)), "list.json");

    [Fact]
    public void AShortRecordingIsNamedControlByControl()
    {
        // 少交的控制項要點名。只說「不完整」的話，分不出是匯出端漏了還是清單過期了。
        Assert.Equal(["cancel"], Read(Full).MissingFrom(["save"]));
    }

    [Fact]
    public void ACompleteRecordingHasNothingMissing()
    {
        Assert.Empty(Read(Full).MissingFrom(["cancel", "save", "hero"]));
    }

    [Fact]
    public void ControlIdsAreComparedExactly()
    {
        // 格式的 control.id 樣式只收字母數字與 . _ -，所以大小寫是有意義的區別。
        // 不分大小寫比對等於放過一份短紀錄。
        Assert.Equal(["save"], Read(Full).MissingFrom(["Save", "cancel"]));
    }

    [Fact]
    public void AListWithoutRequiredControlsIsAnInputError()
    {
        // 2.5 起照上游綱要（scenario.schema.json 的 required）：缺這一段 = exit 2。
        // 之前照收、只在報告第一行說「沒有東西在擋短紀錄」，理由是「上游沒有綱要、也沒宣告必填」——
        // 上游 2026-12-15 定了綱要之後那個理由已經不成立。四件套同一個做法。
        var ex = Assert.Throws<InvalidDataException>(() => Read("""{"scenarioFormatVersion":1,"scenario":"preferences"}"""));
        Assert.Contains("needs 'requiredControls'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("write [] to name none on purpose", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyRequiredControlsArrayCountsAsNamingNone()
    {
        // 空陣列是綱要允許的（minItems 0）：刻意不點名。照收，但不要讓它看起來像「檢查過了」。
        var list = Read("""{"scenarioFormatVersion":1,"scenario":"x","requiredControls":[]}""");
        Assert.True(list.NamesNoRequiredControls);
        Assert.Empty(list.MissingFrom([]));
    }

    [Theory] // 版本必填而且只認 1（上游綱要從第一版就定成必填）：缺了、不是 1、不是數字都是輸入錯誤
    [InlineData("""{"scenario":"x","requiredControls":[]}""", "needs \"scenarioFormatVersion\": 1")]
    [InlineData("""{"scenarioFormatVersion":2,"scenario":"x","requiredControls":[]}""", "scenarioFormatVersion is 2")]
    [InlineData("""{"scenarioFormatVersion":"1","scenario":"x","requiredControls":[]}""", "scenarioFormatVersion is \"1\"")]
    [InlineData("""{"scenarioFormatVersion":null,"scenario":"x","requiredControls":[]}""", "scenarioFormatVersion is null")]
    public void TheFormatVersionIsRequiredAndOnlyOneIsRead(string json, string says)
    {
        var ex = Assert.Throws<InvalidDataException>(() => Read(json));
        Assert.Contains(says, ex.Message, StringComparison.Ordinal);
    }

    [Fact] // JSON Schema 的 const 1 也收 1.0：比的是數值
    public void TheFormatVersionIsComparedAsANumber()
    {
        Assert.Equal("x", Read("""{"scenarioFormatVersion":1.0,"scenario":"x","requiredControls":[]}""").Scenario);
    }

    [Fact] // 只寫了別支工具欄位的 entry 不是錯誤：上游說「每一欄都選填、每一個預設都是最嚴的答案」，
           // 這支沒寫的那一格（textContrast）就是 required
    public void AnEntryWithOnlyAnotherToolsFieldsIsTheStrictDefault()
    {
        var list = Read("""
            {"scenarioFormatVersion":1,"scenario":"s","requiredControls":["save"],
             "controls":{"save":{"ellipsisAllowed":true,"singleLine":true},"cancel":{}}}
            """);
        Assert.Equal(TextContrast.Required, list.PolicyFor("save"));
        Assert.Equal(TextContrast.Required, list.PolicyFor("cancel"));
        Assert.Empty(list.ControlPolicies);
    }

    [Fact]
    public void AnotherToolsRulesDoNotMakeThisToolRefuseTheList()
    {
        // 一張表四支共用。別支加一條規則就讓這支整個不跑的話，共用就不可能。
        Assert.Empty(Read(Full).UnsupportedRules());
    }

    [Fact]
    public void ARuleThisVersionDoesNotHaveIsNamed()
    {
        var list = Read("""
            {"scenarioFormatVersion":1,"scenario":"x","requiredControls":[],"requiredRules":{"XamlContrast":["text-contrast","text-fits"]}}
            """);
        Assert.Equal(["text-fits"], list.UnsupportedRules());
    }

    [Theory]
    [InlineData("[]", "must be a JSON object")]
    [InlineData("""{"scenarioFormatVersion":1,"requiredControls":["a"]}""", "needs a string")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":""}""", "is empty")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":42}""", "needs a string")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":"x","requiredControls":"save"}""", "array of strings")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":"x","requiredControls":[7]}""", "array of strings")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":"x","requiredControls":[""]}""", "empty entry")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":"x","requiredControls":[],"requiredRules":[]}""", "must be a JSON object")]
    [InlineData("""{"scenarioFormatVersion":1,"scenario":"x","requiredControls":[],"requiredRules":{"XamlContrast":"r"}}""", "array of strings")]
    public void AListThatCannotBeReadIsAnInputError(string json, string says)
    {
        // 讀不懂就丟 InvalidDataException，呼叫端轉成 exit 2（輸入檔錯誤，不是判定）。
        // ⚠ 不要寬容：一份讀一半的清單會讓必要控制項那道門少守幾個 id，而且沒人會發現。
        var ex = Assert.Throws<InvalidDataException>(() => Read(json));
        Assert.Contains(says, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSharedSampleListIsReadableAndNamesItsControls()
    {
        // 上游那份抄來的副本真的讀得起來 —— 這支是它的消費者，光比位元組不證明讀得懂。
        var path = Repo.PathOf("samples/shared-screens/expectations.json");
        using var input = File.OpenRead(path);
        var list = Expectations.Read(input, path);

        Assert.Equal("preferences", list.Scenario);
        Assert.False(list.NamesNoRequiredControls);
        Assert.Equal(["save"], list.RequiredControls);
        Assert.Empty(list.UnsupportedRules());
    }

    [Fact]
    public void TheSharedSamplesAllCarryTheControlsTheirListRequires()
    {
        // 上游的樣本與上游的清單本來就該對得上。對不上要在這裡紅，
        // 而不是等到有人拿那些樣本跑 --screen 才看到 exit 3。
        var dir = Repo.PathOf("samples/shared-screens");
        using var input = File.OpenRead(Path.Combine(dir, "expectations.json"));
        var list = Expectations.Read(input, "expectations.json");

        var samples = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "expectations.json")))
            .RootElement.GetProperty("samples").EnumerateObject().Select(p => p.Name);

        foreach (var sample in samples)
        {
            using var file = File.OpenRead(Path.Combine(dir, sample));
            var screen = ScreenRecording.Read(file, sample);
            Assert.Equal(list.Scenario, screen.Combination.Scenario);
            Assert.Empty(list.MissingFrom(screen.Controls.Select(c => c.Id)));
        }
    }

    // ── controls[id].textContrast（上游 2026-12-15 定的）──

    /// <summary>
    /// **缺檔、缺控制項、缺欄位三種都回 <c>required</c>。** 漏掉任何一層都不會放鬆閘門，
    /// 而那是這個預設值唯一的理由 —— 往寬鬆那邊錯才是這個工具唯一不能做的事。
    /// </summary>
    [Fact]
    public void EveryWayOfNotSayingAnythingMeansRequired()
    {
        // 整份清單沒有 controls 那一段
        Assert.Equal(TextContrast.Required, Read(Full).PolicyFor("save"));
        // 有 controls，但沒有這個控制項
        Assert.Equal(TextContrast.Required,
            Read("""{"scenarioFormatVersion":1,"scenario":"s","requiredControls":[],"controls":{"other":{"textContrast":"exempt-decorative"}}}""").PolicyFor("save"));
        // 有這個控制項，但沒有 textContrast 那一格
        Assert.Equal(TextContrast.Required,
            Read("""{"scenarioFormatVersion":1,"scenario":"s","requiredControls":[],"controls":{"save":{"ellipsisAllowed":true}}}""").PolicyFor("save"));
        // 明寫 required 也是 required
        Assert.Equal(TextContrast.Required,
            Read("""{"scenarioFormatVersion":1,"scenario":"s","requiredControls":[],"controls":{"save":{"textContrast":"required"}}}""").PolicyFor("save"));
    }

    /// <summary>五個值都讀得出來，而且拼法跟上游綱要逐字相同。</summary>
    [Theory]
    [InlineData("required", TextContrast.Required)]
    [InlineData("non-text", TextContrast.NonText)]
    [InlineData("exempt-inactive", TextContrast.ExemptInactive)]
    [InlineData("exempt-decorative", TextContrast.ExemptDecorative)]
    [InlineData("exempt-logotype", TextContrast.ExemptLogotype)]
    public void EveryValueTheSchemaAllowsIsRead(string value, TextContrast expected)
    {
        var list = Read(ListWith(value));
        Assert.Equal(expected, list.PolicyFor("save"));
    }

    /// <summary>
    /// ⚠ **認不得的值是輸入錯誤（exit 2），不是「當成沒寫」。**
    ///
    /// 往嚴格那邊錯在這裡**不是**沒事：審查者核准的豁免被安靜丟掉、閘門照樣開火 =
    /// 一個關不掉的假警報，而那種閘門會被關掉（憲法第 4 條）。而且打錯一個字就退回最嚴的門檻，
    /// 使用者沒有任何線索知道發生了什麼 —— 報告上那一筆 fail 看起來跟真的一模一樣。
    /// </summary>
    [Theory]
    [InlineData("exempt")]            // 三種 exempt 刻意不收斂成一個，所以這個也不認
    [InlineData("exempt-brand")]      // 近似但不存在
    [InlineData("Required")]          // 大小寫
    [InlineData("non text")]          // 少了連字號
    [InlineData("")]
    public void AValueThisVersionDoesNotKnowIsAnInputError(string value)
    {
        var json = ListWith(value);
        var error = Assert.Throws<InvalidDataException>(() => Read(json));
        Assert.Contains("textContrast", error.Message, StringComparison.Ordinal);
        // 訊息要列出這個版本認得哪些 —— 「不認得」自己是一句沒有內容的話
        Assert.Contains("exempt-logotype", error.Message, StringComparison.Ordinal);
    }

    /// <summary>非字串（寫成布林、數字、物件）也是輸入錯誤。</summary>
    [Fact]
    public void ANonStringPolicyIsAnInputError() =>
        Assert.Throws<InvalidDataException>(() =>
            Read("""{"scenarioFormatVersion":1,"scenario":"s","requiredControls":[],"controls":{"save":{"textContrast":true}}}"""));

    /// <summary>
    /// ⚠ **別支工具的鍵刻意不碰，連「不認得的鍵」都不檢查** —— 同 <c>requiredRules</c> 的理由：
    /// 一張表四支共用，讀不懂就拒收的話，XamlFit 加一個新的政策鍵就讓這支整個不跑了。
    ///
    /// ⚠ 代價是**「政策鍵打錯字」在這支工具裡看不見**（當成沒寫 → required，往嚴格那邊錯）。
    /// 擋它的是上游的 <c>scripts/scenario.mjs</c>（它認得全部四支的鍵，所以分得出打錯字與別支的鍵），
    /// 上游的 <c>tests/run.sh</c> 有一條專門釘這件事。**不要在這裡複製一份鍵的白名單。**
    /// </summary>
    [Fact]
    public void AnotherToolsPolicyKeysAreLeftAlone()
    {
        var list = Read("""
            {"scenarioFormatVersion":1,"scenario":"s","requiredControls":[],"controls":{"save":{"ellipsisAllowed":true,"singleLine":false,
             "textContrast":"non-text","somethingThisVersionHasNeverHeardOf":42}}}
            """);
        Assert.Equal(TextContrast.NonText, list.PolicyFor("save"));
    }

    /// <summary>
    /// 清單宣告了政策、這次紀錄裡卻沒有那個控制項 —— **不是錯誤**（一張清單涵蓋多份紀錄是正常的），
    /// 但要說得出來：一條沒人用到的豁免，等於一條 review 的時候沒有人會注意到它該不該移除的豁免。
    /// </summary>
    [Fact]
    public void APolicyForAControlThatIsNotHereIsReported()
    {
        var list = Read("""
            {"scenarioFormatVersion":1,"scenario":"s","requiredControls":[],"controls":{"save":{"textContrast":"non-text"},
             "gone":{"textContrast":"exempt-logotype"}}}
            """);
        Assert.Equal(["gone"], list.PoliciesNotInRecording(["save", "cancel"]));
        Assert.Empty(list.PoliciesNotInRecording(["save", "gone"]));
    }
}
