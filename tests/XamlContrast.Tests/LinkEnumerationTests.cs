using System.Diagnostics;

namespace XamlContrast.Tests;

/// <summary>
/// 走樹不進連結（2026-12-24 稽核）。公開 repo 的 PR 可以放一個指到 repo 外面的 junction／符號連結，
/// 舊版的 <c>Directory.EnumerateFiles(…, AllDirectories)</c> 會跟進去，把外面的 XAML 稽核進報告；
/// 指回自己的連結則讓走樹繞圈。
///
/// ⚠ Windows 上用 junction（<c>mklink /J</c>，不用開發人員模式或系統管理員）；其他平台用符號連結。
///   兩種都建不起來就**明說沒驗到**而不是靜靜通過 —— 但這兩條路在 CI 的三個平台上都建得起來。
/// </summary>
public class LinkEnumerationTests
{
    private const string Failing = """
        <Grid Background="#FFFFFF">
          <TextBlock Foreground="#EEEEEE" Text="fail"/>
        </Grid>
        """;

    internal static void Link(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        // junction：只能指目錄、不需要權限。ArgumentList 會替含空白的路徑加引號
        var start = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "/c", "mklink", "/J", link, target }) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        var err = p.StandardError.ReadToEnd();
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0 && Directory.Exists(link), $"could not create a junction: {err}");
    }

    [Fact]
    public void ALinkToAFolderOutsideTheRootIsNotAudited()
    {
        using var outside = new Fixture().File("Secret.xaml", Failing);
        using var fx = CliProjects.Passing();
        var link = Path.Combine(fx.Root, "Views");
        Link(link, outside.Root);
        Assert.True(File.Exists(Path.Combine(fx.Root, "Views", "Secret.xaml")));   // 連結真的通

        var json = Path.Combine(outside.Root, "..", Path.GetFileName(fx.Root) + "-report.json");
        var r = Cli.Run(fx.Root, "--json", json);
        try
        {
            Assert.True(r.Exit == 0, r.ToString());   // 外面那一筆 fail 沒被讀進來
            Assert.DoesNotContain("Secret.xaml", r.Out, StringComparison.Ordinal);
            Assert.Equal(1, Cli.ReadJson(json).GetProperty("summary").GetProperty("files").GetInt32());
        }
        finally
        {
            File.Delete(json);
            Directory.Delete(link);   // 先拆連結（不遞迴），再讓 Fixture 清目錄
        }
    }

    [Fact]
    public void ALinkBackToTheRootDoesNotMakeTheWalkGoRoundInCircles()
    {
        using var fx = CliProjects.Failing();
        Directory.CreateDirectory(Path.Combine(fx.Root, "Views"));
        var link = Path.Combine(fx.Root, "Views", "loop");
        Link(link, fx.Root);
        try
        {
            var r = Cli.Run(fx.Root);
            Assert.True(r.Exit == 1, r.ToString());
            Assert.Contains("files 1 ", r.Out, StringComparison.Ordinal);   // Main.xaml 一次，不是經過 loop 再一次
            Assert.DoesNotContain("loop", r.Out, StringComparison.Ordinal);
        }
        finally { Directory.Delete(link); }
    }
}
