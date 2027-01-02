# Only for the build machine: what the AI reads by itself. A PDF, a scan, a page in each browser that's there, and their windows.
param([string]$exe, [string]$to)
$p = Start-Process $exe -ArgumentList '--check-reads', $to -PassThru
$p.WaitForExit(420000) | Out-Null
if (!$p.HasExited) { $p | Stop-Process -Force }
$said = @(Get-Content (Join-Path $to 'reads.txt') -Encoding utf8 | ForEach-Object { $_.Substring(0, [Math]::Min(420, $_.Length)) })
for ($i = 0; $i -lt $said.Count; $i += 5) { "::notice title=Reads::" + ($said[$i..([Math]::Min($i + 4, $said.Count - 1))] -join '%0A') }
"::notice title=Reads log::" + ((Get-Content "$env:APPDATA\Winnow\log.txt" -ErrorAction SilentlyContinue | Select-String 'page|pdf|read|website' | Select-Object -Last 12) -join '%0A')
$bad = @($said | Where-Object { $_ -like 'BAD*' -and $_ -notlike '*a website*' }); $bad | ForEach-Object { "::error title=Reads::$_" } # a website can be down
Get-Process msedge, chrome, firefox -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
if ($bad.Count -or !$said.Count) { exit 1 }
exit 0
