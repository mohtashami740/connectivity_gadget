# TEMPORARY diagnosis of the hanging winget install.
param([string]$Case)
function Dump {
  Get-CimInstance Win32_Process | Where-Object { $_.Name -match 'Connectivity|setup|\.tmp|winget|smartscreen|consent|AppInstaller|1\.13' } | ForEach-Object { "PROC $($_.ProcessId) <- $($_.ParentProcessId) $($_.Name) :: $($_.CommandLine)" }
  Get-Process | Where-Object MainWindowTitle | ForEach-Object { "WINDOW [$($_.ProcessName)] $($_.MainWindowTitle)" }
  Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
  $root = [Windows.Automation.AutomationElement]::RootElement
  foreach ($w in $root.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
    "UIA top: '$($w.Current.Name)' class=$($w.Current.ClassName) pid=$($w.Current.ProcessId)"
    if ($w.Current.ClassName -match '32770|SmartScreen|Shell_Dialog|TWizard|TApp|NUIDialog') {
      foreach ($c in $w.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { "    $($c.Current.ControlType.ProgrammaticName): $($c.Current.Name)" }
    }
  }
}
$url = 'https://github.com/mohtashami740/connectivity_gadget/releases/download/v1.13.0/ConnectivityGadget-v1.13.0-win-x64-setup.exe'
$exe = "$env:LOCALAPPDATA\Programs\Connectivity Gadget\ConnectivityGadget.exe"
if ($Case -eq 'winget') {
  winget settings --enable LocalManifestFiles | Out-Null
  $p = Start-Process winget -ArgumentList 'install --manifest installer\winget-test --accept-package-agreements --accept-source-agreements --disable-interactivity --verbose-logs' -PassThru -RedirectStandardOutput out.txt
  $wait = 75
} else {
  Invoke-WebRequest $url -OutFile setup.exe
  if ($Case -eq 'marked') { Set-Content setup.exe -Stream Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3`r`nHostUrl=$url" }
  $p = Start-Process (Resolve-Path setup.exe) -ArgumentList '/SP- /SILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
  $wait = 25
}
$null = $p.Handle
if ($p.WaitForExit($wait * 1000)) { "RESULT $Case finished, exit code $($p.ExitCode)" } else { "RESULT $Case HANGS"; Dump }
"exe installed: $(Test-Path $exe)"
if ($Case -eq 'winget') {
  Get-ChildItem "$env:LOCALAPPDATA\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalState\DiagOutputDir\*.log" | Sort-Object LastWriteTime | Select-Object -Last 1 | Get-Content | Select-String 'Installer|motw|Zone|args|ShellExecute|Security' | Select-Object -Last 40
}
exit 0
