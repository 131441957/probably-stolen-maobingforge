# 交给 VirusTotal 扫描：算哈希 + 复制路径 + 打开上传页
# 用法：  powershell -ExecutionPolicy Bypass -File tools\scan-virustotal.ps1
#         （可选）-Zip <路径>  -NoOpen（只打印、不打开浏览器）
param(
    [string]$Zip = "$PSScriptRoot\..\dist\MaoBingForge.zip",
    [switch]$NoOpen
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Zip)) { throw "找不到 $Zip（先跑 tools\make-release.ps1）" }

$item = Get-Item $Zip
$hash = (Get-FileHash $Zip -Algorithm SHA256).Hash
$dll  = Get-ChildItem (Join-Path (Split-Path $Zip -Parent) 'MaoBingForge') -Filter *.dll -ErrorAction SilentlyContinue | Select-Object -First 1
$dllHash = if ($dll) { (Get-FileHash $dll.FullName -Algorithm SHA256).Hash } else { '-' }

Write-Host ''
Write-Host '== 本次要发的包 ==' -ForegroundColor Cyan
Write-Host ("ZIP     : {0}" -f $item.FullName)
Write-Host ("大小    : {0} 字节" -f $item.Length)
Write-Host ("ZIP SHA : {0}" -f $hash)
Write-Host ("DLL SHA : {0}" -f $dllHash)
Write-Host ''
Write-Host '== 已有报告？先按哈希查（不用上传）==' -ForegroundColor Cyan
Write-Host ("https://www.virustotal.com/gui/file/{0}" -f $hash.ToLowerInvariant())
Write-Host ''

# 把路径放进剪贴板，上传页里直接 Ctrl+V 选文件（Windows 的文件选择框支持粘贴路径）
try { Set-Clipboard -Value $item.FullName; Write-Host '（ZIP 路径已复制到剪贴板，上传页的文件框里可 Ctrl+V 粘贴）' -ForegroundColor DarkGray } catch { }

if (-not $NoOpen) {
    Start-Process 'https://www.virustotal.com/gui/home/upload'
    Write-Host '已打开 VirusTotal 上传页：把刚才复制的路径粘进去，或直接把 zip 拖进页面。' -ForegroundColor Green
}

Write-Host ''
Write-Host '扫描完成后：' -ForegroundColor Yellow
Write-Host '  · 报告链接（含本次哈希）贴进工坊描述 / Release 说明 / README'
Write-Host '  · 0/66 之类的结果可以写成「本版本 0/xx 引擎报毒」'
Write-Host '  · 若只有 1~5 个引擎报泛化名（Trojan.Generic / Wacatac / ML.Attribute.*），属未签名 .NET 模组的典型误报'
