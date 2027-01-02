# Drags a box and clicks a window in the capture overlay, like a person would, and says how big the pictures are. Only for the build machine.
param([string]$exe, [string]$who)
. $PSScriptRoot\expect.ps1
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Threading;
public static class D {
  [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string n);
  [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, R2, B; }
  [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out R r, int size);
  public static string At(IntPtr h) { R r; return DwmGetWindowAttribute(h, 9, out r, 16) == 0 ? r.L + "," + r.T + " to " + r.R2 + "," + r.B : "nowhere"; }
  static void Key(byte k, bool up) { keybd_event(k, 0, up ? 2u : 0u, UIntPtr.Zero); Thread.Sleep(30); }
  public static void Shortcut(byte n) { Key(0x12, false); Key(0x10, false); Key(n, false); Key(n, true); Key(0x10, true); Key(0x12, true); }
  public static void Type(string s) { foreach (char c in s) { byte k = c == ';' ? (byte)0xBA : c == ' ' ? (byte)0x20 : (byte)char.ToUpper(c); Key(k, false); Key(k, true); } Thread.Sleep(500); }
  static void To(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(25); }
  public static void Drag(int x, int y, int x2, int y2) { To(x, y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(80); for (int i = 1; i <= 12; i++) To(x + (x2 - x) * i / 12, y + (y2 - y) * i / 12); Thread.Sleep(80); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
  public static void Click(int x, int y) { To(x, y); To(x + 1, y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(60); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
}
'@
$cfg = "$env:APPDATA\Winnow"; Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $cfg | Out-Null
'{"Welcomed":true,"ClipDays":7,"Snips":[{"Word":";addr","Text":"214 Harbor Street"},{"Word":"omw","Text":"On my way"},{"Word":";two","Text":"first\nsecond"}]}' | Set-Content $cfg\config.json
$dir = [Environment]::GetFolderPath('MyPictures'); $said = @()
$n = Start-Process notepad.exe -PassThru; Start-Sleep 3; (New-Object -ComObject WScript.Shell).SendKeys('% x'); Start-Sleep 1
$p = Start-Process (Resolve-Path $exe).Path '--quiet' -PassThru; Start-Sleep 8
foreach ($t in @('drag 300 by 200', 200, 200, 500, 400), @('drag back up 250 by 150', 600, 500, 350, 350), @('click a window')) {
  $at = Get-Date; [D]::Shortcut(0x31); Start-Sleep 2
  $up = [D]::FindWindowW($null, 'Winnow capture') -ne 0
  if ($t.Count -gt 1) { [D]::Drag($t[1], $t[2], $t[3], $t[4]) } else { [D]::Click(400, 300) }
  Start-Sleep 3
  $f = Get-ChildItem $dir -Recurse -Filter *.png -ErrorAction SilentlyContinue | Where-Object LastWriteTime -gt $at | Select-Object -Last 1
  $size = if ($f) { $b = [Drawing.Image]::FromFile($f.FullName); "$($b.Width) by $($b.Height)"; $b.Dispose() } else { 'no picture' }
  $said += "$($t[0]): $size (overlay $up)"
}
# The color of Notepad's paper, by switching to it with a key.
Set-Clipboard 'nothing'; [D]::Shortcut(0x31); Start-Sleep 2; $keys = New-Object -ComObject WScript.Shell; $keys.SendKeys('4'); Start-Sleep 1; [D]::Click(400, 300); Start-Sleep 2
$said += "color: $(Get-Clipboard)"
# Emoji and a symbol, pasted into Notepad.
[D]::Click(400, 300); Start-Sleep 1
foreach ($what in 'emoji fire', 'degree sign', 'emoji red heart') {
  Start-Process (Resolve-Path $exe).Path; Start-Sleep 2; $keys.SendKeys($what); Start-Sleep 2
  if ($what -eq 'emoji red heart') {
    $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap 560, 420; $g = [Drawing.Graphics]::FromImage($b); $g.CopyFromScreen([int]($s.Width / 2 - 390), [int]($s.Height / 2 - 210), 0, 0, $b.Size)
    $small = New-Object Drawing.Bitmap $b, 420, 315; $m = New-Object IO.MemoryStream; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 45L
    $small.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'), $q); $t = [Convert]::ToBase64String($m.ToArray())
    for ($i = 0; $i * 3800 -lt $t.Length -and $i -lt 6; $i++) { "::notice title=Picture $i::PIC$i " + $t.Substring($i * 3800, [Math]::Min(3800, $t.Length - $i * 3800)) }
  }
  $keys.SendKeys('{ENTER}'); Start-Sleep 2
}
$keys.SendKeys('^a'); Start-Sleep 1; $keys.SendKeys('^c'); Start-Sleep 1
$said += 'pasted: ' + (((Get-Clipboard -Raw).ToCharArray() | ForEach-Object { '{0:X4}' -f [int]$_ }) -join ' ')
# A note, and what's left of it.
Start-Process (Resolve-Path $exe).Path; Start-Sleep 2; $keys.SendKeys('note call the supplier'); Start-Sleep 1; $keys.SendKeys('{ENTER}'); Start-Sleep 1
$said += "note: $(Get-Content $cfg\notes.txt -Raw)".Trim(); $said += "log: $(Errors)"
# Letters that turn into text, typed into Notepad with real keys. The two lines are pasted, and what was copied before comes back.
[D]::Click(400, 300); Start-Sleep 1; $keys.SendKeys('^a'); Start-Sleep 1; Set-Clipboard 'copied before'; Start-Sleep 1
[D]::Type('see ;addr omw omwards ;two'); Start-Sleep 2; $back = Get-Clipboard -Raw
$keys.SendKeys('^a'); Start-Sleep 1; $keys.SendKeys('^c'); Start-Sleep 1
$said += "typed: $(((Get-Clipboard -Raw) -replace "`r?`n|`r", ' / ')), clipboard after: $back"
# A window in a corner, that place saved, and back there after the app was closed.
function Say2($t) { Start-Process (Resolve-Path $exe).Path; Start-Sleep 2; $keys.SendKeys($t); Start-Sleep 2; $keys.SendKeys('{ENTER}'); Start-Sleep 3 }
function Pad { $w = Get-Process notepad -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1; if ($w) { [D]::At($w.MainWindowHandle) } else { 'closed' } }
$start = Pad; Say2 'put notepad in the top right'; $corner = Pad; Say2 'undo'; $undone = Pad; Say2 'put notepad on the left third'; $third = Pad
Say2 'save this layout as desk'; Stop-Process -Name notepad -Force; Start-Sleep 2; $gone = Pad; Say2 'desk'; Start-Sleep 5; $again = Pad
$said += "layout: at first $start, top right $corner, undone $undone, left third $third, then $gone, scene $again, work area $([Windows.Forms.Screen]::PrimaryScreen.WorkingArea)"
Stop-Process -Name notepad -Force -ErrorAction SilentlyContinue
# What was copied, after quitting and in a file nobody else can read.
$pic = New-Object Drawing.Bitmap 320, 200; [Windows.Forms.Clipboard]::SetImage($pic); Start-Sleep 3
Start-Process (Resolve-Path $exe).Path '--quit'; Start-Sleep 4; Add-Type -AssemblyName System.Security
if (Test-Path $cfg\clips.dat) {
  $raw = [IO.File]::ReadAllBytes("$cfg\clips.dat"); $hidden = -not [Text.Encoding]::UTF8.GetString($raw).Contains('copied before')
  $all = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect($raw, $null, 'CurrentUser')) | ConvertFrom-Json
  $said += "kept: $($all.Count), pictures $(@($all | Where-Object Picture).Count) of $(($all | Where-Object Picture | Select-Object -First 1).W), files $(@(Get-ChildItem $cfg\clips).Count), unreadable $hidden, has it $(@($all | Where-Object Text -eq 'copied before').Count -eq 1)"
} else { $said += 'kept: nothing' }
Stop-Process -Id $n.Id -Force -ErrorAction SilentlyContinue
Start-Process (Resolve-Path $exe).Path '--quiet'; Start-Sleep 7; Start-Process (Resolve-Path $exe).Path; Start-Sleep 2
$keys.SendKeys('^a{BACKSPACE}screenshots'); Start-Sleep 2; $keys.SendKeys('{ENTER}'); Start-Sleep 3; $keys.SendKeys('^( )'); Start-Sleep 1; $keys.SendKeys('{RIGHT}'); Start-Sleep 1; $keys.SendKeys('^( )'); Start-Sleep 1; $keys.SendKeys('{ENTER}'); Start-Sleep 2
$several = @([Windows.Forms.Clipboard]::GetFileDropList()); $said += "copied together: $($several.Count) files, there $(@($several | Where-Object { Test-Path $_ }).Count)"
Start-Process (Resolve-Path $exe).Path '--quit' -Wait
$said += "log at the end: $(Errors)"
"::notice title=Drag::$who%0A" + ($said -join '%0A')
if (!(Expect $said 'drag 300 by 200: 300 by 200', 'drag back up 250 by 150: 250 by 150', 'click a window: \d+ by', 'color: #FFFFFF', 'pasted: D83D DD25 00B0 2764 FE0F', 'call the supplier', 'see 214 Harbor Street On my way omwards first / second, clipboard after: copied before', 'unreadable True, has it True', 'copied together: 2 files, there 2')) { exit 1 }
exit 0
