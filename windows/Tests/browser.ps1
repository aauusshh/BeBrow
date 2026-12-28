<#
  Runs the tests that use the real window and the real engine. A test that brings the whole program down is noted, and
  the rest goes on in a new process.
      pwsh browser.ps1 -Program BebrowTests.exe -Out results [-Part 1/4] [-Only word,word]
#>
param([string]$Program, [string]$Out = 'results', [string]$Part = '1/1', [string]$Only = '', [int]$Minutes = 14)
$Program = (Resolve-Path $Program).Path
New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path
if ($env:GITHUB_ACTIONS) { (New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 1 }
$python = (Get-Command python).Source
$end = (Get-Date).AddMinutes($Minutes); $after = ''; $k = 0; $failed = 0
while ((Get-Date) -lt $end) {
  $k++
  $a = @("--server=$PSScriptRoot\..\..\shared\testsite.py", "--out=$Out", "--python=$python", "--part=$Part", "--results=part$k.txt")
  if ($Only) { $a += "--only=$Only" }
  if ($after) { $a += "--after=$after" }
  Remove-Item "$Out\now.txt" -ErrorAction SilentlyContinue
  $p = Start-Process $Program $a -PassThru -RedirectStandardOutput "$Out\console$k.txt" -RedirectStandardError "$Out\errors$k.txt"
  $null = $p.Handle
  while (-not $p.HasExited -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
  $late = -not $p.HasExited
  if ($late) { $p.Kill($true) }
  if (-not (Test-Path "$Out\now.txt")) { break }
  $after = Get-Content "$Out\now.txt"
  Add-Content "$Out\part$k.txt" ("{0,-70}   CRASH  exit code 0x{1:X}{2}" -f $after, $p.ExitCode, $(if ($late) { ', ran out of time' }))
  if ($late) { break }
}
Get-Content (1..$k | ForEach-Object { "$Out\part$_.txt" }) -ErrorAction SilentlyContinue | Set-Content "$Out\results.txt"
Get-Content "$Out\results.txt"
exit (Select-String -Path "$Out\results.txt" -Pattern ' (FAIL|CRASH)  ').Count
