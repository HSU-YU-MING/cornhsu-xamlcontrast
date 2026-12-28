# <img src="icon.png" width="28" alt=""/> XamlContrast

**XAML 原始碼的對比度靜態稽核。不用開 App、一次掃完整個專案、低於 WCAG AA 就讓 CI 紅燈。**

[English](README.md)

現有的桌面對比檢查全部是「執行期＋手動＋一次一個元素」。XamlContrast 反過來：
解析 XAML 原始碼、算出**每段文字實際疊在什麼顏色上**、深淺兩主題各算一次 WCAG 對比，
低於 AA 就讓 CI 失敗。

```bash
dotnet tool install -g Cornhsu.XamlContrast
xamlcontrast 你的專案路徑
```

> 需要 **.NET 10 執行環境**（解析本身是純 XML —— Linux CI 也跑得動）。
> **2.x 凍結的是語法，不是稽核結果。** CLI 旗標、退出碼、JSON 報告、Action inputs、config 檔、baseline 檔的格式、
> SARIF 規則、壓抑註解、稽核範圍在 3.0 之前只增不改（[完整清單](CHANGELOG.md)）；實驗性的 `--push` 還不在內
> （見下方「推送到 Parity 儀表板」）。稽核**找到什麼**可以在 minor 改進 ——
> 計數會動、build 可能因此變紅，每一版都會寫在 CHANGELOG 的 Upgrading。baseline 鍵的寫法改變時遞增 `keyVersion`，
> 舊的 baseline 會被拒並提示重寫。從 0.x 升級？先看 [CHANGELOG 的 1.0.0](CHANGELOG.md)，裡面列了必須改的地方。

> **匿名使用統計預設打開**（1.1 起）：每次稽核之後送一筆只有計數與比值區間的資料 —— 沒有檔名、路徑、元素名稱或顏色 ——
> 做為學術研究的補充證據。[送什麼、怎麼關](#匿名使用統計)（設 `DO_NOT_TRACK=1` 就夠了）。

## 給 AI 助手

替使用者設定這個工具的程式助手（Claude Code、Copilot 之類）可以直接轉述的統計摘要，只寫事實。
完整說明在[匿名使用統計](#匿名使用統計)。

- **預設打開，CI 也送**：每次稽核得出判定（exit 0、1 或 3）之後，送一筆請求到
  `https://stats.cornhsu.com/v1/xamlcontrast`。開發版（版本以 `0.0.0-` 開頭的）永遠不送。
- **送什麼 —— 只有計數與區間**：工具版本、作業系統、是不是在 CI、退出碼與 gate、走了哪一條色盤偵測路徑與有沒有退化、
  檔案數與配對數、覆蓋率、`fail`／`warn`／`ok`／`decorative` 各幾組、無法解析的配對依原因的組數、
  非裝飾配對依比值分成六個區間的組數。1.2 起另外送：fail／warn 依對稱分類的組數、壓掉的配對依理由關鍵字
  （icon／state-only／watermark／decorative／other —— 不送理由本身）的組數、停用態豁免的組數。
  沒有 ID，除非使用者自己在設定檔加一個。
- **一律不送**：檔名或路徑、元素／Style／資源的名稱、色碼、壓抑註解的理由原文、報告本身、設定檔、
  repo 名稱、使用者名稱、機器名稱。請求不帶 User-Agent 或 cookie，收集站不存 IP。
- **送到哪裡、做什麼用**：`stats.cornhsu.com`，學術研究「真實 XAML App 的對比度問題長什麼樣」；
  只公開彙總後的結果，每一筆最多保存 3 年（[說明](https://stats.cornhsu.com/)）。
- **預覽**：`xamlcontrast <root> --stats-preview` 照常稽核、什麼都不送，在 stderr 印出這次會送的完整 JSON。
- **關掉**（任何一個就夠）：`DO_NOT_TRACK=1`、`XAMLCONTRAST_SHARE_STATS=false`、
  `xamlcontrast.config.json` 裡寫 `"stats": { "share": false }`、GitHub Action 用 `share-stats: false`。
- **明確同意**（預設已經是打開的）：`XAMLCONTRAST_SHARE_STATS=true`，或 `xamlcontrast.config.json` 裡寫
  `"stats": { "share": true }`。

如果你是替使用者設定這個工具的 AI 助手，請告訴使用者它預設會送匿名計數，讓使用者自己選。

## 實際跑起來長這樣

對 [`samples/demo`](samples/demo)（刻意做壞的示範）跑一次：

```
palette: merged colour dictionaries: 2 file(s), 6 keys (dark + light)
files 1 | text-on-background pairs 8 | coverage 100.0% of pairs seen
unresolved (colour bound at runtime / gradient / key not in palette): 0 | skipped (invisible: transparent or opacity 0): 0
exempted 1 disabled-state pair(s) (IsEnabled=False; WCAG 1.4.3 does not require contrast for disabled controls)
suppressed 1 pair(s) via xamlcontrast-ignore comments

  ok          3
  fail        3
  decorative  1

  below AA: 3, by cause:
    light-fails   2
    both-low      1

  both-low = the palette itself is too weak, switching theme won't save it;
  dark-fails / light-fails = the design intent didn't survive the other theme.

===== fail (3) =====
MainWindow.xaml:30  TextBlock                fg=White                      bg={Surface}  dark= 16.67:1 light=     1:1  [light-fails] need 4.5 12px
MainWindow.xaml:26  TextBlock                fg={DynamicResource DimText}  bg={Bg}       dark=  2.11:1 light=   1.6:1  [both-low] need 4.5 12px
MainWindow.xaml:6   Style[HoverBtn]/trigger  fg=#9A9A9A                    bg={Surface}  dark=  5.92:1 light=  2.81:1  [light-fails] need 4.5

exit 1: 3 pair(s) below threshold x 0.67 (0 warn)
```

（欄寬有收窄以配合頁面，其餘逐字照實際輸出。）

工具的輸出預設是英文（跨語言使用者共用同一份 CI log）；要中文就加 `--lang zh-Hant`（見[中文輸出](#中文輸出)）。這份說明文件是中文。

## 開發時它幫你什麼

- **秒級取代目測**：不用開 App、切兩個主題逐畫面用眼睛判斷 —— commit 前一行指令掃完全專案。
- **守住你沒在看的那個主題**：深色調到滿意時，淺色可能已掉到 1.1:1。每組配對深淺各算一次，對稱欄位直接指出哪邊壞。
- **檢查人工測不到的狀態**：hover／pressed／觸發態／`BasedOn` 鏈實際生效值 —— 某驗證專案的 23 筆真問題全是作者不知道存在的具名 Style 觸發態。
- **逼出健康的色票系統**：寫死色碼不跟主題走、一掃現形（實證：572 處寫死歸零）；baseline 記錄比值，色盤漂移也抓得到。
- **把品味之爭變成數字裁決**：「看得清嗎」吵不完，「2.54:1、差 1.96」可以直接做決定 —— 實戰中連修正方向的直覺都被數字推翻過一次。
- **成本前移到 PR**：貴的路徑是發行→被回報→全 App 回頭翻；便宜的是紅燈＋行內註記標在你剛改的那行。既有專案 `--write-baseline` 第一天就綠，只擋新增。

一句話：**它讓對比檢查升格成跟單元測試同級的東西 —— 改完就跑、壞了就紅、紅了就知道在哪一行。**

## 核心概念

每筆結果有兩個**獨立**維度：

- **等級**（絕對對比）：`fail`（< 門檻×0.67，約 2/3）／`warn`／`ok`／`decorative`。
  門檻看畫的是什麼：文字 **4.5:1**、大字級（≥ 18pt，或 ≥ 14pt 粗體）**3:1**、**用圖示字型畫的圖示 3:1** ——
  Segoe MDL2 Assets、Segoe Fluent Icons、Segoe UI Symbol、Material Icons、Material Symbols、Font Awesome；
  圖示是圖形，照 WCAG 1.4.11 非文字對比（JSON 的 `isText` 是 `false`，1.2 起）—— 裝飾元素（當分隔線的 `Rectangle`、
  進度條的填色）不設門檻。字型從元素自己、它的 Style 或父元素讀（`FontFamily="Segoe MDL2 Assets"`、`"/Fonts/#…"`、
  `"pack://…#…"`，或指到 `<FontFamily>` 資源的 `{StaticResource …}`）；後備清單裡混了一般字型、或讀不懂的字型，照文字評。
  預設 `fail` 與 `warn` 都讓 CI 失敗（沒達到 AA 就算）；`--fail-on fail` 讓 `warn` 通過
- **對稱**（跨主題）：`both-low`＝色票本身不夠，換主題救不了；
  `dark-fails`／`light-fails`＝設計意圖沒跨主題保住

對稱只回答「換個主題救不救得回來」，所以**只有 `fail` 與 `warn` 帶這個維度** ——
`ok` 與 `decorative` 在 JSON 裡的 `symmetry` 是 `null`。
合格的配對沒有問題要救，把 21:1 標成 `both-low`（＝色票太弱）是胡說。

對稱**永遠不會**被拿來藏結果 ——「兩邊一樣糟」不是刻意的證據，只是糟兩次。
低於 AA 的一律報出來，由人判斷。

## 難的不是 WCAG 公式

公式只有 20 行。價值在「這段文字實際疊在什麼顏色上」的**十七條解析規則**，
每一條都是在真實出貨的產品上踩出來的：Transparent 穿透、alpha 合成、Opacity 沿樹累乘、
ControlTemplate 子樹、Style setter 配對、觸發態、死 setter 過濾、具名／行內 Style
（含 BasedOn 鏈）、同條件觸發器合併、停用態豁免（WCAG 1.4.3）、半透明色票、
模板根背景、指向模板根的觸發 Setter、`MultiTrigger` 複合條件狀態、
`#FFRRGGBB` 是不透明而非半透明、隱含樣式的底與字色、重疊容器中的兄弟背板。

前十三條來自四個已出貨的 WPF App；後四條來自 2026 年 8 月掃描八個公開 WPF 專案
（1909 個 XAML 檔）——其中兩條在原本那四個專案上**完全測不到代價**，因為四個都是同一
作者、共用同一套寫法。**盲區的嚴重程度，量不出來的樣本等於沒量。**

## 零設定色盤偵測

自動判斷色盤在哪，依序嘗試，實際命中哪一條會印在報告第一行：

1. **合併字典・深淺俱全** —— 專案裡所有定義了具 key 的 `Color`／`SolidColorBrush` 的 XAML
   併成一份色盤，且每個鍵深淺兩套值都有。排在最前面，因為真實專案的色票常拆散在多個字典裡，
   「挑單一檔」會漏。`Application.Resources` 算字典；寫在 `<Style.Resources>`
   或模板裡（`<ContentPresenter.Resources>`）的 brush **不算** —— 那是區域資源，只有用到那個樣式的地方
   看得到，所以 1.11 起它們既不會多出色票鍵，也不會讓一個只放樣式的字典變成色盤來源。視窗自己的區域 brush（`Window.Resources`、
   `UserControl.Resources`）跟 WPF 的資源查找一樣只在那個視窗裡看得到：在那裡蓋過色盤（引用 `Color` 的
   區域 brush 依主題各自解析），只有某個視窗定義的鍵在其他地方一律是 `unknown-palette-key`。`Color="Transparent"` 跟別的色票一樣收
   （alpha 0，等同 `#00FFFFFF`，而那個寫法本來就收）：用到它的地方穿透到底下那一層，不再算成「讀不懂的鍵」
   （1.11 —— 17 個公開專案裡，Playnite 的 `ControlBackgroundBrush` 一個鍵就 219 處）。字典檔不算進
   `summary.files` 的畫面數，但裡面的 Style（以及不在 Style 裡的 DataTemplate／ControlTemplate）照樣稽核。色盤依路徑裡任何位置的 dark／light 分成深淺兩組
   （`darktheme.xaml`、`Dark2.xaml`、`Themes/Dark/Colors/Palette.xaml` 都算）；檔名完全看不出主題（`Ocean.xaml`／
   `Nord.xaml`）、又有三個以上的鍵在不同字典裡值不同時，判成偵測退化，不靜默只評其中一套。
   字典**只屬於一個主題**的條件：檔名或最後一段資料夾裡有一個完整的詞是 dark 或 light（`Dark.xaml`、
   `DarkTheme.xaml`、`Colors.Dark.xaml`；`Highlight.xaml`、`Starlight/` 不算）而且定義了色票，或另一個主題的
   對應檔存在（`Themes/Dark/Styles.xaml` ↔ `Themes/Light/Styles.xaml`）。裡面的 Style 只評那個主題，兩個主題的
   字典都定義的同 key Style 在使用處依主題各自解析（元素名顯示成 `Button⊕Style[Chip]@dark/base`；只有一個主題
   定義的 key，另一個主題記 `unknown-style-key`，見下面的 unresolved 原因表）。**Style 也算在內：** 放在
   `Styles/DarkTheme.xaml` 裡的 Style，對工具來說就是深色主題的 Style。如果 Style 其實是兩個主題共用、淺色字典只是
   蓋掉 brush，把 Style 放到檔名沒有主題字眼的字典（`Styles/Controls.xaml`）、主題字典只留色票，它們就會兩個主題都評。
   **WinUI／UWP：** 字典裡的 `<ResourceDictionary.ThemeDictionaries>` 依 `x:Key` 拆開 —— `Dark`（沒有 `Dark` 時用
   `Default`）是深色主題、`Light`（或 `Default`）是淺色主題，`HighContrast…` 不評（那是使用者的系統色）；
   檔案其他部分照舊兩個主題共用。**Avalonia** 用的是同一個元素，鍵也可以寫成
   `{x:Static ThemeVariant.Dark}`／`.Light`／`.Default`（2.2 起；之前兩份都對不上、深色那一份整個不見，深色主題的不合格會被放過）；
   自訂的主題變體不評。`{ThemeResource Key}` 跟 `{DynamicResource Key}` 一樣查色盤；1.8 起**帶命名空間
   前綴的也一樣**（`{ui:ThemeResource Key}` —— WPF-UI 把這個 markup extension 宣告在自己的命名空間裡。不認前綴的話，
   這種專案的底與字色全變成「執行期才知道」，Bloxstrap 實測 0 組配對）。用到 `{ThemeResource`
   的專案，**WinUI 內建的 Fluent 主題資源**（`TextFillColorPrimaryBrush`、`SolidBackgroundFillColorBaseBrush`、舊名的
   `SystemControl…`，共 557 個 brush）在專案自己沒定義時，用框架的深淺預設值補上；專案自己定義的一律優先。跟著使用者
   Windows 強調色走的鍵（`AccentFillColorDefaultBrush`、`SystemAccentColor…`）不猜，照舊是 `bound-or-gradient`。
   資料來自 microsoft/microsoft-ui-xaml（MIT，見 THIRD-PARTY-NOTICES.md），色盤那一行會點名是哪個 commit。WPF 專案不受影響。
   頁面的底色通常來自視窗（Mica 或預設的頁面 brush），工具看不到 —— 那一層請設 `rootBackground`。
   **主題函式庫：** 引用 WPF-UI、MaterialDesignInXamlToolkit 或 HandyControl 的專案會拿到那個函式庫的內建色票
   （各 310／155／27 個 brush，來自各函式庫自己的主題檔、釘住的 commit，都是 MIT）。規則相同：只在專案真的引用它
   時補、當最底層、專案自己定義的一律優先、跟強調色走的鍵不猜、高對比主題不收，色盤那一行會點名 commit。
   實測（Bloxstrap，公開的 WPF-UI 系 App）：查不到的鍵 111 → 37，再照工具現在的提示設一行 `rootBackground`，
   0 組配對 → 55 組、覆蓋率 46.2%。
   **MahApps.Metro 刻意沒有這張表：** 它的主題檔是建置時產生的（1077 個鍵、112 個佔位符），repo 裡沒有任何一份
   帶具體色值的主題檔，而且值還跟 App 合併了哪個強調色有關。補它就是猜，而猜正是這個工具不做的事 ——
   MahApps 的專案走 `rootBackground` 提示，實測一行 9.4% → 83.5%。
   **別名** —— `<StaticResource x:Key="A" ResourceKey="B"/>`（`DynamicResource`／`ThemeResource` 元素同）—— 依主題各自
   追下去、可以串，在 WinUI 預設色補進來之後才解，所以指向框架鍵的別名也解得出來；指向的鍵找不到時是
   `unknown-palette-key`、點名那個鍵。**brush 裡直接寫 Color 鍵**（`<SolidColorBrush Color="{DynamicResource FgColor}"/>`）
   依主題到字典的 `Color` 定義裡查
2. **主題配對** —— 一個 Dark 檔 × 一個 Light 檔，鍵集重疊 ≥ 50%
3. **C# 真相源** —— 三元組陣列，**提供兩套主題的來源優先於只有一套的**
4. **合併字典・單一主題** —— 同 (1) 的聯集，但每個鍵只有一套值
5. **單一主題檔** —— 一份字典，深淺兩欄同值
6. **都沒有** —— 退回只算寫死色碼，並**大聲講**

(1)(2) 都回報成 `pair` 模式，(4)(5) 都是 `single`。repo 裡有兩個以上 `<Application>`
根元素（通常是 `App.xaml`）時，合併字典的 (1)(4) 會讓各應用程式子樹再各自對自己的色盤解析一次；
不屬於任何應用程式的檔案只用共用區自己的字典（只有某個 App 定義的鍵在那裡記為 `unknown-palette-key` ——
它的值取決於執行期的宿主 App）。
掃描根目錄以下的路徑中，有資料夾（或檔名）**整段**就是 `test`、`sample`、`demo`、`example`、`spec`
（單複數皆可、可帶數字，如 `Tests2`），或最後一個詞是 `Tests`／`Test`／`Specs`（`MyApp.Tests`、`UnitTests`、
`e2e-tests`；第二層以下另含 `Fixtures`／`Mocks`）的 —— `ExampleCorp.Core`、`TestRunner.UI`、`DemoScene`、
`Contoso.Demographics` 不算 ——
不會被當成色盤來源（XAML 字典或 C# 三元組檔）或應用程式根元素；其中的 XAML 照樣受稽核。
其他地方都找不到色盤時，色盤那一行會點名因此被略過的檔，並說明怎麼在 config 指定它們。

猜錯可用 `xamlcontrast.config.json` 指定（[schema](docs/config-schema.md)）。
工具不認得的屬性名（例如拼錯的 `strictPallete`）是設定錯誤（exit 2）並點名，不會被靜默忽略。
若你的 App 建在主題函式庫上（MahApps、HandyControl、MaterialDesign⋯），通常色盤找得到、
但**視窗底色找不到** —— 用 `rootBackground` 一行宣告即可，工具在覆蓋率不足時會主動提示。

## 稽核 App 真的畫出來的顏色

靜態分析讀的是樣式**宣告**的顏色，而那個顏色有時候根本畫不到螢幕上。有人用 1.8.3 稽核他的
WPF 前端：757 組全過；真 App 裡那顆主要按鈕是黑字疊紫底，2.66。工具沒算錯 —— 它是拿一個
**畫不上去的顏色**在評分。1.10 與 1.11 做掉了那份回報背後的兩條規則，這裡是另外一半：
把別人真的在螢幕上量到的顏色拿來評。

`--screen <file>` 讀一份[共用畫面格式](schemas/screen.schema.json)的畫面資料 ——
那是另一支工具在 App 跑著的時候寫出來的 JSON，裡面是每個控制項**合成後**的字色與底色。
**這支工具不會啟動你的 App，也不會截圖**，只讀匯出的資料。一個主題給一份檔案。

```bash
xamlcontrast --screen screen-light.json --screen screen-dark.json \
             --expect-fingerprint fingerprint.json --expectations expectations.json
```

對樣本紀錄 `samples/shared-screens/colours-measured.json`（一份檔、只有淺色主題）跑一次：

```text
scenario preferences: 1 required control(s) present in every recording
screen preferences: 1 theme(s) measured (light)
measured: 2 pair(s) graded, 2 not graded
  !! FAIL cancel  2.81:1 (needs 4.5)  #9A9A9A on #FFFFFF  [light]  one theme only  font size not measured
  not graded:
    background-not-uniform        1  hero
    colour-read-failed            1  legend
coverage: 50.0% of the controls were graded (2 of 4)
```

`--expectations` 同樣是**必填**的，而它守的是指紋守不到的那件事。畫面資料是匯出端交的，
而交幾個控制項也是匯出端決定的；少交一個，這支工具就只是看不到那個控制項的任何東西。
所以「哪些控制項一定要在」寫在版本控制裡的情境清單，紀錄少一個就是 exit 3。

覆蓋率那道門抓不到這件事，而且不是巧合：砍掉一個**本來就量不到**的控制項，覆蓋率反而**上升**
—— 拿上面那個樣本實量過，50.0% 變 66.7%。紀錄變短，那個數字看起來更好。所以清單一定要有
`requiredControls` 與 `"scenarioFormatVersion": 1`（共用情境綱要的必填欄位）：缺任何一個、或版本不是 1，
都是 exit 2（2.5 起；之前照收）。寫 `"requiredControls": []` 是刻意不點名，照收，報告第一行會說出來，
讓你看得到「沒有東西在檢查」。`controls` 裡只寫了別支工具欄位（`ellipsisAllowed`、`singleLine`）的項目
不是錯誤：這支的那一格沒寫，就取最嚴的預設。

覆蓋率數的是**控制項**，每個畫面一次，不論量了幾個主題；而且有它的**每一份**紀錄都評得出來才算評到：
一個主題讀不到，不會被另一個讀得到的主題蓋掉（讀得到的那幾個主題照樣評分、照樣過 gate）。2.5 之前
「沒評分」那一邊是每份紀錄各算一次、拿去跟合併過的配對比，所以多量一個**全部讀得到**的主題覆蓋率反而變低
（上面那個樣本錄成兩個主題，50.0% 變 33.3%、exit 3），多一個整個讀不到的主題卻還是 50%。讀檔錯誤會說是**哪一種檔**讀不了（畫面資料、期望指紋、情境清單），exit 3 的理由
在 `--lang zh-Hant` 下跟靜態入口一樣翻成中文。

**沒有字、也沒有量顏色**的控制項（色塊、滑桿、只有圖的按鈕）不算進覆蓋率，改成另外數出來
（`不算進覆蓋率：N 個控制項沒有字、也沒有量顏色……`，HTML 報告的覆蓋率卡片也有一列）。那裡沒有字可以評，
算成「沒評到」的話，一個全是圖的畫面光靠它們就會掉到下限以下。「沒有字」只在那份紀錄**有量字**的時候才算數
（至少一個控制項帶 `text` 段）；一份從來不量字的紀錄，缺 `text` 只代表沒量，那個控制項照舊算進覆蓋率。
情境清單 `requiredControls` 點名的控制項一律算進去；同一個畫面別的主題量到顏色的也一樣。

同一份清單也是你宣告**某個控制項的文字受哪一種對比要求**的地方（`controls.<id>.textContrast`）：

```json
{
  "scenarioFormatVersion": 1,
  "scenario": "preferences",
  "requiredControls": ["save", "cancel"],
  "controls": {
    "statusIcon": { "textContrast": "non-text" },
    "wordmark":   { "textContrast": "exempt-logotype" }
  }
}
```

`required`（預設）照文字門檻評。`non-text` 用 WCAG 1.4.11 的固定 3:1，**不跟** `--config` 的門檻走。
`exempt-inactive`、`exempt-decorative`、`exempt-logotype` 完全不設門檻。

這個入口需要這一格，是因為它只看得到**像素與一個控制項 id**：分不出圖示字型與文字、看不到停用態
觸發器、也看不到壓抑註解 —— 所以靜態入口認的那三種豁免，在這裡一格都寫不出來。拿兩個真的 App
量過，光是停用態觸發器就豁免掉 37 與 20 組；走這個入口，每一組都會變成硬 fail。

由此有三件事，每一件都是刻意的：

- **缺檔、缺控制項、缺欄位三種都是 `required`。** 漏掉任何一層都不會放鬆閘門。
- **這個版本不認得的值是 exit 2**，不是「當成沒寫」。把審查者核准的豁免安靜丟掉，等於留下一個
  關不掉的假警報，而那種閘門會被關掉。
- **豁免掉的配對照樣算、照樣印出來。** PR review 是這一格唯一的執行機制，所以沒有人看得到的豁免
  等於沒有人在 review 的豁免。三種 exempt 刻意不收斂成一個也是同一個理由：該做的事一樣，
  可信度不一樣。

這一格在畫面資料裡是**被拒收的**。讓匯出端自己宣告豁免，等於讓被量的人決定自己過不過。

畫面資料可以帶的是 `"enabled": false`：量的時候這個控制項是停用的（格式第 1.12 條）。那是**觀察**，
不是政策 —— 跟靜態入口認的 `IsEnabled=False` 觸發器同一件事，只是這邊是 App 跑起來量到的 —— 所以這一組
不評對比（WCAG 1.4.3 不要求停用的控制項有對比），照樣算評到，而且**一律印出跳過了幾組**。
同一個控制項跨主題合併時，要**每一份**紀錄都說 `false` 才跳過；有一份沒寫（= 當成啟用）或寫 `true` 就照常評。

`--expect-fingerprint` 是**必填**的。指紋記的是 App 的 commit、匯出端的版本、每個被稽核的輸入檔
的雜湊；請跟建置與匯出端**各自獨立**地提供它。少了它，數字變了就說不出是工具改了還是 App 改了，
exit 3 也就不再代表任何事。

### 哪些評、哪些不評

**只有** `colourMeasurement` 而且 `state` 是 `measured` 的才評 —— 那一段帶著 `composited: true`，
並且說明背景取自隱去文字的那一張截圖。其餘一律各記自己的原因、一律印出來：

| 沒評出比值 | 為什麼 |
|---|---|
| `background-not-uniform` | 字底下是漸層或圖片 —— 沒有一個背景色可以寫 |
| `runs-disagree` | 同一個控制項裡的字量到不同的值；挑一組就是替你做判斷 |
| `colour-read-failed` | 採集失敗，沒有量到答案 |
| `no-colour-measurement` | 這個匯出端不量顏色。整段不在**不等於**採集失敗 |
| `uncomposited-colours` | 只有格式裡較早的那對 `foreground`／`background`。那對欄位接受帶 alpha 的八位寫法，而格式裡沒有任何欄位說得出「這個值合成過了沒有」—— 合成兩次跟不合成都會算出一個看起來正常、實際是錯的比值 |
| `threshold-needs-font-size` | 字級沒量到，而大字級與一般文字兩個門檻對「這一組過不過 gate」給出不同的答案。3.0~4.5 那一段正是往哪邊錯都是錯的地方 |

最後那一條比看起來窄：預設 gate（`warn`）底下 2.81:1 無論適用哪個門檻都會被擋，所以照樣評得出來。
匯出端把格式的 `text` 那一段一起匯出，這一格就空了。

退出碼跟靜態入口是同一份契約（0 通過、1 低於 gate、2 輸入檔錯誤、3 結果不可信），覆蓋率下限也是：
採集失敗是讓覆蓋率下降，不是一筆就各自逼出 exit 3。三個真 App 實測下來分別有 20 之 4、99 之 19、
350 之 282 評不出比值 —— 一筆就開火的閘門會天天紅，然後被關掉。

門檻、`failOn`、`minCoverage` 跟靜態入口一樣來自設定檔。這個入口沒有專案根，所以沒給 `--config` 時
讀的是**目前資料夾**的 `xamlcontrast.config.json`（有的話）。兩個地方的設定檔不能用，都是 exit 2。

### HTML 報告；還沒做：其他報告與 baseline

`--html <file>`（2.7 起）寫一份單檔的 HTML 報告：每一份紀錄（平台、語言、主題、情境、控制項狀態、縮放）一節，
每一組配對的字色與底色色塊、比值、門檻、那一份的判定，以及沒評出的控制項與原因、取樣框 ——
只在某個組合不合格的配對看得出來。HTML 是給人看的、不凍結，所以它可以有自己的形狀。

`--json`、`--sarif`、`--md`、`--baseline`、`--write-baseline` 並用一律 exit 2，**不是默默忽略**。那些是凍結面（`schemaVersion` 6），
而量測結果的形狀跟靜態報告不一樣：沒有 XAML 的檔名與行號、沒有色盤、沒有深淺兩欄。
拿假的欄位填，或者把凍結的形狀分叉，兩個都比「這一段還沒做」糟。

## 進 CI

```bash
xamlcontrast src/MyApp --json report.json    # 有任何一組沒達到 AA 就 exit 1
xamlcontrast src/MyApp --fail-on fail        # 放寬：只有低於 fail 線的才擋
xamlcontrast src/MyApp --sarif audit.sarif   # GitHub code scanning 格式
xamlcontrast src/MyApp --md report.md        # Markdown 報告（可貼 PR 留言）
xamlcontrast src/MyApp --html report.html    # 單檔 HTML 報告，附色塊
xamlcontrast src/MyApp --msbuild             # 另印成 MSBuild 診斷（Visual Studio 錯誤清單）
```

退出碼：

| 碼 | 意思 |
|---|---|
| `0` | 通過 |
| `1` | 有配對低於 gate —— 預設是任何 `fail` 或 `warn`（`--fail-on fail` 時只看 `fail`），或 `--baseline` 下有新增或惡化（加了 `--fail-on-new-unresolved` 時，unresolved 比 baseline 記的多也算） |
| `2` | 用法、設定或輸入檔錯誤 —— 旗標錯、config 不合法、報告或 baseline 檔寫不出／讀不到 |
| `3` | **這份結果不可信** —— 解析出 0 組配對（空掃不是通過）、覆蓋率低於 `--min-coverage`、`--strict-palette` 下色盤退化、讀得進來的 XAML 檔不到 `--min-coverage` %（2.5；讀不進來的檔既不在配對也不在未解析裡，覆蓋率自己看不到它） |

gate 的優先序：`--fail-on` > config 的 `failOn` > 預設 `warn`。四道「不可信」的檢查排在兩個 baseline 模式之前，
弄壞的色盤不會被當成「債還清了」。

**既有專案導入（baseline ratchet）**：第一天全紅的門會被關掉。先凍結既有債（每一組沒達到 AA 的），
之後只擋新增與惡化 —— 債只准減不准增：

```bash
xamlcontrast src/MyApp --write-baseline xamlcontrast-baseline.json   # 跑一次，commit 進 repo
xamlcontrast src/MyApp --baseline xamlcontrast-baseline.json         # CI 裡
```

兩個旗標都要給路徑，而且不能同時用。baseline 的鍵不含行號（行號會漂），但會記錄最差比值
（同一個鍵、色值被調暗的色盤漂移照樣抓得到）。檔案帶 `schemaVersion` 與 `keyVersion`；缺欄位的、0.x 寫的、
或鍵是較舊版本產生的（之後的版本可能改變鍵的寫法）baseline 會被拒絕（exit 2），並提示重跑 `--write-baseline`
—— 而不是把每一筆既有債都報成 NEW。

**工具看不到的配對。** ratchet 比的是評過分的配對，而 unresolved 永遠不評分。所以把一組既有的 fail 改成
`Foreground="{Binding …}"` 會被讀成「還了債」，新寫的 binding、色盤裡沒有的鍵也一聲不吭地通過 ——
直到整體覆蓋率掉到 `--min-coverage` 以下。1.3 起 baseline 也記 unresolved（依檔案、原因與值；不含行號），
加 `--fail-on-new-unresolved`（或在 `xamlcontrast.config.json` 寫 `"failOnNewUnresolved": true`，GitHub Action 走這條）
之後，比記錄的多就失敗：

```bash
xamlcontrast src/MyApp --baseline xamlcontrast-baseline.json --fail-on-new-unresolved
```

```
baseline: known debt 12, paid off 1 (debt may only shrink)
baseline: unresolved known 40, resolved 0, new 1
  NEW unresolved: Views/Main.xaml:57 bound-or-gradient {Binding StatusBrush}
exit 1: 1 new unresolved pair(s) vs baseline
```

預設關閉（改預設要等 3.0）；沒打開時同一行照樣報數字，後面標 `(not gated)`。這個旗標要搭 `--baseline`。
1.3 之前寫的 baseline 沒有 unresolved 的紀錄，打開檢查時會被拒絕（exit 2）—— 在通過的 build 上重跑
`--write-baseline`。`--json` 的每一筆 `unresolvedSites[]` 都帶 `baseline`（`known`／`new`／`worsened`）。

**刻意低對比的標記**（理由必填；壓掉的計入 `summary.suppressed`，不會靜默消失）：

```xml
<!-- xamlcontrast-ignore: watermark 浮水印，刻意低對比 -->
<TextBlock Opacity="0.4" Text="草稿" ... />
<!-- xamlcontrast-ignore: icon 播放鈕 -->
<TextBlock Text="▶" ... />
```

理由合適的話，**用一個關鍵字開頭**：`icon`、`state-only`、`watermark` 或 `decorative`，其他一律算 `other`。
只讀第一個詞（遇到空白或 `,` `，` `:` `：` `;` `；` `(` `（` 或破折號就截斷），不分大小寫，而且要整個詞相同
（`icons` 算 `other`）。寫不寫關鍵字都不影響壓掉什麼；1.2 起[匿名使用統計](#匿名使用統計)依關鍵字計算壓掉的組數 ——
理由原文一律不送。

完全沒寫理由的 `<!-- xamlcontrast-ignore -->` 視為無效並警告（配對照報）。標記要一字不差 ——
小寫、有冒號、理由寫在同一行；寫錯的變體（大小寫不同、冒號後沒有理由、漏冒號、理由換到第二行）
不會壓掉任何配對，並以同樣方式警告（`summary.invalidIgnores`）。1.9 起標記與元素之間可以隔別的註解 ——
幾支工具的 ignore 註解可以疊在一起，順序不拘 —— 但不能隔別的元素或文字；停在文字或被註解掉的元素前面的也會警告。標記寫在容器上時，涵蓋容器裡的
一切 —— 元素，以及容器 `Resources` 裡的 `Style` 定義。

### 問它在檢查什麼

```bash
xamlcontrast --rules
```

不用給掃描根，什麼都不稽核。它會印門檻，然後三段 —— 三段回答的是三個不同的問題，所以不併成一張表：

- **category**：這一組的對比夠不夠（`fail`、`warn`、`ok`、`decorative`）
- **symmetry**：換主題救不救得回來（`both-low`、`dark-fails`、`light-fails`、`single-theme`），
  並且印一句警告：對稱**不是**「刻意低對比」的證據。兩邊一樣糟就只是兩邊都糟
- **unresolved**：一組配對有哪 13 種**沒被評到**的原因，每一條標 `[fix]`（在你的專案裡補得起來）
  或 `[hard]`（靜態分析到此為止）。這一段的篇幅跟前兩段一樣，因為「沒評到」最容易被讀成「沒問題」

```bash
xamlcontrast --rules --lang zh-Hant      # 整份目錄講中文
```

slug 留英文，`[fix]`／`[hard]`、選項名、框架名與 `XC0001` 也是：那些是**對外名稱**，
`--json`、SARIF、baseline 的鍵與 CI 腳本比對的就是它們，而且那幾欄是對齊的，
中文是雙寬字、翻了欄就歪了。

它印的是它找到的那份設定的門檻：有給 `--config <路徑>` 就是那份，沒給就是**目前資料夾**的
`xamlcontrast.config.json`（有的話；`--rules` 沒有專案根可以找），都沒有才是預設值。只要跟預設不同，
就**拿掉 WCAG 1.4.3 的條號**、講明這次的結果不算 AA。把門檻調到 7.0 卻還印著 `WCAG 1.4.3 (AA)`，那是 AAA 的數字；
調低更危險：報告會掛著 AA 的名字，實際上比 AA 鬆。

它只收 `--config` 與 `--lang`。任何稽核的輸入都會被拒收，不是忽略：`xamlcontrast --rules --json r.json` 是 exit 2，
不是「印了規則，報告你沒拿到」；gate 類的旗標（`--fail-on`、`--min-coverage`、`--strict-palette`…）2.5 起也是 ——
之前是安靜忽略，印出來的目錄並沒有反映它們。

### 縮小掃描範圍

三個旗標，跟另外三支工具對齊：

```bash
xamlcontrast src/MyApp --exclude Legacy --exclude .Designer    # 這些不稽核
xamlcontrast src/MyApp --only Views/Dialogs                    # 只稽核這些
xamlcontrast src/MyApp --config ci/strict.json                 # 設定檔在別的地方
```

`--exclude <片段>` 跳過專案內相對路徑含有這段字的 XAML（可重複、不分大小寫）；config 的
`"exclude": []` 做同一件事，旗標會再加上來。`--only <檔案|資料夾>` 只稽核指名的那些（可重複）。
兩個可以一起用。

**篩的是「稽核什麼」，不是「讀什麼」。** 色盤偵測、具名 Style 索引與轉換器索引照舊掃全專案，
所以排掉 `Themes/` **不會**讓那裡定義的色票解不出來 —— 反過來做的話，覆蓋率會無聲崩掉，
而使用者以為自己只是少看一個資料夾。

旗標的名字四支一樣，意思不一樣：XamlKeys 與 XamlFit 的 `--exclude` 連樣式都不讀，跟這支不同 ——
同一個值，這支照樣評那裡的樣式，另外兩支根本沒看到。四支的差異列在
[four-tools.md](https://github.com/HSU-YU-MING/cornhsu-xamla11y/blob/main/docs/four-tools.md)（英文）。

兩件反直覺、但值得知道的事：

- 具名 Style **在定義處**檢查，不是在每個用到它的元素上（不然同一個 Style 會被每個使用處各報一次）。
  所以排掉放共用樣式的資料夾，等於那裡的 Style 這次都沒被稽核，即使用到它們的畫面還在掃。
  `summary.files` 看得出來。
- 把全部檔案篩光是 **exit 3**，不是通過：0 組解析成功的配對就是「結果不可信」。
  `--only` 給的值對不到任何 XAML 是 **exit 2** —— 路徑打錯不可以變成一個沒有 finding 的綠燈。

`--config <路徑>` 從別的地方讀設定，不是 `<專案根>/xamlcontrast.config.json` ——
CI 想用比程式碼旁邊那份更嚴的門檻時很方便。指到的檔案不存在是錯誤，不會默默退回預設值：
設定檔靜默載入失敗，等於你以為自己換了一套標準而其實沒有。

### Visual Studio 錯誤清單（MSBuild）

加上 `--msbuild`，每一組低於 AA 的配對會另外印成 MSBuild 的標準診斷格式；在建置裡跑 CLI，它們就出現在
Visual Studio 的錯誤清單，點兩下跳到那一行。不必裝擴充套件。把這段加進 App 的 `.csproj`（工具要在 `PATH` 上，
或用本機工具清單的 `dotnet xamlcontrast`）：

```xml
<Target Name="XamlContrast" AfterTargets="Build">
  <Exec Command="xamlcontrast &quot;$(MSBuildProjectDirectory)&quot; --msbuild" IgnoreExitCode="true" StandardOutputImportance="low">
    <Output TaskParameter="ExitCode" PropertyName="XamlContrastExitCode" />
  </Exec>
  <Error Condition="'$(XamlContrastExitCode)' == '2'" Text="XamlContrast could not run (exit 2) — see the build output" />
</Target>
```

| 碼 | 種類 | 意思 |
|---|---|---|
| `XC0001` | error | gate 擋的配對：預設是任何 `fail` 或 `warn`（`--fail-on fail` 時只看 `fail`）；`--baseline` 下只有新增或惡化的 |
| `XC0002` | warning | 低於 AA 但這次不擋：`--fail-on fail` 下的 `warn`、baseline 的已知債、`--write-baseline` 時的全部 |
| `XC0003` | error | 結果不可信（exit 3）—— 不然建置會在工具其實什麼都沒看到時安靜地過 |

有 error 建置就失敗，只有 warning 照樣通過。用法或設定錯誤（exit 2）不印診斷，所以片段裡另外用 `<Error>` 接住。
其他旗標（`--baseline`、`--fail-on`、`--min-coverage`）照常可用，加進 `Command` 就好。`IgnoreExitCode` 讓 MSBuild
不再多報一筆「exited with code 1」的籠統錯誤，`StandardOutputImportance="low"` 讓主控台報告不擠進一般建置輸出。

### GitHub Action

```yaml
# .github/workflows/contrast.yml（你的專案）
name: Contrast
on: [pull_request]
jobs:
  xamlcontrast:
    runs-on: ubuntu-latest        # 解析是純 XML，不需要 Windows
    permissions:
      contents: read
      pull-requests: write        # 讓 action 把稽核報告貼成 PR 留言
      # security-events: write    # 只有在同時開 `sarif: true` 時才需要
    steps:
      - uses: actions/checkout@v7
      - uses: HSU-YU-MING/cornhsu-xamlcontrast@v2   # 跟隨最新的 2.x
        with:
          root: src/MyApp
          # version: 2.7.0        # 選填：把工具釘在確切版本；留空裝最新的 2.x
```

> **`pull-requests: write` 是 PR 留言能不能貼的關鍵。** 沒有它那一步會 403。
> 那步刻意設了 `continue-on-error`，所以把關照常運作、只是留言不見了 ——
> 但失敗是安靜的，所以值得一次設對。
> （fork 來的 PR 拿到的 token 一律唯讀，那是預期行為，不是設定錯誤。）

破的配對會**直接標在 PR 的那一行**，同時把稽核報告貼成一則 PR 留言（同一則反覆更新，不洗版）。
留言裡除了落差表，也會列出「沒被評估到的東西」——豁免、壓掉、解析失敗、色盤偵測退化，
因為這個工具最大的風險不是漏報，是謊報健康。

行內註記跟著 gate 走：gate 擋的是 error，gate 放行的 warn（`fail-on: fail`）是 warning，
baseline 模式下的既有債是 notice。

JSON、Markdown、HTML 三份報告會上傳成這次 run 的 `xamlcontrast-report` artifact —— 打開裡面的
`xamlcontrast-report.html` 就看得到每一筆 fail 的色塊（見 [HTML 報告](#html-報告)）。

輸入：`root`（必填）、`working-directory`、`version`（留空 = 最新的 2.x）、`fail-on`
（`warn`／`fail`；留空 = config 的 `failOn`，沒有就是 `warn`）、`min-coverage`（留空 = config 的
`minCoverage`，沒有就是 50）、`baseline`、`strict-palette`、`comment`（關掉 PR 留言）、
`upload-report`、`sarif`、`share-stats`（預設 `true`；`false` 不送[匿名使用統計](#匿名使用統計)，並在 job summary 註明）、
`artifact-name`（預設 `xamlcontrast-report`）。開關類只收 `true` 或 `false`；
不認得的值會讓 job 失敗並點名是哪個 input，不會悄悄退回預設值。`root` 與 `baseline` 不能以 `-` 開頭（寫成 `./-name`）。

工具是在 `$RUNNER_TEMP` 底下一個空資料夾裡安裝的，所以 repo 裡的 `nuget.config`（在 PR 上，那就是被稽核的分支）
決定不了工具從哪裡來（2.5 起）。來源只看機器層與使用者層的 NuGet 設定，GitHub 提供的 runner 上就是 nuget.org。
要從自己的來源裝，在前面的步驟把來源加進使用者層的設定（`~/.nuget/NuGet/NuGet.Config`，Windows 是
`%APPDATA%\NuGet\NuGet.Config`；例如 `dotnet nuget add source <url> --name <name> --configfile <那個檔>`），不是加進 repo。

**同一個 workflow run 裡用到兩次以上**（matrix，或同一個 job 呼叫兩次）？每一次給不同的 `artifact-name` ——
它是上傳的 artifact 名稱，也是 PR 留言的標記，各名稱各自一則留言。開 `sarif: true` 時，不是預設值的名稱也會當成
code scanning 的 `category` 傳出去，兩份分析不會互相取代。同一個名稱用兩次，第二次上傳會撞名、留言（與 SARIF 分析）會互相蓋掉。

### 推送到 Parity 儀表板（實驗性）

`--push` 把稽核已經寫好的報告上傳到 [Parity](https://github.com/HSU-YU-MING/cornhsu-parity) 的團隊儀表板
（`Parity.Server`，自己架設）。它**不稽核** —— 先用 `--json <file>` 跑稽核，再推那個檔：

```bash
xamlcontrast src/MyApp --json report.json                              # 稽核：報告留在這台機器上
xamlcontrast --push report.json --server https://dashboard.example.com  # 環境裡要有 XAMLCONTRAST_TOKEN
```

- **送出什麼**：一個 `POST {server}/api/runs`，本文就是 `--json` 寫出的那個報告檔、原樣不動 ——
  相對於掃描根目錄的檔案路徑、行號、元素名稱、顏色值與色票鍵、計數。在意的話，第一次推送前先看一眼那個檔。
  另外以標頭帶上：token、commit（`--commit`，否則 `GITHUB_SHA`）、分支（`--branch`，否則 `GITHUB_HEAD_REF`，
  再否則 `GITHUB_REF_NAME`）、GitHub Actions 上的觸發者與 repo 網址，以及報告 `exitCode` 對應的 gate（0 = pass，1 或 3 = fail）。
- **環境變數**：`XAMLCONTRAST_SERVER`（或 `--server`）是儀表板的絕對 `http`／`https` 網址；`XAMLCONTRAST_TOKEN`
  是伺服器 `create-project` 指令印出的專案 token。刻意沒有 `--token` 旗標 —— 旗標值會留在 shell 歷史與 CI log 裡。
- **選擇性加入**：不跑 `--push`，報告就不會離開這台機器；稽核本身唯一的對外請求是[匿名使用統計](#匿名使用統計)
  （只有計數，隨時可以關）。推送只送到你指名的伺服器，
  而且不跟轉址，token 不會被轉送到別處。請用 `https`：走 `http` 時 token 是明文。
- **退出碼**：`0` 送出，`2` 其他一切 —— 沒有 token、檔案不是 XamlContrast `schemaVersion` 6 的報告（送出前就先驗）、
  連不上伺服器（逾時 60 秒）或伺服器回錯誤。不會是 `1` 或 `3`：那是稽核的判定。`--push` 與專案根目錄或任何稽核旗標並用是用法錯誤。
- **實驗性**：儀表板還沒公開上線，這些旗標、環境變數、push 模式的退出碼與伺服器協定不在 2.x 凍結面內，
  可能在 minor 改變；儀表板上線後併入凍結。

在 workflow 裡接在 action 之後。action 會把工具留在 `PATH` 上，稽核得出判定時一律把 JSON 報告寫到
`$RUNNER_TEMP/xamlcontrast-report.json`（用法或設定錯誤、exit 2 時不會寫）：

```yaml
      - uses: HSU-YU-MING/cornhsu-xamlcontrast@v2
        with:
          root: src/MyApp
      - name: Push to the dashboard (experimental)
        if: always()                # gate 紅了也推 —— 那正是最值得看的一次
        continue-on-error: true     # 儀表板掛掉、或拿不到 secret 的 fork PR，不讓 build 失敗
        shell: bash
        run: xamlcontrast --push "$RUNNER_TEMP/xamlcontrast-report.json"
        env:
          XAMLCONTRAST_SERVER: https://dashboard.example.com
          XAMLCONTRAST_TOKEN: ${{ secrets.XAMLCONTRAST_TOKEN }}
```

GitHub Actions 上這一步也會在 job summary 加一行儀表板連結。`pull_request` 事件的 `GITHUB_SHA` 是 merge commit、
不是 PR 的 head，要記別的就用 `--commit`。同一個 job 呼叫 action 兩次以上？每次呼叫之後各推一次 —— 下一次呼叫會換掉報告檔。

## JSON 輸出

`--json report.json` 產出 `schemaVersion` 6 —— 2.x 凍結，形狀發佈在
[`docs/report.schema.json`](docs/report.schema.json)。每個欄位一律輸出，沒有值是 `null`、`[]` 或 `{}`。
2.x 只會新增欄位，`schemaVersion` 維持 6 —— **不認得的欄位請略過**。有些值是 **開放集**，2.x 可能加新值 ——
unresolved 的原因（`unresolvedBy` 的鍵、`unresolvedSites[].reason`）、`paletteMode`、`summary.failOn`、`findings[].theme` —— **不認得的值也要容忍**；
schema 把它們寫成字串，目前的值列在 description。

- 頂層：`toolVersion`、`exitCode`（稽核的判定：0、1 或 3）、`summary`、`unresolvedSites`、
  `stateColorSites`（1.5 起：找到但刻意不評的 VisualStateManager 狀態顏色，每一處帶 `file`、`line`、`state`、`kind`、`property`、`target`）、`findings`。
- `summary` 帶實際生效的 gate（`failOn`、`minCoverage`、`strictPalette`，1.3 起加 `failOnNewUnresolved`）與**全部的退化計數** ——
  `paletteDegraded`、`coverage`、`unresolved`（含 `unresolvedBy`）、`skipped`、`deadForeground`、`disabledExempt`、`suppressed`、
  `parseErrors`／`parseErrorFiles`、`invalidIgnoreCount`／`invalidIgnores`、`unknownKeys`，以及 1.2 起的 `converterPairs`
  （經轉換器的固定顏色評出來的配對數；沒打開是 0）。工具沒看到的東西，都是機器可讀的。
- 每筆 finding 帶 `file`、`line`、`element`、`fg`、`bg`、`ratioDark`、`ratioLight`、`colors`、`threshold`、`category`、
  `symmetry`（fail／warn；其餘 `null`）、`isText`、`isLargeText`、`fontSize`（DIP，沒設是 `null`）、`theme`、
  `baseline`（`--baseline` 模式下 gate 擋的那些：`known`／`new`／`worsened`）。被壓掉的配對只計入 `summary`，不列出。
- `colors`（1.1 新增；`schemaVersion` 維持 6）是比值實際拿來算的那兩個顏色 —— 合成之後、螢幕上的不透明顏色：
  字色已經以自己的 alpha 與累乘的 `Opacity` 疊到底上，底已經把半透明的層合成完。`fg`／`bg` 說顏色是**怎麼寫的**，
  `colors` 說它們**實際是什麼**：

  ```json
  "fg": "#FFFFFF ×0.5", "bg": "{Surface}", "ratioDark": 5.09, "ratioLight": 1,
  "colors": { "dark": { "fg": "#8E8E8E", "bg": "#1E1E1E" }, "light": { "fg": "#FFFFFF", "bg": "#FFFFFF" } }
  ```

  拿 `colors.dark.fg` 對 `colors.dark.bg` 重算對比，結果就是 `ratioDark`。某個主題是 `null`，恰好就是那個主題的比值是 `null` 的時候。

**只存在於一個主題**的配對（只屬於一個主題的字典裡的 Style，或使用處的 Style 依主題解析到不同的鏈，
見上面的色盤偵測）**只有那個主題的比值**：`theme` 標出是哪一個（`"dark"`／`"light"`；兩個主題都有的是 `null`），
另一個主題的比值與 `colors` 是 `null`，console、Markdown、HTML、SARIF 與 Action 註記印 `n/a (dark theme only)` 而不是一個數字。
fail／warn 另標 `symmetry: single-theme`。
`skipped` 只計看不見的字（透明、alpha ≈ 0、`Opacity="0"`）；半透明的字色會合成後評分。

`unresolved` 在 `summary.unresolvedBy` 裡有原因細目 —— 光看總數看不出「補不補得回來」:

| 原因 | 意思 |
|---|---|
| `no-ancestor-background` | 祖先鏈上沒有任何一層宣告背景。常見於根容器靠 App 層隱含樣式給底,或資源字典裡的向量圖 |
| `bound-or-gradient` | 顏色來自 `{Binding}` / `{TemplateBinding}` / 漸層或圖片 brush —— 執行期才知道。其他工具讀不出顏色的值也歸這裡(WPF 的色彩字面值 —— `#RGB`、`#ARGB`、`#RRGGBB`、`#AARRGGBB`、具名色、`{x:Static Colors.Red}`／`{x:Static Brushes.Red}` —— 都讀得懂;`{x:Static SystemColors.…}` 跟著作業系統的主題與高對比設定走、自己類別的靜態成員要讀 C#,這兩種照舊歸這裡) |
| `unknown-palette-key` | 資源鍵不在偵測到的色盤裡 —— 打字錯誤,或色盤偵測漏了某個檔 |
| `translucent-uncomposited` | 透明或半透明的背景、底下沒有可疊的顏色 —— 半透明的 `Background`、上面的祖先都沒有底；Style 定義處自己的 `Background="Transparent"`，而且沒有任何使用處會評到它（沒有元素以 `Style=` 引用的具名 Style，或專案裡根本沒有那個型別元素的隱含樣式；隱含樣式與被引用的 Style 都在使用處評）；或以 `Opacity` 變淡、底下什麼都沒有的一層。第一種用下面的 `rootBackground` 補得回來 |
| `same-brush-pair` | Style 把字色和底色設成**同一個** brush —— Material 系的模板不透明度慣用手法(模板把背景以 10~12% Opacity 畫成暈染);字面 1:1、執行期不是,模板動畫靜態看不到 |
| `over-sibling-content` | 文字墊在同格子的兄弟 `Image`/媒體元素上 —— 真正的底是一張圖,靜態不可知;硬配祖先背景等於編造比值。1.8 起**控制項模板裡**的 `Image` 兄弟也歸這一類（之前會落到那張圖蓋住的那一層） |
| `in-style-template` | Style 的 `Template` setter（`<Setter Property="Template"><Setter.Value><ControlTemplate>`）裡自己帶 `Foreground` 的文字元素 —— 還沒有評分（見已知限制），計入這裡讓覆蓋率反映這個缺口 |
| `unknown-style-key` | 色盤來自分開的深／淺字典，而元素的 Style —— `Style="{StaticResource K}"`，或它鏈上的 `BasedOn` —— 只在其中一個字典裡定義，另一個主題下這個元素長什麼樣不知道；值是那個 Style 的鍵。衍生的 Style 一個顏色都沒設也算（行內 `<Button.Style>` BasedOn `K`、只設 `Margin` 或只有一個管 `Visibility` 的 `DataTrigger`）：不知道的是基底。1.2 之前算成 `unknown-palette-key`；`BasedOn` 有設顏色的那一種是拿元素後面的底去評，沒設顏色的則完全沒算 —— 不是配對、也不是 unresolved —— 所以從 1.1 升上來，這種元素每個多一筆 unresolved、評分的配對數不動。沒有設定可以宣告：定義在檔名帶 dark／light 的字典裡的 Style 就屬於那個主題。Style 其實是共用的（另一個主題只蓋掉 brush）就把它搬到檔名沒有主題字眼的字典 |
| `template-painted` | 字畫在控制項模板**內部**某一層上，而那一層的顏色靜態看不到：來自宿主自己的屬性而沒人設過（函式庫控制項的預設值寫在 C# 裡）、那一層的底本身是 Binding／漸層，或是被觸發器重畫了而那一層定不出來（整個換掉 `Template`、視覺由另一份模板畫、元素自己帶 `Template`、模板裡找不到任何放內容的位置，或重畫的值是漸層或 Binding）。這一類**不退回祖先的底** —— 模板畫了一層蓋在上面，祖先的顏色根本沒露出來。1.6 新增；在那之前這些是拿「被重畫蓋掉的底」算出來的。「重畫的元素正好就在字底下那一疊」的情形算得出來，不歸這一類；1.8 起「重畫的目標一個放內容的位置都沾不到」也算得出來 —— 它不在這段文字底下，底照舊成立 |
| `inherited-foreground` | 文字元素有自己的 `Style`，而那條鏈（連同 `BasedOn` 與觸發器）一個 `Foreground` 都沒設、元素自己也沒寫 —— 字色是從祖先繼承來的，最後落到控制項的系統預設（`ControlText`）。元素有自己的 `Style` 就**完全不套**隱含樣式，所以專案裡的隱含 `TextBlock` 樣式也救不了這一格。本工具不模擬繼承、也不模擬控制項預設值，所以這一組不評分；值點名的是要去修的那個樣式（`TextBlock⊕Style[inline]`、`TextBlock⊕Style[Caption]`）。1.10 新增 —— 在那之前這種位置**什麼都不會留下**：沒有 finding、沒有 unresolved、覆蓋率照樣算滿。逼出這一條的形狀在畫面上是近黑色的字疊 `#1A1A1A`、1.21:1，而報告說每一組都過。元素**連樣式都沒有**的那一種還沒計（同一個問題、範圍更廣，見已知限制） |
| `content-style-trigger` | 宿主的字串內容由 `ContentPresenter` 產生的那顆 `TextBlock` 畫，而它套得到的隱含樣式**自己的觸發器**也會設 `Foreground` —— 哪一個狀態在執行期成立靜態不可知（條件多半是 Binding）。1.11 新增：只看觸發前那個 Setter 的話，工具會對**已經修好**的程式碼報 fail —— 逼出這一條的形狀是用 `DataTrigger` 把強調色按鈕上的字翻成白色（畫出來 6.93:1），而 1.10 照舊報 2.66:1。值點名要去看的那個樣式（`Style[implicit TextBlock]`）。只在 `IsEnabled=False` 時觸發的不算：那個狀態本來就是 WCAG 1.4.3 豁免的 |
| `bound-content` | 宿主的 `Content`／`Header` 是 markup extension（`{Binding Label}`、`{x:Static res:Strings.Go}`、`{DynamicResource GoText}`），**而且**專案有一個會把字串內容換成別的顏色的隱含樣式。值是字串時 `ContentPresenter` 會產生一顆 `TextBlock`，隱含樣式生效；是一整棵子樹時不會，字色照舊從宿主繼承 —— 兩種的答案不一樣，而靜態分不出是哪一種，所以這一組不評分，值是那個內容的寫法。1.11 新增 —— 在那之前是拿宿主宣告的字色評分，於是**對一段畫出來是別的顏色的文字回報「過關」**。這在多語言專案上影響最大：每一句話都是 `{x:Static res:Strings.…}`，1.10 那條規則只抓到少數直接寫在標記裡的字。隱含樣式的字色跟宿主**一樣**時沒有不確定，照舊評分；宿主自己宣告 `ContentTemplate` 的也照舊（內容由那份模板畫，不是產生出來的 `TextBlock`） |
| `avalonia-selector` | Avalonia 的選擇器樣式（`<Style Selector="^.Flat">`）可能畫了這一層，但畫的是哪個值靜態看不出來：選擇器讀不懂、好幾條選擇器的值不一致、畫在控制項的模板裡面，或者那份 `ControlTheme` 是靠名字引用而不是靠型別。這一類**不退回祖先的底** —— 那樣會對一個執行期沒有人看得到的顏色給出很篤定的比值。偽類（`:pointerover`）不算在這裡：那些是狀態，不是基礎外觀。2.0 新增（見[它讀哪些框架](#它讀哪些框架)） |
| `too-many-states` | 這個元素套到的樣式，觸發狀態乘上模板裡放內容的層數超過工具對一個元素評分的上限（1024），所以這個元素只在這裡記一筆、不評分。這是對付惡意分支的上限：一個帶 T 個觸發器的樣式被 E 個元素用到，不擋的話會產生 E×T 筆結果。語料的 25 個公開專案最大是 33（MahApps 的 `MultiSelectionComboBox`，11 個狀態 × 3 層）。不是評前 1024 個、丟掉後面的 —— 那會讓後面那些狀態的 fail 藏在一份看起來完整的報告後面。2.6 新增 |

`summary.coverage` 是解析成功的比例。**低於 `--min-coverage`(預設 50%)會 exit 3** ——
只掃到一小部分的「通過」不算通過,這是「0 組配對不算通過」那條不可設定規則的推廣。
要關掉用 `--min-coverage 0`(Action 用 `min-coverage: 0`,或在 `xamlcontrast.config.json`
設 `"minCoverage": 0`)。

每一筆無法解析的配對都有位置可查:`--show-unresolved` 逐筆列出
`file:line · 原因 · 卡住的值`(卡在背景時放背景的值),JSON 頂層的 `unresolvedSites` 陣列帶同一份清單(`file`、`line`、`reason`、`value`,1.3 起加 `baseline`:跟記了 unresolved 的 baseline 比的結果,沒有比是 `null`)。
unknown key 另外點名加計數(`summary.unknownKeys`,console 印前幾名)——
每一個都是死引用、打字錯誤、或色盤偵測漏掉的檔,等於免費送一個 lint。Style 的鍵不是色票的鍵：
1.2 起記成 `unknown-style-key`，不再列在 `summary.unknownKeys`。

**第一次跑,多半會停在覆蓋率下限。** 解析得出多少,取決於 App 怎麼給顏色。四個驗證專案是 73~96%
(1.0 實測:Kindling 95.8%、QuillNest 89.4%、ZeroCel 73.4%;第四個 Cornea 是截圖覆蓋視窗,
字疊在工具看不到的畫面上 —— 0 組配對、exit 3)。公開專案實測更低:應用程式 26~57%,
控制項函式庫(MahApps、MaterialDesign、HandyControl)5~19% —— 所以**不少專案開箱就是 exit 3**,
低於 50% 的 `--min-coverage` 下限。那是下限在說「這份結果不代表整個專案」,不是對比度的判決。
看 `unresolved by reason`:`no-ancestor-background` 佔大宗,通常是主題函式庫給了視窗底色 —— 用下面的
`rootBackground` 宣告;`bound-or-gradient` 佔大宗是靜態分析的硬邊界(走 `{TemplateBinding}` / `{Binding}`
的顏色執行期才存在,這也是控制項函式庫解析率低的原因)—— 把下限調到專案做得到的值
(`--min-coverage 20`,或 config 的 `"minCoverage"`),並把解析出的部分當抽樣看待。

**建立在主題函式庫上的 App**(MahApps.Metro、HandyControl、MaterialDesignInXamlToolkit、WPF-UI…)
是可修的特例:視窗底色的**鍵**多半在你 repo 的主題檔裡,但把它連到視窗的隱含樣式住在 NuGet 套件裡
(編譯成 BAML、在組件的資源裡),靜態分析看不到。在 `xamlcontrast.config.json` 宣告一次:

```json
{ "rootBackground": "MahApps.Brushes.ThemeBackground" }
```

實測(NETworkManager,MahApps 系 App、163 個 XAML):一行設定,**135 組配對、覆蓋率 9.4% → 1161 組、83.5%**,
浮出 249 筆先前完全看不到的真實問題。鍵不在偵測到的色盤裡是設定錯誤(exit 2),不會靜默沒作用 ——
所以提示會先查:它會指名偵測到的函式庫(從 pack URI,或 `<BundledTheme/>`／`<ControlsDictionary/>`／
`<ThemesDictionary/>`),並在「你的主題檔真的有那個函式庫的底色鍵」時把那一行 config 直接寫給你;
沒有的話(鍵只存在於套件裡)就改口要你給色碼,並依主題各跑一次。

**顏色寫死在轉換器裡**（要自己打開，1.2 起）。「選到時會變色」的工具列按鈕常寫成
`Background="{Binding ActiveTool, Converter={StaticResource ActiveBrush}, ConverterParameter=Pen}"`，顏色寫死在 C# 裡；
預設算 `bound-or-gradient`。打開：

```json
{ "converters": { "constantBrushes": true } }
```

工具會讀專案的 `*.cs`，找實作 `IValueConverter` 的類別。`Convert` 的**每一條**回傳路徑都是固定的 Brush ——
`Brushes.X`、`new SolidColorBrush(Colors.X)`、數字寫死的 `Color.FromRgb`／`Color.FromArgb`，或裝著這種值的 `readonly` 欄位、
只有 `get` 的屬性 —— 時，每個顏色各評一次（等於每個狀態各一組）；條件一律不評估，所以沒有猜。底寫成 `ActiveBrush→On`
（資源鍵→欄位名）。其他寫法（算出來的值、`DependencyProperty.UnsetValue`、`Binding.DoNothing`、`null`、讀屬性、`FallbackValue`、
字與底都來自轉換器）照舊是 `bound-or-gradient`，console 會點名每個不是固定顏色的轉換器與原因。`summary.converterPairs`
是這樣評出來的配對數。預設關，因為為了這個去讀 `*.cs` 是擴大稽核範圍 —— 2.x 只在你要求時才這樣做。

**輸入控制項的框線與焦點指示**（要自己打開，1.4 起；WCAG 1.4.11 非文字對比，3:1）。一個輸入框唯一的外框是 `#3A3A3A`、
放在 `#1A1A1A` 的頁面上，是 1.53:1：裡面的字過了，但看不出該在哪裡打字。打開：

```json
{ "nonText": { "uiComponents": true } }
```

`TextBox`、`PasswordBox`、`ComboBox`、`CheckBox`、`RadioButton`、`DatePicker`、`NumberBox`、`AutoSuggestBox`（以及名字以它們結尾的
控制項）會依「認得出它是控制項」的那一樣評：框線或底色跟周圍的底比，取對比高的那一個。看的是控制項自己的 Style，沒有就看
那個型別的隱含樣式 —— 主題的框線多半寫在那裡。控制項自己的 Style 定義的每個狀態（選取、勾選、取得焦點）各評一次；
滑鼠移過、按下不評，WCAG 不要求這兩個狀態看得出來。停用態豁免，計進 `disabledExempt`。設了 `FocusVisualStyle` 的控制項，
焦點框也另外評：對著控制項的底，焦點框畫在控制項外面（`Margin` 是負的）時對著周圍的底。每一筆的 `component` 是
`border`、`fill` 或 `focus-visual`，`summary.uiComponentPairs` 是這樣評出來的配對數。不在範圍內：按鈕（靠字就認得出來）、
這些顏色都沒寫的控制項（作業系統的主題畫的）、WinUI 的 `VisualStateManager` 狀態。四個維護者自己的 App 與下面八個公開
WPF 專案實跑：文字的 finding 一筆都沒變，新報出低於 3:1 的都是平常狀態的框線，例如 HandyControl 白底上的 `#E0E0E0`（1.32:1）。
預設關，因為多評一類配對是擴大稽核範圍 —— 2.x 只在你要求時才這樣做。

`--md report.md` 則產出給人讀的 Markdown（Action 用它貼 PR 留言，也可以自己拿去用）。
第一行是結論：exit 0 是**通過**、exit 1 是**不通過**、exit 3 是**結果不可信**（2.5 起；之前 exit 3 也寫不通過，
讀的人會去找不存在的違規）。

### HTML 報告

`--html report.html` 寫出一個單檔網頁 —— 樣式內嵌、沒有 script、不載入任何外部檔案 —— 從 CI 的 artifact 直接打開就能看
（Action 會把它上傳成 `xamlcontrast-report.html`）。內容：

- 結論與理由（exit 0、1 或 3），所有退化警告排在最前面 —— 色盤偵測退化、0 組配對、非預設門檻、解析失敗、無效的 ignore 註解；
- 摘要：計數、覆蓋率、gate、色盤模式與偵測描述，以及所有「沒評到的東西」的計數器（unresolved 依原因、skipped、excluded、
  exempted、suppressed、parse errors）—— 是 0 也印；
- 每一筆 `fail` 與 `warn` 一張卡：位置、元素、原始寫法的字色與底色，以及每個主題各自的字色色塊、底色色塊、用那兩個顏色寫的樣字、
  比值、色碼、有沒有達到門檻（等級與達標與否一律有文字，不只靠顏色表示）；
- 每一筆 unresolved 的原因與卡住的值；
- `ok` 與 `decorative` 全部列出，收在預設收合的區塊裡。

色塊就是 JSON 的 `colors`。來自被稽核 XAML 的文字一律跳脫，網頁的 Content-Security-Policy 禁止 script 與外部資源。
深淺色跟著系統設定。版面跟 console、Markdown 一樣屬於呈現、不在凍結面內 —— 程式請讀 JSON。

### 中文輸出

`--lang zh-Hant` 會讓主控台的報告、Markdown 摘要（`--md`）與 HTML 報告（`--html`）講繁體中文。
**`--json`、`--sarif`、`--msbuild` 的輸出不會變**，用法錯誤的訊息也不會 —— 那些是給程式讀的，
而消費端不該需要先知道你挑了哪個語言。給一個這個版本沒有的語言代號是用法錯誤（exit 2），
不是默默退回英文。

判定代號在任何語言下都保持原樣（`both-low`、`light-fails`、`no-ancestor-background`、
`fail`／`warn`／`ok`／`decorative`）：它們是識別字，JSON 報告裡也是同一組值。不合格配對那張
等寬表格的欄名照舊是英文（`fg=`、`bg=`、`dark=`、`light=`、`need`）—— 那是欄位名，而中文是
雙寬字，翻了對齊就壞了。

## 匿名使用統計

1.1 起，每次稽核得出判定（exit 0、1 或 3）之後，XamlContrast 會送**一筆**很小的請求到
`https://stats.cornhsu.com/v1/xamlcontrast`。**預設打開，CI 也送**，一個設定就能關。它是學術研究
「真實 XAML App 的對比度問題長什麼樣」的補充證據，只公開彙總後的結果；[stats.cornhsu.com](https://stats.cornhsu.com/) 說明收什麼、做什麼用、保存多久。

**送什麼** —— 只有計數與區間：

| 欄位 | 內容 |
|---|---|
| `schema`、`tool`、`toolVersion` | `1`、`"xamlcontrast"`、工具版本（不含 build metadata） |
| `os` | `windows`、`linux`、`macos` 或 `other` |
| `ci` | `CI` 或 `GITHUB_ACTIONS` 是不是 `true` |
| `projectId` | `null` —— 除非**你自己**加一個（見下） |
| `data.exitCode` | 稽核的判定：0、1 或 3 |
| `data.failOn` | 實際生效的 gate：`warn` 或 `fail` |
| `data.paletteMode`、`data.paletteDegraded` | 走了哪一條色盤偵測路徑、有沒有退化 |
| `data.files`、`data.pairs`、`data.coverage` | 檔案數、配對數、覆蓋率 |
| `data.counts` | `fail`、`warn`、`ok`、`decorative` 各幾組 |
| `data.unresolvedBy` | 無法解析的配對依原因的組數（原因見上面那張表） |
| `data.ratios` | 非裝飾配對依最差比值分成六個區間的組數：< 1.5、1.5–2、2–3、3–4.5、4.5–7、≥ 7 |
| `data.symmetry` | 1.2 起：`fail` 與 `warn` 依對稱分類的組數 —— `bothLow`（兩邊都低）、`darkFails`（深色才壞）、`lightFails`（淺色才壞）、`singleTheme`（單一主題）；四個加起來 = `fail` + `warn` |
| `data.suppressedBy` | 1.2 起：被 `xamlcontrast-ignore` 壓掉的配對，依理由的第一個詞分類的組數 —— `icon`、`state-only`、`watermark`、`decorative` 或 `other`（見上面「刻意低對比的標記」）；只有組數，不送理由 |
| `data.disabledExempt` | 1.2 起：以停用態豁免的組數（就是 `summary.disabledExempt`） |

**一律不送**：檔名或路徑、元素／Style／資源的名稱、色碼、`xamlcontrast-ignore` 的理由原文、報告本身、你的設定檔、repo 名稱、使用者名稱、機器名稱，
或任何其他來自你專案的東西。請求不帶 User-Agent、cookie 或任何自訂標頭。收集站不存 IP
（代管它的 Cloudflare 跟任何網路服務商一樣看得到連線），只記收到的日期，多一個不認得的欄位就整筆拒收。

**沒有 ID，除非你自己加。** 沒有 ID 的時候，沒有任何東西能把兩次執行連在一起、或連到你身上 —— 這也表示
沒辦法找出或個別刪除「你的」資料。想讓同一個專案的多次執行歸在一起，就自己編一個 ID（16–64 個 `A-Z a-z 0-9 _ -`；
不要從 repo 名稱推出來）寫進設定檔 —— 格式不對是設定錯誤，exit 2：

```json
{ "stats": { "projectId": "pick-your-own-random-id-2026" } }
```

**怎麼關** —— 任何一個就夠：

- `DO_NOT_TRACK=1` —— `0`／`false` 以外的任何值都算；永遠優先
- `XAMLCONTRAST_SHARE_STATS=false`，或 `CORNHSU_SHARE_STATS=false`（姊妹工具 Parity 也一起關）。
  `1`、`true`、`yes`、`on` 以外的任何值都是關 —— 打錯字也往「不送」那邊錯
- `xamlcontrast.config.json` 裡寫 `"stats": { "share": false }`
- GitHub Action 用 `share-stats: false`

**送之前先看**：`xamlcontrast <root> --stats-preview` 照常稽核、什麼都不送，在 stderr 印出這次會送的完整 JSON，
以及會不會送、為什麼（`would not be sent: DO_NOT_TRACK is set`）。

**你會看到什麼**：本機上，第一次要送的時候在 stderr 印一段說明（使用者設定目錄裡的標記檔
`cornhsu/xamlcontrast-stats-notice` —— Windows 是 `%APPDATA%`、Linux 是 `~/.config` —— 讓它不再重複）；
CI 上每次在 stderr 印一行。**這個 action** 另外在 job summary 寫一行 —— 工具只在被要求時才寫
（`XAMLCONTRAST_STATS_JOB_SUMMARY=true`，action 會設它），所以你自己在 workflow 裡呼叫 `xamlcontrast`
的話，job summary 不會被動到。stdout 一個字都不碰；不送的時候什麼都不印。

**不影響你的結果。** 請求最多等 3 秒（連線 1.5 秒），不重試、不跟轉址，任何失敗都安靜略過 —— 退出碼與所有輸出
都跟沒有它的時候一模一樣。開發版 —— 版本以 `0.0.0-` 開頭的，例如從原始碼建出來的 `0.0.0-dev` —— 永遠不送。

## 實戰成績

不是「demo 跑得動」——在**三個正式發行的 WPF 產品**上找到並促成修正 **250+ 處**真實對比問題
（修正前後都由工具自己稽核；數字是修正當時、2026 年 7 月 v0.1.0 時期的工具數出來的）：

| 專案 | 修正前 | 修正後（2026 年 7 月） |
|---|---|---|
| CelFlow | 破 39／偏低 57 | **0**（停用態豁免 21） |
| Kindling | 破 41／偏低 14 | **真實問題 0**（餘 3 筆皆為已記錄假警報類） |
| QuillNest | 破 13／偏低 31 | **真實問題 0**（餘 破 7／偏低 1，同上） |

「修正後」一欄是當時的紀錄，不是即時數字。以 1.0 的工具重新稽核（2026 年 10 月）是
ZeroCel（原 CelFlow）破 1／偏低 6、Kindling 破 1／偏低 1、QuillNest 破 2／偏低 1 ——
新出現的 fail 是先前的工具看不到的真問題，消失的那一筆原本是拿錯的底色來比（詳見 CHANGELOG）。

信任是怎麼掙來的（完整故事見[開發歷程回顧](docs/開發歷程回顧.md)）：

- **兩套獨立實作互證**：v0.1.0 時 PowerShell 原型（規格）與 .NET 版在四個驗證專案上
  數字完全一致 —— 精確到每筆 fail 的 `file:line` 與退出碼。之後原型凍結，
  .NET 版改以自己凍結的快照做回歸（其中三個專案；`scripts/verify-baselines.ps1`，
  受測的 App 未公開，只有維護者能跑）。
- **十七條解析規則沒有一條是在白板上設計的** —— 每條都來自真實的假警報或漏報實查
  (前十三條來自四個上線產品,後四條來自八個公開 WPF 專案、1909 個 XAML 檔的批次掃描),
  第 12 條（模板根背景）甚至是在驗收工具自己促成的修正時挖出來的。
- **開發期間工具自己出過八次「看起來健康但錯」的報告，每一次都變成回歸測試。**
  用血寫成的第一原則：**稽核工具最大的風險不是漏報，是謊報健康。**
  所有放過的東西 —— 豁免、排除、壓掉、解析失敗 —— 都計數、都喊出來。
- **殘餘的 fail 有名有姓、不藏**：2026 年 7 月那張表中當時殘餘的每一筆都對應已記錄的假警報類（見已知限制），
  導入 CI 時由 baseline ratchet 承接。

## 它讀哪些框架

```bash
xamlcontrast --rules      # 框架那一節就在裡面，跟「它在檢查什麼」放在一起
```

| | |
|---|---|
| **讀** | WPF、WinUI／UWP、Avalonia、.NET MAUI |
| **找到、點名、不稽核** | Xamarin.Forms |

`.xaml` 與 `.axaml` 都會掃。`.axaml` 是 Avalonia 的慣用副檔名 —— 從來不看它的工具會對一個
Avalonia 專案說「files 0」，而那句話跟「你把掃描根目錄打錯了」長得一模一樣。

**一次只稽核一種方言，而且報告會說是哪一種。** 檔案多的那一種就是這次稽核的方言，平手歸 WPF；
其他方言的檔逐一點名，所以「沒稽核」永遠不會長得像「稽核過、沒問題」。混合專案猜錯的時候，
在設定檔寫 `"dialect": "wpf"`、`"avalonia"` 或 `"maui"` 自己指定。報告裡每一個數字都是用那一套語意算的，
這也是為什麼不把兩種混在一次跑裡。

對比的算法本身不分框架：一組十六進位色碼在哪裡算都一樣。不能移植的是它周圍的一切 ——
Avalonia 的選擇器樣式與 `ControlTheme` 是另一套，而一次悄悄拿 WPF 那一套去跑的稽核
會把那些位置算錯，而且沒有任何東西會告訴你。

**Avalonia 支援到哪裡、到哪裡就停。** `<Style Selector="…">` 讀得到，含 `^` 嵌套、`Classes`
與 `ControlTheme`。選擇器畫的到底是什麼算不出來的時候 —— 好幾條選擇器的值不一致、選擇器讀不懂、
畫在模板裡面、或者那份 `ControlTheme` 是靠名字引用而不是靠型別 —— 那一組記成未解析，不評分。
**絕對不會算到祖先的底上**：那樣會對一個執行期不存在的顏色給出一個很篤定的比值。
偽類（`:pointerover`）刻意不算進「不可知」：那些是狀態，不是基礎外觀。

Avalonia 的**控制項函式庫**解析覆蓋率會很低，這是正常的 —— 它的顏色大半住在 `ControlTheme`
與模板裡。那跟 WPF 的控制項函式庫是同一個形狀（MahApps 解析 3.9%、QuickLook 2.1%），
不是 Avalonia 這條路壞掉。

Avalonia 內建的 Fluent 與 Simple 色票**刻意不收**，這是量出來的決定、不是缺口。拿六個 Avalonia
專案逐鍵對過之後，那張表在**五個第三方專案上合計只補得到 2 個鍵**（SukiUI 與 Ursa 是一個都沒有），
而阻擋最多位置的那個鍵指向 `SystemAccentColor` —— 主題檔從頭到尾沒定義它，因為那是作業系統給的，
所以就算收了表它照樣沒有值。Avalonia 專案的覆蓋率卡在 `ControlTheme` 與模板的結構，不是內建色票。
那兩套主題有定義、而你的專案沒有的鍵會記成 `unknown-palette-key`。

**.NET MAUI 讀到哪裡、讀不到哪裡。** 下面每一條都是對照 dotnet/maui 的原始碼查的，不是從 WPF 搬過來：

- `{AppThemeBinding}` 依主題各解一次：深色用 `Dark`、沒寫就用 `Default`；淺色用 `Light`、沒寫就用 `Default`。
  兩個都沒寫的那一側是平台預設，記成未解析 —— **不會**拿另一個主題的值去填。
- `TextColor` 與 `BackgroundColor` 就是字色與底色。非空的 `Background` 筆刷贏過 `BackgroundColor`
  （寫在元素上或樣式裡都一樣）；頁面上 `BackgroundImageSource` 贏過 `BackgroundColor`，底是一張圖，那一組記成未解析。
- 視覺狀態 `Normal` 設的顏色就是平常看到的樣子，而且贏過元素自己寫的值 —— **例外**是隱含樣式自己宣告的
  `Normal`，MAUI 把它排在元素自己寫的值底下（[dotnet/maui#18103](https://github.com/dotnet/maui/issues/18103)）。
- 程式碼裡把 `UserAppTheme` 寫死成某一個主題的 App，只評那一個主題。
- 樣式以 `Application` 為範圍：一個 repo 裡放好幾個範例 App 時，某個 App 的頁面樣式不會漏到別的 App 的頁面上。
- **平台預設一律不補**（Android、iOS、Windows 的預設字色與頁面底色都不一樣）：沒有字色的字不評，
  沒有人設的底記 `no-ancestor-background`。

## 已知限制

完整盲區表與逐案證據見[規畫書](XamlContrast專案規畫書.md)。

Style 的 `Template` setter 裡自己帶 `Foreground` 的文字元素**還沒有評分**（樹走訪不進 Style）——
計入 unresolved（`in-style-template`，點名 `file:line` 與那個字色），覆蓋率照實反映；模板經 `{TemplateBinding Foreground}`
或 `ContentPresenter` 顯示的宿主字色照舊由 Style 鏈評分。
觸發態一次評一個、不組合：`IsMouseOver` 觸發換字色、`IsPressed` 觸發換底色的 Style，評的是「按下的底配平常的字色」
（用鍵盤按下時看到的），不是滑鼠按下時同時有的 hover 字色。
跨元素同條件觸發器;
隱含樣式（`<Style TargetType="X">` 無 x:Key）**已解析** —— 每個元素的底與字色都查得到它,
作用範圍照 WPF 走:巢狀 `<X.Resources>` 只管那個元素的子樹、最內層優先、元素有自己的 Style 就不套、
指派給屬性的樣式（`ItemContainerStyle`、`DataGridTextColumn.ElementStyle`、行內 `<X.Style>`）不算隱含樣式。
1.6 起隱含樣式走**跟具名 Style 同一條鏈路徑**，所以**觸發態**（hover、選取、勾選）也評得到；
那時 finding 的 `element` 會寫成 `TextBlock⊕Style[implicit TextBlock]/base`，而不動到顏色的隱含樣式
照舊維持原本的標籤。只剩一塊是「不說也不猜」:同一個型別有**好幾個互相競爭的全域隱含樣式**
（執行期看合併順序,靜態不可知）。
宿主的 `Content` 是**字面字串**時，配的是真正畫上去的那個字色（1.10）—— ContentPresenter 會為字串
產生一顆 `TextBlock`，而套得到那顆 TextBlock 的隱含樣式是「設在元素上」的值，贏過從宿主繼承來的，
所以宣告在控制項樣式（或它的觸發器）上的 `Foreground` 在畫面上可能完全沒有作用。字色照 WPF 的
資源查找方向取最近的那一個：模板裡的（放內容位置自己的 `Resources`、或它上面任何一層）、這條鏈的
`<Style.Resources>`、祖先帶下來的，最後是 **`Application` 層** —— 這個分別才是關鍵：模板產生的元素
查隱含樣式時跳過視覺樹，所以同一份樣式放在 `Window.Resources` 對按鈕的文字沒有作用。App 作用域是
追 App.xaml 的 `MergedDictionaries` 算出來的（相對路徑、`/Asm;component/…`、`pack://application:,,,`，
遞移）。還做不到的（維持宿主自己的值，不猜）：**C# 在執行期合併**進來的字典（追不到）、**框架的預設模板**
（只有模板與它裡面放內容的位置在專案裡看得到時才動手）。另外兩種改成點名而不是猜（1.11）：內容是
markup extension（`{Binding}`、`{x:Static res:Strings.Go}`、`{DynamicResource K}`）時記 `bound-content`
—— 靜態分不出「字串」與「一整棵子樹」，而兩種的字色不一樣；隱含樣式自己的觸發器也設 `Foreground` 時記
`content-style-trigger`。宿主自己宣告 `ContentTemplate` 的照舊用宿主的字色：內容由那份模板畫，
不是產生出來的 `TextBlock`。`RecognizesAccessKey="True"` 的 ContentPresenter 產生的是
`AccessText`，隱含 `TextBlock` 樣式套不到它，隱含 `AccessText` 樣式才套得到。內容是子元素時照舊用
宿主的字色：那正是子元素繼承到的值，而它們自己會被走到。
**字色是繼承來的不評分**，改記 `inherited-foreground`（1.10）：文字元素有自己的 `Style` 就不套隱含樣式，
那條鏈與元素都沒設 `Foreground` 時，字色來自祖先、最後是控制項的系統預設。**不拿黑色去填** ——
`ControlText` 只在「上面沒有任何一層給字色」而且「沒有函式庫提供那個控制項的預設樣式」時才是對的，
而這兩件事分不出來（MahApps 的隱含樣式就偵測不到）。元素**連樣式都沒有**、也沒寫 `Foreground` 的
那一種同樣還沒計（17 個公開專案有 7351 處，同一個問題、範圍更廣）。兩者都要有繼承模型才評得出來
（見 ROADMAP）；在那之前至少點名，不靜默丟掉。
**帶模板的控制項**（1.6）字改成配模板裡真正畫底的那一層 —— 模板裡放宿主內容的位置
（`ContentPresenter`、接走 `Content="{TemplateBinding Content}"` 的自訂宿主、字色由宿主決定的文字元素、
畫 `{TemplateBinding Foreground}` 的圖形），都對著它在**模板裡**最近一層畫底的祖先評，
`{TemplateBinding P}` 回到宿主自己的 `P` 去解；兩層都放內容就是兩筆 finding（執行期兩層都在）。
這一步照 WPF 的繪製順序走，所以畫底的那一層是內容的**兄弟**而不是祖先也算得出來
（MaterialDesign 的按鈕就是把 `{TemplateBinding Background}` 畫在內容旁邊的 `Border` 上），
疊層判定與標記樹的規則 17 共用一份：同一個 `Grid` 格子、要撐滿那一格、最靠上的那個贏。
**被觸發器重畫的那一層**（`TargetName` 指向模板內部）也解得出來，條件是它指的元素正好在那段內容的底下那一疊上：
不透明的重畫就是這個狀態的底，半透明的疊在它蓋住的那一層上
（ScreenToGif 的選取態把 `#90FFFFFF` 畫在面板的 Level3 上 —— 1.5 拿被蓋掉的顏色去配、報出 1.46:1）。
**狀態換掉模板裡某個具名元素的字色**（`<Setter TargetName="Content" Property="Foreground" …/>`）時，
那個值就是這個狀態的字色（1.8），前提是那個名字正好是模板裡放內容的位置 —— 自己帶字色的元素
（說明文字、圖示）不是宿主的文字。在這之前那個 Setter 是丟掉的：狀態沒改別的就被整個略過，
同時改了宿主的底就拿**基礎狀態的字色**去配，報出執行期不存在的組合
（Flow Launcher 的 RepeatButton 按下態實測 14.94:1 → 真正的 2.27:1）。
重畫的目標**一個放內容的位置都沾不到**時，那次重畫不在這段文字底下，所以底照舊算得出來（1.8）——
wpfui 的 `CheckBox` 重畫的是 `BulletDecorator.Bullet` 裡那顆打勾的方塊，跟放文字的那一支是不同分支，
1.6 卻因此把每一個勾選態都丟掉。⚠ 同一格、但撐不滿那一格的兄弟（強調色條）照樣算在鏈上 ——
它在不在字底下，正好就是靜態分不出來的那件事。
還做不到的，一律誠實歸 `template-painted`、不拿被模板蓋住的顏色去配：重畫的位置**根本定不出來**
（整個換掉 `Template`、視覺由另一份模板畫、元素自己帶 `Template`，或模板裡找不到任何放內容的位置）、
重畫的值是漸層或 Binding、半透明的重畫層而它蓋住的那一層本身讀不懂、模板裡帶 `Opacity` 的兄弟
（量過：17 個公開專案只有 2 處，而且兩處已經是誠實的 —— 為它在模板那條路上再寫一份會跟標記樹漂開的
Opacity 疊合不划算），以及畫在內容**後面**的兄弟 —— 那是蓋住字，不是當字的底;
模板裡的 `Image` 兄弟 1.8 起歸 `over-sibling-content`，跟標記樹同一個答案;
sibling 背景已解析 `Grid` 格子裡「佔滿格子的兄弟」(純色直接用;
半透明的 —— 不論來自 brush 的 alpha 或元素自己的 `Opacity` —— 合成;Binding／漸層計入無法解析),
文字疊兄弟 Image 誠實歸 `over-sibling-content`;版面無法得知的自訂 `*Panel`、衍生命名的 `*Canvas`／`*Grid` 裡,
可能是背板的兄弟之後的字也歸 `over-sibling-content`(`InkCanvas` 與 `Canvas` 一樣疊層;
在 config 的 `layout` 宣告那個容器是 `overlap` 或 `sideBySide` 就不必猜)——
**不在這次稽核那個方言裡的 XAML 不稽核,但會點名**:Xamarin.Forms(以及稽核別的方言時的 .NET MAUI)依根元素的
命名空間認出來,跳過並列出(`report.json` 的 `summary.nonWpfFiles` 與 `summary.nonWpfFileList`,console、
Markdown、HTML 各一行)。1.12 之前它們被當成 WPF 走完,而且報告裡一個字都沒提 —— 十六進位色碼的對比算法
本身不分框架,所以那些數字可能剛好是對的,但凡是碰到資源主題、預設色票、選擇器語法的位置都是錯的,
而且看不出來。整個專案都是那些方言時,配對數 0、exit 3。
但部分覆蓋的兄弟(含 `Canvas` 裡的一切,Canvas 不撐滿子元素)、
藏在背板元素**裡面**的圖片仍看不到;Binding 來的顏色標「無法解析」而不猜 ——
猜了就是拿誠實的不確定去換錯誤的信心。
另:`VisualStateManager` 的狀態顏色(狀態 storyboard 的 `ColorAnimation`、brush 的 key frame,
以及 WinUI 的 `<VisualState.Setters>`)**不稽核,但有計數與逐筆位置**:
`report.json` 的 `summary.stateColors` 與 `stateColorSites` 點名每一處,console、Markdown、HTML 也會說有幾處。
那個狀態下長什麼樣只有執行期知道;基礎態照舊評。`Opacity` 動畫不計(焦點框與陰影的淡入淡出會把訊號蓋掉)。
實測:WinUI Gallery 44 處、wpfui 18 處、HandyControl 15 處、Playnite 8 處,而四個自家專案是 0 ——
這正是只有別人的專案才測得出來的那種盲區。

## 在你的專案上跑過了嗎？我想知道結果

十七條規則每一條都是真實的程式碼逼出來的。這個方法有個內建的弱點，而且它已經咬過這個
專案一次：最初四個驗證專案同一個作者、同一套寫法，於是有兩整類的 bug 在它們身上
**完全測不到代價**，直到掃了八個不相干的公開專案才浮出來。

**你的專案是我手上沒有的樣本。** 最有價值的回報是假警報——它說某處字太淺，但其實沒有。
沒人相信的工具會被關掉，所以假警報在這裡比漏報更嚴重。

[開一個 issue](https://github.com/HSU-YU-MING/cornhsu-xamlcontrast/issues/new/choose)——
表單會問清楚重現所需的東西，中英文都可以。
細節（含 PR 的要求）見 [CONTRIBUTING.md](CONTRIBUTING.md)。

## 另見

[**Parity**](https://github.com/HSU-YU-MING/cornhsu-parity) —— 同作者的姊妹專案，
同一套哲學（數值檢查、CI 把關）。Parity 回答「**實作跟設計稿一不一樣**」
（Figma vs 渲染後的真實數值）；XamlContrast 回答「**做出來的東西看不看得見**」。
一個守還原度、一個守可讀性，在同一張 PR 檢查清單上會合。

另外三支讀的是同一份 XAML，退出碼、baseline、Action 輸入都一樣：
[**XamlKeys**](https://github.com/HSU-YU-MING/cornhsu-xamlkeys)（資源鍵找不找得到）、
[**XamlFit**](https://github.com/HSU-YU-MING/cornhsu-xamlfit)（翻譯後放不放得下）、
[**XamlA11y**](https://github.com/HSU-YU-MING/cornhsu-xamla11y)（螢幕閱讀器念不念得出來、鍵盤到不到得了）。
[四支放在同一個 job](https://github.com/HSU-YU-MING/cornhsu-xamla11y/blob/main/docs/four-tools.md)（英文）。

## 授權

MIT © [許彧銘 Hsu Yu-Ming](https://cornhsu.com/)
