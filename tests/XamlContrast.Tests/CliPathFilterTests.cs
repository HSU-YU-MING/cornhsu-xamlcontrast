using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 路徑篩選（1.12 的 --exclude／--only、config 的 exclude）與 --config。四件套對齊的那三小項。
///
/// 守住的重點不是「篩得掉」，是**篩掉之後不會變成假通過**：
///   1. 篩的是走樹的清單、不是讀檔的清單 —— 排掉一份 brush 字典，剩下的檔照舊解析得出顏色
///      （反過來做會讓覆蓋率無聲崩掉，那是比沒有這個旗標更糟的事）。
///   2. --only 打錯路徑是 exit 2，不是 0 筆 finding 的 exit 0。
///   3. 把全部檔案篩光是 exit 3（結果不可信），不是 exit 0。
/// </summary>
public class CliPathFilterTests
{
    /// <summary>兩個畫面各一組 fail，加一份被別人用到的 brush 字典。</summary>
    private static Fixture TwoScreens() => new Fixture()
        .File("Views/Main.xaml", """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="main fails"/>
            </Grid>
            """)
        .File("Views/Legacy.xaml", """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="#FFFFFF">
              <TextBlock Foreground="#EFEFEF" Text="legacy fails"/>
            </Grid>
            """);

    /// <summary>真的主題配對（鍵集相同的深淺兩份）＋一個用它的畫面：1 組解得出來的 fail。
    /// ⚠ 色盤要成對、而且**每份至少 3 個鍵**（PaletteDetector 的 minKeys）才偵測得到 ——
    /// 單獨一份字典、或只有兩個鍵的一對，鍵一律解不出來，拿它當素材這組測試會永遠綠。</summary>
    private static Fixture ThemePair() => new Fixture()
        .File("Themes/DarkTheme.xaml", """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="Bg" Color="#121212"/>
              <SolidColorBrush x:Key="DimText" Color="#4A4A4A"/>
              <SolidColorBrush x:Key="Surface" Color="#1E1E1E"/>
            </ResourceDictionary>
            """)
        .File("Themes/LightTheme.xaml", """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <SolidColorBrush x:Key="Bg" Color="#FFFFFF"/>
              <SolidColorBrush x:Key="DimText" Color="#C8C8C8"/>
              <SolidColorBrush x:Key="Surface" Color="#F4F4F4"/>
            </ResourceDictionary>
            """)
        .File("Views/Main.xaml", """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="{DynamicResource Bg}">
              <TextBlock Foreground="{DynamicResource DimText}" Text="low contrast on purpose"/>
            </Grid>
            """);

    private static (int Exit, int Files, int Pairs, int Findings) RunJson(Fixture fx, params string[] extra)
    {
        var json = Path.Combine(fx.Root, "report.json");
        var r = Cli.Run([fx.Root, "--json", json, .. extra]);
        if (!File.Exists(json)) return (r.Exit, -1, -1, -1);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(json));
        var s = doc.RootElement.GetProperty("summary");
        return (r.Exit, s.GetProperty("files").GetInt32(), s.GetProperty("pairs").GetInt32(),
                doc.RootElement.GetProperty("findings").GetArrayLength());
    }

    [Fact] // 基準：兩個畫面都看、兩組 fail
    public void Without_a_filter_both_screens_are_audited()
    {
        using var fx = TwoScreens();
        Assert.Equal((1, 2, 2, 2), RunJson(fx));
    }

    [Fact]
    public void Only_one_file_audits_just_that_file()
    {
        using var fx = TwoScreens();
        Assert.Equal((1, 1, 1, 1), RunJson(fx, "--only", "Views/Main.xaml"));
    }

    [Fact] // 資料夾：底下全部。整段比對 —— Views 不會順便吃到 ViewsOld
    public void Only_a_folder_audits_everything_under_it()
    {
        using var fx = TwoScreens();
        fx.File("ViewsOld/Gone.xaml", """
            <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="#FFFFFF">
              <TextBlock Foreground="#F0F0F0" Text="not under Views"/>
            </Grid>
            """);
        Assert.Equal((1, 2, 2, 2), RunJson(fx, "--only", "Views"));
    }

    [Fact]
    public void Exclude_drops_the_files_whose_path_contains_it()
    {
        using var fx = TwoScreens();
        Assert.Equal((1, 1, 1, 1), RunJson(fx, "--exclude", "Legacy"));
    }

    [Fact] // 不分大小寫（Windows 上的 legacy\ 與 Legacy\ 是同一個目錄）
    public void Exclude_ignores_case()
    {
        using var fx = TwoScreens();
        Assert.Equal((1, 1, 1, 1), RunJson(fx, "--exclude", "legacy"));
    }

    [Fact] // 可重複
    public void Exclude_can_be_given_more_than_once()
    {
        using var fx = TwoScreens();
        var r = RunJson(fx, "--exclude", "Legacy", "--exclude", "Main");
        Assert.Equal(0, r.Files);
        Assert.Equal(3, r.Exit);   // 全部篩光 -> 結果不可信,不是通過
    }

    [Fact] // ⚠ 這一條是整組測試的重點：篩掉的是**走樹的清單**，色盤／Style／轉換器索引照舊掃全專案。
           // 反過來（連索引都篩）的話，排掉主題字典那個資料夾就讓用到它的顏色全部變 unresolved，
           // 覆蓋率無聲崩掉 —— 使用者以為自己只是少看一個資料夾。
           // 2026-12-10 實跑過三種形狀才確定這條測得到：單獨一份 ResourceDictionary 的鍵本來就解不出來
           // （色盤要成對才偵測得到），所以要用真的主題配對當素材，不然這個測試在修壞之後照樣綠。
    public void Excluding_the_theme_folder_does_not_make_the_palette_unresolvable()
    {
        using var fx = ThemePair();
        var before = RunJson(fx);
        Assert.Equal((1, 1, 1, 1), before);                              // 1 個畫面、1 組解得出來的配對
        Assert.Equal(before, RunJson(fx, "--exclude", "Themes"));        // 排掉色盤那層：一個數字都沒變
    }

    [Fact] // 具名 Style 在**定義處**檢查（避免同一個 Style 被每個用到它的元素各報一次）。
           // 所以排掉放共用樣式的資料夾，等於那些 Style 這次沒被稽核 —— 即使用到它們的畫面還在看。
           // 這不是 bug，是 --exclude 的字面意思；但它值得一條測試，因為「我只是不看 Shared」
           // 跟「Shared 裡每個 Style 都沒人檢查」是兩回事。數字會說出來：files 少、配對數少到 0 就 exit 3。
    public void Excluding_a_shared_styles_folder_stops_auditing_the_styles_defined_there()
    {
        using var fx = new Fixture()
            .File("Shared/Chrome.xaml", """
                <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
                  <Style x:Key="Hint" TargetType="TextBlock">
                    <Setter Property="Background" Value="#FFFFFF"/>
                    <Setter Property="Foreground" Value="#EEEEEE"/>
                  </Style>
                </ResourceDictionary>
                """)
            .File("Views/Main.xaml", """
                <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Background="#FFFFFF">
                  <TextBlock Style="{StaticResource Hint}" Text="styled from Shared"/>
                </Grid>
                """);

        Assert.Equal((1, 2, 1, 1), RunJson(fx));                  // 配對報在 Shared/Chrome.xaml（定義處）
        var after = RunJson(fx, "--exclude", "Shared");
        Assert.Equal(0, after.Pairs);                             // 那組配對跟著整個檔一起不看了
        Assert.Equal(3, after.Exit);                              // 0 組配對 -> 結果不可信，不是通過
    }

    [Fact] // 路徑打錯 -> 0 筆 finding -> exit 0 會是一個綠燈的假通過。宣告靜默失效一律要喊
    public void An_only_that_matches_nothing_is_an_input_error()
    {
        using var fx = TwoScreens();
        var r = Cli.Run(fx.Root, "--only", "Views/Dialogs");
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("--only matched no XAML file", r.Err);
        Assert.Contains("Views/Dialogs", r.Err);
        Assert.DoesNotContain("   at ", r.Err);
    }

    [Fact] // 對到的那個不會因為另一個沒對到就過關
    public void One_bad_only_among_good_ones_is_still_an_error()
    {
        using var fx = TwoScreens();
        var r = Cli.Run(fx.Root, "--only", "Views/Main.xaml", "--only", "Nope");
        Assert.Equal(2, r.Exit);
        Assert.Contains("'Nope'", r.Err);
        Assert.DoesNotContain("'Views/Main.xaml'", r.Err);
    }

    [Fact]
    public void Config_exclude_works_and_the_flag_adds_to_it()
    {
        using var fx = TwoScreens();
        fx.File(ToolConfig.FileName, """{ "exclude": ["Legacy"] }""");
        Assert.Equal((1, 1, 1, 1), RunJson(fx));                       // config 自己就生效
        Assert.Equal(0, RunJson(fx, "--exclude", "Main").Files);       // 旗標跟 config 取聯集
    }

    [Fact] // 空字串的 Contains 恆真：一個 "" 會把整個專案排掉，然後報告說「0 組配對」
    public void An_empty_exclude_in_the_config_is_a_config_error()
    {
        using var fx = TwoScreens();
        fx.File(ToolConfig.FileName, """{ "exclude": ["Legacy", ""] }""");
        var r = Cli.Run(fx.Root);
        Assert.Equal(2, r.Exit);
        Assert.Contains("exclude may not contain an empty string", r.Err);
    }

    [Fact] // config 不收 only：它是「這次只看哪裡」，寫進設定檔會變成報告裡看不出來的長期縮水
    public void The_config_file_cannot_set_only()
    {
        using var fx = TwoScreens();
        fx.File(ToolConfig.FileName, """{ "only": ["Views/Main.xaml"] }""");
        var r = Cli.Run(fx.Root);
        Assert.Equal(2, r.Exit);
        Assert.Contains("unknown property 'only'", r.Err);
    }

    [Fact]
    public void Config_reads_the_file_the_flag_points_at()
    {
        using var fx = TwoScreens();
        var elsewhere = Path.Combine(fx.Root, "ci", "strict.json");
        Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
        File.WriteAllText(elsewhere, """{ "exclude": ["Legacy"] }""");
        Assert.Equal((1, 1, 1, 1), RunJson(fx, "--config", elsewhere));
    }

    [Fact] // 指到的檔不在是輸入錯誤,不是「那就用預設值」—— 整份設定靜默失效,使用者以為換了一套標準
    public void A_config_path_that_does_not_exist_is_an_error()
    {
        using var fx = TwoScreens();
        var r = Cli.Run(fx.Root, "--config", Path.Combine(fx.Root, "nope.json"));
        Assert.Equal(2, r.Exit);
        Assert.Contains("config file not found:", r.Err);
        Assert.Contains("nope.json", r.Err);
    }

    [Fact] // 訊息要寫使用者真的指到的那個檔,不是預設檔名 —— 不然人會去看錯的檔案
    public void A_broken_config_names_the_path_it_was_read_from()
    {
        using var fx = TwoScreens();
        var elsewhere = Path.Combine(fx.Root, "ci", "broken.json");
        Directory.CreateDirectory(Path.GetDirectoryName(elsewhere)!);
        File.WriteAllText(elsewhere, "{ not json");
        var r = Cli.Run(fx.Root, "--config", elsewhere);
        Assert.Equal(2, r.Exit);
        Assert.Contains("broken.json is not valid JSON", r.Err);
        Assert.DoesNotContain(ToolConfig.FileName + " is not valid JSON", r.Err);
    }

    [Fact] // 畫面量測入口沒有 XAML 路徑可篩；默默忽略會讓人以為篩了
    public void The_measured_entry_rejects_the_path_filters()
    {
        foreach (var flag in new[] { "--exclude", "--only" })
        {
            var r = Cli.Run("--screen", "s.json", flag, "Views");
            Assert.Equal(2, r.Exit);
            Assert.Contains(flag, r.Err);
        }
    }
}
