using System.Text.RegularExpressions;

namespace XamlContrast.Core;

/// <summary>
/// 繁體中文的訊息。形狀跟 XamlA11y、XamlKeys 的 `Zh` 一致：**翻譯不進規則** ——
/// 稽核只組一次英文，這裡照著樣式翻。認不得的樣式照英文印（`TryX` 回 false）。
///
/// **漏翻由測試擋，不靠人看。** 報告裡大半的句子只在某個計數器非零時才印（剖析錯誤、
/// 不是 WPF 的檔、palette 退化…），拿示範專案跑一次根本印不出來。`ChineseTests` 因此**掃原始碼**：
/// 把每一個走 `Lang.Note`／`Lang.Message` 的字串字面值抽出來、洞換成 `@`，逐句來這裡問。
///
/// ⚠ **JSON、SARIF、MSBuild 與用法錯誤訊息不經過這裡**（見 <see cref="Lang"/>）：那些是給程式讀的。
/// 判定代號（`both-low`、`light-fails` 這些）與設定鍵刻意不翻 —— 它們是識別字。
/// </summary>
public static class Zh
{
    /// <summary>樣式比對的上限：比這個長的不是工具寫的，一段一段剝會是平方。</summary>
    private const int Longest = 8000;

    /// <summary>
    /// 工具自己寫的**整句**（主控台、Markdown、HTML）。左邊是實際印出來的英文（`@` 是一個洞），右邊是中文。
    /// ⚠ 兩邊的洞要一樣多，`Build` 會在第一次使用時檢查 —— 少一個洞等於把一個數字吃掉。
    /// ⚠ **縮排也算內容**：整行比對，前導空白數字錯了就對不上（XamlFit 那邊踩過三條）。
    /// </summary>
    private static readonly (string En, string Zh)[] Lines =
    [
        ("!! palette: ", "!! 色盤："),
        ("palette: ", "色盤："),
        ("config: @ loaded", "config：已讀取 @"),
        ("!! config: layout name '@' matched no element — names are matched exactly (case-sensitive, without a namespace prefix)",
         "!! config：layout 名稱 '@' 沒有對到任何元素 —— 名稱是逐字比對（大小寫要一樣，不含命名空間前綴）"),
        ("!! non-default thresholds: normal @, large @, fail-factor @", "!! 非預設門檻：一般文字 @、大字級 @、fail 係數 @"),
        ("files @ | text-on-background pairs @ | coverage @% of pairs seen", "檔案 @ | 文字疊底的配對 @ | 覆蓋率 @%（看到的配對裡）"),
        ("unresolved (colour bound at runtime / gradient / key not in palette): @ | skipped (invisible: transparent or opacity 0): @",
         "未解析（顏色執行期才知道／漸層／色盤裡沒有這個鍵）：@ | 跳過（看不見：透明或 opacity 0）：@"),
        ("  unresolved by reason: ", "  未解析的原因："),
        ("  unknown palette keys (top): ", "  查不到的色盤鍵（最多的幾個）："),
        (" (dropped: unreadable definition)", "（已剔除：定義讀不懂）"),
        (" — see the palette line for the definitions the tool could not read", " —— 讀不懂的定義看上面色盤那一行"),
        (" — dead reference, typo, or a palette file detection missed", " —— 死引用、打字錯誤，或色盤偵測漏了某個檔"),
        ("excluded @ style pair(s): template has no Foreground consumer (no ContentPresenter/TextBlock/... — the Foreground setter is never rendered)",
         "排除 @ 組樣式配對：模板裡沒有東西吃 Foreground（沒有 ContentPresenter／TextBlock／… —— 那個 Foreground setter 畫不出來）"),
        ("exempted @ disabled-state pair(s) (IsEnabled=False; WCAG 1.4.3 does not require contrast for disabled controls)",
         "豁免 @ 組停用態配對（IsEnabled=False；WCAG 1.4.3 不要求停用的控制項有對比）"),
        ("not audited: @ VisualStateManager state colour(s) in @ file(s) — state storyboards and VisualState setters paint at runtime; the base state above is audited, these states are not",
         "沒有稽核：@ 個 VisualStateManager 的狀態顏色，分佈在 @ 個檔 —— 狀態的 storyboard 與 VisualState setter 是執行期才畫的；上面稽核的是基礎狀態，這些狀態沒有"),
        ("  … and @ more — every one is listed in the JSON report (stateColorSites)", "  … 另有 @ 個 —— JSON 報告裡每一個都列了（stateColorSites）"),
        ("audited dialect: @ — every number below was computed with that dialect's semantics", "稽核的方言：@ —— 下面每一個數字都是用那一套語意算的"),
        ("not audited: @ file(s) are in a XAML dialect this run did not audit — each is listed with the dialect this tool saw", "沒有稽核：@ 個檔的 XAML 方言不是這一跑稽核的那一個 —— 這支工具只讀那兩種"),
        ("  … and @ more — every one is listed in the JSON report (nonWpfFileList)", "  … 另有 @ 個 —— JSON 報告裡每一個都列了（nonWpfFileList）"),
        ("!! parse failed: @", "!! 剖析失敗：@"),
        ("suppressed @ pair(s) via xamlcontrast-ignore comments", "被 xamlcontrast-ignore 註解壓掉 @ 組配對"),
        ("converter colours: @ pair(s) graded once per fixed colour of @ converter(s)@", "轉換器的顏色：@ 組配對，依 @ 個轉換器的每一個固定顏色各評一次@"),
        ("  not fixed, still unresolved: @ (@, @:@) — @", "  不是固定的，照舊未解析：@（@，@:@）—— @"),
        ("single-theme palette detected: symmetry column not applicable, absolute contrast only", "偵測到單一主題色盤：對稱那一欄不適用，只看絕對對比"),
        ("  below AA: @, by cause:", "  低於 AA：@，依成因："),
        ("  both-low = the palette itself is too weak, switching theme won't save it;", "  both-low = 色盤本身太弱，換主題救不了；"),
        ("  dark-fails / light-fails = the design intent didn't survive the other theme.", "  dark-fails／light-fails = 設計意圖在另一個主題上沒撐住。"),
        ("===== ok (@), grouped by pair (top 30) =====", "===== 合格（@），依配對分組（最多 30 組）====="),
        ("## XamlContrast — WCAG contrast audit", "## XamlContrast —— WCAG 對比度稽核"),
        ("✅ **PASS**", "✅ **通過**"),
        ("❌ **FAIL**", "❌ **不通過**"),
        ("⚠️ **NOT TRUSTWORTHY**", "⚠️ **結果不可信**"),
        ("@ · @ · @ text-on-background pair(s) across @ file(s)", "@ · @ · @ 組文字疊底的配對，分佈在 @ 個檔"),
        ("> ⚠️ **Palette detection degraded** — @", "> ⚠️ **色盤偵測退化** —— @"),
        ("> Only hard-coded colors were evaluated; theme-driven colors are not covered by this run.", "> 這次只評了寫死的顏色；由主題決定的顏色不在這次的範圍內。"),
        ("> ⚠️ **Config: layout name @ matched no element** — names are matched exactly (case-sensitive, without a namespace prefix).",
         "> ⚠️ **Config：layout 名稱 @ 沒有對到任何元素** —— 名稱是逐字比對（大小寫要一樣，不含命名空間前綴）。"),
        ("> ⚠️ **Non-default thresholds** — normal @, large @, fail-factor @.", "> ⚠️ **非預設門檻** —— 一般文字 @、大字級 @、fail 係數 @。"),
        ("> The audit standard for this run is not the WCAG default.", "> 這次的稽核標準不是 WCAG 預設值。"),
        ("> ⚠️ **Zero pairs resolved** — nothing was audited. An empty scan is not a pass.", "> ⚠️ **0 組配對解析得出** —— 什麼都沒稽核。空的掃描不算通過。"),
        ("<sub>`both-low` = the palette itself is too weak, switching theme won't save it. `dark-fails` / `light-fails` = the design intent didn't survive the other theme.</sub>",
         "<sub>`both-low` = 色盤本身太弱，換主題救不了。`dark-fails`／`light-fails` = 設計意圖在另一個主題上沒撐住。</sub>"),
        ("**Not evaluated:** @", "**沒有評分：** @"),
        ("> **Not audited:** @ — a XAML dialect this run did not audit.", "> **沒有稽核：** @ —— 這個 XAML 方言不是這一跑稽核的那一個。"),
        ("> ⚠️ **Parse failed:** @ — this file is missing from the audit above.", "> ⚠️ **剖析失敗：** @ —— 上面的稽核沒有包含這個檔。"),
        ("<sub>Generated by XamlContrast · static WCAG contrast audit for XAML source</sub>",
         "<sub>由 XamlContrast 產生 · XAML 原始碼的靜態 WCAG 對比度稽核</sub>"),
        ("PASS", "通過"),
        ("FAIL", "不通過"),
        ("NOT TRUSTED", "結果不可信"),
        ("Palette detection degraded", "色盤偵測退化"),
        (" — only hard-coded colours were evaluated; theme-driven colours are not covered by this run.", " —— 這次只評了寫死的顏色；由主題決定的顏色不在這次的範圍內。"),
        ("Zero pairs resolved", "0 組配對解析得出"),
        ("Non-default thresholds", "非預設門檻"),
        ("normal @, large @, fail-factor @ — the audit standard for this run is not the WCAG default.",
         "一般文字 @、大字級 @、fail 係數 @ —— 這次的稽核標準不是 WCAG 預設值。"),
        ("Config: layout name matched no element", "Config：layout 名稱沒有對到任何元素"),
        ("Not audited", "沒有稽核"),
        ("Parse failed", "剖析失敗"),
        ("Ignore comment not applied", "壓抑註解沒有生效"),
        ("passing pairs", "合格的配對"),
        ("decorative elements — no text contrast minimum", "裝飾性元素 —— 沒有文字對比的下限"),
        ("n/a (@ theme only)", "不適用（只有 @ 主題）"),
        ("exit 0 — no new or worsened pairs compared with the baseline.", "exit 0 —— 跟 baseline 比沒有新增也沒有惡化的配對。"),
        ("exit 0 — no fail; @ pair(s) below AA are let through by the gate (fail on: @).", "exit 0 —— 沒有 fail；@ 組低於 AA 的配對被 gate 放過（fail on：@）。"),
        ("exit 0 — every pair meets the gate.", "exit 0 —— 每一組配對都過得了 gate。"),
        ("exit 1 — new or worsened pairs compared with the baseline.", "exit 1 —— 跟 baseline 比有新增或惡化的配對。"),
        ("exit 1 — pairs below AA (the gate fails the run on any pair below AA).", "exit 1 —— 有配對低於 AA（只要有一組低於 AA，gate 就讓這次失敗）。"),
        ("exit 1 — pairs below the fail line (threshold × fail factor).", "exit 1 —— 有配對低於 fail 線（門檻 × fail 係數）。"),
        ("exit 3 — the result cannot be trusted: 0 pairs resolved, nothing was audited.", "exit 3 —— 結果不能信：0 組配對解析得出，什麼都沒稽核。"),
        ("exit 3 — the result cannot be trusted: palette detection degraded and strict palette is on.", "exit 3 —— 結果不能信：色盤偵測退化，而且嚴格色盤是開的。"),
        ("exit 3 — the result cannot be trusted: only @% of colour pairs could be resolved, below the @% floor.",
         "exit 3 —— 結果不能信：只有 @% 的顏色配對解析得出，低於 @% 的下限。"),
        ("exit 3 — the result cannot be trusted: only @% of the XAML files could be parsed (@ of @ could not), below the @% floor.",
         "exit 3 —— 結果不能信：只有 @% 的 XAML 檔讀得進來（@ 個讀不進來，共 @ 個），低於 @% 的下限。"),
        ("Results", "結果"),
        ("Coverage", "覆蓋率"),
        ("files", "檔案"),
        ("text-on-background pairs", "文字疊底的配對"),
        ("coverage of pairs seen", "看到的配對裡的覆蓋率"),
        ("minimum coverage", "覆蓋率下限"),
        ("Gate", "閘門"),
        ("fail on", "失敗判定"),
        ("strict palette", "嚴格色盤"),
        ("normal text", "一般文字"),
        ("large text", "大字級"),
        ("fail factor", "fail 係數"),
        ("thresholds", "門檻"),
        ("fail on warn: every pair below AA fails the run.", "fail on warn：任何低於 AA 的配對都會讓這次失敗。"),
        ("fail on fail: only pairs below the fail line (threshold × fail factor) fail the run.", "fail on fail：只有低於 fail 線（門檻 × fail 係數）的配對會讓這次失敗。"),
        ("Palette", "色盤"),
        ("mode", "模式"),
        ("keys", "鍵數"),
        ("single theme", "單一主題"),
        ("degraded", "退化"),
        ("config file", "設定檔"),
        ("unresolved (runtime colour, gradient, unknown key…)", "未解析（執行期的顏色、漸層、查不到的鍵…）"),
        ("skipped (invisible: transparent or opacity 0)", "跳過（看不見：透明或 opacity 0）"),
        ("excluded (dead Foreground setter)", "排除（Foreground setter 是死的）"),
        ("exempted (IsEnabled=False; WCAG 1.4.3)", "豁免（IsEnabled=False；WCAG 1.4.3）"),
        ("suppressed via xamlcontrast-ignore", "被 xamlcontrast-ignore 壓掉"),
        ("VisualStateManager state colours (painted at runtime)", "VisualStateManager 的狀態顏色（執行期才畫）"),
        ("parse errors", "剖析錯誤"),
        ("not WPF/WinUI", "不是 WPF／WinUI"),
        ("invalid ignore comments", "無效的壓抑註解"),
        ("Not evaluated", "沒有評分"),
        ("unresolved by reason: ", "未解析的原因："),
        ("Unknown palette keys", "查不到的色盤鍵"),
        ("each one is a dead reference, a typo, or a palette file detection missed.", "每一個都是死引用、打字錯誤，或色盤偵測漏了某個檔。"),
        ("Baseline", "Baseline 比較"),
        ("new", "新增"),
        ("worsened", "惡化"),
        ("known debt", "已知債務"),
        ("the gate blocks only new and worsened pairs; known debt may only shrink.", "gate 只擋新增與惡化的配對；已知債務只能變少。"),
        (" (large)", "（大字級）"),
        (" (non-text)", "（非文字）"),
        ("exit 3: resolved 0 pairs — nothing was audited, this result does not mean the project passes", "exit 3：0 組配對解析得出 —— 什麼都沒稽核，這個結果不代表這個專案通過"),
        ("exit 3: palette detection failed and --strict-palette is set", "exit 3：色盤偵測失敗，而且設了 --strict-palette"),
        ("exit 3: only @% of colour pairs could be resolved (@ of @), below the @% floor — this result does not represent the project. See the unresolved breakdown above; pass --min-coverage 0 to proceed anyway.",
         "exit 3：只有 @% 的顏色配對解析得出（@／@），低於 @% 的下限 —— 這個結果不代表這個專案。未解析的細目看上面；真的要繼續就給 --min-coverage 0。"),
        ("exit 3: @ of @ XAML file(s) could not be parsed (only @% parsed, minimum @%) — the pairs inside them were not seen, so this result does not represent the project. Fix the parse errors listed above; pass --min-coverage 0 to proceed anyway.",
         "exit 3：@／@ 個 XAML 檔讀不進來（只有 @% 讀得進來，下限 @%）—— 它們裡面的配對沒有看到，所以這個結果不代表這個專案。先修好上面列出的剖析錯誤；真的要繼續就給 --min-coverage 0。"),
        ("exit 0: no new or worsened failures and no new unresolved pairs vs baseline", "exit 0：跟 baseline 比沒有新增或惡化的不合格，也沒有新增的未解析配對"),
        ("exit 0: no new or worsened failures vs baseline", "exit 0：跟 baseline 比沒有新增或惡化的不合格"),
        ("exit 1: @ pair(s) below threshold x @ (@ warn)", "exit 1：@ 組配對低於門檻 x @（@ 組 warn）"),
        ("exit 1: @ pair(s) below AA", "exit 1：@ 組配對低於 AA"),
        ("exit 0: all pairs meet AA", "exit 0：每一組配對都達到 AA"),
        ("scenario @: the list names no required controls, so nothing here checks for a short recording", "情境 @：清單沒有指名必要控制項，所以這裡沒有東西在擋「紀錄太短」"),
        ("scenario @: @ required control(s) present in every recording", "情境 @：@ 個必要控制項每一份紀錄都有"),
        ("screen @: @ theme(s) measured (@)", "畫面 @：量到 @ 個主題（@）"),
        ("measured: @ pair(s) graded, @ not graded", "量測：@ 組配對評得出來，@ 組沒有"),
        // ⚠ 政策的那幾個代號（non-text、exempt-inactive…）刻意不翻：它們跟上游情境清單裡的值
        //    逐字相同，翻了就貼不回去改了。括號裡那一段整個是代號＋數字，所以也在洞裡。
        ("policy: @ pair(s) graded under a declared policy from @ (@)", "政策：@ 組配對照 @ 宣告的政策評（@）"),
        ("  not graded:", "  沒有評分："),
        ("coverage: @% of the controls were graded (@ of @)", "覆蓋率：@% 的控制項評得出來（@／@）"),
        ("left out of coverage: @ control(s) with no text and no colour measurement (colour swatches, sliders, image-only)",
         "不算進覆蓋率：@ 個控制項沒有字、也沒有量顏色（色塊、滑桿、只有圖的）"),
        // --screen 的 exit 3 理由（2.5 起跟靜態入口一樣翻；路徑、控制項 id 在洞裡原樣保留）
        ("exit 3: @ does not match the expected fingerprint — the app, the exporter or one of the audited inputs is not the one this run expects",
         "exit 3：@ 跟期望的指紋對不上 —— App、匯出端或某一個被稽核的輸入檔不是這一跑預期的那一個"),
        ("exit 3: @ is missing @ control(s) that @ requires: @ -- this recording does not cover the scenario, so it does not mean the screens pass",
         "exit 3：@ 少了 @ 個 @ 要求的控制項：@ —— 這份紀錄沒有涵蓋整個情境，所以它不代表這些畫面通過"),
        ("exit 3: graded 0 pairs — nothing was audited, this result does not mean the screens pass",
         "exit 3：0 組配對評得出來 —— 什麼都沒稽核，這個結果不代表這些畫面通過"),
        ("exit 3: only @% of the controls could be graded (@ of @), below the @% floor — this result does not represent the screens. See the breakdown above; pass --min-coverage 0 to proceed anyway.",
         "exit 3：只有 @% 的控制項評得出來（@／@），低於 @% 的下限 —— 這個結果不代表這些畫面。細目看上面；真的要繼續就給 --min-coverage 0。"),
        ("  hint: @ of them are 'unknown-palette-key' — this project uses\n        @'s keys directly, and those brushes are defined inside the NuGet\n        package, not here — so there is nothing for static analysis to read, and\n        rootBackground won't recover them (it only supplies the window background).\n        The honest options are to declare the keys you care about in your own theme files\n        (which is what most apps on these libraries already do), or to accept that this\n        project isn't statically auditable yet — exit 3 says exactly that, and it is not a pass.",
         "  提示：其中 @ 筆是 'unknown-palette-key' —— 這個專案直接用 @ 的鍵，\n        而那些 brush 定義在 NuGet 套件裡面、不在這裡，所以靜態分析沒有東西可讀，\n        rootBackground 也救不回來（它只補視窗底色那一層）。\n        誠實的選擇有兩個：把你在意的鍵宣告在自己的主題檔裡（用這些函式庫的 App 大多\n        已經這樣做），或者接受這個專案目前還沒辦法靜態稽核 —— exit 3 講的就是這件事，\n        而它不算通過。"),
        ("@ of them are 'no-ancestor-background'", "其中 @ 筆是 'no-ancestor-background'"),
        ("@ of them have nothing underneath (@ 'no-ancestor-background', @ 'translucent-uncomposited')",
         "其中 @ 筆底下什麼都沒有（@ 筆 'no-ancestor-background'、@ 筆 'translucent-uncomposited'）"),
        ("  hint: @ — this project sets WPF's own\n        @ (the built-in Fluent theme, .NET 9+), so the brushes that paint\n        your windows live in the framework, not in this repo: there is no key of yours for\n        rootBackground to name, and nothing here for static analysis to read.\n        To get your own text measured, give rootBackground the window colour you actually\n        render, as a literal, and run once per theme (one config each):",
         "  提示：@ —— 這個專案設了 WPF 自己的 @（內建的 Fluent 主題，.NET 9+），\n        所以畫你視窗的那些 brush 住在框架裡、不在這個 repo：沒有一個屬於你的鍵可以給\n        rootBackground 指，靜態分析也沒有東西可讀。\n        要讓你自己的文字被量到，就把你實際畫出來的視窗顏色寫成字面值給 rootBackground，\n        每個主題各跑一次（各一份設定）："),
        ("        Inheriting a framework theme is a reasonable choice — it just is not evidence.", "        繼承框架的主題是合理的選擇 —— 只是它不構成證據。"),
        ("  hint: @ — this project merges @'s theme\n        dictionaries, and the implicit style that paints your windows lives inside that\n        NuGet package (compiled into the assembly), invisible to static analysis.",
         "  提示：@ —— 這個專案合併了 @ 的主題字典，\n        而畫你視窗的那個隱含樣式住在那個 NuGet 套件裡面（編進組件了），靜態分析看不到。"),
        ("        Its window background key resolves here from the library defaults this tool ships\n        (your repo doesn't declare it), so one line in xamlcontrast.config.json is enough:",
         "        它的視窗底色鍵在這裡解析得出來，值來自這支工具自己帶的函式庫預設值\n        （你的 repo 沒有宣告它），所以 xamlcontrast.config.json 加一行就夠了："),
        ("        Your own theme files do declare its window background key, so one line in\n        xamlcontrast.config.json is enough:",
         "        你自己的主題檔有宣告它的視窗底色鍵，所以 xamlcontrast.config.json\n        加一行就夠了："),
        ("        Measured on a public MahApps app: 135 pairs at 9.4% coverage -> 1161 at 83.5%.",
         "        在一個公開的 MahApps App 上實測：135 組配對、9.4% 覆蓋率 -> 1161 組、83.5%。"),
        ("        Your repo declares none of its background keys (@),\n        so they only exist inside the package. Give rootBackground the window colour you\n        actually render, as a literal, and run once per theme (one config each):",
         "        你的 repo 一個它的底色鍵都沒宣告（@），\n        所以那些鍵只存在套件裡面。把你實際畫出來的視窗顏色寫成字面值給 rootBackground，\n        每個主題各跑一次（各一份設定）："),
        ("        A key the palette doesn't have is a usage error (exit 2), not a shortcut.", "        色盤裡沒有的鍵是用法錯誤（exit 2），不是捷徑。"),
        ("  hint: @ — typical of an app built on a theme\n        library (MahApps, HandyControl, MaterialDesign, WPF-UI...), where the implicit style\n        that paints your windows lives inside the NuGet package, invisible to static analysis.\n        Declare your window background key once in xamlcontrast.config.json:",
         "  提示：@ —— 典型的「建立在主題函式庫上」的 App（MahApps、HandyControl、MaterialDesign、\n        WPF-UI…），畫你視窗的那個隱含樣式住在 NuGet 套件裡面，靜態分析看不到。\n        在 xamlcontrast.config.json 宣告一次你的視窗底色鍵："),
        ("        Use a key from your own theme files. Measured on NETworkManager: 9.4% -> 83.5%.",
         "        用你自己主題檔裡的鍵。在 NETworkManager 上實測：9.4% -> 83.5%。"),
        ("@ unresolved (@)", "@ 組未解析（@）"),
        ("@ skipped (invisible: transparent or opacity 0)", "@ 組跳過（看不見：透明或 opacity 0）"),
        ("@ excluded (dead Foreground setter)", "@ 組排除（Foreground setter 是死的）"),
        ("@ exempted (IsEnabled=False; WCAG 1.4.3)", "@ 組豁免（IsEnabled=False；WCAG 1.4.3）"),
        ("@ suppressed via xamlcontrast-ignore", "@ 組被 xamlcontrast-ignore 壓掉"),
        ("@ VisualStateManager state colour(s) not audited (painted at runtime)", "@ 個 VisualStateManager 的狀態顏色沒有稽核（執行期才畫）"),
        // --screen 量到停用而跳過的那一行（格式第 1.12 條）。enabled: false 是格式的欄位與值，照原樣留著
        ("disabled: @ pair(s) skipped -- the control was measured as disabled (enabled: false), and WCAG 1.4.3 sets no contrast minimum for an inactive control",
         "停用：跳過 @ 組配對 —— 量的時候控制項是停用的（enabled: false），而 WCAG 1.4.3 不要求停用的控制項有對比"),
        // --screen 的 HTML 報告（2.7，Report.MeasuredHtml.cs）。判定代號（fail／warn／ok／exempt／skipped-disabled）、
        // 原因代號與政策代號不翻：識別字，跟主控台與情境清單裡是同一組值
        (" @ pair(s) graded in @ recording(s), coverage @% of the controls seen.", " @ 組配對評得出來，分佈在 @ 份紀錄，覆蓋率 @%（看到的控制項裡）。"),
        ("Zero pairs graded", "0 組配對評得出來"),
        ("nothing was audited. An empty run is not a pass.", "什麼都沒稽核。空的一跑不算通過。"),
        ("@ · theme @", "@ · 主題 @"),
        ("platform @ · language @ · control state @ · scale @ · size @×@ · translation @",
         "平台 @ · 語言 @ · 控制項狀態 @ · 縮放 @ · 尺寸 @×@ · 翻譯模式 @"),
        ("recording @", "紀錄 @"),
        ("No pairs were graded in this recording.", "這份紀錄沒有評出任何配對。"),
        ("@ control(s) not graded in this recording", "這份紀錄裡 @ 個控制項沒有評分"),
        ("The colours shown are the composited foreground and background the exporter measured on screen; each ratio was computed on them. A pair's verdict is its worst reading across the themes of one screen.",
         "這裡畫的顏色是匯出端在螢幕上量到、已經合成過的字色與底色，每個比值都是拿它們算的。一組配對的判定是同一個畫面各主題裡最差的那一筆。"),
        ("exit 3 — the result cannot be trusted: 0 pairs graded, nothing was audited.", "exit 3 —— 結果不能信：0 組配對評得出來，什麼都沒稽核。"),
        ("exit 3 — the result cannot be trusted: only @% of the controls could be graded, below the @% floor.",
         "exit 3 —— 結果不能信：只有 @% 的控制項評得出來，低於 @% 的下限。"),
        ("exempt = the scenario list declares no minimum for it; skipped-disabled = every recording measured the control as disabled (enabled: false).",
         "exempt = 情境清單宣告它不設下限；skipped-disabled = 每一份紀錄都量到這個控制項是停用的（enabled: false）。"),
        ("recordings", "紀錄"),
        ("controls seen", "看到的控制項"),
        ("graded in every recording", "每一份紀錄都評到"),
        ("left out: no text, no colour measured", "不算：沒有字、也沒量顏色"),
        ("coverage of controls seen", "看到的控制項裡的覆蓋率"),
        ("Not graded", "沒有評分"),
        ("controls, not records: one control missing in two themes for the same reason counts once.",
         "單位是控制項，不是紀錄：同一個控制項在兩個主題下因為同一個原因沒評到，只算一個。"),
        ("Declared policy", "宣告的政策"),
        ("from the version-controlled scenario list: non-text is graded at 3:1, the exempt ones set no minimum.",
         "來自版本控制裡的情境清單：non-text 用 3:1 評，exempt 那幾種不設下限。"),
        ("pair verdict @, from theme @", "配對的判定是 @，來自主題 @"),
        ("one theme only", "只量到一個主題"),
        ("measured as disabled (enabled: false)", "量到停用（enabled: false）"),
        ("policy @", "政策 @"),
        ("font size not measured: graded at the normal-text threshold", "字級沒量到：用一般文字的門檻評"),
    ];

    /// <summary>
    /// 組出來的訊息裡的**片段**（finding 的說明、提示）。片段比對，所以一句話裡可以換好幾段。
    /// ⚠ 片段之間的分隔符號自己**不算「翻到了」** —— 不然一句英文只因為分號換成全形
    ///   就會被當成翻好了，交出去的是一句英文配一個中文標點。
    /// </summary>
    private static readonly (string En, string Zh)[] Pieces =
    [
        ("xamlcontrast-ignore has a commented-out element or text after it (not suppressed) — put the comment right before the element it is for",
         "xamlcontrast-ignore 後面接的是被註解掉的元素或文字（沒有壓掉）—— 註解要緊接在它要壓的那個元素前面"),
        ("malformed xamlcontrast-ignore comment (not suppressed) — write it as 'xamlcontrast-ignore: reason', lowercase, with the reason on the same line",
         "xamlcontrast-ignore 註解寫錯了（沒有壓掉）—— 要寫成 'xamlcontrast-ignore: 理由'，全小寫，理由寫在同一行"),
        ("xamlcontrast-ignore without a reason is invalid (not suppressed)", "xamlcontrast-ignore 沒有寫理由是無效的（沒有壓掉）"),
        ("config-forced theme pair: @ + @ (@ keys)", "config 指定的主題配對：@ + @（@ 個鍵）"),
        ("config-forced C# source: @ (@ keys)", "config 指定的 C# 來源：@（@ 個鍵）"),
        ("config-forced single-theme palette: @ (@ keys)", "config 指定的單一主題色盤：@（@ 個鍵）"),
        ("config-forced: no palette — auditing hardcoded colors only", "config 指定不用色盤 —— 只稽核寫死的顏色"),
        ("merged colour dictionaries: @ file(s), @ keys (dark + light)", "合併的色彩字典：@ 個檔、@ 個鍵（深色 + 淺色）"),
        ("merged colour dictionaries: @ file(s), @ keys (single theme)", "合併的色彩字典：@ 個檔、@ 個鍵（單一主題）"),
        ("auto-detected theme pair: @ + @ (@ keys)", "自動偵測到的主題配對：@ + @（@ 個鍵）"),
        ("auto-detected C# source of truth: @ (@ keys; assuming tuple = key, dark, light)", "自動偵測到的 C# 真相源：@（@ 個鍵；假設元組是 key、dark、light）"),
        ("auto-detected single-theme palette: @ (@ keys)", "自動偵測到的單一主題色盤：@（@ 個鍵）"),
        ("no usable palette — every colour key the dictionaries define has a value the tool cannot read; auditing hardcoded colors only",
         "沒有可用的色盤 —— 字典定義的每一個色彩鍵，值都是這支工具讀不懂的；只稽核寫死的顏色"),
        ("no palette found (no ResourceDictionary color keys, no C# tuples) — auditing hardcoded colors only",
         "找不到色盤（沒有 ResourceDictionary 的色彩鍵，也沒有 C# 元組）—— 只稽核寫死的顏色"),
        ("no palette found outside test/sample paths — skipped @ candidate file(s) under test/sample paths: ",
         "測試／範例路徑之外找不到色盤 —— 跳過了 @ 個在測試／範例路徑底下的候選檔："),
        ("@. If they are the app's palette, name them in @ (palette.mode \"pair\" with darkFile/lightFile, or \"single\" with darkFile) — auditing hardcoded colors only",
         "@。如果那些就是這個 App 的色盤，在 @ 裡指名它們（palette.mode \"pair\" 配 darkFile／lightFile，或 \"single\" 配 darkFile）—— 只稽核寫死的顏色"),
        ("; !! these look like separate themes the file names don't tell apart (no 'dark'/'light' in them) — only the first definition of each key is graded; name the files *Dark*/*Light* or set palette.mode \"pair\" in xamlcontrast.config.json",
         "；!! 這些看起來是不同的主題，但檔名分不出來（裡面沒有 'dark'／'light'）—— 每個鍵只評第一個定義；把檔名改成 *Dark*／*Light*，或在 xamlcontrast.config.json 設 palette.mode \"pair\""),
        ("; !! @ key(s) defined with conflicting values (resource scoping not modelled — first themed definition wins): ",
         "；!! 有 @ 個鍵定義了互相衝突的值（資源作用範圍沒有建模 —— 第一個帶主題的定義勝出）："),
        ("; !! @ key(s) dropped — a theme defines them with a colour value the tool cannot read or a Color reference it cannot find for that theme (uses are counted as unknown-palette-key): ",
         "；!! 剔除了 @ 個鍵 —— 某個主題給的色值這支工具讀不懂，或是它指的 Color 在那個主題裡找不到（用到它的地方記成 unknown-palette-key）："),
        ("; @ application scope(s) resolved separately", "；@ 個應用程式作用域各自解析"),
        (" + shared", " + 共用區"),
        ("; unused candidates: ", "；沒有用到的候選檔："),
        ("the project defines no palette of its own (no ResourceDictionary colour keys, no C# tuples); the @ key(s) in use here are @ (@) — hard-coded colours are audited as usual",
         "這個專案自己沒有定義色盤（沒有 ResourceDictionary 的色彩鍵，也沒有 C# 元組）；這裡用到的 @ 個鍵是 @（@）—— 寫死的顏色照舊稽核"),
        ("; + @ @ the project doesn't define (@)", "；+ @ 個 @ 是這個專案沒有定義的（@）"),
        ("; @ key(s) that follow the user's accent colour stay unresolved", "；@ 個跟隨使用者強調色的鍵維持未解析"),
        ("WPF-UI default theme brush(es)", "WPF-UI 的內建主題 brush"),
        ("MaterialDesign default theme brush(es)", "MaterialDesign 的內建主題 brush"),
        ("HandyControl default theme brush(es)", "HandyControl 的內建主題 brush"),
        ("WinUI default theme resource(s) (Fluent theme)", "WinUI 的內建主題資源（Fluent 主題）"),
        ("default theme brush(es) (@, only where they agree)", "內建主題 brush（@，只收它們一致的那些）"),
    ];
    private static readonly Lazy<(Regex Re, string Zh)[]> Notes =
        new(() => Build(Lines, whole: true));
    private static readonly Lazy<(Regex Re, string Zh)[]> Fragments = new(() => Build(Pieces, whole: false));

    /// <summary>工具自己寫的整句。翻不到就照英文印（不要交出一句半中半英的話）。</summary>
    public static string Note(string n) => TryNote(n, out var zh) ? zh : n;

    public static bool TryNote(string n, out string zh)
    {
        zh = n;
        if (n.Length > Longest) return false;
        foreach (var (re, text) in Notes.Value)
            if (re.Match(n) is { Success: true } m)
            {
                zh = m.Result(text);
                return true;
            }
        return false;
    }

    /// <summary>
    /// 一筆 finding 的訊息。片段照順序一段一段換 —— **一段都沒換到就算翻不到**，
    /// 照英文印（不要交出一句半中半英的話）。
    /// </summary>
    public static string Message(string m) => TryMessage(m, out var zh) ? zh : m;

    public static bool TryMessage(string m, out string zh)
    {
        zh = m;
        if (m.Length > Longest) return false;
        var text = m;
        var hit = false;
        foreach (var (re, piece) in Fragments.Value)
            if (re.IsMatch(text))
            {
                text = re.Replace(text, piece);
                hit = true;
            }
        if (!hit) return false;
        zh = text;
        return true;
    }

    /// <summary>
    /// 把「英文模板裡的 `@`」換成擷取群組。`whole` 為真時整行要對得上（note 只有一種寫法），
    /// 為假時當片段比對（訊息是組出來的）。
    /// </summary>
    private static (Regex Re, string Zh)[] Build((string En, string Zh)[] table, bool whole)
    {
        var made = new (Regex, string)[table.Length];
        for (var i = 0; i < table.Length; i++)
        {
            var (en, zh) = table[i];
            var holes = en.Count(c => c == Hole);
            if (holes != zh.Count(c => c == Hole))
                throw new InvalidOperationException(
                    $"the English and Chinese text do not have the same number of '{Hole}' holes: {en}");

            // ⚠ 是 `(.*?)` 不是 `(.+?)`：洞可以是空的 —— `{note}`、`{accent}`、`{(n > 5 ? ", …" : "")}`
            //   這些後綴大半時候就是空字串。要求至少一個字元的話，那幾句永遠對不上，
            //   然後**安靜地印英文** —— 看起來像沒翻，其實是比對規則把它擋掉了。
            var pattern = string.Join("(.*?)", en.Split(Hole).Select(Regex.Escape));
            // ⚠ 用 \A…\z 而不是 ^…$：`$` 在結尾的換行之前也成立，而 Markdown 那些句子本身帶 \n，
            //   拿 `$` 比會讓「同一句但多一個換行」也算對上，然後把那個換行吃掉。
            // Singleline 讓 `.` 也吃換行（同上，Markdown 的句子跨行）。
            var options = RegexOptions.CultureInvariant;
            if (whole)
            {
                pattern = @"\A" + pattern + @"\z";
                options |= RegexOptions.Singleline;
            }
            // ⚠ **不要加 `RegexOptions.NonBacktracking`。** 它在這種樣式下
            //   （整段都是跳脫過的字面值 + `(.+?)`）會回報 `Success == true` 而**擷取群組是空的**
            //   —— 2026-12-10 實測，貪婪、惰性、有無 Singleline 都一樣。
            //   那個失敗不會丟例外，只會讓每個數字從中文訊息裡消失（`**有  本字典讀不到**`），
            //   所以靠的是 `Timeout`：這裡的樣式不可能災難性回溯，逾時只是對「掃描來的字很長」留一道保險。
            made[i] = (new Regex(pattern, options, Timeout),
                       string.Join("", zh.Split(Hole).Select((p, k) => k == 0 ? p : "${" + k + "}" + p)));
        }
        return made;
    }

    private const char Hole = '@';

    /// <summary>比對一條樣式的上限。掃描來的鍵名可以很長，而翻譯失敗絕不能變成當掉。</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
}
