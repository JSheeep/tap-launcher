# What the other scripts share: whether what they saw is what it should be, and what went wrong inside Winnow.
function Expect($said, $wanted) {
  $missing = @($wanted | Where-Object { $w = $_; !($said | Where-Object { $_ -match $w }) })
  $missing | ForEach-Object { "::error title=Not as expected::$_" | Write-Host }
  $missing.Count -eq 0
}
# Each error by its first line, with the place in Winnow it came from.
function Errors {
  $r = @(); $open = $false
  foreach ($l in Get-Content "$env:APPDATA\Winnow\log.txt" -ErrorAction SilentlyContinue) {
    if ($l -match '^\d{4}-\d\d-\d\d') { $r += $l; $open = $true } elseif ($open -and $l -match '^\s+at Winnow\.') { $r += $l.Trim(); $open = $false }
  }
  ($r | Select-Object -Last 14) -join ' / '
}
