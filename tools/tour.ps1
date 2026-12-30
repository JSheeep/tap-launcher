# Only for the build machine: clicks through the welcome tour with a real mouse. It clears Winnow's settings.
param([string]$exe)
$said = @(); $ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Threading; using System.Text; using System.Collections.Generic;
public static class D {
  delegate bool F(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(F f, IntPtr l);
  [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
  public static string Text(IntPtr h) { var s = new StringBuilder(100); GetWindowTextW(h, s, 100); return s.ToString(); }
  public static IntPtr[] All() { var r = new List<IntPtr>(); EnumWindows((h, _) => { if (IsWindowVisible(h) && Text(h).StartsWith("Winnow")) r.Add(h); return true; }, IntPtr.Zero); return r.ToArray(); }
  [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  static void To(int x, int y) { SetCursorPos(x, y); mouse_event(1, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(25); }
  public static void Click(int x, int y) { To(x, y); To(x + 1, y); Thread.Sleep(150); mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(90); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
}
'@
$A = [Windows.Automation.AutomationElement]; $any = [Windows.Automation.Condition]::TrueCondition
function Seen { $h = [D]::All(); $s = ''
  foreach ($x in $h) { if ([D]::Text($x) -in 'Winnow tour', 'Winnow welcome') { $c = $A::FromHandle($x); $s += ($c.FindAll('Descendants', $any) | Where-Object { $_.Current.Name -match '^(Step|Type a|Now press|Press|Make it)' } | ForEach-Object { $_.Current.Name }) -join '; ' } }
  "[$(($h | ForEach-Object { [D]::Text($_) }) -join ', ')] $s" }
function Press($name) { $names = @(); foreach ($x in [D]::All()) { $all = $A::FromHandle($x).FindAll('Descendants', $any)
    $names += $all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' } | ForEach-Object { $_.Current.Name }
    $b = $all | Where-Object { $_.Current.Name -eq $name -and $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' } | Select-Object -First 1
    if ($b) { $r = $b.Current.BoundingRectangle; [D]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep 2; return "pressed $name -> $(Seen)" } }
  "no $name among $(($names | Select-Object -First 8) -join ','). $(Seen)" }
function Walk($exe, $what) {
  Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; Remove-Item "$env:APPDATA\Winnow" -Recurse -Force -ErrorAction SilentlyContinue
  Start-Process $exe; Start-Sleep 16; $r = @("processes $(@(Get-Process Winnow -ErrorAction SilentlyContinue).Count)", "$what starts: $(Seen)")
  $r += Press 'Show me'; Start-Sleep 1; $r += Press 'Next'; $r += Press 'Next'; $r += Press 'Next'; $r += Press 'Done'
  $r += "log: $((Get-Content "$env:APPDATA\Winnow\log.txt" -ErrorAction SilentlyContinue | Select-String -NotMatch '^\s+at' | Select-Object -Last 2) -join ' / ')"; $r }
try {
  $full = (Resolve-Path $exe).Path
  $said += Walk $full 'fixed'
  Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; Remove-Item "$env:APPDATA\Winnow" -Recurse -Force; Start-Process $full; Start-Sleep 12
  $said += "again, " + (Press 'Show me'); [D]::Click(30, 200); Start-Sleep 2; $said += "clicked elsewhere -> $(Seen)"; Start-Process $full; Start-Sleep 3; $said += "opened again -> $(Seen)"
  $said += Press 'Next'; [Windows.Forms.SendKeys]::SendWait('note'); Start-Sleep 1; $box = $A::FocusedElement.Current; $said += "typing goes to: $($box.ControlType.ProgrammaticName), $(Seen)"; $said += Press 'Skip the tour'
} catch { $said += "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force
"::notice title=Tour::" + ($said -join '%0A'); exit 0
