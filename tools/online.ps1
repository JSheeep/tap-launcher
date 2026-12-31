# Only for the build machine: tries what depends on other people's servers and programs. It downloads two models, so it takes a while.
param([string]$exe, [string]$to)
choco install rtss -y --no-progress 2>&1 | Select-Object -Last 3
if (!(Test-Path "${env:ProgramFiles(x86)}\RivaTuner Statistics Server\RTSS.exe")) { choco install rivatuner-statistics-server msiafterburner -y --no-progress 2>&1 | Select-Object -Last 6 }
if (!(Test-Path "${env:ProgramFiles(x86)}\RivaTuner Statistics Server\RTSS.exe")) { try { winget install --id Guru3D.RTSS -e --silent --accept-package-agreements --accept-source-agreements 2>&1 | Select-Object -Last 4 } catch { "no winget: $($_.Exception.Message)" } }
$rtss = "${env:ProgramFiles(x86)}\RivaTuner Statistics Server"
if (Test-Path "$rtss\RTSS.exe") { Start-Process "$rtss\RTSS.exe"; Start-Sleep 8; "::notice title=RivaTuner files::" + ((Get-ChildItem $rtss -Recurse -Depth 1 | ForEach-Object { $_.FullName.Replace($rtss, '') }) -join ' ') + " running " + [bool](Get-Process RTSS -ErrorAction SilentlyContinue) }
$who = if (Test-Path "$rtss\Profiles") { (icacls "$rtss\Profiles") -join ' ' } else { 'no RivaTuner here' }
"::notice title=RivaTuner's folder::$who"
choco install obs-studio -y --no-progress 2>&1 | Select-Object -Last 2
$obs = "$env:ProgramFiles\obs-studio\bin\64bit"
if (Test-Path "$obs\obs64.exe") {
  $c = "$env:APPDATA\obs-studio\plugin_config\obs-websocket"; New-Item -ItemType Directory -Force $c | Out-Null
  '{"alerts_enabled":false,"auth_required":true,"first_load":false,"server_enabled":true,"server_password":"only-for-this-test","server_port":4455}' | Set-Content "$c\config.json"
  Start-Process "$obs\obs64.exe" -WorkingDirectory $obs -ArgumentList '--minimize-to-tray', '--disable-shutdown-check', '--multi', '--profile', 'Test', '--collection', 'Test'; Start-Sleep 25
  "::notice title=OBS::running $([bool](Get-Process obs64 -ErrorAction SilentlyContinue)), $(Get-Content "$c\config.json" -Raw)"
}
$p = Start-Process $exe -ArgumentList '--check-online', $to -PassThru
$p.WaitForExit(1380000) | Out-Null
if (!$p.HasExited) { $p | Stop-Process -Force; Get-Process llama-server -ErrorAction SilentlyContinue | Stop-Process -Force }
"::notice title=Online::" + ((Get-Content (Join-Path $to 'online.txt') -Encoding utf8) -join '%0A')
# The way it goes on a normal PC: allowed once as administrator, and then without.
$full = (Resolve-Path $exe).Path; $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$said = 'C:\Users\Public\cap.txt'
$codes = @('', 'game.exe') | ForEach-Object { $s = New-Object Diagnostics.ProcessStartInfo $full; $s.UseShellExecute = $false; '--cap', $_, '66', $sid | ForEach-Object { $s.ArgumentList.Add($_) }; $r = [Diagnostics.Process]::Start($s); $r.WaitForExit(); $r.ExitCode }
runas /trustlevel:0x20000 "`"$full`" --check-cap $said" | Out-Null; Start-Sleep 8
"::notice title=As a normal user::codes $($codes -join ','), $(Get-Content $said -ErrorAction SilentlyContinue), files $(((Get-ChildItem "$rtss\Profiles") | ForEach-Object Name) -join ' ')"
"::notice title=After::" + ((Get-ChildItem "$rtss\Profiles" -ErrorAction SilentlyContinue | ForEach-Object { $_.Name + ' ' + ((Get-Content $_.FullName | Select-String 'Limit') -join ',') }) -join ' ; ') + ((Get-Content "$env:APPDATA\Winnow\log.txt" -ErrorAction SilentlyContinue | Select-String 'news|rtss|ai ' | Select-Object -Last 8) -join '%0A')
Remove-Item "$env:LOCALAPPDATA\Winnow\ai" -Recurse -Force -ErrorAction SilentlyContinue
Get-Process obs64 -ErrorAction SilentlyContinue | Stop-Process -Force
exit 0
