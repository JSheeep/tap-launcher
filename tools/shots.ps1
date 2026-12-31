# Only for the build machine: opens Winnow and takes the pictures for the project page. It clears Winnow's settings.
param([string]$exe, [string]$to)
$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$full = (Resolve-Path $exe).Path; New-Item -ItemType Directory -Force $to | Out-Null
try { Set-DisplayResolution -Width 1600 -Height 900 -Force; Start-Sleep 3 } catch { "resolution stays: $($_.Exception.Message)" }
Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
$folder = Join-Path $env:APPDATA 'Winnow'; Remove-Item $folder -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $folder | Out-Null
@{ Welcomed = $true; Size = 2; Theme = 'dark'; AsTaskbar = $true; ShowMusic = $true; City = @{ Name = 'New York'; Region = 'New York, United States'; Lat = 40.71; Lon = -74.01 }; Celsius = $false; Snips = @(@{ Word = ';addr'; Text = '12 Main Street' })
   Shortcuts = @(@{ Word = 'standup'; Name = 'Standup'; Link = 'https://meet.google.com/abc-defg-hij' }, @{ Word = 'focus'; Name = 'Focus'; Link = 'say:dark mode and volume 20' }, @{ Word = 'yt'; Name = 'YouTube'; Link = 'https://www.youtube.com/results?search_query=%s' }, @{ Word = 'maps'; Name = 'Google Maps'; Link = 'https://www.google.com/maps/search/%s' }, @{ Word = 'wiki'; Name = 'Wikipedia'; Link = 'https://en.wikipedia.org/w/index.php?search=%s' })
} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $folder 'config.json')
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 1
Start-Process notepad; Start-Sleep 3
Start-Process $full; Start-Sleep 14
function Shoot($name) {
  $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height
  $g = [Drawing.Graphics]::FromImage($p); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $p.Save((Join-Path $to "shot-$name.png")); $g.Dispose(); $p.Dispose()
}
function Fresh { $e = [Threading.EventWaitHandle]::OpenExisting('Winnow.Show'); [Windows.Forms.SendKeys]::SendWait('{ESC}{ESC}{ESC}'); Start-Sleep 1; $e.Set() | Out-Null; $e.Dispose(); Start-Sleep 1 }
function Type($t) { [Windows.Forms.SendKeys]::SendWait(($t -replace '([+^%~(){}\[\]])', '{$1}')); Start-Sleep -Milliseconds 1800 }
function Key($k, $wait = 900) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds $wait }
[Windows.Forms.Cursor]::Position = [Drawing.Point]::new(3, 3)
Fresh; Shoot 'bar'; Key '{DOWN}'; Shoot 'list'
Fresh; Type 'note'; Shoot 'search'
Fresh; Type 'shut down in 90 min'; Shoot 'sentence'
Fresh; Type 'put notepad on the left and remind me to stretch in 20 min'; Shoot 'both'
Fresh; Type '?'; Shoot 'commands'
Fresh; Type '?'; Type 'weather'; Key '{TAB}'; Shoot 'details'
Fresh; Type 'weather'; Start-Sleep 4; Shoot 'weather'
Fresh; Type 'mortgage 400k with 20% down at 6.5% for 30 years'; Shoot 'loan'
Fresh; Type 'your commands'; Key '{ENTER}'; Shoot 'yours'
Fresh; Type 'system'; Key '{ENTER}' 3500; Shoot 'system'
Fresh; Type 'emoji'; Key '{ENTER}' 5000; Shoot 'emoji'
Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force
"::notice title=Shots::$((Get-ChildItem $to -Filter 'shot-*.png').Name -join ', ')"; exit 0
