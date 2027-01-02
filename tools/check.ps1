# The checks inside Winnow itself, with Windows' file search turned on: tools\check.ps1 publish\Winnow.exe check
param([string]$exe, [string]$to)
try { Set-Service WSearch -StartupType Manual; Start-Service WSearch } catch { "no file search: $_" }
'hello' | Set-Content "$env:USERPROFILE\Documents\winnow notes.txt"; Start-Process explorer.exe "$env:USERPROFILE\Documents"; Start-Sleep 20
$p = Start-Process $exe -ArgumentList '--check', $to -Wait -PassThru
$report = Get-Content (Join-Path $to 'report.txt')
$report | Where-Object { $_ -like 'BAD*' } | ForEach-Object { "::error title=Check::$_" } # only ten of each kind are kept
"::notice title=Check::" + ($report -join '%0A')
Get-Content "$env:APPDATA\Winnow\log.txt" -ErrorAction SilentlyContinue
if ($p.ExitCode) { exit 1 }
exit 0
