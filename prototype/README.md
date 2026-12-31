# 對照程式（`ContrastOracle`）

拿真的 WPF 視窗畫出來的像素，對照工具靜態解析出來的那一對顏色。Windows 才跑得動，不在 `XamlContrast.slnx` 裡。

```bash
dotnet build prototype/ContrastOracle -c Release
./prototype/ContrastOracle/bin/Release/net10.0-windows/contrastoracle.exe          # 21 案全跑（ok 20 ＋ 宣告的盲區 1）
./prototype/ContrastOracle/bin/Release/net10.0-windows/contrastoracle.exe direct   # 只跑一案
```

## 為什麼要有它

這支工具唯一的 Fail 級判定靠兩件事。WCAG 的算術由 `WcagTests` 釘著（21.0、1.0、邊界的 4.54）；
「這個元素最後用到哪兩個顏色」—— 樣式鏈、隱含樣式、`BasedOn`、觸發器、繼承、模板分層一路推出來的那一對 ——
在這之前只有工具自己的單元測試，而那測的是工具自己的邏輯。這支程式把同一份 XAML 載進真的 WPF 視窗、讀畫出來的像素，兩邊比。

- **一案一組配對**：固定案例寫進暫存專案跑真的 `Auditor`，再把同一份 XAML 丟進視窗（螢幕外、不搶焦點），
  藏起文字拍一張取底色、亮的那一張取字形核心當字色。
- **兩邊都給得出一對顏色時必須一致**；靜態說不知道算漏看，不算錯。
- **已知盲區要逐案宣告**（`Case.KnownGap`）。沒宣告盲區卻說不知道，算錯 —— 不然「本來解析得出來的路退化成不知道」會印得跟盲區一模一樣。
- 半透明的字色：每個像素先疊回底色（`預乘值 + 底色 ×（1 − alpha）`）再比，不直接跳過不滿 alpha 的像素。
- 案例名打錯一律 exit 2，不當成「沒有符合的案例」跑完 0 個然後綠。

第一次跑（2026-12-15）就抓到一個會給假綠燈的錯：元素自己那份模板畫的底被整個忽略（修正記在 CHANGELOG）。

改它的時候自己跑 `dotnet format prototype/ContrastOracle/ContrastOracle.csproj`：它不在方案裡，CI 的 `format` 那一關檢查不到。
