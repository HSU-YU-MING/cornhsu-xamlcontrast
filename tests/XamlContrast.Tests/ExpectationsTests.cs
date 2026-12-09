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
        {"scenario":"preferences","requiredControls":["save","cancel"],
         "requiredRules":{"XamlContrast":["text-contrast"],"XamlFit":["text-fits"]}}
        """;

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
    public void AListWithoutRequiredControlsSaysSo()
    {
        // ⚠ 這一格不能是例外或 exit 3：上游沒有綱要、也沒宣告那一段必填，拒收等於拒收合法的清單，
        //   而天天紅的閘門會被關掉（憲法第 4 條，同覆蓋率那條的理由）。
        var list = Read("""{"scenario":"preferences"}""");
        Assert.True(list.NamesNoRequiredControls);
        Assert.Empty(list.MissingFrom([]));
    }

    [Fact]
    public void AnEmptyRequiredControlsArrayCountsAsNamingNone()
    {
        // 寫了空陣列跟整段不寫，實際效果一樣：沒有東西在擋。不要讓前者看起來像「檢查過了」。
        Assert.True(Read("""{"scenario":"x","requiredControls":[]}""").NamesNoRequiredControls);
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
            {"scenario":"x","requiredRules":{"XamlContrast":["text-contrast","text-fits"]}}
            """);
        Assert.Equal(["text-fits"], list.UnsupportedRules());
    }

    [Theory]
    [InlineData("[]", "must be a JSON object")]
    [InlineData("""{"requiredControls":["a"]}""", "needs a string")]
    [InlineData("""{"scenario":""}""", "is empty")]
    [InlineData("""{"scenario":42}""", "needs a string")]
    [InlineData("""{"scenario":"x","requiredControls":"save"}""", "array of strings")]
    [InlineData("""{"scenario":"x","requiredControls":[7]}""", "array of strings")]
    [InlineData("""{"scenario":"x","requiredControls":[""]}""", "empty entry")]
    [InlineData("""{"scenario":"x","requiredRules":[]}""", "must be a JSON object")]
    [InlineData("""{"scenario":"x","requiredRules":{"XamlContrast":"r"}}""", "array of strings")]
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
}
