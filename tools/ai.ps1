# Only for the build machine: every command of the AI on every model. It downloads all three and has no graphics card, so it takes up to an hour.
param([string]$exe, [string]$to)
$p = Start-Process $exe -ArgumentList '--check-ai', $to -PassThru
$p.WaitForExit(4200000) | Out-Null
if (!$p.HasExited) { $p | Stop-Process -Force; Get-Process llama-server -ErrorAction SilentlyContinue | Stop-Process -Force }
$said = Get-Content (Join-Path $to 'ai.txt') -Encoding utf8
"::notice title=AI::" + (($said | Select-String ' of \d+ in ') -join '%0A')
$wrong = @($said | Select-String '^BAD')
for ($i = 0; $i -lt $wrong.Count; $i += 8) { "::notice title=AI, to look at::" + (($wrong[$i..($i + 7)] | ForEach-Object { "$_".Substring(0, [Math]::Min(420, "$_".Length)) }) -join '%0A') }
$said
Remove-Item "$env:LOCALAPPDATA\Winnow\ai" -Recurse -Force -ErrorAction SilentlyContinue
exit 0
