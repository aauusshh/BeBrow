<#
  Builds BebrowSetup.exe for every kind of Windows computer, on Windows with the ordinary tools:
  the .NET 10 SDK and the C++ build tools of Visual Studio.

      pwsh windows/tools/build.ps1 [-Arch x64,arm64,x86] [-Out build] [-Version 0.2.0] [-NoUpdates]

  The public half of the key for updates is windows/update-key.txt. Where that file is missing, or with -NoUpdates, the program
  does not look for newer versions.
#>
param([string[]]$Arch = @('x64', 'arm64', 'x86'), [string]$Out = 'build', [string]$Version = '', [switch]$NoUpdates)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\..\.."; $win = "$root\windows"
New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path
$z = "$Out\payload"; if (Test-Path $z) { Remove-Item $z -Recurse }
New-Item -ItemType Directory "$z\all\lists" | Out-Null
$v = @(if ($Version) { "-p:Version=$Version" })
function Publish($project, $rid, $to, $more = @()) {
  dotnet publish "$win\$project" -c Release -r $rid -o $to --nologo -v q @v @more
  if ($LASTEXITCODE) { throw "$project did not build for $rid" }
}

# The filter lists that come with Bebrow, compiled once here instead of on every computer.
dotnet run --project "$win\tools\Lists" -c Release -- "$root\qt\bebrow\data" "$z\all\lists"
if ($LASTEXITCODE) { throw 'the filter lists did not compile' }
Copy-Item "$root\LICENSE" "$z\all\LICENSE.txt"
Copy-Item "$win\licences.txt" "$z\all\Third-party licences.txt"
if (-not $NoUpdates -and (Test-Path "$win\update-key.txt")) {
  @{ url = 'https://github.com/aauusshh/BeBrow/raw/update/update.json'; key = (Get-Content "$win\update-key.txt" -Raw).Trim() } | ConvertTo-Json | Set-Content "$z\all\update.json"
}

foreach ($a in $Arch) {
  $t = "$Out\$a"
  Publish 'App' "win-$a" $t; Publish 'Remove' "win-$a" $t
  New-Item -ItemType Directory "$z\$a" | Out-Null
  Copy-Item "$t\Bebrow.exe", "$t\Remove Bebrow completely.exe" "$z\$a"
}
if (Test-Path "$Out\payload.zip") { Remove-Item "$Out\payload.zip" }
Compress-Archive "$z\*" "$Out\payload.zip" -CompressionLevel Optimal
# A 32-bit program starts on every Windows, on ARM too, and brings the right files for the computer it runs on.
$setup = if ($Arch -contains 'x86') { 'x86' } else { $Arch[0] }
Publish 'Setup' "win-$setup" "$Out\setup" @("-p:Payload=$Out\payload.zip")
Copy-Item "$Out\setup\BebrowSetup.exe" $Out
Get-Item "$Out\BebrowSetup.exe", "$Out\payload.zip" | Format-Table Name, Length
Get-FileHash "$Out\BebrowSetup.exe" | Format-List Algorithm, Hash
