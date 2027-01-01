# 공식 scrcpy 묶음을 받아 확인하고 tools\bin 에 풉니다 (저장소에는 넣지 않음).  powershell -File tools\fetch.ps1 [받아 둔 zip]
param([string]$Zip)
$ErrorActionPreference = 'Stop'
$ver = '5.2'; $sha = 'f5f70ed1f7fa09577f1b6d79743623bfd52f325c5e4d3c37eec6771d8234e0fa'; $server = '24c077cb675b72adfa759e9d46a561585201a999fba172e196de85c71aae7e56'
$bin = Join-Path $PSScriptRoot 'bin'
if (-not $Zip) {
  $Zip = Join-Path $env:TEMP "scrcpy-win64-v$ver.zip"
  [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
  (New-Object Net.WebClient).DownloadFile("https://github.com/Genymobile/scrcpy/releases/download/v$ver/scrcpy-win64-v$ver.zip", $Zip)
}
if ((Get-FileHash $Zip -Algorithm SHA256).Hash -ne $sha) { throw "SHA-256 mismatch: $Zip" }
$tmp = Join-Path $env:TEMP ("scrcpy-" + [guid]::NewGuid().ToString('N')); Expand-Archive $Zip $tmp
if (Test-Path $bin) { Remove-Item $bin -Recurse -Force }; New-Item -ItemType Directory $bin | Out-Null
Get-ChildItem $tmp -Recurse -File | Where-Object { $_.Name -notin 'open_a_terminal_here.bat', 'scrcpy-noconsole.vbs', 'LICENSE.txt' } | Copy-Item -Destination $bin
if ((Get-FileHash (Join-Path $bin 'scrcpy-server') -Algorithm SHA256).Hash -ne $server) { throw 'scrcpy-server mismatch' }
Remove-Item $tmp -Recurse -Force
Write-Output "scrcpy $ver -> $bin"
