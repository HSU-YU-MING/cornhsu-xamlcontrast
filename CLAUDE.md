# XamlContrast 開發指南

靜態 XAML 對比度稽核工具（.NET 10、CLI + GitHub Action + NuGet 套件
`Cornhsu.XamlContrast`）：不啟動 App，直接讀 XAML 原始碼，把「這段文字實際疊在什麼顏色上」
算出來，低於 WCAG AA 就讓 CI 紅燈。使用者文件在 [README.md](README.md)／
[README.zh-Hant.md](README.zh-Hant.md)，設計全貌在 `XamlContrast專案規畫書.md`，
對外貢獻規則在 [CONTRIBUTING.md](CONTRIBUTING.md)——**這份是開發慣例**。

**`schemas/screen.schema.json` 是別人的檔案，不要在這裡改。** 共用畫面格式的真相源在
`cornhsu-xaml-audit`，這份是逐位元組相同的副本，`scripts/verify-shared-format.sh`（CI 會跑）
拿上游的 main 比對，漂了就紅。要改格式就去那個 repo 改，四個消費者一起換。
`samples/shared-screens/*.json` 除了下面那一份以外也是上游抄來的（`expectations.json` 加上它 `samples` 表點名的每一份，2026-12-24 是 8 份），同一支腳本盯著 —— 而且**測試真的拿它們
跑判定**，不是只比位元組，所以格式改了而這支沒跟上，`MeasuredColourTests` 會紅。
**`samples/shared-screens/expected-fingerprint.json` 不是抄來的**（上游的 `samples/screens/` 沒有這個檔），
所以沒有漂移把關盯著它，由 `TheCommittedFingerprintMatchesTheSamples` 守著它跟樣本對得上。

**1.12 起這支有第二個入口**：`--screen`（讀畫面量測資料，見下面「畫面量測入口」那一節）。
綱要那份副本在這之前就放著了，為的是讓漂移從第一天就被擋住 —— 等到要寫入口才抄，格式早就各自長歪了。

發版流程（推 tag、Trusted Publishing、CHANGELOG、作品集同步）是四個 NuGet 套件共用的，
寫在全域 skill `nuget-packages`（`~/.claude/skills/nuget-packages/SKILL.md`）。
下面只寫**這個 repo 特有**的部分。

## 指令

```bash
dotnet build XamlContrast.slnx -c Release
dotnet test  XamlContrast.slnx -c Release          # 2026-12-26 實跑（Windows）：1908 綠、10 略過（沒開開發人員模式的 Windows 另外略過輸出路徑穿過檔案連結那一條；沒有 jq 的機器略過 Action 註記的三筆實跑；沒開開發人員模式的 Windows 略過設定檔符號連結那一條；非 Linux 略過統計說明的標記檔；沒設 *_SOURCE 略過四條主題表重產）
dotnet format XamlContrast.slnx --verify-no-changes # CI 第一關，不過直接紅

# 示範專案（刻意做壞的，exit 1 才是對的）
dotnet run --project src/XamlContrast.Cli -c Release -- samples/demo

# 畫面量測入口（1.12）。樣本裡有一組真的不合格，exit 1 才是對的
dotnet run --project src/XamlContrast.Cli -c Release -- \
  --screen samples/shared-screens/colours-measured.json \
  --expect-fingerprint samples/shared-screens/expected-fingerprint.json \
  --expectations samples/shared-screens/expectations.json
```

守門腳本兩支（下一節是重點）：

```powershell
powershell -File .\scripts\verify-baselines.ps1      # 三個真實 App 的快照回歸（只有本機能跑）
powershell -File .\scripts\verify-readme-sample.ps1  # README 示範輸出比對（CI 也跑）
powershell -File .\scripts\verify-screen-sample.ps1  # 畫面入口的示範輸出比對（CI 也跑）
```

兩支都吃 `-Update`：確認新行為才是對的之後，一鍵重貼／重凍，然後**人工看 git diff 再 commit**。
⚠ `verify-baselines.ps1` 紅燈時**不要為了變綠就跑 `-Update`**：先逐項說明每個差異是哪個 commit 造成的，
給維護者看過、同意之後才重凍（1.0 的那份說明在 `docs/歸檔/XamlContrast-快照變動說明.md`）。

## 守門機制：這個 repo 是四個套件裡做得最完整的，其他 repo 要抄的樣板

工具本身的立場是「稽核工具最糟的失敗不是漏報，是給人虛假的信心」。這條規矩對工具自己
也成立——**文件與快照一樣會謊報健康**，所以守門也得自動化。目前有三層，形狀一致：

| 層 | 檔案 | 誰跑 | 擋什麼 |
|---|---|---|---|
| demo 自我把關 | `.github/workflows/ci.yml` + `samples/demo` | CI（`ci.yml`／`release.yml` 各一份） | 守門員本身失效：退出碼不是 1，或 `jq` 驗的計數（fail 3／豁免 1／壓掉 1）變動 |
| README 示範輸出 | `scripts/verify-readme-sample.ps1` | CI（Linux 上以 pwsh 跑）＋本機 | 文件裡貼的輸出跟實跑對不上 |
| 畫面入口示範輸出 | `scripts/verify-screen-sample.ps1` | 同上 | 同上，但守的是 `--screen` 那一段（1.12）。測試裡也有斷言，那是挑字串比；這支凍整段，所以「多一行、少一行、順序換了」才擋得到 |
| 三專案快照回歸 | `scripts/verify-baselines.ps1` + `baselines/*.json` + `baselines/*.project.txt`（對象指紋） | **只有維護者本機**，發版前 | 稽核行為在真實專案上悄悄變了；指紋負責分辨「工具變了」還是「被稽核的 App 自己改了」 |
| 二十五個公開專案語料 | `scripts/verify-corpus.ps1` + `baselines/corpus/`（清單釘 commit＋逐筆摘要） | **只有維護者本機**（要網路、約 85 MB clone，2026-12-24 量），動到色盤偵測／解析規則時 | 自家四個專案測不到的形狀：控制項函式庫、WinUI、ThemeDictionaries、建置時產生的主題檔 |

### 為什麼要有這一套

`verify-readme-sample.ps1` 是被真的踩出來的：0.5 換掉色盤那行、0.6 加了覆蓋率那行之後，
README 的示範區塊**整整漂了兩個版本沒人發現**——印出來的字串已經不是 README 上寫的，
覆蓋率那行根本不存在。改輸出格式的時候沒有人會想到 README，所以人工比對一定會漏。
解法不是「記得改」，是讓 CI 自己跑一次再比對。

`verify-corpus.ps1`（1.5 加的）是第三種，而且它的理由跟上面兩支同一個形狀：**1.4 那輪公開專案的逐筆比對
做完之後，結果只留在 CHANGELOG 的散文裡，下一次改規則沒有任何東西會紅。** 「改完記得手動跑一輪外部比對」
不是機制。現在語料清單釘住每個專案的 commit、摘要凍住每一筆 finding 與 unresolved 的位置，所以
「紅燈 = 工具自己變了」是可以成立的推論。它當場就付出了代價也證明了價值：1.5 的隱含樣式改動靠它抓到
三個假警報來源（巢狀 Resources 外洩到整個檔、行內樣式被當成隱含樣式、模板畫底看不到時配到祖先的底），
三個都是自家四專案一筆都測不到的形狀。

`verify-baselines.ps1` 是另一種：規則 13 之後原型（PowerShell）退役，C# 成為權威實作，
期望值改成**C# 自己產的快照**——比對的是「這次跑」與「上次凍結」，不是「跟正確答案比」。
比對項目是 summary 的全部計數器 + 每筆 fail 的 `file:line` + 退出碼。

### 抄的時候要抄什麼

1. **腳本放 `scripts/`、由 CI 呼叫**，不要塞進 workflow 的 inline script——本機跑得到才有人用。
2. **一定要有 `-Update`。** 沒有逃生口的守門員會讓人想把它關掉；有了 `-Update`，
   「行為刻意變了」的成本從「手動重貼十八行」降到「跑一次、看 diff」。
   這是這套設計能活下來的關鍵，不是附加功能。
3. **`-Update` 不自動 commit。** 兩支腳本結尾都印「檢視 git diff 後 commit」——
   自動 commit 會讓「刻意變更」與「回歸」再次分不出來，等於把守門員繞過去。
4. **比對前正規化，但只放寬排版。** `verify-readme-sample.ps1` 拿掉空行、連續空白收成一個，
   所以為了版面收窄欄寬沒關係；**多一行、少一行、字不一樣、數字不一樣一律紅燈**。
5. **失敗訊息要指出下一步**，不是只說「不一致」。

## 版本與發版（本 repo 特有）

- **`src/XamlContrast.Cli/XamlContrast.Cli.csproj` 的 `<Version>` 固定 `0.0.0-dev`，不要動。**
  這格曾經寫死 `0.5.1`，而 tag 已經走到 v0.6.0——CI 發到 NuGet 的沒事（`release.yml` 用
  `-p:Version=` 從 tag 覆寫），但**從原始碼 build 出來的執行檔自稱 0.5.1，連它蓋在 JSON
  報告上的 `toolVersion` 也是錯的**。整格刪掉更糟：退回 MSBuild 預設的 `1.0.0`，
  等於對外宣告介面已凍結。**tag 是唯一真相源，發版不要手動改版本欄位。**
- **1.0.0（2026-10-23）起介面凍結**，直接從 0.6.1 跳到 1.0（沒有 0.7.0）。凍結宣告與 1.x 演進規則寫在
  `CHANGELOG.md` 的 1.0.0 一節，`CONTRIBUTING.md`「Interfaces and versions」是對外的摘要。
  **凍結的是語法，不是稽核語意**（審查 1.0 A2：舊版宣告把兩者混在一起，還凍住了一個會誤判的啟發法）。九個面：
  CLI 旗標（含 `--`）、退出碼（含判定順序）、JSON 報告（schemaVersion 6 + `docs/report.schema.json`）、Action inputs、
  config 檔（含預設值）、baseline 檔的格式（schemaVersion、keyVersion、欄位、`file|element|fg|bg` 的鍵）、
  SARIF 的 `wcag-contrast` 規則與等級對應、壓抑註解語法、稽核範圍的**硬規則**（`*.xaml`、bin／obj、`*.cs` 只找 C# 色盤、
  config 只讀 root）。**不凍結**：找到哪些配對、配到什麼底、測試／範例路徑判準、unresolved 的分類、鍵裡的文字
  （element 標籤、合成底的描述）—— 這些改了是 minor，鍵的寫法變了就遞增 `Baseline.KeyVersion`。
  - **1.x 只增**：新旗標／input／config 屬性／JSON 欄位／SARIF 規則／開放集的新值 = minor。
    開放集：unresolved 原因、paletteMode、failOn、theme；封閉集：category、symmetry、baseline。
    改名、刪除、**改預設**、收緊驗證 = 2.0（改預設比 Parity 的範本嚴，刻意的：預設值決定 gate 本身，不在 minor 改；
    稽核語意的改進仍可能讓 build 變紅，會寫在 Upgrading）。
  - 第 9 面凍的是**預設行為**：opt-in 的範圍擴充（`--config`、額外排除路徑、`.axaml`）= minor；改內建範圍 = 2.0。
    console 與 Markdown 的輸出屬 presentation、不凍結，機器讀取請用 JSON。
  - **`--push`（實驗性）不在凍結面內**（`--push` 不送匿名統計，`--stats-preview` 與它並用是用法錯誤），直到 Parity.Server 儀表板公開上線：`--push`／`--server`／`--commit`／`--branch`、
    `XAMLCONTRAST_SERVER`／`XAMLCONTRAST_TOKEN`、push 模式的退出碼（0 送出、2 其他一切）與伺服器協定
    （`POST {server}/api/runs`、`X-Parity-*` 標頭、201 回應的形狀）都可以在 minor 改。上線後併入凍結（旗標進第 1 面、退出碼進第 2 面），
    CHANGELOG、README 兩份、SECURITY、CONTRIBUTING 的「實驗性」字樣一起拿掉。比照 Parity 的 `parity push`（伺服器上線前不凍結）。
    - 用旗標不用 `push` 子指令：`xamlcontrast push` 今天是「稽核名叫 push 的目錄」，子指令會打破第 1 面。
    - **不加 Action input**：input 一加就凍結（第 4 面）。README 教使用者在 action 之後自己接一步
      `xamlcontrast --push "$RUNNER_TEMP/xamlcontrast-report.json"`。⚠ 那一步靠 `action.yml` 的兩件事：Install 那步把
      `$RUNNER_TEMP/xamlcontrast-tool`（1.8.3 起不裝成全域工具）寫進 `GITHUB_PATH`、Run audit 的 `--json` 落點固定在 `$RUNNER_TEMP/xamlcontrast-report.json`。
      改了任何一個，README 的那一步就安靜失效。
    - 協定跟 Parity repo 的伺服器端一起定，**不要單方面改**（伺服器照這個形狀實作，`CliPushTests` 釘住線上的樣子）。
  - **1.11 的新增（凍結面，minor）**：unresolved 原因多兩個 `content-style-trigger`、`bound-content`
    （開放集，第 3 面；協定不認得的值送 `other`）。CLI 旗標、JSON 欄位、Action input、config 都沒動，
    `schemaVersion` 維持 6、**`Baseline.KeyVersion` 維持 2**（這一版只讓某些配對改走 unresolved，一筆鍵的
    寫法都沒動）。⚠ 改的是**哪些組評得出來**：原本的 fail／ok 可能變成 unresolved，開 `--baseline` 的人
    會看到一批「已還債」—— 那不是修好了，是工具不再宣稱知道它。Upgrading 有寫。
  - **1.10 的新增（凍結面，minor）**：unresolved 原因多一個 `inherited-foreground`（開放集，第 3 面；協定不認得的值送 `other`）。
    CLI 旗標、JSON 欄位、Action input、config 都沒動，`schemaVersion` 維持 6。
    ⚠ **`Baseline.KeyVersion` 維持 2**（刻意的）：字串內容那條規則換掉的是 `fg` 的**值**，不是鍵的寫法 ——
    同 1.8 的 `State.ElementFg`（也換了 fg 的值、也沒遞增）。受影響的那幾筆的鍵確實會變，所以開 `--baseline` 的人
    會看到「新增」＋「已還債」各一批，Upgrading 有寫要他們逐筆看過再 `--write-baseline` 重寫。
    判準是「產生鍵的**方式**變了嗎」，不是「有沒有任何一筆的鍵變了」—— 後者等於每個稽核語意的改進都要遞增一次。
  - **1.6 的新增（凍結面，minor）**：unresolved 原因多一個 `template-painted`（開放集，第 3 面；協定不認得的值送 `other`）。
    **`Baseline.KeyVersion` 1 → 2**：隱含樣式改走鏈路徑（`element` 多 `⊕Style[implicit …]/base`）＋帶模板的控制項
    改配模板裡那一層（`bg` 的值變了），兩件都動到鍵的寫法。凍的是 baseline 檔的**格式**、不是鍵的寫法，所以是 minor。
    ⚠ Parity 儀表板手刻的那份鍵要一起改（見下面「baseline 的鍵」；`ContrastCompare.KeyVersionOf` 的邊界，2026-11-16 已改）。
    CLI 旗標、JSON 欄位、Action input、config 都沒動。
    這一版一口氣做掉 ROADMAP 上剩的四條模板／隱含樣式盲區，所以**稽核語意動得比一般 minor 多**：
    13 筆 unresolved 的原因從 `template-painted` 換成 `bound-or-gradient`（那一層解開之後，真正卡住的是字色的 Binding）。
    unresolved 的鍵是 `file|reason|value`，原因換了等於一筆新增加一筆消失 —— 開 `failOnNewUnresolved` 的人要重寫 baseline。
    ⚠ **鍵的寫法沒有因此再變一次**：`KeyVersion` 維持 2（刻意的，見「誰畫在這段內容底下」最後那條 offChain 的點名決定）。
  - **1.3 的新增（凍結面，minor）**：`--fail-on-new-unresolved`（第 1 面）、`summary.failOnNewUnresolved`／`unresolvedSites[].baseline`
    （第 3 面）、config 的 `failOnNewUnresolved`（第 5 面）、baseline 檔的頂層 `unresolved` 段（第 6 面；舊版不認得的頂層欄位一律忽略，
    所以 1.3 寫的檔 1.2 照讀）。**不加 Action input**（一加就凍結），Action 使用者寫在 config。unresolved 段的鍵 = `file|reason|value`，
    原因標籤的拼法或 value 的寫法變了就遞增 `Baseline.KeyVersion`（跟 fail／warn 的鍵同一個版本號）。
  - **1.1 的新增（凍結面，minor）**：`--html`、`--stats-preview`（第 1 面）、`findings[].colors`（第 3 面）、Action input `share-stats`
    （第 4 面）、config 的 `stats.share`／`stats.projectId`（第 5 面）。HTML 的**版面**跟 console、Markdown 一樣是 presentation、不凍結。
    **匿名統計送出去的 JSON 不是凍結面**：它的真相源是 `D:\擴充功能\nuget\stats-collector\PROTOCOL.md`，跟收集站與 Parity 一起演進
    （改欄位先改協定、收集站先上線，工具才能送新欄位 —— 收集站多一個欄位就整筆拒收）。
  - **1.1.0 已發佈（2026-10-28）**：發版前研究倫理對「預設打開」的確認已取得、收集站 stats.cornhsu.com 已上線、
    說明頁上的 stats@cornhsu.com 收得到信（`D:/擴充功能/nuget/stats-collector/docs/歸檔/統計功能規劃.md`）。
    預設送不送是**一個常數** `Stats.ShareByDefault`（`src/XamlContrast.Cli/Stats.cs`）：審查要求主動同意就改成 `false` ——
    之後只有使用者明確說好（`*_SHARE_STATS` 是 1／true／yes／on，或 `"stats": { "share": true }`）才送；config 的 `stats.share`
    不寫與 Action 的 `share-stats: 'true'` 本來就是「不表態」，預設值不必跟著改。協定說的「第一次在終端機詢問」那時才做，
    README 兩份、CHANGELOG 的提示、SECURITY 的「預設送」字樣一起改。
    發版之後才改成預設不送：凍結規則沒寫到「只會送得更少」的預設變更，要不要算 2.0 由維護者決定（建議在 1.1.0 的 CHANGELOG 先講明）。
  - 對外的說法（README 兩份、SECURITY、CONTRIBUTING、RELEASING）一律是「語法凍結；稽核語意與 baseline 鍵的寫法可以在 minor 改變，
    Upgrading 會說明，keyVersion 遞增時舊 baseline 被拒並提示重寫」。⚠ 不要寫成「1.x 升級不會打壞任何東西」。
  - SARIF 的等級表示嚴重度、不表示 gate（預設 gate warn 時 warn 讓 CI 失敗，SARIF 裡照樣是 warning）；
    跟著 gate 走的是 Action 的行內註記。
  - **JSON 新增欄位不遞增 `schemaVersion`**（`Report.JsonSchemaVersion`，凍結在 6；消費端必須忽略未知欄位）。
    但 `docs/report.schema.json` 與 `JsonReportContractTests` 的形狀表要跟著加，測試會擋。
    破壞性改變才遞增，而且只在 major。⚠ 0.x 是「形狀變了就遞增」，1.x 不是。
  - **稽核語意的改進（計數會動）是 minor，不是 patch**，CHANGELOG 開頭要有 Upgrading 說明實測影響；
    baseline 的鍵會動的話要明講、叫使用者重跑 `--write-baseline`。
  - README 兩份引用移動式 `@v2`，2.x 發版**不必**改 README 的版號。每發一個 2.x 把 `v2` 前移
    （`git tag -f v2 v2.x.y && git push -f origin v2`，見 `RELEASING.md`）；`release.yml` 只認三段式 tag，
    前移 `v2` 不會觸發發版。⚠ **`v1` 停在 1.11.1，不再前移、不補發 1.x**（2.0.0 起）。
  - `action.yml` 在 `version` 留空時裝 `"[2.*,3.0.0)"`（上界不能省：光寫 `"2.*"`，NuGet 上沒有穩定 2.x 時會裝到 3.0.0）。
    發 3.0.0 時要改成 `"[3.*,4.0.0)"`
    （`ActionContractTests.TheFloatingMajorIsTheLatestReleasesMajor` 會在 CHANGELOG 頂端變成 3.x 時紅）。
  ⚠⚠ **`version` 那個輸入的「說明」也講同一個 major，而 2.0 的時候它沒跟著改**（2.1.1 修）：
    它寫著「omit for the latest **1.x** … such as **1.0.0**」，而安裝那行裝的是 `[2.*,3.0.0)`。
    行為對、說明錯，**而且當時 0 筆在守它**（兩份 README 都改對了，就這一行沒改）。
    現在 `TheFloatingMajorIsTheLatestReleasesMajor` 一併釘說明的兩句與兩份 README 的
    「latest N.x」／「最新的 N.x」，major 一律從**安裝那一行的範圍**算，不是手寫的。
    ⚠ 這跟 XamlA11y 的坑 127 是同一個形狀（那邊是 `rules` 的框架那一段寫著舊的組數與探針數，
    而且把剛開始跑的那一組列進「一條都不跑」）—— **手寫的數字沒人守**，四支都踩過。
    ⚠ 變異驗過三個：說明改回 1.x、說明只改對一半（前半 2.x、範例留 1.0.0）、
    兩份 README 各自改回 1.x，每一種都紅。
    ⚠ 那一條是自己對帳的（讀 CHANGELOG 的 major 跟 action.yml 比），所以升 major 時**不會**紅；
    真正會紅的是 `InstallPassesTheVersionOrTheFloatingMajor`，它把範圍寫死在 `InlineData` 裡。2.0.0 實際踩過。
  - `release.yml` 會核對 CHANGELOG 最上面的版號 = tag，不一致不發。
- `release.yml` 的 `NuGet/login` **已釘 commit SHA**
  （`8d196754b4036150537f80ac539e15c2f1028841` = v1.2.0），2026-08-25 的安全硬化，
  **不要改回 `@v1`**。上游出新版要更新時，四個 repo 一起換新 SHA。
  ⚠ dependabot 有開 `github-actions` 更新，它送的 PR 會直接換 SHA——合併前確認那顆
  SHA 真的對應到上游的某個 release tag。
- `ci.yml` 已明確宣告 `permissions: contents: read`（2026-08-14），**這是六個 repo 的基準寫法**，
  不要因為加了新 step 就整個拿掉；真的需要寫入權限就在該 job 上加最小的那一項
  （`release.yml` 就是這樣：最上層 `permissions: {}`，`publish` 只拿 `id-token: write`、`github-release` 只拿 `contents: write`，建置與測試的 `build` 只有 `contents: read`）。
- 相依掃描 2026-08-26 實掃：**0 漏洞**（`dotnet list ... package --vulnerable --include-transitive`）。
  相依只有 `Microsoft.SourceLink.GitHub` 與測試端的 xunit／coverlet。

## 拿真的 WPF 視窗當真值（`prototype/ContrastOracle`，1.13）

```bash
dotnet build prototype/ContrastOracle -c Release
./prototype/ContrastOracle/bin/Release/net10.0-windows/contrastoracle.exe          # 21 案全跑（ok 20 ＋ 宣告的盲區 1）
./prototype/ContrastOracle/bin/Release/net10.0-windows/contrastoracle.exe direct   # 只跑一案
```

**為什麼要有它：這支工具唯一的 Fail 級判定靠兩件事，而在這之前只有一件有真值撐著。**
WCAG 的算術由 `WcagTests` 釘著（21.0、1.0、邊界的 4.54）；「這個元素最後用到哪兩個顏色」——
樣式鏈、隱含樣式、`BasedOn`、觸發器、繼承、模板分層一路推出來的那一對 —— **只有工具自己的單元測試**，
而那測的是工具自己的邏輯。oracle 把同一份 XAML 載進真的 WPF 視窗、讀畫出來的像素，兩邊比。

- **一案一組配對**（所以不必把 `control.id` 接回 `x:Name`）：固定案例寫進暫存專案跑真的 `Auditor`，
  再把同一份 XAML 丟進視窗（螢幕外、不搶焦點），藏起文字拍一張取底色、亮的那一張取 glyph 核心當字色。
- **兩邊都給得出一對顏色時必須一致**；靜態說不知道算漏看（憲法第 2 條容忍的那一種）。
- ⚠ **已知盲區要逐案宣告**（`Case.KnownGap`）。沒有這一格的話，「本來解析得出來的一條路退化成
  不知道」會印得跟盲區一模一樣 —— 而那是**退化**。所以沒宣告盲區卻說不知道，這支程式算它是錯的。
  憲法第 2 條對 oracle 自己也成立。
- ⚠ **真值那一側讀錯的方向，是讓錯誤看起來像盲區。** 第一版把不滿 alpha 的像素直接跳過，註解寫
  「視窗有不透明的底，所以框裡每個像素 alpha 都是 255」—— 半透明字色（`Foreground="#80000000"`）
  當場證明那句話是錯的（坑 82）：整個 glyph 被跳過，oracle 說「讀不到真值」，而靜態那一側其實
  算對了。現在每個像素都先疊回底色（`預乘值 + 底色 ×（1 − alpha）`）。
- ⚠ **讀不到真值要說是哪一步讀不到。** 「cannot read the screen」自己也是一句沒有內容的話。
- ⚠ 案例名**打錯一律 exit 2**，不當成「沒有符合的案例」靜靜跑完 0 個然後綠 —— 那個綠燈長得跟
  「全部都過了」一模一樣（同 XamlA11y 的 `check-export`）。

**第一次跑就回本**：抓到「元素自己那份模板」那個會給假綠燈的 bug（見下面那一節）。
過程中還抓到 oracle 自己的三個毛病，每一個都是「看起來像工具的盲區，其實是量錯」：
比錯欄位（`Finding.Fg` 是**宣告的寫法**、解析出來的在 `ColorsDark`／`ColorsLight`）、
帶觸發器的樣式一案產生兩筆 finding 而第一版「不是剛好一筆就放棄」、以及上面那個 alpha。

⚠ 不在 `XamlContrast.slnx` 裡（Windows only、拋棄式），所以 `format` 那一關檢查不到它 ——
同 XamlFit 的 `LayoutOracle`、XamlA11y 的 `UiaOracle`。改它的時候自己跑
`dotnet format prototype/ContrastOracle/ContrastOracle.csproj`，而且只看自己動過的檔。

## 刻意的設計取捨

這些不是「還沒做」，是想清楚之後決定不做的。改之前先確認你不是在推翻結論。

- **不猜。** `{Binding}` / `{TemplateBinding}` / 漸層的顏色只有執行期才知道，一律計入
  `unresolved` 並點名位置，**永不推測**。拿誠實的不確定去換一個看起來很篤定的數字，
  是這個工具唯一不能做的事。
- **靜默退化等於謊報健康。** 所以 `Program.cs` 的退出碼有四道「結果不可信」的保險（exit 3）：
  0 組配對、色盤退化（`--strict-palette`）、覆蓋率低於下限（預設 50%）、讀得進來的 XAML 檔低於同一個下限（2.5）；
  之後才是 gate（exit 1）。豁免、壓抑、跳過、解析失敗全部有計數器且一律印出來。
  ⚠ 第四道是 2026-12-24 稽核實跑出來的洞：讀不進來的檔**既不在配對也不在 unresolved 裡**，覆蓋率結構上看不到它 ——
  21 個檔 20 個壞，照樣「coverage 100%」「exit 0: all pairs meet AA」。分母是 `XamlFilesWalked`（這次方言、沒被篩掉、
  色盤檔也算），**不是** `ParseErrors.Count`（那份清單還收色盤偵測讀不到的 `.cs`）。
  **「更乾淨的報告」不是改進**——把沒看過的東西藏起來的報告是更糟的報告。
- **對稱不是設計意圖的證據。** 舊版把「深淺兩邊都低而且差不多」判成「刻意低對比」藏起來，
  在 CelFlow 與 Kindling 上實證是錯的：兩邊一樣糟就只是兩邊都糟。
  分級（絕對對比）與對稱（跨主題）是兩個獨立問題，見 `Grader.cs`。
  對稱只在 fail/warn 上計算——合格的配對沒有問題要救。
- **規則來自實查。** 十七條解析規則沒有一條是在白板上想出來的，每一條都有一個真實專案
  證明它缺了。新增規則要附上證據（CONTRIBUTING 對外也是這樣寫）。
- **原型已凍結。** `prototype/XamlContrastTree.ps1` 與 `prototype/baseline-*.txt` 是
  v0.1.0 的歷史規格，**不是正確答案**，不要拿它當驗收來源（`baselines/*.json` 才是）。
- **只讀 WPF 與 WinUI／UWP，其他方言不稽核但要點名**（1.12，`Dialect.cs` + `Auditor` 的 `_nonWpf`）。
  2026-12-09 實跑：一份 Avalonia 的 `MainWindow.xaml`，這支工具照 WPF 走完、報 1 筆 fail、exit 1，
  報告裡一個字都沒提 Avalonia。十六進位色碼的對比算法不分框架所以那一筆剛好對，但 Avalonia 的資源
  主題、預設色票、選擇器語法是另一套 —— 那些位置會錯，而使用者沒有線索知道工具讀錯了框架。
  四件套的另外三支早就這樣做（XamlFit 坑 45 是同一個 bug、同樣是實跑查出來的），這支是最後一支。
  - **判準刻意比 XamlFit／XamlA11y 簡單，不要去「對齊」。** 它們要分 WPF 與 WinUI，而那兩者共用同一個
    預設命名空間，唯一的記號是 `using:` 對 `clr-namespace:`，兩種記號都沒有的小檔案還要看鄰居猜。
    這支**兩種都支援**，所以只需要認 Avalonia／MAUI／Xamarin.Forms，而那三種**一律由根元素的命名空間
    明確宣告**。把看鄰居那段搬過來是在解一個這裡不存在的問題，而且會引進它們的誤判 ——
    誤判的方向是「整個檔從稽核裡消失」，也就是謊報健康那一邊。
  - **偵測擺在迴圈最前面**：底下每一段（ThemeMode、色盤、走樹、WalkStyles、CountStateColors）讀的都是
    WPF 的語意，先走掉哪一段都是拿別的框架的標記去餵它。
  - ⚠ **色盤偵測不在這道門後面**（明文盲區）：`PaletteDetector` 在迴圈之前就跑完了，所以混合專案裡
    Avalonia 的資源字典還是會把鍵餵進 WPF 的色盤。整份都是 Avalonia 的專案不受影響（0 組配對 → exit 3）。
    要補是 PaletteDetector 自己的一件事，會動到色盤鍵數與偵測描述，**不要夾帶**。
  - ⚠ **這是凍結面的判斷題，不是明顯的 minor。** 第 9 面凍的是稽核範圍的**硬規則**（`*.xaml`、bin／obj、
    `*.cs` 只找色盤、config 只讀 root），而且寫明「改內建範圍 = 2.0」；但凍結宣告同時把「找到哪些配對」
    列為**不凍結**（= minor + Upgrading）。glob 與排除目錄都沒動，改的是對一個照樣會讀進來的檔案做的
    內容判斷，那是稽核語意 —— 照這個讀法記成 minor。**維護者讀成另一邊的話，這條要等 2.0。**
  - **20 個專案零變化**（17 個語料 + 3 個快照，逐筆一致，含 WinUI Gallery —— 那是「WinUI 沒被誤判掉」
    的證據）。⚠ 所以**語料對這條路什麼都沒證明**，而「語料沒變」正是 1.8 那次讓一條死碼上線的訊號。
    `DialectTests` 直接守著：三種方言各一條、WPF 照稽核、WinUI 照稽核、混合專案只跳過該跳的那半。

- **不做 npm 包裝**（2026-07-31 決定）：使用者是 XAML/.NET 開發者，人人都有 dotnet，
  `dotnet tool install` 不構成採用門檻。受眾論證不成立就不付那條發佈管線的維護成本。
- **`XamlContrast.Core` 不獨立發套件**，除非 Parity 的 WPF adapter 真的動工或出現第二個
  消費者。沒有消費者的公開 API 只是提前凍結自己的重構自由。

## 地雷（改了會安靜壞掉的地方）

### 退出碼契約與檢查順序

`0`／`1`／`2`／`3` 是對使用者的契約（1.0 凍結）：0 通過、1 低於 gate、2 用法／設定／輸入檔錯誤、3 結果不可信。
**輸出寫檔失敗必須落在契約內**（2）——之前是裸 `File.WriteAllText`，目錄不存在就噴 .NET 堆疊、exit 127。

判定順序（先中先回；`Program.cs` 的旗標解析與 `DecideExit()`）：

| # | 條件 | 退出碼 |
|---|---|---|
| 1 | 旗標錯誤（未知旗標、缺值、值以 `-` 開頭、`--fail-on`／`--min-coverage` 不合法、`--baseline` 與 `--write-baseline` 並用、`--fail-on-new-unresolved` 沒有 `--baseline`、缺 root） | 2 |
| 2 | root 不存在 | 2 |
| 3 | config 錯誤（JSON、型別、範圍、未知屬性、`largeText > normalText`、`layout` 兩邊都宣告、`null`）；連檔案清單都拿不到 | 2 |
| 4 | `rootBackground` 在色盤裡解析不出顏色 | 2 |
| 5 | `--baseline` 檔不存在或不合法（**稽核之前**就驗：缺 `schemaVersion`、版本不認得、缺欄位；`unresolved` 段有就一樣嚴）；打開了 `failOnNewUnresolved` 而檔案沒有 `unresolved` 段（1.3 之前寫的） | 2 |
| 6 | 稽核時讀不到專案 | 2 |
| 7 | 0 組配對 | 3 |
| 8 | `--strict-palette`（或 config）且色盤退化 | 3 |
| 9 | 覆蓋率（`CoveragePercent`，四捨五入到一位）< 下限 | 3 |
| 9b | 讀得進來的 XAML 檔（`ParsedPercent`，同上取整）< 同一個下限（2.5，照 XamlKeys 那道門；`--min-coverage 0` 一併關掉） | 3 |
| 10 | `--write-baseline` | 0（檔案在判定之後寫；寫不出去 → 2） |
| 11 | `--baseline`：有新增或惡化（只看目前 gate 擋的）；打開 `--fail-on-new-unresolved`／`failOnNewUnresolved`（1.3）時，unresolved 比 baseline 多也算 | 1，否則 0 |
| 12 | fail > 0 | 1 |
| 13 | gate 是 warn（預設）且 warn > 0 | 1 |
| 14 | 其餘 | 0 |
| 15 | 判定之後寫 `--json`／`--sarif`／baseline／`--md`／`--html`，任何一個寫不出去 | 2 |
| 16 | 全部寫完之後送匿名統計（`Stats.AfterAudit`）—— **不改退出碼**，送不出去最多多花 3 秒 | 同 11–14 |

JSON 的 `exitCode` 記的是判定（0／1／3）；第 15 列的 2 發生時，JSON 已經寫出去了，統計不送（只有 0／1／3 才送）。

**`--push`（實驗性）不走這張表**：旗標解析完就分流（帶了任何稽核輸入 → 2），之後只有 0（送出）與 2（其他一切）。
不借用 1／3 —— 那是稽核的判定，上傳失敗長得像「有違規」的話，CI 分不出來。

**`--screen`（1.12）走同一份契約與同一個順序**，只是檢查的東西不一樣：旗標解析完分流（帶了靜態稽核的輸入 → 2）
→ 讀不了／JSON 壞了／版本不認得／已知欄位不合法 → 2 → 指紋對不上 → 3 → 0 組評出 → 3 → 覆蓋率低於下限 → 3
→ gate 擋的 → 1 → 0 → 判定之後寫 `--html`（2.7），寫不出去 → 2（同第 15 列）。⚠ **不要因為「實測資料沒有 baseline」就把順序調掉**（開工指令 1.2）。

⚠ **`--strict-palette` 與覆蓋率下限必須留在模式分支（`--baseline` / `--write-baseline`）
之前。** 這兩個檢查原本擺在 `DecideExit()` 尾端，而 baseline 兩個分支都會直接 return，
於是永遠走不到——偏偏 `--baseline` 正是 README 推薦給既有專案的導入路徑。
實測過的失效鏈：主題檔被搬走 → 色盤偵測退化 → 配對全變 unresolved → 從 findings 消失 →
ratchet 判成「已還債」→ 綠燈，還印出「paid off N」恭喜你把債還清了。
**弄壞主題檔看起來像修好了所有問題。**

### 畫面量測入口（1.12，`src/XamlContrast.Core/Measured/` + `src/XamlContrast.Cli/Measured.cs`）

靜態入口讀的是樣式**宣告**的顏色，這個入口讀的是別人量到的**畫出來的**顏色。存在的理由是一份外部回報
（ZeroCel，2026-11-25）：這支工具說 757 組全過，真 App 裡是黑字疊紫底 2.66 —— 工具沒算錯，
它是拿一個**畫不上去的顏色**在評分。

- **輸出面刻意很小：console、退出碼，以及 `--html`（2.7 起）。** `--json`／`--sarif`／`--md`／`--baseline`／
  `--write-baseline`／專案路徑與它並用一律 exit 2，**不是默默忽略**（默默忽略等於交出一份空的報告還 exit 0）。
  那些是凍結面（`schemaVersion` 6），而量測結果的形狀跟靜態報告不一樣：沒有 XAML 的 file／line、沒有色盤、
  沒有深淺兩欄。拿假的欄位填（開工指令 3 明文禁止）或把凍結的形狀分叉，兩個都比「這一段還沒做」糟。
  ⚠ 要做報告那一段的時候，`Finding` 不是出口：它的 `File`／`Line` 指的是 XAML 的位置。
  - **HTML 開放是因為它不凍結**（同 console）：`Report.ToMeasuredHtml`（`Report.MeasuredHtml.cs`）是自己的一份版面，
    依**畫面資料**分組（一份 = 一個組合），每一行印**那一份**的判定（`MeasuredReading.Category`，用配對的門檻判），
    跟配對的判定不同時註明 —— 配對只記最差那一側，「只在某個組合不合格」要靠這一格看得出來。
    寫檔走 CLI 同一支 `TryWrite`（`Measured.Run` 收一個 `writeHtml` 委派），所以連結檢查、寫不出去 = exit 2 都一樣；
    判定之後才寫，提早 return 的那幾條（輸入錯誤、指紋、少交控制項）沒有結果、不寫。
    ⚠ 名字刻意不是 `ToHtml` 的多載：`ChineseTests` 用 `GetMethod(nameof(Report.ToHtml))` 查簽章，多載會讓它丟 `AmbiguousMatchException`。
    ⚠ 檔頭（CSP、樣式表）跟靜態那一份共用 `Report.HtmlStart`，不要各寫一份。
    ⚠ 接線只有 `HtmlReportTests` 那幾條跑真 CLI 的測試守得到（變異過：CLI 不傳委派 → 四條紅）。
- **`--expectations`（情境清單）也是必填的，而它守的是指紋與覆蓋率都守不到的那件事。**
  畫面資料是匯出端交的，而交幾個控制項也是匯出端決定的。少交一個，這支只會看到「沒有那個控制項的量測」。
  必要控制項由版本控制裡的清單指名，不是由被稽核的資料自己指名（開工指令的關卡 5）。
  - ⚠ **覆蓋率那道門結構上抓不到短紀錄，而且是實量出來的**（2026-12-09，共用樣本 `colours-measured.json`）：
    砍掉 `hero`（它本來就量不到），覆蓋率從 50.0% **上升**到 66.7%，那一跑是 exit 1（報它找到的真 fail）。
    **紀錄變短會讓覆蓋率看起來更好**，所以「低於下限就 exit 3」永遠不會因為這件事開火。指紋也不行：
    它記的是 commit、匯出器與輸入檔的雜湊，跟交了幾個控制項無關。
  - **少交必要控制項 = exit 3**，逐一點名。⚠ 這**不違反**上面那條「採集失敗計進覆蓋率、不獨立 exit 3」：
    那條的單位是「某一段字的顏色量不到」（任何真實畫面都有一些，所以是比例），這條的單位是
    「版本控制裡指名要有的控制項整個沒交」。兩邊都放寬的話，一份只交了一個控制項的紀錄會拿到
    「覆蓋率 100%、exit 0」。
  - **情境對不上 = exit 2**（檔案都讀得起來，只是配錯對）；**點名這個版本沒有的規則 = exit 2**。
    別支工具那幾欄刻意不碰 —— 一張表加一條別支的規則就讓這支整個不跑的話，四支共用就不可能。
  - **清單缺 `requiredControls` 或 `scenarioFormatVersion`、或版本不是 1 = exit 2**（2.5，四件套同一個決定）。
    之前缺 `requiredControls` 照收、只在報告第一行說，理由是「上游這份檔沒有綱要、也沒宣告它必填」——
    上游 2026-12-15 定了綱要（`required: [scenarioFormatVersion, scenario, requiredControls]`），那個理由已經不成立。
    ⚠ **空陣列照收**（綱要 `minItems: 0`，那是刻意不點名），**報告第一行直接說出來**：沒有東西在擋短紀錄。
    不要把空陣列做成 exit 3 —— 綱要允許它，擋它等於拒收合法的清單（憲法第 4 條）。
    `controls` 裡只有別支欄位的項目不是錯誤，缺的那一格取最嚴的預設（`required`）。
  - **覆蓋率的單位是控制項**（2.5）：(畫面不含主題, id) 一次，**有它的每一份紀錄都評到**才算評到；`GapSites` 照舊逐份紀錄留著給細目。
    之前分子是合併後的配對、分母多加逐份紀錄的缺口，多量一個全量到的主題覆蓋率就變低（共用樣本錄兩個主題：50.0% → 33.3%、exit 1 → 3）。
    ⚠ **不要放寬成「任何一個主題評到就算」**：這一版的上一稿就是那樣，一份全量到 + 一份全 `readFailed` 的主題拿到 100%
    （資安審查抓到的假綠燈；2.4 是 50%、exit 1，現在 0%、exit 3）。讀到的主題照樣出配對、照樣過 gate，只是不算覆蓋。
  - **沒有字、也沒有量顏色的控制項不進分母，另外數**（2026-12-28，ZeroCel 接進打包時回報：只有圖的畫面覆蓋率掉到 50% 以下、整份 exit 3）。
    `MeasuredResult.Textless`，console 印 `left out of coverage: N control(s) …`、HTML 的覆蓋率卡片多一列。
    ⚠ **「沒有字」只在那份紀錄有量字時才算數**（至少一個控制項帶 `text`）：格式 1.9 起每一段都是選填，
    一份不量字的紀錄缺 `text` 只代表沒量 —— 照舊進分母、照舊是缺口。往「沒有字」猜的話，任何只匯出顏色的產出端
    都能靠漏交 `text` 把讀不到顏色的控制項從分母拿掉（假綠燈）。
    ⚠ **`requiredControls` 點名的不排除**（`Run` 的選填參數；CLI 要傳 `list.RequiredControls`，`ControlsLeftOutOfCoverageAreCountedOutLoud` 守著那一半）；
    **同一個畫面別的主題量到顏色的也不排除**：它是一般的控制項，這個主題缺的照舊是 `no-colour-measurement` 缺口。
    變異驗過四個（不看必要控制項、不看有沒有量字、跨主題不補缺口、CLI 不傳清單或不印），各紅 1 條。
  - **`controls[id].textContrast` 讀了（1.14）。** 上游（XamlAudit #19）定了情境清單自己的綱要
    （`schemas/scenario.schema.json`，`scenarioFormatVersion` 1）與這一格的五個值：
    `required`／`non-text`／`exempt-inactive`／`exempt-decorative`／`exempt-logotype`。
    它補的正是這個入口的洞：量測入口只拿得到**像素與一個控制項 id**，所以分不出圖示字型與文字、
    看不到停用態觸發器、也看不到壓抑註解 —— 靜態入口認的那三種豁免在這裡一格都寫不出來
    （`verify-baselines.ps1` 當場量得到：kindling 37 組、quillnest 20 組光靠停用態就豁免掉，
    走量測入口全部會變成硬 fail）。
    - **缺檔、缺控制項、缺欄位三種都回 `required`**（`Expectations.PolicyFor`）：漏掉哪一層都不會
      放鬆閘門，而那是這個預設值唯一的理由。
    - ⚠ **認不得的值是 exit 2，不是「當成沒寫」。** 往嚴格那邊錯在這裡**不是**沒事：審查者核准的
      豁免被安靜丟掉、閘門照樣開火 = 一個關不掉的假警報，而那種閘門會被關掉（憲法第 4 條）。
      而且打錯一個字就退回最嚴的門檻，報告上那一筆 fail 看起來跟真的一模一樣。
      訊息要列出這個版本認得哪些 —— 「不認得」自己是一句沒有內容的話。
    - ⚠ **`non-text` 的 3:1 是 WCAG 1.4.11 的固定值，不跟 config 的 thresholds 走**（`NonTextNeed`）。
      接成「照 config 的大字級門檻」看起來很合理（3.0 剛好是預設值），但那會讓調過門檻的專案裡的
      圖示跟著漂。同靜態入口的圖示字型。⚠ 也**不要歸成 decorative** —— 非文字也有門檻。
    - ⚠ **宣告了政策的控制項，「字級沒量到」不再是不確定**，這一版最容易寫錯的就是這一格：
      `non-text` 的門檻固定、三種 exempt 根本沒門檻，兩種都跟字級無關。不分這一刀的話，一個宣告成
      `non-text` 的圖示會因為沒量到字級而變成 `threshold-needs-font-size`，而那個「不知道」是**假的**。
    - ⚠ **豁免掉的配對照樣算一組評出來的，而且一律印出來**（`PolicyApplied`／`PoliciesBy`）。
      進 gaps 會讓覆蓋率下降（宣告豁免的專案看起來像量測變差了）；整筆丟掉則是把版本控制裡的豁免
      藏起來 —— 而 **PR review 是這整件事唯一的執行機制**，看不見的豁免等於沒有人在 review 的豁免。
      三種 exempt 刻意不收斂成一個也是同一個理由：該做的事一樣，可信度不一樣。
    - ⚠ **別支工具的鍵刻意不碰，連「不認得的鍵」都不檢查**（同 `ReadToolRules` 的理由）。代價是
      **政策鍵打錯字在這支工具裡看不見**（當成沒寫 → required，往嚴格那邊錯）；擋它的是上游的
      `scripts/scenario.mjs`（它認得全部四支的鍵，所以分得出打錯字與別支的鍵）。
      **不要在這裡複製一份鍵的白名單。**
    - ⚠ **凍結的示範輸出與語料對這條路什麼都沒證明**：上游那份樣本宣告的是 `"required"`（預設值），
      所以 `policy:` 那一行根本不印，兩份 README 的示範輸出一個位元都沒動。那不是上游寫錯 ——
      共用樣本不該替某一支工具的新欄位示範非預設值（四支都抄同一份）。**不要把「沒變」讀成死碼**
      （1.8 的訊號）：路徑真的被跑到是另外證明的，六個變異各自驗過（見下一條）。
    - ⚠ **CLI 的接線只有 `CliExitDecisionTests` 守得到。** `MeasuredColourTests` 全部直接呼叫
      `MeasuredAudit.Run` 並自己傳政策，所以「CLI 忘了把 `list.PolicyFor` 傳下去」在那邊一條都不會紅 ——
      實際變異過：把呼叫點換成「一律 required」，那兩個檔的 68 條**全綠**，只有 CLI 那一條紅。
    - **XamlKeys 那一半明文不做**：那支讀的是資源查找，政策講的是對比，欄位對它沒有意義。
  - `--screen` 還沒發版，所以替它加一個必填的伴隨旗標不是破壞性變更。靜態入口一個位元都沒動
    （17 個語料專案與 3 個快照逐筆一致）。
- **`--expect-fingerprint` 是必填的。** 少了它，數字變了就說不出是工具改了還是被稽核的 App 改了，
  exit 3 也就不再代表任何事。指紋比的是**正規化之後**的 JSON（只是排版不同不算不一樣）。
- **舊的那對欄位（`foreground`／`background`，格式 1.4）刻意一組都不評**，記 `uncomposited-colours`。
  那對欄位接受帶 alpha 的八位寫法，而格式裡**沒有任何欄位**說得出「這個值合成過了沒有」—— 合成兩次
  跟不合成都會算出一個看起來正常、實際是錯的比值，而那件事必須是必填欄位、不是靠猜（開工指令 2.1）。
  `colourMeasurement` 有 `composited`，所以只評那一段。
  上游 XamlAudit 的 `expectations.json` 現在也把 `colours-only.json` 的 `text-contrast` 標成 `missing-measurement`（這支對那個樣本是
  0 組評出、exit 3），`EverySharedSampleMatchesTheTablesTextContrastVerdict` 讀那張表、盯著兩邊一致。
  那張表早先（格式 1.4 時代）寫的是 `pass`，是這支寫消費端時逼出來、上游改的 —— **哪天它又變回 `pass`，要改的是那張表，
  不是這條規則**。
- **採集失敗不是一條獨立的、永遠開火的 exit 3**，它計進覆蓋率的分母、由覆蓋率下限那道門決定。
  實測三個真 App（Cornea 4/20、Kindling 19/99、QuillNest 282/350 沒評出比值）說得很清楚：一筆就 exit 3
  的閘門會天天紅，然後被關掉（憲法第 4 條）。⚠ **這跟 XamlA11y 的 `recording` 入口不一樣**（那邊採集失敗
  直接不可信），差別在**單位**：那邊是情境裡版本控制的那張節點清單（少一個就是真的沒收到），
  這邊是畫面上的每一段字。兩邊各自記在自己的文件裡，不要為了「一致」把其中一邊改成另一邊。
- **字級沒量到時，判準是「兩個門檻對過不過 gate 是不是同一個答案」，不是「等級一不一樣」。**
  WCAG 的大字級豁免只差在門檻（4.5 vs 3.0），而預設 gate（warn）底下 fail 與 warn 都會讓 CI 紅 ——
  所以 2.81:1 那種「一般文字算 fail、大字級算 warn」的組照樣評得出來，報的是較嚴那個等級，
  而且那一行印「font size not measured」。真的分歧的是 3.0~4.5 那一段（大字級合格、一般文字不合格），
  往哪邊錯都是錯 → `threshold-needs-font-size`。`--fail-on fail` 底下分歧的範圍會變大，那是對的。
- **分級走 `Grader.Rank`，不要在這裡再寫一次那個梯子。** 兩個入口各寫一次，就是遲早會分叉的兩套稽核標準
  （開工指令 2.2 明文要求抽出來共用）。`Symmetry` 刻意不填：那是封閉集，而 `DarkFails`／`LightFails`
  假設主題只有深淺兩種，格式的 `combination.theme` 是自由字串。量到幾個主題記在 `MeasuredPair.Themes`。
- **跨主題合併的條件很嚴**（`ScreenKey`：平台、語言、情境、控制項狀態、翻譯模式、尺寸、縮放全部對得上）。
  放寬一點就會把不同情境、不同縮放的量測混成一組，然後說「這個畫面兩個主題都量過了」。只量到一個主題時
  保留那一側的判定並標記 `OneThemeOnly` —— 不要因為只有深色就當作兩個主題都測了。
- **`ScreenSchema.cs` 是 XamlA11y 那份驗證器的改寫副本**（手寫的，只實作 `$ref`／`const`／`enum`／
  `oneOf`／`anyOf`／`required`／`properties`／`type`／`minItems`／`minLength`／`pattern`／`minimum`／
  `exclusiveMinimum`／`maximum` 與布林 `false`）。⚠ **沒實作的關鍵字是靜默跳過的**：`allOf`／`if`／`then`／
  `not` 寫進綱要不會報錯，只是不生效 —— 格式要加那些的時候，兩份驗證器都要跟著加。兩支工具都拿共用樣本
  跑判定，所以漂開會有一邊紅。
- **綱要是內嵌資源**（`XamlContrast.Core.screen.schema.json`，csproj 的 `EmbeddedResource`）。
  讀不到的話每一格驗證都會「通過」—— `InvalidKnownFieldsAreAnInputError` 與 `AMeasuredColourMustCarryItsFlags`
  是那份資源真的被讀到的證據。
- **`MeasuredGap` 是開放集**（同靜態入口的 unresolved 原因），每一種都有計數器而且一律印出來。
  「更乾淨的報告」不是改進 —— 把沒看過的東西藏起來的報告是更糟的報告。
- **`controls[].enabled: false`（格式第 1.12 條）→ 對比不評**（`RecordedControl.Enabled`、`MeasuredPair.MeasuredDisabled`、
  `MeasuredResult.SkippedDisabled`）。
  - **它可以寫在畫面資料裡，`textContrast` 不行**，差別是**觀察 vs 政策**：停用是 App 跑起來量到的狀態，
    跟靜態入口的停用態觸發器（`IsEnabled=False`，WCAG 1.4.3 豁免）同一件事；豁免則是判斷，讓匯出端寫等於讓被量的人
    決定自己過不過。⚠ 也因此**不要**把它收斂成 `exempt-inactive`：那是版本控制裡宣告的，這是量到的 —— 可信度不一樣，
    該問的問題也不一樣（「這個控制項真的該是停用的嗎」）。計數分開，一組只進一個計數器（停用的不算進 `PolicyApplied`）。
  - **照樣算一組評出來的、一律印出來**（`disabled: N pair(s) skipped -- …`，N > 0 才印，同 `policy:` 那一行），
    理由同豁免那一條：進 gaps 會讓覆蓋率下降，整筆丟掉則是把跳過藏起來。上游那一格寫明了「always prints how many it skipped」。
  - **排在政策與字級之前**：停用的連 `non-text` 也不評（1.4.11 一樣豁免停用的元件），字級沒量到也不是不確定。
  - ⚠ **合併規則：每一份紀錄都說 `false` 才跳過**（`allDisabled`），**連顏色沒讀到的那一份也算**。缺欄位 = 啟用
    （嚴格那邊）。放寬成「任何一份說 false」會讓一份停用的主題把另一個主題的真 fail 一起帶走；只看量到顏色的那幾份，
    則是把讀不到顏色的那一份說的「它是啟用的」丟掉。兩種都變異過（各紅兩條／一條）。
  - 綱要寫的是 `type: boolean`，`ScreenSchema` 本來就認，不是布林 = exit 2（`AnEnabledThatIsNotABooleanIsAnInputError` 是證據）。
    它**不算**一段量測（格式的 `anyOf` 不收它）。
  - ⚠ **凍結的示範輸出與語料對這條路什麼都沒證明**：共用樣本沒有這一格，所以那一行不印。路徑真的被跑到是
    `MeasuredColourTests` 與 `CliExitDecisionTests` 證明的（變異過：判定不看 `enabled` → 四條紅）。

### 數值與字串解析

- **WPF 的 `FontSize` 是 DIP（1/96 吋）不是 point（1/72 吋），換算要 ×0.75。**
  18pt = 24px、14pt = 18.67px。少這一步會把 18px 的字當大字級放過。
  `Auditor.cs` 有三處在算（樹走訪、Style 鏈逐狀態、`WalkStyles`），改要一起改；三處都經 `ParseFontSize`，
  它照 WPF 的 FontSizeConverter 認單位（px、in = 96、cm = 96/2.54、pt = 96/72）—— `FontSize="18pt"` 是 24 DIP、大字級。
- **所有數值屬性一律 `InvariantCulture`**（`Auditor.ParseDouble`）。否則德語系 locale 的
  CI 上 `Opacity="0.5"` 會靜默解析失敗。
- **`BoldWeight()` 是錨定的整字匹配。** 舊版用子字串（`"Bold"` 命中 `"SemiBold"`），
  把 600 也放寬到 3:1，會漏掉 3.0~4.5 之間真正不合格的文字。SemiBold/DemiBold 是 600，不算粗體。
- **色碼一律經 `ColorResolver.NormalizeHex` 正規化成 7（`#RRGGBB`）或 9（`#AARRGGBB`）碼**：
  WPF 的 `#RGB`／`#ARGB` 逐位展開，其他長度、非十六進位字元不收（`#GGGGGG` 收下之後
  `Wcag.Luminance` 的 `Convert.ToInt32` 會直接崩潰）。正則寫的是 `{6,8}`／`\w+`，七位數的打字錯誤會被吃下來，
  而 `Wcag.Luminance` 只讀前六位——等於默默猜前半段再回報一個很篤定的對比值。讀不懂就不收，讓它走
  UnknownKey 的計數喊出來。具名色表是 WPF 的 140 色（由 `KnownColor` 的網頁色產生，排除系統色與 RebeccaPurple）。
- **合併式色盤裡「讀不懂」≠「沒定義」**：某一側有定義但值讀不懂（打字錯誤、`Color="{Binding}"`、
  讀不懂的 `Opacity`），不能走「缺的一側退回另一側」—— 那會拿另一個主題的值編出比值。
  `PaletteDetector.InvalidValue` 佔住那一側，整個鍵剔除並在偵測描述點名。
- **色盤檔的正則掃描前先剔除 `<!-- -->`**（`ReadXamlWithoutComments`）：註解掉的舊定義會蓋掉現役值。

### 色盤偵測

- **`<Style.Resources>` 與模板裡的 brush 不是色票**（1.11，`PaletteDetector.MaskScopedResources`）：
  那是區域資源，只有「用到那個樣式的地方」看得到。色盤是**正則掃原始文字**的，所以結構判斷靠遮罩：
  掃之前把 `<Style>` 與任何 `…Template` 的整個子樹換成空白（同註解那一步，`ReadXamlWithoutComments`）。
  ⚠ 不遮的話只放樣式的字典會變成「色盤來源」—— 檔數與鍵數虛胖（而那正是挑色盤的判準）、不算進
  `summary.files`，值不是色票時還印「!! 1 key(s) dropped —— 色票讀壞了」，對著一個根本不是色票的東西喊。
  野外實測：NETworkManager 五個 `Resources/Styles/*Styles.xaml` 各有一個 `MahApps.Brushes.*` 在
  `<Style.Resources>` 裡（`files` 163 → 168，色盤 291 鍵不變）。
  ⚠ **畫面檔自己的區域層刻意不遮**（`maskScoped: false`，只有 `LocalOverrides` 與 `MergedXamlPalette` 的
  screen 分支）：寫在 `<Button.Resources>`（哪怕在 DataTemplate 深處）的 brush 執行期真的蓋過全域，
  而那一層本來就只有那個檔看得到。遮掉的話 MaterialDesign 的 `DataGrids.xaml` 三顆按鈕會從本地的 Orange
  退回全域主題色 —— 3 筆 warn 變 3 筆 fail，而那個顏色那三顆按鈕根本沒用到。兩種都不精確（本地層是整個檔、
  不是子樹），收斂到子樹是獨立的一件事（ROADMAP）。
  ⚠ 不成對的開始標籤一律遮到檔尾：寧可少收色票（退化會喊 exit 3），不要把區域資源收進全域色盤。
- **`Color="Transparent"` 是色票**（1.11，`PaletteDetector.TransparentValue` = `#00FFFFFF`）：透明就是 alpha 0，
  而十六進位的 `#00FFFFFF` 色盤本來就收 —— 具名那個寫法是唯一的例外（具名色表刻意沒有 Transparent，
  `LiteralColor` 跟著排除它），於是鍵被剔除、列進「讀不懂」的名單，用到它的地方記 `unknown-palette-key`。
  ⚠ **「讀得懂但剔除」比「讀不懂」更糟**：那句警告會讓人去找一個不存在的打字錯誤，而真正的影響是整批配對消失。
  野外代價量過（2026-11-25）：Playnite 的 `ControlBackgroundBrush`（Desktop 預設主題就是 `Color="Transparent"`）
  一個鍵 219 處，解開之後 +45 組配對。⚠ 解開一層底之後**走得到後面每一個觸發態**，所以 unresolved 可能
  大幅增加、覆蓋率反而下降（MahApps 5.5% → 3.9%，`template-painted` 205 → 769）—— 那是「一筆藏十幾處」
  變成「十幾筆各自點名」，不是回歸。17 個專案一筆 fail／warn 都沒變。
- **檔名的 dark／light 提示只看「專案內相對路徑」。** 看完整路徑的話，專案放在
  `D:\dark-projects\` 底下會讓所有候選都染上 dark 提示、配對整個失效。
- **一律 `Path.GetFullPath` 正規化分隔線。** `GetDirectoryName` 回傳反斜線，
  但 `EnumerateFiles` 沿用呼叫端傳入的 root 寫法（可能是正斜線）；混用會讓 `StartsWith`
  永遠不成立 → 每個檔都被當共用區 → **應用程式作用域靜默退化成全域色盤**。
- **合併式色盤是三段式：主題檔先進（各佔自己那側），中性檔只補洞。**
  第一版 brush 表照檔案順序 `TryAdd`（Color 表做對了、brush 表忘了），ScreenToGif 的
  `Other/` 字典序排在前面，中性檔搶走主題檔的值，深色欄拿到白底、報出 1.23:1 的假 fail。
  另一版把字面值 brush 一律當「深淺同值」收，`Dark.xaml` 排在 `Light.xaml` 前 →
  **456 筆 findings 全部 dark==light，淺色欄整欄是編造的**。
  ⚠ 這兩個回歸四個驗證專案都抓不到（它們的配對走 Color 引用那條路）。動這塊要加測試。
- **「當色盤來源」與「不算進 files」是兩件事**（`PaletteDetector.IsResourceDictionaryFile`）：
  只有根元素是 `ResourceDictionary` 的色盤檔不算畫面檔，但**照樣走樹、照樣跑 `WalkStyles`**——
  元素端的鏈路徑看到「字與底同源」就略過、交給定義處，定義處沒人走的話那組配對就從報告與所有計數器消失；
  字典裡的 DataTemplate 也一樣。比對排除清單時兩邊都 `GetFullPath`。
- **畫面檔的區域定義只是那個畫面的**：畫面檔（Window／UserControl…）的區域定義不進全域的 Color／brush 表；
  字典沒定義、只有畫面定義的鍵記在 `Palette.LocalOnly`（照樣算進偵測），稽核時 `Auditor.VisibleIn` 只讓定義它的畫面看得到。
  在那個畫面裡由 `LocalOverrides` 蓋過全域：字面值兩欄同值、`Color` 引用對「畫面的 Color ∪ 全域 Color 表」逐側解析
  （`Palette.DarkColors`／`LightColors`）；讀不懂 → `Palette.RuntimeKeys`（bound-or-gradient），找不到 Color →
  `Palette.MissingRefs`（unknown-palette-key，點名 Color）。⚠ 補全域的洞也是猜：只在 Badge.xaml 定義的鍵，Main.xaml 執行期查不到。
- **主題提示有兩套，不能混用**：
  - 色盤分組（`PaletteDetector.GroupHint`）要**寬鬆**：嚴格提示認得就用，否則退回 v0.6.1 的整條路徑子字串。
    ⚠ 分組也用整詞判定時，`darktheme.xaml`、`Dark2.xaml`、`深色Dark.xaml` 的兩個主題全變成中性、色盤塌成單一主題、
    淺色 fail 整欄消失，而且不算退化。檔名完全看不出主題、≥ 3 個鍵在不同字典裡值不同 → 判成退化並點名。
  - 只評單欄（`PaletteDetection.ThemeFileSides`）要**嚴**：檔名或最後一段目錄有「完整的詞」dark／light
    （`ThemeHint`，Highlight、Starlight/ 不算）**而且定義了色票**，或另一個主題的對應檔存在（`CounterpartExists`，
    此時寬鬆提示也算）。⚠ 認錯會藏 fail：兩個主題共用的 `Styles/DarkButton.xaml` 只評深色，淺色 fail 消失。
  那些檔用單一主題視圖評（對稱標 single-theme；`Finding.Theme` 記是哪個主題，另一個主題的比值經 `Finding.RatioIn` 是 null ——
  ⚠ `RatioDark`／`RatioLight` 內部兩欄都填那個主題的值，對外輸出一律走 `RatioIn`，不然會印出不存在的主題的比值）；`StyleIndex.Build(sideOf)` 讓同 key 的 Style 在使用處依主題
  各自解析，兩個主題解析到不同的鏈時各評各的（`@dark`／`@light`），只有一個主題解析得到時另一側記 unknown-palette-key。
  拿 Dark 的 Style 配淺色色票是執行期不存在的組合。另一側記的原因是 `unknown-style-key`（1.2；之前是 unknown-palette-key，
  還混進 `summary.unknownKeys`）。**BasedOn 也一樣**（1.2）：鏈上的基底「這個主題找不到、另一個主題找得到」時那一側不評
  （`StyleIndex.Merged.MissingBase`、`Auditor.OnlyInOtherTheme`）—— 之前缺基底的鏈照樣評，字配到祖先的底，是編出來的比值。
  兩個主題都找不到的基底（函式庫樣式）照舊略過那一層，不然用函式庫的專案覆蓋率會整片掉。
  ⚠ **「行內 Style BasedOn 只在深色定義的 K、自己一個顏色都不設」（只加 Margin、只放管 Visibility 的 DataTrigger）也走這條**：
  1.1 對淺色那一側什麼都不記（深色在定義處評、淺色沒有配對也沒有 unresolved —— 靜默消失），1.2 起記 unknown-style-key。
  ZeroCel 1.1.0 → 1.8.0 的 unresolved +204 而配對數不動（2026-11-18 查過，兩版裝起來對最小重現逐筆比過）就是這個形狀：
  **刻意的收緊，不是回歸**（1.2.0 的 Upgrading 有寫，`StyleChainTests.InlineStyleBasedOn…SetsNoColour` 釘住）。
  沒有設定可以宣告「這個主題檔的 Style 是共用的」—— 放在 `Styles/DarkTheme.xaml` 的 Style 就是深色的；
  Style 真的共用（淺色字典只蓋 brush）的專案，出口是把 Style 搬到檔名沒有 dark／light 的字典。
  C#／單一主題模式不建這張表——Kindling 的 `DarkTheme.xaml`
  是 C# 色盤的靜態複本，兩個主題共用。
- **WinUI／UWP 的 ThemeDictionaries（1.4，`PaletteDetector.ThemeDictionarySections`）**：同一個檔裡依 x:Key 分主題，
  不靠檔名。`Dark`（缺就用 `Default`）進深色側、`Light`（缺就用 `Default`）進淺色側，`HighContrast…` 不評；
  ThemeDictionaries 以外的部分照舊依檔名分組。字典檔與 App.xaml 在 `MergedXamlPalette` 拆；畫面檔自己的 ThemeDictionaries
  在 `LocalOverrides` 拆（只在那個畫面看得到）。⚠ 第一版畫面檔不拆，整份一起解、同鍵先出現的贏 —— 深色欄拿到 Default 那一份，
  比值是編的（WinUI Gallery 的 XamlResourcesPage 實跑抓到；那頁深淺剛好互換、比值相同，光看數字看不出錯）。
  只有一個主題定義的區域鍵，另一個主題記讀不懂，不拿另一個主題的值補。`{ThemeResource K}`
  在五個地方跟 Dynamic／StaticResource 並列（ColorResolver、PaletteDetector、StyleIndex、Auditor 的 Style 鍵、IconFonts），
  新增解析資源引用的地方要一起認。⚠ 四個驗證專案都是 WPF，測不到這條；動它要靠 `ThemeDictionaryTests`。
  ⚠ **Avalonia 的鍵可以寫成 `{x:Static ThemeVariant.Dark}`**（2.2，`PaletteDetector.ThemeKey`，可帶前綴）。2.1 只認字串，
  那種寫法兩份都對不上 → 整段被剔除、兩個主題的色票一起消失、整次跑安靜地退成單一主題：最小重現對深色 1.23:1 報 ok、exit 0
  （**假綠燈**）。語料原本的六個 Avalonia 專案 88 個 ThemeDictionaries 檔全是字串鍵，所以一個都測不到 —— 補了
  LittleBigMouse、Everywhere 兩個（`App.axaml`、`Assets/StudioPalette.axaml` 用 x:Static 寫法），配對 0 → 18、0 → 3。
  自訂主題變體（`{x:Static pages:ThemePage.Pink}`）照舊不評，同 HighContrast。
- **WinUI 的框架預設主題色（1.4，`WinUiTheme.cs` + 內嵌的 `WinUiTheme.json`）**：只在專案用到 `{ThemeResource` 時補（WPF 的
  Wpf.Ui 借用同名鍵、值不一定一樣），當最底層 —— 專案定義的鍵、讀不懂而剔除的鍵、區域鍵、MissingRefs 一律優先。
  資料**不是手抄**：`WinUiThemeTests.Regenerate` 拿 microsoft-ui-xaml 的 `Common_themeresources_any.xaml`（先）與
  `generic.xaml`（後）跑工具自己的 `MergedXamlPalette` 產生；重產：sparse checkout 那兩個檔，設
  `XAMLCONTRAST_WINUI_SOURCE`（checkout 目錄）與 `XAMLCONTRAST_WINUI_COMMIT`（完整 SHA）跑那條測試，看 git diff 再 commit。
  沒設變數時這幾條重產測試是**略過**（`[RegenerateFact("…_SOURCE")]`，2.5 起），不是通過 —— 之前它們開頭 `return`、每次都算成通過。
  brush 引用 `SystemAccentColor…` 的鍵放 `runtime`（使用者的強調色，執行期才知道），不給值。高對比不評。
  授權：MIT，`THIRD-PARTY-NOTICES.md` 由 Directory.Build.props 打進套件 —— 換來源或加資料時要一起改。
  WinUI Gallery（2026-11-10，`6de91fe`）實測：配對 49 → 59、unknown-palette-key 172 → 90，原本的 finding 比值與分類都不變。
  剩下的大宗：頁面底色來自視窗（no-ancestor-background；靜態不可知，請使用者設 rootBackground）。
- **三個主題函式庫的內建色票（1.5，`LibraryThemes.cs` + 內嵌的 `WpfUiTheme.json`／`MaterialDesignTheme.json`／`HandyControlTheme.json`）**：跟 WinUI 那條同一個形狀、同一份資料結構
  （`WinUiTheme.Data`、`WinUiTheme.Augment` 共用），差別只在**觸發條件**：只在專案引用 `Wpf.Ui` 時補
  （`ThemeLibraries.DetectInProject`），不是看 `{ThemeResource`。
  ⚠ 野外數字（2026-11-15，都在語料裡）：WPF-UI（Bloxstrap 111 → 37 個查不到的鍵）、MaterialDesign
  （VisualHFT 配對 33 → 83、覆蓋率 17.7% → 44.6%、44 筆真 fail）、HandyControl（MaaAssistantArknights
  配對 80 → 101、查不到的鍵 48 → 13）。
  ⚠ **一個專案可以同時用兩個函式庫**（MAA 就是）：`DetectInProject` 回傳**全部**，而且兩份表同名但值不同的鍵
  一律不補（執行期看合併順序，不知道哪份贏）；只有一份表定義的鍵沒有歧義，照補。
  補色票與覆蓋率提示**讀同一份**（`PaletteDetection.Libraries`）—— 之前各自偵測一次，色盤補了 MaterialDesign
  的 155 個鍵、提示卻說「你用的是 HandyControl」。MaterialDesign 那張表一定要收**舊鍵名**
  （`MaterialDesignPaper`／`MaterialDesignBody`，v5 改名前的寫法）—— VisualHFT 的 50 筆查不到的鍵有 49 筆是它，
  少了那一份整張表對真實 App 幾乎沒作用。
  ⚠ **MahApps 刻意沒有表**：它的主題檔是建置時產生的（`Theme.Template.xaml`／`Theme.Base.Template.xaml`，
  1077 個鍵、112 個 `{{佔位符}}`），repo 裡沒有任何一份帶具體色值的主題檔，值還跟 App 合併了哪個強調色有關 ——
  補它就是猜。`MahAppsHasNoTableOnPurpose` 把這個決定釘住，以免哪天有人「順手補齊」。
  ⚠ 專案自己沒有色盤時，色盤那一行要整句改寫（`LibraryThemes.Note`）：接在後面會印出
  「no palette found …; + 124 brush(es)」這種自相矛盾的句子（v2rayN 實測）。`paletteDegraded` 維持 true。⚠ 兩邊鍵名大量重疊、值不一樣 ——
  絕對不要把 WinUI 的表拿給 WPF-UI 專案用或反過來，`AProjectThatDoesNotUseWpfUiGetsNothing` 釘住這條。
  重產：sparse checkout `src/Wpf.Ui/Resources/Theme/{Dark,Light}.xaml`，設 `XAMLCONTRAST_WPFUI_SOURCE`／
  `XAMLCONTRAST_WPFUI_COMMIT` 跑 `LibraryThemeTests.RegenerateWpfUi`（MaterialDesign、HandyControl 是同一個類別的另兩條，各自的變數名寫在屬性上），看 git diff 再 commit（同 WinUI）。
  高對比的 `HC*.xaml` 不收；強調色來的 27 個鍵進 runtime、不給值。授權 MIT，`THIRD-PARTY-NOTICES.md` 要有。
  ⚠ **補進來的鍵要記進 `PaletteDetection.FrameworkKeys`**：覆蓋率提示會說「你的主題檔有這個鍵」，
  而那個鍵是工具補的時候那句話是假的（Bloxstrap 一個鍵都沒自己定義）。
- **別名與 brush 裡的 Color 鍵（1.4）**：`<StaticResource x:Key ResourceKey>` 收進 `Palette.Aliases`（依主題分側），
  在偵測最後、WinUI 預設色補進來之後才解（`ResolveAliases`，可以串；找不到 → MissingRefs，點名指向的鍵）。
  `CollectAliases` 另外收一次：只放別名、沒有 brush 的字典，合併式色盤會放棄，別名不能跟著丟。畫面的區域別名在 `LocalOverridesOf`。
  brush 裡的 Color 鍵：`ColorResolver` 找不到 brush 鍵時查 `DarkColors`／`LightColors`；⚠ `Auditor.SideView`
  要把 Color 表也收成那一側，不然單一主題視圖會拿到另一個主題的 Color。
- **外部專案回歸現在是腳本**（1.5）：`scripts/verify-corpus.ps1` + `baselines/corpus/`，十三個公開專案釘住 commit、
  逐筆凍結。語料的組成要有意識地維護：五個控制項函式庫 ＋ 四個自己寫主題的 App ＋ WinUI Gallery
  ＋ 四個「從 NuGet 裝主題庫」的 App（NETworkManager 9.4%、QuickLook 1.8%、v2rayN 0%、Bloxstrap 0% 覆蓋率 ——
  這一類原本一個樣本都沒有，而它正是覆蓋率提示與 rootBackground 逃生口的目標族群，1.4.2 的 ThemeMode 提示 bug 就在這條線上）。
- **外部專案回歸（2026-11-10，手動那一輪的紀錄）**：八個公開 WPF 專案（2026-08-10 實查那批）＋ WinUI Gallery，1.3.0 對 1.4 逐筆比對，
  沒有任何既有 finding 消失或改變；新增的 fail 抽查兩筆（MaterialDesign 卡片上的工具列字 1.55:1、wpfui 淺藍底白字 2.63:1）
  都對得上原始碼的色值。做法：sparse clone 只拿 `*.xaml`、新舊兩版各跑 `--json`、逐筆比 findings 與 unresolvedSites。
  ⚠ `verify-baselines.ps1` 只守三個自家專案（第四格 ZeroCel 2026-11-15 移除，專案已不在本機）—— 動到色盤偵測或解析規則時跑 `verify-corpus.ps1`（1.5 起那一輪
  外部比對有腳本了，不必再手動重做）。
- **Application 含子類別**（`PaletteDetector.RootKindOf`）：根元素名稱以 Application 結尾（Prism 的 `PrismApplication`），
  或根元素底下有 `<…Application.Resources>`。只認 `Application` 的話，Prism 的 App.xaml 被當成畫面、全域鍵全變成區域鍵。
- **元素 Opacity 是群組**（`Auditor.Backdrop`／`OpacityGroup`）：WPF 的 Opacity 把整棵子樹畫成一層再疊。
  底畫在變淡的那一層裡時，底跟字一起變淡（白底上 Opacity 0.5 的黑 Border 裡的白字是 3.95:1，不是 5.32）。
  底在群組外面時與 `EffectiveForeground` 逐位相同；變淡的一層底下沒有底 → translucent-uncomposited。
- **多 App 作用域**：外層 App 的子樹要扣掉內層 App 的目錄；不屬於任何 App 的檔案沒有共用區色盤時
  用空色盤，不是退回全域（全域是各 App 合併，等於借用某個 App 的值）。
- **半透明字色疊到底上評分**（`Auditor.EffectiveForeground`，三條路徑同一套）：`#AARRGGBB`、帶 Opacity 的色票、
  只有一個主題半透明的色票都以各自的 alpha（乘上元素 Opacity）合成到已解析的底上。舊設計一律歸 skipped，
  而 skipped 不進覆蓋率分母——Opacity 0.2 的白字疊黑底（1.66:1）整組不在報告裡、覆蓋率照樣 100%。
  完全透明、Opacity 0 才是合法跳過（排在底的判斷前面：看不見的字不管底是什麼都看不見）；底沒解析出來照舊進 unresolved。
  Style 定義處遇到透明／半透明的**底**：有元素以 `Style=` 用到的（`StyleIndex.IsUsedByAnElement`，含 BasedOn 基底）與行內
  Style 交給使用處評、不另外計；使用處評不到的（隱含樣式、只從 code-behind／ItemContainerStyle 套用或沒用到的）記
  unresolved（translucent-uncomposited），不是 skipped——記 skipped 等於整組消失，兩邊都記則同一組算兩次。
- **圖示字型是圖形，不是裝飾**（1.2，`IconFonts.cs`、`Auditor.ApplyIconFont`）：用圖示字型的文字元素 isText = false、門檻固定 3:1
  （WCAG 1.4.11，不跟 config 的 thresholds 走）。⚠ 不要歸成 decorative —— `NeedFor` 對非文字元素給 0（不設門檻），
  1.2:1 的圖示會整個消失。字型順序：本地 > Style（含觸發 Setter）> 繼承；進模板（`*Template`）就重設成不知道。
  後備清單要**每一個**都是圖示字型才算；Binding、找不到的資源、資源裡再引用資源都當文字（往嚴格那邊錯）。
- **元素分類用「後綴比對」不是全名相等**（`Auditor.IsNonTextElement`）：MahApps 的
  `MetroProgressBar` 對不上 `ProgressBar`，進度條填色會被當文字用 4.5 要求。
  兩邊都中時取最長的後綴（名字愈長愈具體）。

### 隱含樣式（1.5，`StyleIndex` 的 `InResources`／`ScopeOf`／`Agree`／`ImplicitRecord` + `Auditor.Walk`）

1.4 之前只補「檔案根元素的背景」一格；1.5 起每個元素的底與字色都查隱含樣式。四個地雷全是實測踩出來的，
**三個來自公開語料（自家四專案一筆都測不到）**：

- **「沒有 x:Key」≠「隱含樣式」**（`InResources`）：行內樣式（`<TextBlock.Style><Style TargetType=…>`）、
  指派給屬性的樣式（`ItemContainerStyle`、`DataGridTextColumn.ElementStyle`、`Setter.Value` 裡的）都沒有 key，
  但它們只管被指派的那一個元素／那一欄。只有**放在資源集合裡**（`<ResourceDictionary>` 底下或 `<X.Resources>` 裡）
  的才是隱含樣式。⚠ 少這一條：MaterialDesign 的 Clock 模板裡時鐘讀數的行內樣式（FontSize 66、
  字色是 `Primary.Foreground`、本來疊在紫色標頭上）被當成全域隱含樣式，整個 repo 的 TextBlock 都被套上
  「66 級的深色字」→ 一口氣 214 筆假 fail。
- **`<Style.Resources>` 是第三種作用範圍**（1.5 後半，`Record.ScopedImplicit`／`Merged.ScopedImplicit`／
  `Auditor._scopedStyles`）：它不是「某個子樹的行號區間」，是「用了這個 Style 的地方」—— 跨檔，所以得由鏈帶著走。
  推進 `_scopedStyles` 的時機是**走子元素之前**（它管內容，不管套了樣式的那個元素自己），查找順序是
  最內層的 scoped → 檔案／全域（WPF 的資源查找方向）。⚠ 這個洞是工具自己的輸出逼出來的：Kindling 照 WPF
  的標準手法（在 AccentBtn 的 Style.Resources 裡把字色蓋回白色）修好之後，工具還是報 fail，逼得那邊得在
  元素上再明寫一次字色 —— **守門員看不懂正確的修法，就是在逼人寫多餘的程式碼**。
- **作用範圍是子樹，不是整個檔**（`ScopeOf`，用行號區間；索引與稽核各自載一份 XDocument，比不了祖先關係）：
  巢狀 `<X.Resources>` 裡的只管那個元素的子樹，最內層優先（`ImplicitRecord` 取最窄的範圍）。
  ⚠ 少這一條：QuillNest 標籤膠囊模板深處 `ContentPresenter.Resources` 裡的隱含 TextBlock 樣式（白字，
  底是 `{Binding ColorHex}`）套到同一個檔案裡毫不相干的工具列文字上 → 三筆「白字配白卡片」的假 fail。
  **字典檔也要套這條**（PopupBox 模板裡的那個 Button 隱含樣式）。
- **多個互相競爭的全域隱含樣式 = 不知道**（`Agree`）：同一個型別有好幾個全域隱含樣式時（MaterialDesign 的
  Button 就有兩份 Defaults ＋ ToolBar ＋ Snackbar…），執行期看的是合併字典的順序 —— 靜態不可知，所以
  候選內容不一致就不套用，**不是挑第一個**。深／淺兩份主題字典各宣告一個寫法相同的（`Foreground="{DynamicResource Fg0}"`）
  不算歧義：色票鍵本身會依主題解析。
- **帶模板的隱含樣式，底不是它自己給的就不評**（`Auditor` 裡 `implicitChain is { HasTemplate: true }` 那一段）：
  這種控制項的字畫在模板裡某一層上，那一層靜態看不到。⚠ 少這一條：HandyControl 的
  `<hc:Shield Color="#1182c3"/>` 白字其實在藍色徽章上，配祖先的白底報出 1:1 的假 fail。
  底由隱含樣式自己給（含 `Background="Transparent"` 穿透到祖先）時照評 —— MaterialDesign 的扁平按鈕就是那條路。
- **`{TemplateBinding Background}` 不是「一個看不懂的顏色」**：它的意思是「控制項自己的 Background」，
  沒設就是實質上沒有底 → 往祖先穿透。⚠ 當成未解析的話，ScreenToGif 的 Editor.xaml 有 163 處原本評得出來的
  配對變成 unresolved —— 看起來「更誠實」，實際上是把算得出來的答案丟掉。
- **1.6 起走 `GradeChain` 的逐狀態路徑**（觸發態也評得到），代價就是上面那條預言的：`element` 從 `TextBlock`
  變成 `TextBlock⊕Style[implicit TextBlock]/base`，`Baseline.KeyVersion` 1 → 2。
  ⚠ **只有 `Auditor.AffectsColour` 為真的隱含樣式走這條**：只設 Margin／FontSize 的不走，否則每一筆 finding
  的 `element` 都掛上 ⊕Style[implicit …]，白白動掉一批鍵（而且那個標籤沒有任何資訊）。
  ⚠ 兩個主題各解析到不同的隱含樣式時各評一側（`implicitSame`，@dark／@light）；**只有一側有**的時候兩側都不走
  鏈路徑 —— 「這個主題沒有隱含樣式」＝控制項預設值，本工具不模擬，拿另一側的字色填就是編造。
- 定義處與使用處**不能同時記**：隱含樣式的基礎 Setter 現在在使用處評得到，所以 `WalkStyles` 的
  translucent-uncomposited 那一段多一個條件 `_styles.AppliesToSomeElement(ttName)` —— 專案裡真的有那個型別的元素
  才算「使用處評得到」；一個都沒有的話執行期套不到它，那一組不存在，照舊記 unresolved。

### 字串內容的字色由隱含樣式決定（1.10／1.11，`StyleIndex` 的 `ContentTextType`／`ContentTextStyle`／`AppImplicitChain`／`ResolveAppScope` + `Auditor.StringContentForeground`）

外部回報（2026-11-25，ZeroCel 前端用 1.8.3 整理）：工具說 757 組全過，真 App 裡淺色主題的紫色主要鈕是
黑字疊紫底 2.66。原因不是算錯 —— 是工具拿一個**畫不上去的顏色**在評分。

`Content` 是字串時 ContentPresenter 自己產生一顆 TextBlock 來畫它，而套得到那顆 TextBlock 的隱含樣式，
它的 `Foreground` Setter 是「設在元素上」的值，**贏過從宿主繼承來的**。所以 Style（或它的觸發器）上
宣告的 `Foreground="White"` 在畫面上完全沒有作用。Kindling 的 `DarkTheme.xaml` 自己在 `AccentBtn` 上方
用 7 行註解寫了這條規則 —— 而同一個檔的 `DarkBtn` 按下態就踩在上面（13 筆真 fail，1.9 全報 ok）。

- **`Application` 作用域才算，不是「全域」**（`ResolveAppScope`）。模板產生的元素查隱含樣式時**跳過視覺樹**，
  所以同一份 `<Style TargetType="TextBlock">` 放在 `Window.Resources` 對按鈕的文字沒有作用。
  作用域是追 App.xaml 的 `MergedDictionaries` 算出來的（相對路徑、`/Asm;component/…`、`pack://application:,,,`，
  遞移；先照「相對於引用它的那個檔」解，再退回尾段比對）。
  ⚠ 這個分別是必要的，不是潔癖：`_implicitGlobal` 收的是「根元素是 ResourceDictionary 或 Application 的檔、
  而且整個檔的範圍」—— 裡面混著只被某個 Window 合併的字典。拿它當 App 層會對那種專案換掉一個其實沒被換掉的字色。
  追不到的（C# 在執行期 `MergedDictionaries.Add` 的主題字典）維持 1.9 的答案 —— 盲區留著，不拿猜的去填。
  ⚠ 這也是為什麼 17 個公開專案**一列都沒變**：五個控制項函式庫根本沒有 App.xaml，而語料裡的 App 沒有
  「App 合併的隱含文字樣式 ＋ 用在看得見的模板的字串內容上」這個組合。**不要因為語料沒變就以為這條路是死碼**
  （1.8 的教訓）：repro 與 Kindling 的 14 筆證明它跑得到，`StringContentTests` 釘住。
- **`RecognizesAccessKey="True"` 的 ContentPresenter 產生 `AccessText`、不是 `TextBlock`**（`GeneratedTextType`）。
  隱含 `TextBlock` 樣式對它沒有作用，隱含 `AccessText` 樣式才有。語料 259 處這樣寫 ——
  不分這一刀就會對整批按鈕換掉一個沒被換掉的字色。
- **`fgSrc` 刻意不動，只換值**（`Auditor` 兩個評分處）。`fgSrc` 管的是 `SameSource`：字與底同源的那一組由
  定義處（`WalkStyles`）評、使用處讓掉。換了來源那一組會在兩邊各算一次；維持原樣則**配對數與歸屬完全不動**，
  動的只有 `fg` 的值（這也是 `KeyVersion` 維持 2 的理由）。
- **定義處不猜「內容八成是字串」，去問索引**（`_stringContentKeys`／`_stringContentTypes`／`HasStringContentUser`）：
  有元素以這個 Style（或這個型別的隱含樣式）畫字面字串才換。`BasedOn` 的閉包要跟著走（行內 Style 的基底也在畫它）。
- **看得懂正確的修法**：`ContentPresenter` 自己的 `Resources`（ZeroCel 的修法）與 `<Style.Resources>`
  （Kindling 的修法，WPF 的標準答案）離那顆 TextBlock 更近，所以贏。
  ⚠ 少了這一條，工具會對著**已經修好**的程式碼報 fail —— 1.5 的 Kindling 教訓：守門員看不懂正確的修法，
  就是在逼人寫多餘的程式碼。
- **只有字面字串才換值**（`StyleIndex.HasStringContent`：`Content`／`Header` 屬性、文字節點、屬性元素寫法）。
  `Content="{Binding Label}"` 執行期多半也是字串，但靜態分不出「字串」與「一整棵子樹」——
  猜錯的方向是**把元素寫的字色蓋掉**，那會編造。1.10 這一格維持 1.9 的答案（宿主宣告的字色），
  1.11 起改記 `bound-content`（見下一條）—— 兩邊都不猜，但「拿畫不上去的字色回報過關」比「不知道」更糟。
- **那條鏈自己的觸發器也會設字色 ⇒ 不評分**（1.11，`content-style-trigger`）：哪個狀態在執行期成立靜態
  不可知（條件多半是 Binding）。⚠ 這是「看得懂正確的修法」的另一半：ZeroCel 照 1.10 的建議修好（`DataTrigger`
  把字色翻成白色、畫出來 6.93），而只讀觸發**前**那個 Setter 的話，工具對**已經修好**的程式碼照舊報同樣 8 筆
  fail。⚠ **停用態不算**（`st.Disabled`）：那是 WCAG 1.4.3 豁免的狀態，基礎狀態的字色照舊是正常狀態的答案。
- **內容是 markup extension ⇒ 不評分**（1.11，`bound-content`、`StyleIndex.MarkupContent`）：
  `{Binding}`／`{x:Static res:Strings.Go}`／`{DynamicResource K}`。1.10 這一格維持「宿主宣告的字色」，
  而那正是畫不上去的那一個 —— **謊報健康**：多語言專案每一句話都是 `{x:Static res:Strings.…}`，
  ZeroCel 11-19 把字搬進資源檔之後，同一種病 1.10 只抓到少數寫死在標記裡的。
  ⚠ 往「字串」猜會往另一邊錯（蓋掉元素真的宣告的字色），所以兩邊都不猜。
  ⚠ **只在字色真的會被換掉時記**（`content.Fg != fgV`）：隱含樣式的字色跟宿主一樣時沒有不確定，照舊評分 ——
  少這一條，每一個 `Content="{Binding}"` 都會變成雜訊。
  ⚠ **記在 SameSource／停用態之後**（元素端）、停用態之後（定義處）：排在前面的話，讓給定義處的那些與
  停用態會在兩邊各記一次。
  ⚠ 定義處（`WalkStyles`）用 `_markupContentKeys`／`_markupContentTypes` 問索引，而且**只在沒有任何字面字串
  使用處時**才算：有字面字串的話那個答案是確定的（換值），定義處一筆報不出兩種答案。
- **宿主自己宣告 `ContentTemplate` ⇒ 整條規則不適用**（1.11，`StyleIndex.HasContentTemplate`）：
  內容由那份 DataTemplate 畫，ContentPresenter 不產生 TextBlock。⚠ 這一格 1.10 漏了，所以
  `<Button ContentTemplate="…" Content="literal"/>` 的字色會被換成一個沒換掉的值。索引（兩張表）與
  元素端、定義處三處都要判（`ContentTemplateProps` 也查 `chain.Props`：Style 的 Setter 設的也算）。
- **只在看得到那個機制時動手**：`chain.ContentTextType` 非 null（這個 Style 自己的模板裡真的有放內容的位置）。
  框架的預設模板、元素自己帶的模板都不算。⚠ 不要拿 `TemplateLayers` 當條件 —— 那一格只收「模板裡找得到
  畫底的祖先」的位置，而「整份模板只有一個 ContentPresenter、底靠宿主的 Setter 給」（透明按鈕）時它是空的。

### 字色是繼承來的（1.10，`UnresolvedReason.InheritedForeground` + `Auditor.IsLeafText`／`NoForegroundAnywhere`）

同一份回報的第二種：ToggleButton 模板裡的 TextBlock 自帶一個只設 `Text` 的 Style ⇒ 隱含樣式不套、自己沒寫
字色 ⇒ 繼承沒套樣式的切換鈕的系統預設（近黑），深色主題下 1.21:1。1.9 之前這一組**靜默消失**：
0 配對、0 unresolved、覆蓋率照樣 100% —— 正是這個工具存在的理由那一類失敗。

- **不拿黑色去填。** `SystemColors.ControlText` 只在「上面沒有任何一層給字色」而且「沒有函式庫提供那個控制項的
  預設樣式」時才是對的，而這兩件事分不出來 —— `ThemeLibraries.DetectInProject` 只認 Wpf.Ui／MaterialDesign／
  HandyControl，**MahApps 刻意沒有表**，所以 MahApps 專案（語料的 NETworkManager）會被填成黑字 → 假 fail。
  要評得出來得有繼承模型（ROADMAP），1.10 做的是「至少點名」。
- **只收「有自己的 Style」的文字元素**（`chain` 或 `chainLight` 非 null，而且整條鏈連觸發器都沒設 Foreground）。
  元素**沒有** Style 時隱含樣式還有機會給字色；「連隱含樣式也沒有」是另一個量級（語料 7351 處），同樣要繼承模型。
- **只收「Foreground 就是它自己的文字」的元素**（`LeafTextEls`，後綴比對）：Button／CheckBox 不算 ——
  它們的 Foreground 是給內容繼承的，而內容自己會被走到（收了就是同一段文字算兩次）。
- **點名「元素 ⊕ 那個樣式」**（`TextBlock⊕Style[inline]`）：要去修的是那個樣式。unresolved 的鍵是
  `file|reason|value`，所以一個檔裡不同的樣式是不同的鍵。⚠ 改這個寫法要遞增 `Baseline.KeyVersion`。
- **量出來的代價（2026-11-25）**：17 個公開專案 +1436 筆、14/17 有變，**0 筆 finding 變動**；
  QuillNest +12、Kindling +1。覆蓋率跟著掉（GeekDesk 9.1% → 4.7% 最多），所以本來貼著 `--min-coverage`
  的專案可能變 exit 3。⚠ 這跟 VSM 那三次被否決的量測**不是同一件事**：VSM 的理由是「那些位置本來就在
  `stateColors` 裡誠實列著，換成更吵的信號不是改進」，而這 1436 處**本來什麼都沒有**。
  形狀在語料裡也不是孤例：QuickLook 的 `ViewerPanel.xaml:202` 跟回報的寫法一字不差。

### 模板裡哪一層畫底（1.6，`StyleIndex.ContentLayers`／`TemplateLayer` + `Auditor.TemplateChoices`／`TemplateLayerValue`）

1.5 只看模板根（`TemplateRootBg`），根沒設底就讓字配**祖先**。1.6 把「模板裡放宿主內容的位置」找出來，
對著它在模板裡最近一層畫底的祖先評。五個地雷全是語料量出來的：

- **這一步排在「宿主自己的 Background」之後**，不能往前挪。模板分層是推論，元素寫的 `Background` 是事實。
  ⚠ 實測（MaterialDesign 的 MenusAndToolBars）：挪到前面的話，
  `<MenuItem Background="{DynamicResource SecondaryHueMidBrush}">` 的字被配到**外層選單**的 Primary 底上 ——
  元素明寫的值被「模板某層是透明的」這個推論蓋掉。
- **只收「在模板裡找得到畫底的祖先」的位置**，找不到的不收（所以這一格是純加法）。
  ⚠ MaterialDesign 的按鈕模板把底畫在 `<Border Background="{TemplateBinding Background}"/>`，而它是內容
  （`wpf:Ripple`）的**兄弟**不是祖先。當成「模板裡沒有底 → 穿透到祖先」的話，宿主的 Background Setter
  整個被跳過，**43 筆逐筆驗過的 finding 一起消失**（含 1.4 驗過的工具列字 1.55、扁平鈕 2.63）。
  模板裡的兄弟背板是另一塊盲區（規則 17 只管標記樹），不在 1.6 的範圍。
- **`IsHostContentHolder` 要逐字比 `{TemplateBinding Content}`／`{TemplateBinding Text}`**。放寬成「任何
  `{TemplateBinding …}`」的話，Shield 模板裡 `Text="{TemplateBinding Subject}"` 那顆 TextBlock 會被當成
  放內容的**主要**位置，標記裡的子元素就被配到 `#555` 而不是 ContentPresenter 那一層。
- **`{TemplateBinding P}` 回宿主身上解**（`TemplateLayerValue`）：`Background` 查不到 = 宿主沒設底 → 穿透到
  祖先（1.5 那條規則，ScreenToGif 的 163 組靠它）；**其他屬性**查不到 = 控制項自己的預設值（函式庫寫在 C#
  metadata 裡）→ `template-painted`，不是退回祖先。
- **元素自己換掉 `Template`**（`Auditor.HasOwnTemplate`）→ Style 那份模板的 `ControlTemplate.Triggers` 與分層
  在執行期都不存在。`MergeChain` 對 `BasedOn` 早就有這條，元素端 1.6 才補。⚠ 實測（Kindling）：
  `<Button Background="Transparent">` 自帶一份只有 ContentPresenter 的模板，卻被套上 `DarkBtn` 模板裡
  IsPressed 的白字，底又因為本地 Transparent 穿透到視窗 —— 兩筆假 fail，而且讓維護者自己的專案變紅。

### 元素自己那份模板也會畫底（1.13，`StyleIndex.OwnTemplateLayers`）

`HasOwnTemplate` 為真時，Style 那份模板的分層與 `ControlTemplate.Triggers` 在執行期不存在 ——
這一條（1.6 加的）是對的。但接下來**什麼都不查就穿透到祖先**，於是元素自己寫在標記裡那份模板
畫的底整個被忽略。`prototype/ContrastOracle` 第一次跑就抓到，而且實證得出**假綠燈**：
黑底祖先 ＋ `<Button.Template>` 裡 `Background="#FFFFFF"` 的 Border ＋ 白字 → 畫面上是白字疊白底
（1:1，看不見），工具拿祖先的黑底算出 21:1、報 `ok`、`exit 0`。野外同形狀：Flow Launcher 的
`HotkeyControl.xaml`。

- **兩條路都要改，而且要給同一個答案**（樹走訪的 `BackgroundOf` 與 `GradeChain` 各寫一次優先序）。
  漂開的話，同一段模板寫在有 Style 的元素上與沒有 Style 的元素上會解出不同的底，
  而且**不會有任何既有測試會紅**。
- ⚠ **模板裡沒有一層畫底時照舊回空清單、照舊穿透到祖先**，所以這一格是**純加法**。
  那種形狀是對的（ScreenToGif 的 `Editor.xaml` 有 163 組配對靠它）。
- ⚠ **宿主的內容自己畫底時這一層不算**（`ContentPaintsItsOwnBackdrop`）。Flow Launcher 的那顆
  Button 內容是 `ItemsControl`，每一項的 `DataTemplate` 是
  `<Border Background="{DynamicResource AccentButtonBackground}"><TextBlock/></Border>` ——
  字落在那顆 Border 上，不是模板的 `ButtonBackgroundColor` 上。少了這道門，工具報一筆 1.37／1.10
  的 `fail`，而那個組合**螢幕上不存在**：**假紅燈，憲法唯一不容忍的方向**。而且工具自己同一份報告
  就記著 `unknown-palette-key AccentButtonBackground` —— 真正那一層它承認查不到，所以這裡要維持
  「不知道」，不是換一個查得到的層硬算。判定往嚴格那邊錯：看不懂的寫法一律算「有畫」。
- ⚠ **23 個語料專案與 3 份本機快照逐筆一致**（narrowing 之前 Flow Launcher 多一筆，就是上面那筆
  假紅燈）。**不要把這個「一致」讀成這條路是死碼** —— 那正是 1.8 的訊號。oracle 與四條新測試跑得到它，
  而且兩半各自變異過（分層永遠回空 → 兩條路的測試各紅一條；拿掉那道門 → 守門那條紅）。
- ⚠ **`Template="{StaticResource K}"` 那一種也做了（1.13 後半，`StyleIndex.KeyedTemplateLayers`）**。
  那份模板不在這個元素的標記裡，所以多了一張「`x:Key` → `ControlTemplate`」的索引
  （`_keyedTemplatesByFile`／`_keyedTemplatesGlobal`，作用域跟具名 Style 同一套：同檔優先、
  全域只收字典最外層／App.Resources）。行內那一份與具名那一份**共用** `RepaintedIn` 與
  `ContentPaintsItsOwnBackdrop`（各寫一次的話，同一段模板寫在標記裡與放進字典裡會得到不同的答案）。
  - ⚠ **工作清單原本記的「語料 477 處」是錯的，而且錯得很有方向**：那是寬鬆數法，把
    `ContentTemplate`（190）、`ItemTemplate`（110）與另外十幾種 `*Template=` 一起數進去了 ——
    而那幾格 `HasOwnTemplate` 本來就刻意不算（換的是資料的呈現，不是控制項的視覺）。
    2026-12-15 實測 23 個語料專案：**121 處**，行內 99 處，兩種差不多，不是「多五倍」。
  - **候選不一致、或整個查不到定義 → 回空清單＝維持 1.6 起穿透到祖先的答案，不挑一個。**
    同 `Agree` 對互相競爭的全域隱含樣式的處理（退回「沒有隱含樣式」那個模型）。語料裡
    41 處是多處定義，但那是 HandyControl 把同一份模板複製進 `Theme.xaml` 聚合檔與 Net_40 副本，
    **逐字相同所以實際上一致、照樣套得上**；3 處查不到（在函式庫裡）。
  - ⚠ **沒有依主題分側，而這是量出來的**：47 個查得到定義的鍵**一個都沒有**定義在檔名帶
    dark／light 的檔案裡。真的出現的話候選不一致、走上面那條。那一層的顏色本來就是
    `{DynamicResource X}`，依主題解析在下游。
  - ⚠ **23 個語料專案與 3 份本機快照「逐筆一致」—— 一筆都沒動，而這次有把原因查出來。**
    不要讀成死碼（1.8 的訊號），也不要讀成「做白工」：120 個引用處裡 **104 個是自閉合、
    沒有任何字面內容**（Thumb、ScrollViewer、內容綁 Binding 的 ToggleButton 那種，根本沒有字要評），
    剩下 16 處的模板不是一層底都沒畫，就是畫 `{TemplateBinding Background}`／`Transparent` ——
    而那兩種的意思正是「宿主自己沒設底 → 穿透到祖先」，答案跟改之前一樣。
    **路徑真的被跑到是另外證明的**：oracle 的 `keyed-template` 拿真的 WPF 視窗對過
    （把這條路變異回 1.13 前半 → `WRONG 1`），六條新測試裡三條在同一個變異下紅。
- **模板那一層被內容擋掉時，宿主那一格記 `template-painted`，不穿透到祖先**（2.3，
  `StyleIndex.OwnTemplateHiddenByContent` + `BackgroundOf` 的 `ownHidden`）。上面那道門擋掉模板那一層是對的，
  但擋掉之後原本**穿透到祖先** —— 而祖先那一層執行期被模板整個蓋住，拿它算出來的是一個很篤定、
  螢幕上不存在的比值（1.13 之前就有的行為）。真正的底是「模板那一層，或內容自己那一層，看字落在哪」，
  靜態分不出來，所以記不知道，不是挑一層。
  - ⚠ **只在模板真的有一層畫在內容底下時才這樣**：模板什麼都沒畫的話，內容底下本來就是祖先，照舊穿透
    （ScreenToGif 的 163 組，`AnOwnTemplateThatPaintsNothingStillFallsThroughToTheAncestor`）。
  - ⚠ **只動宿主那一格**：內容那棵子樹照樣走到自己的底（樹走訪在那顆 Border 上更新），
    `TextInsideContentThatPaintsAReadableBackdropIsStillGraded` 守著。
  - ⚠ **`GradeChain` 那條路刻意沒有對應的分支**：那裡落空之後退回樹走訪算好的底，而那一處已經是記號。
    第一版兩邊各寫一個，變異拿掉 `GradeChain` 那個之後整套測試照樣綠 —— 一條跑不出差別的死碼（1.8 的教訓），
    所以拿掉了。有 Style 的宿主由 `AHiddenOwnTemplateLayerIsUnknownOnTheStylePathToo` 守結果。
  - 量出來的代價：25 個語料專案只動一筆 —— Flow Launcher `HotkeyControl.xaml:8` 的原因從
    `no-ancestor-background` 換成 `template-painted`（它的祖先剛好沒底，所以之前就已經是不知道，只是原因講錯）。
    3 份本機快照逐筆一致。⚠ **不要讀成死碼**：三條測試在拿掉 `BackgroundOf` 那個分支時都紅。
  - ⚠ **Style 那份模板（`ch.TemplateLayers`、隱含樣式的 `im.TemplateLayers`、`GradeChain` 的 `stLayers`）
    刻意不套這道門 —— 量過了，套了是假綠燈**（2026-12-23）。做法：三個地方在「內容自己畫底」時改回傳記號，
    跑 25 個語料專案。
    - **ScreenToGif 少 28 組配對、其中 14 筆是真 fail**（`Editor.xaml` 的 `AwareTabItem`）。標記裡那個畫
      `Level2` 的 `Grid` 是**分頁本身**（TabControl 畫在內容區），TabItem 模板的 `ContentPresenter` 寫的是
      `ContentSource="Header"` —— 標題文字確實疊在模板那一層上，那 14 筆是對的。
    - **Playnite 22 筆**從 `unknown-palette-key WindowBackgourndBrush` 換成 `template-painted`：
      前者點名的是 Playnite 自己的**真打字錯誤**，換掉等於把有資訊的點名蓋成沒資訊的。
    - wpfui 46 筆只是原因換名字（`translucent-uncomposited` → `template-painted`），沒有配對變動。
    - 唯一變得比較對的是 Flow Launcher `SettingsPanePluginStore.xaml` 的 5 筆 ok —— 但那幾段字在
      `ui:FlyoutService.Flyout` 裡（彈出層，跟按鈕的底本來就無關），是別的盲區碰巧被蓋到，不是這道門的功勞。
  - ⚠ **那次量測順便證明這道門自己有一個洞：它只看標記裡的內容，不看模板放的是 `Content` 還是 `Header`。**
    `HeaderedContentControl`（TabItem、Expander、GroupBox…）的模板若用 `ContentSource="Header"`，
    標記裡的子元素根本不在那個位置上。元素自己帶模板的那條路（1.13 的門、2.3 的 `ownHidden`）
    也吃同一個判斷，所以「自帶 TabItem 模板 ＋ 分頁內容畫底」會把**標題**那一格誤判成被擋住 ——
    2.3 起記不知道（之前穿透到祖先，一樣是錯的，方向是編造）。25 個語料專案 **0 處**。
  - **2.4 修了**（`TemplateLayer.Shows` + `StyleIndex.ShownProp`）：每一層記下放內容的那一格放的是宿主的
    哪個屬性（`ContentPresenter` 照 `ContentSource`，預設 Content；寫了 `Content="{TemplateBinding X}"` 就是 X；
    其餘寫法記 `?`）。**每一層都確定只放 Header** 時，那道門只看 `.Header` 屬性元素，標記裡的子元素與
    `.Content` 不看。
    - ⚠ **只有「全部都是 Header」才收窄**：有一格放 Content、或看不出放什麼（Binding、沒綁宿主的
      `ContentControl`、只靠字色接宿主的文字元素與圖形），照舊全部都看。收窄錯了是**假綠燈**那一邊
      （拿模板那一層算出一個篤定的比值，而字其實在內容自己的底上）。
    - ⚠ **同一層被兩個位置共用時 `Shows` 要合併**（`ContentLayers` 的 `byBg` 那一支）：TabItem／Expander
      常把 Header 與 Content 放在同一個 Border 裡，只記第一個的話那一層看起來「只放 Header」。
    - ⚠ **具名模板的候選比對（`KeyedTemplateLayers` 的 `Shape`）也比 `Shows`**：兩份定義只差放 Header 還是
      Content 時算不一致、不挑一份 —— 挑了只放 Header 的那份，門會照它收窄，而執行期贏的可能是另一份。
    - 量出來的代價：25 個語料專案與 3 份本機快照逐筆一致（語料本來就 0 處）。⚠ **不要讀成死碼**：
      四個變異各自驗過（門不收窄 → 3 條紅、不讀 `ContentSource` → 2 條、候選比對不看 `Shows` → 1 條、
      合併層不收 `Shows` → 1 條）。
### 觸發態不能拿「已經被蓋掉的底」去評（1.6，`StyleIndex.State.UnknownLayer`）

逐狀態路徑一直有一個會編造數值的洞：**觸發器把模板內部那一層重畫了，而那個 Setter 被丟掉**
（規則 13 只收模板根），於是那個狀態照舊用基礎狀態的底評分。1.5 之前只有具名 Style 走這條路所以零星；
1.6 隱含樣式也走之後一口氣爆出 100 筆假 fail。現在三種情形記 `template-painted`：

- `TargetName` 指向模板內部、而且畫的是 `Background`／`Fill`／`OpacityMask`（`PaintsLayer`）。
  ⚠ **刻意不收 `BorderBrush`／`Stroke`**：框線畫在邊上、不是字底下那一面，收了的話 MahApps 的 TextBox
  一進焦點態就整組不評，而那一組的底其實算得出來。
- 整個換掉 `Template` 的觸發 Setter（ScreenToGif 的 `ExtendedMenuItem` 用 `Role` 換三份模板，72 筆假 fail）。
- ⚠ **只在「這個狀態自己沒給底」時才記**。狀態自己設了 `Background` 就照評：那個值至少是這個狀態的。
  不分這一刀的話 ScreenToGif 連同 76 筆算得出來的 ok 一起被丟掉。
- **巢狀 Style 裡的觸發器整個不收**（`otherStyle`）：`ItemContainerStyle`、`DataGridTextColumn.ElementStyle`、
  `<Style.Resources>` 裡的那些是**別的元素**的狀態。⚠ ScreenToGif 的 `ListView` 本來被套上 `ListViewItem`
  的 hover／選取底色，報出 ListView 根本沒有的配對。那些 Style 自己會被 `WalkStyles` 走到，不是靜默丟掉。
- **`IsDisabledTrigger` 的值比對不分大小寫**（1.6）：XAML 的布林轉換器收 `"false"` 也收 `"False"`，
  舊版逐字比 `"False"` → 寫小寫的停用態被當成普通狀態評分，報出 WCAG 1.4.3 明文豁免的灰字
  （ScreenToGif 2.14:1、MaterialDesign 16 處）。**這條同時修掉具名 Style 的同一個毛病。**

### 轉換器的固定顏色（1.2，`ConverterIndex.cs`、config 的 `converters.constantBrushes`，預設關）

- **預設關是凍結規則，不是保守**：讀 `*.cs` 找轉換器是擴大稽核範圍（第 9 面），改成預設開要等 2.0。關的時候 `_converters` 是 null，
  `ResolveColour` 等於 `ColorResolver.Resolve`，行為與 1.1 完全相同（測試釘住）。
- **不猜**：`Convert` 的每一條回傳路徑都要是固定 Brush 字面值；任何一條不是，整個轉換器照舊 bound-or-gradient。條件不評估 ——
  每個候選各評一次（一個狀態一組，跟觸發態一樣）。C# 是文字分析（`Mask` 先遮掉註解與字串內容），看不懂的寫法一律「不是固定的」。
- **候選色怎麼評**：`Resolved` 照舊是 Other，另外帶 `Candidates` 與畫上去時底下那一層（`PaintedOver`／`PaintedInGroup`）。
  評分處（`BackdropVariants`）在底的結構裡找它，把每個候選畫回那一層再 `Screen` —— 半透明、Transparent、Opacity 群組、兩個主題都走原本的算法。
  會丟資訊的地方拿掉候選（`Lost`）：半透明的東西疊在它上面（`PaintOver` 只留下看不懂的那一層）、兩個主題的底不同（`BothThemes`）。
- **字與底都來自轉換器 → 不展開**：全部組合裡有執行期不存在的（同一個 Binding 的 on 字配 off 底），報出來就是編造。
  字色的候選只在底是「一個解得出來的不透明顏色」時展開，否則照舊記字色看不懂（一筆，不是每個候選一筆）。
- 鍵：底／字寫成 `資源鍵→欄位名`（`ActiveBrush→On`），欄位名而不是色碼 —— C# 裡調暗顏色，鍵不變、worst 抓得到惡化。
- `summary.converterPairs`（含在 pairs 裡）讓「覆蓋率變高」說得出是哪裡來的。

### 非文字對比（1.4，WCAG 1.4.11，config 的 `nonText.uiComponents`，預設關）

- **預設關是凍結規則**：多評一類配對是擴大稽核範圍（第 9 面），改預設要等 2.0。關的時候 `GradeUiComponent` 根本不呼叫，
  四個驗證專案與八個公開專案的文字 finding 一筆都不動（2026-11-10 實跑：開與關的文字 finding 完全相同）。
- **只動新路徑，不動文字路徑**：StyleIndex 新加的 `TemplateRootBorder`、`FocusStroke`、`State.Nested`、`GetImplicitChain` 只給這個檢查用。
  已知文字路徑也有同樣的毛病（觸發器從整個 Style 的所有後代收，含 `ItemContainerStyle` 與巢狀模板；`tmplEl` 可能是巢狀 Style 的模板），
  但改它會動到既有計數 —— 要修就當成獨立的稽核語意改進（minor + Upgrading）。
- **實跑抓到、已修的三個形狀**（別改回去）：(1) CelFlow 的 ComboBox「選取態」其實是下拉項目（`ItemContainerStyle`）的觸發器 → `State.Nested` 不評；
  (2) wpfui 的 RadioButton 把 `Background` 設成強調色、模板只拿它畫圓點，根是 `Transparent` → 模板根寫死的顏色勝過 Setter；
  (3) 焦點框 `Margin` 是負的（畫在控制項外面）→ 對著周圍的底，不是控制項的底。
- **不評 hover／pressed**：WCAG 1.4.11 的 Understanding 不要求這兩個狀態看得出來。條件名去掉型別前綴再比（`UIElement.IsMouseOver`）。
- 範圍外（README 有寫）：按鈕、三樣顏色都沒寫的控制項（系統主題）、WinUI 的 VisualStateManager。

### 誰畫在這段內容底下（1.6 後半，`StyleIndex.BackdropChain`／`Panels` + `State.LayerPaints`）

上一節那兩格只往**祖先**找，而觸發器重畫模板內部那一層時整個狀態不評。
這一節把兩件事併成一條鏈：由內而外列出「畫在這個內容位置底下」的那些層，到第一個真的畫了底的為止。
兩條盲區共用這一個機制，所以一起做（ROADMAP 上的最後兩條）。

- **疊層判定只有一份（`Panels`）**：哪些容器會疊（Grid 同格子／Canvas／自訂 `*Panel` 判 Unknown）、
  `Grid` 的格子、撐不撐滿那一格、`Rectangle` 讀 `Fill`、`Styleish` 不是視覺樹 —— 標記樹的規則 17
  與模板裡這條路共用。⚠ **不要為了方便在 StyleIndex 裡再抄一份**：漂開的話同一段 XAML 寫在畫面裡
  與寫在模板裡會得到不同的答案，而且沒有任何測試會紅。`StyleIndex.Build` 為此收 `ToolConfig`
  （config 宣告的 `layout` 在模板裡也要生效）。
- **順序是「兄弟先、容器的底後」**：容器的 `Background` 畫在它所有子元素的下面。反過來的話
  兄弟背板永遠拿不到。排在內容**後面**的兄弟不收 —— 那是蓋在字上面。
- **`Bg` 可以是 null**：那是「這一疊上沒有人畫底」（穿透到祖先）。宣告曾經是非 null、註解卻寫
  「null = 沒有一層畫底」，現在對上了。
- **名字只收「真的會被重畫」的**（`CreateRecord` 先掃一遍 `repainted`）：沒有任何觸發器碰模板內部的
  Style（絕大多數）`Name`／`Above` 一律 null，那條路就是單純的分層、鍵與數字不受影響。
  這一條是刻意的風險控制。
- **重畫的層與原本那一層的關係要分清**：重畫的在原本那一層**上面**（`Above`）→ 半透明要疊在原本那一層上；
  重畫的就是那一層本身（`Name`）→ 底下是什麼由鏈外決定（祖先）。⚠ 實測 ScreenToGif 的 `AwareTabItem`：
  `ContentBorder` 的底是 `{TemplateBinding Background}`（宿主沒設 → 透明）、模板根 `Panel` 是 `Transparent`，
  所以 `#90FFFFFF` 正確地疊到視窗的 Level3 上，8.23/20.29。
- **不透明的重畫層不需要底下那一層**：`Paint` 遇到不透明的顏色會忽略底，所以底下讀不懂也不影響。
  少這一條會讓「底是 Binding、重畫是純色」整組變成 unresolved（本機測試抓到）。
- ⚠ **`TemplateChoices` 的條件是 `st.UnknownLayer`，不是「LayerPaints 有東西」**：`OpacityMask`、
  整個換掉 `Template`、另一份模板畫的那三種都讓那一層不可知，而它們不會留下可查的底。用後者當條件的話
  那三種會拿基礎狀態的底評分 —— 正好是 1.6 修掉的那個編造（本機測試抓到）。
- ⚠ **重畫那一層的 `Src` 要留 `"tmpl"`**，不能用那個 Setter 的 Style Id：定義處（`WalkStyles`）看不到模板
  內部那一層，掛上 Style Id 會讓同源判定把整組讓給定義處，而定義處也不評 —— 那一組在哪裡都消失
  （本機測試抓到）。規則 13 的「TargetName=模板根」不一樣，它等同設在宿主上，定義處真的評得到。
- **重畫的目標一個內容位置都沾不到 → 不要丟掉整組**（1.8，`StyleIndex.ContentChainNames`／`State.LayerTouched`／
  `State.UnknownBeyondLayers` + `Auditor` 的 `repaintOffContent`）：1.6 的「這個狀態重畫了看不到的那一層 → 整組不評」
  切得太寬。wpfui 的 CheckBox 勾選態重畫 `ControlBorderIconPresenter`（`BulletDecorator.Bullet` 裡那顆方塊），
  跟放文字的 `ContentPresenter` 是不同分支，整個勾選態卻被丟掉。現在索引記下「哪些具名元素在某個內容位置底下
  那一疊上」，重畫的目標一個都不在上面時照舊評分。
  - ⚠ **只有名字指得出來的重畫能放行**：`UnknownBeyondLayers`（整個換掉 Template、視覺由另一份模板畫）沒有可查的
    目標；`ownTemplate`（元素自己帶模板）時 Style 那份模板的分層執行期不存在；`TemplateLayers` 是空的時候根本
    沒有鏈可以比。三種都維持不知道。
  - ⚠ **`LayerTouched` 要收 `PaintsLayer` 的全部（含 OpacityMask），不是只收 `IsBackdropProp`**：問的是
    「它在不在字底下」，不是「它畫成什麼顏色」。
  - ⚠ **撐不滿那一格的同格子兄弟（強調色條）也要記進 `ContentChainNames`**：`BackdropChain` 不把它當背板，
    但觸發器重畫它時它在不在字底下靜態分不出來 —— 不記就會被判成無關而放行，那就是編造。
    `ContentChainNames` 收多了只會讓更多狀態維持「不知道」，收少了才會編造。
  - ⚠ **`State` 有三個複製點**（`CreateRecord`、`merged.States.Add`、`byCond`），新欄位三個都要抄。
    第一版漏了中間那個，`LayerTouched` 永遠是空的 → 整條路是死碼，而語料顯示「零變化」，看起來像
    「野外不存在這種形狀」。**語料說沒變化時，先寫一個針對性測試確認那條路跑得到。**
- **狀態換掉模板內部某個具名元素的字色**（1.8，`State.ElementFg`／`ElementFgSrc`、`TemplateLayer.ContentNames`、
  `Auditor` 的 `Expand`）：1.8 之前這種 Setter 直接丟掉 —— 狀態只有它就整個略過（盲區），同時改了宿主底的
  就拿**基礎狀態的字色**去配（**編造**）。語料 489 個，逐筆驗過四個形狀（Flow Launcher 的 RepeatButton
  按下態 14.94:1 ok → 2.27:1 真 fail）。
  - ⚠ **只有那個名字正好是模板裡「放內容的位置」時才生效**（`ContentNames`）：指到圖示、說明文字那種
    自己帶字色的元素不是宿主的文字。
  - ⚠ **定義處（`WalkStyles`）也要套**，不然它照舊用基礎字色評出那一筆編造的 —— 元素端會因為同源判定
    （字與底都出自同一個 Style 節點）讓給定義處，兩邊不一致就等於沒修。只在「整條鏈上只有一個這樣的字色」
    時在定義處套用，好幾個位置各換各的時交給使用處逐層評。
  - ⚠ **展開是按層分組的**（`Expand`）：同一個狀態下不同的放內容位置可能有不同的字色，那是兩組配對。
    沒有這種 Setter 的狀態（絕大多數）展開後就是原本那一組，走的程式碼完全相同。
- **逐層判定要用「這一層自己那一疊」，不是整份記錄的 union**（1.8，`TemplateLayer.ChainNames`）：
  那一格狀態層守門問的是記錄層的問題，union 是對的；`TemplateChoices` 逐層判定時 union 太寬 ——
  WinUI 風格的模板把圖示、勾勾、文字放同一個 Grid，union 會讓每一層都判成「可能被動到」。
  收緊後分得出「在另一個格子」（照舊評）與「同一格但撐不滿」（仍然不評）。
  實測 MaterialDesign 多出 10 筆真 fail（`Validation.HasError` 同時換 `Graphic` 的 Fill 與
  `contentPresenter` 的 Foreground，紅字疊深色卡片 1.76:1），配對 +10、unresolved −10。
- **看不見的東西不是底**（1.8，`Panels.IsHidden`）：`Visibility="Collapsed"`／`"Hidden"`。
  在這之前工具**完全沒看過 `Visibility`**，收起來的 `<Border Background="…"/>` 照樣被當成字的底
  （語料 105 個這種元素；Playnite 的選單把收起來的 hover 高亮當成選單文字的底）。
  ⚠ 只認寫死的值，`{Binding}` 照舊當成看得見（往嚴格那邊錯）。判定放 `Panels`，兩條路共用。
- ⚠ **「哪一層被狀態打開了」做過一輪，量出來不划算（2026-11-16），不要再做一次。**
  `State.LayerShown` ＋ 候選層那套：野外形狀不缺（1715 個 `TargetName`+`Visibility`、831 個 `Opacity`），
  但 **+0 組配對、+0 筆 finding、+111 筆 unresolved**。中途看到的 +134 配對／42 finding 是假的 ——
  打開的是箭頭、勾勾這種不是底的東西，只是讓同一組配對再被算一次。細節在 ROADMAP。
- ⚠ **VSM 評分：三次量測都說不要接。** 1.8 補掉了前兩個前置條件（具名元素的字色、逐層判定），
  補完再翻譯一次 VSM：**959 筆新 unresolved、0 組新配對**、Flow Launcher 覆蓋率 29.8% → 14.8%。
  逐筆看過，那些 unresolved 落在真的元素上，不是空轉 —— 卡住的是第三個原因：**非顏色的動畫也會換掉字的底**
  （HandyControl 的 Calendar 用 `DoubleAnimation` 打開 `Opacity="0"` 的 Rectangle）。
  要先能說出「哪一層被打開了」。**`stateColors` 已經是誠實的信號，把它換成更吵的信號不是改進。**
- **版面未知的容器兩條路要給同一個答案**（1.8）：`BackdropChain` 原本只認 `Layout.Overlap`，把自訂 `*Panel`
  整個跳過、落到祖先；標記樹的規則 17 則記 `over-sibling-content`。⚠ 這正是 `Panels` 被抽出來要防的事
  —— 抽了共用的判定，但**呼叫端對 `Unknown` 的處理各寫各的**，一樣會漂開。
- **一疊兄弟被放棄時名字照樣要收進 `ContentChainNames`**（1.8）：放棄的理由就是「可能蓋在字底下、只是算不出來」。
  少了這一條，「重畫碰不到內容就放行」會把 HandyControl Calendar 那種
  （`Opacity="0"` 的 Rectangle 被狀態打開）判成無關。
- **模板裡的 Image 兄弟 → `over-sibling-content`**（1.8）：跟標記樹的規則 17(b) 同一個答案。
  ⚠ 記號是 `ColorResolver.SiblingContentMark`（控制字元開頭）**不是 `<Image>`**：`<Tag>` 早就是 `XamlBrush`
  給「元素寫法、讀不懂的 brush」的寫法（`<LinearGradientBrush>`、`<VisualBrush>`），第一版用它當記號，
  那些**字色**整批被分類成「底是一張圖」，合成時拿到 null 直接崩潰（GeekDesk 實測）。
- **帶命名空間前綴的資源引用**（1.8）：`{ui:ThemeResource K}`（WPF-UI）。元素寫法的正則本來就有 `(?:\w+:)?`，
  markup extension 的四個沒有 —— 不認的話整個專案的底與字色全變成「執行期才知道」（Bloxstrap 0 組配對、
  exit 3）。四個正則（Auditor／ColorResolver／StyleIndex／PaletteDetector）＋ `IconFonts` 的字串比對要一起改。
- ⚠ **`offChain` 的 `Raw` 留 null，讓它點名字色**（1.6 狀態層守門的寫法）。改成點名那一層的原始寫法
  （多半是 `{TemplateBinding Background}`）看起來精確，其實沒資訊，而且 unresolved 的鍵是
  `file|reason|value` —— 換個寫法就得再遞增 `Baseline.KeyVersion`，叫使用者重寫兩次 baseline。
  實測差別：MahApps 有 40 筆只是標籤變動，修掉之後語料的差異只剩真正有新資訊的那些。
- **還沒做的（新明文化，不是 bug）**：重畫的 `TargetName` 不在那一疊上（別的分支、或撐不滿那一格，
  靜態分不出來）、重畫的值是漸層／Binding、半透明的重畫層而它蓋住的那一層讀不懂、模板裡的 `Image` 兄弟
  與帶 `Opacity` 的兄弟（兩種維持 1.6 的答案 —— 前者標記樹有 `over-sibling-content`、模板裡還沒有計數器，
  後者要疊合而這一步回傳的是原始寫法）。

### baseline 的鍵

`Baseline.KeyOf` 是 `file|element|fg|bg`，**刻意不含行號**——行號隨編輯漂移，含進去每次
重排版都會「假性新增」。相對地必須存 `Count`（同鍵處數變多 = 惡化）與 `Worst`
（鍵不變但色盤值被調暗 = 惡化）。少任何一欄都會有一整類惡化靜默放行 —— 所以 1.0 起缺欄位是 exit 2，不再補 0。
`paid off` 數的是**處數**不是鍵數，要跟 `knownDebt` 同單位。
1.0 起 baseline 收「低於 AA」的每一組（fail＋warn），不論寫出時的 gate；比對時只擋目前 gate 擋的那些
（`--fail-on fail` 下 warn 不判新增或惡化）。檔頭有 `"schemaVersion": 1`；0.x 的檔沒有，一律拒絕並叫人重寫
—— 照讀的話既有的 warn 全部會變成 NEW。
**`keyVersion`（`Baseline.KeyVersion`，缺省視為 1）**：鍵的文字（`element` 的標籤、`fg` 的寫法、`bg` 的合成描述）屬稽核語意，
1.x 的 minor 可以改 —— **改了產生鍵的方式就要遞增 `KeyVersion`**，舊檔會被拒絕並叫人重寫，不然使用者會看到一整排假的 NEW。
⚠ **Parity 的儀表板照這個鍵與 `Compare` 的比法手刻了一份**（Parity repo 的 `ContrastCompare`，「跟上次比」用；2026-10-28）：
伺服器不引用這裡的組件，JSON 報告裡也沒有 keyVersion。遞增 `KeyVersion` 或改 `Compare` 的判定時，那邊要一起改，
不然儀表板上跨版本的兩筆 run 會冒出一排假的「新增」與「修好」（那邊只在兩筆的 toolVersion 不同時提醒）。

### `--push`（實驗性，`Push.cs`）

- **空字串一律當沒設**（`Push.Env`）：push 事件的 `GITHUB_HEAD_REF` 是空字串，用 `??` 接的話分支會送 `""`、
  永遠退不到 `GITHUB_REF_NAME`。`--server`／`--commit`／`--branch` 的空值也是用法錯誤。
- **伺服器回的文字是不可信的輸入**：錯誤訊息、專案名、網址印出來一律經 `Report.ConsoleSafe`，job summary 那行也是 ——
  跟稽核的 console 輸出同一條規矩（審查 1.0 最終驗證 S2）。push 不在 Action 的 `::stop-commands::` 裡面，只有這一道。
- **不跟轉址**（`AllowAutoRedirect = false`）：跟了的話 POST 變 GET、本文丟掉、.NET 拿掉 Authorization，
  使用者只看到莫名的 401／405；token 也只該送到使用者指名的伺服器。
- **標頭只帶可見 ASCII**：中文分支名 .NET 直接拒送（整次推送失敗），所以那一欄不送、stderr 說明。
- 本文是檔案原樣（只拿掉 BOM），不重新序列化；schemaVersion 比對 `Report.JsonSchemaVersion`，不寫死 6。
- 測試的環境變數只設在子行程（`Cli.RunEnv`）：CI 的 runner 自己帶著 `GITHUB_SHA`、`GITHUB_STEP_SUMMARY`，
  測試行程的環境變數又是平行測試共用的。stub 用 `TcpListener`（`HttpListener` 在 Windows 走 http.sys，非管理員綁不上 127.0.0.1）。

### HTML 報告（`Report.Html.cs`）

- **裡面的文字全部不可信，而且會從 CI 的 artifact 直接在瀏覽器打開**：一律經 `Report.H`（控制字元、U+2028／2029 與 Cf 類格式字元
  —— 雙向覆寫 U+202E 能讓檔名倒著顯示 —— 換成看得見的 `\uXXXX`，再跳脫 `& < > " '`）；掃描內容**不進任何屬性**，
  `style` 只放 `Report.CssHex` 驗過的 `#RRGGBB`。CSP（`default-src 'none'; style-src 'unsafe-inline'`）是第二道。
  `HtmlReportTests` 用標籤與屬性的白名單驗整份輸出 —— 加新標籤或屬性要一起加進白名單，不是放寬檢查。
- `Card` 的兩欄是 **HTML**（呼叫端跳脫），標題與說明是純文字。來自掃描內容的標籤先經 `H`。
- 色塊就是 `Finding.ColorsIn` —— 跟 JSON 的 `colors` 同一份；函式庫呼叫端自己建、沒有顏色的 finding 不畫色塊、比值照印。
- ⚠ 寫測試時 `Assert.DoesNotContain(string, string)` 預設是文化比較，**格式字元（U+202E）會被忽略、恆為「找到」** —— 要加 `StringComparison.Ordinal`。

### 匿名使用統計（`Stats.cs`、Core 的 `UsageStats.cs`）

協定是 `D:\擴充功能\nuget\stats-collector\PROTOCOL.md`，**不要單方面改**；收集站的 `src/validate.ts` 是實際驗的那一份（多一個欄位就整筆拒收）。

- **研究資料的保護（測試）**：`Cli.Start` 對每個子行程預設 `DO_NOT_TRACK=1`；要測統計的測試在 env 裡明確給 `DO_NOT_TRACK`（null = 拿掉）。
  `CliStatsTests` 的收集站是 127.0.0.1 的 stub（`CORNHSU_STATS_URL`），另外把 `HTTP(S)_PROXY`（大小寫都設）指到第二個 stub、
  `NO_PROXY` 只放行 127.0.0.1 —— 哪條路徑出錯往外送也只會落到它（`TheEgressGuardCatchesEveryNonLoopbackRequest` 證明這張網接得住）。
  兩個 workflow 在最上層設 `DO_NOT_TRACK: '1'`（`WorkflowsTurnStatisticsOffForTheMaintainersOwnRuns` 守著）—— release 用真的版號跑測試與 demo。
- **標記檔在 Windows 測不了**：`Environment.SpecialFolder.ApplicationData` 在 Windows 走 Shell API，**不吃 `APPDATA`／`USERPROFILE` 環境變數**
  （2026-10-26 實測），測試寫下去就是開發者真的設定目錄。所以本機說明＋標記檔只在 Linux 測（`XDG_CONFIG_HOME` 指到暫存目錄），
  其他統計測試一律 `CI=true`（CI 模式不讀不寫標記）。
- **開發版是 `0.0.0-` 開頭的任何版本**（`UsageStats.DevVersionPrefix`；協定 2026-10-26 從「只有 `0.0.0-dev`」放寬）：原始碼的 `0.0.0-dev`、
  CI pack-smoke 的 `0.0.0-ci`、`nuget-packages` skill 乾跑的 `0.0.0-local.*` 都不送。⚠ `RELEASING.md` 的本機預覽版（`1.1.0-rc.1`）**不是**
  開發版 —— 拿它跑稽核會送出真的統計，要自己設 `DO_NOT_TRACK=1`。子行程只測得到這次建置的版本，其他版本字串由
  `DevelopmentVersionsNeverSendWithoutAStatsUrl` 直接餵 `UsageStats.Decide`；子行程那條（`DevBuildFact`）在真版號的建置上略過。
- 開關的值比對**不 Trim、不寬鬆**（`" true"`、`ture` 都是不送）：協定要「寫錯往不送那邊錯」。`DO_NOT_TRACK` 只有 `0`／`false` 不算。
- 傳輸：`SocketsHttpHandler` 的 `ActivityHeadersPropagator = null`（不然有 listener 時會帶 traceparent）、`UseCookies = false`、
  `AllowAutoRedirect = false`；`HttpClient` 預設不帶 User-Agent。**全部例外都吞**（`catch (Exception)`）是刻意的 —— 統計失敗絕不能改退出碼。
- 預覽印的就是送出去的位元組：`NewLine = "\n"` 固定（`WriteIndented` 預設用 `Environment.NewLine`，兩個平台會不一樣）。
  說明的 raw string 在 CRLF checkout 下帶 `\r\n`，印之前正規化。
- job summary：送了的那一行由 CLI 寫（只有它知道到底送了沒 —— DO_NOT_TRACK、設定檔也關得掉），`share-stats: false` 那一行由 action.yml 寫。
- Action 的 `share-stats: false` 在 Run audit 的 script 裡 `export`，**不寫進 step 的 `env:`** —— step 的 env 會蓋掉呼叫端 workflow／job 層的
  同名變數，`true` 時呼叫端的 `XAMLCONTRAST_SHARE_STATS=false` 就失效了。
- `stats.projectId` 逐字檢查，不用正則的 `$`（它在結尾的換行前也成立）。
- **1.2 的 data 多三欄**（收集站 2026-10-31 起收）：`symmetry`（fail／warn 依對稱分四類，四個鍵都送，加總 = fail + warn）、
  `suppressedBy`（ignore 理由的第一個詞對到 `icon`／`state-only`／`watermark`／`decorative`，其他 `other`；只列 > 0，加總 = suppressed）、
  `disabledExempt`。兩個加總都有測試釘住。理由原文只存在 `AuditResult.SuppressedReasons`（internal，記憶體裡）給
  `UsageStats.SuppressionKind` 分類 —— **不進任何報告、不送**。一組配對歸給「壓掉它的那個註解」：樹走訪一進入被壓掉的子樹就不再看
  裡面的註解，所以是最外層那一個；`WalkStyles` 照這個規則取（祖先優先於 Style 自己的註解）。

### 中文輸出（`--lang en|zh-Hant`，`Lang.cs` + `Zh.cs`）

**翻譯不進規則。** 稽核只組一次英文，`Zh` 照樣式翻；認不得的樣式照英文印（`TryX` 回 false），
不交出一句半中半英的話。`Lang.ById` 認不得的代號回 null → CLI exit 2，**不默默退回英文**
（那會讓使用者以為翻譯沒做，而不是代號打錯）。

- **翻什麼**：主控台、Markdown、HTML。**不翻**：`--json`、`--sarif`、`--msbuild`、`--help`、用法錯誤訊息。
  那四支寫手（`ToJson`／`ToSarif`／`ToMsBuild`）**連收語言的參數都沒有**，`ChineseTests` 看的就是它們的
  **簽章** —— 以後有人為了「對齊」給它們加一個 `Lang` 參數會先紅。`summary.paletteDetail` 存的永遠是英文。
- **判定代號不翻**（`both-low`、`light-fails`、`no-ancestor-background`、`fail`／`warn`／`ok`／`decorative`）：
  識別字，JSON 裡也是同一組值。
- **等寬表格那兩列不翻**（`fg=`／`bg=`／`dark=`／`light=`／`need`，Markdown 的表頭同理）：那是欄名，
  而中文是雙寬字 —— 翻了對齊就壞了。⚠ 不要為了「一致」去翻一半。
- **漏翻由測試擋，不靠人看。** 報告裡大半的句子只在某個計數器非零時才印（剖析錯誤、不是 WPF 的檔、
  palette 退化、baseline、非預設門檻…），示範專案跑一次根本印不出來。`ChineseTests` 因此**掃原始碼**：
  每一個走 `L.Note`／`L.Message` 的字面值、偵測器組的每一句描述、每一條壓抑註解警告都抽出來、
  洞換成 `@`、逐句問表。當場抓到 Markdown 的「Not evaluated」細目整段沒翻，以及三條縮排數字錯的條目。
  另一條測試**真的跑一次示範專案**，兩個語言各看一遍 —— 掃原始碼看不到「CLI 忘了把語言傳給寫手」。

動它之前要知道的五個地雷（都是實際踩到的）：

- **`L.Note` 只能收字面值。** 接在後面的執行期字串（色盤描述、`string.Join` 的結果）要留在括號**外面**：
  包進去的話掃原始碼看到的是「字面值 + 字面值」黏成一句，實際印出來的是「字面值 + 掃描來的字」，
  表裡放哪一種都對不上。同理 **`L.Note` 不能套在 `L.Note` 的參數裡面**（Markdown 的判定那兩個字先算好再帶進去）。
- **洞用 `(.*?)` 不是 `(.+?)`**（`Zh.Build`）：`{note}`、`{accent}`、`{(n > 5 ? ", …" : "")}` 這些後綴大半
  時候就是空字串。要求至少一個字元的話那幾句**永遠對不上**，然後安靜地印英文 —— 看起來像沒翻，
  其實是比對規則把它擋掉了。
- **不要加 `RegexOptions.NonBacktracking`**：這種樣式（跳脫過的字面值 + 擷取群組）下它會回報
  `Success == true` 而**群組是空的**（2026-12-10 實測，貪婪、惰性、有無 `Singleline` 都一樣），
  每個數字就從中文訊息裡消失。靠的是 1 秒 `Timeout`。⚠ XamlA11y 那支**不受影響**（具名群組，實跑驗過），
  不要把它那一行抄過來。
- **Windows 上要自己把輸出編碼設成 UTF-8，不然中文整片變 `?`。** 挑了非英文時 CLI 設
  `Console.OutputEncoding`（無 BOM），設不起來就吞掉 —— 印得醜不能改退出碼。Windows 的主控台預設是
  OEM 字碼頁（GitHub 的 runner 是 437），**翻譯全都對，是印出去那一刻掉的**，而看起來跟「沒做翻譯」
  一模一樣（2026-12-10 CI 的 windows-latest 實際紅過，本機剛好印得出來所以本機全綠）。
  ⚠ **重導向不會救你**：`chcp 437` 之後導進管線與導進檔案各量一次，中文都是 `0x3F`。
  Windows 上 .NET 連重導向的輸出都用**主控台**的字碼頁編碼。
  只在非英文時設：英文那條路一個位元都不變（`verify-readme-sample.ps1` 凍著它）。英文報告裡的
  `—`、`✅` 在那種主控台上照舊是 `?` —— 1.0 就在的事，不要夾帶在這裡修。
  ⚠ XamlFit 與 XamlA11y 是**無條件**設（它們沒有凍結的主控台示範輸出），這支與 XamlKeys 只在非英文時設 ——
  四支不完全一樣是刻意的，不要去「對齊」。
- **縮排也算內容**：整行比對，前導空白數錯就對不上。
- **覆蓋率提示一段一條表，而且換行寫死 `\n`。** 英文是手工折行的，折點落在句子中間，一行一條的話
  每一條都是半句話、翻出來的中文會散掉。`AppendLine` 在 Windows 給 CRLF、Linux 給 LF，而表是整段比對的 ——
  兩個平台的英文會長得不一樣，其中一邊永遠對不上（`The_coverage_hint_has_no_carriage_returns` 釘住）。
  設定檔那一行（`{ "rootBackground": … }`）刻意不翻：那是要照抄的 JSON。

`ChineseTests` 的掃描名單是**手維護的**：`Translated`（走 `L.Note` 的檔）與 `Detectors`（組描述的檔），
外加 `Detectors` 裡那幾個承載散文的區域變數名（`note = `／`accent = `／`what = `／`=> `）。
**新增一個輸出寫手或一個組描述的地方就要加進來**，不然它的句子沒人守。

### 守門腳本自身

- **`verify-readme-sample.ps1` 靠標題錨點定位**：`## What it looks like`（英）與
  `## 實際跑起來長這樣`（中）。**改 README 標題會讓守門員失效**——腳本會紅並明講
  「錨點被改掉了」，看到這個訊息是去改腳本，不是去改回標題。
- 這支**會在 Linux 的 CI 上以 pwsh 跑**，所以路徑用正斜線；讀 README 一定要
  `-Encoding UTF8`（Windows PowerShell 預設用系統 ANSI 讀，中文版 README 會整份變亂碼）；
  寫回去用 `UTF8Encoding($false)` 明確無 BOM（`Set-Content -Encoding utf8` 在
  Windows PowerShell 會塞 BOM、pwsh 不會，同一支腳本兩邊跑會讓 README 無謂地變動）。
- **先 build、再用 `--no-build` 跑示範**（2026-10-06）。直接 `dotnet run` 會順便 restore，
  NuGet 的漏洞警告（NU19xx）就跟著 `2>&1` 混進「實際輸出」。這樣只要有新 CVE 公布，
  跟它毫無關係的 PR 也會紅燈；而失敗訊息叫人跑 `-Update`，照做的話，警告會連同路徑一起被貼進 README。
- **色盤要「成對」而且每份至少 3 個鍵才偵測得到**（`PaletteDetector` 的 `minKeys = 3`）。
  寫測試素材時這條會咬人：單獨一份 `ResourceDictionary`、或只有兩個鍵的一對，裡面的
  `x:Key` 一律解不出來（`pairs = 0`、`unresolved` 往上跳）。2026-12-10 寫路徑篩選的測試時
  踩到：用一份兩個鍵的字典當素材，「排除之後色票照舊解得出來」那條**在功能被改壞之後照樣綠**，
  因為它本來就沒解出來過。素材要用真的主題配對（深淺兩份、鍵集相同、各 ≥ 3 個鍵）。
- **具名 Style 的配對報在「定義處」，不是每個用到它的元素**（避免同一個 Style 被報很多次）。
  所以 `--exclude Shared` 這種排掉共用樣式資料夾的用法，等於那裡的 Style 這次都沒被稽核 ——
  即使用到它們的畫面還在掃。這不是 bug 而是 `--exclude` 的字面意思，但它反直覺，
  README 與 config 文件都寫了，`CliPathFilterTests` 也釘住了。
- `dotnet format` 是 CI 第一關。**送 PR 前跑一次 `dotnet format XamlContrast.slnx`**，
  不然會為了縮排來回一趟。

### 副檔名與方言閘門（1.13 整段改寫）

掃的是 `*.xaml` **加 `*.axaml`**（`PaletteDetector.AuditPatterns`），而 1.13 起**四個索引也跟著走同一份清單** ——
由 `DialectScope` 統一分派（`DialectScope.cs`）。

⚠ **1.12 的這一節寫著「色盤、具名 `Style`、轉換器與主題庫索引照舊只收 `*.xaml`，不要順手改成兩種」，
1.13 刻意把那條推翻了。** 不是改變心意：1.12 把那句話的代價記成「明文盲區」，而實測顯示它不是盲區、是整格不能用 ——
SukiUI（219 個檔）在 1.12 底下是 **0 組配對、exit 3**，色盤連一個鍵都讀不到，因為它的主題字典全是 `.axaml`。
色盤讀得到之後同一個專案是 201 組、32 筆 fail。**那一格缺的從來不是色票表，是色盤沒去讀它的字典。**

- `.axaml` 是 Avalonia 自己的副檔名。只收 `*.xaml` 的時候，一個真正的 Avalonia 專案在這支工具眼裡是
  「files 0」，而那句話跟「你把掃描根目錄打錯了」長得一模一樣，使用者沒辦法分辨。**憲法第 2 條要分開的
  兩件事裡，「工具沒看到」也包括「工具沒去找」。**
- **方言是**整個專案**一次算完的，不是逐檔判**（`DialectScope.Survey`）：數哪一種方言的檔多，多的那一種
  就是這次稽核的方言，其餘的逐檔點名（`AuditResult.NonWpfFiles`）。**平手歸 WPF**（保住 1.12 的行為）。
  `--config` 的 `dialect`（`"wpf"` | `"avalonia"`）可以明講，蓋過數量。
  - ⚠ **判定在迴圈之前就算完，每個索引拿到同一份 `DialectScope`。** 逐檔判的話同一個專案的色盤、
    具名 `Style`、轉換器會各自看到不同的檔案集合，而那是會對不起來又不會有人紅的那種壞。
  - ⚠ `EnumerateXaml(root, scope)` 的 `scope` 是**必填參數**，不是選填。給預設值的話漏掉一個呼叫點
    不會紅 —— 而漏掉的那個索引會悄悄讀進別的方言的檔。測試裡**刻意用真的 `Survey`、不是 `WpfOnly`**，
    所以 1600 多條測試每一條都在拿 WPF 素材壓這條分派。
  - ⚠ 讀不到的檔（壞 XML）歸 WPF 那一組（`catch { return null; }`），既有的剖析錯誤路徑照舊點名它。
- ⚠ **副檔名的優先權高於命名空間**：`.axaml` 一律算 Avalonia。反過來不成立 —— SukiUI 那 9 個 `.xaml`
  全部宣告 `xmlns="https://github.com/avaloniaui"`，所以它們**正確地**被歸成 Avalonia，`nonWpfFiles` 是 0。
  **這道門認的是方言，不是副檔名。**
- ⚠ `EnumerateFiles(root, patterns)` 收一組萬用字元、**最後一起排序**。不要改成「每種各走一趟再接起來」：
  會得到兩段各自排好的清單，而「同名定義取第一個」這類規則跟著順序走。
- 方言只靠**根元素的命名空間**認（加上副檔名那一條）。WinUI 跟 WPF 共用同一個預設命名空間，
  而這支兩種都支援，所以不需要分、也沒有猜錯的機會 —— 別把 XamlFit／XamlA11y 的鄰居投票搬進來。
- **WPF 的輸出一個位元都不變**，而這是這一版的硬條件，不是順便：`AvaloniaStyleIndex.Build` 在
  `scope.Audited != Avalonia` 時回傳 `Empty`，20 個專案（17 語料 + 3 快照）逐筆一致驗過。
  非 WPF 的那一行（`audited dialect: …`）也**只在非 WPF 的跑裡印**，所以凍住的英文示範輸出照舊對得上。

⚠ **根元素帶前綴的時候，根元素自己的命名空間說不出這個檔屬於哪個框架（2026-12-16 修）。**
`DialectOfFile` 原本只讀 `r.NamespaceURI`，而
`<controls:SamplePage xmlns="https://github.com/avaloniaui" xmlns:controls="using:…">`
的根元素住在 `using:` 那個命名空間裡 —— 三個記號一個都不中 → 判成 WPF。現在那一行後面接
`?? Dialect.NotOursNamespace(r.GetAttribute("xmlns"))`：**宣告的預設命名空間**才是
「這個檔裡沒有前綴的元素屬於哪個框架」。

- ⚠ **這支的災情比另外兩支小得多，而那是副檔名那一刀擋下來的**：`.axaml` 贏過命名空間，
  所以語料裡每一個帶前綴的 Avalonia 根元素都在那一刀就被正確歸類了。實測 23 個語料專案的
  **3173 個 `.xaml`**：宣告非 WPF 預設命名空間的 421 個，其中根元素帶前綴的只有 **2 個**
  （`avalonia` 自己的 ControlCatalog：`ButtonsPage.xaml`、`TextBoxPage.xaml`）。
  XamlFit（坑 188）與 XamlA11y（坑 99）沒有副檔名那一刀，同一個洞在它們身上咬得深得多 ——
  XamlFit 有 92 個文字位置被當 WPF 量、XamlA11y 有 5 筆 finding 與 2 個退出碼。
  **筆數小不是不修的理由**：方向是「別的框架的檔被當 WPF 稽核」。
- ⚠ **語料的差異是 `+1 unresolved`，而「多一筆」才是對的方向**（直覺會以為修好應該變少）。
  那兩個檔原本被判成 WPF，而這個專案稽核的方言是 Avalonia，所以它們進了 `Others` ——
  **整個檔被排除在稽核之外**。修完它們回到稽核裡，`ButtonsPage.xaml:63` 就誠實報出一筆
  `unknown-palette-key CatalogAccentForeground`。`nonWpfFileList` 從 10 筆變 8 筆（實跑對照過，
  少的正是那兩個；剩下 8 筆是真的 WPF／WinUI：ControlGallery.WinUI、WinUIEmbedSample、WpfHybrid）。
  `TextBoxPage.xaml` 是自閉合、沒有任何內容，所以它不產生差異。
- ⚠ **順便拿掉了沒人呼叫的 `Dialect.NotOurs(XElement)`**。它的同一個檔案的註解早就寫著
  「留著一條沒人走的路，下一個人會以為閘門在這裡（1.8 讓一條死碼上線的教訓）」—— 而它自己
  正是那條路，還帶著同一個洞。另外兩個 `<see cref="Dialect.NotOurs(…)"/>` 指向的是 1.12 就刪掉的
  多載，一併修掉。**真正的閘門從頭到尾只有 `DialectScope.DialectOfFile`。**
- ⚠ **`DialectOfFile` 的第一道讀取本來沒人守**：不帶前綴的根元素兩道都會中，所以拿掉第一道
  1655 條一條都不紅（實際變異過）。補了 `ARootWhoseOwnPrefixIsTheFrameworkNamespaceIsNamedToo`
  守它（語料裡那種形狀 0 個，留著的理由是方向）。**兩條測試是最小對照：同一份內容，只差根元素的前綴。**

### ⚠ Avalonia 的內建色票表刻意不收（1.13 量測後的決定，不要「順手補齊」）

同 MahApps 刻意沒有表。**這個決定推翻了工作清單上的原始判斷**（「最便宜的一格：缺的是 Avalonia
的色票表」）—— 那句話在 1.13 被量測否證兩次：第一次是色盤根本沒去讀 `.axaml`（件 1 修掉的），
第二次是這一條。

2026-12-10 拿內建主題的 1206 個 `x:Key` 跟六個語料專案查不到的鍵逐一對過：

| 專案 | 內建表補得到 / 查不到 |
|---|---|
| sukiui | **0** / 25 |
| ursa | **0** / 21 |
| fluentavalonia | 1 / 23 |
| semi-avalonia | 1 / 2 |
| avsamples | 0 / 0 |
| avalonia（框架自己） | 15 / 21 |

- **五個第三方專案合計 2 個鍵。** SukiUI 那 25 個查不到的鍵是它自己 demo 的插圖鍵
  （`CamAluH`、`SkAxle`、`FnBlurDisc`），內建表一個都補不到。
- ⚠ **而 avalonia 那 15 個裡最大的 `SystemControlHighlightAccentBrush`（阻擋 107 處）指向
  `{DynamicResource SystemAccentColor}`，而主題檔從頭到尾沒有定義 `SystemAccentColor`** ——
  那是作業系統給的使用者強調色。照這支工具既有的規則（WinUI 與三個函式庫表的 `runtime` 桶）
  它不給值，**所以那 107 處加了表照樣解不出來**。扣掉強調色衍生的，真正會解開的大約 20 處，
  而且幾乎全在 Avalonia 自己的 repo 裡 —— 那不是這支工具的受眾。
- **Avalonia 的 app 卡住的不是內建色票，是 `ControlTheme` 與模板的結構**（`avalonia-selector`
  那一桶，avalonia 那個 entry 是 516 筆）。跟 WinUI 那次不一樣：WinUI Gallery 當時是配對 49 → 59、
  查不到的鍵 172 → 90，是真的有東西可補。
- **成本**：兩份內嵌 JSON、`THIRD-PARTY-NOTICES.md` 的維護義務（來源換版要跟著改年份與版本）、
  一條重產測試。換到大約 0 組配對。形狀跟記了三次「量了三次都說不要接」的 VSM 一樣。
- `AvaloniaStyleIndexTests.AvaloniaBuiltInPalettesAreNotBundledOnPurpose` 釘住這個決定，
  釘的是**行為**不是旗標：哪天有人補了那張表，那條測試會紅。
- ⚠ **要重新考慮的話，先重做那份逐鍵對照、而且樣本要換**（憲法第 3 條）。現在的結論只對
  「控制項函式庫 ＋ 框架自己 ＋ Avalonia 官方範例」這個組成成立。真正會翻盤的樣本是
  「一般的 Avalonia 商用 App：用 `<FluentTheme/>`、只覆蓋幾個鍵、其餘全靠內建」——
  語料裡的 `avsamples` 就是那個形狀，而它查不到的鍵是 0。

### ⚠ 語料的 sparse checkout 會讓「語料沒變」變成一句謊話（1.13 實際踩到）

`verify-corpus.ps1` 用 `sparse-checkout` 只拉它要讀的檔，省下幾百 MB。**那份樣式清單必須跟
`PaletteDetector.AuditPatterns` 同步**，不然語料會對一個它根本看不到的改動回報「逐筆一致」。

1.12 的 PR 把 `*.axaml` 加進 `AuditPatterns`，而語料的 sparse 樣式還停在 `'*.xaml'` ——
**clone 裡一個 `.axaml` 都沒有**，所以語料理所當然地全綠。那個綠燈什麼都沒驗到。
補上 `'*.axaml'` 之後當場冒出三個既有 entry 的差異，其中 **ILSpy 早就搬到 Avalonia 了**：
1.12 底下工具只看得到它 477 個檔裡的 22 個、解出 0 組、exit 3。

- ⚠ **`sparse-checkout set` 要擺在 clone 初始化的守衛外面**，每次都重設。寫在守衛裡面的話
  既有的 clone 永遠停在舊樣式 —— 而那會讓新加的 Avalonia entry 在這台機器上「掃 0 個檔然後綠」，
  一個無法重現的綠燈。
- ⚠ **改 `AuditPatterns`（或任何決定「讀哪些檔」的東西）的時候，語料的樣式要一起改**，
  而且改完要**重跑一次完整語料**確認差異出現了。語料回綠不是結論，差異出現才是證據。
- 這是 1.8 那條教訓的另一種形狀：那次是「語料沒變」掩護了一條死碼，這次是「語料沒變」
  掩護了一個根本沒被執行的改動。**兩次的訊號一模一樣，所以不能靠看訊號分辨 ——
  要去確認那條路真的被跑到。**

### Avalonia 的選擇器樣式（1.13，`AvaloniaStyles.cs` + `AvaloniaStyleIndex.cs`）

Avalonia 的 `<Style Selector="…">` **不住在資源集合裡**（它們在 `<Styles>` 或 `<Control.Styles>` 底下），
所以 `StyleIndex.InResources` 把它們全部濾掉 —— 這是一個**獨立的小索引**，不是在 `StyleIndex` 裡動刀。
WPF 逐位元組不變是這一版的硬條件，而 `StyleIndex` 是整支工具最密的那一塊。

**這一段的門檻是誠實，不是能力。** 實查到的假警報（2026-12-10）：SukiUI 的 `TextBox.axaml:96` 的
`Foreground="White"` 住在 `<Button Classes="Rounded Flat">` 裡，而 `Button.axaml:330` 的
`<Style Selector="^.Flat">` 把那顆按鈕的底設成強調色。讀不到選擇器樣式的話那顆按鈕被當成「沒有底」，
字色配到**祖父層**，報出 light 1.03:1 的 light-fails —— 兩個比值手算都跟工具一致，
**錯的不是算術，是它配到了一個執行期不存在的底**。

- ⚠ **算不出來的時候要停下來記 unresolved，絕對不可以穿透到祖先**（`ColorResolver.SelectorPaintedMark`）。
  穿透得到的那個數字是編的，而它看起來很篤定。整組測試真正在守的就是這一條。
- ⚠ **偽類（`:pointerover` 之類）刻意完全不算**。實查 2066 個選擇器裡 **1124 個帶偽類** —— 那些是**狀態**、
  不是基礎外觀，算進「不可知」的話幾乎每個控制項都會變 unresolved，而那就是
  「永遠開火的閘門會被關掉」（憲法第 4 條）。
- ⚠ **兩條都讀得懂的選擇器打到同一個元素、值不一樣 → 不知道**，不是挑一個。
  「主體上兩條 setter 誰贏」沒有一份真的主題證得出來：Avalonia 自己的 Fluent **不用這個形狀** ——
  `Button.xaml:14` 把基礎 `Background` 設在**主體**上，accent 變體卻畫在
  `^ /template/ ContentPresenter#PART_ContentPresenter`（:72）上。沒有實查證據就不要定規則（憲法第 3 條）。
- ⚠ **`x:Key="{x:Type …}"` 的 ControlTheme 是預設主題**（實查 262/386），套到每個實例；
  **具名 `x:Key` 的（117/386）只在 `Theme="{StaticResource …}"` 引用處生效**，而引用得到誰靜態追不出來 ——
  拿它當預設會對沒有引用它的控制項編出一個顏色。
- ⚠ **`/template/` 的不確定用既有的 `template-painted` 回報，不要另立名字**
  （`ColorKind.TemplateLayerPainted`）。實測 SukiUI 的不確定裡 60 筆是 `GlassCard`，而它全部的變體都畫在
  `/template/ Border.GlassCardBorderPartCard` 上 —— 混進新原因會讓一個早就有名字的盲區看起來像這一版新增的問題。
- 元素自己寫的 `Background` 是**事實**，選擇器樣式是**推論**，所以這一刀排在元素自己的 `Background`、
  `Style` 鏈與模板分層**後面** —— 同「模板那一層一定要排在宿主的 `Background` 後面」的理由。
- **量出來的代價（SukiUI 219 個檔）**：配對 201 → 95、覆蓋率 59.1% → 27.9%、exit 1 → exit 3，
  而且**一筆新的 fail 都沒有** —— 純粹是把配到祖先的那些撤回來（同 1.11 的 `bound-content`）。
  手動驗過撤掉的那些：`CardsView.axaml:88` 的 TextBlock 直接住在 `<suki:GlassCard>` 裡面，
  舊答案說它的底是視窗的 `{SukiStrongBackground}`，那是錯的。
  ⚠ **27.9% 對一個控制項函式庫來說不是異常**：這支工具在 WPF 的控制項函式庫上本來就是
  MahApps 3.9%、QuickLook 1.8%、v2rayN 0%。覺得這個數字太低而想放寬判定的人，看的是錯的比較基準。

### .NET MAUI（2.2，`Maui.cs` + `DialectScope.MauiContext`）

**做法是「載入之後降成 WPF 的形狀」，不是在下游每一段各認一次 MAUI。** `DialectScope.Load` 在稽核 MAUI 時
把每份文件交給 `Maui.Lower`：`TextColor` → `Foreground`、`BackgroundColor` → `Background`（或丟掉）、
x 的 2009 版 URI → 2006 版。`{AppThemeBinding}` 不降，`ColorResolver` 直接認（那個寫法只有 MAUI／Xamarin 有）。
⚠ `AvaloniaStyleIndex.cs`、`ConverterIndex.cs` 的載入點沒走 `scope.Load`：前者在 MAUI 時回 Empty，後者讀的是 `.cs`。

每一條都對過 dotnet/maui 的原始碼（`gh api` 讀的），不是從 WPF 推的：

| 規則 | 來源 | 漏了會怎樣 |
|---|---|---|
| `AppThemeBinding`：深色 `Dark ?? Default`、其餘 `Light ?? Default`；位置引數是 `Default` | `AppThemeBinding.GetValue` | 缺一側拿另一側填 = 編造 |
| 非空的 `Background` 筆刷贏過 `BackgroundColor`（樣式設的也算） | `VisualElement` 的 `IView.Background` | 照字面改名會讓本地值反過來贏 |
| Page：`Background` > `BackgroundImageSource` > `BackgroundColor` | 同上 | ⚠ **要在 `BackgroundColor` 改名之前判斷**：第一版改名之後 `Background` 就有值了，圖片被當成沒寫（`ABackgroundImageIsUnresolved` 抓到的） |
| 視覺狀態 `Normal` 的顏色贏過元素自己寫的值 | `SetterSpecificity`（VSM 在最高的位元組） | PointOfSale 的按鈕底只寫在 Normal 裡，字被配到頁面的底 |
| ⚠ **隱含樣式自己宣告的 `Normal` 例外**：降到元素自己寫的值底下；`BasedOn` 繼承來的保有全權 | 同一個檔（#18103、#27202） | 第一版一律當成贏，dotnet/maui 語料 **409 → 99 組**，元素自己寫的 `BackgroundColor="Red"` 被丟掉 —— 配對消失而 unresolved 也跟著少，**最糟的方向**。`AnImplicitStylesNormalStateLosesToALocalValue` 守著（變異驗過） |
| 程式碼把 `UserAppTheme` 寫死成一個主題 → 只評那一邊 | PointOfSale `App.xaml.cs` | 兩個主題各評一次，深色 App 會冒出淺色主題的假 fail |
| 樣式以 `Application` 為範圍（`Context` 的 `Scope`，App 目錄最長前綴；沒有 App 的檔進共用範圍） | — | maui-samples 一個 repo 幾十個 App：別的 App 的隱含 ContentPage 樣式把這個 App 的頁面底換掉 |
| **全域的具名樣式、隱含樣式、具名模板也分 App**（`StyleIndex._appOf`／`ScopedKey`／`Scoped`：先找自己的 App，再找共用區；共用區的檔只看得到共用區） | — | PointOfSale 單獨跑 4 筆、跟整個 maui-samples 一起跑多出 4 筆假 fail：全域表「先到先贏」，別的 App 的 `Headline`（AppThemeBinding 黑白）蓋掉自己那一份，而別的 App 的檔沒有照這個 App 寫死的深色主題降 |
| **「有沒有元素用到它」也分 App**（`UsedIn`：App 的樣式只算自己 App 的元素；共用區的樣式任何地方用到都算） | — | 別的 App 有 `Entry`，這個 App 的隱含 `Entry` 樣式（底是 Transparent）就被當成「有人用」，定義處該記的 unresolved 被吞掉 —— 每個 App 差 6～8 筆。⚠ **共用區的元素不算給 App 的樣式**：第一版算了，一筆都沒少（maui-samples 有一堆不在任何 App 底下的檔） |
| `ApplyToDerivedTypes` 的複製在整個迴圈**之後**做 | — | 迴圈先走父元素，提早複製的話複本裡的 Setter 還沒降（寫死主題那一步沒套到） |

⚠ **平台預設一律不補**（各平台預設字色與頁面底色不同），同 XamlFit 明文不做 MAUI 版面的理由。

⚠ **語料要連 `.cs` 一起抓**：只抓 `*.xaml` 的話 `UserAppTheme` 偵測不到，而那看起來跟「沒有寫死主題」一模一樣
（坑 98 的形狀）。七個公開 MAUI repo（maui、maui-samples、mauitoolkit、mauisland…）的 sparse 樣式是
`*.xaml`、`App.xaml.cs`、`*.xaml.cs`。

⚠ **驗法是「每個 App 單獨跑 = 整包跑時它那一份」**（2026-12-22，maui-samples 118 個 App 逐個跑、逐筆比 finding 與 unresolved）：
117 個完全一致，剩下 1 個（`Packaging/…/PackageConsumerApp`）的色票定義在旁邊的套件資料夾裡，單獨跑看不到 —— 整包跑才是對的。
⚠ 這套驗法抓到第二個 bug，而那個 bug 單看程式碼看不出來：`Auditor` 把**報告用的相對路徑**（`file`）傳給索引，
而索引用完整路徑判斷「屬於哪個 App」—— 相對路徑一律落到共用區，上面那一列的修正等於沒生效（改了一版、數字一筆都沒動才去查）。
**問索引的時候一律傳 `_curFile`（完整路徑）**，`file` 只拿來寫報告。
⚠ 分 App 之後 maui-samples 的配對 395 → 2158（覆蓋率 38.5% → 71.4%）：以前一百多個 App 的範本 `Styles.xaml` 各給一份
隱含 Label 樣式、內容不一致，`Agree` 回 null 就整批不套；現在每個 App 拿到自己那一份。那是**解開**，不是新的誤報 —— 上面那套驗法就是證據。

⚠ WPF／WinUI／Avalonia 一個位元都不能動：`Lower` 只在 `MauiContext` 非 null（這次稽核的方言是 MAUI）時跑；
`_appOf` 也只在 MAUI 時非 null，其他方言的鍵一個字都沒變。
23 個語料專案與 3 份快照逐筆一致驗過。

### `--rules` 要講它讀哪些框架

使用者問一次就該知道這支讀不讀他的專案，不用去 README 找。`--rules` 的 frameworks 一節寫「讀 WPF、WinUI／UWP、
Avalonia、.NET MAUI」、「找到、點名、不稽核 Xamarin.Forms」，並寫出理由：對比的算法本身不分框架，不能移植的是
它周圍的一切（Avalonia 的選擇器樣式與 `ControlTheme` 是另一套，所以一跑只稽核一種方言）。同一節也寫 MAUI
讀到哪裡（AppThemeBinding、Background 的優先序、VSM 的 Normal、寫死的 UserAppTheme）。**這一節跟 README 的「它讀哪些框架」要一起改**，兩邊講的是同一件事。

### 規則目錄是雙語的，而它不走 `Zh` 的樣式表

英文與中文並排寫在同一個 `Lang.T` 呼叫裡。`Zh` 那張表存在的前提是「報告裡大半的句子只在某個計數器非零時
才印，要掃原始碼才問得到」，而目錄**每一次都整份印出來** —— 並排寫才對，而且跟 XamlA11y、XamlKeys、XamlFit
的目錄同一個寫法（四支要站在同一個位子）。並排還讓兩種語言各自折行：中文是雙寬字，跟英文同一個折點的話
每一行都是半句話。
⚠ 一段散文寫成**一個** `T`，裡面用 `"\n"` 跳脫斷行，**不用 raw string literal**（CRLF 的工作副本會讓它的
內容在本機與 CI 上不一樣）。
⚠ 對齊的那幾欄（slug、`[fix]`／`[hard]`、框架名、退出碼、`XC0001`）不翻：那些是對外名稱。左欄補到幾欄寬
兩種語言各自算（中文一個字佔兩欄）—— 不是同一個補法。
⚠ 守門的方向跟報告那邊**相反**：`The_catalogue_is_translated_line_by_line` 要求「兩種語言長得一樣的行必須
全部是那幾欄」，所以加英文而忘了中文會紅。

### `Rules.Explain` 的 `_` arm 回空字串，不回一句通用的話

2026-12-10 修掉的缺陷：`avalonia-selector`（#82 加的）落到 `_`，於是目錄對它印了 `bound-content` 的句子 ——
一句讀起來很合理、講的卻是另一回事的說明，比空白難發現得多。所以 `_` 回 `""`（`Every_unresolved_reason_is_in_the_catalogue`
的「非空」立刻紅），而且另外釘一條「每一句說明都要不一樣」—— 後者才是當初會抓到那個缺陷的那一條。

### 被掃的分支是不可信的輸入（2026-12-25 資安掃描，`SecurityScanTests`）

- **整份文字的正則一律要有開頭的錨點或換成手寫的線性掃描。** 沒錨點的 `\w+…$`、`[^)]*`、`.*?` 加 Singleline
  在一長串字後面接一個不合的字元時是二次方。換掉的那幾條（`TypeNames`、`Auditor.TryParseIgnore`、
  `AvaloniaStyles.StripPseudoClasses`）跟舊的正則逐字相同，**由亂數字串對答案的測試守著** —— 那條測試當場抓到
  `.NET` 的 `\w` **不含** ZWJ／ZWNJ（只有 `\b` 算），手寫版一開始寫錯了。
- **最後一道是 `Program.cs` 檔頭的 `REGEX_DEFAULT_MATCH_TIMEOUT`（10 秒）**，超時是 exit 2；使用者的
  `palette.csharpPattern` 另外一行 1 秒，**整個檔再加 10 秒**（`CsharpPatternFileBudget`，提交後的審查補的：
  單行時限擋不住「每一行都跑 0.9 秒」）。⚠ 那一行要在任何正則被用到之前設。
- **上限一律往「不知道」那邊錯**：巢狀超過 `SafeXml.MaxDepth`（256）是剖析錯誤、`^` 展開超過
  `AvaloniaStyles.MaxSubjects`（256）整條讀不懂、BasedOn 超過 `StyleIndex.MaxBasedOnDepth`（64）當成專案外的基底、
  `Convert` 超過 `ConverterIndex.MaxReturns`（64）或算不完就不是固定顏色。不要改成「挑前幾個」。
- **不穿過連結讀寫**：掃描根、`palette.*` 的檔、根目錄旁邊那份設定檔（`--config` 指的照讀）、每一個輸出路徑，
  是連結或穿過連結就 exit 2。只查目前目錄（或根目錄）底下那一段 —— 往上查到檔案系統的根會誤殺 macOS 的 `/tmp`。
  ⚠ `palette.*` 寫 `../x` 指到根目錄外面時，**查到檔案跟根目錄的共同上層為止**（提交後的審查，兩輪：第一版只查根目錄底下、
  第二版多查目前目錄底下，兩版都在「cwd 是 app、root 是 `.`、檔案是 `../Colors/A.xaml`」時放行）。
  第三輪：**由外往內查、檔案本身最後**（先問最深那一層時，解析路徑已經穿過上面指到網路分享的連結）、讀不出來的那一層當成拒絕、
  只有 macOS 才跳過檔案系統根目錄底下那一層（`/tmp`、`/var`）。⚠ 這三點**沒有測試能觀察到**（要網路分享或寫進磁碟根目錄），
  只有 `LinkOnTheWayToFile` 的 summary 寫著理由 —— 改這一段時照著那份清單逐條對。
  審查另外建議「在 Action 裡確認 `pwd -P` 在 `$GITHUB_WORKSPACE` 內」—— 沒做：目前目錄是跑的人（workflow）決定的，
  被掃的分支改不到它，換掉它的人本來就能直接改 workflow。
- **2026-12-26 攻擊面分析補的四個順序與一道副檔名**（結果在 `CLAUDE-SECURITY-20261226-024533/`，不進 git）：
  - **先查連結、再碰路徑**：掃描根目錄（`LinkOnTheWayTo` 排在 `Directory.Exists` 前面，F201）、輸出路徑
    （`OutputLink` 由外往內、檔案最後，F202）、對應主題檔的探測（`CounterpartExists` 先問 `LinkOnTheWayToFile`，
    經過連結的當成不存在，F203）。⚠ 順序錯了的話，那一下解析路徑就已經穿過連結（指到網路分享就連出去）。
    測試看不到連線，所以 `AttackSurfaceTests` 每一條都挑「順序錯了答案就不一樣」的形狀。變異驗證是**一次**把四處（根目錄順序、探測的連結檢查、MAUI 上限、副檔名檢查）同時改回舊寫法，對應的五條全紅；每一條只走自己那條路，但沒有逐處分開跑。
    ⚠ F202 那條要建**檔案**符號連結（`SymlinkFact`），沒開開發人員模式的 Windows 上是略過，只有 Linux／macOS 的 CI 跑得到它 —— **而且 `OutputLink` 沒做過變異驗證**（2026-12-26 那台機器跑不到那條）。
  - **MAUI 的 BasedOn 鏈也用 `StyleIndex.MaxBasedOnDepth`**（`Maui.Context.Build` 的 `Chain`／`NormalChain`，F303）：
    超過的部分當成專案外的基底，同 WPF 的 `MergeChain`。
  - **設定檔指名的色盤檔要有對的副檔名**（`PaletteDetector.RequirePaletteExtension`，F103／F104）：`csharpFile` 只收 `.cs`、
    `darkFile`／`lightFile` 只收 `.xaml`／`.axaml`。路徑**刻意**還是可以指到根目錄外面（monorepo，維護者決定保留），
    副檔名是用來讓 `.git/config`、金鑰、`.env` 那類檔指不到。⚠ 這是收緊驗證（凍結規則寫 2.0），維護者同意當安全修正在 2.x 上，
    **發版時 CHANGELOG 的 Upgrading 要寫**。
  - **原本留給 3.0 的四條，2.6.0 起就拒絕（exit 2）**：`--baseline` 穿過連結（F204）、working-directory 是連結（F205）、
    根目錄或輸出路徑以 `../` 離開目前目錄時只查最後一段（F301、F302）。擋下來會讓現在跑得過的設定變 exit 2（凍結規則寫 major），
    維護者 2026-12-26 決定跟 F103／F104 一樣當安全修正在 2.x 做，CHANGELOG 的 Upgrading 有寫。
    #112 先做成「印警告、3.0 才擋」，那一版沒發過（合併在 2.5.0 之後），所以對外沒有警告期。
    - 根目錄與輸出先問 `PaletteDetector.LinkAboveOutsideCwd`（「路徑在目前目錄外面」那一段、從共同上層往內到路徑的上一層），
      再問目前目錄底下那一段（`LinkOnTheWayTo`／`OutputLink`）—— 用 `??` 串成一道，順序就是由外往內。
      ⚠ 讀不出來的那一層**不**算連結（跟 `LinkOnTheWayToFile` 相反：那一段在目前目錄外面，多半是 runner 自己的資料夾，
      被掃的分支改不了它的權限；算成連結的話讀不到屬性的機器會無故 exit 2）。
      ⚠ 路徑是目前目錄的上層（root 寫 `..`）時共同上層就是它自己，要直接回 null —— 少這一條迴圈會一路查到磁碟根目錄，
      把跑的人機器上的連結當成被掃的分支的（`ALinkAboveTheCommonAncestorIsTheMachinesNotTheBranchs` 守著）。
    - `--baseline` 走 `LinkOnTheWayToFile(cwd, …)`（含檔案本身），排在 `File.Exists` 前面；讀檔改用 `ReadAllTextBounded`。
    - **F205 在 `action.yml` 的 Run audit**：CLI 啟動時目前目錄已經是解析過的路徑，看不出來，所以從 `$GITHUB_WORKSPACE` 往內對
      working-directory 的每一段問 `[ -L ]`（Git Bash 也認 junction，2026-12-26 實測），印 `::error`、`exit=2` 寫進 output、
      不跑稽核、step 本身 `exit 0`（最後的 Enforce gate 才讓 job 紅，中間幾步走「CLI exit 2、沒有報告」那條路）。⚠ **那一步不准寫 `working-directory:`**（2.6.1）：寫了的話 runner 在腳本開始前就切進那個資料夾，檢查變成先用後查（2.6.0 發版後的自動安全審查抓到；連結指到網路分享時，Windows runner 在檢查前就連出去了）。現在從 workspace 開始跑、查完才 `cd`；進不去的資料夾同樣 `exit=2`。`TheAuditStepEntersTheWorkingDirectoryOnlyAfterTheLinkCheck` 釘住寫法（harness 不照 `working-directory:` 切資料夾，所以行為上測不出先後）。
      排在 `::stop-commands::` 之前，註記才會生效。路徑**逐段照字面走**：``、`.` 略過、`..` 退一層（退之前走過的每一段都已確認不是連結，所以照字面退就是實際那一層）；絕對路徑從它自己的根開始走（Windows 上 `/d/…` 先換成 `D:/…`）；只有落在 workspace 裡的那幾段才問 `-L`，外面是機器自己的。Windows、macOS（`RUNNER_OS`）比前綴不分大小寫。⚠ 提交後的安全審查抓了兩輪：第一版看到絕對路徑就整個不管（workflow 寫 github.workspace 加 /app 很常見），第二版照字面比前綴，`real/../app`、`a//app` 繞得過去。`AnAbsoluteWorkingDirectoryInsideTheWorkspaceIsCheckedToo` 守著（把 `..` 改回停下來會紅）。
    - 變異驗證是**逐處分開**做的（2.6.0 改成拒絕之後重做一次）：四個點（root、輸出、baseline、action 的 `-L`）各自拿掉，各紅一條。
- **`Growth.Of` 在 macOS 退回牆鐘時也要在鎖與「不准整理」裡面量**：第一版只在讀得到執行緒 CPU 時才隔離，
  macOS 的 CI 把 `ALongTargetTypeIsNotQuadratic` 量成 1.68（大的那一輪在計時裡整理記憶體）。
- **複雜度用 `Growth.Of` 守，不看時鐘**（抄 XamlA11y 的 `Kit.Growth`）。⚠ 只有 F2、F29 那兩條做過變異驗證；
  其餘的大小沒有逐條證明抓得到原本的二次方。
- **F27、F28 在 2.5 修了，方式是「上限 → 不知道」與「同一組只記一次」，沒有加退出碼。**
  - F27：一個元素在一次 `GradeChain` 裡「狀態數 × 模板裡放內容的層數」超過 `Auditor.MaxGradedStatesPerElement`（1024）
    → 記一筆 `too-many-states`（開放集的新原因，minor），整組不評。數字是語料量的：25 個公開專案最大 33
    （MahApps `MultiSelectionComboBox` 11×3），所以真實專案碰不到。⚠ **不要改成「評前 1024 個」**：後面那些狀態的
    fail 會藏在一份看起來完整的報告後面。⚠ **用展開前的狀態數乘層數**，不要先把 `Expand` 跑完再數 —— 那一步就是要擋的量。
    不加退出碼：那些元素進覆蓋率的分母，整個專案都是這種樣式時由覆蓋率下限變成 exit 3（退出碼表是凍結面）。
  - F28：同一次 `GradeChain` 裡同一個（原因, 值）只記一次，收在 `Unres` 那一層（`_chainOnce`，`GradeChain` 包一層設定再還原）。
    ⚠ **不要改成每個呼叫點各包一次**：記錄點散在十幾個地方，漏一個不會有測試紅。`Unres(Resolved)` 要在
    `_translucentOverNothing++` **之前**去重，不然求救指引的那個計數照樣算重複。
    unresolved 會變少、覆蓋率會變高（重複的拿掉），開 `--fail-on-new-unresolved` 的人會看到「已還債」—— CHANGELOG 的 Upgrading 有寫。

## 技術債（留帳）

- **`baselines/*.json` 在 2026-10-23 依 1.0 重凍過一次（當時四份）**（schemaVersion 6，帶 `exitCode`）。
  重凍前四份都是紅的，每一個差異都歸因到 commit（逐 commit 重播 v0.6.1 之後的 82 個 src commit），
  寫在 `docs/歸檔/XamlContrast-快照變動說明.md`，維護者逐項看過、同意之後才跑 `-Update`。
  其中 `celflow.json` 早在 1.0 之前就是紅的（2026-08-26 實跑：`pairs` 期望 363 實得 353），
  原因是 CelFlow.WPF 在 2026-08-18 改過四個 XAML 檔，不是工具的回歸；這次重凍一併吸收。
  2026-08-28 CelFlow 改名 ZeroCel，腳本已改指 `D:\應用程式\ZeroCel\frontend\ZeroCel.WPF`
  （快照名稱沿用 `celflow.json`）；找不到專案時會紅字點名並繼續。
  這段歷史暴露了 `verify-baselines.ps1` 的結構性弱點：**受測對象是活在 repo 外、會自己演化的
  專案**，紅燈分不出「工具行為變了」與「被稽核的 App 改了」。
  **1.5 做掉了那兩條修法的第二條**：`-Update` 會寫一份對象指紋（`baselines/<name>.project.txt`：
  專案路徑、git commit、每個稽核輸入檔的 SHA-256 前 16 碼），驗收時重算再比，所以腳本現在自己說得出
  「對象沒變 → 差異來自工具」或「對象也變了 → 這些檔案動過」。另有 `-UpdateFingerprint`（只補指紋、
  不動快照，且只在數字一致時才寫）。第一條（把 XAML 複製進 repo 當固定素材）沒做也不打算做 ——
  那會變成另一份要維護的複本，而公開語料（`verify-corpus.ps1`，釘住 commit）已經補上「固定素材」這個需求。
  2026-11-15：第四格（ZeroCel）的專案已不在本機，那一格與 `baselines/celflow.json` 一併移除 ——
  **永遠紅的守門員等於沒有守門員**。
  **1.6 補上指紋的第二半：`tool-commit`／`tool-dirty`（凍結這份快照的工具版本）。**
  只記受測對象時還差一步 —— 對象沒變、數字卻差了，腳本說得出「差異來自工具」，卻說不出是從哪一版開始差的。
  2026-11-16 實際踩到：指紋顯示 Kindling 一個位元都沒改，而 `Themes/DarkTheme.xaml` 的行號整批 +2，
  要重建一份 1.5.0 實跑才查得出那份快照是用 1.5.0 發版前的建置凍的（位移在 1.5.0 就已經是對的）。
  現在那一行直接給 `git log <tool-commit>..HEAD -- src/`。⚠ **推論「對象沒變 → 差異來自工具」是對的，
  但「差異來自這次的改動」不是** —— 快照可能是上一版發版前凍的。
  ⚠ 在判定之前**不要習慣性跑 `-Update` 蓋掉**——那正是這套機制要防的事。
- **`verify-baselines.ps1` 進不了 CI**（路徑寫死 `D:\應用程式\...`，且那三個是未發佈的
  App）。所以它是「發版前本機關卡」而不是「每次 push 的關卡」，外部貢獻者跑不了
  （CONTRIBUTING 已明講）。RELEASING.md 把它列為發版前提，實務上要記得它可能因上面那個
  原因紅燈。
- **已知盲區（明文不做，不是 bug）**：跨元素相關聯的觸發器、文字疊在兄弟圖片上、同型別有多個互相競爭的
  全域隱含樣式、重畫的 `TargetName` 不在字底下那一疊上、模板裡的 `Image`／帶 `Opacity` 的兄弟、
  畫在內容後面的兄弟（那是蓋住字）。1.5 處理掉兩條（VSM 狀態顏色**有計數器了**、隱含樣式**每個元素都解析**），
  1.6 一次做掉四條（隱含樣式的**觸發態**、模板裡哪一層畫底、模板裡的**兄弟**背板、
  觸發器重畫模板內部那一層）。收到相關 issue 時先確認是不是這幾條。
  1.10 新增四條明文盲區（都在「字串內容」那一節）：`Content="{Binding}"`（分不出字串與子樹）、
  框架的預設模板、C# 在執行期合併的字典、**字色純粹靠繼承的文字元素**
  （有自己的樣式的那種記 `inherited-foreground`，連樣式都沒有的那 7351 處還沒計）。
  1.11 把第一條從「維持宿主的字色」改成點名（`bound-content`），並且把「透明色票被當成讀不懂」整個修掉
  （見色盤偵測那一節）。新增一條明文盲區：**畫面檔的區域 brush 作用範圍是整個檔不是子樹**
  （MaterialDesign 的 `DataGrids.xaml` 三顆按鈕各自把 `MaterialDesign.Brush.Primary` 換成不同的顏色，
  現在先出現的那一個贏，三筆裡兩筆是編的）。要做對得按行號區間收範圍（同隱含樣式的 `ScopeOf`），
  而且色盤的區域層要從「每檔一份」變成「每個範圍一份」—— 在 ROADMAP，會動到計數，不夾帶在別的修正裡。
- **觸發器條件是「App 自己的旗標」時會報出執行期不存在的組合**（明文盲區，1.0 就在，1.6 只是變多）：
  ScreenToGif 用 `<Condition Property="DarkMode" Value="True"/>` 分深淺兩套字色，工具不知道那個屬性與主題相關，
  於是兩個狀態各對兩欄各評一次 —— 黑字配深色底、白字配淺色底各一筆。猜屬性名就違反「不猜」，所以照報，
  使用者用壓抑註解處理。1.5 在具名 Style 上就已經這樣（screentogif 的 baseline 本來就有 7 筆），
  隱含樣式接上逐狀態路徑之後同一個形狀變多。
- **C# 色盤的「第一個是深、第二個是淺」是假設**（`PaletteDetector.CsTuple`，源自 Kindling
  的寫法）。config 的 `csharpPattern` 可以繞過，但自動偵測那條路仍寫死這個順序。
- **`.editorconfig` 刻意不設 `end_of_line` / `charset`**：既有檔案是 CRLF，強制成 lf 會逼出
  一次全 repo 的行尾重寫。要收斂請先加 `.gitattributes`（參考 PolyMigrate）、
  一次性正規化，最後才打開這兩項——不要夾帶在別的變更裡。
- `docs/論文相關/` 在 `.gitignore` 裡，是私人筆記，不是這個工具的產出。

## 開工慣例

- **改了稽核邏輯** → `dotnet test` + `verify-baselines.ps1`。三個專案的計數變動要能解釋，
  解釋不了就是回歸。
- **改了 console 輸出**（包含只是換個字）→ `verify-readme-sample.ps1`，不一致就 `-Update`
  重貼並把 README 的 diff 一起 commit。CI 會擋，但本機先看一眼省一趟。
- **改了 JSON 輸出的形狀** → 同一個 major 內只能新增（現在是 2.x）：`docs/report.schema.json` 與 `JsonReportContractTests` 的形狀表
  一起加（`schemaVersion` 不動）；改名或刪除要等下一個 major（3.0）。並確認 `action.yml` 裡那幾段 `jq`
  （行內註記、SARIF 路徑改寫）還讀得到欄位（`ActionContractTests` 會驗）。
- **改了 `action.yml`** → input 一律經 `env:` 進 run 區塊，不直接 `${{ }}` 內插；布林／列舉 input 在
  Validate inputs 那一步驗。`ActionContractTests` 用 bash 實跑 step（dotnet／xamlcontrast 換成 stub）。
- **新增任何「這組可以放過」的邏輯**（豁免／過濾／跳過）→ 一定要有計數器 + 回歸測試。
  開發期間這個工具產出過八份「看起來很健康但是錯的」報告，每一份現在都是一個測試。
  問自己：這條新邏輯有沒有可能讓一個真實問題從報告裡消失？
- **收尾**：動了功能面 → 兩份 README 都要同步（中英版曾經一份寫十七條規則、
  另一份只列十三條）；重大決策記進這份 CLAUDE.md、workaround 留技術債帳。
