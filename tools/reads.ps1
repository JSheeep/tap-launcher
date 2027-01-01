# Only for the build machine: what the AI reads by itself. A PDF, a scan, a page in each browser that's there, and their windows.
param([string]$exe, [string]$to)
$p = Start-Process $exe -ArgumentList '--check-reads', $to -PassThru
$p.WaitForExit(420000) | Out-Null
if (!$p.HasExited) { $p | Stop-Process -Force }
Get-Content (Join-Path $to 'reads.txt') -Encoding utf8 | ForEach-Object { "::notice title=Reads::" + $_.Substring(0, [Math]::Min(700, $_.Length)) }
"::notice title=Reads log::" + ((Get-Content "$env:APPDATA\Winnow\log.txt" -ErrorAction SilentlyContinue | Select-String 'page|pdf|read|website' | Select-Object -Last 12) -join '%0A')
Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
exit 0
