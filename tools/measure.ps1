# How fast Winnow opens and what it uses, measured from outside like Task Manager would. Run by the build:
# tools\measure.ps1 publish\Winnow.exe
param([string]$exe, [int]$times = 3, [string]$against = "")
. $PSScriptRoot\expect.ps1
$exe = (Resolve-Path $exe).Path
Add-Type -TypeDefinition @'
using System; using System.Diagnostics; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class W {
  delegate bool F(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(F f, IntPtr l);
  [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32")] static extern uint SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
  static IntPtr Find(int pid) { IntPtr r = IntPtr.Zero; var s = new StringBuilder(100); EnumWindows((h, _) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) { GetWindowTextW(h, s, 100); if (s.ToString() == "Winnow") { r = h; return false; } } return true; }, IntPtr.Zero); return r; }
  // Until it's there and answers, which it only does after it has drawn itself.
  public static double Shown(int pid, Stopwatch w) { for (;;) { var h = Find(pid); IntPtr o; if (h != IntPtr.Zero && SendMessageTimeoutW(h, 0, IntPtr.Zero, IntPtr.Zero, 2, 5000, out o) != 0) return w.Elapsed.TotalMilliseconds; if (w.Elapsed.TotalSeconds > 30) return -1; Thread.Sleep(1); } }
  public static double Open(int pid) { using (var e = EventWaitHandle.OpenExisting("Winnow.Show")) { var w = Stopwatch.StartNew(); e.Set(); return Shown(pid, w); } }
  public static void Close(int pid) { var h = Find(pid); if (h != IntPtr.Zero) PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero); for (int i = 0; i < 100 && Find(pid) != IntPtr.Zero; i++) Thread.Sleep(20); }
}
'@
$folder = Join-Path $env:APPDATA 'Winnow'
New-Item -ItemType Directory -Force $folder | Out-Null
'{"Welcomed":true,"KeysGiven":true}' | Set-Content (Join-Path $folder 'config.json')
$mid = { param($a) $s = @($a | Sort-Object); $s[[int][math]::Floor($s.Count / 2)] }
$script:said = @()
function Say($t) { $script:said += $t; Write-Host $t }
function Memory($p, $when) { $p.Refresh(); Say ("memory {0}: {1:0} MB its own, {2:0} MB in all" -f $when, ($p.PrivateMemorySize64 / 1MB), ($p.WorkingSet64 / 1MB)) }
function Cold($exe, $times, $stay) {
  $script:cold = @(); $script:first = $null
  for ($n = 0; $n -le $times; $n++) {
    $w = [Diagnostics.Stopwatch]::StartNew()
    $script:p = Start-Process $exe -PassThru
    $ms = [W]::Shown($script:p.Id, $w)
    if ($n -eq 0) { $script:first = $ms } else { $script:cold += $ms }
    if ($n -lt $times -or !$stay) { Start-Sleep 4; Start-Process $exe '--quit' -Wait; $script:p.WaitForExit(8000) | Out-Null }
  }
}
# The version everyone has, on this same PC: no two of these are equally fast.
$last = $null
try {
  $setup = "$env:TEMP\last.exe"; Invoke-WebRequest "https://github.com/JSheeep/winnow/releases/$(if ($against) { "download/v$against" } else { 'latest/download' })/WinnowSetup.exe" -OutFile $setup
  (Start-Process $setup '/S' -PassThru).WaitForExit(60000) | Out-Null; $old = "$env:LOCALAPPDATA\Programs\Winnow\Winnow.exe"
  Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2
  Cold $old 3 $false; $last = & $mid $cold
  Say ("{0} here: {1:0} ms the first time, then {2:0} ms ({3})" -f (Get-Item $old).VersionInfo.FileVersion, $first, $last, (($cold | ForEach-Object { '{0:0}' -f $_ }) -join ', '))
} catch { Say "couldn't measure the last version: $($_.Exception.Message)" }
Cold $exe $times $true
Say ("start to open: {0:0} ms the first time, then {1:0} ms ({2})" -f $first, (& $mid $cold), (($cold | ForEach-Object { '{0:0}' -f $_ }) -join ', '))
Start-Sleep 6; [W]::Close($p.Id); Start-Sleep 2
Memory $p 'just closed'
$ms = 1..12 | ForEach-Object { [W]::Open($p.Id); Start-Sleep -Milliseconds 500; [W]::Close($p.Id); Start-Sleep -Milliseconds 300 }
Say ("opening: {0:0} ms, slowest {1:0} ms" -f (& $mid $ms), ($ms | Measure-Object -Maximum).Maximum)
[W]::Open($p.Id) | Out-Null
$keys = New-Object -ComObject WScript.Shell; $keys.AppActivate($p.Id) | Out-Null
foreach ($i in 1..4) { foreach ($t in 'not', 'settings', 'a', 'sh', 'volume 30', 'c') { $keys.SendKeys('^a'); $keys.SendKeys($t); Start-Sleep -Milliseconds 450 } }
Memory $p 'after typing'
[W]::Close($p.Id); Start-Sleep 5
$a = $p.TotalProcessorTime.TotalMilliseconds
$b = & { $p.Refresh(); $s = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep 15; $p.Refresh(); $p.TotalProcessorTime.TotalMilliseconds - $s }
Say ("closed: {0:0.0} ms of processor time a second" -f ($b / 15))
Start-Sleep 30
Memory $p 'closed for a while'
$again = [W]::Open($p.Id); Say ("opening after that: {0:0} ms" -f $again)
Start-Process $exe '--quit' -Wait
Say ("on disk: {0:0} MB" -f ((Get-ChildItem (Split-Path $exe) -Recurse | Measure-Object Length -Sum).Sum / 1MB))
Say ("in the log: {0}" -f (Errors))
# All in one: GitHub shows ten of these a step.
"::notice title=Measured::" + (($script:said -join "%0A") -replace "`r?`n", " ")
# Far above what it takes, so that only something really wrong stops a version.
if ($last -and (& $mid $cold) -gt $last * 1.6 + 100) { '::error title=Too slow::starting, next to the version everyone has'; exit 1 }
if ($first -gt 4000 -or (& $mid $ms) -gt 150) { '::error title=Too slow::to open'; exit 1 }
exit 0
