# Real Zen, with a pinned tab in a closed folder and nested bookmarks, found and opened by Winnow. Only on a try branch.
param([string]$exe)
$said = @(); $ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Z { [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  public static string Front() { var s = new StringBuilder(300); GetWindowTextW(GetForegroundWindow(), s, 300); return s.ToString(); } }
"@
function Pic($n) { $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $s.Width, $s.Height; [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 0, 0, 0, $b.Size)
  $small = New-Object Drawing.Bitmap $b, 512, 384; $m = New-Object IO.MemoryStream; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 30L
  $small.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'), $q); $t = [Convert]::ToBase64String($m.ToArray())
  for ($i = 0; $i * 3800 -lt $t.Length -and $i -lt 4; $i++) { "::notice title=Picture $n$i::PIC$n$i " + $t.Substring($i * 3800, [Math]::Min(3800, $t.Length - $i * 3800)) } }
try {
  mkdir w | Out-Null; foreach ($t in 'garden,Garden Planner', 'rail,Rail Timetable', 'weekly,Weekly Menu', 'tide,Tide Chart', 'museum,Museum Hours', 'guitar,Guitar Chords', 'plain,Plain Page') { $a = $t.Split(','); "<title>$($a[1])</title><h1>$($a[1])" | Set-Content "w\$($a[0]).html" }
  $web = Start-Process python -ArgumentList '-m', 'http.server', '8199', '--bind', '127.0.0.1', '-d', 'w' -PassThru -WindowStyle Hidden
  Invoke-WebRequest https://github.com/zen-browser/desktop/releases/latest/download/zen.installer.exe -OutFile zen.exe
  Start-Process .\zen.exe '/S' -Wait:$false; $zen = $null
  for ($i = 0; $i -lt 60 -and !$zen; $i++) { Start-Sleep 2; $zen = Get-ChildItem "$env:ProgramFiles\Zen Browser\zen.exe", "$env:LOCALAPPDATA\Zen Browser\zen.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 }
  Start-Sleep 8; Get-Process zen -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2
  $prof = "$env:APPDATA\zen\Profiles\test.Default"; Remove-Item "$env:APPDATA\zen" -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force "$prof\sessionstore-backups" | Out-Null
  Expand-Archive tools\zenprof.zip $prof -Force
  @('user_pref("zen.welcome-screen.seen", true);', 'user_pref("browser.aboutwelcome.enabled", false);', 'user_pref("browser.startup.page", 3);', 'user_pref("browser.shell.checkDefaultBrowser", false);', 'user_pref("datareporting.policy.dataSubmissionEnabled", false);', 'user_pref("app.update.auto", false);') | Set-Content "$prof\user.js"
  Start-Process $zen.FullName '-profile', "`"$prof`"", 'http://127.0.0.1:8199/plain.html'; Start-Sleep 20
  $said += "zen $((Get-Item $zen).VersionInfo.ProductVersion), in front: $([Z]::Front())"
  $cfg = "$env:APPDATA\Winnow"; Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $cfg | Out-Null; '{"Welcomed":true}' | Set-Content $cfg\config.json
  Start-Process (Resolve-Path $exe).Path '--quiet'; Start-Sleep 8; $keys = New-Object -ComObject WScript.Shell
  $n = 0
  foreach ($what in 'weekly menu', 'saturday plan', 'guitar chords', 'garden planner', 'tide chart', 'kitchen', 'guitar chords', 'saturday plan', 'rail timetable') {
    Start-Process (Resolve-Path $exe).Path; Start-Sleep 2; $keys.SendKeys($what); Start-Sleep 4; 
    $keys.SendKeys('{ENTER}'); Start-Sleep 4; $said += "$what -> $([Z]::Front())"
  }
  foreach ($what in 'bakery', 'deeper') { Start-Process (Resolve-Path $exe).Path; Start-Sleep 2; $keys.SendKeys($what); Start-Sleep 4; if ($what -ne 'errands') { Pic $what.Substring(0, 1).ToUpper() }; $keys.SendKeys('{ESC}{ESC}'); Start-Sleep 1 }
  $said += "log: $((Get-Content $cfg\log.txt -ErrorAction SilentlyContinue | Select-Object -Last 6) -join ' / ')"
  $py = "import sqlite3,shutil,glob,os;d=os.environ['TEMP']+'/pl';os.makedirs(d,exist_ok=True);[shutil.copy(f,d) for f in glob.glob(os.environ['APPDATA']+'/zen/Profiles/*/places.sqlite*')];print([tuple(r) for r in sqlite3.connect(d+'/places.sqlite').execute('select type,parent,title from moz_bookmarks')])"
  $said += "in Zen: $(python -c $py 2>&1)"
  $said += "places log: $((Get-Item "$prof\places.sqlite-wal").Length), copies left $((Get-ChildItem $env:TEMP -Filter winnow-* -Directory).Count)"
} catch { $said += "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
Get-Process Winnow, zen, python -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
"::notice title=Zen::" + ($said -join '%0A'); exit 0
