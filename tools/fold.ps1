param([string]$exe)
$said = @(); $ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Drawing, System.Windows.Forms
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
function Pic($n) { $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $s.Width, 420; [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 100, 0, 0, $b.Size)
  $small = New-Object Drawing.Bitmap $b, 640, 262; $m = New-Object IO.MemoryStream; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 32L
  $small.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'), $q); $t = [Convert]::ToBase64String($m.ToArray())
  for ($i = 0; $i * 3800 -lt $t.Length -and $i -lt 4; $i++) { "::notice title=Picture $n$i::PIC$n$i " + $t.Substring($i * 3800, [Math]::Min(3800, $t.Length - $i * 3800)) } }
try {
  $cfg = "$env:APPDATA\Winnow"; Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $cfg, C:\Mine | Out-Null; '{"Welcomed":true}' | Set-Content $cfg\config.json
  $full = (Resolve-Path $exe).Path; $keys = New-Object -ComObject WScript.Shell; $usual = [Environment]::GetFolderPath('MyPictures') + '\Screenshots'
  function Count { "mine $(@(Get-ChildItem C:\Mine -Filter *.png).Count), usual $(@(Get-ChildItem $usual -Filter *.png -ErrorAction SilentlyContinue).Count)" }
  function Shoot { [D]::Shortcut(0x31); Start-Sleep 2; [D]::Drag(200, 200, 400, 350); Start-Sleep 3 }
  Start-Process $full '--quiet'; Start-Sleep 8; $said += "at first: $(Count)"; Shoot; $said += "one taken: $(Count)"
  Start-Process $full; Start-Sleep 2; $keys.SendKeys('save screenshots in'); Start-Sleep 2; $keys.SendKeys('{ENTER}'); Start-Sleep 3; $keys.SendKeys('C:\Mine'); Start-Sleep 1; $keys.SendKeys('{ENTER}'); Start-Sleep 2; $set = { (Get-Content $cfg\config.json -Raw | ConvertFrom-Json).PictureFolder }; if (!(& $set)) { $keys.SendKeys('%s'); Start-Sleep 2 }; if (!(& $set)) { $keys.SendKeys('{ENTER}'); Start-Sleep 2 }; Pic B; $said += "chosen: $((Get-Content $cfg\config.json -Raw | ConvertFrom-Json).PictureFolder)"; $keys.SendKeys('{ESC}'); Start-Sleep 1; $keys.SendKeys('{ESC}'); Start-Sleep 1
  Shoot; $said += "after choosing: $(Count)"
  Start-Process $full '--quit'; Start-Sleep 3; '{"Welcomed":true,"PictureFolder":"Q:\\nowhere","VideoFolder":"C:\\Mine"}' | Set-Content $cfg\config.json; Start-Process $full '--quiet'; Start-Sleep 8
  Shoot; $said += "drive missing: $(Count)"
  [D]::Shortcut(0x33); Start-Sleep 2; [D]::Drag(200, 200, 500, 450); Start-Sleep 4; [D]::Shortcut(0x33); Start-Sleep 4; $said += "recordings in mine: $(@(Get-ChildItem C:\Mine -Filter *.mp4).Count)"
  $said += "leftovers: $(@(Get-ChildItem C:\Mine -Filter *.tmp).Count); log: $((Get-Content $cfg\log.txt -ErrorAction SilentlyContinue | Select-String -NotMatch '^\s+at' | Select-Object -Last 3) -join ' / ')"
} catch { $said += "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force
"::notice title=Fold::" + ($said -join '%0A'); exit 0
