# 新旧两版的回归比对。一条命令完成：准备旧版基准 → 编译新版 → 逐用例比较 → 汇总差异。
#   ./tools/Regression/run.ps1                    全部用例
#   ./tools/Regression/run.ps1 -Case 2FA*         只跑名字匹配的用例
#   ./tools/Regression/run.ps1 -Rebuild           重新生成基准
# 返回值：0 = 全部一致，1 = 有差异
param(
    [string]$Case = '*',
    [string]$LegacyRepo = 'D:\code\jw',
    # 固定的旧版提交。旧版有新改动要同步时，改这里
    [string]$LegacyCommit = '62a8e17ab5d7ec3d73e1d3f0a0bff62ff22ddb9a',
    [switch]$Rebuild,
    [int]$Parallel = 6
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$drawings = Join-Path $PSScriptRoot 'drawings'
$casesFile = Join-Path $PSScriptRoot 'cases.json'
$work = Join-Path $root 'artifacts\regression'
$legacySrc = Join-Path $work ('src-' + $LegacyCommit.Substring(0, 7))
$baseline = Join-Path $work ('baseline-' + $LegacyCommit.Substring(0, 7))
$outDir = Join-Path $work 'out'
New-Item -ItemType Directory -Force $baseline, $outDir | Out-Null

$names = @((Get-Content $casesFile -Raw -Encoding UTF8 | ConvertFrom-Json) | ForEach-Object { $_.name } | Where-Object { $_ -like $Case })
if ($names.Count -eq 0) { throw "没有匹配的用例：$Case" }

function Invoke-Build([string[]]$BuildArgs) {
    & dotnet build @BuildArgs -v q -nologo -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
}

# 每个用例一个进程（旧版的设定是静态变量），同时跑 $Parallel 个
function Invoke-Cases([string]$Exe, [scriptblock]$ArgsOf, [string[]]$Names) {
    $running = @(); $queue = [System.Collections.Queue]::new($Names)
    while ($queue.Count -gt 0 -or $running.Count -gt 0) {
        while ($queue.Count -gt 0 -and $running.Count -lt $Parallel) {
            $n = $queue.Dequeue()
            $argLine = (& $ArgsOf $n | ForEach-Object { '"' + $_ + '"' }) -join ' '
            $p = Start-Process $Exe $argLine -NoNewWindow -PassThru -RedirectStandardOutput (Join-Path $outDir "$n.log") -RedirectStandardError (Join-Path $outDir "$n.err.log")
            $null = $p.Handle # 不取句柄的话，进程结束后拿不到 ExitCode
            $running += [pscustomobject]@{ Name = $n; Process = $p }
        }
        Start-Sleep -Milliseconds 100
        foreach ($r in @($running | Where-Object { $_.Process.HasExited })) { [pscustomobject]@{ Name = $r.Name; Code = $r.Process.ExitCode } }
        $running = @($running | Where-Object { -not $_.Process.HasExited })
    }
}

# 1. 旧版基准：从指定提交导出源码后编译，不使用、也不改动旧仓库的工作区
$missing = @($names | Where-Object { $Rebuild -or -not (Test-Path (Join-Path $baseline "$_\case.json")) })
if ($missing.Count -gt 0) {
    if (-not (Test-Path $legacySrc)) {
        $zip = "$legacySrc.zip"
        & git -C $LegacyRepo archive --format=zip -o $zip $LegacyCommit Directory.Build.props Directory.Build.targets JwCore JwLogging JwShapeCommon JwwHelperNet RGBJWMain/template100.jww RGBJWMain/template150.jww RGBJWMain/template200.jww
        if ($LASTEXITCODE -ne 0) { throw '导出旧版源码失败' }
        Expand-Archive $zip $legacySrc
        Remove-Item $zip
        # 旧版唯一依赖线程先后的地方改为顺序执行（说明见 SequentialFor.cs.txt）
        Copy-Item (Join-Path $PSScriptRoot 'WinFormsBaseline\SequentialFor.cs.txt') (Join-Path $legacySrc 'JwShapeCommon\SequentialFor.cs')
        $rect = Join-Path $legacySrc 'JwShapeCommon\JwFileHandle.Rectangles.cs'
        $code = [IO.File]::ReadAllText($rect)
        $seq = $code.Replace('Parallel.For(0, n, (i, state) =>', 'SequentialFor.Run(n, (i, state) =>')
        if ($seq -eq $code) { throw '旧版 FindRectangles 的写法变了，请更新 run.ps1 中的顺序化替换' }
        [IO.File]::WriteAllText($rect, $seq)
    }
    Invoke-Build @((Join-Path $PSScriptRoot 'WinFormsBaseline\WinFormsBaseline.csproj'), '-c', 'Release', "-p:LegacySrc=$legacySrc", '-o', (Join-Path $work 'bin-baseline'))
    $exe = Join-Path $work 'bin-baseline\WinFormsBaseline.exe'
    Invoke-Cases $exe { param($n) $casesFile; $drawings; $baseline; $n } $missing | Where-Object { $_.Code -ne 0 } |
        ForEach-Object { Write-Warning "基准生成失败：$($_.Name)（$(Join-Path $outDir "$($_.Name).err.log")）" }
}

# 2. 新版
Invoke-Build @((Join-Path $root 'tools\ParseRegression\ParseRegression.csproj'), '-c', 'Release', '-o', (Join-Path $work 'bin-check'))
$results = @(Invoke-Cases (Join-Path $work 'bin-check\ParseRegression.exe') { param($n) 'check'; $baseline; $drawings; $outDir; $n } $names)

# 3. 汇总
$report = foreach ($n in $names) {
    $f = Join-Path $outDir "$n\report.md"
    if (($results | Where-Object Name -eq $n).Code -in 0, 1 -and (Test-Path $f)) { Get-Content $f -Encoding UTF8 }
    else { "### ${n}：**実行に失敗**（$(Join-Path $outDir "$n.err.log")）" }
}
$reportFile = Join-Path $work 'report.md'
$report | Set-Content $reportFile -Encoding UTF8
$report | Where-Object { $_ -match '^###|差異' } | ForEach-Object { if ($_.Length -gt 420) { $_.Substring(0, 420) + '…' } else { $_ } }
$ok = @($results | Where-Object { $_.Code -eq 0 }).Count
"合計 $($names.Count) 件：一致 $ok、差異 $($names.Count - $ok)　詳細 $reportFile"
if ($ok -ne $names.Count) { exit 1 }
