# XamlContrast 公開介面盤點（2026-12-24 全面稽核，第一階段）

> - **盤點日期**：2026-12-24
> - **基準 commit**：`f5a3acc`（main，`chore(release): 2.4.0 (#103)`）
> - **最新 release tag**：`v2.4.0`，與 main 同一個 commit；`v2` 移動式 tag 也指在這裡
> - **套件**：`Cornhsu.XamlContrast`（dotnet tool，指令 `xamlcontrast`）＋ 同 repo 的 GitHub Action（`action.yml`）
>
> **方法**：以程式碼為準，文件只作對照。讀 `src/` 的 CLI 與 Core、`action.yml`、兩個 csproj；用 Release 建置的
> `xamlcontrast.exe` 實跑 `--help`、`--rules`、幾組旗標組合（素材放 repo 外的暫存目錄）。
> 下文的「來源」寫 `檔案:行號`，以 `f5a3acc` 為準。
>
> **跟 `docs/公開介面盤點.md` 的關係**：那份是 1.0 凍結前（v0.6.1，2026-10-21）的盤點加上之後的補記，
> 保留作歷史紀錄。這份是 2.4.0 當下從程式碼重新列一次的完整清單，兩份不互相取代。
>
> 本文件只列介面本身。文件與程式碼對不上的地方、沒有測試守著的介面，交給稽核的後續階段處理，不寫在這裡。

---

## 0. 摘要

| 面 | 數量 | 凍結狀態 |
|---|---|---|
| 入口 | 5 種：稽核（預設）、`--rules`、`--screen`、`--push`、`--help`／`--version` | 稽核、`--rules`、`--screen` 在凍結面；`--push` 實驗性 |
| CLI 旗標 | 30 個（含 `--`、`-h`；不含位置參數） | `--push`／`--server`／`--commit`／`--branch` 以外都在第 1 面 |
| 退出碼 | 0／1／2／3（`--push` 只有 0／2） | 第 2 面 |
| JSON 報告 | `schemaVersion` 6，頂層 7 欄、`summary` 32 欄、`findings[]` 17 欄 | 第 3 面，形狀在 `docs/report.schema.json` |
| SARIF | 1 條規則 `wcag-contrast` | 規則 id 與等級對應凍結 |
| Markdown／console／HTML | 給人看 | 不凍結（presentation） |
| MSBuild 診斷 | `XC0001`／`XC0002`／`XC0003` | 第 1 面（旗標）；代碼是對外名稱 |
| Action | 12 inputs、0 outputs、10 個 step | 第 4 面 |
| config 檔 | 24 個葉欄位（8 個區段物件），另放行頂層 `$schema` | 第 5 面 |
| baseline 檔 | `schemaVersion` 1、`keyVersion` 2 | 第 6 面 |
| 環境變數 | 16 個（CLI 讀的） | 統計開關屬協定；push 的屬實驗性 |

**v2.4.0 之後未發佈的變更：無。** `git diff v2.4.0..main` 是空的（兩者都是 `f5a3acc`）。下文每一項都已隨 2.4.0 發佈。

---

## 1. 入口與指令形狀

單一執行檔、沒有子指令（`xamlcontrast push`、`xamlcontrast rules` 都會被當成「稽核名叫 push／rules 的目錄」）。
CLI 組件用 top-level statements，`AssemblyName` = `xamlcontrast`、`ToolCommandName` = `xamlcontrast`、
`PackageId` = `Cornhsu.XamlContrast`、`TargetFramework` = `net10.0`、沒有設 `RollForward`
（`src/XamlContrast.Cli/XamlContrast.Cli.csproj`）。

```
xamlcontrast <project-root> [options]
xamlcontrast [options] -- <project-root>
xamlcontrast --rules [--config <path>] [--lang <id>]
xamlcontrast --screen <screen.json> [--screen …] --expect-fingerprint <fp.json> --expectations <list.json> [options]
xamlcontrast --push <report.json> [--server <url>] [--commit <sha>] [--branch <name>]
xamlcontrast --help | -h | --version
```

旗標解析一次由左到右掃完（`Program.cs:47-177`），之後依序分流：

| 順序 | 條件 | 走哪裡 | 來源 |
|---|---|---|---|
| — | 掃到 `-h`／`--help` | 印 usage 到 stdout、exit 0（掃到就結束，後面的字不看） | `Program.cs:160-162` |
| — | 掃到 `--version` | 印版本（去掉 `+sha`；組件沒帶版本時印 `unknown`）、exit 0 | `Program.cs:169-171` |
| 1 | `--rules` | 印規則目錄、exit 0 | `Program.cs:195-221` |
| 2 | `--push` | 上傳既有報告 | `Program.cs:225-247` |
| 3 | `--server`／`--commit`／`--branch` 而沒有 `--push` | exit 2 | `Program.cs:248-253` |
| 4 | `--expect-fingerprint`／`--expectations` 而沒有 `--screen` | exit 2 | `Program.cs:259-263` |
| 5 | `--screen` | 畫面量測入口 | `Program.cs:264-313` |
| 6 | 其餘 | 靜態稽核 | `Program.cs:316-500` |

`--lang` 不是英文時，在分流前把 `Console.OutputEncoding` 設成 UTF-8（無 BOM）；`--rules` 一律設（`Program.cs:186-190`、`:217-218`）。

---

## 2. CLI 旗標

### 2.1 總表

「值的驗法」一欄：**路徑型** = 必填、不得以 `-` 開頭（`OutputPath`，`Program.cs:514-521`）；
**字串型** = 必填、不得是空白、不得以 `-` 開頭（`FlagValue`，`Program.cs:525-532`）。

| 旗標 | 值 | 預設 | 作用 | 錯誤 → exit 2 的訊息（stderr） | 哪些入口吃它 | 來源 |
|---|---|---|---|---|---|---|
| `<project-root>` | 目錄 | 必填（稽核） | 掃描根；config 預設從這裡讀 | 缺 → usage 印到 stderr；`root not found: <path>`；第二個位置參數 → `unknown argument: <x>` | 稽核 | `:173`、`:331-345` |
| `--` | — | — | 之後的字一律是位置參數（只收一個 root） | 多一個 → `unknown argument` | 稽核 | `:151-159` |
| `--json <path>` | 路徑型 | 不輸出 | JSON 報告（第 4.2 節） | `--json takes a file path[, got '<x>' (an option?) …]`；寫不出去 → `cannot write json to <path>: <msg>` | 稽核 | `:106-109`、`:481` |
| `--sarif <path>` | 路徑型 | 不輸出 | SARIF 2.1.0 | 同上（`sarif`） | 稽核 | `:110-113`、`:483` |
| `--md <path>` | 路徑型 | 不輸出 | Markdown 報告 | 同上（`markdown`） | 稽核 | `:114-117`、`:491` |
| `--html <path>` | 路徑型 | 不輸出 | 單檔 HTML 報告 | 同上（`html`） | 稽核 | `:118-121`、`:494` |
| `--fail-on <warn\|fail>` | 恰好 `warn` 或 `fail`（分大小寫） | config 的 `failOn`，再退回 `warn` | gate：`warn` = 低於 AA 就擋；`fail` = 只擋 fail 線以下 | `--fail-on takes 'warn' or 'fail'` | 稽核、`--screen` | `:101-105`、`:393`、`:312` |
| `--strict-palette` | — | config 的 `strictPalette`（取 OR） | 色盤偵測退化 → exit 3 | — | 稽核 | `:53`、`:394` |
| `--min-coverage <0-100>` | 數字（InvariantCulture、接受指數記法；拒 NaN／Infinity） | config 的 `minCoverage`，再退回 50 | 覆蓋率下限，低於 → exit 3；0 = 關 | `--min-coverage takes a number between 0 and 100` | 稽核、`--screen` | `:85-94`、`:403`、`:311` |
| `--baseline <path>` | 路徑型 | — | ratchet：只擋新增與惡化 | 與 `--write-baseline` 並用 → `--baseline and --write-baseline cannot be used together`；檔案不在 → `baseline not found: <path>`；不合法 → `baseline is not valid (<path>): <msg>`（＋必要時 `regenerate it with --write-baseline`） | 稽核 | `:124-127`、`:316-320`、`:408-435` |
| `--write-baseline <path>` | 路徑型 | — | 把低於 AA 的每一組（fail＋warn）凍成已知債；只在判定為 0 時寫 | 寫不出去 → `cannot write baseline to …` | 稽核 | `:128-131`、`:488-489` |
| `--fail-on-new-unresolved` | — | config 的 `failOnNewUnresolved`（取 OR） | `--baseline` 下 unresolved 比 baseline 多也擋 | 沒有 `--baseline` → exit 2 並說明；baseline 沒有 `unresolved` 段（1.3 之前寫的）→ exit 2 | 稽核 | `:54`、`:324-329`、`:428-434` |
| `--msbuild` | — | 關 | 判定後另印 MSBuild 診斷（第 4.6 節） | — | 稽核 | `:56`、`:468` |
| `--config <path>` | 路徑型 | `<root>/xamlcontrast.config.json`；`--rules`／`--screen` 是 `<CWD>/xamlcontrast.config.json` | 換一份 config | 檔案不在 → `config error: config file not found: <path>`（稽核）；`--rules` 下不加 `config error:` 前綴 | 稽核、`--rules`、`--screen` | `:62-65`、`:213`、`:304`、`:356`；`Config.cs:169-176` |
| `--exclude <fragment>` | 字串型，非空 | — | 專案內相對路徑**含**這段字的 XAML 不稽核（不分大小寫、可重複；與 config 的 `exclude` 取聯集）；色盤與索引照舊讀全專案 | `--exclude needs a non-empty path fragment`／`--exclude takes a path fragment` | 稽核 | `:67-71`、`:359` |
| `--only <file\|folder>` | 字串型，非空 | 全部 | 只稽核這些（可重複） | 對不到任何 XAML → `--only matched no XAML file under <root>: '<v>'`（稽核之後、任何輸出之前） | 稽核 | `:72-76`、`:360`、`:448-453` |
| `--lang <id>` | `en` 或 `zh-Hant` | `en` | console、Markdown、HTML 的語言；JSON／SARIF／MSBuild／用法錯誤一律英文 | `--lang must be one of: en, zh-Hant` | 稽核、`--rules`、`--screen` | `:95-100`；`Lang.cs` |
| `--show-ok` | — | 關 | console 列出通過的配對 | — | 稽核、`--screen` | `:51`、`:455`、`:312` |
| `--show-unresolved` | — | 關 | console 逐筆列出 unresolved（只在有時才印） | — | 稽核 | `:52`、`:456-457` |
| `--stats-preview` | — | 關 | 印出這次會送的匿名統計與送不送，什麼都不送（stderr） | — | 稽核 | `:55`、`:498` |
| `--rules` | — | — | 印規則目錄（第 4.8 節），不需要 root | 與 root、`--json`、`--sarif`、`--md`、`--html`、`--baseline`、`--write-baseline`、`--push`、`--exclude`、`--only`、`--screen`、`--msbuild`、`--stats-preview` 並用 → `--rules prints the rule catalogue and audits nothing — drop …` | `--rules` | `:166-168`、`:195-221` |
| `--screen <path>` | 路徑（必填、不得以 `-` 開頭），可重複 | — | 畫面量測入口（第 8 節） | `--screen needs a file path`；同一份給兩次（不分大小寫）→ `--screen was given the same file twice`；與靜態稽核的輸入並用 → `--screen audits measured screen data, not a project — drop …`；缺 `--expect-fingerprint`／`--expectations` → 點名要補 | `--screen` | `:58-61`、`:264-302` |
| `--expect-fingerprint <path>` | 同上 | — | 期望的指紋 | `--expect-fingerprint needs a file path`；沒有 `--screen` → exit 2 | `--screen`（必填） | `:77-80` |
| `--expectations <path>` | 同上 | — | 版本控制裡的情境清單 | `--expectations needs a file path`；沒有 `--screen` → exit 2 | `--screen`（必填） | `:81-84` |
| `--push <path>` | 路徑型 | — | （實驗性）上傳 `--json` 寫的報告 | 與 root、`--`、任何稽核或量測旗標並用 → `--push uploads an existing report and does not audit — drop …` | `--push` | `:133-136`、`:225-247` |
| `--server <url>` | 字串型 | `XAMLCONTRAST_SERVER` | （實驗性）儀表板位址 | 沒有 `--push` → `--server only works with --push <report.json> (experimental)` | `--push` | `:137-140` |
| `--commit <sha>` | 字串型 | `GITHUB_SHA` | （實驗性） | 同上 | `--push` | `:141-144` |
| `--branch <name>` | 字串型 | `GITHUB_HEAD_REF`，再 `GITHUB_REF_NAME` | （實驗性） | 同上 | `--push` | `:145-148` |
| `-h`、`--help` | — | — | usage → stdout | — | 全部 | `:160-162`、`:670-766` |
| `--version` | — | — | 版本 → stdout | — | 全部 | `:169-171` |
| 其他 `-` 開頭的字 | — | — | — | `unknown argument: <x>` | — | `:172-175` |

同一個非重複旗標給兩次，後者勝（每個 case 直接覆寫變數）。

### 2.2 優先序

- gate：`--fail-on` > config `failOn` > `warn`，是真正的覆寫（`Program.cs:393`）。
- `strictPalette`、`failOnNewUnresolved`：旗標與 config 取 OR，只能打開（`:394`、`:397`）。
- `minCoverage`：旗標雙向覆寫 config（`:403`）。
- `exclude`：旗標與 config 取聯集；`--only` 只有命令列有（`Config.cs:73-81`）。
- config 寫了 `failOnNewUnresolved: true` 而這次沒有 `--baseline`／`--write-baseline`：stderr 印 `note:`，不是錯誤（`:398-400`）。

### 2.3 實測過的組合（本機，2026-12-24）

| 指令 | 結果 |
|---|---|
| `--rules` 加 `--fail-on fail`／`--min-coverage 90`／`--strict-palette`／`--show-ok`／`--fail-on-new-unresolved`／`--expectations x.json`／`--server http://x`／`--` | 都是 exit 0，照常印規則目錄，旗標不作用 |
| `--rules` 而 CWD 有 `xamlcontrast.config.json`（`normalText: 7`），不帶 `--config` | 印 7.0:1 與「config file changed these」 |
| `--push r.json --rules` | exit 2，`--rules … drop --push` |
| `--screen …（三個必填）… --config nope.json` | 未處理的 `ConfigException`、堆疊印到 stderr，退出碼不在 0–3 |
| `--screen …（三個必填）…`，CWD 的 config 有未知屬性 | 同上 |
| `--version`（原始碼建置） | `0.0.0-dev` |

---

## 3. 退出碼

### 3.1 靜態稽核（`DecideExit`，`Program.cs:553-667`）

先中先回：

| # | 條件 | 碼 | stdout 的結論行（英文） |
|---|---|---|---|
| 1 | 旗標錯誤（2.1 表的每一種）、缺 root、root 不存在 | 2 | （stderr） |
| 2 | config 錯誤（`ConfigException`）；列舉專案目錄 IO／權限錯誤 | 2 | stderr `config error: …`／`cannot read the project under …` |
| 3 | `rootBackground` 在偵測到的色盤裡解析不出顏色 | 2 | stderr `config error: rootBackground '<v>' is not a colour or a key in the detected palette (<n> keys)` |
| 4 | `--baseline` 檔不存在、不合法；開了 failOnNewUnresolved 而檔案沒有 `unresolved` 段 | 2 | stderr |
| 5 | 稽核時讀不到專案（IO／權限） | 2 | stderr |
| 6 | `--only` 對不到任何 XAML | 2 | stderr |
| 7 | 0 組配對 | 3 | `exit 3: resolved 0 pairs — nothing was audited, …`（必要時附求救提示） |
| 8 | strictPalette 且色盤退化 | 3 | `exit 3: palette detection failed and --strict-palette is set` |
| 9 | `CoveragePercent`（四捨五入到一位）< 下限 | 3 | `exit 3: only N% of colour pairs could be resolved (p of t), below the M% floor — …` |
| 10 | `--write-baseline` | 0 | （之後寫檔，印 `baseline written: <path> (<n> known pair(s) below AA)`） |
| 11 | `--baseline`：新增／惡化（只看目前 gate 擋的）；或 failOnNewUnresolved 且 unresolved 變多 | 1 | `exit 1: <n> new / <m> worsened failure(s)[, <k> new unresolved pair(s)] vs baseline` |
| 11' | `--baseline` 通過 | 0 | `exit 0: no new or worsened failures [and no new unresolved pairs ]vs baseline` |
| 12 | fail > 0 | 1 | `exit 1: <n> pair(s) below threshold x <failFactor> (<w> warn)` |
| 13 | gate warn 且 warn > 0 | 1 | `exit 1: <w> pair(s) below AA` |
| 14 | 其餘 | 0 | `exit 0: no fail, but <w> pair(s) below AA (--fail-on fail \| "failOn": "fail" in xamlcontrast.config.json)` 或 `exit 0: all pairs meet AA` |
| 15 | 判定之後依序寫 `--json` → `--sarif` → baseline → `--md` → `--html`，任何一個寫不出去 | 2 | stderr `cannot write <label> to <path>: <msg>`；先寫好的檔留著，JSON 的 `exitCode` 記的是判定 |
| 16 | 全部寫完才送匿名統計，不改退出碼 | 同上 | — |

`--msbuild` 在判定之後、寫輸出檔之前印（`:468`）。

### 3.2 `--screen`（`Measured.Run`／`Decide`，`Measured.cs:28-133`）

| # | 條件 | 碼 | 輸出 |
|---|---|---|---|
| 1 | 旗標錯誤（含缺兩個必填、帶靜態稽核的輸入、同檔兩次） | 2 | stderr |
| 2 | ~~`ToolConfig.Load` 丟 `IOException`／`JsonException`／`InvalidDataException`~~ | （2） | 走不到：`Program.cs:305` 的 catch 是死碼。`Load` 不會丟這三種 —— 讀檔失敗與 JSON 錯誤在 `Config.cs:184-188` 就轉成 `ConfigException`，整支 `Load` 也沒有丟 `InvalidDataException` 的地方。所以 `--screen` 下每一種設定檔錯誤都是 2' |
| 2' | `ToolConfig.Load` 丟 `ConfigException`（`--config` 指的檔不在、讀不到、JSON 壞、未知屬性、範圍錯誤…） | 未處理例外（契約外） | 見 2.3 實測 |
| 3 | 指紋、清單、畫面讀不了／JSON 壞／版本不認得／已知欄位不合法 | 2 | **stdout** `could not read the screen data: <msg>` |
| 4 | 清單點名這個版本沒有的規則 | 2 | stdout `exit 2: the scenario list asks XamlContrast for rule(s) this version does not have: …` |
| 5 | 畫面的 `combination.scenario` ≠ 清單的 `scenario` | 2 | stdout `exit 2: <path> records scenario …` |
| 6 | 指紋對不上 | 3 | stdout `exit 3: <path> does not match the expected fingerprint — …` |
| 7 | 缺 `requiredControls` 裡的控制項 | 3 | stdout `exit 3: <path> is missing <n> control(s) that <list> requires: …` |
| 8 | 0 組評出 | 3 | stdout `exit 3: graded 0 pairs — …` |
| 9 | 覆蓋率 < 下限 | 3 | stdout `exit 3: only N% of the controls could be graded …` |
| 10 | fail > 0；或 gate warn 且 warn > 0 | 1 | 沒有結論行 |
| 11 | 其餘 | 0 | 沒有結論行 |

不送匿名統計。

### 3.3 `--rules`

0（印完）；2（與稽核輸入並用、`--lang` 不認得、`ConfigException`）。

### 3.4 `--push`（實驗性，`Push.cs`）

0 = 伺服器回 2xx；2 = 其他一切（用法、token、檔案、報告信封、連不上、逾時 60 秒、非 2xx、3xx 不跟）。不會是 1 或 3。

---

## 4. 輸出

### 4.1 console（stdout）

不凍結。`Report.ToConsole`（`Report.cs:521`）＋ 結論行（`Program.cs`）＋ `--show-unresolved` 的 `===== unresolved (N) =====` 區塊
（`Report.UnresolvedList`，依原因、檔名、行號排序，`Report.cs:222-231`）＋ baseline 模式的
`baseline: known debt …, paid off …`、`NEW failure:`、`WORSENED:`、`baseline: unresolved known …, resolved …, new …`、
`NEW unresolved:`、`MORE unresolved:`（`Program.cs:602-647`）＋ 寫檔確認行 `<label> written: <path>`。
帶資料的每一行經 `Report.ConsoleSafe`（控制字元與 U+2028／U+2029 → `\n`／`\r`／`\uXXXX`，`Report.cs:257-271`）。
`README.md`「What it looks like」的示範區塊由 `scripts/verify-readme-sample.ps1` 對實跑輸出（CI）。

### 4.2 JSON（`--json`，`Report.ToJson`，`Report.cs:315-450`）

`schemaVersion` 6（`Report.JsonSchemaVersion`），縮排、每個欄位一律輸出（沒有值是 `null`／`[]`／`{}`）。
形狀的真相源是 `docs/report.schema.json`，`JsonReportContractTests` 釘它與實際輸出一致。

| 層 | 欄位（依輸出順序） |
|---|---|
| 頂層 | `schemaVersion`、`toolVersion`、`exitCode`、`summary`、`unresolvedSites`、`stateColorSites`、`findings` |
| `summary` | `paletteMode`、`paletteDegraded`、`paletteDetail`、`paletteKeys`、`singleTheme`、`configLoaded`、`thresholds{normalText,largeText,failFactor}`、`failOn`、`minCoverage`、`strictPalette`、`failOnNewUnresolved`、`files`、`pairs`、`coverage`、`unresolved`、`unresolvedBy{}`、`unknownKeys{}`、`skipped`、`deadForeground`、`disabledExempt`、`converterPairs`、`uiComponentPairs`、`parseErrors`、`parseErrorFiles[]`、`auditedDialect`、`nonWpfFiles`、`nonWpfFileList[]`、`suppressed`、`stateColors`、`invalidIgnoreCount`、`invalidIgnores[]`、`counts{fail,warn,ok,decorative}` |
| `unresolvedSites[]` | `file`、`line`、`reason`、`value`、`baseline`（known／new／worsened／null） |
| `stateColorSites[]` | `file`、`line`、`state`、`kind`（`animation`／`setter`）、`property`、`target` |
| `findings[]` | `file`、`line`、`element`、`fg`、`bg`、`ratioDark`、`ratioLight`、`colors{dark{fg,bg}\|null, light{fg,bg}\|null}`、`threshold`、`category`、`symmetry`、`isText`、`isLargeText`、`fontSize`、`theme`、`component`（`border`／`fill`／`focus-visual`／null）、`baseline` |

列舉：

| 欄位 | 值 | 開放／封閉 |
|---|---|---|
| `category` | `ok`、`warn`、`fail`、`decorative` | 封閉 |
| `symmetry` | `both-low`、`dark-fails`、`light-fails`、`single-theme`、`null`（ok／decorative） | 封閉 |
| `baseline` | `known`、`new`、`worsened`、`null` | 封閉 |
| `reason`／`unresolvedBy` 的鍵 | `no-ancestor-background`、`bound-or-gradient`、`unknown-palette-key`、`translucent-uncomposited`、`same-brush-pair`、`over-sibling-content`、`in-style-template`、`unknown-style-key`、`template-painted`、`inherited-foreground`、`content-style-trigger`、`bound-content`、`avalonia-selector`（13 個，`Report.ReasonLabel`，`Report.cs:53-68`） | 開放 |
| `paletteMode` | `pair`、`csharp`、`single`、`none` | 開放 |
| `failOn` | `warn`、`fail` | 開放 |
| `theme` | `dark`、`light`、`null` | 開放 |
| `auditedDialect` | `WPF or WinUI/UWP`、`Avalonia`、`.NET MAUI`（`DialectScope.cs:38-64` 的顯示名稱，**不是** config `dialect` 收的 `wpf`／`avalonia`／`maui`；沒選方言時是 `WPF or WinUI/UWP`） | 開放（`report.schema.json:48` 寫明 open set） |

### 4.3 SARIF（`--sarif`，`Report.ToSarif`，`Report.cs:457-516`）

SARIF 2.1.0，省略 null。只輸出 fail 與 warn（文字與非文字的配對都是這一條規則）。

| 路徑 | 值 |
|---|---|
| `version` | `2.1.0` |
| `runs[0].tool.driver` | `name` `XamlContrast`、`version`（工具版本；讀不到時 `0.0.0`）、`informationUri` repo 網址、`rules[0]` = `{id: wcag-contrast, name: WcagContrast, shortDescription.text: "Text contrast below WCAG 2.x AA", helpUri: …#readme}` |
| `results[].ruleId` | `wcag-contrast` |
| `results[].level` | fail → `error`、warn → `warning`（表示嚴重度，不跟 gate） |
| `results[].message.text` | `Contrast <ratio> — needs <need>:1 (fg=<fg>, bg=<bg>, <symmetry>, <element>)`；`<ratio>` 是 `X:1 dark / Y:1 light` 或 `X:1 (dark theme only)`；InvariantCulture |
| `results[].locations[0].physicalLocation` | `artifactLocation.uri` = root 相對、正斜線、未編碼；`region.startLine` = `max(line, 1)` |

### 4.4 Markdown（`--md`，`Report.ToMarkdown`，`Report.cs:690`）

不凍結。標題 `## XamlContrast — WCAG contrast audit`；結論依最終判定：0 → `✅ **PASS**`，其他 → `❌ **FAIL**`；
fail／warn 表、`Not evaluated` 段、提示框。跟 `--lang` 走。Action 的 PR 留言貼的就是它。

### 4.5 HTML（`--html`，`Report.Html.cs`）

不凍結（版面）。單檔、無 script、無外部資源；CSP
`default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'`（`Report.Html.cs:45`）；
`<title>XamlContrast — [<verdict> · ]<n> fail, <m> warn</title>`。跟 `--lang` 走。

### 4.6 MSBuild 診斷（`--msbuild`，`Report.MsBuild.cs`）

印到 stdout，fail／warn 依檔名、行號排序：

```
<完整路徑>(<line>,1): error XC0001: <element>: <fg> on <bg> is <ratios>, needs <need>:1 (fail|warn[, known debt in the baseline])
<完整路徑>(<line>,1): warning XC0002: …
XamlContrast : error XC0003: the audit result can't be trusted (exit 3) — see the messages above
```

- `XC0001`：這次 gate 擋的（`--baseline` 下只有新增或惡化）。
- `XC0002`：低於 AA 但這次不擋（`--fail-on fail` 下的 warn、baseline 已知債、`--write-baseline` 的全部）。
- `XC0003`：判定是 3 時多一行。exit 2 不印任何診斷。

### 4.7 baseline 檔（`--write-baseline`，`Baseline.Write`）

```json
{ "schemaVersion": 1, "keyVersion": 2, "comment": "XamlContrast baseline — known debt; may only shrink",
  "entries": [ { "file", "element", "fg", "bg", "count", "worst" } ],
  "unresolved": [ { "file", "reason", "value", "count" } ] }
```

- `entries`：低於 AA 的每一組（fail＋warn），鍵 `file|element|fg|bg`（不含行號）。`unresolved`（1.3 起）：鍵 `file|reason|value`。
- 讀取（`Baseline.Parse`，`Baseline.cs:138-237`）：屬性名不分大小寫；缺 `schemaVersion`（0.x）、比這版新的 `schemaVersion`、
  不認得的 `schemaVersion`、`keyVersion` 不是正整數／比這版新／比這版舊、缺 `entries` 陣列、某筆不是物件、缺欄、型別錯、
  `count < 1`、`worst` 不在 1～21、同鍵重複 → 全部 `FormatException` → CLI exit 2。`unresolved` 段同樣嚴；沒有這一段是合法的（1.3 之前寫的）。
- 比對：目前有、baseline 沒有 → NEW；處數 > `count` 或最差比值 < `worst − 0.01` → WORSENED；只算目前 gate 擋的。

### 4.8 規則目錄（`--rules`，`Rules.cs`）

印到 stdout：`thresholds`、`category`、`symmetry`、`unresolved`（13 個原因，各標 `[fix]`／`[hard]`）、`frameworks`、`exit codes`、
最後一行 MSBuild 代碼。帶 `--config`（或 CWD 有 config）且門檻不是預設時，拿掉 WCAG 1.4.3 的字樣並加警告。跟 `--lang` 走（slug、`[fix]`／`[hard]`、旗標名、框架名、`XC0001` 不翻）。

### 4.9 匿名使用統計（`Stats.cs`、Core 的 `UsageStats.cs`）

- 什麼時候：靜態稽核得出判定（0／1／3）且輸出檔都寫完之後，每次最多一次。`--screen`、`--rules`、`--push`、`--help`、`--version`、exit 2 都不送。
- 送到：`POST {CORNHSU_STATS_URL 或 https://stats.cornhsu.com}/v1/xamlcontrast`；連線逾時 1.5 秒、總逾時 3 秒、不跟轉址、例外全吞。
- 開關（第一個說不送的勝，`UsageStats.Decide`）：`DO_NOT_TRACK`（有值且不是 `0`／`false`）→ `CORNHSU_SHARE_STATS`、`XAMLCONTRAST_SHARE_STATS`
  （`1`／`true`／`yes`／`on` 以外的非空值 = 不送）→ config `stats.share: false` → 開發版（`0.0.0-` 開頭或讀不到版本）而沒有 `CORNHSU_STATS_URL` → `Stats.ShareByDefault`（`true`）。
- 告知只在 stderr：本機第一次印完整說明並寫標記檔；`CI` 或 `GITHUB_ACTIONS` 是 `true` 時每次一行；`XAMLCONTRAST_STATS_JOB_SUMMARY` 恰好是 `true` 且 `GITHUB_STEP_SUMMARY` 非空時寫 job summary 一行。
- 送出去的 JSON 形狀跟 `stats-collector/PROTOCOL.md` 走，不是這個工具的凍結面；不認得的開放集值送 `other`（`UsageStats` 只認 8 個 unresolved 原因）。

---

## 5. config 檔（`xamlcontrast.config.json`，`Config.cs`）

位置：靜態稽核讀 `<root>/xamlcontrast.config.json`，`--rules`／`--screen` 讀 `<CWD>/xamlcontrast.config.json`；`--config <path>` 蓋過兩者，指到不存在的檔是錯誤。
沒有檔案 → 全部預設、`summary.configLoaded = false`。

解析規則：屬性名不分大小寫；列舉值分大小寫（`dialect` 例外，不分大小寫）；允許 `//`、`/* */` 註解與尾逗號；
未知屬性（含區段內的）→ exit 2 並全部點名（頂層 `$schema` 放行）；區段、陣列、陣列元素給 `null` → exit 2；
型別錯 → `<path> must be <expected>`；根不是物件 → `<file> must be a JSON object, got <kind>`；讀不到 → `cannot read <file>: …`。

| 欄位 | 型別 | 預設 | 驗證／語意 |
|---|---|---|---|
| `$schema` | 任意 | — | 只在頂層放行，不讀 |
| `palette.mode` | string | `auto` | `auto\|pair\|csharp\|single\|none` |
| `palette.darkFile` | string | null | `pair`／`single` 必填 |
| `palette.lightFile` | string | null | `pair` 必填 |
| `palette.csharpFile` | string | null | `csharp` 必填 |
| `palette.csharpPattern` | string（regex） | null = 內建三元組 | 具名群組 `key`／`dark`／`light`；只在 `mode: csharp` 生效 |
| `thresholds.normalText` | number | 4.5 | > 1 |
| `thresholds.largeText` | number | 3.0 | > 1，且 ≤ normalText |
| `thresholds.failFactor` | number | 0.67 | (0, 1] |
| `classification.extraText` | string[] | `[]` | 不得含 null／空白名 |
| `classification.extraNonText` | string[] | `[]` | 同上 |
| `layout.overlap` | string[] | `[]` | 元素名、不得帶命名空間前綴、不得同時出現在 `sideBySide` |
| `layout.sideBySide` | string[] | `[]` | 同上 |
| `failOn` | string | `warn` | `fail\|warn` |
| `strictPalette` | bool | false | 與旗標取 OR |
| `failOnNewUnresolved` | bool | false | 與旗標取 OR；沒有 `--baseline` 時只印 note |
| `minCoverage` | number | 50 | [0, 100] |
| `rootBackground` | string | null | 裸鍵名、`#hex`、具名色、`{…}`；在色盤解析不出顏色 → exit 2（在 `Program.cs:380-388` 驗，不在 `Load`） |
| `dialect` | string | null（依檔案數） | `wpf\|avalonia\|maui`，不分大小寫，封閉集 |
| `ignore.requireReason` | bool | true | |
| `stats.share` | bool? | null | `false` = 不送；null／true = 不表態 |
| `stats.projectId` | string | null | 16–64 個 `A-Za-z0-9_-`，逐字檢查 |
| `converters.constantBrushes` | bool | false | 讀 `*.cs` 找 IValueConverter 的固定 Brush |
| `nonText.uiComponents` | bool | false | WCAG 1.4.11 的輸入控制項框線／底色／焦點框 |
| `exclude` | string[] | `[]` | 不得是 null、不得含空字串；與 `--exclude` 取聯集 |

`--only` 與 `--exclude` 加上來的值不能從 config 寫（`internal`）。

---

## 6. GitHub Action（`action.yml`）

composite action，`name: 'XamlContrast WCAG audit'`、`branding: eye / purple`。

### 6.1 inputs

| input | 必填 | 預設 | 驗證（Validate inputs，exit 2、只點名 input 不印值） | 實際作用 |
|---|---|---|---|---|
| `root` | 是 | — | 不得含換行；不得以 `-` 開頭 | 以 `-- <root>` 傳給 CLI |
| `working-directory` | 否 | `.` | 不得含換行 | Run audit 的工作目錄；註記／SARIF 路徑前綴 |
| `version` | 否 | `''` | 不得含換行 | 非空 → `--version <v>`；空 → `--version "[2.*,3.0.0)"` |
| `fail-on` | 否 | `''` | `''`、`warn`、`fail` | 非空 → `--fail-on <v>` |
| `min-coverage` | 否 | `''` | `^([0-9]+(\.[0-9]+)?)?$`；不得含換行 | 非空 → `--min-coverage <v>`（範圍交給 CLI） |
| `baseline` | 否 | `''` | 不得含換行；不得以 `-` 開頭 | 非空 → `--baseline <v>` |
| `strict-palette` | 否 | `false` | `true`／`false` | `true` → `--strict-palette` |
| `comment` | 否 | `true` | `true`／`false` | `pull_request` 事件且 `true` → 貼／更新 PR 留言 |
| `upload-report` | 否 | `true` | `true`／`false` | `true` → 上傳 artifact |
| `sarif` | 否 | `false` | `true`／`false` | `true` → `--sarif` 並上傳 code scanning |
| `share-stats` | 否 | `true` | `true`／`false` | `false` → `export XAMLCONTRAST_SHARE_STATS=false` 並在 job summary 寫一行 |
| `artifact-name` | 否 | `xamlcontrast-report` | `^[A-Za-z0-9._-]{1,100}$`、不以 `-` 開頭、不全是 `.` | artifact 名稱、PR 留言標記 `<!-- <name> -->`、非預設時當 SARIF 的 `category` |

Action 不提供的 CLI 旗標：`--config`、`--exclude`、`--only`、`--lang`、`--msbuild`、`--write-baseline`、`--fail-on-new-unresolved`、
`--show-ok`、`--show-unresolved`、`--stats-preview`、`--rules`、`--screen` 系列、`--push` 系列。

### 6.2 outputs

**無**（沒有 `outputs:` 區段）。內部 step output `steps.audit.outputs.exit` 只給最後一步用。

### 6.3 steps（依序）

| # | name | 條件 | 做什麼 |
|---|---|---|---|
| 1 | Validate inputs | — | 先刪 `$RUNNER_TEMP/xamlcontrast-report.{json,md,html}` 與 `xamlcontrast.sarif`；驗 6.1；有錯 exit 2 |
| 2 | Setup .NET | — | `actions/setup-dotnet@0f4a354d…`（v6.1.0），`10.0.x` |
| 3 | Install XamlContrast | — | `dotnet tool install --tool-path "$RUNNER_TEMP/xamlcontrast-tool" Cornhsu.XamlContrast --version …`，該目錄寫進 `GITHUB_PATH` |
| 4 | Run audit（`id: audit`） | — | 固定帶 `--json`／`--md`／`--html` 到 `$RUNNER_TEMP/xamlcontrast-report.*`；`XAMLCONTRAST_STATS_JOB_SUMMARY=true`；CLI 輸出包在隨機 token 的 `::stop-commands::` 裡；`exit=<code>` 寫進 `GITHUB_OUTPUT` |
| 5 | Comment report on PR | `pull_request` 且 `comment == 'true'`；`continue-on-error` | `gh api --paginate` 找 `github-actions[bot]` 以標記開頭的留言，PATCH 或 POST；> 60000 bytes 截在整行 |
| 6 | Annotate failing pairs | `always()` | 讀 JSON，fail／warn 逐筆印 workflow command：baseline known → `notice`；fail 或 gate warn → `error`；其他 → `warning`；跳脫 `%`／`\r`／`\n`，屬性另跳 `:`／`,`；`jq` 失敗吞掉 |
| 7 | Upload SARIF to code scanning | `always()` 且 `sarif == 'true'`；`continue-on-error` | 把 uri 改成 repo 相對並逐段 `@uri` 編碼 |
| 8 | Upload SARIF | 同上 | `github/codeql-action/upload-sarif@915412ff…`（v4.39.5） |
| 9 | Upload report | `always()` 且 `upload-report == 'true'` | `actions/upload-artifact@cf430e03…`（v7.0.2），三個報告檔，`if-no-files-found: ignore` |
| 10 | Enforce gate | — | `exit "$XC_EXIT"` |

所有 input 經 `env:` 進 shell，不直接內插進 `run:`。三個外部 action 都釘 commit SHA。

---

## 7. 環境變數

| 變數 | 誰讀 | 作用 |
|---|---|---|
| `DO_NOT_TRACK` | `UsageStats.Decide` | 不送統計（最優先） |
| `CORNHSU_SHARE_STATS`、`XAMLCONTRAST_SHARE_STATS` | 同上 | 統計開關 |
| `CORNHSU_STATS_URL` | 同上 | 換收集站；開發版設了它才送 |
| `CI`、`GITHUB_ACTIONS` | `Stats.cs` | CI 上的說明只印一行、不寫標記檔 |
| `XAMLCONTRAST_STATS_JOB_SUMMARY` | `Stats.cs` | 恰好是 `true` 時才在 job summary 寫統計那一行 |
| `GITHUB_STEP_SUMMARY` | `Stats.cs`、`Push.cs` | job summary 檔的路徑 |
| `XAMLCONTRAST_SERVER` | `Push.cs` | `--server` 的預設 |
| `XAMLCONTRAST_TOKEN` | `Push.cs` | push 的 Bearer token（刻意沒有旗標） |
| `GITHUB_SHA` | `Push.cs` | `--commit` 的預設 |
| `GITHUB_HEAD_REF`、`GITHUB_REF_NAME` | `Push.cs` | `--branch` 的預設（依序；空字串當沒設） |
| `GITHUB_ACTOR` | `Push.cs` | `X-Parity-Triggered-By` |
| `GITHUB_SERVER_URL`、`GITHUB_REPOSITORY` | `Push.cs` | 兩個都有時組 `X-Parity-Repo-Url` |

Action 另外讀 `RUNNER_TEMP`、`GITHUB_WORKSPACE`、`GITHUB_OUTPUT`、`GITHUB_PATH`、`GITHUB_REPOSITORY`、`GITHUB_STEP_SUMMARY`。

---

## 8. 畫面量測入口（`--screen`）的輸入

| 輸入 | 格式 | 怎麼讀 |
|---|---|---|
| `--screen` 的畫面資料 | 共用畫面格式（`schemas/screen.schema.json`，內嵌資源 `XamlContrast.Core.screen.schema.json`，XamlAudit 的逐位元組副本） | `ScreenRecording.Read` + 手寫驗證器 `ScreenSchema`（只實作 `$ref`、`const`、`enum`、`oneOf`、`anyOf`、`required`、`properties`、`type`、`minItems`、`minLength`、`pattern`、`minimum`、`exclusiveMinimum`、`maximum`、布林 `false`；`pattern` 的 `$` 換成 `\z`；重複屬性拒收） |
| `--expect-fingerprint` | 指紋物件（綱要的 `properties.fingerprint`） | `ScreenRecording.ReadFingerprint`，比的是正規化後的 JSON |
| `--expectations` | 情境清單（上游 `schemas/scenario.schema.json` 的副本在 repo 裡，但**這支不拿它驗**） | `Expectations.Read` 手驗：`scenario`（必填非空字串）、`requiredControls`（字串陣列，可省）、`controls.<id>.textContrast`（`required`／`non-text`／`exempt-inactive`／`exempt-decorative`／`exempt-logotype`，其他值 exit 2）、`requiredRules`（只看 `XamlContrast` 那一欄；這版只有 `text-contrast`）。不允許註解與尾逗號；`scenarioFormatVersion` 不讀 |

只評 `colourMeasurement.state == measured` 的那一段；評不出的原因（開放集）：`no-colour-measurement`、`background-not-uniform`、
`runs-disagree`、`colour-read-failed`、`uncomposited-colours`、`threshold-needs-font-size`（未知值印 `other`）。
`non-text` 固定 3:1、不跟 config 門檻；三種 exempt 沒有門檻但照樣計數並印出（`policy:` 一行）。

console 輸出（stdout）：`scenario <id>: …`、`screen <id>: N theme(s) measured (…)`、`measured: N pair(s) graded, M not graded`、
`policy: …`（有宣告政策時）、逐筆 `!! FAIL`／` ! WARN`／`   deco`／`     ok`（ok／deco 要 `--show-ok`）、`not graded:` 細目、`coverage: …`。
`README.md`「Auditing what the app actually drew」的示範區塊由 `scripts/verify-screen-sample.ps1` 對實跑輸出（CI）。

吃的旗標：`--config`、`--fail-on`、`--min-coverage`、`--show-ok`、`--lang`。沒有 JSON／SARIF／Markdown／HTML／baseline。

---

## 9. 讀寫的檔案

| 讀 | 何時 |
|---|---|
| `<root>` 底下遞迴的 `*.xaml`、`*.axaml`（排除 root 以下名為 bin／obj 的目錄段，不分大小寫；`--exclude`／`--only`／config `exclude` 只影響稽核清單） | 靜態稽核 |
| `<root>` 底下遞迴的 `*.cs` | 自動偵測 C# 色盤（`PaletteDetector`）；`converters.constantBrushes` 打開時找轉換器（`ConverterIndex`）；MAUI 專案找寫死的 `UserAppTheme`（`Maui.cs`，各 App 資料夾，排除 bin／obj／.git） |
| config 檔 | 見第 5 節 |
| `--baseline` 檔 | 稽核之前 |
| `--screen`、`--expect-fingerprint`、`--expectations` 指的檔 | 量測入口 |
| `--push` 指的報告 | push |
| 內嵌資源：`screen.schema.json`、`WinUiTheme.json`、`WpfUiTheme.json`、`MaterialDesignTheme.json`、`HandyControlTheme.json` | 執行時 |

| 寫 | 何時 |
|---|---|
| `--json`／`--sarif`／`--md`／`--html`／`--write-baseline` 的路徑（相對 CWD；不代建目錄；UTF-8） | 判定之後 |
| `<ApplicationData>/cornhsu/xamlcontrast-stats-notice` | 本機第一次印統計說明（不在 CI） |
| `$GITHUB_STEP_SUMMARY`（附加一行） | 統計送出且 `XAMLCONTRAST_STATS_JOB_SUMMARY=true`；push 成功 |
| Action：`$RUNNER_TEMP/xamlcontrast-report.{json,md,html}`、`xamlcontrast.sarif`、`xamlcontrast-comment.md`、`xamlcontrast-tool/` | Action 執行時 |

---

## 10. 不隨套件發出、但守著介面的東西

| 東西 | 守什麼 | 本機能不能跑 |
|---|---|---|
| `tests/XamlContrast.Tests`（xUnit，2026-12-24 本機：1755 綠、3 略過） | 全部 | 能 |
| `.github/workflows/ci.yml` 的 demo 自我把關 | `samples/demo` exit 1 且 `fail == 3`、`disabledExempt == 1`、`suppressed == 1`、`exitCode == 1` | 能（要 `jq`） |
| `scripts/verify-readme-sample.ps1`、`verify-screen-sample.ps1` | README 兩份的兩段示範輸出 | 能（pwsh） |
| `scripts/verify-shared-format.sh` | `schemas/*.json` 與 `samples/shared-screens/` 跟 XamlAudit 上游逐位元組相同 | 不能：要從 GitHub 抓上游 |
| `scripts/verify-baselines.ps1` | 三個自家 App 的快照（`baselines/*.json`） | 只有維護者本機，要那三個 App 的原始碼 |
| `scripts/verify-corpus.ps1` | 公開專案語料（`baselines/corpus/`） | 不能：要 clone |
| `prototype/ContrastOracle` | 拿真的 WPF 視窗當真值 | 不能：會開視窗（稽核規則禁止） |
| `.github/workflows/ci.yml` 的 Action 實跑 job | 同一個 job 呼叫兩次 `uses: ./` | 不能：要 GitHub runner |

`XamlContrast.Core` 是 `IsPackable=false`，只以工具內容的身分出現在套件裡，它的 public 型別不是對外契約。
