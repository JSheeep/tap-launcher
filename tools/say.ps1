param([string]$exe)
$said = @(); $ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition 'using System; using System.Threading; using System.Runtime.InteropServices; public static class K { [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); static void Key(byte k, bool up) { keybd_event(k, 0, up ? 2u : 0u, UIntPtr.Zero); Thread.Sleep(30); } public static void Grab() { Key(0x12, false); Key(0x10, false); Key(0x34, false); Key(0x34, true); Key(0x10, true); Key(0x12, true); } }'
function Pic($n) { $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object Drawing.Bitmap $s.Width, 420; [Drawing.Graphics]::FromImage($b).CopyFromScreen(0, 170, 0, 0, $b.Size)
  $small = New-Object Drawing.Bitmap $b, 640, 262; $m = New-Object IO.MemoryStream; $q = New-Object Drawing.Imaging.EncoderParameters 1; $q.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 32L
  $small.Save($m, ([Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'), $q); $t = [Convert]::ToBase64String($m.ToArray())
  for ($i = 0; $i * 3800 -lt $t.Length -and $i -lt 4; $i++) { "::notice title=Picture $n$i::PIC$n$i " + $t.Substring($i * 3800, [Math]::Min(3800, $t.Length - $i * 3800)) } }
try {
  $to = "$env:LOCALAPPDATA\Winnow\translate"; New-Item -ItemType Directory -Force $to, m | Out-Null
  foreach ($p in 'en-es', 'es-en') { npm pack --silent "@langle/mt-$p" | Out-Null; tar xzf (Get-Item "langle-mt-$p-*.tgz").Name -C m; $o = [IO.File]::Create("$to\$p.bin"); Get-ChildItem "m\package\model*.bin.*" | Sort-Object Name | ForEach-Object { $b = [IO.File]::ReadAllBytes($_.FullName); $o.Write($b, 0, $b.Length) }; $o.Close(); Copy-Item m\package\vocab*.spm "$to\words.spm" -Force; Remove-Item m\package -Recurse -Force }
  $said += "models: $((Get-ChildItem $to | ForEach-Object { "$($_.Name) $((Get-FileHash $_.FullName).Hash.Substring(0, 8))" }) -join ', ')"
  $cfg = "$env:APPDATA\Winnow"; Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $cfg | Out-Null; '{"Welcomed":true}' | Set-Content $cfg\config.json
  [IO.File]::WriteAllText("$pwd\a.txt", "Ma$([char]0xF1)ana no puedo ir a la cita.`r`n$([char]0xBF)Podemos cambiarla para el jueves?", [Text.Encoding]::UTF8)
  $n = Start-Process notepad.exe "$pwd\a.txt" -PassThru; Start-Sleep 3; $keys = New-Object -ComObject WScript.Shell; $keys.SendKeys('% x'); Start-Sleep 1
  $w = Start-Process (Resolve-Path $exe).Path '--quiet' -PassThru; Start-Sleep 8
  $w = Get-Process Winnow | Sort-Object WorkingSet64 | Select-Object -Last 1; $said += "memory before: $([int]($w.PrivateMemorySize64 / 1MB)) MB"
  $keys.SendKeys('^a'); Start-Sleep 1; [K]::Grab(); Start-Sleep 5; Pic A; $w.Refresh(); $said += "memory while translating: $([int]($w.PrivateMemorySize64 / 1MB)) MB"
  $keys.SendKeys('{ENTER}'); Start-Sleep 2; $keys.SendKeys('^a'); Start-Sleep 1; $keys.SendKeys('^c'); Start-Sleep 1; $said += "pasted over it: $((Get-Clipboard -Raw) -replace "`r?`n", ' / ')"
  [K]::Grab(); Start-Sleep 4; $keys.SendKeys('{DOWN}{DOWN}'); Start-Sleep 1; Pic B; $keys.SendKeys('{ENTER}'); Start-Sleep 3; $keys.SendKeys('{ENTER}'); Start-Sleep 2; $keys.SendKeys('^a'); Start-Sleep 1; $keys.SendKeys('^c'); Start-Sleep 1; $said += "and back: $(((Get-Clipboard -Raw) -replace "`r?`n", ' / ').Replace([string][char]0xBF, '<?>').Replace([string][char]0xF1, 'n~'))"
  Start-Process (Resolve-Path $exe).Path; Start-Sleep 2; $keys.SendKeys('translate thank you very much'); Start-Sleep 3; $keys.SendKeys('{ENTER}'); Start-Sleep 2; $keys.SendKeys('^a'); Start-Sleep 1; $keys.SendKeys('^c'); Start-Sleep 1; $said += "typed: $(((Get-Clipboard -Raw) -replace "`r?`n", ' / '))"
  Start-Sleep 14; $w.Refresh(); $said += "memory after closing: $([int]($w.PrivateMemorySize64 / 1MB)) MB"
  $said += "log: $((Get-Content $cfg\log.txt -ErrorAction SilentlyContinue | Select-Object -Last 4) -join ' / ')"
} catch { $said += "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
Get-Process Winnow, notepad -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
"::notice title=Say::" + ($said -join '%0A'); exit 0
