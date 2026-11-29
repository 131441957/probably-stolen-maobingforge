# 打包一个「可分发给别人」的 MaoBingForge 文件夹 / Build a distributable folder
#
# 依据官方 ModdingGuide：模组 = 一个文件夹 + 根目录 manifest.xml；
# 创意工坊用 steamcmd 上传，preview.png 建议 <1MB。
#
# 这个脚本会产出一个**干净**的文件夹（不含本机玩家数据），再压成 zip：
#   dist\MaoBingForge\
#     manifest.xml
#     MaoBingForge.dll
#     preview.png
#     Data\            ← 只放内置默认数据（不带 custom_items / npc_sales / overrides）
#     Localization\
#     Textures\
#     ItemImages\放物品图到这里.txt
#     NpcPortraits\放立绘到这里.txt
#     Music\放音乐到这里.txt
#
# 用法：  pwsh -File tools\make-release.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$game = 'F:\steam\steamapps\common\Probably Stolen'
$mod  = Join-Path $game 'Mods\MaoBingForge'
$dist = Join-Path $root 'dist\MaoBingForge'

if (-not (Test-Path (Join-Path $mod 'MaoBingForge.dll'))) {
    throw "没找到装机目录：$mod （先 dotnet build -c Release）"
}

if (Test-Path (Join-Path $root 'dist')) { Remove-Item (Join-Path $root 'dist') -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

# ① 必需文件
Copy-Item (Join-Path $mod 'manifest.xml')            $dist
Copy-Item (Join-Path $mod 'MaoBingForge.dll')        $dist
if (Test-Path (Join-Path $root 'preview.png')) { Copy-Item (Join-Path $root 'preview.png') $dist }
# 许可证与第三方说明：MIT 要求「随副本附带版权声明与许可声明」
foreach ($f in 'LICENSE','NOTICE.md') {
    $src = Join-Path $root $f
    if (Test-Path $src) { Copy-Item $src $dist }
}

# ② 默认数据：只带「结构」和内置默认值，不带玩家自己的记录
New-Item -ItemType Directory -Force -Path (Join-Path $dist 'Data') | Out-Null
foreach ($f in 'liquids_mbf.json','reactions_mbf.json','finisher_mbf.json','vanilla_stock.json') {
    $src = Join-Path $mod "Data\$f"
    if (Test-Path $src) { Copy-Item $src (Join-Path $dist 'Data') }
}
# 玩家数据的空壳（首次运行会自动生成）
'{"version":1,"items":[]}' | Set-Content (Join-Path $dist 'Data\custom_items.json') -Encoding UTF8 -NoNewline
'{"version":1,"npcs":[]}'  | Set-Content (Join-Path $dist 'Data\custom_npcs.json') -Encoding UTF8 -NoNewline
'{"version":1,"rules":[],"known":[]}' | Set-Content (Join-Path $dist 'Data\npc_sales.json') -Encoding UTF8 -NoNewline
'{"version":1,"banned":[]}' | Set-Content (Join-Path $dist 'Data\overrides.json') -Encoding UTF8 -NoNewline

# ③ 目录与说明（Textures 必须留，贴图要放在 Textures\Items 下才会被扫描成贴图键）
foreach ($d in 'Textures\Items','Localization','ItemImages','NpcPortraits','Music','Textures\NpcPortraits') {
    New-Item -ItemType Directory -Force -Path (Join-Path $dist $d) | Out-Null
}
Copy-Item (Join-Path $mod 'Textures\Items\.keep') (Join-Path $dist 'Textures\Items') -ErrorAction SilentlyContinue
foreach ($f in 'ItemImages\放物品图到这里.txt','NpcPortraits\放立绘到这里.txt','Music\放音乐到这里.txt',
               'Localization\HowToTranslate.txt','Localization\_template.csv','Textures\NpcPortraits\_由模组管理.txt') {
    $src = Join-Path $mod $f
    if (Test-Path $src) { Copy-Item $src (Join-Path $dist (Split-Path $f -Parent)) }
}

# ④ 打包
$zip = Join-Path $root 'dist\MaoBingForge.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $dist -DestinationPath $zip -CompressionLevel Optimal

Write-Host ''
Write-Host '打包完成：' -ForegroundColor Green
Write-Host "  文件夹 $dist"
Write-Host "  压缩包 $zip"
Write-Host ''
Write-Host '提示：' -ForegroundColor Yellow
Write-Host '  · 发创意工坊前先在游戏 F8 控制台跑一次  mod-scan wio.maobing_forge'
Write-Host '  · 若扫描结果里有 DEPRECATED 行（reflection-external / native / dynamic-code / threads），'
Write-Host '    2026-12-10 之后的新版本会拒绝加载，必须先改代码再发。'
