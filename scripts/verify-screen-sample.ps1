# 畫面量測入口的示範輸出把關（--screen，1.12）
#
# 為什麼需要這支：跟 verify-readme-sample.ps1 同一個理由，而且同一個教訓。README 上
# 手貼的輸出會隨著工具改版漂掉 —— 0.5 換掉色盤那行、0.6 加了覆蓋率那行之後，靜態入口
# 的示範區塊整整漂了兩個版本沒人發現。新入口沒有理由重犯一次。
#
# 測試裡也有斷言（CliExitDecisionTests.TheMeasuredSampleFailsTheGate），但那是挑幾個
# 字串比；這支凍的是**整段**輸出，所以「多一行、少一行、順序換了」才擋得到。
#
# 示範資料是共用格式自己的回歸樣本（samples/shared-screens/，從 XamlAudit 抄來、
# scripts/verify-shared-format.sh 盯著逐位元組相同）。那份樣本裡有一組真的不合格
# （#9A9A9A 疊白底 2.81:1），所以 exit 1 才是對的 —— 跟 samples/demo 同一個設計。
#
# 用法：
#   powershell -File .\scripts\verify-screen-sample.ps1           # 驗收
#   powershell -File .\scripts\verify-screen-sample.ps1 -Update   # 用實跑結果覆寫 README 區塊
#                                                                  （diff 要人工檢視再 commit）

param([switch]$Update)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
# 正斜線：CI 會在 Linux 上以 pwsh 跑這支（同 verify-readme-sample.ps1）
$cli = Join-Path $repo 'src/XamlContrast.Cli'
$screen = Join-Path $repo 'samples/shared-screens/colours-measured.json'
$fingerprint = Join-Path $repo 'samples/shared-screens/expected-fingerprint.json'
$list = Join-Path $repo 'samples/shared-screens/expectations.json'

$targets = @(
    @{ File = 'README.md';         Heading = '## Auditing what the app actually drew' }
    @{ File = 'README.zh-Hant.md'; Heading = '## 稽核 App 真的畫出來的顏色' }
)

# ── 實跑一次，拿到權威輸出 ──────────────────────────────────────────────
# 先 build、再 --no-build 跑：建置／restore 的訊息（例如新公布 CVE 的 NU1902）
# 混進來的話，CI 會為一個無關的 PR 紅燈，而失敗訊息叫人跑 -Update，照做就把
# 警告連同 runner 路徑貼進 README
$build = & dotnet build $cli -c Release -nologo -v q 2>&1
if ($LASTEXITCODE -ne 0) {
    $build | ForEach-Object { Write-Host "$_" }
    Write-Host "dotnet build 失敗 —— 先修好建置再比對示範輸出" -ForegroundColor Red
    exit 1
}
# 樣本裡有一組真的不合格，exit 1 才是正確行為；這裡只取輸出，不看退出碼
$actual = & dotnet run --project $cli -c Release --no-build -- `
    --screen $screen --expect-fingerprint $fingerprint --expectations $list 2>&1 | ForEach-Object { "$_" }
if (-not $actual -or $actual.Count -lt 4) {
    Write-Host "跑不出示範輸出 —— 先確認 dotnet build 過得去" -ForegroundColor Red
    exit 1
}

function Normalize([string[]]$lines) {
    $out = @()
    foreach ($l in $lines) {
        $t = ($l -replace '\s+', ' ').Trim()
        if ($t.Length -gt 0) { $out += $t }
    }
    return $out
}

$expected = Normalize $actual
$anyFail = $false

foreach ($t in $targets) {
    $path = Join-Path $repo $t.File
    # 明確 UTF8：Windows PowerShell 預設用系統 ANSI 讀，中文版 README 會整份變亂碼
    $lines = @(Get-Content $path -Encoding UTF8)

    $hIdx = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Trim() -eq $t.Heading) { $hIdx = $i; break }
    }
    if ($hIdx -lt 0) {
        Write-Host "[$($t.File)] 找不到標題「$($t.Heading)」—— 錨點被改掉了，這支守門員需要跟著更新" -ForegroundColor Red
        $anyFail = $true; continue
    }

    # 標題之後的第一個 ```text 圍籬（前面還有一段 ```bash 的指令範例，不能挑到它）
    $open = -1; $close = -1
    for ($i = $hIdx + 1; $i -lt $lines.Count; $i++) {
        if ($open -lt 0) {
            if ($lines[$i].TrimEnd() -eq '```text') { $open = $i }
        } elseif ($lines[$i].TrimEnd() -eq '```') { $close = $i; break }
    }
    if ($open -lt 0 -or $close -lt 0) {
        Write-Host "[$($t.File)] 標題之後找不到完整的 ``````text 區塊" -ForegroundColor Red
        $anyFail = $true; continue
    }

    if ($Update) {
        $new = @()
        if ($open -gt 0) { $new += $lines[0..($open)] }
        $new += $actual
        $new += $lines[$close..($lines.Count - 1)]
        # 明確「UTF-8 無 BOM」：Set-Content -Encoding utf8 在 Windows PowerShell 會塞 BOM、
        # pwsh 不會，同一支腳本兩邊跑會讓 README 無謂地變動
        [System.IO.File]::WriteAllLines($path, $new, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "[$($t.File)] 區塊已用實跑結果覆寫（$($actual.Count) 行）" -ForegroundColor Cyan
        continue
    }

    $documented = Normalize @($lines[($open + 1)..($close - 1)])

    $bad = @()
    $max = [Math]::Max($documented.Count, $expected.Count)
    for ($i = 0; $i -lt $max; $i++) {
        $d = ''; $e = ''
        if ($i -lt $documented.Count) { $d = $documented[$i] }
        if ($i -lt $expected.Count) { $e = $expected[$i] }
        if ($d -ne $e) {
            if ($d -eq '') { $bad += "第 $($i + 1) 行：README 少了「$e」" }
            elseif ($e -eq '') { $bad += "第 $($i + 1) 行：README 多了「$d」" }
            else { $bad += "第 $($i + 1) 行：`n        README 寫  $d`n        實際印出  $e" }
        }
    }

    if ($bad.Count -gt 0) {
        $anyFail = $true
        Write-Host "[$($t.File)] 畫面入口的示範輸出與實際不符：" -ForegroundColor Red
        $bad | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
    } else {
        Write-Host "[$($t.File)] 畫面入口的示範輸出與實際一致（$($expected.Count) 行）" -ForegroundColor Green
    }
}

if ($Update) { Write-Host "覆寫完成 —— 檢視 git diff README*.md 後 commit" -ForegroundColor Cyan; exit 0 }
if ($anyFail) {
    Write-Host "把關失敗：README 的畫面入口示範輸出已經不是使用者會拿到的東西 —— 跑 -Update 重貼" -ForegroundColor Red
    exit 1
}
Write-Host "把關通過：兩份 README 的畫面入口示範輸出都等於實際輸出" -ForegroundColor Green
exit 0
