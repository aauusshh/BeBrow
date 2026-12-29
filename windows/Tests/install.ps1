<#
  Installs, updates and removes the real BeBrow on a real Windows, the way a person does: by the buttons in its windows.
  For a machine that can be thrown away, such as a GitHub Actions runner. It compares files and registry before and after.

      powershell -File install.ps1 -Setup BeBrowSetup.exe -Out results [-Only cancel,link] [-NewSetup BeBrowSetup-new.exe] [-Before BeBrowSetup-before.exe]
                                     [-Online update.json]   an address on the internet and a public key, for an update from there
#>
param([string]$Setup = 'BeBrowSetup.exe', [string]$Out = 'results', [string[]]$Only = @(), [string]$NewSetup = '', [string]$Before = '', [string]$Old = '', [string]$Online = '')
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS -and -not $env:BEBROW_THROWAWAY_PC) { throw 'This deletes BeBrow and its data. Run it only on a test machine, with BEBROW_THROWAWAY_PC=1.' }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -Namespace U -Name W -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, IntPtr t);
[System.Runtime.InteropServices.DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out R r);
[System.Runtime.InteropServices.DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
[System.Runtime.InteropServices.DllImport("user32")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
[System.Runtime.InteropServices.DllImport("user32")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
public struct R { public int L, T, Right, B; }
'@
$Setup = (Resolve-Path $Setup).Path; if ($NewSetup) { $NewSetup = (Resolve-Path $NewSetup).Path }; if ($Before) { $Before = (Resolve-Path $Before).Path }; New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path
$Local = $env:LOCALAPPDATA; $Data = "$Local\Bebrow\Data"; $Prog = "$Local\Programs\Bebrow"
$Start = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs"; $Desk = [Environment]::GetFolderPath('Desktop')
$env:BEBROW_TRACE = "$Out\setup-trace.txt"
$Log = "$Out\install-results.txt"; Set-Content $Log ''
function Say($t) { Add-Content $Log $t; Write-Host $t }
function Check($ok, $what) { if (-not $ok) { throw "wrong: $what" } }

# -- windows and buttons ----------------------------------------------------------------------------------------------
function Window($class, $seconds = 20) {
  $end = (Get-Date).AddSeconds($seconds)
  while ((Get-Date) -lt $end) { $h = [U.W]::FindWindowW($class, [IntPtr]::Zero); if ($h -ne [IntPtr]::Zero) { return $h }; Start-Sleep -Milliseconds 100 }
  throw "no window $class"
}
function Gone($class, $seconds = 20) {
  $end = (Get-Date).AddSeconds($seconds)
  while ((Get-Date) -lt $end) { if ([U.W]::FindWindowW($class, [IntPtr]::Zero) -eq [IntPtr]::Zero) { return $true }; Start-Sleep -Milliseconds 100 }
  return $false
}
function All($h) { try { [Windows.Automation.AutomationElement]::FromHandle($h).FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) } catch { @() } }
function Names($h) { @(All $h | ForEach-Object { $_.Current.Name }) }
function Find($h, $name, $seconds = 15) {
  $end = (Get-Date).AddSeconds($seconds)
  while ((Get-Date) -lt $end) { foreach ($e in (All $h)) { try { if ($e.Current.Name -like $name -and $e.Current.IsEnabled) { return $e } } catch {} }; Start-Sleep -Milliseconds 150 }
  throw "nothing called '$name'. There is: $((Names $h) -join ' | ')"
}
function Press($h, $name) {
  $e = $null
  foreach ($x in (All $h)) { try { if ($x.Current.Name -like $name -and $x.Current.IsEnabled -and $x.Current.ControlType.ProgrammaticName -match 'Button|CheckBox|Radio') { $e = $x; break } } catch {} }
  if (-not $e) { Find $h $name | Out-Null; foreach ($x in (All $h)) { if ($x.Current.Name -like $name -and $x.Current.ControlType.ProgrammaticName -match 'Button|CheckBox|Radio') { $e = $x; break } } }
  if (-not $e) { throw "no button '$name'" }
  $p = $null
  if ($e.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke() }
  elseif ($e.TryGetCurrentPattern([Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { $p.Toggle() }
  elseif ($e.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern, [ref]$p)) { $p.Select() }
  else { throw "'$name' cannot be pressed" }
  Start-Sleep -Milliseconds 300
}
function Front($h) { [U.W]::keybd_event(0x88, 0, 0, 0); [U.W]::keybd_event(0x88, 0, 2, 0); [U.W]::SetForegroundWindow($h) | Out-Null; Start-Sleep -Milliseconds 250 }
function Shot($name, $h = [IntPtr]::Zero) {
  $r = New-Object U.W+R; $s = [Windows.Forms.Screen]::PrimaryScreen.Bounds
  $r.Right = $s.Width; $r.B = $s.Height
  if ($h -ne [IntPtr]::Zero) { Front $h; [U.W]::GetWindowRect($h, [ref]$r) | Out-Null }
  $b = New-Object Drawing.Bitmap ($r.Right - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b)
  $g.CopyFromScreen($r.L, $r.T, 0, 0, $b.Size); $b.Save("$Out\$name.png"); $g.Dispose(); $b.Dispose()
}

# -- before and after ---------------------------------------------------------------------------------------------------
function Snapshot {
  $all = @{}
  foreach ($root in $env:USERPROFILE, "$env:SystemDrive\ProgramData\Microsoft\Windows\Start Menu") {
    foreach ($f in [IO.Directory]::EnumerateFileSystemEntries($root, '*', (New-Object IO.EnumerationOptions -Property @{ RecurseSubdirectories = $true; IgnoreInaccessible = $true; AttributesToSkip = 0 }))) { $all["file $f"] = 1 }
  }
  $key = ''
  & reg.exe export HKCU "$env:TEMP\hkcu.reg" /y | Out-Null
  foreach ($line in [IO.File]::ReadLines("$env:TEMP\hkcu.reg")) {
    if ($line.StartsWith('[')) { $key = $line; $all["reg $key"] = 1 } elseif ($line.StartsWith('"') -or $line.StartsWith('@')) { $all["reg $key $line"] = 1 }
  }
  Remove-Item "$env:TEMP\hkcu.reg"
  $all
}
<# What is new and has to do with BeBrow. Everything else that changed is written down too, to be looked at. #>
function Traces($before, $name) {
  $now = Snapshot
  $new = @($now.Keys | Where-Object { -not $before.ContainsKey($_) } | Sort-Object)
  Set-Content "$Out\after-$name.txt" $new
  @($new | Where-Object { $_ -match 'bebrow' -and $_ -notmatch [regex]::Escape($PWD.Path) -and $_ -notmatch 'hosted-compute|\\_work\\' })
}

# -- steps that many tests share -------------------------------------------------------------------------------------------
function Install([string[]]$more = @()) { $p = Start-Process $Setup (@('/quiet', '/no-open') + $more) -Wait -PassThru; Check ($p.ExitCode -eq 0) "quiet install answered $($p.ExitCode)" }
function Browse($prog = $Prog, [switch]$Stay) {
  Start-Process "$prog\Bebrow.exe" 'https://example.com/' | Out-Null
  $end = (Get-Date).AddSeconds(40)
  while (-not (Test-Path "$Data\library.db") -or -not ((Get-Content "$Data\session\session.json" -Raw -ErrorAction SilentlyContinue) -match 'example.com')) { if ((Get-Date) -gt $end) { throw 'BeBrow did not open the page' }; Start-Sleep -Milliseconds 300 }
  Start-Sleep 4
  if (-not $Stay) { & "$prog\Bebrow.exe" --quit-running | Out-Null; Quit }
}
function Quit { $end = (Get-Date).AddSeconds(15); while (Get-Process Bebrow -ErrorAction SilentlyContinue) { if ((Get-Date) -gt $end) { throw 'BeBrow does not close' }; Start-Sleep -Milliseconds 200 }
  # The engine's processes end a little later than BeBrow.
  $end = (Get-Date).AddSeconds(20)
  while (@(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" | Where-Object { $_.CommandLine -like '*\Bebrow\Data\*' }).Count -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 } }
function Remover($prog = $Prog, $arguments = $null) {
  if ($arguments) { Start-Process "$prog\Remove BeBrow completely.exe" $arguments | Out-Null } else { Start-Process "$prog\Remove BeBrow completely.exe" | Out-Null }
  $h = Window 'BebrowRemover'; Start-Sleep -Milliseconds 700; $h
}
function RemoveAll($prog = $Prog, $shots = '') {
  $h = Remover $prog
  Find $h 'Remove everything' | Out-Null
  if ($shots) { Shot "$shots-1-list" $h }
  Press $h 'Remove everything'
  Find $h '*been removed*' 60 | Out-Null
  if ($shots) { Shot "$shots-2-report" $h }
  $names = Names $h
  Press $h 'Close'
  Check (Gone 'BebrowRemover') 'the window closes'
  $end = (Get-Date).AddSeconds(20)
  while ((Test-Path "$prog\Remove BeBrow completely.exe") -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
  Start-Sleep 1
  $names
}
function CleanUp {
  Get-Process Bebrow, 'Remove BeBrow completely', BebrowSetup -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep 1
  foreach ($d in "$Local\Bebrow", $Prog) { if (Test-Path $d) { cmd /c rmdir /s /q "$d" 2>$null } }
  Remove-Item "$Start\BeBrow.lnk", "$Start\Remove BeBrow completely.lnk", "$Desk\BeBrow.lnk" -ErrorAction SilentlyContinue
  foreach ($k in 'Microsoft\Windows\CurrentVersion\Uninstall\Bebrow', 'Clients\StartMenuInternet\Bebrow', 'Classes\BebrowHTML', 'Classes\BebrowURL') { Remove-Item "HKCU:\Software\$k" -Recurse -ErrorAction SilentlyContinue }
}

<# What a person has after a while: a bookmark, choices in the settings, history and an open tab. #>
$Library = "$env:TEMP\bebrow-library.py"
Set-Content $Library @'
import sqlite3, sys
d = sqlite3.connect(sys.argv[1])
if len(sys.argv) > 2:
    d.execute("insert into bookmarks(url, title, added, folder) values('https://keep.example/', 'Keep me', 1, 'Work')")
    d.commit()
print(d.execute("select url, title, folder from bookmarks").fetchall(), [r[0] for r in d.execute("select url from history order by url")])
'@
$LetIn = '[{"key":"test-app","name":"Some app","maker":"Nobody","trust":"read","sites":["a.example"]}]'
function Stock {
  # On a slow line the page is not there yet when Browse closes BeBrow, and then it is not in the history either.
  foreach ($again in 1..3) { if ((python $Library "$Data\library.db") -match 'example.com') { break }; Browse }
  python $Library "$Data\library.db" add | Out-Null
  $s = Get-Content "$Data\settings.json" -Raw | ConvertFrom-Json; $s.theme = 'dark'; $s.live_tab_limit = 9; if ($s.PSObject.Properties['live_tabs']) { $s.live_tabs = 'number' }
  # An app that was let in stays let in.
  $s | Add-Member -Force connect_on $true; $s | Add-Member -Force connect_apps $LetIn; $s | ConvertTo-Json -Depth 9 | Set-Content "$Data\settings.json"
  $had = python $Library "$Data\library.db"; Check ($had -match 'Keep me' -and $had -match 'example.com') "before: $had"
  $had
}
function Same-Stock($had) {
  $has = python $Library "$Data\library.db"; Check ($has -eq $had) "bookmarks and history: $has"
  $s = Get-Content "$Data\settings.json" -Raw | ConvertFrom-Json; Check ($s.theme -eq 'dark' -and $s.live_tab_limit -eq 9 -and $s.live_tabs -eq 'number') "settings: $($s.theme), $($s.live_tab_limit), $($s.live_tabs)"
  $a = $s.connect_apps | ConvertFrom-Json; Check ($s.connect_on -eq $true -and $a[0].key -eq 'test-app' -and $a[0].trust -eq 'read' -and $a[0].sites -contains 'a.example') "connected apps: $($s.connect_on), $($s.connect_apps)"
}

<# The other side of an update: a key made for this test, the signed description, and a server. The installed BeBrow gets the key. #>
function Serve($file, $version) {
  $key = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
  $site = "$env:TEMP\bebrow-release"; New-Item -ItemType Directory -Force $site | Out-Null; Copy-Item $file "$site\BeBrowSetup.exe"
  $about = @{ version = $version; url = 'http://127.0.0.1:8977/BeBrowSetup.exe'; size = (Get-Item $file).Length; sha256 = (Get-FileHash $file).Hash.ToLower(); notes = 'A bell that rings.' } | ConvertTo-Json -Compress
  $bytes = [Text.Encoding]::UTF8.GetBytes($about)
  $text = @{ payload = [Convert]::ToBase64String($bytes); signature = [Convert]::ToBase64String($key.SignData($bytes, 'SHA256')) } | ConvertTo-Json
  [IO.File]::WriteAllText("$site\update.json", $text)
  [IO.File]::WriteAllText("$Prog\update.json", (@{ url = 'http://127.0.0.1:8977/update.json'; key = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()) } | ConvertTo-Json))
  Start-Process python "-m http.server 8977 --bind 127.0.0.1 --directory `"$site`"" -PassThru -WindowStyle Hidden -RedirectStandardError "$env:TEMP\bebrow-server.txt"
}
function StopServing($server) { Stop-Process $server -ErrorAction SilentlyContinue; Start-Sleep 1; Remove-Item "$env:TEMP\bebrow-release", "$env:TEMP\bebrow-server.txt" -Recurse -Force -ErrorAction SilentlyContinue }

# -- the tests ------------------------------------------------------------------------------------------------------------------
$tests = [ordered]@{}

$tests['by hand: install, browse, remove everything'] = {
  $before = Snapshot
  $files = "$env:USERPROFILE\Downloads\bebrow-keep-me.txt"; Set-Content $files 'mine'; $before["file $files"] = 1
  Start-Process $Setup | Out-Null
  $h = Window 'BebrowSetup'; Start-Sleep 1
  Shot 'setup-1' $h
  Press $h 'Install'
  Start-Sleep -Milliseconds 400; try { Shot 'setup-2' $h } catch {}
  $w = Window 'BebrowWindow' 90; Start-Sleep 5; Shot 'setup-3-first-start' $w
  Check (Gone 'BebrowSetup' 5) 'the installer closes'
  foreach ($f in "$Prog\Bebrow.exe", "$Prog\Remove BeBrow completely.exe", "$Prog\lists\easylist.list", "$Start\BeBrow.lnk", "$Start\Remove BeBrow completely.lnk", "$Desk\BeBrow.lnk") { Check (Test-Path $f) "$f is there" }
  $u = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Bebrow'
  Check ($u.DisplayName -eq 'BeBrow' -and $u.UninstallString -match 'uninstall') 'Windows lists the program'
  $key = "$PSScriptRoot\..\update-key.txt"
  if (Test-Path $key) { $o = Get-Content "$Prog\update.json" -Raw | ConvertFrom-Json; Check ($o.key -eq (Get-Content $key -Raw).Trim() -and $o.url -like 'https://github.com/*/update.json') 'it knows the key and the address for updates' }
  else { Check (-not (Test-Path "$Prog\update.json")) 'without a key it looks nowhere' }
  & "$Prog\Bebrow.exe" --quit-running; Quit
  Browse
  $names = RemoveAll $Prog 'remove'
  Check ($names -contains 'BeBrow has been removed') "the report says so: $($names -join ' | ')"
  Check (Test-Path $files) 'a downloaded file stays'
  $left = Traces $before 'by-hand'
  Check ($left.Count -eq 0) "traces: $($left -join '; ')"
}

$tests['first steps: pin to the taskbar and default browser'] = {
  Install; Start-Process "$Prog\Bebrow.exe" | Out-Null; $h = Window 'BebrowWindow' 30; Start-Sleep 4
  Press $h 'Pin to taskbar'; Start-Sleep 4; Shot 'first-1-pin'
  Say "   after Pin: $((Names $h | Where-Object { $_ -match 'pin|taskbar' }) -join ' | ')"
  Check (-not (Get-Process Bebrow).HasExited) 'BeBrow goes on'
  [U.W]::keybd_event(0x1B, 0, 0, 0); [U.W]::keybd_event(0x1B, 0, 2, 0); Start-Sleep 1
  Press $h 'Make default browser'; Start-Sleep 6; Shot 'first-2-default'
  $s = @([Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name })
  Say "   after default: windows $($s -join ' | ')"
  Get-Process SystemSettings -ErrorAction SilentlyContinue | Stop-Process -Force
  & "$Prog\Bebrow.exe" --quit-running; Quit; RemoveAll | Out-Null
}

$tests['cancel changes nothing'] = {
  Install; Browse
  function State { @(Get-ChildItem $Data, $Prog -Recurse -Force -File | ForEach-Object { "$($_.FullName) $($_.Length) $($_.LastWriteTimeUtc.Ticks)" }) + @(Snapshot).Keys.Where({ $_ -match 'reg .*bebrow' }) }
  $before = State
  $h = Remover; Find $h 'Remove everything' | Out-Null; Press $h 'Cancel'
  Check (Gone 'BebrowRemover') 'the window closes'
  $h = Remover $Prog '/uninstall'; Shot 'uninstall-1-choice' $h; Press $h 'Next'; Find $h 'Uninstall' | Out-Null; Shot 'uninstall-2-list' $h; Press $h 'Cancel'
  Check (Gone 'BebrowRemover') 'the window closes'; Start-Sleep 2
  $diff = @(Compare-Object $before (State)); Check ($diff.Count -eq 0) "changed: $($diff | Select-Object -First 5 | Out-String)"
}

$tests['uninstall and keep the data, then install again'] = {
  Install; Browse
  $h = Remover $Prog '/uninstall'; Press $h 'Keep my browsing data*'; Press $h 'Next'; Press $h 'Uninstall'
  Find $h '*been removed*' 30 | Out-Null; Shot 'uninstall-3-report' $h; Press $h 'Close'; Start-Sleep 3
  Check (-not (Test-Path $Prog)) 'the program is gone'; Check (Test-Path "$Data\library.db") 'the data stays'
  Check (-not (Test-Path 'HKCU:\Software\Clients\StartMenuInternet\Bebrow')) 'the browser entry is gone'
  Install
  Check ((Get-Content "$Data\session\session.json" -Raw) -match 'example.com') 'the tabs are still there'
  RemoveAll | Out-Null; Check (-not (Test-Path "$Local\Bebrow")) 'all gone'
}

$tests['while BeBrow is open'] = {
  $before = Snapshot; Install; Browse -Stay
  $h = Remover; Press $h 'Remove everything'; Find $h 'BeBrow is open' | Out-Null; Shot 'remove-3-open' $h
  Press $h 'Close BeBrow and go on'; Find $h '*been removed*' 60 | Out-Null
  $n = Names $h; Check ($n -contains 'BeBrow has been removed') ($n -join ' | '); Press $h 'Close'; Start-Sleep 4
  $left = Traces $before 'open'; Check ($left.Count -eq 0) "traces: $($left -join '; ')"
}

$tests['a locked file'] = {
  $before = Snapshot; Install; Browse
  $lock = [IO.File]::Open("$Data\library.db", 'Open', 'Read', 'None')
  $h = Remover; Press $h 'Remove everything'; Find $h '*not all of it' 60 | Out-Null; Shot 'remove-4-locked' $h
  $n = Names $h; Check (@($n | Where-Object { $_ -like '*library.db' }).Count -gt 0) "the file is named: $($n -join ' | ')"
  $lock.Close(); Press $h 'Try again'; Find $h 'BeBrow has been removed' 60 | Out-Null; Press $h 'Close'; Start-Sleep 4
  $left = Traces $before 'locked'; Check ($left.Count -eq 0) "traces: $($left -join '; ')"
}

$tests['a folder with spaces and other letters'] = {
  $before = Snapshot
  $base = "$env:USERPROFILE\Prógrams of Łukasz & 100% 日本語 (x)"; New-Item -ItemType Directory $base | Out-Null; $before["file $base"] = 1
  Install "`"/to=$base\Bebrow`""
  Check (Test-Path -LiteralPath "$base\Bebrow\Bebrow.exe") 'installed there'
  Browse "$base\Bebrow"
  $n = RemoveAll "$base\Bebrow"
  Check ($n -contains 'BeBrow has been removed') ($n -join ' | ')
  Check (-not (Test-Path -LiteralPath "$base\Bebrow")) 'the folder is gone'; Check (Test-Path -LiteralPath $base) 'the folder around it stays'
  $left = Traces $before 'letters'; Check ($left.Count -eq 0) "traces: $($left -join '; ')"; Remove-Item -LiteralPath $base
}

$tests['links that point outside'] = {
  $before = Snapshot; Install; Browse
  $outside = "$env:USERPROFILE\outside"; New-Item -ItemType Directory "$outside\deep" | Out-Null; Set-Content "$outside\precious.txt" 'x'; Set-Content "$outside\deep\precious.txt" 'x'
  cmd /c mklink /J "$Data\engine\EBWebView\way-out" "$outside" | Out-Null
  cmd /c mklink /J "$Data\extensions" "$outside" | Out-Null
  cmd /c mklink /J "$Prog\lists\way-out" "$outside" | Out-Null
  cmd /c mklink "$Data\error.txt" "$outside\precious.txt" | Out-Null
  $h = Remover; Press $h 'Remove everything'; Find $h '*removed*' 60 | Out-Null; Shot 'remove-5-links' $h; Press $h 'Close'; Start-Sleep 4
  Check ((Test-Path "$outside\precious.txt") -and (Test-Path "$outside\deep\precious.txt")) 'what lies behind the links is untouched'
  Check (-not (Test-Path "$Data\engine")) 'the engine folder is gone, link and all'
  Remove-Item $outside -Recurse
}

$tests['the data folder itself is a link'] = {
  Install; Browse
  $far = "$env:USERPROFILE\moved-data"; for ($i = 0; ; $i++) { try { Move-Item "$Local\Bebrow" $far; break } catch { if ($i -gt 20) { throw }; Start-Sleep 1 } };  cmd /c mklink /J "$Local\Bebrow" "$far" | Out-Null
  $h = Remover; Press $h 'Remove everything'; Find $h '*removed*' 60 | Out-Null; $n = Names $h; Press $h 'Close'; Start-Sleep 3
  Check (Test-Path "$far\Data\library.db") 'nothing is deleted through the link'
  Check (@($n | Where-Object { $_ -like '*moved-data*' }).Count -gt 0) "the report names the place: $($n -join ' | ')"
  Check (-not (Test-Path "$Local\Bebrow")) 'the link is gone'
  Remove-Item $far -Recurse -Force
}

$tests['personal files in the folders'] = {
  Install; Browse
  Set-Content "$Prog\my notes.txt" 'x'; New-Item -ItemType Directory "$Prog\photos" | Out-Null; Set-Content "$Prog\photos\cat.jpg" 'x'; Set-Content "$Data\diary.txt" 'x'; Set-Content "$Local\Bebrow\letter.txt" 'x'
  New-Item -ItemType Directory "$Local\Bebrow\Profiles\Work\engine\EBWebView" -Force | Out-Null; foreach ($f in 'library.db', 'engine\EBWebView\x', 'poem.txt') { Set-Content "$Local\Bebrow\Profiles\Work\$f" 'x' }
  $h = Remover; Find $h "Not BeBrow's*" | Out-Null; $n = Names $h
  foreach ($f in 'my notes.txt', 'photos', 'diary.txt', 'letter.txt') { Check (@($n | Where-Object { $_ -like "*$f" }).Count -gt 0) "$f is listed" }
  Press $h 'Remove everything'; Find $h '*removed*' 60 | Out-Null; Shot 'remove-6-personal' $h; Press $h 'Close'; Start-Sleep 4
  foreach ($f in "$Prog\my notes.txt", "$Prog\photos\cat.jpg", "$Data\diary.txt", "$Local\Bebrow\letter.txt", "$Local\Bebrow\Profiles\Work\poem.txt") { Check (Test-Path $f) "$f stays" }
  Check (-not (Test-Path "$Local\Bebrow\Profiles\Work\library.db") -and -not (Test-Path "$Local\Bebrow\Profiles\Work\engine")) 'the other profile is gone too'
  Check (-not (Test-Path "$Prog\Bebrow.exe") -and -not (Test-Path "$Prog\Remove BeBrow completely.exe") -and -not (Test-Path "$Data\library.db")) 'and the rest is gone'
}

$tests['a BeBrow that is broken'] = {
  $before = Snapshot; Install; Browse
  Set-Content "$Prog\Bebrow.exe" 'broken'; Set-Content "$Data\library.db" 'broken'; Set-Content "$Data\settings.json" '{'
  $n = RemoveAll; Check ($n -contains 'BeBrow has been removed') ($n -join ' | ')
  $left = Traces $before 'broken'; Check ($left.Count -eq 0) "traces: $($left -join '; ')"
}

$tests['files of version 0.1'] = {
  if (-not $Old) { Say '   (skipped: no 0.1 given)'; return }
  $before = Snapshot
  $home1 = "$env:USERPROFILE\Downloads\bebrow-0.1.0"; Expand-Archive $Old $home1
  $folder = "$home1\Bebrow"
  & python -m venv "$folder\.venv"; & "$folder\.venv\Scripts\python.exe" -m pip install -q -r "$folder\requirements.txt"
  $p = Start-Process "$folder\.venv\Scripts\python.exe" @('-m', 'bebrow', 'https://example.com/') -WorkingDirectory $folder -PassThru
  $end = (Get-Date).AddSeconds(60); while (-not ((Get-Content "$Local\Bebrow\session\session.json" -Raw -ErrorAction SilentlyContinue) -match 'example.com')) { if ((Get-Date) -gt $end) { throw '0.1 did not start' }; Start-Sleep 1 }
  Start-Sleep 6; Get-Process python -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null }; Start-Sleep 5; Get-Process python -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1
  Set-Content "$env:TEMP\bebrow-error.txt" 'an error of 0.1'
  $was = @(Get-ChildItem "$Local\Bebrow" -Recurse -File | ForEach-Object { "$($_.FullName) $($_.Length)" })
  Install; Browse
  Check ((Get-Content "$Data\session\session.json" -Raw) -match 'example.com') 'the tab came along'
  $now = @(Get-ChildItem "$Local\Bebrow" -Recurse -File | Where-Object { $_.FullName -notlike "$Data*" } | ForEach-Object { "$($_.FullName) $($_.Length)" })
  $diff = @(Compare-Object $was $now); Check ($diff.Count -eq 0) "the old files stay as they were. Changed: $(($diff | Select-Object -First 8 | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }) -join '; ')"
  $h = Remover; Find $h 'Also remove this program folder of version 0.1' 20 | Out-Null; Shot 'remove-7-old-found' $h
  Press $h 'Also remove this program folder of version 0.1'; Start-Sleep 1; Shot 'remove-8-old-chosen' $h
  Press $h 'Remove everything'; Find $h '*been removed*' 120 | Out-Null; $n = Names $h; Shot 'remove-9-old-report' $h; Press $h 'Close'; Start-Sleep 4
  Check ($n -contains 'BeBrow has been removed') ($n -join ' | ')
  Check (-not (Test-Path $folder)) "the old program folder is gone. Left: $(Get-ChildItem $folder -Recurse -ErrorAction SilentlyContinue | Select-Object -First 8 -ExpandProperty FullName)"
  if (Test-Path $home1) { Remove-Item $home1 -Recurse }
  $left = Traces $before 'old'; Check ($left.Count -eq 0) "traces: $($left -join '; ')"
}

$tests['an update, found and installed by BeBrow itself'] = {
  if (-not $NewSetup) { Say '   (skipped: no newer installer was given)'; return }
  Install @('/no-desktop'); Remove-Item "$Start\BeBrow.lnk"
  $next = (Get-Item $NewSetup).VersionInfo.ProductVersion; $mine = (Get-Item $Setup).VersionInfo.ProductVersion
  $server = Serve $NewSetup $next
  try {
    Check ((Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion -eq $mine -and $mine -ne $next) "the old version is there first: $mine, then $next"
    Browse; $had = Stock
    Start-Process "$Prog\Bebrow.exe" | Out-Null
    $h = Window 'BebrowWindow'; Find $h 'Update and restart' 100 | Out-Null; Shot 'update-1-ready' $h
    $was = (Get-Process Bebrow)[0].Id
    # Another BeBrow that shows nothing and does not listen must not hold up the update. This one waits for 15 seconds.
    $idle = Start-Process "$Prog\Bebrow.exe" "--after=$PID" -PassThru
    Press $h 'Update and restart'
    $end = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $end) { $p = @(Get-Process Bebrow -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $was, $idle.Id }); if ($p.Count) { break }; Start-Sleep -Milliseconds 300 }
    Check ($p.Count -gt 0) 'BeBrow opens again by itself'; Check $idle.HasExited 'the one without a window was ended'
    $h = Window 'BebrowWindow'; Start-Sleep 5; Shot 'update-2-after' $h
    Check ((Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion -eq $next) "the new version is there: $((Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion)"
    Check (@(Names $h | Where-Object { $_ -like '*Example*' }).Count -gt 0) 'the tabs come back'
    Check (-not (Test-Path "$Start\BeBrow.lnk") -and -not (Test-Path "$Desk\BeBrow.lnk")) 'shortcuts that the person removed stay away'
    Check ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Bebrow').DisplayVersion -eq $next) 'Windows lists the new version'
    Start-Sleep 6; Check (-not (Test-Path "$Data\update\BeBrowSetup.exe")) 'the installer is cleared away'
    & "$Prog\Bebrow.exe" --quit-running; Quit
    Same-Stock $had
    Say "   $mine became $next and kept $had"
    $left = @(Get-ChildItem "$Local\Programs" -Directory | Where-Object { $_.Name -like 'BeBrow*' -and $_.Name -ne 'Bebrow' }); Check ($left.Count -eq 0) "left over: $($left.Name -join ', ')"
    RemoveAll | Out-Null; Check (-not (Test-Path "$Local\Bebrow")) 'all gone'
  } finally { StopServing $server }
}

$tests['the published update'] = {
  $p = Start-Process $Before '/quiet', '/no-open' -Wait -PassThru; Check ($p.ExitCode -eq 0) 'the earlier version installs'; $mine = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion
  Browse; $had = Stock; Start-Process "$Prog\Bebrow.exe" 'bebrow://settings/about' | Out-Null
  $h = Window 'BebrowWindow'; Find $h 'Update and restart' 150 | Out-Null; Shot 'real-1' $h; $was = (Get-Process Bebrow)[0].Id; Press $h 'Update and restart'
  $end = (Get-Date).AddSeconds(90); while ((Get-Date) -lt $end -and -not @(Get-Process Bebrow -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $was }).Count) { Start-Sleep -Milliseconds 300 }
  $h = Window 'BebrowWindow'; Start-Sleep 5; Shot 'real-2' $h; $now = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion; Check ($now -eq '1.1.0') "$mine became $now"; Say "   $mine became $now"
  Check (@(Names $h | Where-Object { $_ -like '*Example*' }).Count -gt 0) 'the tab came back'; Find $h 'Add to the sidebar' 10 | Out-Null
  & "$Prog\Bebrow.exe" --quit-running; Quit; Same-Stock $had; RemoveAll | Out-Null
}

$tests['an update from GitHub'] = {
  if (-not $Online) { Say '   (skipped: no address was given)'; return }
  Install; $mine = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion; Copy-Item $Online "$Prog\update.json"
  Browse; Start-Process "$Prog\Bebrow.exe" 'bebrow://settings/about' | Out-Null
  $h = Window 'BebrowWindow'; Find $h 'Update and restart' 150 | Out-Null; Shot 'update-5-github' $h; $was = (Get-Process Bebrow)[0].Id; Press $h 'Update and restart'
  $end = (Get-Date).AddSeconds(60); while ((Get-Date) -lt $end -and -not @(Get-Process Bebrow -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $was }).Count) { Start-Sleep -Milliseconds 300 }
  $h = Window 'BebrowWindow'; Start-Sleep 4; $now = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion; Check ($now -ne $mine) "$mine became $now"; Say "   $mine became $now"
  & "$Prog\Bebrow.exe" --quit-running; Quit; RemoveAll | Out-Null
}

$tests['an update brings every open profile back'] = {
  if (-not $NewSetup) { Say '   (skipped: no newer installer was given)'; return }
  function Mine { @(Get-CimInstance Win32_Process -Filter "Name='Bebrow.exe'") }
  function WindowOf($id, $seconds = 30) {
    $end = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $end) {
      foreach ($e in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) { try { if ($e.Current.ClassName -eq 'BebrowWindow' -and $e.Current.ProcessId -eq $id) { return [IntPtr]$e.Current.NativeWindowHandle } } catch {} }
      Start-Sleep -Milliseconds 300
    }
    throw "process $id has no window"
  }
  Install; $next = (Get-Item $NewSetup).VersionInfo.ProductVersion; $server = Serve $NewSetup $next
  try {
    Browse
    $one = Start-Process "$Prog\Bebrow.exe" -PassThru; WindowOf $one.Id | Out-Null
    $two = Start-Process "$Prog\Bebrow.exe" '--profile=Work' -PassThru; $h = WindowOf $two.Id
    Find $h 'Update and restart' 100 | Out-Null; Press $h 'Update and restart'
    $d = Window 'BebrowDialog'; Shot 'update-3-profiles' $d; Check (@(Names $d | Where-Object { $_ -like '*First profile*' }).Count -gt 0) "the other profile is named: $((Names $d) -join ' | ')"
    Press $d 'Update and restart'
    $end = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $end) { $now = @(Mine | Where-Object { $_.ProcessId -notin $one.Id, $two.Id }); if ($now.Count -ge 2) { break }; Start-Sleep -Milliseconds 300 }
    Say "   open afterwards: $(($now | ForEach-Object { $_.CommandLine -replace '^.*Bebrow\.exe"?\s*', 'BeBrow ' }) -join ', ')"
    Check ($now.Count -eq 2 -and @($now | Where-Object { $_.CommandLine -match '--profile=Work' }).Count -eq 1) 'both are open again'
    Check ((Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion -eq $next) 'the new version is there'
    foreach ($p in $now) { WindowOf $p.ProcessId | Out-Null }
    & "$Prog\Bebrow.exe" --quit-running; & "$Prog\Bebrow.exe" --profile=Work --quit-running; Quit
    RemoveAll | Out-Null; Check (-not (Test-Path "$Local\Bebrow")) 'all gone'
  } finally { StopServing $server }
}

$tests['an update that is not right'] = {
  if (-not $NewSetup -or -not $Before) { Say '   (skipped: it needs an earlier and a newer installer)'; return }
  Install; $mine = (Get-Item $Setup).VersionInfo.ProductVersion
  function Still { Check ((Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion -eq $mine) "the version stays: $((Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion)" }
  # One letter in the middle of the file is another one than when it was signed.
  $server = Serve $NewSetup (Get-Item $NewSetup).VersionInfo.ProductVersion
  $f = [IO.File]::Open("$env:TEMP\bebrow-release\BeBrowSetup.exe", 'Open', 'ReadWrite'); $f.Position = 5000000; $x = $f.ReadByte(); $f.Position = 5000000; $f.WriteByte($x -bxor 1); $f.Close()
  try {
    Browse -Stay; $h = Window 'BebrowWindow'
    $end = (Get-Date).AddSeconds(100); while ((Get-Date) -lt $end -and -not ((Get-Content "$env:TEMP\bebrow-server.txt" -Raw -ErrorAction SilentlyContinue) -match 'BebrowSetup')) { Start-Sleep 1 }
    Check ((Get-Date) -lt $end) 'BeBrow fetched the file'; Start-Sleep 8
    Check (@(Names $h | Where-Object { $_ -eq 'Update and restart' }).Count -eq 0) 'it is not offered'
    Check (@(Get-ChildItem "$Data\update" -Filter 'BeBrow*').Count -eq 0) 'the file is thrown away'
    & "$Prog\Bebrow.exe" --quit-running; Quit; Still
  } finally { StopServing $server }
  # An installer that is older than what is there. No signed description leads to one, so this is the installer's own care.
  $p = Start-Process $Before "/update", "`"/to=$Prog`"" -PassThru
  $end = (Get-Date).AddSeconds(20); $box = $null
  while ((Get-Date) -lt $end -and -not $box) { $box = [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition) | Where-Object { try { $_.Current.ProcessId -eq $p.Id } catch {} } | Select-Object -First 1; Start-Sleep -Milliseconds 300 }
  Check ($null -ne $box) 'the installer says something'; $h = [IntPtr]$box.Current.NativeWindowHandle; Shot 'update-4-older' $h
  Check (@(Names $h | Where-Object { $_ -like '*this one is older*' }).Count -gt 0) "it says why: $((Names $h) -join ' | ')"
  [U.W]::PostMessageW($h, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; $p.WaitForExit(10000) | Out-Null; Check ($p.ExitCode -eq 4) "it answered $($p.ExitCode)"; Still
  Window 'BebrowWindow' | Out-Null; Start-Sleep 3; & "$Prog\Bebrow.exe" --quit-running; Quit
  RemoveAll | Out-Null
}

$tests['a new version while an AI app holds the connection'] = {
  if (-not $Before) { Say '   (skipped: no earlier installer was given)'; return }
  $p = Start-Process $Before '/quiet', '/no-open' -Wait -PassThru; Check ($p.ExitCode -eq 0) 'the earlier version installs'
  $mine = (Get-Item $Setup).VersionInfo.ProductVersion
  New-Item -ItemType Directory -Force $Data | Out-Null; Set-Content "$Data\settings.json" '{"connect_on": true, "welcomed": true}'
  # The app: it starts Bebrow.exe --mcp once and keeps it, as ChatGPT's desktop app and Cursor do.
  $dir = "$env:TEMP\bebrow-app"; Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $dir | Out-Null
  Set-Content "$dir\app.py" @'
import json, os, subprocess, sys, time
exe, here = sys.argv[1:3]
p = subprocess.Popen([exe, "--mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
n = 0
def ask(method, params):
    global n; n += 1
    p.stdin.write((json.dumps({"jsonrpc": "2.0", "id": n, "method": method, "params": params}) + "\n").encode()); p.stdin.flush()
    return json.loads(p.stdout.readline())
def say(name, text):
    with open(f"{here}/{name}.tmp", "w", encoding="utf-8") as f: f.write(text)
    os.replace(f"{here}/{name}.tmp", f"{here}/{name}")
ask("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "app", "version": "1"}})
for k in (1, 2, 3):
    while not os.path.exists(f"{here}/go{k}"): time.sleep(.2)
    a = ask("tools/call", {"name": "tabs", "arguments": {}})
    say(f"said{k}", ("alive " if p.poll() is None else "ended ") + a["result"]["content"][0]["text"])
p.stdin.close(); p.wait(10)
'@
  function Said($k) { Set-Content "$dir\go$k" ''; $end = (Get-Date).AddSeconds(40); while (-not (Test-Path "$dir\said$k")) { if ((Get-Date) -gt $end) { throw "the app got no answer $k" }; Start-Sleep -Milliseconds 200 }; Get-Content "$dir\said$k" -Raw }
  Start-Process "$Prog\Bebrow.exe" | Out-Null; $w = Window 'BebrowWindow' 30; Start-Sleep 3
  $app = Start-Process python "`"$dir\app.py`"", "`"$Prog\Bebrow.exe`"", "`"$dir`"" -PassThru -WindowStyle Hidden
  Set-Content "$dir\go1" ''; Find $w 'Allow' 20 | Out-Null; Start-Sleep 1; Shot 'app-1-asks' $w; Press $w 'Allow'
  $one = Said 1; Check ($one -match '^alive You have no tabs') "the app is let in: $one"
  # By the window of the installer, with BeBrow open.
  Start-Process $Setup | Out-Null; $h = Window 'BebrowSetup'; Start-Sleep 1; Press $h 'Update'
  Find $h 'BeBrow is open' 20 | Out-Null; Press $h 'Close BeBrow and go on'
  Check (Gone 'BebrowSetup' 60) 'the installer closes'; Window 'BebrowWindow' 60 | Out-Null; Start-Sleep 5
  $now = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion; Check ($now -eq $mine) "the version is now $now"
  $two = Said 2; Check ($two -match '^alive You have no tabs') "the same connection leads to the new version, without a question: $two"
  # Quietly, and BeBrow is closed.
  & "$Prog\Bebrow.exe" --quit-running | Out-Null; Start-Sleep 3
  $clock = [Diagnostics.Stopwatch]::StartNew(); Install; Check ($clock.Elapsed.TotalSeconds -lt 9) "nothing is waited for: $($clock.Elapsed.TotalSeconds) s"
  Start-Process "$Prog\Bebrow.exe" | Out-Null; Window 'BebrowWindow' 30 | Out-Null; Start-Sleep 4
  $three = Said 3; Check ($three -match '^alive You have no tabs') "and once more: $three"
  Check ($app.WaitForExit(15000)) 'the app ends'
  & "$Prog\Bebrow.exe" --quit-running | Out-Null; Quit
  Say "   left aside meanwhile: $(@(Get-ChildItem $Prog -Filter '*.bebrow-old').Name -join ', ')"
  Install; Check (@(Get-ChildItem $Prog -Recurse -Filter '*.bebrow-old').Count -eq 0) 'the next version clears away what lay aside'
}
$tests['over the version before it, with BeBrow open'] = {
  if (-not $Before) { Say '   (skipped: no earlier installer was given)'; return }
  $p = Start-Process $Before '/quiet', '/no-open' -Wait -PassThru; Check ($p.ExitCode -eq 0) 'the earlier version installs'
  $was = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion; $mine = (Get-Item $Setup).VersionInfo.ProductVersion; Check ($was -ne $mine) "two versions: $was and $mine"
  Browse
  $had = Stock
  Start-Process "$Prog\Bebrow.exe" | Out-Null; Window 'BebrowWindow' 30 | Out-Null; Start-Sleep 4
  Start-Process $Setup | Out-Null; $h = Window 'BebrowSetup'; Start-Sleep 1; Press $h 'Update'
  Find $h 'BeBrow is open' 20 | Out-Null; Shot 'over-1-open' $h; Press $h 'Close BeBrow and go on'
  Check (Gone 'BebrowSetup' 60) 'the installer closes'; $w = Window 'BebrowWindow' 60; Start-Sleep 6; Shot 'over-2-after' $w
  $now = (Get-Item "$Prog\Bebrow.exe").VersionInfo.ProductVersion; Check ($now -eq $mine) "the version is now $now"
  Check (@(Names $w | Where-Object { $_ -like '*Example*' }).Count -gt 0) 'the tab came back'
  & "$Prog\Bebrow.exe" --quit-running; Quit
  Same-Stock $had
  # The same program under the same name, once: the entries of the earlier version are written anew, letter by letter.
  foreach ($f in "$Start\BeBrow.lnk", "$Start\Remove BeBrow completely.lnk", "$Desk\BeBrow.lnk", "$Prog\Remove BeBrow completely.exe") {
    $n = @(Get-ChildItem (Split-Path $f) -Filter (Split-Path $f -Leaf)).Name; Check ("$n" -ceq (Split-Path $f -Leaf)) "the name is written the new way: $n"
  }
  $n = @(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object { $_.DisplayName -like '*bebrow*' }).DisplayName; Check ("$n" -ceq 'BeBrow') "Windows lists it once: $n"
  $n = @(Get-ChildItem "$Local\Programs" -Directory -Filter '*bebrow*').Name; Check (@($n).Count -eq 1) "one program folder: $n"
  Say "   $was became $now and kept $had"
  RemoveAll | Out-Null; Check (-not (Test-Path "$Local\Bebrow")) 'all gone'
}

$tests['libraries planted beside the installer'] = {
  # A web page can put files into the download folder. One that is named like a part of Windows must not get into the installer.
  $d = "$env:TEMP\bebrow planted"; New-Item -ItemType Directory $d | Out-Null; Copy-Item $Setup "$d\BeBrowSetup.exe"
  foreach ($f in 'bcrypt', 'crypt32', 'ncrypt', 'iphlpapi', 'dwrite', 'd2d1', 'dwmapi', 'uxtheme', 'winhttp', 'version', 'cryptbase', 'windowscodecs', 'propsys', 'profapi', 'wldp') { Copy-Item "$env:WINDIR\System32\$f.dll" $d }
  $p = Start-Process "$d\BeBrowSetup.exe" -PassThru; $h = Window 'BebrowSetup'; Start-Sleep 1
  $from = @($p.Modules | Where-Object { $_.FileName -like "$d*" } | ForEach-Object ModuleName)
  Press $h 'Cancel'; $p.WaitForExit(5000) | Out-Null; Start-Sleep 1; Remove-Item $d -Recurse -Force
  Check ("$from" -eq 'BeBrowSetup.exe') "loaded from the installer's folder: $from"
}

$tests['by keyboard alone'] = {
  function Key($k) { [Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 350 }
  function Focused { [Windows.Automation.AutomationElement]::FocusedElement.Current.Name }
  $p = Start-Process $Setup -PassThru; $h = Window 'BebrowSetup'; Start-Sleep 1; Front $h
  Key '{ESC}'; Check ($p.WaitForExit(5000)) 'Escape closes the installer'; Check (-not (Test-Path $Prog)) 'and nothing was installed'
  Start-Process $Setup | Out-Null; $h = Window 'BebrowSetup'; Start-Sleep 1; Front $h
  Check ((Focused) -eq 'Install') "the installer starts at '$(Focused)'"
  $way = @(1..12 | ForEach-Object { Key '{TAB}'; Focused }); Say "   Tab leads to: $(($way | Select-Object -Unique) -join ', ')"
  Check ($way -contains 'Cancel' -and $way -contains 'Shortcut on the desktop') 'Tab reaches every choice'
  while ((Focused) -ne 'Install') { Key '{TAB}' }
  Key '{ENTER}'; $w = Window 'BebrowWindow' 60; Start-Sleep 4; & "$Prog\Bebrow.exe" --quit-running; Quit
  $h = Remover; Find $h 'Remove everything' | Out-Null; Front $h; Say "   the remover starts at '$(Focused)'"
  Key '{ENTER}'; Start-Sleep 2; Check (Test-Path "$Prog\Bebrow.exe") 'Enter alone removes nothing'
  if ([U.W]::FindWindowW('BebrowRemover', [IntPtr]::Zero) -ne [IntPtr]::Zero) { Key '{ESC}'; Start-Sleep 1 }
  $h = Remover; Find $h 'Remove everything' | Out-Null; Front $h
  $n = 0; while ((Focused) -ne 'Remove everything' -and $n++ -lt 40) { Key '{TAB}' }; Check ($n -lt 40) 'Tab reaches the button'
  Key ' '; Find $h '*been removed*' 60 | Out-Null; Key '{ENTER}'; Start-Sleep 4
  Check (-not (Test-Path $Prog) -and -not (Test-Path "$Local\Bebrow")) 'everything is gone'
}

$tests['a full disk'] = {
  # BeBrow's data on a small disk of its own. When that is full, BeBrow says so, still closes, still starts, and loses nothing.
  $vhd = "$env:TEMP\small-disk.vhdx"
  "create vdisk file=""$vhd"" maximum=400 type=expandable`nselect vdisk file=""$vhd""`nattach vdisk`ncreate partition primary`nformat fs=ntfs quick`nassign letter=Q" | diskpart | Out-Null
  if (-not (Test-Path Q:\)) { Say '   (skipped: no small disk could be made)'; return }
  function Fill { 1..6 | ForEach-Object { $free = (Get-PSDrive Q).Free; if ($free -ge 4096) { fsutil file createnew "Q:\full-$(New-Guid).bin" ($free - ($free % 4096)) | Out-Null } }; Say "   left on the disk: $((Get-PSDrive Q).Free) bytes" }
  function Go($url) { Start-Process "$Prog\Bebrow.exe" @('--data-dir', 'Q:\Bebrow', $url) }
  Install
  try {
    Go 'https://example.com/'; $h = Window 'BebrowWindow'; Start-Sleep 8
    Fill; Go 'https://example.org/'; Start-Sleep 5
    # Room can turn up on a full disk: Windows keeps very small files inside its own tables, and the engine deletes some of its files
    # now and then. Then all is saved, and there is nothing to say. So each round has to end in one or the other, and one with the message.
    $t = Get-Content Q:\Bebrow\session\session.json -Raw; Say "   the list of tabs has $($t.Length) letters, example.org in it: $($t -match 'example.org'), said: $(@(Names $h | Where-Object { $_ -like '*cannot save*' }).Count)"
    $said = $false
    foreach ($round in 1..8) {
      Fill; Go ("https://example.org/?$round" + ('long' * 800)); $end = (Get-Date).AddSeconds(25); $kept = $false
      while ((Get-Date) -lt $end -and -not $said -and -not $kept) {
        Start-Sleep -Milliseconds 500; $said = @(Names $h | Where-Object { $_ -like '*cannot save your tabs*' }).Count -gt 0
        $kept = (Get-Content Q:\Bebrow\session\session.json -Raw) -match "\?${round}long"
      }
      Say "   round ${round}: message $said, saved $kept"
      Check ($said -or $kept) 'tabs that cannot be saved are mentioned'
      if ($said) { break }
    }
    Check $said 'a full disk is mentioned'; Shot 'full-disk' $h
    Remove-Item Q:\full*.bin; Press $h 'Try again'; Start-Sleep 2
    Check ((Get-Content Q:\Bebrow\session\session.json -Raw) -match "\?${round}long") 'what waited is written once there is room'
    Check (@(Names $h | Where-Object { $_ -like '*cannot save*' }).Count -eq 0) 'the message goes away'
    Fill; Go 'https://example.net/'; Start-Sleep 4
    $clock = [Diagnostics.Stopwatch]::StartNew(); [U.W]::PostMessageW($h, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Quit; Say ("   closed on a full disk in {0:F1} s" -f $clock.Elapsed.TotalSeconds)
    Go 'https://example.com/'; $h = Window 'BebrowWindow'; Start-Sleep 6; Shot 'full-disk-start' $h
    Check (-not (Test-Path Q:\Bebrow\library.damaged)) 'the history was not taken for damaged'
    Remove-Item Q:\full*.bin; Start-Sleep 24
    [U.W]::PostMessageW($h, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Quit
    if (Test-Path Q:\Bebrow\error.txt) { Copy-Item Q:\Bebrow\error.txt "$Out\full-disk-errors.txt" }
  } finally {
    Get-Process Bebrow -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2
    "select vdisk file=""$vhd""`ndetach vdisk" | diskpart | Out-Null; Remove-Item $vhd -ErrorAction SilentlyContinue; RemoveAll | Out-Null
  }
}

$tests['the runtime is missing'] = {
  # Take the WebView2 Runtime away, then see whether the installer fetches it from Microsoft and installs it without administrator rights.
  $r = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft\EdgeWebView\Application\*\Installer\setup.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
  if (-not $r) { Say '   (skipped: no runtime to take away)'; return }
  Install
  Start-Process $r.FullName '--uninstall --msedgewebview --system-level --force-uninstall' -Wait
  Start-Process "$Prog\Bebrow.exe" 'https://example.com/'; $h = Window 'BebrowWindow'; Find $h '*needs the WebView2 Runtime*' 20 | Out-Null; Shot 'no-runtime' $h
  [U.W]::PostMessageW($h, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; Quit
  Start-Process $Setup | Out-Null; $h = Window 'BebrowSetup'; Start-Sleep 1; Shot 'setup-4-no-runtime' $h
  Check (@(Names $h | Where-Object { $_ -like '*WebView2 Runtime*' }).Count -gt 0) 'the installer says that the runtime is missing'
  Press $h 'Install'; Start-Sleep 3; try { Shot 'setup-5-runtime' $h } catch {}
  $w = Window 'BebrowWindow' 180; Start-Sleep 8; Shot 'setup-6-with-runtime' $w
  & "$Prog\Bebrow.exe" --quit-running; Quit; RemoveAll | Out-Null
}

$failed = 0
foreach ($name in $tests.Keys) {
  if ($Only.Count -and -not ($Only | Where-Object { $name -like "*$_*" })) { continue }
  $clock = [Diagnostics.Stopwatch]::StartNew()
  try { & $tests[$name]; Say ("{0,-60} {1,5:F1} s  ok" -f $name, $clock.Elapsed.TotalSeconds) }
  catch {
    $failed++; Say ("{0,-60} {1,5:F1} s  FAIL  {2}" -f $name, $clock.Elapsed.TotalSeconds, $_); 
    try { Shot ("fail-" + ($name -replace '\W+', '-')) } catch {}
    foreach ($w in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
      try { if ($w.Current.ClassName -notin 'Progman', 'Shell_TrayWnd', 'CASCADIA_HOSTING_WINDOW_CLASS', 'Windows.UI.Core.CoreWindow') { Say "     window $($w.Current.ClassName) '$($w.Current.Name)': $((Names ([IntPtr]$w.Current.NativeWindowHandle) | Select-Object -First 25) -join ' | ')" } } catch {}
    }
  }
  CleanUp
}
Say "$failed failed"
exit $failed
