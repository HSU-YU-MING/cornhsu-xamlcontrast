using XamlContrast.Cli;
using XamlContrast.Core;

// XamlContrast CLI — 靜態 XAML 對比度稽核，退出碼給 CI 當守門員。
//
// 退出碼契約（1.0 凍結；判定順序見 DecideExit 與 CLAUDE.md「退出碼契約與檢查順序」）：
//   0 通過 ／ 1 找到違規（低於 gate 的配對）／ 2 用法、設定或輸入檔錯誤 ／ 3 結果不可信
//   （0 組配對、--strict-palette 且色盤退化、覆蓋率低於下限、讀得進來的 XAML 檔低於同一個下限（2.5）——
//   「工具沒看到」與「看到了有問題」
//   在 CI 上的處置不同：前者要修設定，後者要修顏色。比照 Parity 的 exit 3）
// --push（實驗性，不在凍結面內）另有自己的兩個碼：0 送出、2 其他一切（見 Push.cs）
// 匿名使用統計（1.1，Stats.cs）在判定與所有輸出之後才送，送不出去不改退出碼、不改任何輸出

// 每一條沒有自己時限的正則的預設時限（2026-12-25 資安掃描）。被掃的檔案是不可信的輸入（PR 的分支），而正則掃的是
// 整份原始文字：已知會退化成二次方的那幾條都改成線性了，這一行是**最後一道**，讓漏掉的形狀變成 exit 2 而不是卡到
// CI 逾時。⚠ 一定要在任何正則被用到之前設（產生的正則在第一次使用時讀這個值）；10 秒對一次正常的比對是幾萬倍的餘裕
AppContext.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromSeconds(10));

var lang = Lang.En;   // --lang；預設英文（給程式讀的輸出一律不隨它變）
var showOk = false;
var showUnresolved = false;
string? failOnFlag = null;   // null = 用 config／內建預設（warn）
var strictPalette = false;
var failOnNewUnresolvedFlag = false; // 1.3：--baseline 模式下多出來的 unresolved 也擋（與 config 的 failOnNewUnresolved 取 OR）
double? minCoverage = null;   // null = 用 config／內建預設
string? jsonPath = null;
string? sarifPath = null;
string? mdPath = null;
string? htmlPath = null;
string? baselinePath = null;
string? writeBaselinePath = null;
string? root = null;
var doubleDash = false;
var msbuild = false;      // --msbuild（1.4）：另外印 MSBuild 標準診斷格式，給 Visual Studio 的錯誤清單（Report.ToMsBuild）
var statsPreview = false; // --stats-preview：印出這次會送的匿名統計、什麼都不送（Stats.cs）
// --screen（1.12）：讀畫面量測資料，評螢幕上實際畫出來的對比（見 Measured.cs）。可重複，一份畫面一個主題
List<string> screenPaths = [];
string? expectFingerprint = null;
string? expectationsPath = null;
// --config（1.12）：設定檔不在 root 旁邊時指給它。只有「指到的檔案不在」是錯誤，沒指就照舊找 root 旁邊那份
string? configPath = null;
// --rules（1.12）：印規則目錄就走，四件套對齊
var rules = false;
// --exclude／--only（1.12）：路徑篩選，四件套對齊。可重複
List<string> excludeFlags = [];
List<string> onlyFlags = [];
// --push（實驗性）：上傳既有的報告，不稽核
string? pushPath = null;
string? server = null;
string? commit = null;
string? branch = null;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--show-ok": showOk = true; break;
        case "--show-unresolved": showUnresolved = true; break;
        case "--strict-palette": strictPalette = true; break;
        case "--fail-on-new-unresolved": failOnNewUnresolvedFlag = true; break;
        case "--stats-preview": statsPreview = true; break;
        case "--msbuild": msbuild = true; break;
        // 可重複：同一個畫面的深色與淺色各一份。路徑必填、不得以 - 開頭（同 --json）
        case "--screen":
            if (i + 1 >= args.Length || args[i + 1].StartsWith('-')) { Say(Console.Error, "--screen needs a file path"); return 2; }
            screenPaths.Add(args[++i]);
            break;
        case "--config":
            if (OutputPath(args, i, "--config") is not { } cp) return 2;
            configPath = cp; i++;
            break;
        // 可重複。空字串擋掉：Contains("") 恆真，一個空值會把整個專案排掉、然後報告說「0 組配對」
        case "--exclude":
            if (FlagValue(args, i, "--exclude", "a path fragment") is not { } exv) return 2;
            if (exv.Length == 0) { Say(Console.Error, "--exclude needs a non-empty path fragment"); return 2; }
            excludeFlags.Add(exv); i++;
            break;
        case "--only":
            if (FlagValue(args, i, "--only", "a file or folder") is not { } onv) return 2;
            if (onv.Length == 0) { Say(Console.Error, "--only needs a file or folder"); return 2; }
            onlyFlags.Add(onv); i++;
            break;
        case "--expect-fingerprint":
            if (i + 1 >= args.Length || args[i + 1].StartsWith('-')) { Say(Console.Error, "--expect-fingerprint needs a file path"); return 2; }
            expectFingerprint = args[++i];
            break;
        case "--expectations":
            if (i + 1 >= args.Length || args[i + 1].StartsWith('-')) { Say(Console.Error, "--expectations needs a file path"); return 2; }
            expectationsPath = args[++i];
            break;
        case "--min-coverage":
            if (i + 1 >= args.Length ||
                !double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                                 System.Globalization.CultureInfo.InvariantCulture, out var mc) ||
                // ⚠ NaN 對任何比較都是 false：範圍檢查擋不住它，之後「覆蓋率 < NaN」也永遠不成立 →
                //   覆蓋率下限靜默失效。IsFinite 一併擋掉 Infinity
                !double.IsFinite(mc) || mc is < 0 or > 100)
            { Console.Error.WriteLine("--min-coverage takes a number between 0 and 100"); return 2; }
            minCoverage = mc; i++;
            break;
        case "--lang":
            // 認不得就 exit 2，不要默默退回英文 —— 那會讓使用者以為翻譯沒做。
            if (i + 1 >= args.Length || Lang.ById(args[i + 1]) is not { } picked)
            { Console.Error.WriteLine($"--lang must be one of: {Lang.Ids}"); return 2; }
            lang = picked; i++;
            break;
        case "--fail-on":
            if (i + 1 >= args.Length || args[i + 1] is not ("warn" or "fail"))
            { Console.Error.WriteLine("--fail-on takes 'warn' or 'fail'"); return 2; }
            failOnFlag = args[++i];
            break;
        case "--json":
            if (OutputPath(args, i, "--json") is not { } jp) return 2;
            jsonPath = jp; i++;
            break;
        case "--sarif":
            if (OutputPath(args, i, "--sarif") is not { } sp) return 2;
            sarifPath = sp; i++;
            break;
        case "--md":
            if (OutputPath(args, i, "--md") is not { } mp) return 2;
            mdPath = mp; i++;
            break;
        case "--html":
            if (OutputPath(args, i, "--html") is not { } hp) return 2;
            htmlPath = hp; i++;
            break;
        // 路徑必填（1.0）。⚠ 0.x 可省略（預設 xamlcontrast-baseline.json）：下一個字不以 - 開頭就被吃成路徑，
        //   `--baseline src/MyApp` 把 root 吃掉、root 落空，看起來只是 usage 錯誤
        case "--baseline":
            if (OutputPath(args, i, "--baseline") is not { } bp) return 2;
            baselinePath = bp; i++;
            break;
        case "--write-baseline":
            if (OutputPath(args, i, "--write-baseline") is not { } wbp) return 2;
            writeBaselinePath = wbp; i++;
            break;
        // 報告路徑的驗法與 --json 相同（必填、不得以 - 開頭）
        case "--push":
            if (OutputPath(args, i, "--push") is not { } pp) return 2;
            pushPath = pp; i++;
            break;
        case "--server":
            if (FlagValue(args, i, "--server", "a URL") is not { } sv) return 2;
            server = sv; i++;
            break;
        case "--commit":
            if (FlagValue(args, i, "--commit", "a commit SHA") is not { } cv) return 2;
            commit = cv; i++;
            break;
        case "--branch":
            if (FlagValue(args, i, "--branch", "a branch name") is not { } bv) return 2;
            branch = bv; i++;
            break;
        // 旗標到此為止：之後的字一律是位置參數（只收一個 root）。root 以 - 開頭時沒有別的寫法 ——
        // 舊版把 `--version` 這個目錄名當成旗標（印版本、exit 0，什麼都沒稽核）。Action 一律這樣傳 root（審查 1.0 A3）
        case "--":
            doubleDash = true;
            for (i++; i < args.Length; i++)
            {
                if (root is null) { root = args[i]; continue; }
                Say(Console.Error, $"unknown argument: {args[i]}");
                return 2;
            }
            break;
        case "-h" or "--help":
            PrintUsage(Console.Out);
            return 0;
        // --rules（1.12，四件套對齊）：印規則目錄就走，不掃任何東西，所以不需要掃描根。
        // 刻意是旗標不是子指令：裸的 rules 關鍵字會跟同名資料夾撞（第一個位置參數是掃描根），
        // 而命令列語法是 1.x 的凍結面 —— 加關鍵字要升 major。
        case "--rules":
            rules = true;
            break;
        case "--version":
            Console.WriteLine(ToolVersion() ?? "unknown");
            return 0;
        default:
            if (root is null && !args[i].StartsWith('-')) { root = args[i]; break; }
            Say(Console.Error, $"unknown argument: {args[i]}");
            return 2;
    }
}

// ⚠ 中文要印得出來得自己把輸出編碼設成 UTF-8。Windows 的主控台預設是 OEM 字碼頁
//   （CI 的 runner 是 437），中文整片變成 `?` —— **翻譯沒掉，是印的時候掉的**，
//   而且看起來像翻譯壞了。2026-12-10 在 GitHub 的 windows-latest 上實際踩到
//   （`The_chinese_report_really_comes_out_in_chinese` 抓到的，本機主控台剛好印得出來所以本機是綠的）。
//   只在真的挑了非英文時才動，英文那條路的輸出一個位元都不變（示範輸出的把關腳本凍著它）。
//   ⚠ 英文報告裡的 `—`、`⚠️` 在那種主控台上照舊會變成 `?` —— 那是 1.0 就在的事，不要夾帶在這裡修。
//   設不起來（輸出被導向、控制代碼關了）就吞掉：印得醜不能讓稽核失敗。
if (lang != Lang.En)
{
    try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); }
    catch (Exception) { /* 印得醜，但不改退出碼 */ }
}

// --rules：什麼都不掃，印完就走。放在最前面是因為它不需要掃描根 ——
// 使用者打這個就是還不知道要掃什麼，叫他先給一個路徑才能看規則表很沒道理。
// ⚠ 門檻會隨設定檔改，所以會讀設定檔：指了 --config 就讀那份，**沒指就讀目前資料夾的 xamlcontrast.config.json**
//   （有的話；這個入口沒有專案根），兩種都會標明門檻不是預設值。目前資料夾沒有設定檔才印預設。
// ⚠ 只收 --config 與 --lang（-h／--version 在解析時就走了）。其餘稽核輸入一律 exit 2：README 寫的是
//   「每一個稽核輸入都拒收、不是默默忽略」，而舊版只擋輸出與目標那幾個 —— `--rules --fail-on fail` 照樣 exit 0，
//   跟 --push 那條拒收的清單也對不上（2026-12-24 稽核）。四件套同一個做法。
if (rules)
{
    var other = new (bool Given, string Name)[]
    {
        (root is not null, "a project root"), (doubleDash && root is null, "--"),
        (jsonPath is not null, "--json"), (sarifPath is not null, "--sarif"),
        (mdPath is not null, "--md"), (htmlPath is not null, "--html"), (baselinePath is not null, "--baseline"),
        (writeBaselinePath is not null, "--write-baseline"), (pushPath is not null, "--push"),
        (failOnFlag is not null, "--fail-on"), (minCoverage is not null, "--min-coverage"),
        (strictPalette, "--strict-palette"), (failOnNewUnresolvedFlag, "--fail-on-new-unresolved"),
        (showOk, "--show-ok"), (showUnresolved, "--show-unresolved"),
        (excludeFlags.Count > 0, "--exclude"), (onlyFlags.Count > 0, "--only"),
        (screenPaths.Count > 0, "--screen"), (expectFingerprint is not null, "--expect-fingerprint"),
        (expectationsPath is not null, "--expectations"),
        (msbuild, "--msbuild"), (statsPreview, "--stats-preview"),
        (server is not null, "--server"), (commit is not null, "--commit"), (branch is not null, "--branch"),
    }.Where(x => x.Given).Select(x => x.Name).ToArray();
    if (other.Length > 0)
    {
        // 悄悄忽略更糟：打 `xamlcontrast . --rules --json r.json` 的人會以為報告寫出來了
        Say(Console.Error, $"--rules prints the rule catalogue and audits nothing — drop {string.Join(", ", other)}");
        return 2;
    }

    ToolConfig rulesConfig;
    try { rulesConfig = ToolConfig.Load(Environment.CurrentDirectory, configPath); }
    catch (ConfigException ex) { Say(Console.Error, ex.Message); return 2; }
    // ⚠ ── 與 ⚠ 在 OEM 字碼頁的主控台上會變亂碼（CI 的 runner 是 437）。這條路印完就 return，
    //   所以在這裡設 UTF-8 不會動到任何既有輸出的位元組；設不起來就吞掉，印得醜不改退出碼。
    try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); }
    catch (Exception) { /* 印得醜，但照舊 exit 0 */ }
    Rules.Print(Console.Out, rulesConfig.Thresholds, lang);
    return 0;
}

// --push 只上傳、不稽核：任何稽核的輸入都是用法錯誤。默默忽略的話，`--push r.json --fail-on fail` 看起來像
// 「套用 gate 再上傳」，實際上什麼都沒稽核、上傳的是檔案裡原本的判定
if (pushPath is not null)
{
    var auditInputs = new (bool Given, string Name)[]
    {
        (root is not null, $"the project root '{root}'"), (doubleDash && root is null, "--"),
        (jsonPath is not null, "--json"), (sarifPath is not null, "--sarif"), (mdPath is not null, "--md"), (htmlPath is not null, "--html"),
        (baselinePath is not null, "--baseline"), (writeBaselinePath is not null, "--write-baseline"),
        (failOnFlag is not null, "--fail-on"), (minCoverage is not null, "--min-coverage"),
        (strictPalette, "--strict-palette"), (failOnNewUnresolvedFlag, "--fail-on-new-unresolved"),
        (showOk, "--show-ok"), (showUnresolved, "--show-unresolved"),
        (statsPreview, "--stats-preview"), (msbuild, "--msbuild"),
        (configPath is not null, "--config"), (excludeFlags.Count > 0, "--exclude"), (onlyFlags.Count > 0, "--only"),
        (screenPaths.Count > 0, "--screen"), (expectFingerprint is not null, "--expect-fingerprint"),
        (expectationsPath is not null, "--expectations"),
    }.Where(x => x.Given).Select(x => x.Name).ToArray();
    if (auditInputs.Length > 0)
    {
        Say(Console.Error, $"--push uploads an existing report and does not audit — drop {string.Join(", ", auditInputs)} " +
                           "(run the audit with --json <file> first, then --push <file>)");
        return 2;
    }
    return Push.Run(pushPath, server, commit, branch);
}
if ((server, commit, branch) is not (null, null, null))
{
    Console.Error.WriteLine($"{(server is not null ? "--server" : commit is not null ? "--commit" : "--branch")} " +
                            "only works with --push <report.json> (experimental)");
    return 2;
}

// 畫面量測入口（1.12）。⚠ 這個入口的輸出面刻意很小：console、退出碼，以及 --html（2.7）。
// 機器讀的報告格式（JSON／SARIF／Markdown）與 baseline 都是凍結面，而量測結果的形狀跟靜態報告不一樣
// （沒有 XAML 的 file／line、沒有色盤、沒有深淺兩欄）—— 硬塞進去只有兩條路：拿假的欄位填（開工指令 3
// 明文禁止），或是把凍結的形狀分叉。兩個都比「這一段還沒做」糟。並用這些旗標一律是用法錯誤，不是默默忽略。
// HTML 是給人看的、不凍結（同 console），所以它有自己的一份版面（Report.ToMeasuredHtml），寫檔走同一支 TryWrite。
if ((expectFingerprint is not null || expectationsPath is not null) && screenPaths.Count == 0)
{
    Console.Error.WriteLine("--expect-fingerprint and --expectations only work with --screen <file>");
    return 2;
}
if (screenPaths.Count > 0)
{
    var notHere = new (bool Given, string Name)[]
    {
        (root is not null, $"the project root '{root}'"), (doubleDash && root is null, "--"),
        (jsonPath is not null, "--json"), (sarifPath is not null, "--sarif"), (mdPath is not null, "--md"),
        (baselinePath is not null, "--baseline"), (writeBaselinePath is not null, "--write-baseline"),
        (failOnNewUnresolvedFlag, "--fail-on-new-unresolved"), (strictPalette, "--strict-palette"),
        (showUnresolved, "--show-unresolved"), (statsPreview, "--stats-preview"), (msbuild, "--msbuild"),
        (excludeFlags.Count > 0, "--exclude"), (onlyFlags.Count > 0, "--only"),
    }.Where(x => x.Given).Select(x => x.Name).ToArray();
    if (notHere.Length > 0)
    {
        Say(Console.Error, $"--screen audits measured screen data, not a project — drop {string.Join(", ", notHere)} " +
                           "(the measured entry writes console output, an exit code and --html; see docs)");
        return 2;
    }
    // 指紋是必填的：少了它，數字變了就說不出是工具改了還是被稽核的 App 改了（開工指令 1）
    if (expectFingerprint is null)
    {
        Console.Error.WriteLine("--screen needs --expect-fingerprint <file>: supply the expected fingerprint " +
                                "independently from the build and the exporter, or a changed number cannot be " +
                                "attributed to the tool or to the app");
        return 2;
    }
    // 情境清單也是必填的：少了它，匯出端少交一個控制項就是這支什麼都沒看到 -> 0 筆 finding。
    // 必要控制項必須由版本控制裡的清單指定，不是由被稽核的資料自己指定（開工指令的關卡 5）。
    if (expectationsPath is null)
    {
        Console.Error.WriteLine("--screen needs --expectations <file>: the version-controlled scenario list " +
                                "says which controls every recording must contain, because the exporter " +
                                "also decides how many it hands over");
        return 2;
    }
    // ⚠ 比完整路徑，不是比參數的字串：`a.json` 與 `./a.json` 是同一個檔，舊版收下、把同一份紀錄的
    //   缺口數兩次（覆蓋率被拉低、exit 1 變 exit 3）。大小寫照作業系統：Windows、macOS 不分，Linux 分
    var sameFile = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
    if (screenPaths.Select(FullOrSelf).Distinct(sameFile).Count() != screenPaths.Count)
    {
        Console.Error.WriteLine("--screen was given the same file twice");
        return 2;
    }
    // ⚠ 設定檔沒指就讀**目前資料夾**的 xamlcontrast.config.json（這個入口沒有專案根）。
    //   ToolConfig.Load 的每一種失敗（找不到、讀不到、JSON 壞了、未知屬性、範圍）都包成 ConfigException ——
    //   舊版這裡只接 IOException／JsonException／InvalidDataException，三個 Load 都不會丟，
    //   於是任何設定錯誤都是未處理例外、退出碼落在契約外（2026-12-24 稽核）
    ToolConfig screenConfig;
    try { screenConfig = ToolConfig.Load(Environment.CurrentDirectory, configPath); }
    catch (ConfigException e)
    {
        Say(Console.Error, $"config error: {e.Message}");
        return 2;
    }
    return Measured.Run(screenPaths, expectFingerprint, expectationsPath, screenConfig,
        minCoverage ?? screenConfig.MinCoverage,
        (failOnFlag ?? screenConfig.FailOn) == "warn", showOk, lang,
        htmlPath is null ? null : html => TryWrite(htmlPath, html, "html"), ToolVersion());
}

// 兩個 baseline 模式並用沒有意義（寫出新的已知債，同時又跟舊的比？）—— 0.x 是 --write-baseline 勝、--baseline 被靜默忽略
if (baselinePath is not null && writeBaselinePath is not null)
{
    Console.Error.WriteLine("--baseline and --write-baseline cannot be used together");
    return 2;
}

// 「多出來的」要有比較的對象：沒有 --baseline 時這個旗標什麼都擋不到 —— 默默接受的話，使用者以為 {Binding} 有人在守
// （--write-baseline 不需要它：baseline 一律記 unresolved 段）
if (failOnNewUnresolvedFlag && baselinePath is null)
{
    Console.Error.WriteLine("--fail-on-new-unresolved compares against a baseline: add --baseline <file> " +
                            "(create the file once with --write-baseline, which always records the unresolved pairs)");
    return 2;
}

if (root is null)
{
    PrintUsage(Console.Error);
    // `--baseline src/MyApp`：可省略的路徑把 root 吃掉了 —— 舊版只印 usage，看不出發生了什麼
    foreach (var (flag, taken) in new[] { ("--baseline", baselinePath), ("--write-baseline", writeBaselinePath) })
        if (taken is not null && Directory.Exists(taken))
            Say(Console.Error, $"note: {flag} took '{taken}' as the baseline file — " +
                                    $"put <project-root> first, or give {flag} an explicit file path");
    return 2;
}
// 掃描不跟連結走，起點也一樣（2026-12-25 資安掃描）：PR 可以把 root 那個資料夾（或它在目前目錄底下的上層）
// 換成指到 repo 外面的連結。不擋的話整棵樹改道；靜靜回 0 個檔又像是路徑打錯 —— 說清楚是哪一個
// ⚠ 這一道要排在 Directory.Exists 前面（2026-12-26 攻擊面分析 F201）：Directory.Exists 解析路徑時已經穿過上面那個連結，
//   指到 \\host\share 的話那一下就連出去了（Windows 上還遞出認證），之後才被這裡拒絕。LinkOnTheWayTo 由外往內查，
//   碰到連結就停，不會解析它後面那一段
// 根目錄離開目前目錄（../src/App）時，下面那一道只看目前目錄底下那一段 —— 中間那幾層（共同上層往內）也要查（F301）。
// 2.6.0 起拒絕：維護者決定當安全修正在 2.x 做，不等 3.0。排在它前面才是由外往內
if ((PaletteDetector.LinkAboveOutsideCwd(root) ?? PaletteDetector.LinkOnTheWayTo(root)) is { } rootLink)
{
    Say(Console.Error, $"root goes through a symbolic link or junction: {rootLink} — the scan does not follow links; " +
                       "give the real folder as the root");
    return 2;
}
if (!Directory.Exists(root))
{
    Say(Console.Error, $"root not found: {root}");
    return 2;
}

ToolConfig config;
PaletteDetection detection;
// 這次要稽核哪一個方言 —— **一次算完，色盤、四個索引與稽核都讀這一份**。
// ⚠ 不要讓任何一邊自己再算一次：算兩次就有兩個答案，而「色盤看到的檔」跟
//   「稽核走的檔」不一致的專案，報告會自相矛盾（稽核了一個色盤看不到的檔）。
DialectScope scope;
try
{
    // config 是逃生口不是必經之路；寫錯要有好訊息，不能靜默忽略
    config = ToolConfig.Load(root, configPath);
    // 命令列是當下的意圖：--exclude 與 config 的 exclude 取聯集（兩邊都是「不要看這些」，
    // 沒有哪一邊該覆蓋另一邊）。--only 只有命令列給得出來
    config.ExcludeFlag.AddRange(excludeFlags);
    config.Only.AddRange(onlyFlags);
    // config 的 dialect 是使用者的宣告（混合專案），所以要在 Load 之後才調查
    scope = DialectScope.Survey(root, config.Dialect);
    detection = PaletteDetector.Detect(root, scope, config);
}
catch (ConfigException ex)
{
    Say(Console.Error, $"config error: {ex.Message}");
    return 2;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    // 列舉專案目錄時碰到沒有權限的子目錄之類 —— 個別檔案讀不到會跳過並列入 parse errors，
    // 這裡是連「有哪些檔」都拿不到。不能落到契約外的 .NET 堆疊
    Say(Console.Error, $"cannot read the project under {root}: {ex.Message}");
    return 2;
}
catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
{
    Say(Console.Error, RegexTimeoutMessage(root));
    return 2;
}

// rootBackground 寫錯是設定錯誤,不是靜默忽略 —— 設了一個不存在的鍵,
// 使用者以為地板鋪好了,實際上覆蓋率一點都沒回來(謊報健康的親戚)
if (config.RootBackground is not null)
{
    var rb = ColorResolver.Resolve(Auditor.NormalizeRootBackground(config.RootBackground), detection.Palette);
    if (rb is null || rb.Kind is ColorKind.UnknownKey or ColorKind.Other)
    {
        Say(Console.Error, $"config error: rootBackground '{config.RootBackground}' is not a colour or a key in the detected palette ({detection.Palette.Count} keys)");
        return 2;
    }
}

// 優先序：CLI 旗標 > config > 內建預設。
// gate 是真正的覆寫（1.0）：預設 warn（沒達到 AA 就算失敗），--fail-on fail 可以把 config 的 warn 放寬回「只擋 fail」。
// ⚠ 0.x 是「旗標只能加嚴」（flag || config）—— 預設改成 warn 之後，那會讓 --fail-on fail 永遠放不寬
var gateWarn = (failOnFlag ?? config.FailOn) == "warn";
strictPalette = strictPalette || config.StrictPalette;
// 只能打開（跟 strictPalette 一樣）。config 寫了而這次沒有 --baseline：不是錯誤（同一份 config 也給 --write-baseline 與本機的
// 一般稽核用），但要說一聲 —— 一般稽核本來就擋每一組低於 AA 的配對，unresolved 則沒有任何東西在守
var failOnNewUnresolved = failOnNewUnresolvedFlag || config.FailOnNewUnresolved;
if (failOnNewUnresolved && baselinePath is null && writeBaselinePath is null)
    Say(Console.Error, $"note: \"failOnNewUnresolved\" in {ToolConfig.FileName} only applies with --baseline; " +
                       "this run does not gate unresolved pairs");
// ⚠ 覆蓋率下限是唯一「旗標可以放寬 config」的項目：它擋的是「工具看不見你的專案」，
//    不是稽核標準。使用者明確傳 --min-coverage 0 表示「我知道，先讓我跑」是合理的逃生口。
var minCov = minCoverage ?? config.MinCoverage;

// baseline 檔是輸入：在稽核之前就驗（不存在、壞掉 → exit 2），排在「結果不可信」（3）之前 ——
// 輸入本身錯了，後面的判定都沒有意義
Baseline.Known? known = null;
if (baselinePath is not null)
{
    // baseline 檔常是提交進 repo 的（Action 的 baseline input 就這樣寫），PR 可以把它或它經過的資料夾換成連結（F204）。
    // 2.6.0 起拒絕（安全修正，不等 3.0）。查到它跟目前目錄的共同上層為止、由外往內、檔案本身最後（同 palette.* 的檔），
    // 排在 File.Exists 前面。路徑本身不合法時不擋：下面的 File.Exists／讀檔那一步會說清楚
    string? baselineLink = null;
    try { baselineLink = PaletteDetector.LinkOnTheWayToFile(Directory.GetCurrentDirectory(), Path.GetFullPath(baselinePath)); }
    catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
    if (baselineLink is not null)
    {
        Say(Console.Error, $"--baseline goes through a symbolic link or junction: {baselineLink} — " +
                           "the baseline is not read through links; give the real path instead");
        return 2;
    }
    if (!File.Exists(baselinePath))
    {
        Say(Console.Error, $"baseline not found: {baselinePath}");
        return 2;
    }
    // 最多讀檔案系統回報的長度（同設定檔）：檔名是 /dev/zero 那類裝置時 File.ReadAllText 永遠讀不完
    try { known = Baseline.Parse(PaletteDetector.ReadAllTextBounded(baselinePath)); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException or InvalidOperationException or ArgumentException)
    {
        // 壞掉的 baseline 要有好訊息，不是裸拋堆疊
        Say(Console.Error, $"baseline is not valid ({baselinePath}): {ex.Message}");
        // 例外訊息已經帶了指引就不再補：重寫（0.x 的檔、舊的 keyVersion）或升級工具（比這個版本新的檔 ——
        // 這時叫人重寫，等於用舊工具把新工具寫的債清單蓋掉）
        if (!ex.Message.Contains("--write-baseline") && !ex.Message.Contains("upgrade XamlContrast"))
            Console.Error.WriteLine("regenerate it with --write-baseline");
        return 2;
    }
    // 要擋多出來的 unresolved，baseline 就得記著原本有哪些。1.3 之前寫的檔沒有這一段：當成「原本一個都沒有」的話
    // 每一處都是新的、整片紅；當成「不比」的話打開了等於沒打開 —— 兩個都是錯的答案，在稽核之前說清楚
    if (failOnNewUnresolved && known!.Unresolved is null)
    {
        Say(Console.Error, $"baseline has no 'unresolved' section ({baselinePath}): it was written before XamlContrast 1.3, " +
                           $"so {(failOnNewUnresolvedFlag ? "--fail-on-new-unresolved" : $"\"failOnNewUnresolved\" in {ToolConfig.FileName}")} " +
                           "has nothing to compare against — regenerate it with --write-baseline on a passing build");
        return 2;
    }
}

AuditResult result;
try { result = Auditor.Run(root, scope, detection, config); }
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    Say(Console.Error, $"cannot read the project under {root}: {ex.Message}");
    return 2;
}
catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
{
    Say(Console.Error, RegexTimeoutMessage(root));
    return 2;
}

// --only 對不到任何 XAML：輸入錯誤（exit 2），擺在所有輸出之前。
// ⚠ 不能當成「那就都不報」—— 路徑打錯會得到 0 筆 finding、exit 0，一個綠燈的假通過。
// 退出碼契約的順序也要求用法／輸入錯誤排在三道信任檢查前面。
if (result.UnmatchedOnly.Count > 0)
{
    Say(Console.Error, $"--only matched no XAML file under {root}: " +
                       string.Join(", ", result.UnmatchedOnly.Select(o => $"'{o}'")));
    return 2;
}

Console.Write(Report.ToConsole(result, showOk, lang));
if (showUnresolved && result.UnresolvedSites.Count > 0)
    Console.Write(Report.UnresolvedList(result));

var fail = result.CountOf(Category.Fail);
var warn = result.CountOf(Category.Warn);
Baseline.ComparisonResult? cmp = null; // --baseline 模式的比對結果（JSON 的 findings[].baseline 要用）

// 先判定、再寫輸出檔：JSON 帶退出碼與 baseline 判定、--md 標 PASS/FAIL，都得先知道結論。
// 判定（0／1／3）只看稽核結果；之後任何一個輸出檔寫不出去 → 2（那時寫出去的 JSON 記的是判定）
var exitCode = DecideExit();

// --msbuild：判定之後才印 —— 哪一筆是 error（這次 gate 擋的、baseline 的新增或惡化）要等判定與 baseline 比對完才知道
if (msbuild) Console.Write(Report.ToMsBuild(result, root, gateWarn, cmp?.Status, writeBaselinePath is not null, exitCode));

var context = new ReportContext
{
    ToolVersion = ToolVersion(),
    ExitCode = exitCode,
    FailOn = gateWarn ? "warn" : "fail",
    MinCoverage = minCov,
    StrictPalette = strictPalette,
    FailOnNewUnresolved = failOnNewUnresolved,
    BaselineStatus = cmp?.Status,
    UnresolvedBaselineStatus = cmp?.UnresolvedChanges is null ? null : cmp.UnresolvedStatus,
};
if (jsonPath is not null && !TryWrite(jsonPath, Report.ToJson(result, context), "json")) return 2;

if (sarifPath is not null && !TryWrite(sarifPath, Report.ToSarif(result, ToolVersion() ?? "0.0.0"), "sarif")) return 2;

// 導入模式第一步：把現況凍成已知債清單（存進 repo）。之後只擋新增與惡化。
// 收「低於 AA」的每一組（fail＋warn），不論 gate —— 之後換 gate 也不必重寫。
// 結果不可信（3）時不寫：把「工具沒看到」凍成「沒有債」，之後每一組都會被當成新的
if (writeBaselinePath is not null && exitCode == 0 &&
    !TryWrite(writeBaselinePath, Baseline.Write(result), "baseline", $" ({fail + warn} known pair(s) below AA)")) return 2;

if (mdPath is not null && !TryWrite(mdPath, Report.ToMarkdown(result, exitCode, context, lang), "markdown")) return 2;

// 單檔 HTML（1.1）：與 --json 同一份 context（判定、gate、baseline 逐筆結果）；寫不出去一樣是 2
if (htmlPath is not null && !TryWrite(htmlPath, Report.ToHtml(result, context, lang), "html")) return 2;

// 匿名使用統計（1.1，PROTOCOL.md）：稽核得出判定、輸出檔都寫完之後才送 —— 用法、設定、寫檔錯誤（2）、--push、--help、
// --version 都在上面 return 了。送不出去什麼都不改（最多多花 3 秒）；說明只在 stderr；--stats-preview 只印不送
Stats.AfterAudit(result, config, exitCode, gateWarn ? "warn" : "fail", ToolVersion(), statsPreview);

return exitCode;

// 版本字串（不含 +build metadata）；組件沒帶版本時 null
static string? ToolVersion() => typeof(Program).Assembly
    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
    is [System.Reflection.AssemblyInformationalVersionAttribute a, ..] ? a.InformationalVersion.Split('+')[0] : null;

// 比較「是不是同一個檔」用的完整路徑；路徑本身不合法就照原字串比（讀檔那一步會說清楚）
static string FullOrSelf(string p)
{
    try { return Path.GetFullPath(p); }
    catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return p; }
}

// 帶資料的一行輸出：控制字元換成看得見的跳脫（Report.ConsoleSafe）—— 檔名、鍵名、例外訊息、使用者輸入都可能帶換行，
// 換行後的內容落在行首就成了 runner 會解析的 workflow command（審查 1.0 最終驗證 S2）
static void Say(TextWriter w, string line) => w.WriteLine(Report.ConsoleSafe(line));

// --json／--sarif／--md／--html／--baseline／--write-baseline 的值：必填，而且不能長得像旗標。舊版只檢查「後面還有沒有字」，
// `--json --strict-palette` 會寫出一個叫 --strict-palette 的檔、把保險旗標靜默吃掉。
// 以 - 開頭的檔名沒有正當用途（真的要就寫 ./-name）；「-」也不代表 stdout。
static string? OutputPath(string[] args, int i, string flag)
{
    if (i + 1 < args.Length && !args[i + 1].StartsWith('-')) return args[i + 1];
    Console.Error.WriteLine(i + 1 >= args.Length
        ? $"{flag} takes a file path"
        : $"{flag} takes a file path, got '{args[i + 1]}' (an option?) — for a file name starting with '-', write ./{args[i + 1]}");
    return null;
}

// --server／--commit／--branch 的值：必填、不能是空字串，也不能長得像旗標（同 OutputPath：`--branch --push r.json` 不吃掉 --push）。
// 網址、commit SHA、git 的分支名都不會以 - 開頭
static string? FlagValue(string[] args, int i, string flag, string what)
{
    if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-')) return args[i + 1];
    Say(Console.Error, i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1])
        ? $"{flag} takes {what}"
        : $"{flag} takes {what}, got '{args[i + 1]}' (an option?)");
    return null;
}

// 輸出寫檔失敗要落在 0/1/2 的退出碼契約內，並給人話 —— 之前是裸 File.WriteAllText，
// `--json out/report.json` 而 out/ 不存在就噴 .NET 堆疊、exit 127（未處理例外的退出碼，
// 契約外的值）。baseline 讀取失敗早就有友善訊息了，輸出端不該是另一套標準。
// 不代建目錄：輸出路徑寫錯時，安靜地生一個目錄比報錯更難查。
static bool TryWrite(string path, string content, string label, string suffix = "")
{
    try
    {
        // 不穿過連結寫（2026-12-25 資安掃描）：README 的 CI 範例把報告寫在 checkout 裡，PR 可以在那個名字上放一個
        // 符號連結，File.WriteAllText 會跟著它去截斷、覆寫 runner 使用者寫得到的任何檔。寫之前看一眼，是連結就 exit 2
        // 輸出路徑離開目前目錄（../reports/x.json）時，OutputLink 只看目前目錄底下那一段 —— 中間那幾層（共同上層往內）
        // 也要查（F302）。2.6.0 起拒絕（安全修正，不等 3.0）；排在前面才是由外往內
        if ((PaletteDetector.LinkAboveOutsideCwd(path) ?? OutputLink(path)) is { } link)
        {
            Say(Console.Error, $"cannot write {label} to {path}: {link} is a symbolic link or junction — " +
                               "reports are not written through links; remove it or write somewhere else");
            return false;
        }
        File.WriteAllText(path, content);
        Say(Console.Out, $"{label} written: {path}{suffix}");
        return true;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
    {
        Say(Console.Error, $"cannot write {label} to {path}: {ex.Message}");
        return false;
    }
}

// 正則的預設時限到了（檔頭那一行）：某個檔的內容讓一條正則跑不完。跟「讀不到專案」同一格（exit 2），不是結果不可信 ——
// 這次根本沒有跑完
static string RegexTimeoutMessage(string root) =>
    $"cannot read the project under {root}: a file's text took too long to scan (a regular expression hit its time limit) — " +
    "this usually means a malformed or deliberately crafted XAML or C# file; please report it with the file attached";

// 輸出路徑本身是連結（含指不到東西的連結），或它在目前目錄底下的上層資料夾是連結 → 回那一個；都不是回 null。
// 只查目前目錄底下那一段（那一段在被掃的 checkout 裡），同 PaletteDetector.LinkOnTheWayTo 的理由
// ⚠ 由外往內查、檔案本身最後（2026-12-26 攻擊面分析 F202）：舊版先問檔案本身，解析那個完整路徑時已經穿過上面那個
//   資料夾連結 —— 它指到 \\host\share 的話，拒絕之前就先連出去了（Windows 上還遞出認證）。同 LinkOnTheWayToFile 的第三輪審查
static string? OutputLink(string path)
{
    var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
    var full = Path.GetFullPath(path);
    var cwd = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory.GetCurrentDirectory()));
    var chain = new List<string>();
    if (full.StartsWith(cwd + Path.DirectorySeparatorChar, comparison))
        for (var dir = Path.GetDirectoryName(full); dir is not null && !string.Equals(dir, cwd, comparison); dir = Path.GetDirectoryName(dir))
            chain.Add(dir);
    for (var i = chain.Count - 1; i >= 0; i--)
        if (new DirectoryInfo(chain[i]).LinkTarget is not null) return chain[i];
    if (new FileInfo(full).LinkTarget is not null) return full;
    return null;
}

int DecideExit()
{

    // ── 結果不可信 → 3。三道保險並排、擋在兩個 baseline 模式之前（見下面的地雷註記）──
    if (result.Pairs == 0)
    {
        // 0 組配對時「達標」無意義 —— 沒有任何可稽核的項目。空掃綠燈就是謊報健康。
        Console.WriteLine(lang.Note("exit 3: resolved 0 pairs — nothing was audited, this result does not mean the project passes"));
        // 整個視窗沒有底（全是 no-ancestor-background）正是最需要 rootBackground 提示的情況 ——
        // 舊版這裡先 return，走不到下面覆蓋率那條的求救指引
        if (Report.CoverageHint(result, lang) is { } zeroHint) Console.WriteLine(zeroHint);
        return 3;
    }

    // ⚠ 色盤退化在「所有模式」下都算失敗。這個檢查原本擺在函式最尾端，而
    //   --baseline / --write-baseline 兩個分支都會直接 return，於是永遠走不到 ——
    //   偏偏 --baseline 正是 README 推薦給既有專案的導入路徑，等於守門員在最常見
    //   的組合下靜默失效。實測過的失效鏈：主題檔被搬走 → 色盤偵測退化 → 色票配對
    //   全變 unresolved → 從 findings 消失 → ratchet 判成「已還債」→ 綠燈，而且
    //   還印出「paid off N」報告你把債還清了。弄壞主題檔看起來像修好了所有問題。
    //   放在 Pairs==0 之後、模式分支之前：兩道「這份結果不可信」的保險並排。
    if (strictPalette && detection.IsDegraded)
    {
        Console.WriteLine(lang.Note("exit 3: palette detection failed and --strict-palette is set"));
        return 3;
    }

    // ⚠ 覆蓋率下限 —— 「0 組配對就擋」的自然推廣。二元的那條線擋不住實際發生的情況：
    //   八個公開專案裡有三個在 0.2% / 1.7% / 10.2% 的覆蓋率下亮綠燈（HandyControl
    //   342 個檔只解析出 7 組，然後印「all pairs meet AA」）。「幾乎什麼都沒看」
    //   與「看過了都沒問題」在退出碼上分不出來，是同一種謊報健康。
    //   與 --strict-palette 並排放在模式分支之前，baseline 模式一樣適用。
    //   比的是報告上那個數字（四捨五入到一位）：舊版拿未取整的值比，JSON 與 console 寫 66.7、退出碼卻說不到 66.7
    if (result.CoveragePercent < minCov)
    {
        Console.WriteLine(lang.Note(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"exit 3: only {result.CoveragePercent:F1}% of colour pairs could be resolved " +
            $"({result.Pairs} of {result.Pairs + result.Unresolved}), below the {minCov}% floor — " +
            $"this result does not represent the project. See the unresolved breakdown above; " +
            $"pass --min-coverage 0 to proceed anyway.")));

        // 求救指引（文字與觸發條件見 Report.CoverageHint）—— 使用者在這裡最可能放棄
        if (Report.CoverageHint(result, lang) is { } hint) Console.WriteLine(hint);
        return 3;
    }

    // ⚠ 剖析成功率（2.5）—— 覆蓋率那道門結構上看不到的洞：讀不進來的檔不在配對也不在 unresolved 裡，
    //   所以 21 個檔 20 個壞、剩下那一個看得懂，覆蓋率照樣 100%、exit 0「all pairs meet AA」（2026-12-24 稽核實跑）。
    //   門檻、比法與說法照 XamlKeys 那道門（四件套站在同一個位子）：讀得進來的比例低於 --min-coverage 的下限 → 3，
    //   --min-coverage 0 一併關掉。排在覆蓋率之後、模式分支之前（XamlKeys 也是最後一道），baseline 模式一樣適用。
    if (result.ParsedPercent < minCov)
    {
        Console.WriteLine(lang.Note(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"exit 3: {result.XamlFilesUnparsed} of {result.XamlFilesWalked} XAML file(s) could not be parsed " +
            $"(only {result.ParsedPercent:F1}% parsed, minimum {minCov}%) — the pairs inside them were not seen, " +
            $"so this result does not represent the project. Fix the parse errors listed above; " +
            $"pass --min-coverage 0 to proceed anyway.")));
        return 3;
    }

    // --write-baseline：通過四道保險就是 0（檔案在判定之後寫，見上面）
    if (writeBaselinePath is not null) return 0;

    if (known is not null)
    {
        cmp = Baseline.Compare(result, known, gateWarn);
        Say(Console.Out, $"baseline: known debt {cmp.KnownDebt}, paid off {cmp.PaidDebt} (debt may only shrink)");
        foreach (var f in cmp.NewFailures)
            Say(Console.Out, $"  NEW failure: {f.File}:{f.Line} {f.Element} fg={f.Fg} bg={f.Bg}");
        foreach (var e in cmp.WorsenedFailures)
            Say(Console.Out, $"  WORSENED: {e.File} {e.Element} fg={e.Fg} bg={e.Bg} (now {e.Count} occurrence(s))");

        // 1.3：工具看不到的地方。baseline 有 unresolved 段就一律報數字（不擋也報）—— fail 改成 {Binding} 會在上面那行算成 paid off，
        // 這一行是另一半的帳
        var addedUnresolved = cmp.UnresolvedChanges?.Sum(c => c.Added) ?? 0;
        if (cmp.UnresolvedChanges is { } changes)
        {
            Say(Console.Out, $"baseline: unresolved known {cmp.KnownUnresolved}, resolved {cmp.GoneUnresolved}, new {addedUnresolved}" +
                             (failOnNewUnresolved ? "" : " (not gated)"));
            if (failOnNewUnresolved)
                foreach (var c in changes)
                {
                    if (c.Was == 0)
                        foreach (var s in c.Sites)
                            Say(Console.Out, $"  NEW unresolved: {s.File}:{s.Line} {c.Reason} {c.Value}");
                    else
                        Say(Console.Out, $"  MORE unresolved: {c.File} {c.Reason} {c.Value} (now {c.Sites.Count}, baseline {c.Was}; " +
                                         $"line {string.Join(", ", c.Sites.Select(s => s.Line))})");
                }
            else if (addedUnresolved > 0)
                Say(Console.Out, $"  pass --fail-on-new-unresolved (or set \"failOnNewUnresolved\": true in {ToolConfig.FileName}) to fail on these");
        }
        var unresolvedFails = failOnNewUnresolved && addedUnresolved > 0;

        if (!cmp.Passes || unresolvedFails)
        {
            var parts = new List<string>();
            if (!cmp.Passes) parts.Add($"{cmp.NewFailures.Count} new / {cmp.WorsenedFailures.Count} worsened failure(s)");
            if (unresolvedFails) parts.Add($"{addedUnresolved} new unresolved pair(s)");
            Say(Console.Out, $"exit 1: {string.Join(", ", parts)} vs baseline");
            return 1;
        }
        // warn 也在 ratchet 裡（baseline 收「低於 AA」的每一組）—— 0.x 在這裡另外對「所有」warn 套 --fail-on warn，
        // 既有的 warn 也擋，預設 gate 改成 warn 之後 baseline 就對 warn 完全沒用了
        Console.WriteLine(failOnNewUnresolved
            ? lang.Note("exit 0: no new or worsened failures and no new unresolved pairs vs baseline")
            : lang.Note("exit 0: no new or worsened failures vs baseline"));
        return 0;
    }

    if (fail > 0)
    {
        // 係數印實際生效的 failFactor（config 可改）—— 舊版寫死「x 2/3」，改了 failFactor 之後
        // console 同時印 "fail-factor 0.9" 與 "x 2/3"；預設值本身也是 0.67 不是 2/3
        Console.WriteLine(lang.Note(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"exit 1: {fail} pair(s) below threshold x {config.Thresholds.FailFactor} ({warn} warn)")));
        return 1;
    }
    if (gateWarn && warn > 0)
    {
        Say(Console.Out, lang.Note($"exit 1: {warn} pair(s) below AA"));
        return 1;
    }
    // 放寬的 gate 從哪裡來要說對：config 設的不能印成旗標（預設是 warn，走到這裡不是旗標就是 config）
    if (warn > 0) Say(Console.Out, $"exit 0: no fail, but {warn} pair(s) below AA ({(failOnFlag is not null ? "--fail-on fail" : $"\"failOn\": \"fail\" in {ToolConfig.FileName}")})");
    else Console.WriteLine(lang.Note("exit 0: all pairs meet AA"));
    return 0;

}   // DecideExit

// --help → stdout、exit 0；用法錯誤 → stderr、exit 2（舊版兩者都印到 stdout）
static void PrintUsage(TextWriter w)
{
    w.WriteLine("""
        XamlContrast — static WCAG contrast audit for XAML source

        usage: xamlcontrast <project-root> [options]
               xamlcontrast [options] -- <project-root>     (a root that starts with '-')
               xamlcontrast --screen <screen.json> --expect-fingerprint <fp.json> --expectations <list.json>
                                                            (grade what the app actually drew)
               xamlcontrast --push <report.json> [push options]   (experimental)

        options:
          --json <path>            write machine-readable report (summary + findings)
          --sarif <path>           write SARIF 2.1.0 (GitHub code scanning; fail/warn only)
          --md <path>              write a Markdown report (suitable for a PR comment)
          --html <path>            write a self-contained HTML report: colour swatches and ratios
                                   per theme for every failing pair (no scripts, no external files)
          --fail-on <warn|fail>    warn (default): exit 1 on any pair below AA; fail: only on
                                   pairs below the fail line (threshold x fail-factor,
                                   default 0.67). Overrides the config's failOn
          --strict-palette         fail the run when palette detection degrades
          --min-coverage <0-100>   fail when fewer than N% of colour pairs could be
                                   resolved (default 50; a pass over a fraction of the
                                   project is not a pass); the same floor applies to the
                                   share of XAML files that could be parsed. 0 disables both.
          --baseline <path>        ratchet mode: only fail on NEW or WORSENED pairs below the gate
          --write-baseline <path>  freeze every pair below AA as known debt (run once, commit the
                                   file); cannot be combined with --baseline
          --fail-on-new-unresolved with --baseline: also fail when there are more pairs the tool
                                   could NOT resolve than the baseline recorded (a new {Binding},
                                   a key missing from the palette)
          --msbuild                also print every pair below AA as an MSBuild diagnostic
                                   (path(line,1): error XC0001 / warning XC0002), so a build
                                   step puts them in the Visual Studio Error List; exit 3 adds
                                   error XC0003
          --config <path>          read the config from here instead of <project-root>/xamlcontrast.config.json
                                   (a path that does not exist is an error, not a fallback to defaults).
                                   --rules and --screen have no project root: without --config they
                                   read xamlcontrast.config.json in the current folder, if there is one
          --exclude <fragment>     do not audit XAML whose project-relative path contains this
                                   (repeatable, case-insensitive). The palette, named styles and
                                   converters are still read from the WHOLE project: excluding a
                                   theme dictionary would make the colours it defines unresolvable
          --only <file|folder>     audit only these (repeatable); the rest of the project is still
                                   read for palette and styles. A value that matches no XAML file
                                   is an error, not an empty run
          --lang <en|zh-Hant>      language of the console, Markdown and HTML reports (default en).
                                   The --json / --sarif / --msbuild output and usage errors stay
                                   English: they are read by programs, not people
          --show-ok                list passing pairs, grouped
          --show-unresolved        list every pair the tool could NOT resolve, with
                                   file:line, reason and the offending value/key
          --stats-preview          print the anonymous usage statistics this run would send, and
                                   whether they would be sent, to stderr; sends nothing
          --rules                  print what this tool checks: the thresholds, the two grading
                                   axes and every reason a pair can go ungraded. Audits nothing,
                                   needs no project root. Prints the thresholds of --config, else of
                                   xamlcontrast.config.json in the current folder, else the defaults
                                   (and says when they are no longer the WCAG ones). Takes only
                                   --config and --lang; any audit flag is a usage error
          --version                print the tool version
          -h, --help               print this help

        measured screens (a second entry; this tool never starts your app):
          --screen <path>          grade a screen recording in the shared screen format: the
                                   composited foreground and background another tool measured
                                   while the app was running. Repeatable, one file per theme.
                                   Takes --config (else xamlcontrast.config.json in the current
                                   folder), --fail-on, --min-coverage, --show-ok, --lang and
                                   --html (each pair per screen combination, with its colours);
                                   --json, --sarif, --md and both baseline modes are a usage
                                   error (their shape is frozen and the measured result does
                                   not share it)
          --expect-fingerprint <path>
                                   required with --screen: the expected app commit, exporter
                                   version and input hashes. Supply it independently of the
                                   build and the exporter, or a changed number cannot be
                                   attributed to the tool or to the app
          --expectations <path>    required with --screen: the version-controlled scenario list.
                                   Which scenario this is, and which controls every recording
                                   must contain -- a recording that is missing one is exit 3,
                                   because the exporter also decides how many it hands over

        anonymous usage statistics (on by default): after an audit, one request with counts
        and ratio ranges only (no names, paths or colours) goes to https://stats.cornhsu.com/
        for academic research; --stats-preview shows it. Turn it off with DO_NOT_TRACK=1,
        XAMLCONTRAST_SHARE_STATS=false or "stats": { "share": false } in xamlcontrast.config.json.

        push options (experimental: may change in a minor release until the dashboard
        is publicly deployed). Uploads a report to a Parity dashboard; never audits:
          --push <path>            (experimental) upload a report written by --json
          --server <url>           (experimental) dashboard URL; else XAMLCONTRAST_SERVER
          --commit <sha>           (experimental) commit to record; else GITHUB_SHA
          --branch <name>          (experimental) branch to record; else GITHUB_HEAD_REF,
                                   then GITHUB_REF_NAME
          The project token is read from XAMLCONTRAST_TOKEN only (no flag: flag values
          end up in shell history and CI logs).

        exit codes: 0 pass; 1 pairs below the gate; 2 usage, config or input-file error;
                    3 the result cannot be trusted (0 pairs, degraded palette with
                    --strict-palette, coverage below --min-coverage, or fewer than
                    --min-coverage % of the XAML files parsed)
                    --push: 0 uploaded; 2 anything else (never 1 or 3)
        """);
}
