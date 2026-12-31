# Only for the build machine: tries what depends on other people's servers and programs. It downloads two models, so it takes a while.
param([string]$exe, [string]$to)
choco install rtss -y --no-progress 2>&1 | Select-Object -Last 3
if (!(Test-Path "${env:ProgramFiles(x86)}\RivaTuner Statistics Server\RTSS.exe")) { choco install rivatuner-statistics-server msiafterburner -y --no-progress 2>&1 | Select-Object -Last 6 }
if (!(Test-Path "${env:ProgramFiles(x86)}\RivaTuner Statistics Server\RTSS.exe")) { try { winget install --id Guru3D.RTSS -e --silent --accept-package-agreements --accept-source-agreements 2>&1 | Select-Object -Last 4 } catch { "no winget: $($_.Exception.Message)" } }
$rtss = "${env:ProgramFiles(x86)}\RivaTuner Statistics Server"
$who = if (Test-Path "$rtss\Profiles") { (icacls "$rtss\Profiles") -join ' ' } else { 'no RivaTuner here' }
"::notice title=RivaTuner's folder::$who"
$p = Start-Process $exe -ArgumentList '--check-online', $to -PassThru
$p.WaitForExit(1380000) | Out-Null
if (!$p.HasExited) { $p | Stop-Process -Force; Get-Process llama-server -ErrorAction SilentlyContinue | Stop-Process -Force }
"::notice title=Online::" + ((Get-Content (Join-Path $to 'online.txt') -Encoding utf8) -join '%0A')
Remove-Item "$env:LOCALAPPDATA\Winnow\ai" -Recurse -Force -ErrorAction SilentlyContinue
exit 0
