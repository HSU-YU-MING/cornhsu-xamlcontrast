using System.Reflection;
using System.Text;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// 繁體中文輸出（`--lang zh-Hant`）。
///
/// **這裡真正要守的只有一條：漏翻不能靠人看出來。**
/// 報告裡大半的句子只在某個計數器非零時才印（剖析錯誤、不是 WPF 的檔、palette 退化、
/// baseline、非預設門檻…），所以拿示範專案跑一次根本印不出來 —— 用眼睛看永遠看不到那些。
///
/// 做法是**掃原始碼**：每一個走 <c>Lang.Note</c>／<c>Lang.Message</c> 的字串字面值，
/// 都必須在 <see cref="Zh"/> 的表裡找得到一條。加一句忘了翻，這條測試就紅。
/// 少了這道，只有讀中文的使用者會看到那一行是英文，而他們會以為它本來就是英文。
/// （同樣的掃法在 XamlFit 寫的時候抓到四處真的沒翻。）
///
/// ⚠ **JSON、SARIF、MSBuild 診斷與用法錯誤訊息刻意不翻**（見 <see cref="Lang"/>）。
/// 等寬表格那幾列也不翻：欄名是識別字，而中文是雙寬字 —— 翻了對齊就壞了。
/// </summary>
public class ChineseTests
{
    /// <summary>會翻的檔。加一個新的輸出寫手就要加進來，不然它的句子沒人守。</summary>
    private static readonly string[] Translated =
    [
        "src/XamlContrast.Core/Report.cs",
        "src/XamlContrast.Core/Report.Html.cs",
        "src/XamlContrast.Core/Report.MeasuredHtml.cs",
        "src/XamlContrast.Cli/Program.cs",
        "src/XamlContrast.Cli/Measured.cs",
    ];

    /// <summary>偵測描述是這兩個檔組的 —— 它們不走 `L.Note`，翻譯在輸出時以片段比對做。</summary>
    private static readonly string[] Detectors =
    [
        "src/XamlContrast.Core/PaletteDetector.cs",
        "src/XamlContrast.Core/LibraryThemes.cs",
        "src/XamlContrast.Core/WinUiTheme.cs",
    ];
    [Fact]
    public void Every_sentence_routed_through_the_translator_has_chinese()
    {
        var root = RepoRoot();
        var checkedCount = 0;
        var missing = new List<string>();

        foreach (var relative in Translated)
        {
            var text = File.ReadAllText(Path.Combine(root, relative));
            foreach (var call in Calls(text, ".Note("))
                foreach (var english in Templates(call))
                {
                    checkedCount++;
                    if (!Zh.TryNote(english, out _)) missing.Add($"{Path.GetFileName(relative)}: {english}");
                }
            foreach (var call in Calls(text, ".Message("))
                foreach (var english in Templates(call))
                {
                    checkedCount++;
                    if (!Zh.TryMessage(english, out _)) missing.Add($"{Path.GetFileName(relative)}: {english}");
                }
        }

        if (missing.Count > 0)
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "xamlcontrast-miss.txt"), missing);
        Assert.True(checkedCount >= 90, $"only {checkedCount} sentences were found -- did the wiring change shape?");
        Assert.Empty(missing);
    }

    [Fact]
    public void Every_invalid_ignore_warning_has_chinese()
    {
        // 這幾句是 `Auditor` 組的（前面接 file:line），所以走片段比對。
        var root = RepoRoot();
        var text = File.ReadAllText(Path.Combine(root, "src/XamlContrast.Core/Auditor.cs"));
        var checkedCount = 0;
        var missing = new List<string>();
        foreach (var call in Calls(text, "return (null, "))
            foreach (var english in Templates(call))
            {
                checkedCount++;
                if (!Zh.TryMessage(english, out _)) missing.Add(english);
            }
        Assert.True(checkedCount >= 3, $"only {checkedCount} warnings were found -- did IgnoreStateOf change shape?");
        Assert.Empty(missing);
    }

    [Fact]
    public void Every_palette_description_has_chinese()
    {
        // 色盤偵測的描述是每份報告的**第一行**，而它是 `PaletteDetector` 組的（不是寫手寫的）。
        // 它也進 JSON（`paletteDetail`），所以存的那份永遠是英文，翻譯在輸出的那一刻做（走片段比對）。
        // 偵測路徑有十幾條，而其中大半要特定專案形狀才踏得到 —— 用眼睛看一定漏。
        var root = RepoRoot();
        var checkedCount = 0;
        var missing = new List<string>();
        foreach (var relative in Detectors)
        {
            var text = File.ReadAllText(Path.Combine(root, relative));
            // `Description = …` 是描述本體；另外兩個是「補進來的是什麼」那幾個名詞，
            // 它們被塞進描述的一個洞裡（`Note` 的 what 參數、函式庫表裡那一格）。
            // ⚠ 這份名單是手維護的：**新增一個組描述的地方就要加進來**。
            //   用法錯誤的訊息（palette.csharpFile 讀不到…）刻意不在裡面 —— 那些一律英文。
            var sources = Assignments(text, "Description = ")
                .Concat(Assignments(text, "note = "))      // scopeNote 也吃到
                .Concat(Assignments(text, "accent = "))
                .Concat(Assignments(text, "what = "))
                .Concat(Assignments(text, "=> "))          // ConflictNote／InvalidNote 是運算式主體
                .Concat(Calls(text, "Note("))
                .Concat(Calls(text, "new(ThemeLibraries."));
            foreach (var statement in sources)
                foreach (var english in Templates(statement))
                {
                    checkedCount++;
                    if (!Zh.TryMessage(english, out _)) missing.Add($"{Path.GetFileName(relative)}: {english}");
                }
        }
        if (missing.Count > 0)
            File.WriteAllLines(Path.Combine(Path.GetTempPath(), "xamlcontrast-miss-palette.txt"), missing);
        Assert.True(checkedCount >= 10, $"only {checkedCount} descriptions were found -- did the detector change shape?");
        Assert.Empty(missing);
    }
    /// <summary>
    /// 真的跑一次示範專案，兩個語言各看一遍。上面那幾條掃原始碼，這一條看**輸出**：
    /// 接線斷掉（CLI 沒把語言傳給寫手）時原始碼掃得過，但輸出一個字都不會變。
    /// </summary>
    [Fact]
    public void The_chinese_report_really_comes_out_in_chinese()
    {
        var demo = Repo.PathOf("samples/demo");
        var md = Path.Combine(Path.GetTempPath(), $"xc-zh-{Guid.NewGuid():N}.md");
        var html = Path.ChangeExtension(md, ".html");
        try
        {
            var zh = Cli.Run(demo, "--lang", "zh-Hant", "--md", md, "--html", html);
            Assert.Equal(1, zh.Exit);           // 示範專案是刻意做壞的，語言不影響判定
            var zhMd = File.ReadAllText(md);
            var zhHtml = File.ReadAllText(html);

            foreach (var english in EnglishProse)
            {
                Assert.DoesNotContain(english, zh.Out, StringComparison.Ordinal);
                Assert.DoesNotContain(english, zhMd, StringComparison.Ordinal);
            }
            Assert.Contains("文字疊底的配對", zh.Out, StringComparison.Ordinal);
            Assert.Contains("組配對低於門檻", zh.Out, StringComparison.Ordinal);
            Assert.Contains("WCAG 對比度稽核", zhMd, StringComparison.Ordinal);
            Assert.Contains("不通過", zhMd, StringComparison.Ordinal);
            Assert.Contains("文字疊底的配對", zhHtml, StringComparison.Ordinal);

            // 判定代號是識別字，中文報告裡照舊是它們本來的樣子
            Assert.Contains("light-fails", zh.Out, StringComparison.Ordinal);
            Assert.Contains("both-low", zh.Out, StringComparison.Ordinal);

            // 不給 --lang 就是英文，一個字都不該變
            var en = Cli.Run(demo);
            Assert.Equal(1, en.Exit);
            foreach (var english in EnglishProse)
                Assert.Contains(english, en.Out, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(md);
            File.Delete(html);
        }
    }

    /// <summary>示範專案真的印出來的英文句子。中文那一跑裡一句都不該剩。</summary>
    private static readonly string[] EnglishProse =
    [
        "palette: ",
        "text-on-background pairs",
        "unresolved (colour bound at runtime",
        "exempted ",
        "below AA: ",
        "the palette itself is too weak",
        "pair(s) below threshold",
    ];

    [Fact]
    public void The_coverage_hint_has_no_carriage_returns()
    {
        // 提示是一段一條表地比對的，所以換行必須寫死 `\n` —— `AppendLine` 會在 Windows 給 CRLF，
        // 兩個平台的英文長得不一樣，表就只對得上其中一邊（而另一邊安靜地印英文）。
        var fx = new Fixture().File("Main.xaml", """
            <Window><TextBlock Foreground="#FFFFFF" Text="no ancestor background"/></Window>
            """);
        var hint = Report.CoverageHint(fx.Run());
        Assert.NotNull(hint);
        Assert.DoesNotContain("\r", hint, StringComparison.Ordinal);
        Assert.Contains("\n", hint, StringComparison.Ordinal);
        Assert.NotEqual(hint, Report.CoverageHint(fx.Run(), Lang.ZhHant));   // 中文真的換了
    }
    [Fact]
    public void The_machine_readable_writers_cannot_take_a_language()
    {
        // JSON、SARIF、MSBuild 刻意不翻：消費端不該需要先知道使用者挑了哪個語言。
        // 這一條不是看輸出，是看**簽章** —— 那三支寫手連收語言的參數都沒有，所以不可能吐中文。
        // 以後有人為了「對齊」給它們加一個 Lang 參數，這裡會先紅。
        foreach (var method in (string[])[nameof(Report.ToJson), nameof(Report.ToSarif), nameof(Report.ToMsBuild)])
        {
            var m = typeof(Report).GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(m);
            Assert.DoesNotContain(typeof(Lang), m!.GetParameters().Select(p => p.ParameterType));
        }

        // 反過來，三支會翻的寫手**要**收得到語言，不然 --lang 對它們沒作用。
        foreach (var method in (string[])[nameof(Report.ToConsole), nameof(Report.ToMarkdown), nameof(Report.ToHtml), nameof(Report.ToMeasuredHtml)])
        {
            var m = typeof(Report).GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(m);
            Assert.Contains(typeof(Lang), m!.GetParameters()
                .Select(p => Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType));
        }
    }

    [Fact]
    public void A_language_this_version_does_not_have_is_a_usage_error()
    {
        // 認不得就退回英文的話，使用者會以為翻譯沒做（而不是語言代號打錯）。
        Assert.Null(Lang.ById("de"));
        Assert.Null(Lang.ById("zh-hant"));   // 大小寫刻意嚴格：id 是介面，不是搜尋字串
        Assert.Null(Lang.ById("zh-TW"));
        Assert.Same(Lang.En, Lang.ById("en"));
        Assert.Same(Lang.ZhHant, Lang.ById("zh-Hant"));
    }

    [Fact]
    public void An_unknown_sentence_stays_as_it_is()
    {
        // 翻不到就照英文印，不要交出一句半中半英的話，也不要丟例外。
        const string odd = "something this version of the tool never writes";
        Assert.False(Zh.TryNote(odd, out _));
        Assert.Equal(odd, Zh.Note(odd));
        Assert.False(Zh.TryMessage(odd, out _));
        Assert.Equal(odd, Zh.Message(odd));
        Assert.Equal("", Zh.Message(""));
    }

    // ================= 小工具（形狀同 XamlFit 的 ChineseTests）=================

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "samples", "shared-screens")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new DirectoryNotFoundException("samples/shared-screens");
    }

    /// <summary>
    /// 原始碼裡 <paramref name="name"/> 開頭的每一次呼叫，連同它的引數（括號配對，字串裡的括號不算）。
    /// </summary>
    private static IEnumerable<string> Calls(string source, string name)
    {
        for (var at = source.IndexOf(name, StringComparison.Ordinal); at >= 0;
             at = source.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            var i = at + name.Length;
            var start = i;
            var depth = 1;
            var inString = false;
            var escape = false;
            for (; i < source.Length; i++)
            {
                var c = source[i];
                if (escape) { escape = false; continue; }
                if (c == '\\' && inString) { escape = true; continue; }
                if (c == '"') { inString = !inString; continue; }
                if (inString) continue;
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0) break;
            }
            if (i < source.Length) yield return source[start..i];
        }
    }

    /// <summary>
    /// 原始碼裡 <paramref name="name"/> 開頭的每一次**賦值**，連同它的值（到深度 0 的 `;` 或 `,` 為止）。
    /// 資料物件的初始化式裡那一行是以 `,` 結尾的，所以兩種都要收。
    /// </summary>
    private static IEnumerable<string> Assignments(string source, string name)
    {
        for (var at = source.IndexOf(name, StringComparison.Ordinal); at >= 0;
             at = source.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            var start = at + name.Length;
            var i = start;
            var depth = 0;    // 字串外面的括號
            var holes = 0;    // 字串**裡面**的插值洞（`{…}` 裡有自己的引號與逗號）
            var inString = false;
            var escape = false;
            for (; i < source.Length; i++)
            {
                var c = source[i];
                if (escape) { escape = false; continue; }
                if (inString)
                {
                    if (c == '\\') { escape = true; continue; }
                    if (c == '{') { holes++; continue; }
                    if (c == '}') { if (holes > 0) holes--; continue; }
                    if (c == '"' && holes == 0) inString = false;
                    continue;
                }
                if (c == '"') { inString = true; holes = 0; continue; }
                if (c is '(' or '{' or '[') depth++;
                else if (c is ')' or '}' or ']') { if (depth == 0) break; depth--; }
                else if ((c == ';' || c == ',') && depth == 0) break;
            }
            yield return source[start..i];
        }
    }
    /// <summary>
    /// 一次呼叫裡要查的英文句子。一次呼叫可能有好幾句（三元運算子的兩支），
    /// 而一句也可能被 <c>+</c> 拆成好幾段字面值，所以用「從頭貪婪取最長能翻的一段」把它們切開。
    /// ⚠ 不要改成「每一段各自是一句」：拆開之後每一段都短，短句很容易誤中別的條目。
    /// ⚠ 字母數的門檻要套在**整句**上，不是每一段 —— 後半段可能只有一兩個字母。
    /// </summary>
    private static IEnumerable<string> Templates(string argument)
    {
        var parts = Literals(argument);
        for (var i = 0; i < parts.Count;)
        {
            var taken = 0;
            for (var n = parts.Count - i; n >= 1; n--)
            {
                var candidate = string.Concat(parts.GetRange(i, n));
                if (!Zh.TryNote(candidate, out _) && !Zh.TryMessage(candidate, out _)) continue;
                yield return candidate;
                taken = n;
                break;
            }
            if (taken > 0) { i += taken; continue; }
            // ⚠ 這一段不可能是句子就跳過，不要報成漏翻：**沒有空白**的是識別字、資源名或路徑，
            //   字母少於三個的是分隔符號（`", "`、`" "`）。英文句子一定有空白，所以這條不會放過真的漏翻。
            if (!parts[i].Contains(' ') || parts[i].Count(char.IsLetter) < 3) { i++; continue; }
            // 一段都翻不到：把剩下的整句交出去（報告裡會指名這一句）
            var rest = string.Concat(parts.GetRange(i, parts.Count - i));
            yield return rest;
            yield break;
        }
    }

    /// <summary>
    /// 引數裡的每一段字串字面值，<c>{…}</c> 的洞換成表裡用的 <c>@</c>。
    /// 巢狀的 <c>{…}</c> 裡面可能有自己的字串字面值（C# 11 允許），所以要照大括號深度跳過。
    /// </summary>
    private static List<string> Literals(string argument)
    {
        var parts = new List<string>();
        var sb = new StringBuilder();
        var inString = false;
        var braces = 0;
        for (var i = 0; i < argument.Length; i++)
        {
            var c = argument[i];
            if (!inString)
            {
                if (c == '"') { inString = true; braces = 0; }
                continue;
            }
            if (c == '\\' && i + 1 < argument.Length)
            {
                sb.Append(argument[i + 1] switch { 'n' => '\n', var other => other });
                i++;
                continue;
            }
            if (c == '"' && braces == 0)
            {
                inString = false;
                if (sb.Length > 0) { parts.Add(sb.ToString()); sb.Clear(); }
                continue;
            }
            if (c == '{')
            {
                if (i + 1 < argument.Length && argument[i + 1] == '{') { sb.Append('{'); i++; continue; }
                if (braces == 0) sb.Append('@');
                braces++;
                continue;
            }
            if (c == '}')
            {
                if (braces == 0 && i + 1 < argument.Length && argument[i + 1] == '}') { sb.Append('}'); i++; continue; }
                if (braces > 0) braces--;
                continue;
            }
            if (braces == 0) sb.Append(c);
        }
        return parts;
    }
}
