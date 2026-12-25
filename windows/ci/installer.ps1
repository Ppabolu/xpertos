# Installs the MSI for this user, starts the app, updates it while it runs, then uninstalls.
# The update is a second build with a higher version: dotnet build installer -c Release -p:AppVersion=0.8.99 -p:OutputPath=bin/update/ -p:IntermediateOutputPath=obj/update/
# Proves: no administrator prompt, the app stays up, an update replaces a running app, nothing is left behind.
param([string]$Msi = "installer/bin/Release/OsmoDive-Setup-x64.msi", [string]$Update = "installer/bin/update/OsmoDive-Setup-x64.msi", [string]$Logs = "out/installer-test")
$ErrorActionPreference = "Stop"
$Msi = (Resolve-Path $Msi).Path
$Update = (Resolve-Path $Update).Path
New-Item -ItemType Directory -Force $Logs | Out-Null
$Logs = (Resolve-Path $Logs).Path
$dir = Join-Path $env:LOCALAPPDATA "Programs\OsmoDive"
$exe = Join-Path $dir "OsmoDive.exe"
$link = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\OsmoDive.lnk"
if (Test-Path $dir) { throw "OsmoDive is already installed here. This test would remove it." }
if (Get-Process OsmoDive -ErrorAction SilentlyContinue) { throw "OsmoDive is running. Quit it first." }

function Invoke-Msi($what, $file, $name) {
  $time = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process msiexec.exe -ArgumentList "$what `"$file`" /qn /norestart /l*v `"$Logs\$name.log`"" -PassThru -Wait
  if ($p.ExitCode -ne 0) { throw "$name failed with code $($p.ExitCode). See $Logs\$name.log" }
  "PASS $name ($([int]$time.Elapsed.TotalSeconds) s)"
}
function Start-App {
  $p = Start-Process $exe -PassThru
  if ($p.WaitForExit(10000)) { throw "OsmoDive exited during start (code $($p.ExitCode))" }
  $p
}

try {
  $installed = $Msi
  Invoke-Msi "/i" $Msi "install"
  if (-not (Test-Path $exe)) { throw "No app at $exe" }
  if (-not (Test-Path $link)) { throw "No Start menu shortcut at $link" }
  $app = Start-App
  "PASS start (still running after 10 s)"
  Invoke-Msi "/i" $Update "update-while-running"
  $installed = $Update
  if (-not $app.WaitForExit(15000)) { throw "The old app still runs after the update" }
  # Windows closed the app for the update and opens it again when it can.
  Start-Sleep -Seconds 5
  if (Get-Process OsmoDive -ErrorAction SilentlyContinue) { "PASS the app came back by itself after the update" }
  else { Start-App | Out-Null; "PASS start after the update" }
}
finally {
  # None ran when this script began, so any from this folder is ours.
  Get-Process OsmoDive -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | ForEach-Object { Stop-Process -Id $_.Id -Force; $_.WaitForExit() }
  if (Test-Path $dir) { Invoke-Msi "/x" $installed "uninstall" }
}
if (Test-Path $dir) { throw "Uninstall left files in $dir" }
if (Test-Path $link) { throw "Uninstall left the Start menu shortcut" }
"PASS nothing left behind"
