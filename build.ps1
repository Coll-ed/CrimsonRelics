# CrimsonRelics 构建脚本：编译 + 组装成可直接放进 mods\ 的完整模组目录
#
# 用法：
#   pwsh -File build.ps1              # 编译并组装到 dist\CrimsonRelics\
#   pwsh -File build.ps1 -Clean       # 先清 dist\ 再编译
param(
    [string]$ProjectDir = $PSScriptRoot,
    [string]$DistDir = (Join-Path $PSScriptRoot 'dist'),
    [switch]$Clean
)
$ErrorActionPreference = 'Stop'

$csproj = Join-Path $ProjectDir 'CrimsonRelics.csproj'
$stage = Join-Path $DistDir 'CrimsonRelics'
if (-not (Test-Path $csproj)) { throw "路径不存在: $csproj" }

if ($Clean -and (Test-Path $DistDir)) { Remove-Item -Recurse -Force $DistDir }

Write-Output "[1/3] dotnet build $csproj"
& dotnet build $csproj -v m --nologo
if ($LASTEXITCODE -ne 0) { throw "编译失败（exit $LASTEXITCODE）" }

Write-Output "[2/3] 组装模组目录 → $stage"
New-Item -ItemType Directory -Force -Path $stage | Out-Null
foreach ($f in 'CrimsonRelics.dll', 'CrimsonRelics.pdb') {
    $src = Join-Path $stage $f
    if (-not (Test-Path $src)) { throw "编译产物缺失: $src" }
}
Copy-Item (Join-Path $ProjectDir 'mod\CrimsonRelics.json') $stage -Force

# 素材 pck：游戏用 ProjectSettings.LoadResourcePack(<mod>\CrimsonRelics.pck) 挂到 res:// 根，
# 所以 pck 里必须是 images/events/... 这样的相对路径。
#
# 关键：**必须走 Godot 的导入管线**。直接 PCKPacker 塞原始 png 的话，游戏里
# FileAccess.FileExists=True 但 ResourceLoader.Exists=False，图标/立绘全是空白 ——
# 导出构建把 png 当「资源」需要 .import 说明 + .ctex 本体。
# 所以：assets → 临时 Godot 工程 → --import → 只打包 images/ 与 .godot/imported/。
$godot = 'D:\Godot\Godot_v4.5.1-stable_mono_win64\Godot_v4.5.1-stable_mono_win64_console.exe'
$packProj = Join-Path $ProjectDir 'pack'
$assets = Join-Path $ProjectDir 'assets'
$pckOut = Join-Path $stage 'CrimsonRelics.pck'
if ((Test-Path $godot) -and (Test-Path $assets)) {
    Write-Output "[2.5/3] 导入素材（Godot --import）"
    $importProj = Join-Path $packProj 'importproj'
    if (Test-Path $importProj) { Remove-Item -Recurse -Force $importProj }
    New-Item -ItemType Directory -Force -Path $importProj | Out-Null

    # 最小工程：只要能被 Godot 打开并导入资源
    @(
        'config_version=5',
        '',
        '[application]',
        'config/name="CrimsonRelicsPack"'
    ) | Set-Content -Path (Join-Path $importProj 'project.godot') -Encoding UTF8

    # 按游戏约定放在模组自己的目录下：res://CrimsonRelics/images/... 与 res://CrimsonRelics/localization/...
    # （见 ModManager.cs:115 —— 模组本地化只从 res://<modId>/localization/<lang>/ 读）
    $modRoot = Join-Path $importProj 'CrimsonRelics'
    New-Item -ItemType Directory -Force -Path $modRoot | Out-Null
    Copy-Item (Join-Path $assets 'images') (Join-Path $modRoot 'images') -Recurse -Force
    $locSrcDir = Join-Path $ProjectDir 'localization'
    if (Test-Path $locSrcDir) {
        Copy-Item $locSrcDir (Join-Path $modRoot 'localization') -Recurse -Force
    }

    & $godot --headless --path $importProj --import 2>&1 | Select-Object -Last 5
    $imported = Get-ChildItem (Join-Path $importProj '.godot\imported') -File -ErrorAction SilentlyContinue
    if (-not $imported) { throw "Godot 导入没有产出 .godot\imported\* —— pck 里不会有可加载纹理" }
    Write-Output ("       导入产物 " + $imported.Count + " 个，例如 " + $imported[0].Name)

    Write-Output "[2.7/3] 打包素材 pck"
    $env:PCK_SRC = $importProj
    $env:PCK_OUT = $pckOut
    & $godot --headless --path $packProj --script res://pack.gd | Select-Object -Last 3
    if (-not (Test-Path $pckOut)) { throw "pck 打包失败（$pckOut）" }
} else {
    Write-Output "[2.5/3] 跳过 pck（找不到 Godot 或 assets）"
}

# 本地化：只在 pck 里（res://CrimsonRelics/localization/<lang>/*.json）。
# 不再往模组目录里的磁盘位置复制一份 —— 游戏只认 res:// 那条路径，
# 磁盘那份永远读不到，留着只会误导（日志里会显示成「不像模组清单的 json」）。

Write-Output "[3/3] 产物清单"
Get-ChildItem $stage -Recurse -File | Select-Object FullName, Length | Format-Table -AutoSize

$required = 'CrimsonRelics.dll', 'CrimsonRelics.json'
$missing = $required | Where-Object { -not (Test-Path (Join-Path $stage $_)) }
if ($missing) { throw "产物缺文件: $($missing -join ', ')" }
$hash = (Get-FileHash (Join-Path $stage 'CrimsonRelics.dll') -Algorithm SHA256).Hash
Write-Output "CrimsonRelics.dll SHA256 = $hash"
Write-Output "OK → $stage"
