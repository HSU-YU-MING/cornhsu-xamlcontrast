using System.Runtime.InteropServices;

namespace XamlContrast.Tests;

/// <summary>
/// 不看時鐘守複雜度（2026-12-25 資安掃描補的）：同一件事做 n 與 factor×n，回成長的次方。
/// 線性是 1、n log n 約 1.1、**二次方是 2**。機器一忙兩邊一起變慢，商不變 —— 所以它取代牆鐘預算。
///
/// <para>照 XamlA11y 的 <c>Kit.Growth</c> 抄的（那邊的 CLAUDE.md「不看時鐘怎麼守複雜度」有完整的來龍去脈）。
/// 四個細節都是那邊量出來才加的，不要精簡掉：</para>
/// <list type="number">
/// <item>**先暖機三次**：.NET 的分層編譯要跑過幾輪才換成最佳化過的程式碼，暖機不夠會把小的那一邊拖慢、
/// 把次方壓小 —— 那正是會放過二次方的方向（XamlA11y 一條測試暖機一次量到 1.32、暖機三次是 1.9）。</item>
/// <item>**各跑 <c>times</c> 次取最小值，小的、大的輪流跑**：卡頓只會讓某一次變慢，最小值對雜訊是穩的；
/// 分兩段量的話一陣忙只落在其中一邊。</item>
/// <item>**兩邊都要大到量得出來**：小的那邊落在雜訊裡，算出來的就是雜訊的次方。</item>
/// <item>**準備的那一段不計時**：<c>prepare(n)</c> 回傳要量的那個動作。</item>
/// </list>
/// <para>⚠ <c>threadCpu: true</c> 量這條執行緒自己用掉的 CPU（Windows <c>QueryThreadCycleTime</c>、Linux
/// 與 macOS 的 <c>CLOCK_THREAD_CPUTIME_ID</c>，兩邊常數不同），計時那段前後清記憶體、盡量不准整理 —— 短的工作量用它，不然大的那一輪
/// 每次都要排隊、小的那一輪不用，乾淨的程式碼加壓量到過 2.91。**只能給單執行緒的工作用。**</para>
/// <para>⚠ 門檻每一處自己訂，而且量到的值寫在呼叫的地方（常數項會把次方往下壓，線性的程式碼量起來不一定剛好是 1）。
/// 斷言一律寫 <c>&lt; Growth.Quadratic - 餘裕</c>，不要寫裸數字。</para>
/// </summary>
internal static class Growth
{
    /// <summary><see cref="Of"/> 回的次方到了這裡就是二次方。</summary>
    public const double Quadratic = 2;

    public static double Of(Func<int, Action> prepare, int small, int factor = 4, int times = 2, int warmups = 3, bool threadCpu = true)
    {
        for (var w = 0; w < warmups; w++) prepare(small)();
        double a = double.MaxValue, b = double.MaxValue;
        for (var i = 0; i < times; i++)
        {
            a = Math.Min(a, Once(small));
            b = Math.Min(b, Once(small * factor));
        }
        var g = Math.Log(b / a) / Math.Log(factor);
        if (Environment.GetEnvironmentVariable("GROWTH_LOG") is { Length: > 0 } log)
            File.AppendAllText(log, $"{small}\t{a:0.000}\t{b:0.000}\t{g:0.00}\n");
        return g;

        double Once(int n)
        {
            var run = prepare(n);
            if (threadCpu)
            {
                // 「不准整理」是整個行程一份，xUnit 又會平行跑測試類別：一次只准一條量（XamlA11y 的 CI 真的踩到過）
                lock (NoGcGate)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    var noGc = GC.TryStartNoGCRegion(240_000_000);
                    try
                    {
                        if (ThreadCpu() is { } before)
                        {
                            run();
                            return ThreadCpu()!.Value - before;
                        }
                        // ⚠ 沒有執行緒 CPU 可讀的系統退回牆鐘時，也要在這道鎖與「不准整理」裡面量。
                        // 第一版在這裡就跳出去、在鎖外面量，macOS 的 CI 量到 1.68（大的那一輪在計時裡整理記憶體）
                        var wall = System.Diagnostics.Stopwatch.StartNew();
                        run();
                        return wall.Elapsed.TotalSeconds;
                    }
                    finally
                    {
                        // 別的測試在這段時間裡整理了記憶體或配置超過額度，區段會自己結束；那時再 End 會丟例外
                        if (noGc && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion)
                        {
                            try { GC.EndNoGCRegion(); }
                            catch (InvalidOperationException) { }
                        }
                    }
                }
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            run();
            return clock.Elapsed.TotalSeconds;
        }
    }

    private static readonly object NoGcGate = new();

    /// <summary>這條執行緒自己用掉的 CPU（Windows 是週期數、Linux／macOS 是秒，只拿來相除，單位不重要）；別的系統回 null，退回牆鐘。</summary>
    private static double? ThreadCpu()
    {
        if (OperatingSystem.IsWindows()) return QueryThreadCycleTime(GetCurrentThread(), out var cycles) ? cycles : null;
        // ⚠ macOS 也有執行緒 CPU，只是常數不一樣（<time.h>：Linux 3、macOS 16）。之前 macOS 一律退回牆鐘，
        //   而 xUnit 平行跑的別的測試會搶走 runner 的核心：CI 量到 classes 1.54、class 2.68（比二次方還陡 —— 是雜訊，不是演算法）
        var clockId = OperatingSystem.IsLinux() ? 3 : OperatingSystem.IsMacOS() ? 16 : -1;
        if (clockId < 0) return null;
        try { return clock_gettime(clockId /* CLOCK_THREAD_CPUTIME_ID */, out var t) == 0 ? t.Sec + t.Nsec / 1e9 : null; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

    [DllImport("libc")]
    private static extern int clock_gettime(int clock, out TimeSpec time);

    private struct TimeSpec
    {
        public long Sec;
        public long Nsec;
    }
}
