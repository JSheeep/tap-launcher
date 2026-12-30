param([string]$exe, [string]$who)
$said = @($who); $ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System; using System.Text; using System.Threading; using System.Runtime.InteropServices;
public static class W { [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, UIntPtr e); [DllImport("user32")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int n); [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n); [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n); [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool b, int p); [DllImport("advapi32")] static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t); [DllImport("advapi32")] static extern bool GetTokenInformation(IntPtr t, int c, IntPtr b, int n, out int r); [DllImport("advapi32")] static extern IntPtr GetSidSubAuthority(IntPtr s, uint n);
  public static int Level(int pid) { IntPtr t; int r; var b = Marshal.AllocHGlobal(200); if (!OpenProcessToken(OpenProcess(0x1000, false, pid), 8, out t) || !GetTokenInformation(t, 25, b, 200, out r)) return -1; return Marshal.ReadInt32(GetSidSubAuthority(Marshal.ReadIntPtr(b), 0)); }
  [DllImport("advapi32", SetLastError = true)] static extern bool CreateRestrictedToken(IntPtr t, uint f, uint a, IntPtr b, uint c, IntPtr d, uint e, IntPtr g, out IntPtr n);
  [DllImport("advapi32", SetLastError = true)] static extern bool SetTokenInformation(IntPtr t, int c, ref Lab l, int n); [DllImport("advapi32")] static extern bool ConvertStringSidToSid(string s, out IntPtr sid);
  [StructLayout(LayoutKind.Sequential)] struct Lab { public IntPtr sid; public uint attr; } [StructLayout(LayoutKind.Sequential)] struct SI { public int cb; public IntPtr a, d, t; public int x, y, w, h, cx, cy, fa, fl; public short sw, c2; public IntPtr r2, i, o, e; } [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p, t; public int pid, tid; }
  [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessAsUserW(IntPtr t, string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inh, uint f, IntPtr env, string dir, ref SI si, out PI pi);
  public static string Ordinary(string cmd) { IntPtr t, n; OpenProcessToken((IntPtr)(-1), 0xF01FF, out t); if (!CreateRestrictedToken(t, 4, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, out n)) return "token " + Marshal.GetLastWin32Error(); var l = new Lab { attr = 0x20 }; ConvertStringSidToSid("S-1-16-8192", out l.sid); if (!SetTokenInformation(n, 25, ref l, 8 + 8 + 12)) return "level " + Marshal.GetLastWin32Error(); var si = new SI(); si.cb = Marshal.SizeOf(typeof(SI)); PI pi; return CreateProcessAsUserW(n, null, new StringBuilder(cmd), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi) ? "ok" : "start " + Marshal.GetLastWin32Error(); }
  public static void Hold(IntPtr h) { for (int i = 0; i < 10 && GetForegroundWindow() != h; i++) { keybd_event(0x12, 0, 0, UIntPtr.Zero); SetForegroundWindow(h); keybd_event(0x12, 0, 2, UIntPtr.Zero); Thread.Sleep(100); } }
  public static void Win() { keybd_event(0x5B, 0, 1, UIntPtr.Zero); Thread.Sleep(60); keybd_event(0x5B, 0, 3, UIntPtr.Zero); }
  public static string Front() { var h = GetForegroundWindow(); var s = new StringBuilder(200); var c = new StringBuilder(200); GetWindowTextW(h, s, 200); GetClassNameW(h, c, 200); uint p; GetWindowThreadProcessId(h, out p); string n = "?"; try { n = System.Diagnostics.Process.GetProcessById((int)p).ProcessName; } catch {} return n + " '" + s + "' " + c; } }
"@
try {
  $said += "UAC: $((Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System).EnableLUA)"
  Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; $cfg = "$env:APPDATA\Winnow"; Remove-Item $cfg -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $cfg | Out-Null; '{"Welcomed":true,"TakeStart":true}' | Set-Content $cfg\config.json; icacls $cfg /grant '*S-1-5-32-545:(OI)(CI)F' /T | Out-Null
  Stop-Process -Name notepad -Force -ErrorAction SilentlyContinue; [void][W]::Ordinary('notepad.exe'); Start-Sleep 3
  $f = New-Object Windows.Forms.Form; $f.Text = 'Hidden tool'; $f.Show(); [Windows.Forms.Application]::DoEvents(); $h = $f.Handle
  $full = (Resolve-Path $exe).Path; $said += "start: $([W]::Ordinary($full + ' --quiet'))"; Start-Sleep 9
  $said += "running: $(@(Get-Process Winnow -ErrorAction SilentlyContinue).Count), rights $((Get-Process Winnow | ForEach-Object { [W]::Level($_.Id) }) -join ' ') against $([W]::Level($PID)) (8192 is ordinary, 12288 is administrator)"
  [void][W]::ShowWindow($h, 6); [W]::Hold($h); [Windows.Forms.Application]::DoEvents(); Start-Sleep 1; $said += "holding the keyboard: $([W]::Front())"
  if ($who -like '*waits*') { for ($i = 0; $i -lt 20; $i++) { Start-Sleep -Milliseconds 300; [Windows.Forms.Application]::DoEvents() }; $said += "a bit later: $([W]::Front())" }
  foreach ($i in 1..4) { [W]::Win(); for ($k = 0; $k -lt 8; $k++) { Start-Sleep -Milliseconds 250; [Windows.Forms.Application]::DoEvents() }; $a = [W]::Front(); [W]::Win(); for ($k = 0; $k -lt 8; $k++) { Start-Sleep -Milliseconds 250; [Windows.Forms.Application]::DoEvents() }; $said += "press $i`: $a, closed: $([W]::Front())" }
  $said += Get-Content $cfg\log.txt -ErrorAction SilentlyContinue | Select-String 'start:|keyboard' | ForEach-Object { "$_" }
  $f.Close()
} catch { $said += "stopped at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)" }
Get-Process Winnow -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
"::notice title=Key::" + ($said -join '%0A'); exit 0
