# 发布到 Steam 创意工坊 / Publish to the Steam Workshop
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\publish-workshop.ps1 -User <Steam账号>
#   第一次建议先隐藏测试：  -Visibility 2
#   正式公开：              -Visibility 0
#
# 前提（官方 ModdingGuide）：
#   · 创意工坊只在**正式版**游戏可用（试玩版/playtest 没有）
#   · 首次上传前，需要在 Steam 网页上同意一次「创意工坊法律协议」
#   · 上传要用一个**拥有本游戏**的 Steam 账号；steamcmd 需要交互输入密码/令牌
#
# 这个脚本做：①重新打干净包 → ②校验 manifest/preview → ③写 vdf → ④调 steamcmd → ⑤回显物品链接

param(
    [Parameter(Mandatory=$false)][string]$User = "",
    [ValidateSet("0","1","2")][string]$Visibility = "2",   # 0 公开 / 1 仅好友 / 2 隐藏
    [string]$SteamCmd = "C:\steamcmd\steamcmd.exe",
    [string]$Vdf = "",
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
# $PSScriptRoot 在 param 默认值里可能还没赋值（-File 调用时），这里统一在脚本体里解析
if ([string]::IsNullOrWhiteSpace($Vdf)) { $Vdf = Join-Path $PSScriptRoot 'workshop\maobingforge.vdf' }
if (-not (Test-Path (Split-Path $Vdf -Parent))) { New-Item -ItemType Directory -Force -Path (Split-Path $Vdf -Parent) | Out-Null }
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist\MaoBingForge'

function Line { param($t, $c = 'Gray') Write-Host $t -ForegroundColor $c }

# ---------- ① 打包 ----------
if (-not $NoBuild) {
    Line "== 重新打干净包 ==" Cyan
    & (Join-Path $PSScriptRoot 'make-release.ps1') | Out-Null
}
if (-not (Test-Path (Join-Path $dist 'manifest.xml'))) { throw "找不到 $dist\manifest.xml（先跑 make-release.ps1）" }

# ---------- ② 校验 ----------
Line "== 校验 ==" Cyan
[xml]$mf = Get-Content (Join-Path $dist 'manifest.xml') -Encoding UTF8
Line ("ID      : " + $mf.Manifest.ID)
Line ("Name    : " + $mf.Manifest.Name)
Line ("Version : " + $mf.Manifest.ModVersion)
Line ("GameVer : " + ($mf.Manifest.GameVersions.Version -join ', '))
if ($mf.Manifest.ID -eq 'wio.maobing_forge') { Line "  ! 注意：本地文件夹与工坊共用同一个 ID 时，游戏优先用本地副本（测试新版本就靠这个）" Yellow }

$preview = Join-Path $dist 'preview.png'
if (-not (Test-Path $preview)) { throw "缺 preview.png（工坊横幅，建议 <1MB）" }
$ps = (Get-Item $preview).Length
Line ("preview : {0} 字节{1}" -f $ps, $(if ($ps -gt 1MB) { "  ! 超过 1MB，建议压小" } else { "  ✓" }))

# ---------- ③ 写 vdf ----------
# ---------- ②.5 镜像到纯 ASCII 路径 ----------
# steamcmd 的 vdf 解析对非 ASCII 路径不稳（我们工程路径里有中文），统一走 C:\mbf-workshop
$stage = 'C:\mbf-workshop\MaoBingForge'
if (Test-Path 'C:\mbf-workshop') { Remove-Item 'C:\mbf-workshop' -Recurse -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item (Join-Path $dist '*') $stage -Recurse -Force
Line "== 镜像到 ASCII 路径 ==" Cyan
Line ("stage   : " + $stage)
Line "== 生成 vdf ==" Cyan
$vdfText = @"
"workshopitem"
{
    "appid"            "4348910"
    "publishedfileid"  "$(if (Test-Path $Vdf) { ([regex]::Match((Get-Content $Vdf -Raw), '"publishedfileid"\s+"(\d+)"')).Groups[1].Value } else { '0' })"
    "contentfolder"    "$stage"
    "previewfile"      "$stage\preview.png"
    "visibility"       "$Visibility"
    "title"            "$($mf.Manifest.Name)"
    "description"      "$($mf.Manifest.Description -replace "`r?`n", ' ')"
    "changenote"       "Update $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
}
"@
$vdfDir = Split-Path $Vdf -Parent
New-Item -ItemType Directory -Force -Path $vdfDir | Out-Null
# steamcmd 只认 ASCII/UTF-8；写 UTF-8 无 BOM
[System.IO.File]::WriteAllText($Vdf, $vdfText, (New-Object System.Text.UTF8Encoding($false)))
Line ("vdf     : " + $Vdf)
Line ("pubId   : " + ([regex]::Match($vdfText, '"publishedfileid"\s+"(\d+)"')).Groups[1].Value + "（0 = 新建物品）")

# ---------- ④ steamcmd ----------
if (-not (Test-Path $SteamCmd)) {
    Line ""
    Line ("没找到 steamcmd：" + $SteamCmd) Red
    Line "下载（官方，约 3MB）：https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip" Yellow
    Line "解压到 C:\steamcmd\ 后重跑本脚本；或加 -SteamCmd <路径>"
    return
}

if ([string]::IsNullOrWhiteSpace($User)) {
    Line ""
    Line "缺 -User。示例：" Yellow
    Line "  powershell -ExecutionPolicy Bypass -File tools\publish-workshop.ps1 -User YourSteamName -Visibility 2"
    Line "（会交互要求输入密码 / Steam 令牌；首次上传还要先在网页上同意创意工坊协议）"
    return
}

Line ""
Line "== 调用 steamcmd（会要求输入密码/令牌）==" Cyan
& $SteamCmd +login $User +workshop_build_item $Vdf +quit

# ---------- ⑤ 结果 ----------
Line ""
$final = Get-Content $Vdf -Raw
$pid2 = [regex]::Match($final, '"publishedfileid"\s+"(\d+)"').Groups[1].Value
if ($pid2 -and $pid2 -ne '0') {
    Line ("已发布：https://steamcommunity.com/sharedfiles/filedetails/?id=" + $pid2) Green
    Line "（Visibility=2 时只有你自己能在「我的创意工坊物品」里看到）"
} else {
    Line "没拿到 publishedfileid —— 看上面 steamcmd 的输出（常见原因：未接受工坊协议 / 账号没买游戏 / 网络）" Yellow
}
