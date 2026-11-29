# 对分发包做「病毒/可疑内容」检查 / Check the release package
#
# 用法：  powershell -ExecutionPolicy Bypass -File tools\check-package.ps1
#         （可选）-Zip <路径>
#
# 做四件事：
#   ① 列清包内每个文件 + SHA256（别人拿到也能对）
#   ② 结构审计：允许的扩展名之外，只要出现 exe/dll(非本人)/脚本/lnk 之类就报警
#   ③ 若本机有 Windows Defender，解包后对整目录做一次自定义扫描
#   ④ 打印 VirusTotal 的两种查法（按哈希查 / 上传查）

param(
    [string]$Zip = "$PSScriptRoot\..\dist\MaoBingForge.zip"
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Zip)) { throw "找不到 $Zip（先跑 tools\make-release.ps1）" }

function Line { param($t) Write-Host $t }

# ---------- ① 哈希 ----------
$zipHash = (Get-FileHash $Zip -Algorithm SHA256).Hash
Line "== 包信息 =="
Line ("文件    : {0}" -f (Resolve-Path $Zip))
Line ("大小    : {0} 字节" -f (Get-Item $Zip).Length)
Line ("SHA256  : {0}" -f $zipHash)

# ---------- ② 解包 + 结构审计 ----------
$tmp = Join-Path $env:TEMP ("mbf-check-" + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
Expand-Archive -Path $Zip -DestinationPath $tmp -Force

$allowed = @('.xml','.dll','.json','.csv','.txt','.png','.jpg','.jpeg','.md','.keep','')
$allowedDll = @('MaoBingForge.dll')     # 只允许自己那一个 dll
$suspicious = @()

Line ""
Line "== 包内文件（含 SHA256）=="
Get-ChildItem $tmp -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($tmp.Length).TrimStart('\')
    $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.Substring(0,16)
    Line ("{0,-58} {1,8}  {2}" -f $rel, $_.Length, $h)

    $ext = $_.Extension.ToLowerInvariant()
    if ($ext -eq '.dll') {
        if ($allowedDll -notcontains $_.Name) { $suspicious += "未列出的 DLL: $rel" }
    } elseif ($allowed -notcontains $ext) {
        $suspicious += "非预期扩展名: $rel"
    }
}

# 顺带查一下 DLL 是不是签名过的（预期：未签名）
$dll = Get-ChildItem $tmp -Recurse -Filter *.dll | Select-Object -First 1
if ($dll) {
    $sig = Get-AuthenticodeSignature $dll.FullName
    Line ""
    Line ("DLL 签名状态: {0}（未签名属正常，模组一般不签名）" -f $sig.Status)
}

Line ""
if ($suspicious.Count -eq 0) {
    Line "结构审计: 通过（只有 manifest/dll/数据/说明/图片）"
} else {
    Line "结构审计: 发现问题 ——"
    $suspicious | ForEach-Object { Line ("  ! " + $_) }
}

# ---------- ③ Defender 扫一遍 ----------
Line ""
Line "== Windows Defender =="
$mp = $null
try { $mp = Get-MpComputerStatus } catch { }
if ($mp -and $mp.AntivirusEnabled) {
    Line ("签名版本: {0}（{1}）" -f $mp.AntivirusSignatureVersion, $mp.AntivirusSignatureLastUpdated)
    Line "正在扫描解包目录（可能需要几十秒）…"
    try {
        Start-MpScan -ScanType CustomScan -ScanPath $tmp
        $threats = Get-MpThreatDetection | Where-Object { $_.Resources -match [regex]::Escape($tmp) }
        if ($threats) { Line "!! Defender 报出威胁："; $threats | ForEach-Object { Line ("   " + $_.ThreatID + " " + ($_.Resources -join ',')) } }
        else { Line "Defender: 未发现威胁" }
    } catch { Line ("Defender 扫描失败: " + $_.Exception.Message) }
} else {
    Line "本机 Defender 未启用（AntivirusEnabled=False），跳过本地扫描。"
    Line "可改用："
    Line "  · 官方命令行（Defender 已启用时）："
    Line '      "C:\Program Files\Windows Defender\MpCmdRun.exe" -Scan -ScanType 3 -File "' + (Resolve-Path $Zip) + '"'
    Line "  · 或把 zip 拖进 https://www.virustotal.com 上传扫描（154KB，远小于 650MB 上限）"
}

# ---------- ④ VirusTotal ----------
Line ""
Line "== VirusTotal 两种查法 =="
Line ("1) 按哈希查（不上传文件）：https://www.virustotal.com/gui/file/" + $zipHash)
Line "2) 上传文件：https://www.virustotal.com/gui/home/upload （选这个 zip）"
Line "   若已有 API key，也可命令行："
Line ("   curl -X POST https://www.virustotal.com/api/v3/files -H `"x-apikey: <KEY>`" -F file=@`"{0}`"" -f (Resolve-Path $Zip))

Line ""
Line ("临时解包目录（检查完可删）：" + $tmp)
