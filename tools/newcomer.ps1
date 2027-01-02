. $PSScriptRoot\expect.ps1
try {
# Only for the build machine: it installs, kills and removes Winnow, and clears its settings.
# What a new PC goes through: install, first start, killed while it stands in for the taskbar, installed again, uninstalled.
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text; using System.Collections.Generic;
public static class N {
  delegate bool F(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(F f, IntPtr l);
  [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  public static string Of(int pid) { var r = new List<string>(); EnumWindows((h, _) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { var s = new StringBuilder(100); GetWindowTextW(h, s, 100); r.Add(s.ToString()); } return true; }, IntPtr.Zero); return string.Join(", ", r); }
  [StructLayout(LayoutKind.Sequential)] struct D { public int size; public IntPtr w; public uint m, e; public int a, b, c, d; public IntPtr p; }
  [DllImport("shell32")] static extern UIntPtr SHAppBarMessage(uint what, ref D d);
  public static bool Hides() { var d = new D(); d.size = Marshal.SizeOf(typeof(D)); return ((uint)SHAppBarMessage(4, ref d) & 1) != 0; }
  public static string Bar() { string r = "no taskbar"; EnumWindows((h, _) => { var c = new StringBuilder(100); GetClassNameW(h, c, 100); uint p; GetWindowThreadProcessId(h, out p); if (c.ToString() == "Shell_TrayWnd") { string n = System.Diagnostics.Process.GetProcessById((int)p).ProcessName; if (n == "explorer") r = IsWindowVisible(h) ? "visible" : "HIDDEN"; } return true; }, IntPtr.Zero); return r; }
}
'@
} catch { "::notice title=Newcomer::type: $($_.Exception.Message -replace '\s+', ' ')"; exit 0 }
$said = @(); function Say($t) { $script:said += $t; Write-Host $t }
$ErrorActionPreference = 'Continue'
try {
$dir = "$env:LOCALAPPDATA\Programs\Winnow"; $cfg = "$env:APPDATA\Winnow"; $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue
if (!(Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe; Start-Sleep 8 }
Say "taskbar before: $([N]::Bar())"
(Start-Process .\WinnowSetup.exe '/S' -PassThru).WaitForExit(60000) | Out-Null
Say "installed: $((Test-Path $dir\Winnow.exe)), size $([int]((Get-ChildItem $dir -Recurse | Measure-Object Length -Sum).Sum / 1MB)) MB"
$p = Start-Process $dir\Winnow.exe -PassThru; Start-Sleep 9
Say "first start shows: $([N]::Of($p.Id))"
(Start-Process $dir\Winnow.exe '--quit' -PassThru).WaitForExit(60000) | Out-Null; Start-Sleep 1
Say "first log: $((Get-Content $cfg\log.txt -ErrorAction SilentlyContinue | Select-Object -First 5) -join ' / ')"
'{"Welcomed":true,"KeysGiven":true,"AsTaskbar":true}' | Set-Content $cfg\config.json
$p = Start-Process $dir\Winnow.exe -PassThru; Start-Sleep 7
Say "replacing the taskbar: $([N]::Bar())"
(Start-Process $dir\Winnow.exe '--quit' -PassThru).WaitForExit(60000) | Out-Null; Start-Sleep 2
Say "after quitting: $([N]::Bar())"
function Copies { "$(@(Get-CimInstance Win32_Process -Filter "name='Winnow.exe'" | Where-Object CommandLine -notmatch 'guard').Count) with $(@(Get-CimInstance Win32_Process -Filter "name='Winnow.exe'" | Where-Object CommandLine -match 'guard').Count) helper" }
function Main { (Get-CimInstance Win32_Process -Filter "name='Winnow.exe'" | Where-Object CommandLine -notmatch 'guard' | Select-Object -First 1).ProcessId }
Say "after quitting: $(Copies)"
$p = Start-Process $dir\Winnow.exe -PassThru; $up = Get-Date
# It has to run for a minute before the next part, so let Defender have a look meanwhile.
$d = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
$awake = $false
if (Test-Path $d) {
  # On some of these PCs it isn't running yet.
  for ($i = 0; $i -lt 8 -and !$awake; $i++) { $awake = (Get-MpComputerStatus -ErrorAction SilentlyContinue).AMServiceEnabled -eq $true; if (!$awake) { Start-Service WinDefend -ErrorAction SilentlyContinue; Start-Sleep 4 } }
  function Ask($f) { $o = & $d -Scan -ScanType 3 -File $f -DisableRemediation | Out-String; "$LASTEXITCODE (0 is clean) " + ($o -replace '\s+', ' ').Trim() }
  $old = "$env:TEMP\before.exe"; try { Invoke-WebRequest 'https://github.com/JSheeep/winnow/releases/download/v0.32.0/WinnowSetup.exe' -OutFile $old } catch {}
  $defender = "This installer: $(Ask "$pwd\WinnowSetup.exe")%0AWinnow.exe: $(Ask "$pwd\publish\Winnow.exe")%0A0.32.0: $(Ask $old)%0AService: $((Get-MpComputerStatus | Select-Object AMServiceEnabled, RealTimeProtectionEnabled, AntivirusSignatureVersion, AntivirusSignatureLastUpdated | Out-String).Trim() -replace '\s*\n\s*', ', ')%0ADetections: $((Get-MpThreat | ForEach-Object ThreatName) -join ', ')"
}
Start-Sleep ([Math]::Max(1, 64 - ((Get-Date) - $up).TotalSeconds))
$g = Get-CimInstance Win32_Process -Filter "name='Winnow.exe'" | Where-Object CommandLine -match 'guard'
$q = Get-Process -Id $g.ProcessId; Say "running: $(Copies), the helper uses $([int]($q.PrivateMemorySize64 / 1MB)) MB, $([int]($q.WorkingSet64 / 1MB)) MB in all, $([int]$q.TotalProcessorTime.TotalMilliseconds) ms"
Stop-Process -Id $p.Id -Force; Start-Sleep -Milliseconds 1200; Say "a second after being killed: taskbar $([N]::Bar())"; Start-Sleep 7
Say "a while after: taskbar $([N]::Bar()), $(Copies)"
Stop-Process -Id (Main) -Force; Start-Sleep 5
Say "killed again right away: taskbar $([N]::Bar()), $(Copies), by itself hiding $([N]::Hides())"
Say "log: $((Get-Content $cfg\log.txt -ErrorAction SilentlyContinue | Select-Object -Last 4) -join ' / ')"
$p = Start-Process $dir\Winnow.exe -PassThru; Start-Sleep 6
(Start-Process .\WinnowSetup.exe '/S /UPDATE' -PassThru).WaitForExit(60000) | Out-Null; Start-Sleep 8
Say "after an update: $(Copies), taskbar $([N]::Bar()), hiding $([N]::Hides()), version $((Get-Item $dir\Winnow.exe).VersionInfo.FileVersion)"
if (!(Test-Path $run)) { New-Item $run -Force | Out-Null }; Set-ItemProperty $run Winnow "x"
(Start-Process $dir\Uninstall.exe '/S' -PassThru).WaitForExit(60000) | Out-Null; Start-Sleep 9
Say "after uninstalling: taskbar $([N]::Bar()), hiding $([N]::Hides()), folder left $((Test-Path $dir)), starts with Windows $($null -ne (Get-ItemProperty $run).Winnow), settings left $((Test-Path $cfg\config.json)), running $(@(Get-Process Winnow -ErrorAction SilentlyContinue).Count)"
} catch { Say "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
"::notice title=Defender::$defender"
"::notice title=Newcomer::" + ($said -join '%0A')
if (!(Expect $said 'installed: True', 'first start shows: Winnow welcome', 'after quitting: visible', 'a while after: taskbar HIDDEN, 1 with 1 helper', 'killed again right away: taskbar visible', 'after an update: 1 with 1 helper', 'after uninstalling: taskbar visible, hiding False, folder left False, starts with Windows False, settings left True, running 0')) { exit 1 }
if (!$awake) { '::warning title=Defender::It was not running on this PC, so nothing was scanned' } elseif (!(Expect $defender 'This installer: 0 ')) { exit 1 }
exit 0
