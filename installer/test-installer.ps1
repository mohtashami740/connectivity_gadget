# Installs, upgrades and uninstalls the built setup program silently, the way
# winget does. Used by .github/workflows/build.yml. It ends any running gadget
# and uninstalls it, so do not run it on a PC where you use the gadget.
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'

$dir       = Join-Path $env:LOCALAPPDATA 'Programs\Connectivity Gadget'
$exe       = Join-Path $dir 'ConnectivityGadget.exe'
$shortcut  = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Connectivity Gadget.lnk'
$uninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7B0C1C52-6E0B-4B7E-9C55-3D0A3F4E8A21}_is1'
$runKey    = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Assert($condition, $text) {
    if (-not $condition) { throw "FAILED: $text" }
    Write-Host "ok: $text"
}
function WaitFor([scriptblock]$condition) {
    for ($i = 0; $i -lt 60; $i++) { if (& $condition) { return $true }; Start-Sleep -Milliseconds 500 }
    return $false
}
# Not "Start-Process -Wait": that also waits for the gadget started by setup.
function RunSilent($file, $extra = @()) {
    $p = Start-Process $file -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') + $extra) -PassThru
    $null = $p.Handle   # keeps ExitCode available
    if (-not $p.WaitForExit(120000)) { $p.Kill(); throw "FAILED: $file did not finish" }
    Assert ($p.ExitCode -eq 0) "$(Split-Path $file -Leaf) exit code $($p.ExitCode)"
}
function Gadget { Get-Process ConnectivityGadget -ErrorAction SilentlyContinue }
function StartupValue { (Get-ItemProperty $runKey -ErrorAction SilentlyContinue).ConnectivityGadget }

Write-Host '--- Install'
RunSilent $Setup
Assert (Test-Path $exe) 'program installed'
Assert (Test-Path $shortcut) 'Start menu shortcut created'
Assert ((Get-ItemProperty $uninstKey).DisplayVersion -eq $Version) "registered as version $Version"
Assert (-not (StartupValue)) 'start at sign-in is off by default'
Assert (-not (Gadget)) 'not started by a silent first install'

Write-Host '--- Upgrade while running'
$old = Start-Process $exe -PassThru
Start-Sleep -Seconds 8
Assert (-not $old.HasExited) 'gadget runs'
Assert ($old.MainModule.FileName -eq $exe) 'gadget runs from the install folder'
RunSilent $Setup @('/TASKS=startup')
Assert ($old.HasExited) 'old gadget closed'
Assert (WaitFor { Gadget }) 'gadget started again'
Start-Sleep -Seconds 5
Assert (@(Gadget).Count -eq 1) 'exactly one gadget runs'
Assert (StartupValue) 'start at sign-in enabled by the task'

Write-Host '--- Start at sign-in changed in the app'
Remove-ItemProperty $runKey ConnectivityGadget
RunSilent $Setup
Assert (-not (StartupValue)) 'upgrade keeps it off'
Set-ItemProperty $runKey ConnectivityGadget "`"$exe`""
RunSilent $Setup
Assert (StartupValue) 'upgrade keeps it on'
Assert (WaitFor { Gadget }) 'gadget runs again'
Start-Sleep -Seconds 5

Write-Host '--- Uninstall while running'
RunSilent (Join-Path $dir 'unins000.exe')
Assert (WaitFor { -not (Test-Path $dir) }) 'install folder removed'
Assert (-not (Gadget)) 'gadget closed'
Assert (-not (Test-Path $shortcut)) 'shortcut removed'
Assert (-not (Test-Path $uninstKey)) 'uninstall entry removed'
Assert (-not (StartupValue)) 'start at sign-in removed'
Assert (Test-Path (Join-Path $env:APPDATA 'ConnectivityGadget\settings.json')) 'settings kept'
