# xamlcontrast.config.json — 第一版 schema（M1 交付物）

> **狀態（2026-07-31）：已實作** —— CLI 自動從專案根目錄載入本檔；
> 值不合法（不是合法 JSON、型別錯、列舉值錯、範圍外、強制模式缺檔）會 exit 2，並指出出錯的欄位或區段
> （設定檔被靜默忽略等於使用者以為改了稽核標準而其實沒有）。
> 區段、陣列或陣列元素給 `null`、元素名清單裡有空字串、檔案讀不到，也一樣 exit 2 並點名欄位。
> **工具不認得的屬性名（含拼錯，例：`"minCoverge": 99`）也是設定錯誤**（1.0 起；exit 2，
> `config error: unknown property 'minCoverge' — check the spelling against docs/config-schema.md`）。
> 0.x 只警告、照跑，那一格不生效而使用者以為生效了。`$schema` 一律放行。
> 優先序：CLI 旗標 > config > 內建預設（見文末「CLI 對應」）。
> 非預設門檻會在輸出中標明（`!! non-default thresholds`）。
>
> **1.0 起凍結**：這裡的每個屬性、型別、範圍與預設值在同一個 major 裡只增不改（新增屬性 = minor）。
> 現在是 2.x：改名、刪除、改預設要等 3.0。
> 不承諾向前相容：用到 2.y 新屬性的設定檔，在較舊的 2.x 上會因為「不認得的屬性」exit 2 並點名。

> 2026-07-30。零設定是預設路徑；這個檔只在自動偵測猜錯或猜不到時用。
> 原則：**config 是逃生口，不是必經之路。** 四個驗證專案全部零設定可跑。

## 全貌

```json
{
  "palette": {
    "mode": "auto",
    "darkFile": "Resources/DarkTheme.xaml",
    "lightFile": "Resources/LightTheme.xaml",
    "csharpFile": "Services/SystemThemeService.cs",
    "csharpPattern": "\\(\"(?<key>\\w+)\"\\s*,\\s*\"(?<dark>#[0-9A-Fa-f]{6,8})\"\\s*,\\s*\"(?<light>#[0-9A-Fa-f]{6,8})\"\\)"
  },
  "thresholds": {
    "normalText": 4.5,
    "largeText": 3.0,
    "failFactor": 0.67
  },
  "classification": {
    "extraText": [],
    "extraNonText": []
  },
  "layout": {
    "overlap": [],
    "sideBySide": []
  },
  "failOn": "warn",
  "strictPalette": false,
  "failOnNewUnresolved": false,
  "minCoverage": 50,
  "rootBackground": null,
  "dialect": null,
  "ignore": {
    "requireReason": true
  },
  "stats": {
    "share": null,
    "projectId": null
  },
  "converters": {
    "constantBrushes": false
  },
  "nonText": {
    "uiComponents": false
  },
  "exclude": []
}
```

## 欄位

### palette

| 欄位 | 預設 | 說明 |
|---|---|---|
| `mode` | `"auto"` | `auto` / `pair` / `csharp` / `single` / `none`。後四個是強制模式，對應自動偵測各路徑回報的模式（見下） |
| `darkFile` / `lightFile` | 自動 | `mode: "pair"` 時指定兩份字典；`mode: "single"` 只給 `darkFile`。其他模式下忽略 |
| `csharpFile` | 自動 | `mode: "csharp"` 時指定真相源檔案。其他模式下忽略 |

這三格的路徑相對於專案根目錄，也收本機的絕對路徑與 `../`（monorepo 的共用色盤）。**網路路徑是設定錯誤**
與**裝置路徑**（2.5 起，exit 2，不論 mode、不論作業系統）：開頭是斜線或反斜線、第二個字也是斜線、反斜線或 `?` 的一律拒收 ——
`\\server\share\…`、`//server/share/…`，以及 `\\?\`、`\\.\`、`\??\` 開頭的形式（本機磁碟的裝置寫法 `\\?\C:\…` 也擋，請寫 `C:/…`）。
跟專案根目錄組起來之後的完整路徑會再檢查一次；兩次都在碰檔案系統之前。
設定檔跟著被掃的分支走，CI 光是檢查那個檔在不在就會連到那台主機（Windows 上還會送出這台機器的認證）。
**副檔名也要對**：`csharpFile` 只收 `.cs`，`darkFile`／`lightFile` 只收 `.xaml` 或 `.axaml`（不分大小寫），其他一律是設定錯誤（exit 2），
同樣在碰檔案系統之前檢查。路徑可以指到根目錄外面，所以不限副檔名的話，PR 可以叫 CI 回報機器上任何一個檔在不在
（`.git/config`、SSH 金鑰、`.env`），配上自訂的 `csharpPattern` 還能每跑一次漏出它內容的幾個位元。
| `csharpPattern` | 內建三元組 | 具名群組 `key` / `dark` / `light` 的 regex（沒有這三個名字時退回 `k` / `d` / `l`）。內建值就是 Kindling 形狀：`("Key", "#深", "#淺")`。**只在 `mode: "csharp"` 生效**，自動偵測一律用內建樣式 |

自動偵測順序（與 README「Zero-config palette detection」同一份；最初四種形狀是
2026-07-30 用四個真實專案定下來的，兩條合併字典路徑是外部專案實查後加的）。
括號裡的專案名是該路徑**最初的出處**，不代表那個專案現在走這條路——兩條合併字典路徑加入後，
目前的凍結快照裡 QuillNest 走 (1)（另一個未發行 App 的快照 2026-11-15 已移除，移除前走 (4)）：

1. **合併字典・深淺俱全**：專案裡所有定義了具 `x:Key` 的 `Color`／`SolidColorBrush` 的 XAML 併成一份色盤，每個鍵深淺兩套值都有（`pair`）。
   通常就是各個 `ResourceDictionary`；視窗在 `Window.Resources` 之類放的區域 brush 也會併進色盤，
   但那個視窗照樣受稽核（見清單下方「被認定為色盤來源」那段）
2. **配對**：dark 檔 × light 檔、brush 鍵集重疊 ≥ 50%（QuillNest 形狀；`pair`）
3. **C# 三元組**：深淺都有的來源，**優先於只有一套值的單一 XAML**（Kindling 形狀——
   它的 `Themes\DarkTheme.xaml` 有 33 個 brush 但只有深色值，真相源是 C# 陣列；
   選錯來源淺色值就全是錯的；`csharp`）
4. **合併字典・單一主題**：同 1 的聯集，但每個鍵只有一套值（`single`）
5. **單一主題**：唯一的色盤檔，深淺同值（一個未發行 App 的形狀；`single`）
6. **無色盤**：退回只算寫死色碼，**大聲喊**（Cornea 形狀；`none`）

被認定為色盤來源（或其靜態複本）、**而且根元素是 `ResourceDictionary`** 的 XAML 檔不算進 `summary.files`
（字典不是畫面），但裡面的 Style 照樣稽核。⚠ Style 的 `Template` setter 裡的 ControlTemplate 不走樹：裡面自己帶
`Foreground` 的文字元素還沒有評分，計入 unresolved（`in-style-template`）並點名位置；不在 Style 裡的 DataTemplate／ControlTemplate 照常走。自動偵測把字典依路徑裡任何位置的 dark／light 分成深淺兩組
（與 v0.6.1 相同；`darktheme.xaml`、`Dark2.xaml`、`Themes/Dark/Colors/Palette.xaml` 都算）；檔名完全看不出主題、
又有三個以上的鍵在不同字典裡值不同時，判成偵測退化並點名（`--strict-palette` 擋得住）。
色盤來自分開的深／淺 XAML 字典時（1、2 與 `mode: "pair"`），下面這些 `ResourceDictionary` **只屬於一個主題**：
檔名（不含副檔名）或最後一段資料夾切成詞後有一個詞恰好是 dark 或 light、而且定義了色票的
（`Dark.xaml`、`DarkTheme.xaml`、`Colors.Dark.xaml`；`Highlight.xaml`、`Starlight/` 不算；兩者都有就不算）；
另一個主題的對應檔（相對路徑某一段 dark↔light 互換）存在的（`Themes/Dark/Styles.xaml` ↔ `Themes/Light/Styles.xaml`；
只放 Style、沒有對應檔的 `Styles/DarkButton.xaml` 不算）；以及 `pair` 模式指定的兩個檔。裡面的 Style 只評那一欄
（另一個主題的比值是 null、對稱標 single-theme），兩個主題的字典都定義的同 key Style 在使用處依主題各自解析（元素名帶
`@dark`／`@light`），只有一個主題定義的 key 在另一個主題記 unknown-style-key（1.2 起，之前是 unknown-palette-key；點名 Style key，鏈上的 `BasedOn` 基底也算，
衍生的 Style 沒設顏色也算）。沒有設定可以把主題字典裡的 Style 宣告成共用：Style 真的共用就放到檔名沒有主題字眼的字典。
根元素是 `Application` 或它的子類別（`<prism:PrismApplication>`、帶 `<Application.Resources>` 的 `<local:App>`）的
檔是應用程式，資源是全域的。
畫面檔（`Window`、`UserControl`…）就算提供了色票也照樣稽核；它們的區域 brush 跟 WPF 的資源查找一樣只在自己那個畫面裡
看得到：在那裡蓋過色盤（字面值兩欄同值；引用 `Color` 的依主題各自解析；綁 Binding 的記為 bound-or-gradient；
引用的 `Color` 找不到記為 unknown-palette-key、點名那個 Color），只有某個畫面定義的鍵在其他檔一律是 unknown-palette-key。
反過來，路徑（相對掃描根目錄）中有資料夾（或檔名）**整段**就是 `test`／`sample`／`demo`／`example`／`spec`
（單複數皆可、可帶數字），或最後一個詞是 `Tests`／`Test`／`Specs`（`MyApp.Tests`、`UnitTests`、`e2e-tests`；
第二層以下另含 `Fixtures`／`Mocks`）的；`ExampleCorp.Core`、`TestRunner.UI`、`DemoScene` 不算。
這些檔案不當色盤候選（XAML 字典與 C# 三元組檔都一樣）、也不算應用程式根元素，但其中的 XAML 照樣受稽核。
其他地方都找不到色盤時，描述點名這些被略過的候選檔 —— 用 `mode: "pair"`（`darkFile`／`lightFile`）或 `"single"` 指定就會採用。
多 App 的 repo 裡，不屬於任何 App 的檔案只用共用區自己的字典；只有某個 App 定義的鍵在那裡是
`unknown-palette-key`（值取決於執行期的宿主，不猜）。

### thresholds

WCAG 2.x AA。`failFactor` 是「破」的分界（門檻 × `failFactor`，預設 0.67 ≈ 2/3）：
一般文字 破 < 3.015、偏低 3.015~4.5；大字級 破 < 2.01、偏低 2.01~3.0
（比值先四捨五入到小數兩位再比，所以 3.01:1 的一般文字是「破」）。
「非預設」是逐值精確比較：`0.667` 也算改了門檻。
改這些值等於改稽核標準 —— 允許，但輸出要標明用了非預設門檻。
`largeText` 大於 `normalText` 是設定錯誤（1.0 起 exit 2）：大字反而要更高的對比，幾乎一定是兩個值寫反了。相等可以。
`failFactor` 的預設維持 `0.67`（不是 `2/3`）：結論行印的是實際生效的係數，改成 2/3 只會讓 fail 線從 3.015 移到 3.0，
而且讓所有寫了 `0.67` 的設定檔變成「非預設」。

### classification

`extraText` / `extraNonText`：加進內建分類表的元素名。內建表見
`src/XamlContrast.Core/Auditor.cs` 的 `TextEls` / `NonTextEls`
（`ProgressBar` 誤判事件的教訓：排除清單優先於「有沒有 Foreground」）。
元素名先比全名，對不上再比後綴、兩表都中時取較長的那個
（`MetroProgressBar` → `ProgressBar`、`ExtendedTextBlock` → `TextBlock`）。

### layout

告訴工具**你自己的容器**怎麼排子元素，規則 17（重疊容器的兄弟背板）就不必猜：

```json
{ "layout": { "overlap": ["MyCardHost"], "sideBySide": ["MyToolbar"] } }
```

| 欄位 | 預設 | 說明 |
|---|---|---|
| `overlap` | `[]` | 子元素疊在同一格（像 `Grid` 的同一格）：前面佔滿的兄弟是後面文字的背板 |
| `sideBySide` | `[]` | 子元素排開（像 `StackPanel`）：兄弟不會是背板 |

元素名是完整的 XAML 元素名（不含命名空間前綴、大小寫相符）：寫成 `l:CardGrid` 是設定錯誤（exit 2），
宣告了卻沒有任何元素命中的名字會在 console 與 Markdown 報告點名（`!! config: layout name … matched no element`）。宣告優先於內建判斷：內建只認 `Grid`／`Canvas`／`InkCanvas`
是疊層、`*StackPanel`／`*WrapPanel`／`*DockPanel` 等是排開；其他名字以 `Panel`／`Canvas`／`Grid` 結尾的自訂容器版面未知，
可能是背板的兄弟之後的字記 `over-sibling-content`（不猜）。同一個名字同時出現在兩個清單是設定錯誤（exit 2）；
`null` 或空字串一樣 exit 2。宣告成 `overlap` 的容器所有子元素算同一格（`Grid` 才看 `Grid.Row`／`Grid.Column`）。

### failOn / strictPalette

| 欄位 | 預設 | 說明 |
|---|---|---|
| `failOn` | `"warn"` | `"warn"` = 沒達到 AA 就擋（fail 與 warn 都算，1.0 的預設）；`"fail"` = 只擋低於 fail 線的（0.x 的預設） |
| `strictPalette` | `false` | `true` = 色盤偵測失敗（退回寫死色碼模式）時 exit 3（結果不可信） |
| `failOnNewUnresolved` | `false` | 1.3 新增。`true` = `--baseline` 模式下，工具解析不了的配對比 baseline 記的多（新的檔＋原因＋值，或同一組變多處）就 exit 1。沒有 `--baseline` 時不作用，stderr 說一聲；baseline 是 1.3 之前寫的（沒有 `unresolved` 段）→ exit 2，要重跑 `--write-baseline`。見下面說明 |
| `minCoverage` | `50` | 解析成功的配對低於此百分比即 exit 3（結果不可信）—— 只解析到一小部分的「通過」沒有意義。設 `0` 關閉。比的是報告上印的那個數（四捨五入到一位） |
| `rootBackground` | — | 文件根元素的預設背景:色票鍵(`"MahApps.Brushes.ThemeBackground"`)或色碼(`"#FF202020"`)。給**主題函式庫的使用者**:視窗底色鍵多半在 repo 的主題檔裡,但「視窗 → 那個鍵」的隱含樣式住在 NuGet 套件裡(編譯成 BAML),工具看不到。鍵不在偵測到的色盤裡 → exit 2(所以覆蓋率提示會先確認你的色盤真的有那個鍵,沒有就叫你給色碼)。實測:NETworkManager 一行設定,135 組配對、覆蓋率 9.4% → 1161 組、83.5% |

配對數為 0 時 exit 3 是**不可設定的預設** —— 空掃綠燈就是謊報健康。
`minCoverage` 是同一條原則的推廣:那條線原本是二元的,而八個公開專案實測有三個
在 0.2% / 1.7% / 10.2% 的覆蓋率下照樣亮綠燈(HandyControl 342 個檔只解析出 7 組,
然後印「all pairs meet AA」)。「幾乎什麼都沒看」與「看過了都沒問題」在退出碼上
分不出來,是同一種謊報。與 `strictPalette` 一樣在**所有模式**下生效,含 `--baseline`。

`strictPalette` 在**所有模式**下都生效，包含 `--baseline` 與 `--write-baseline`
（0.6 修正前它排在退出碼判定的最尾端，兩個 baseline 分支都會提早 return 而跳過它）。
這個組合特別要緊：色盤壞掉時色票配對全變 `unresolved`、從 findings 消失，
ratchet 會把「不見了」讀成「還清了」而放行 —— 弄壞主題檔看起來像修好了所有問題。
`--write-baseline` 同理會拒絕凍結一份用退化色盤算出來的基準線。

`failOnNewUnresolved`（1.3）補的是同一個洞的小號版本：色盤沒壞、覆蓋率也沒掉到下限，但有一組既有的 fail 被改成
`{Binding}`（從 findings 消失、算成還債），或新寫了 binding、引用了色盤裡沒有的鍵。baseline 一律記 `unresolved` 段
（鍵 = 檔案｜原因｜值，不含行號，跟 fail／warn 的鍵一樣怕行號漂移），打開之後新的鍵、同鍵處數變多都 exit 1；
沒打開時 console 照樣印數字（`(not gated)`）。工具照樣不猜這些配對的顏色 —— 擋的是「看不到的地方變多了」，不是給它們評分。
⚠ 預設關：改預設是下一個 major（3.0）的事。原因的分類屬稽核語意（可以在 minor 改，寫在 CHANGELOG 的 Upgrading）：
分類變了，被改分類的位置在打開時會以新的鍵出現，照 Upgrading 的說明重跑 `--write-baseline`。
用到 `failOnNewUnresolved` 的設定檔在 1.2.x 以前會因為「不認得的屬性」exit 2。

色票值接受 WPF 的色彩字面值：`#RGB`、`#ARGB`、`#RRGGBB`、`#AARRGGBB` 與具名色（`Navy`、`Teal`…，不分大小寫）；
`SolidColorBrush` 的 `Opacity` 會折進 alpha。七位數之類的打字錯誤、非十六進位字元、讀不懂的 `Opacity`
不會進色盤（以前會被截前六位默默採用，算出一個看起來很篤定的錯比值）；
用到該鍵的地方改走 `summary.unresolved` 喊出來。合併式色盤裡，某個主題的值讀不懂時**整個鍵剔除**
（不拿另一個主題的值補上），偵測描述那行會點名（`!! N key(s) dropped — …`）。註解掉的定義不算數。

### dialect（2.0 新增）

| 欄位 | 預設 | 說明 |
|---|---|---|
| `dialect` | 不寫（`null`） | 這次稽核哪一種方言：`"wpf"`（含 WinUI／UWP）、`"avalonia"`，或 `"maui"`（2.2 起）。不分大小寫 |

- 一次只稽核一種方言。不寫的時候檔案多的那一種贏、平手歸 WPF；寫了就照寫的。其他方言的檔逐一點名、不稽核
  （`summary.nonWpfFiles`／`nonWpfFileList`）。
- 只有一種方言的專案**不需要設**，設了也是同一個答案。混合專案（同一個 repo 裡 WPF 與 Avalonia 各有一份前端）才需要：
  檔案數會漂，搬進一批 `.axaml` 就可能讓整批 WPF 的檔從稽核裡消失。
- 認不得的值是設定錯誤（exit 2，`dialect must be one of 'wpf', 'avalonia', 'maui', got 'avalonai'`）——
  不會默默退回 `wpf`：那樣整個 Avalonia 專案會被當成「別的方言」點名、0 組配對，而使用者以為自己已經宣告過了。
  `null` 等於沒寫。
- 用到 `dialect` 的設定檔在 1.x 上會因為「不認得的屬性」exit 2；`"maui"` 在 2.1.x 以前是設定錯誤。

### exclude（1.12 新增）

| 欄位 | 預設 | 說明 |
|---|---|---|
| `exclude` | `[]` | 不稽核的 XAML：專案內相對路徑**含有**這幾段字的檔案（不分大小寫）。命令列的 `--exclude` 會再加上來（兩邊取聯集）。空字串是設定錯誤 —— `Contains("")` 恆真，一個空值會把整個專案排掉、然後報告說「0 組配對」 |

- ⚠ **「不稽核」不等於「不讀」**：色盤偵測、具名 Style 索引與轉換器索引照舊掃全專案。排掉 `Themes/` 不會讓那裡定義的色票解不出來（實跑驗過），只會讓那幾個檔自己不被走樹。反過來做（連索引都篩）會讓覆蓋率無聲崩掉，那比沒有這個欄位更糟。
- ⚠ 具名 Style **在定義處**檢查（避免同一個 Style 被每個用到它的元素各報一次）。所以排掉放共用樣式的資料夾，等於那裡的 Style 這次都沒被稽核 —— 即使用到它們的畫面還在看。報告裡看得出來：`summary.files` 會少。
- 把全部檔案都排掉是 exit 3（結果不可信），不是 exit 0。
- `--only <file|folder>` 只有命令列有，**config 不收**：「這次只看哪裡」是當下的意圖，寫進設定檔會變成一個長期生效、而且在報告裡看不出來的縮水。

### ignore

`requireReason`（預設 `true`）：理由必填。完全沒寫理由的 `<!-- xamlcontrast-ignore -->`
視為無效並警告（不壓，記入 `summary.invalidIgnores`）；設成 `false` 時它也生效。
標記要一字不差（小寫、有冒號、理由在同一行）：寫錯的變體（大小寫不同、冒號後沒有理由、漏冒號、
理由換到第二行）不壓，同樣記入 `summary.invalidIgnores` 並警告，配對照報。
被壓掉的項目計入 `summary.suppressed`。

### stats（1.1 新增）

匿名使用統計（README「Anonymous usage statistics」；協定是 stats-collector 的 `PROTOCOL.md`）。

| 欄位 | 預設 | 說明 |
|---|---|---|
| `share` | 不寫（`null`） | `false` = 不送。不寫或 `true` = 不表態，照工具的預設（1.1 預設會送）。只收 `true`／`false`：`"false"`（字串）、`0` 是設定錯誤（exit 2，`stats.share must be true or false`） |
| `projectId` | 不寫（`null`） | 你自己編的專案 ID，讓同一個專案的多次執行歸在一起：16–64 個 `A-Z` `a-z` `0-9` `_` `-`。工具不會從 repo 名稱、路徑或機器資訊算出 ID —— 不寫就沒有 ID，資料對應不到任何人。格式不對是設定錯誤（exit 2），點名長度或哪一個字元（`stats.projectId must be 16-64 characters, got 9`） |

`share: false` 只是關掉統計的其中一個開關：環境變數 `DO_NOT_TRACK=1`、`XAMLCONTRAST_SHARE_STATS=false`、
`CORNHSU_SHARE_STATS=false` 與 Action 的 `share-stats: false` 一樣有效，任何一個說不送就不送（DO_NOT_TRACK 最優先）。
`"stats": null` 是設定錯誤；`"stats": {}` 等於沒寫。用到 `stats` 的設定檔在 1.0.x 上會因為「不認得的屬性」exit 2（見文件開頭）。

### converters（1.2 新增）

| 欄位 | 預設 | 說明 |
|---|---|---|
| `constantBrushes` | `false` | `true` = 讀專案裡的 `*.cs`，找實作 `IValueConverter` 的類別；`Convert` 的**每一條**回傳路徑都是固定 Brush 字面值的，經過它的顏色每個候選各評一次 |

「選到時會變色」的按鈕常寫成 `Background="{Binding ActiveTool, Converter={StaticResource ActiveBrush}, ConverterParameter=Pen}"`，
顏色寫死在 C# 裡，1.1 一律算 `bound-or-gradient`。打開之後：

- **不猜條件、每一種都評**：`a ? On : Off`、`if … return On; return Off;`、switch 運算式的每一臂都是候選；一個候選一組配對（跟觸發態一樣，
  一個狀態一組），報告的底（或字色）寫成「資源鍵→欄位名」（`ActiveBrush→On`），也是 baseline 鍵的一部分 —— C# 裡把顏色調暗，
  鍵不變，`worst` 抓得到惡化。
- **認得的字面值**：`Brushes.X`、`new SolidColorBrush(Colors.X)`、`new SolidColorBrush(Color.FromRgb(r, g, b))`、`Color.FromArgb(a, r, g, b)`
  （整數字面值 0–255），以及同一個類別裡只指派一次的 `readonly` 欄位、只有 `get` 的屬性（例：`static readonly SolidColorBrush On = new(Color.FromRgb(0x53, 0x4A, 0xB7))`）。
- **照舊看不懂（`bound-or-gradient`）**：任何一條回傳路徑不是固定字面值（算出來的、`DependencyProperty.UnsetValue`、`Binding.DoNothing`、`null`、
  讀屬性或外部的值、物件初始設定式）；同名的類別不只一個；`partial` 類別；Binding 帶 `FallbackValue`／`TargetNullValue`；
  字與底都來自轉換器（哪個配哪個不知道）；半透明的一層疊在轉換器的底上。半透明、`Transparent` 的候選會疊在後面的底上評；元素的 `Opacity` 照算。
- **計數**：`summary.converterPairs` 是這樣評出來的配對數（含在 `pairs` 裡）；console 列出用到的轉換器，不是固定顏色的點名原因。
- 這是讀 `*.cs` 的文字分析（不編譯、不執行）：看不懂的寫法一律「不是固定的」，往 unresolved 那邊錯。
- ⚠ 預設關：讀 `*.cs` 找轉換器是擴大稽核範圍（凍結面第 9 面），改預設要等下一個 major（3.0）。`"converters": null` 是設定錯誤；
  用到 `converters` 的設定檔在 1.1.x 以前會因為「不認得的屬性」exit 2。

### nonText（1.4 新增）

| 欄位 | 預設 | 說明 |
|---|---|---|
| `uiComponents` | `false` | `true` = 輸入控制項（`TextBox`、`PasswordBox`、`ComboBox`、`CheckBox`、`RadioButton`、`DatePicker`、`NumberBox`、`AutoSuggestBox`，比對名稱後綴）的框線或底色跟周圍的底比，3:1（WCAG 1.4.11） |

- **框線與底色取高的那一個**：條文要的是「認得出這是一個控制項」，兩者有一個夠就算過。兩個都看得懂才比；有一個看不懂、
  另一個又不夠時記 unresolved（看不懂的那個可能就是認得出控制項的那一個），同一個控制項同一個值只記一次。
- **看哪個 Style**：元素自己的（`Style=` 或行內），沒有就是那個型別的隱含樣式。模板根寫死的 `Background`／`BorderBrush`
  勝過 Style 的 Setter（Setter 畫不到根上）；`{TemplateBinding …}` 照 Setter 走。`BorderThickness` 字面是 0、顏色是
  `Transparent` 都等於沒有。三樣都沒寫的控制項不評（系統主題畫的，跟著作業系統走）。
- **狀態**：控制項自己的 Style 與模板裡的觸發器各評一次，標籤 `base`／`focus`（`IsFocused`、`IsKeyboardFocused`、
  `IsKeyboardFocusWithin`）／`trigger`。不評：只有 `IsMouseOver`／`IsPressed` 的（條文不要求看得出來）、巢狀 Style 與巢狀模板裡的
  （`ItemContainerStyle` 的項目、模板裡 `ToggleButton` 自己的模板 —— 那是別的元素的狀態）、停用態（豁免，計進 `disabledExempt`）。
- **焦點框**：`FocusVisualStyle="{StaticResource K}"`（元素或 Style 的 Setter）指向的 Style，模板裡第一個 `Stroke`／`BorderBrush`，
  對著控制項平常的底評；那個元素的 `Margin` 有負值（畫在控制項外面）時對著周圍的底。任何元素都看，不限上面的清單。
- **報告**：`findings[].component` 是 `border`／`fill`／`focus-visual`（文字是 `null`），`threshold` 3，`isText` false；
  元素欄寫成 `TextBox border⊕Style[implicit TextBox]/focus`。`summary.uiComponentPairs` 是這樣評的配對數（含在 `pairs` 裡）。
- ⚠ 預設關：多評一類配對是擴大稽核範圍（凍結面第 9 面），改預設要等下一個 major（3.0）。`"nonText": null` 是設定錯誤；
  用到 `nonText` 的設定檔在 1.3.x 以前會因為「不認得的屬性」exit 2。

## CLI 對應

CLI > config > 內建預設。

| config | 旗標 | 覆寫的方向 |
|---|---|---|
| `failOn` | `--fail-on <warn\|fail>` | 兩個方向（1.0 起）：config 寫 `"warn"`，`--fail-on fail` 會放寬回只擋 fail。0.x 的旗標只能加嚴 —— 預設改成 warn 之後，那會讓 `--fail-on fail` 永遠放不寬 |
| `minCoverage` | `--min-coverage <0-100>` | 兩個方向 |
| `strictPalette` | `--strict-palette` | 只能打開（沒有關掉的旗標）：config 寫了 `true` 就一律生效 |
| `failOnNewUnresolved` | `--fail-on-new-unresolved` | 只能打開（同上）。旗標沒有 `--baseline` 是用法錯誤（exit 2）；config 沒有 `--baseline` 只提示 —— 同一份 config 也給 `--write-baseline` 與一般稽核用 |

GitHub Action 的 `fail-on`／`min-coverage` 留空時不傳旗標，交給 config（沒有就是內建預設）。
Action 沒有對應 `failOnNewUnresolved` 的 input（input 一加就凍結）：要在 Action 裡打開，寫在 config。
