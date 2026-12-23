# 建筑整体 3D 与旧版比较。把 cases.json 的几个用例当作一个工事的各层，用旧版源码生成 3D，再与新版逐个部件比较。
#   ./tools/Regression/run-3d.ps1
# 需要先运行 run.ps1（用它生成的解析结果）。返回值：0 = 全部一致，1 = 有差异
param(
    [string]$LegacyRepo = 'D:\code\jw',
    [string]$LegacyCommit = '62a8e17ab5d7ec3d73e1d3f0a0bff62ff22ddb9a'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$work = Join-Path $root 'artifacts\regression'
$legacySrc = Join-Path $work ('src-' + $LegacyCommit.Substring(0, 7))
$baseline = Join-Path $work ('baseline-' + $LegacyCommit.Substring(0, 7))
if (-not (Test-Path $baseline)) { throw '请先运行 run.ps1' }

# 一行 = 一个工事（从下层开始的用例名）
$groups = @(
    @('1F-auto', '2F-auto'),
    @('2FA-auto', '3FA-auto'),
    @('RF-auto', '4F-auto'),
    @('W1-auto', 'W2-auto'),
    @('2F-H200-auto', '2FC-auto', '2F-auto')
)

if (-not (Test-Path (Join-Path $legacySrc 'JwBeam3D'))) {
    $zip = "$legacySrc-3d.zip"
    & git -C $LegacyRepo archive --format=zip -o $zip $LegacyCommit JwBeam3D RGBControls/Classes/Building3DMapper.cs
    if ($LASTEXITCODE -ne 0) { throw '导出旧版源码失败' }
    Expand-Archive $zip $legacySrc
    Remove-Item $zip
}
function Invoke-Build([string[]]$BuildArgs) {
    & dotnet build @BuildArgs -v q -nologo -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
}
Invoke-Build @((Join-Path $PSScriptRoot 'Building3DBaseline\Building3DBaseline.csproj'), '-c', 'Release', "-p:LegacySrc=$legacySrc", '-o', (Join-Path $work 'bin-baseline3d'))
Invoke-Build @((Join-Path $root 'tools\ParseRegression\ParseRegression.csproj'), '-c', 'Release', '-o', (Join-Path $work 'bin-check'))

$out = Join-Path $work 'out3d'
New-Item -ItemType Directory -Force $out | Out-Null
$bad = 0
foreach ($g in $groups) {
    $file = Join-Path $out (($g -join '+') + '.json')
    & (Join-Path $work 'bin-baseline3d\Building3DBaseline.exe') $baseline $file @g | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "旧版 3D 生成失败：$g" }
    & (Join-Path $work 'bin-check\ParseRegression.exe') check3d $baseline $file @g
    if ($LASTEXITCODE -ne 0) { $bad++ }
}
"3D 合計 $($groups.Count) 件：一致 $($groups.Count - $bad)、差異 $bad"
if ($bad -gt 0) { exit 1 }
