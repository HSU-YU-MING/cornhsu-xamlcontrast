namespace XamlContrast.Core;

/// <summary>
/// 分級與對稱是「兩個獨立的問題」，不可混為一談。
///
/// ⚠ 2026-07-30 修正的重大缺陷（先後在一個未發行 App 與 Kindling 上實證）：
///   舊版把「兩個主題都低而且差不多」直接判成『刻意低對比（設計意圖）』並藏起來。
///   但對稱不是意圖的證據 —— 兩邊一樣糟就只是兩邊都糟。
///   「這是不是刻意的裝飾」只有看它在畫什麼才知道，工具不猜 —— 一律報出來由人判斷。
///
///   等級（絕對對比）：fail &lt; 門檻×failFactor（預設 0.67）／ warn 其間 ／ ok ≥ 門檻 ／ decorative 不設限
///   對稱（跨主題）  ：single-theme ／ both-low（色票本身不夠，換主題救不了）
///                     dark-fails / light-fails（設計意圖沒跨主題保住）
/// </summary>
public static class Grader
{
    public static void Grade(AuditResult result)
    {
        // 單一主題：色盤裡沒有任何深淺不同的值（空色盤也算 —— 寫死色碼恆等）
        var singleTheme = result.Detection.Palette.IsSingleTheme;

        foreach (var f in result.Findings)
        {
            // 只存在於一個主題的配對沒有「另一個主題」可比：落差 0
            var worst = f.Worst;
            var best = f.Theme is null ? Math.Max(f.RatioDark, f.RatioLight) : worst;
            f.Gap = Math.Round(best - worst, 2);

            // 門檻依元素而異：一般文字 4.5、大字級 3.0、裝飾元素不設限（Need = 0）；
            // failFactor 可由 config 覆寫（改它等於改稽核標準，Report 會標明非預設）
            f.Category = Rank(worst, f.Need, result.Config.Thresholds.FailFactor);

            // 對稱只在「沒過」的配對上有意義 —— 問的是「這個問題換主題救不救得回來」。
            // 合格的配對沒有問題要救，硬分類會給出 21:1 卻標 both-low（＝色票太弱）
            // 這種自相矛盾的輸出。人看的報告只印 fail/warn 所以看不到，但 JSON 全印。
            f.Symmetry =
                f.Category is not (Category.Fail or Category.Warn) ? Symmetry.NotApplicable :
                singleTheme || f.OneThemeOnly ? Symmetry.SingleTheme :
                f.Gap < 1.5 ? Symmetry.BothLow :
                f.RatioLight < f.RatioDark ? Symmetry.LightFails :
                Symmetry.DarkFails;
        }
    }

    /// <summary>
    /// 等級（絕對對比）：門檻依元素而異 —— 一般文字 4.5、大字級 3.0、裝飾元素不設限（<paramref name="need"/> = 0）；
    /// <paramref name="failFactor"/> 可由 config 覆寫（改它等於改稽核標準，Report 會標明非預設）。
    ///
    /// ⚠ 這一段**與色盤偵測無關**，所以它自己一個函式：實測入口（<c>--screen</c>）量到的是螢幕上的顏色，
    /// 那裡沒有色盤可偵測、也沒有「另一個主題」可比，但「幾比幾算過關」必須跟靜態入口逐位相同 ——
    /// 兩個入口各寫一次這個梯子，就是遲早會分叉的兩套稽核標準。對稱（<see cref="Symmetry"/>）留在
    /// <see cref="Grade"/> 裡，因為它要問色盤是不是單主題。
    /// </summary>
    public static Category Rank(double worst, double need, double failFactor) =>
        need <= 0 ? Category.Decorative :
        worst >= need ? Category.Ok :
        worst < need * failFactor ? Category.Fail :
        Category.Warn;
}
