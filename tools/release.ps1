# Gives everyone the version in released.txt. Run by the build. With DRY=true it only says what it would do.
$v = [version](Get-Content released.txt -Raw).Trim()
$dry = $env:DRY -eq 'true'
$all = gh release list --limit 200 --json tagName,isPrerelease | ConvertFrom-Json
$this = $all | Where-Object tagName -eq "v$v"
if (!$this -and !$dry) { "::warning::released.txt says $v, and there's no such version yet"; exit 0 }
if ($this -and !$this.isPrerelease) { "Everyone already has $v."; exit 0 }
# What people come from: the newest one that isn't a test version.
$from = $all | Where-Object { !$_.isPrerelease } | ForEach-Object { [version]$_.tagName.TrimStart('v') } | Sort-Object | Select-Object -Last 1
if ($from -gt $v) { "::warning::Everyone already has $from, which is newer than $v"; exit 0 }
$lines = @(); $in = $false
foreach ($l in Get-Content CHANGELOG.md) {
  if ($l -match '^## (\d+\.\d+\.\d+)') { $n = [version]$Matches[1]; $in = $n -gt $from -and $n -le $v }
  elseif ($in -and $l -match '^- ') { $lines += $l }
}
$lines | Set-Content everyone.md
"::notice title=Everyone::from $from to $v%0A" + ($lines -join '%0A')
if ($dry) { exit 0 }
gh release edit "v$v" --prerelease=false --latest --notes-file everyone.md
exit $LASTEXITCODE
