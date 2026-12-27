using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using XamlContrast.Core;

namespace XamlContrast.Tests;

/// <summary>
/// GitHub Action（action.yml）與工具之間的接縫。Action 的 inputs 是 1.0 凍結面之一，
/// 而它的 jq 直接讀 JSON／SARIF 的欄位 —— CLAUDE.md：「改了 JSON 輸出的形狀 → 確認
/// action.yml 裡那幾段 jq 還讀得到欄位」。這裡把那一步變成自動的：從 action.yml 讀出
/// jq 用到的欄位與它組的旗標，對真的輸出驗一次（不需要 jq／bash，任何 OS 都跑得動）。
/// </summary>
public class ActionContractTests
{
    private static readonly string ActionYml = File.ReadAllText(Repo.PathOf("action.yml")).Replace("\r\n", "\n");

    private static AuditResult FailAndWarn()
    {
        using var fx = new Fixture();
        fx.File("Views/Main.xaml", """
            <Grid Background="#FFFFFF">
              <TextBlock Foreground="#EEEEEE" Text="fail"/>
              <TextBlock Foreground="#8A8A8A" Text="warn"/>
              <TextBlock Foreground="#111111" Text="ok"/>
            </Grid>
            """);
        return fx.Run();
    }

    [Fact] // 行內註記（::error file=…,line=…::…）的 jq 讀的每一個欄位，fail／warn 的 finding 上都要有；
           // 等級依 summary.failOn（gate 擋的是 error）與 findings[].baseline（既有債是 notice）
    public void AnnotationJqReadsFieldsTheJsonReportHas()
    {
        var program = Regex.Match(ActionYml, """jq -r --arg root "\$prefix" '(?<p>[^']+)'""").Groups["p"].Value;
        Assert.False(string.IsNullOrWhiteSpace(program), "action.yml 的註記 jq 找不到了 —— 改了寫法就同步更新這條測試的定位");

        var fields = Regex.Matches(program, @"\.(?<f>[A-Za-z]\w*)").Select(m => m.Groups["f"].Value).ToHashSet();
        Assert.Contains("findings", fields);
        Assert.Contains(".summary.failOn", program);
        fields.ExceptWith(["findings", "summary", "failOn"]);
        Assert.NotEmpty(fields);

        var root = JsonDocument.Parse(Report.ToJson(FailAndWarn())).RootElement;
        Assert.Equal(JsonValueKind.String, root.GetProperty("summary").GetProperty("failOn").ValueKind);
        var gated = root.GetProperty("findings").EnumerateArray()
            .Where(f => f.GetProperty("category").GetString() is "fail" or "warn").ToList();
        Assert.Equal(2, gated.Count);
        foreach (var f in gated)
            foreach (var field in fields)
                Assert.True(f.TryGetProperty(field, out _), $"action.yml 的 jq 讀 .{field}，但 findings 上沒有這個欄位");

        // jq 比對的 category 字面值要是工具真的會輸出的標籤
        var literals = Regex.Matches(program, @"\.category == ""(?<v>\w+)""").Select(m => m.Groups["v"].Value).ToHashSet();
        Assert.Equal(new HashSet<string> { "fail", "warn" }, literals);
        Assert.Contains(Report.CategoryLabel(Category.Fail), literals);
        Assert.Contains(Report.CategoryLabel(Category.Warn), literals);

        // gate 與 baseline 判定的字面值也要是工具真的會輸出的（docs/report.schema.json 的列舉）
        var schema = JsonDocument.Parse(File.ReadAllText(Repo.PathOf("docs/report.schema.json"))).RootElement.GetProperty("properties");
        string?[] EnumOf(JsonElement e) => e.GetProperty("enum").EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Null ? null : x.GetString()).ToArray();
        var gates = Regex.Matches(program, @"\$gate == ""(?<v>\w+)""").Select(m => m.Groups["v"].Value).ToList();
        Assert.NotEmpty(gates);
        Assert.All(gates, g => Assert.Contains(g, JsonReportContractTests.DocumentedValues(schema.GetProperty("summary").GetProperty("properties").GetProperty("failOn"))));
        var marks = Regex.Matches(program, @"\.baseline == ""(?<v>\w+)""").Select(m => m.Groups["v"].Value).ToList();
        Assert.NotEmpty(marks);
        Assert.All(marks, b => Assert.Contains(b, EnumOf(schema.GetProperty("findings").GetProperty("items").GetProperty("properties").GetProperty("baseline"))));
    }

    [Fact] // SARIF 路徑改寫（root 相對 → repo 相對）的 jq 指到的欄位，真的 SARIF 裡要有、而且是檔案路徑
    public void SarifRewriteJqTargetsTheUriTheReportCarries()
    {
        var path = Regex.Match(ActionYml, @"'\((?<p>\.runs[^)]*)\) \|=").Groups["p"].Value;
        Assert.Equal(".runs[].results[].locations[].physicalLocation.artifactLocation.uri", path);

        IEnumerable<JsonElement> current = [JsonDocument.Parse(Report.ToSarif(FailAndWarn(), "0.0.0")).RootElement];
        foreach (var seg in path.TrimStart('.').Split('.'))
        {
            var name = seg.TrimEnd('[', ']');
            current = current.Select(e => e.GetProperty(name)).ToList();
            if (seg.EndsWith("[]")) current = current.SelectMany(e => e.EnumerateArray()).ToList();
        }
        var uris = current.Select(e => e.GetString()).ToList();
        Assert.Equal(2, uris.Count);
        Assert.All(uris, u => Assert.Equal("Views/Main.xaml", u));
    }

    /// <summary>（GITHUB_WORKSPACE、working-directory、root、註記該有的路徑、SARIF 該有的 uri）。finding 的檔案是 Views/Main.xaml。</summary>
    public static TheoryData<string, string, string, string, string> RootSpellings()
    {
        const string linux = "/home/runner/work/App/App", windows = @"D:\a\App\App";
        var data = new TheoryData<string, string, string, string, string>();
        void Add(string workspace, string workingDirectory, string root, string file, string? uri = null) =>
            data.Add(workspace, workingDirectory, root, file, uri ?? file);

        Add(linux, ".", "src/MyApp", "src/MyApp/Views/Main.xaml");        // 預設 working-directory
        Add(linux, ".", "src/MyApp/", "src/MyApp/Views/Main.xaml");       // 結尾斜線
        Add(linux, "app", "src//MyApp", "app/src/MyApp/Views/Main.xaml"); // 重複斜線
        Add(linux, "./app/", "src", "app/src/Views/Main.xaml");           // 開頭 ./ + 接縫處的雙斜線
        Add(linux, "a//b", "c//d", "a/b/c/d/Views/Main.xaml");            // 不只收第一處
        // root 是 "."（XAML 就在 repo 頂層，常見寫法）：前綴要是空的，不能接出 "./Views/Main.xaml" 或 "/Views/Main.xaml"
        Add(linux, ".", ".", "Views/Main.xaml");
        Add(linux, ".", "src/.", "src/Views/Main.xaml");
        Add(linux, "./", "./src", "src/Views/Main.xaml");
        Add(linux, ".", "./app/./src", "app/src/Views/Main.xaml");
        // 1.9.0 以前都對不上：..、反斜線、workspace 底下的絕對路徑（root 或 working-directory）
        Add(linux, "build", "../src", "src/Views/Main.xaml");
        Add(linux, "build/ci", "../../src/../app", "app/Views/Main.xaml");
        Add(linux, "app", "..", "Views/Main.xaml");
        Add(linux, ".", "src/..hidden/...", "src/..hidden/.../Views/Main.xaml"); // 以點開頭的資料夾名不是 ..
        Add(linux, ".", linux + "/src", "src/Views/Main.xaml");
        Add(linux, ".", linux, "Views/Main.xaml");
        Add(linux, ".", linux + "/", "Views/Main.xaml");
        Add(linux, "app", linux + "/src", "src/Views/Main.xaml");         // root 絕對時 working-directory 不算
        Add(linux, linux + "/build", "../src", "src/Views/Main.xaml");
        Add(linux, ".", linux + "-other/src", "home/runner/work/App/App-other/src/Views/Main.xaml"); // 只是字首相同，不在 workspace 裡
        Add(windows, ".", @"src\App", "src/App/Views/Main.xaml");
        Add(windows, @".\build", @"..\src\App\", "src/App/Views/Main.xaml");
        Add(windows, ".", windows + @"\src", "src/Views/Main.xaml");
        Add(windows, ".", windows + "/src", "src/Views/Main.xaml");       // ${{ github.workspace }}/src
        Add(windows, ".", "D:/a/App/App/src", "src/Views/Main.xaml");
        Add(windows, windows, "src", "src/Views/Main.xaml");
        // SARIF 的 uri 是 URI：空白、%、#、中文要編碼，斜線不編；註記的 file 不是 URI，跳脫照 workflow command 的規格
        Add(linux, ".", "My App", "My App/Views/Main.xaml", "My%20App/Views/Main.xaml");
        Add(linux, "src", "../My App", "My App/Views/Main.xaml", "My%20App/Views/Main.xaml");
        Add(linux, ".", linux + "/My App", "My App/Views/Main.xaml", "My%20App/Views/Main.xaml");
        Add(linux, ".", "50% #1/中文", "50%25 #1/中文/Views/Main.xaml", "50%25%20%231/%E4%B8%AD%E6%96%87/Views/Main.xaml");
        return data;
    }

    [Theory] // 註記與 SARIF 改寫都把 working-directory + root 接成 workspace 相對前綴，再接上 finding 的
             // root 相對路徑。前綴沒收乾淨 GitHub 就對不上檔案 —— 註記標不到 PR 的行上、code scanning 對不到檔
             // （而且兩者都不報錯，是安靜地失效）。真的跑那兩步，jq 換成把 --arg 記下來的 stub：任何機器都跑得到
    [MemberData(nameof(RootSpellings))]
    public void ActionPrefixesFindingPathsIntoWorkspacePaths(string workspace, string workingDirectory, string root, string file, string uri)
    {
        _ = uri; // 編碼在 jq 程式裡，由 PathStepsWriteTheRepositoryPath 看
        foreach (var (step, report) in new[] { ("Annotate failing pairs", "xamlcontrast-report.json"), ("Upload SARIF to code scanning", "xamlcontrast.sarif") })
        {
            Assert.Matches(new Regex(@"^        XC_WORKDIR: \$\{\{ inputs\.working-directory \}\}$", RegexOptions.Multiline), Step(step));
            Assert.Matches(new Regex(@"^        XC_ROOT: \$\{\{ inputs\.root \}\}$", RegexOptions.Multiline), Step(step));
            var r = RunStep(step, new() { ["root"] = root, ["working-directory"] = workingDirectory }, stubJq: true,
                prepareTemp: t => File.WriteAllText(Path.Combine(t, report), "{}"), jobEnv: new() { ["GITHUB_WORKSPACE"] = workspace });
            Assert.True(r.Exit == 0, r.ToString());
            Assert.Equal($"root={file.Replace("%25", "%")[..^"Views/Main.xaml".Length]}\n", r.JqArgs);
        }
        Assert.Contains("file=\\(($root + .file) | vis | prop)", ActionYml);
        Assert.Contains("""|= (($root + .) | split("/") | map(@uri) | join("/"))""", ActionYml);
    }

    [JqTheory] // 同一件事用真的 jq 跑到底：印出來的註記與改寫後的 SARIF
    [MemberData(nameof(RootSpellings))]
    public void PathStepsWriteTheRepositoryPath(string workspace, string workingDirectory, string root, string file, string uri)
    {
        var result = FailAndWarn();
        StepRun Run(string step, string report, string content, Action<string>? inspect = null) =>
            RunStep(step, new() { ["root"] = root, ["working-directory"] = workingDirectory },
                prepareTemp: t => File.WriteAllText(Path.Combine(t, report), content), inspectTemp: inspect, jobEnv: new() { ["GITHUB_WORKSPACE"] = workspace });

        var a = Run("Annotate failing pairs", "xamlcontrast-report.json", Report.ToJson(result));
        Assert.True(a.Exit == 0, a.ToString());
        var lines = a.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.All(lines, l => Assert.Contains($" file={file},line=", l));

        var sarif = "";
        var s = Run("Upload SARIF to code scanning", "xamlcontrast.sarif", Report.ToSarif(result, "0.0.0"),
            t => sarif = File.ReadAllText(Path.Combine(t, "xamlcontrast.sarif")));
        Assert.True(s.Exit == 0, s.ToString());
        Assert.Equal([uri, uri], UrisOf(sarif));
    }

    private static List<string?> UrisOf(string sarif) =>
        [.. JsonDocument.Parse(sarif).RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray()
            .Select(x => x.GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString())];

    [Fact] // Action 把整條 uri 一起編碼，前提是 CLI 輸出的是原樣的路徑。CLI 哪天自己編碼，Action 就要改成只編前綴
           // （不然 %20 會變成 %2520）—— 這條紅了就是在提醒你
    public void TheCliWritesSarifPathsUnencoded()
    {
        using var fx = new Fixture().File("My Views/50% #1.xaml", """
            <Grid Background="#FFFFFF"><TextBlock Foreground="#EEEEEE" Text="x"/></Grid>
            """);
        Assert.Equal(["My Views/50% #1.xaml"], UrisOf(Report.ToSarif(fx.Run(), "0.0.0")));
    }

    /// <summary>action.yml 的 inputs：名稱 → (required, default)，值照 YAML 原文（含引號）。</summary>
    private static Dictionary<string, (string? Required, string? Default)> Inputs()
    {
        var inputs = new Dictionary<string, (string? Required, string? Default)>();
        string? current = null;
        var inInputs = false;
        foreach (var line in ActionYml.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line == "inputs:") { inInputs = true; continue; }
            if (!inInputs) continue;
            if (line.Length > 0 && !line.StartsWith(' ')) break; // 下一個頂層區段（runs:）
            if (Regex.Match(line, @"^  (?<n>[a-z-]+):\s*$") is { Success: true } n)
            {
                current = n.Groups["n"].Value;
                inputs[current] = (null, null);
            }
            else if (current is not null && Regex.Match(line, @"^    (?<k>required|default):\s*(?<v>.*)$") is { Success: true } kv)
            {
                var v = kv.Groups["v"].Value.Trim();
                inputs[current] = kv.Groups["k"].Value == "required"
                    ? (v, inputs[current].Default)
                    : (inputs[current].Required, v);
            }
        }
        return inputs;
    }

    [Fact] // inputs 的名稱、必填與預設值（凍結面）。改名、刪除、改預設都是破壞性變更 —— 這條紅了就是在提醒你。
           // 1.0：fail-on 預設 '' = 交給 config 的 failOn，沒有就是內建的 warn（0.x 是 'fail'，config 在 Action 裡蓋不掉）；
           // ＋min-coverage（'' = config 的 minCoverage，沒有就是 50）
    public void ActionInputsArePinned()
    {
        Assert.Equal(new Dictionary<string, (string?, string?)>
        {
            ["root"] = ("true", null),
            ["working-directory"] = ("false", "'.'"),
            ["version"] = ("false", "''"),
            ["fail-on"] = ("false", "''"),
            ["min-coverage"] = ("false", "''"),
            ["baseline"] = ("false", "''"),
            ["strict-palette"] = ("false", "'false'"),
            ["comment"] = ("false", "'true'"),
            ["upload-report"] = ("false", "'true'"),
            ["sarif"] = ("false", "'false'"),
            ["share-stats"] = ("false", "'true'"), // 1.1：'true' = 不表態（照工具的預設）；預設哪天改成主動同意，這一格不必跟著改
            ["artifact-name"] = ("false", "'xamlcontrast-report'"),
        }, Inputs());
    }

    [Fact] // 1.1 的 share-stats（PROTOCOL.md 第 3 節第 4 條）：false → 對 CLI 設 XAMLCONTRAST_SHARE_STATS=false，job summary 寫一行「關了」。
           // true（預設）什麼都不設 —— 呼叫端在 workflow／job 層設的 DO_NOT_TRACK、XAMLCONTRAST_SHARE_STATS 照樣傳到 CLI
           // （step 的 env: 會蓋掉同名的變數，所以那一行寫在 script 裡、只在 false 時 export）。input 的值不進 GITHUB_OUTPUT／ENV／PATH
    public void ShareStatsFalseTurnsTheToolsStatisticsOff()
    {
        Assert.Matches(new Regex(@"^        XC_SHARE_STATS: \$\{\{ inputs\.share-stats \}\}$", RegexOptions.Multiline), Step("Validate inputs"));
        Assert.Matches(new Regex(@"^        XC_SHARE_STATS: \$\{\{ inputs\.share-stats \}\}$", RegexOptions.Multiline), Step("Run audit"));
        Assert.DoesNotMatch(new Regex(@"^        XAMLCONTRAST_SHARE_STATS:", RegexOptions.Multiline), ActionYml);

        var off = RunStep("Run audit", new() { ["share-stats"] = "false" });
        Assert.True(off.Exit == 0, off.ToString());
        Assert.Equal("XAMLCONTRAST_SHARE_STATS=false DO_NOT_TRACK=<unset>\n", off.XcEnv);
        Assert.Equal("**XamlContrast** — anonymous usage statistics turned off (`share-stats: false`)\n", off.Summary);
        Assert.Equal("exit=0\n", off.Output);

        var on = RunStep("Run audit");
        Assert.Equal("XAMLCONTRAST_SHARE_STATS=<unset> DO_NOT_TRACK=<unset>\n", on.XcEnv);
        Assert.Equal("", on.Summary); // 送了的那一行由 CLI 寫（只有它知道送了沒），stub 不寫

        var inherited = RunStep("Run audit", jobEnv: new() { ["XAMLCONTRAST_SHARE_STATS"] = "false", ["DO_NOT_TRACK"] = "1" });
        Assert.Equal("XAMLCONTRAST_SHARE_STATS=false DO_NOT_TRACK=1\n", inherited.XcEnv);
        Assert.Equal("exit=0\n", inherited.Output);
    }

    [Fact] // 2026-12-26 攻擊面分析 F205：working-directory 路上有連結 → 2.6.0 起拒絕，而且註記要在 ::stop-commands:: 之前
           // 才會生效。CLI 看不出來（啟動時目前目錄已經是解析過的路徑），所以這一格只在 Action 裡
    public void AWorkingDirectoryThroughALinkIsRefusedBeforeTheAuditRuns()
    {
        const string Error = "::error title=XamlContrast::working-directory goes through a symbolic link or junction (app)";
        var linked = RunStep("Run audit", new() { ["working-directory"] = "app/sub" }, prepareTemp: temp =>
        {
            var workspace = Path.GetDirectoryName(temp)!;
            Directory.CreateDirectory(Path.Combine(workspace, "real", "sub"));
            LinkEnumerationTests.Link(Path.Combine(workspace, "app"), Path.Combine(workspace, "real"));
        });
        Assert.True(linked.Exit == 0, linked.ToString());   // step 自己不失敗：exit=2 交給最後的 Enforce gate
        Assert.Contains(Error, linked.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain("::stop-commands::", linked.Stdout, StringComparison.Ordinal);   // 稽核根本沒跑
        Assert.DoesNotContain("3.0 will refuse", linked.Stdout, StringComparison.Ordinal);
        Assert.Equal("exit=2\n", linked.Output);

        var real = RunStep("Run audit", new() { ["working-directory"] = "app/sub" }, prepareTemp: temp =>
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(temp)!, "app", "sub")));
        Assert.DoesNotContain("::error", real.Stdout, StringComparison.Ordinal);
        Assert.Equal("exit=0\n", real.Output);

        var dot = RunStep("Run audit");   // 預設 "."
        Assert.DoesNotContain("::error", dot.Stdout, StringComparison.Ordinal);
    }

    [Fact] // 提交後的安全審查：working-directory 寫成 workspace 底下的絕對路徑（github.workspace 加 /app）時也要查 ——
           // 第一版看到絕對路徑就整個不管。Windows 上前綴不分大小寫（runner 給的 RUNNER_OS 是 Windows）。
           // 第二輪：照字面比前綴會被 ..、重複斜線繞過，所以逐段走、.. 退一層
    public void AnAbsoluteWorkingDirectoryInsideTheWorkspaceIsCheckedToo()
    {
        using var ws = new Fixture();
        Directory.CreateDirectory(Path.Combine(ws.Root, "real", "sub"));
        LinkEnumerationTests.Link(Path.Combine(ws.Root, "app"), Path.Combine(ws.Root, "real"));
        var abs = Path.Combine(ws.Root, "app", "sub");
        var env = new Dictionary<string, string> { ["GITHUB_WORKSPACE"] = ws.Root };
        if (OperatingSystem.IsWindows()) { env["RUNNER_OS"] = "Windows"; abs = abs.ToUpperInvariant(); }
        try
        {
            var linked = RunStep("Run audit", new() { ["working-directory"] = abs }, jobEnv: env);
            Assert.Contains("::error title=XamlContrast::working-directory goes through a symbolic link or junction (app)", linked.Stdout,
                StringComparison.OrdinalIgnoreCase);   // 路徑照輸入的寫法印（Windows 上那一段是大寫）
            Assert.Equal("exit=2\n", linked.Output);

            // 照字面寫得不一樣、走到的是同一個連結（提交後的第二輪安全審查）：.. 繞回來、重複的斜線、. 那一段
            foreach (var shape in new[] { "real/../app/sub", "real//..//app//sub", "./app/./sub", Path.Combine(ws.Root, "real", "..", "app", "sub") })
            {
                var r = RunStep("Run audit", new() { ["working-directory"] = shape }, jobEnv: env);
                Assert.True(r.Output == "exit=2\n", $"{shape}:\n{r}");
            }

            var real = RunStep("Run audit", new() { ["working-directory"] = Path.Combine(ws.Root, "real", "sub") }, jobEnv: env);
            Assert.DoesNotContain("::error", real.Stdout, StringComparison.Ordinal);
            Assert.Equal("exit=0\n", real.Output);

            using var elsewhere = new Fixture();   // 真的在 workspace 外面：不歸這一格管
            var outside = RunStep("Run audit", new() { ["working-directory"] = elsewhere.Root }, jobEnv: env);
            Assert.Equal("exit=0\n", outside.Output);
        }
        finally { Directory.Delete(Path.Combine(ws.Root, "app")); }
    }

    [Fact] // 2.6.0 發版後的自動安全審查：step 寫了 working-directory: 的話，runner 在腳本開始之前就切進那個資料夾，
           // 上面那道連結檢查變成「先用、後查」（連結指到網路分享時，Windows runner 在檢查之前就連出去了）。
           // 這個測試的 harness 不照 working-directory: 切資料夾，所以先用、後查在這裡跑不出差別 —— 只能釘住寫法：
           // Run audit 不准有那一行，資料夾由腳本在檢查之後自己 cd 進去
    public void TheAuditStepEntersTheWorkingDirectoryOnlyAfterTheLinkCheck()
    {
        Assert.DoesNotMatch(new Regex(@"^      working-directory:", RegexOptions.Multiline), Step("Run audit"));
        var script = RunScript("Run audit");
        var check = script.IndexOf("if [ -L \"$p\" ]", StringComparison.Ordinal);
        var enter = script.IndexOf("cd -- \"$XC_WORKDIR\"", StringComparison.Ordinal);
        Assert.True(check > 0 && enter > check, "the cd into working-directory must come after the link walk");

        string? pwd = null;
        var real = RunStep("Run audit", new() { ["working-directory"] = "app/sub" },
            prepareTemp: temp => Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(temp)!, "app", "sub")),
            inspectTemp: temp => pwd = File.ReadAllText(Path.Combine(temp, "xc-pwd")).Trim());
        Assert.Equal("exit=0\n", real.Output);
        Assert.EndsWith("/app/sub", pwd, StringComparison.Ordinal);   // 稽核照舊在 working-directory 裡跑

        var missing = RunStep("Run audit", new() { ["working-directory"] = "no/such/folder" });
        Assert.True(missing.Exit == 0, missing.ToString());   // 同連結那一格：step 不失敗，exit=2 交給 Enforce gate
        Assert.Contains("::error title=XamlContrast::working-directory does not exist or cannot be entered", missing.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain("::stop-commands::", missing.Stdout, StringComparison.Ordinal);
        Assert.Equal("exit=2\n", missing.Output);
    }

    [Theory] // artifact-name（審查 1.0 B7，比照 Parity）：同一個 workflow run 用兩次時 artifact 名稱與 PR 留言標記會互撞。
             // 名稱會成為 artifact 名稱與留言標記的一部分（標記又拼進 jq 字串），所以只收 [A-Za-z0-9._-]、1～100 字、
             // 不能全是 .、不能以 - 開頭
    [InlineData("my report")]
    [InlineData("a/b")]
    [InlineData("...")]
    [InlineData("-x")]
    [InlineData("")]
    [InlineData("x\"y")]
    [InlineData("name\n::error::INJECTED")]
    public void ArtifactNameOutsideTheSafeCharsetIsRefused(string name)
    {
        var r = RunStep("Validate inputs", new() { ["artifact-name"] = name });
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains("artifact-name must be", r.Stdout);
        Assert.DoesNotContain("INJECTED", r.Stdout + r.Stderr);
    }

    [Fact]
    public void ArtifactNameLengthIsCapped()
    {
        Assert.Equal(0, RunStep("Validate inputs", new() { ["artifact-name"] = new string('a', 100) }).Exit);
        Assert.Equal(2, RunStep("Validate inputs", new() { ["artifact-name"] = new string('a', 101) }).Exit);
        Assert.Equal(0, RunStep("Validate inputs", new() { ["artifact-name"] = ".hidden_v2-1" }).Exit);
    }

    [Fact] // 同一個 job 呼叫兩次又開 sarif：code scanning 以 category 區分分析，兩次都沒給 category 會互相蓋掉（審查 1.0 最終驗證 S6）。
           // artifact-name 不是預設值時當成 category 傳；預設值照舊不給（既有使用者的分析類別不變）
    public void ArtifactNameBecomesTheSarifCategoryWhenSet()
    {
        Assert.Matches(new Regex(@"^        category: \$\{\{ inputs\.artifact-name != 'xamlcontrast-report' && inputs\.artifact-name \|\| '' \}\}$",
            RegexOptions.Multiline), Step("Upload SARIF"));
    }

    [Fact] // artifact-name 也是 PR 留言的標記：各名稱各自一則留言，同一個名稱反覆更新同一則。預設名稱的標記與 1.0 之前相同，
           // 既有的留言照樣被更新
    public void ArtifactNameKeysTheArtifactAndTheComment()
    {
        Assert.Matches(new Regex(@"^        name: \$\{\{ inputs\.artifact-name \}\}$", RegexOptions.Multiline), Step("Upload report"));
        var r = RunStep("Comment report on PR", new() { ["artifact-name"] = "app-dark.v2" }, prepareTemp: temp =>
            File.WriteAllText(Path.Combine(temp, "xamlcontrast-report.md"), "## report\n"));
        Assert.True(r.Exit == 0, r.ToString());
        // 找舊留言（審查 1.0 最終驗證，可接受項，比照 Parity）：--paginate（不分頁只看得到前 30 則，留言一多就找不到、每次都發新的）；
        // 只認 github-actions[bot] 自己的留言（任何人都能搶先貼一則以標記開頭的留言，不看作者就會去改那則）
        Assert.Contains("""api|--paginate|""", r.Calls);
        Assert.Contains("""--jq|.[] | select(.user.login == "github-actions[bot]" and (.body | startswith("<!-- app-dark.v2 -->"))) | .id|""", r.Calls);
        Assert.Contains("api|-X|POST|", r.Calls);
        var defaults = RunStep("Comment report on PR", prepareTemp: temp =>
            File.WriteAllText(Path.Combine(temp, "xamlcontrast-report.md"), "## report\n"));
        Assert.Contains("""startswith("<!-- xamlcontrast-report -->")""", defaults.Calls);
    }

    [Fact] // 1.8.2：報告超過留言上限時截在整行上。head -c 會把一行切在 code span 中間，收尾的反引號沒了，
           // 被切開的那段裡的 [文字](網址)、@帳號 就在 PR 留言裡生效（XamlFit 0.5.0 提交後的自動安全審查抓到，這裡是同一段）
    public void ATruncatedCommentEndsOnAWholeLine()
    {
        const string line = "| `[x](http://evil.example)` | `@someone` | 1.92:1 |\n";
        Assert.NotEqual(0, 60000 % line.Length);   // 切點要落在一行中間，舊的 head -c 才會出事
        var report = "## XamlContrast — WCAG contrast audit\n\n" + string.Concat(Enumerable.Repeat(line, 70000 / line.Length));
        string? posted = null;
        var r = RunStep("Comment report on PR", prepareTemp: temp =>
            File.WriteAllText(Path.Combine(temp, "xamlcontrast-report.md"), report),
            inspectTemp: temp => posted = File.ReadAllText(Path.Combine(temp, "xamlcontrast-comment.md")).Replace("\r\n", "\n"));
        Assert.True(r.Exit == 0, r.ToString());
        Assert.NotNull(posted);

        // 留言 = 標記一行 + 報告的前面幾個整行 + 截斷提示
        var afterMarker = posted![(posted.IndexOf('\n') + 1)..];
        var notice = afterMarker.IndexOf("\n\n<sub>⚠️ Report truncated", StringComparison.Ordinal);
        Assert.True(notice > 0, "沒有截斷提示");
        var body = afterMarker[..notice];
        Assert.EndsWith("\n", body);                                   // 停在整行上
        Assert.StartsWith(body, report, StringComparison.Ordinal);     // 一個字都沒改，只是少了後面
        Assert.InRange(body.Length, 60000 - line.Length, 60000);
    }

    [Fact] // 沒有 outputs（凍結的現況）。新增 output 是 1.x 的 minor —— 退出碼只是內部的 step output
    public void ThereAreNoOutputs() => Assert.DoesNotMatch(new Regex("^outputs:", RegexOptions.Multiline), ActionYml);

    [Fact] // Action 組給 CLI 的每一個旗標，CLI 都要認得：把所有 input 都打開時組出的參數陣列跑一次，不能是 exit 2
    public void EveryFlagTheActionPassesIsAcceptedByTheCli()
    {
        var script = Regex.Match(ActionYml, @"- name: Run audit[\s\S]*?xamlcontrast ""\$\{args\[@\]\}""").Value;
        Assert.False(string.IsNullOrEmpty(script), "action.yml 的 Run audit 步驟找不到了");
        var flags = Regex.Matches(script, @"--[a-z][a-z-]*").Select(m => m.Value).ToHashSet();
        // 新增 input → 新的旗標 → 這裡要同步（並在下面的實跑裡加上它）
        Assert.Equal(new HashSet<string> { "--json", "--md", "--html", "--sarif", "--fail-on", "--min-coverage", "--strict-palette", "--baseline" }, flags);

        using var fx = CliProjects.Passing().WithPalette();
        fx.File("baseline.json", $$"""{ "schemaVersion": 1, "keyVersion": {{Baseline.KeyVersion}}, "entries": [] }""");
        string P(string name) => Path.Combine(fx.Root, name);
        // 照 Action 的順序：旗標在前，root 接在 -- 後面
        var r = Cli.Run("--json", P("report.json"), "--md", P("report.md"), "--html", P("report.html"), "--sarif", P("report.sarif"),
                        "--fail-on", "warn", "--min-coverage", "0", "--strict-palette", "--baseline", P("baseline.json"), "--", fx.Root);
        Assert.True(r.Exit == 0, r.ToString());
        Assert.True(File.Exists(P("report.json")) && File.Exists(P("report.md")) && File.Exists(P("report.html")) && File.Exists(P("report.sarif")));
    }

    [Fact] // 1.1：HTML 報告與 JSON、Markdown 一樣寫在固定的 $RUNNER_TEMP 落點（不收 input、不拼使用者給的值），
           // 一起上傳成 artifact；同一個 job 前一次呼叫留下的那份先刪掉，不會被這一次的上傳撿去
    public void HtmlReportIsWrittenToTheFixedTempPathAndUploaded()
    {
        var audit = RunStep("Run audit");
        Assert.True(audit.Exit == 0, audit.ToString());
        Assert.Matches(new Regex(@"\|--html\|[^|]*/_temp/xamlcontrast-report\.html\|"), audit.Calls);
        Assert.Matches(new Regex(@"^          \$\{\{ runner\.temp \}\}/xamlcontrast-report\.html$", RegexOptions.Multiline), Step("Upload report"));

        var left = new List<string>();
        var validate = RunStep("Validate inputs", prepareTemp: t =>
        {
            foreach (var stale in new[] { "xamlcontrast-report.json", "xamlcontrast-report.md", "xamlcontrast-report.html", "xamlcontrast.sarif" })
                File.WriteAllText(Path.Combine(t, stale), "from an earlier call");
        }, inspectTemp: t => left.AddRange(Directory.EnumerateFiles(t, "xamlcontrast*")));
        Assert.True(validate.Exit == 0, validate.ToString());
        Assert.Empty(left);
    }

    // ---------- 1.0：input 一律經 env、先驗再用；工具版本跟著 action 的 major（照 Parity 的 ActionYmlTests）----------

    [Fact] // ${{ }} 是 shell 看到指令之前的字串替換：input 接到不可信的來源（例如 issue 內文）就變成 runner 上的指令。
           // run 區塊一律經 env 讀 input、事件欄位與 step output
    public void RunScriptsNeverInterpolateExpressionsDirectly()
    {
        var runBlocks = Regex.Matches(ActionYml,
                @"^(?<indent> +)run: (?:\|\n(?<body>(?:\k<indent> {2}.*\n|\n)*)|(?<line>.+)\n)", RegexOptions.Multiline)
            .Select(m => m.Groups["body"].Success && m.Groups["body"].Length > 0 ? m.Groups["body"].Value : m.Groups["line"].Value)
            .ToList();
        Assert.True(runBlocks.Count >= 7, $"只找到 {runBlocks.Count} 個 run: 區塊，解析可能壞了");
        Assert.All(runBlocks, body => Assert.DoesNotMatch(@"\$\{\{\s*(inputs\.|github\.event|steps\.)", body));
    }

    [Theory] // 沒給 version：裝這個 action 自己那個 major 的最新版（@v1 只跟隨 1.x —— 介面凍結的承諾）。
             // 0.x 不帶範圍，裝的是 NuGet 上最新的穩定版：下一個 major 一發佈，所有 @v1 的 workflow 就會跨過去。
             // "[2.*,3.0.0)" 取最高的 2.x 穩定版、而且不會越過 3.0.0（NuGet 的 "[2.0.0,3.0.0)" 會取最低的 2.0.0；
             // 光寫 "2.*"，在 NuGet 上還沒有穩定 2.x 時會裝到 3.0.0 —— 審查 1.0 B5 實測）
             // 1.8.3 起裝進 $RUNNER_TEMP/xamlcontrast-tool（--tool-path），不裝成全域工具：使用者自己裝過、同一個 job 呼叫兩次都不會失敗
    [InlineData("", "tool|install|--tool-path|$RUNNER_TEMP/xamlcontrast-tool|Cornhsu.XamlContrast|--version|[2.*,3.0.0)|\n")]
    [InlineData("1.0.0", "tool|install|--tool-path|$RUNNER_TEMP/xamlcontrast-tool|Cornhsu.XamlContrast|--version|1.0.0|\n")]
    public void InstallPassesTheVersionOrTheFloatingMajor(string version, string expected)
    {
        string temp = "";
        var path = "";
        var r = RunStep("Install XamlContrast", new() { ["version"] = version }, inspectTemp: t =>
        {
            temp = t.Replace('\\', '/');
            var f = Path.Combine(t, "github_path");
            path = File.Exists(f) ? File.ReadAllText(f).Trim() : "";
        });
        Assert.True(r.Exit == 0, r.ToString());
        Assert.Equal(expected, r.Calls.Replace(temp, "$RUNNER_TEMP"));
        // 後面的步驟靠 PATH 找到它（不是 $HOME/.dotnet/tools）
        Assert.Equal("$RUNNER_TEMP/xamlcontrast-tool", path.Replace(temp, "$RUNNER_TEMP"));
    }

    [Fact] // 2.5（2026-12-24 稽核）：`dotnet tool install` 從目前資料夾往上讀 nuget.config，而 workspace 是被稽核的分支 ——
           // PR 放一份 nuget.config 就能決定工具從哪個來源下載。裝的時候要在 $RUNNER_TEMP 底下一個空資料夾裡
    public void InstallRunsInAnEmptyFolderOutsideTheWorkspace()
    {
        string pwd = "", ls = "x";
        var r = RunStep("Install XamlContrast", inspectTemp: t =>
        {
            pwd = File.ReadAllText(Path.Combine(t, "dotnet-pwd")).Trim();
            ls = File.ReadAllText(Path.Combine(t, "dotnet-ls")).Trim();
        }, prepareTemp: t =>
        {
            // 上一次呼叫留下的東西不算「空」
            Directory.CreateDirectory(Path.Combine(t, "xamlcontrast-install"));
            File.WriteAllText(Path.Combine(t, "xamlcontrast-install", "nuget.config"), "<configuration/>");
        });
        Assert.True(r.Exit == 0, r.ToString());
        // Git Bash 的 pwd 是 /c/... 形式，只比結尾
        Assert.EndsWith("/_temp/xamlcontrast-install", pwd, StringComparison.Ordinal);
        Assert.Equal("", ls);
    }

    [Fact] // 同一個 job 第二次呼叫：上一次留下的資料夾要先清掉，否則 `dotnet tool install` 說「已經安裝」而失敗
    public void InstallClearsAnEarlierCallsFolder()
    {
        Assert.Contains("rm -rf -- \"$dir\"", Step("Install XamlContrast"));
        Assert.DoesNotContain("--global Cornhsu.XamlContrast", Step("Install XamlContrast"));
    }

    [Fact] // 鎖的 major = CHANGELOG 最新發佈版的 major。發 3.0.0 時這裡會紅，提醒把 action.yml 一起改成 "[3.*,4.0.0)"。
           // 範圍的上界要是下一個 major：審查者實測，NuGet 上還沒有穩定的 2.x 時，光寫 "2.*" 會裝到 3.0.0（審查 1.0 B5）
    public void TheFloatingMajorIsTheLatestReleasesMajor()
    {
        var floating = Regex.Match(Step("Install XamlContrast"), @"--version ""\[(?<major>\d+)\.\*,(?<next>\d+)\.0\.0\)""");
        Assert.True(floating.Success, "沒指定 version 時要用 \"[<major>.*,<major+1>.0.0)\" 鎖住 major");
        Assert.Equal(int.Parse(floating.Groups["major"].Value) + 1, int.Parse(floating.Groups["next"].Value));
        var latest = Regex.Match(File.ReadAllText(Repo.PathOf("CHANGELOG.md")), @"^## \[?(?<major>\d+)\.\d+\.\d+", RegexOptions.Multiline);
        Assert.True(latest.Success, "CHANGELOG.md 找不到版本標題");
        Assert.Equal(latest.Groups["major"].Value, floating.Groups["major"].Value);
        // ⚠⚠ `version` 那個輸入的**描述**也要講同一個 major，而它會顯示在 GitHub Actions 的 UI 上。
        //   2026-12-17 實際發生過：2.0 的時候兩份 README 都改對了，就這一行沒改 —— 它還寫著
        //   「omit for the latest 1.x … such as 1.0.0」，而第 135 行裝的是 `[2.*,3.0.0)`。
        //   行為是對的、說明是錯的，而**當時沒有任何東西在守這一行**（grep 過，0 筆）。
        //   跟 XamlA11y 的坑 127 同一個形狀：手寫的數字沒人守（坑 68／115）。
        //   釘在這裡而不是另開一條：這條測試已經握著唯一的真相源（安裝那行的範圍）。
        var desc = Regex.Match(ActionYml, @"version:\n    description: '(?<d>[^']*)'").Groups["d"].Value;
        Assert.False(string.IsNullOrWhiteSpace(desc), "action.yml 的 version 輸入找不到描述 —— 改了寫法就同步更新這條測試的定位");
        var m = floating.Groups["major"].Value;
        Assert.Contains($"latest {m}.x", desc, StringComparison.Ordinal);
        Assert.Contains($"such as {m}.0.0", desc, StringComparison.Ordinal);
        // ⚠ 兩份 README 教使用者「留空就裝最新的 2.x」，講的是同一件事、同一個真相源。
        //   那兩行同樣沒有東西在守（`verify-readme-sample.ps1` 凍的是示範輸出，不含這一段）。
        foreach (var readme in new[] { "README.md", "README.zh-Hant.md" })
        {
            var text = File.ReadAllText(Repo.PathOf(readme));
            var says = readme.EndsWith("zh-Hant.md", StringComparison.Ordinal) ? $"最新的 {m}.x" : $"latest {m}.x";
            Assert.Contains(says, text, StringComparison.Ordinal);
        }
    }

    [Theory] // 布林與列舉 input 先驗再用：0.x 的 `fail-on: Warn`、`strict-palette: True`、`sarif: yes` 都靜默變成預設值。
             // 未知值 → exit 2（與 CLI 的用法錯誤同一碼）並點名是哪個 input。
             // 帶換行的值一律拒絕：CLI／dotnet 的錯誤訊息會把它原樣印出，換行後的內容落在行首就成了 runner 會解析的
             // workflow command。訊息不印 input 本身
    [InlineData("fail-on", "Warn", "fail-on must be")]
    [InlineData("fail-on", "error", "fail-on must be")]
    [InlineData("strict-palette", "True", "strict-palette must be")]
    [InlineData("sarif", "yes", "sarif must be")]
    [InlineData("comment", "1", "comment must be")]
    [InlineData("upload-report", "", "upload-report must be")]
    [InlineData("share-stats", "False", "share-stats must be")]
    [InlineData("share-stats", "no", "share-stats must be")]
    [InlineData("share-stats", "", "share-stats must be")]
    [InlineData("min-coverage", "50%", "min-coverage must be")]
    [InlineData("min-coverage", "-1", "min-coverage must be")]
    [InlineData("version", "1.*\n::error title=x::INJECTED", "line break")]
    [InlineData("baseline", "baseline.json\r", "line break")]
    [InlineData("root", "src\n::add-mask::INJECTED", "line break")]
    [InlineData("working-directory", ".\n::warning::INJECTED", "line break")]
    // 以 - 開頭的 root：舊版直接當成 CLI 的旗標 —— root: --version 印版本、exit 0，什麼都沒稽核就綠燈（審查 1.0 A3）
    [InlineData("root", "--version", "root must not start with '-'")]
    [InlineData("root", "-weird", "root must not start with '-'")]
    [InlineData("baseline", "--strict-palette", "baseline must not start with '-'")]
    public void UnknownInputValuesFailBeforeAnythingRuns(string input, string value, string message)
    {
        var r = RunStep("Validate inputs", new() { [input] = value });
        Assert.True(r.Exit == 2, r.ToString());
        Assert.Contains(message, r.Stdout);
        Assert.DoesNotContain("INJECTED", r.Stdout + r.Stderr);
        Assert.Equal("", r.Calls);
    }

    [Theory]
    [InlineData("fail-on", "")]
    [InlineData("fail-on", "warn")]
    [InlineData("fail-on", "fail")]
    [InlineData("min-coverage", "")]
    [InlineData("min-coverage", "0")]
    [InlineData("min-coverage", "72.5")]
    [InlineData("strict-palette", "true")]
    [InlineData("sarif", "true")]
    [InlineData("comment", "false")]
    [InlineData("share-stats", "false")]
    [InlineData("version", "1.0.0")]
    public void ValidInputValuesPass(string input, string value)
    {
        var r = RunStep("Validate inputs", new() { [input] = value });
        Assert.True(r.Exit == 0, r.ToString());
    }

    [Fact] // fail-on／min-coverage 空白就不傳旗標（交給 config，沒有就是內建預設 warn／50）—— 0.x 的 fail-on 預設 'fail'、
           // 只在 warn 時才傳旗標：config 的 failOn 在 Action 裡永遠蓋不掉，--fail-on fail 也傳不出去
    public void AuditStepLeavesTheGateToTheConfigUnlessAnInputSetsIt()
    {
        var plain = RunStep("Run audit");
        Assert.True(plain.Exit == 0, plain.ToString());
        // root 永遠接在 -- 後面、放在最後：就算驗證漏掉，以 - 開頭的值也不會被當成旗標
        Assert.StartsWith("--json|", plain.Calls);
        Assert.EndsWith("|--|src/App|\n", plain.Calls);
        foreach (var flag in new[] { "--fail-on", "--min-coverage", "--strict-palette", "--sarif", "--baseline" })
            Assert.DoesNotContain(flag, plain.Calls);

        var all = RunStep("Run audit", new()
        {
            ["fail-on"] = "fail",
            ["min-coverage"] = "30",
            ["strict-palette"] = "true",
            ["sarif"] = "true",
            ["baseline"] = "xc-baseline.json",
        });
        foreach (var part in new[] { "|--fail-on|fail|", "|--min-coverage|30|", "|--strict-palette|", "|--sarif|", "|--baseline|xc-baseline.json|" })
            Assert.Contains(part, all.Calls);
    }

    [Fact] // 雙重防護（審查 1.0 最終驗證 S2）：CLI 的輸出包在一次性 token 的 ::stop-commands:: 裡 —— 就算 console 漏跳脫，
           // 那段期間 runner 也不解析任何 workflow command。token 每次都不同（固定的 token 可以被輸出內容提前關掉）
    public void AuditOutputIsFencedByStopCommands()
    {
        var a = RunStep("Run audit", stubExit: 1);
        var lines = a.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        var open = Regex.Match(lines[0], @"^::stop-commands::(?<t>[0-9a-f]{32})$");
        Assert.True(open.Success, a.ToString());
        Assert.Equal($"::{open.Groups["t"].Value}::", lines[^1]);
        Assert.Equal("exit=1\n", a.Output); // 退出碼照樣交給最後一步
        var b = RunStep("Run audit");
        Assert.NotEqual(lines[0], b.Stdout.Split('\n')[0].TrimEnd('\r'));
    }

    [Theory] // 稽核的退出碼原樣交給最後一步（先產報告與註記，最後才擋）；這一步本身不失敗
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AuditStepRecordsTheExitCodeForTheGate(int exit)
    {
        var r = RunStep("Run audit", stubExit: exit);
        Assert.True(r.Exit == 0, r.ToString());
        Assert.Equal($"exit={exit}\n", r.Output);
    }

    [Fact] // 註記是 workflow command，值要照 GitHub 的規格跳脫（審查 1.0 B6）：訊息跳脫 % \r \n，屬性值另外跳脫 : 與 ,。
           // 檔名裡一個逗號會把 file 屬性切斷；一個換行讓後面的內容落在行首，變成另一個 workflow command。
           // % 要最先跳脫（不然 %2C 的 % 會被再跳一次）。這條不需要 jq，任何機器都跑
    public void AnnotationValuesAreEscapedPerTheWorkflowCommandSpec()
    {
        var program = Regex.Match(ActionYml, """jq -r --arg root "\$prefix" '(?<p>[^']+)'""").Groups["p"].Value;
        Assert.Contains("""def esc: gsub("%"; "%25") | gsub("\r"; "%0D") | gsub("\n"; "%0A");""", program);
        Assert.Contains("""def prop: esc | gsub(":"; "%3A") | gsub(","; "%2C");""", program);
        Assert.Contains("file=\\(($root + .file) | vis | prop),line=", program);
        Assert.Matches(@"::\\\(""contrast .*"" \| vis \| esc\)""", program);
    }

    [Fact] // 看不見的字元（2026-12-25 資安掃描）：雙向覆寫 U+202E 能讓註記裡的檔名倒著顯示、零寬字元能把兩個不同的檔名
           // 印成一樣。CLI 的 Report.ConsoleSafe 早就換成 \uXXXX，註記這條路（jq 直接讀 JSON）之前沒有。
           // 這條看 jq 程式長得對不對（不需要 jq）；實跑在下一條
    public void AnnotationsSpellInvisibleCharactersOut()
    {
        var program = Regex.Match(ActionYml, """jq -r --arg root "\$prefix" '(?<p>[^']+)'""").Groups["p"].Value;
        Assert.Contains("def vis:", program);
        Assert.Contains("""test("^\\p{Cf}$")""", program);
        // 檔名與訊息兩處都要過 vis，而且在 workflow command 的跳脫之前（\r \n 留給 esc 照規格跳成 %0D %0A）
        Assert.Contains("| vis | prop)", program);
        Assert.Contains("| vis | esc)", program);
        foreach (var cp in new[] { "8232", "8233", "4447", "4448", "12644", "65440" })
            Assert.Contains($". == {cp}", program);
    }

    [JqFact] // 同一件事實跑一次：檔名裡的 U+202E、零寬空白、補充平面的標籤字元，在註記裡都要變成看得見的寫法
    public void AnnotationStepSpellsBidiAndZeroWidthCharactersOut()
    {
        using var fx = new Fixture().File("Views/Main.xaml", """
            <Grid Background="#FFFFFF"><TextBlock Foreground="#EEEEEE" Text="x"/></Grid>
            """);
        var report = JsonDocument.Parse(Report.ToJson(fx.Run())).RootElement.GetRawText()
            .Replace("\"Views/Main.xaml\"", "\"Views/a\\u202Eb\\u200Bc\\uDB40\\uDC41.xaml\"");
        var r = RunStep("Annotate failing pairs", new() { ["root"] = "src" }, prepareTemp: temp =>
            File.WriteAllText(Path.Combine(temp, "xamlcontrast-report.json"), report));
        Assert.True(r.Exit == 0, r.ToString());
        var line = r.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Single().TrimEnd('\r');
        Assert.StartsWith("::error file=src/Views/a\\u202Eb\\u200Bc\\U000E0041.xaml,line=1::contrast ", line);
        Assert.DoesNotContain("\u202E", line, StringComparison.Ordinal);
        Assert.DoesNotContain("\u200B", line, StringComparison.Ordinal);
    }

    [JqFact] // 同一件事實跑一次（GitHub 的 runner 都有 jq；這台機器沒有就略過）：含逗號、換行、% 的檔名與色值
    public void AnnotationStepEscapesCommasNewlinesAndPercentSigns()
    {
        using var fx = new Fixture().File("Views/My,View.xaml", """
            <Grid Background="#FFFFFF"><TextBlock Foreground="#EEEEEE" Text="x"/></Grid>
            """);
        var report = JsonDocument.Parse(Report.ToJson(fx.Run())).RootElement.GetRawText()
            .Replace("\"Views/My,View.xaml\"", "\"Views/My,Vi\\new.xaml\"")
            .Replace("\"fg\": \"#EEEEEE\"", "\"fg\": \"50%\\r\\n::error::INJECTED\"");
        // 只存在於一個主題的 finding（審查 1.0 最終驗證 S5，B3-3）：另一個主題的比值是 null，註記只印那一個主題，
        // 不印「null:1」也不印另一個主題
        var node = System.Text.Json.Nodes.JsonNode.Parse(report)!;
        var oneTheme = node["findings"]![0]!.DeepClone();
        oneTheme["file"] = "Themes/Dark.xaml";
        oneTheme["theme"] = "dark";
        oneTheme["ratioLight"] = null;
        node["findings"]!.AsArray().Add(oneTheme);
        report = node.ToJsonString();
        var r = RunStep("Annotate failing pairs", new() { ["root"] = "src" }, prepareTemp: temp =>
            File.WriteAllText(Path.Combine(temp, "xamlcontrast-report.json"), report));
        Assert.True(r.Exit == 0, r.ToString());
        var lines = r.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        Assert.Equal(2, lines.Count);
        Assert.StartsWith("::error file=src/Views/My%2CVi%0Aew.xaml,line=1::contrast ", lines[0]);
        Assert.Contains("fg=50%25%0D%0A::error::INJECTED", lines[0]);
        Assert.Contains(":1 dark / ", lines[0]);
        Assert.StartsWith("::error file=src/Themes/Dark.xaml,line=1::contrast ", lines[1]);
        Assert.Contains(":1 (dark theme only) (need 4.5)", lines[1]);
        Assert.DoesNotContain("null", lines[1]);
        Assert.DoesNotContain("light", lines[1].Replace("(dark theme only)", ""));
    }

    /// <summary>bash 跑得到 jq 才跑（GitHub 的 Linux／Windows／macOS runner 都有）；沒有就略過並說明。</summary>
    public sealed class JqFactAttribute : FactAttribute
    {
        public JqFactAttribute()
        {
            var exe = OperatingSystem.IsWindows() ? "jq.exe" : "jq";
            if (!(Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                    .Any(d => File.Exists(Path.Combine(d, exe))))
                Skip = "這台機器沒有 jq；GitHub 的 runner 有，CI 會跑這條";
        }
    }

    /// <summary><see cref="JqFactAttribute"/> 的 Theory 版。</summary>
    public sealed class JqTheoryAttribute : TheoryAttribute
    {
        public JqTheoryAttribute() => Skip = new JqFactAttribute().Skip;
    }

    /// <summary>一個 step（`    - name: …`）到下一個 step 之間的內容。</summary>
    private static string Step(string name)
    {
        var m = Regex.Match(ActionYml, $@"^    - name: {Regex.Escape(name)}\n(?<body>(?:(?!    - name: ).*\n)*)", RegexOptions.Multiline);
        Assert.True(m.Success, $"action.yml 找不到 step `{name}`");
        return m.Groups["body"].Value;
    }

    /// <summary>step 的 `run: |` 內容（去掉 8 格縮排）。</summary>
    private static string RunScript(string step)
    {
        var m = Regex.Match(Step(step), @"^      run: \|\n(?<body>(?:(?:        .*)?\n)*)", RegexOptions.Multiline);
        Assert.True(m.Success, $"step `{step}` 沒有 run: | 區塊");
        return string.Join("\n", m.Groups["body"].Value.Split('\n').Select(l => l.Length >= 8 ? l[8..] : l.TrimStart()));
    }

    /// <summary>bash：Linux/macOS 用 PATH 上的；Windows 用 Git Bash（從 PATH 上的 git.exe 反推，避開 System32 的 WSL 啟動器）。</summary>
    private static string BashPath()
    {
        if (!OperatingSystem.IsWindows()) return "bash";
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            if (File.Exists(Path.Combine(dir, "git.exe")))
                foreach (var relative in new[] { @"..\bin", "", @"..\..\bin" }) // Git\cmd、Git\bin、Git\mingw64\bin
                    if (Path.GetFullPath(Path.Combine(dir, relative, "bash.exe")) is var bash && File.Exists(bash)) return bash;
        var fallback = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files", "Git", "bin", "bash.exe");
        return File.Exists(fallback) ? fallback : throw new InvalidOperationException("找不到 Git Bash，這條測試需要它");
    }

    /// <summary>XcEnv：xamlcontrast 的 stub 被呼叫時看到的統計開關（每次一行）；Summary：$GITHUB_STEP_SUMMARY 的內容。</summary>
    private sealed record StepRun(int Exit, string Stdout, string Stderr, string Output, string Calls, string XcEnv = "", string Summary = "", string JqArgs = "")
    {
        public override string ToString() => $"exit {Exit}\n--- stdout\n{Stdout}\n--- stderr\n{Stderr}\n--- calls\n{Calls}\n--- xamlcontrast env\n{XcEnv}\n--- summary\n{Summary}";
    }

    /// <summary>
    /// 用 runner 的方式（bash -eo pipefail）跑一個 step 的 run 區塊。env 照那個 step 的 env: 區塊給：
    /// 沒指定的 input 用 action.yml 的預設值（root 給 src/App）。dotnet 與 xamlcontrast 換成 stub，
    /// 把收到的參數一行一筆記到 $RUNNER_TEMP/calls（xamlcontrast 回 <paramref name="stubExit"/>），
    /// xamlcontrast 另外記下它看到的 XAMLCONTRAST_SHARE_STATS／DO_NOT_TRACK（$RUNNER_TEMP/xc-env）。
    /// <paramref name="jobEnv"/>：呼叫端在 workflow／job 層設的環境變數（composite 的 step 會繼承）。
    /// <paramref name="stubJq"/>：jq 也換成 stub，把 --arg 的名稱與值記到 $RUNNER_TEMP/jq-args。
    /// <paramref name="inspectTemp"/>：bash 結束之後、暫存目錄刪掉之前看一眼 $RUNNER_TEMP。
    /// </summary>
    private static StepRun RunStep(string step, Dictionary<string, string>? inputs = null, int stubExit = 0, Action<string>? prepareTemp = null,
        Action<string>? inspectTemp = null, Dictionary<string, string>? jobEnv = null, bool stubJq = false)
    {
        var values = Inputs().ToDictionary(kv => kv.Key, kv => kv.Value.Default?.Trim('\'') ?? "");
        values["root"] = "src/App";
        foreach (var (k, v) in inputs ?? []) values[k] = v;

        using var dir = new Fixture();
        string Unix(string p) => p.Replace('\\', '/');
        var temp = Directory.CreateDirectory(Path.Combine(dir.Root, "_temp")).FullName;
        var output = Path.Combine(temp, "github_output");
        File.WriteAllText(output, "");
        var stub = $$"""
            dotnet() { printf '%s|' "$@" >> "$RUNNER_TEMP/calls"; printf '\n' >> "$RUNNER_TEMP/calls"; pwd > "$RUNNER_TEMP/dotnet-pwd"; ls -A > "$RUNNER_TEMP/dotnet-ls"; }
            gh() { printf '%s|' "$@" >> "$RUNNER_TEMP/calls"; printf '\n' >> "$RUNNER_TEMP/calls"; }
            xamlcontrast() {
              printf '%s|' "$@" >> "$RUNNER_TEMP/calls"; printf '\n' >> "$RUNNER_TEMP/calls"
              printf 'XAMLCONTRAST_SHARE_STATS=%s DO_NOT_TRACK=%s\n' "${XAMLCONTRAST_SHARE_STATS-<unset>}" "${DO_NOT_TRACK-<unset>}" >> "$RUNNER_TEMP/xc-env"
              pwd > "$RUNNER_TEMP/xc-pwd"
              return {{stubExit}}
            }

            """;
        if (stubJq)
            stub += """
                jq() {
                  while [ "$#" -gt 0 ]; do
                    if [ "$1" = --arg ]; then printf '%s=%s\n' "$2" "$3" >> "$RUNNER_TEMP/jq-args"; fi
                    shift
                  done
                }

                """;
        var script = Path.Combine(temp, "step.sh");
        File.WriteAllText(script, stub + RunScript(step));
        prepareTemp?.Invoke(temp);

        var psi = new ProcessStartInfo(BashPath())
        {
            WorkingDirectory = dir.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, // 中文 Windows 的預設是 Big5
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            UseShellExecute = false,
        };
        foreach (var a in new[] { "--noprofile", "--norc", "-eo", "pipefail", Unix(script) }) psi.ArgumentList.Add(a);
        psi.Environment["RUNNER_TEMP"] = Unix(temp);
        psi.Environment["GITHUB_OUTPUT"] = Unix(output);
        psi.Environment["GITHUB_PATH"] = Unix(Path.Combine(temp, "github_path"));
        psi.Environment["HOME"] = Unix(dir.Root);
        psi.Environment["GITHUB_WORKSPACE"] = dir.Root; // 跑測試的 runner 自己的那個不能漏進來
        var summary = Path.Combine(temp, "step_summary");
        File.WriteAllText(summary, "");
        psi.Environment["GITHUB_STEP_SUMMARY"] = Unix(summary);
        // 跑測試的機器自己的開關不能漏進來（runner 上 CI=true；開發者的 shell 可能設了 DO_NOT_TRACK）
        foreach (var name in new[] { "XAMLCONTRAST_SHARE_STATS", "CORNHSU_SHARE_STATS", "DO_NOT_TRACK" }) psi.Environment.Remove(name);
        foreach (var (k, v) in jobEnv ?? []) psi.Environment[k] = v;
        foreach (Match m in Regex.Matches(Step(step), @"^        (?<v>[A-Z_]+): \$\{\{ inputs\.(?<i>[a-z-]+) \}\}$", RegexOptions.Multiline))
            psi.Environment[m.Groups["v"].Value] = values[m.Groups["i"].Value];
        using var p = Process.Start(psi)!;
        var stdout = Cli.ReadToEndOnOwnThread(p.StandardOutput);
        var stderr = Cli.ReadToEndOnOwnThread(p.StandardError);
        Assert.True(p.WaitForExit(30_000), "bash 沒有在 30 秒內結束");
        inspectTemp?.Invoke(temp);
        string Text(string name) => Path.Combine(temp, name) is var f && File.Exists(f) ? File.ReadAllText(f).Replace("\r\n", "\n") : "";
        return new StepRun(p.ExitCode, stdout.Result, stderr.Result, File.ReadAllText(output).Replace("\r\n", "\n"),
            Text("calls"), Text("xc-env"), Text("step_summary"), Text("jq-args"));
    }
}
