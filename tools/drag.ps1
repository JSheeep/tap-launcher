# Drags a box and clicks a window in the capture overlay, like a person would, and says how big the pictures are. Only for the build machine.
param([string]$exe, [string]$who)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Threading;
public static class D {
  [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e);
  [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string n);
  static void Key(byte k, bool up) { keybd_event(k, 0, up ? 2u : 0u, UIntPtr.Zero); Thread.Sleep(30); }
  public static void Shortcut(byte n) { Key(0x12, false); Key(0x10, false); Key(n, false); Key(n, true); Key(0x10, true); Key(0x12, true); }
  static void To(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(25); }
  public static void Drag(int x, int y, int x2, int y2) { To(x, y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(80); for (int i = 1; i <= 12; i++) To(x + (x2 - x) * i / 12, y + (y2 - y) * i / 12); Thread.Sleep(80); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
  public static void Click(int x, int y) { To(x, y); To(x + 1, y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(60); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
}
'@
$cfg = "$env:APPDATA\Winnow"; Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $cfg | Out-Null
'{"Welcomed":true}' | Set-Content $cfg\config.json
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
Start-Process (Resolve-Path $exe).Path '--quit'; Start-Sleep 3; Stop-Process -Id $n.Id -Force -ErrorAction SilentlyContinue
"::notice title=Drag::$who%0A" + ($said -join '%0A'); exit 0
