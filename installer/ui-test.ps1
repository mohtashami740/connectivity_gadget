# TEMPORARY: drives the real app and prints screenshots into the log.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class M {
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
}
'@
[M]::SetProcessDPIAware() | Out-Null
$AE = [Windows.Automation.AutomationElement]; $all = [Windows.Automation.Condition]::TrueCondition
function Assert($c, $t) { if (-not $c) { throw "FAILED: $t" }; Write-Host "ok: $t" }
function Win($pattern) { for ($i=0;$i -lt 20;$i++) { foreach ($w in $AE::RootElement.FindAll('Children',$all)) { if ($w.Current.Name -match $pattern) { return $w }; if ($w.Current.Name -match '^(Connectivity Gadget|Settings)$') { foreach ($c in $w.FindAll('Children',$all)) { if ($c.Current.ClassName -match 'Window|32770|HwndWrapper' -and $c.Current.Name -match $pattern) { return $c } } } }; Start-Sleep -Milliseconds 300 } }
function El($w, $name) { $w.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($AE::NameProperty, $name))) }
function Texts($w) { @($w.FindAll('Descendants',$all) | Where-Object { $_.Current.ClassName -eq 'TextBlock' } | ForEach-Object { $_.Current.Name }) }
function Click($e, [switch]$right) { $r=$e.Current.BoundingRectangle; [M]::SetCursorPos([int]($r.X+$r.Width/2),[int]($r.Y+$r.Height/2))|Out-Null; Start-Sleep -Milliseconds 200; if($right){$d=8;$u=16}else{$d=2;$u=4}; [M]::mouse_event($d,0,0,0,[UIntPtr]::Zero); [M]::mouse_event($u,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 900 }
function Press($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700 }
function Shot($w, $name) {
  [M]::SetCursorPos(5,5)|Out-Null; Start-Sleep -Milliseconds 600
  $r=$w.Current.BoundingRectangle; $b=New-Object Drawing.Bitmap([int]$r.Width,[int]$r.Height); $g=[Drawing.Graphics]::FromImage($b)
  $g.CopyFromScreen([int]$r.X,[int]$r.Y,0,0,$b.Size); $m=New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png)
  $s=[Convert]::ToBase64String($m.ToArray()); for($i=0;$i -lt $s.Length;$i+=3000){ Write-Host "PNG:$($name):$($s.Substring($i,[Math]::Min(3000,$s.Length-$i)))" }
}
$cfg = "$env:APPDATA\ConnectivityGadget\settings.json"; $exe = (Resolve-Path publish\ConnectivityGadget.exe).Path
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -ItemType Directory -Force (Split-Path $cfg) | Out-Null
function StartGadget([bool]$top) {
  @{ WindowLeft=60; WindowTop=60; WindowWidth=340; Topmost=$top; ShowIntervalCountdown=$true; TargetList=@(
    @{Address='127.0.0.1';Alias='Router';Mode='ping';IntervalSeconds=1;WindowSize=10;TimeoutMs=200;ClickAction=''},
    @{Address='https://github.com';Alias='GitHub';Mode='url';IntervalSeconds=2;WindowSize=10;TimeoutMs=3000;ClickAction=''},
    @{Address='192.0.2.1';Alias='Old server';Mode='ping';IntervalSeconds=1;WindowSize=10;TimeoutMs=200;ClickAction=''}) } | ConvertTo-Json -Depth 5 | Set-Content $cfg
  $script:p = Start-Process $exe -PassThru; Start-Sleep 7
}
Write-Host "Screen: $([Windows.Forms.Screen]::PrimaryScreen.Bounds)"
StartGadget $true
$g = Win '^Connectivity Gadget$'; Assert $g 'gadget window'
Click (El $g 'GitHub') -right
$s = Win '^Summary - GitHub$'; Assert $s 'right-click shows the summary'
$t = Texts $s; Write-Host ($t -join ' | ')
Shot $s 'summary'
Click (El $g 'Old server') -right
$s = Win '^Summary - Old server$'; Assert $s 'same window switches to another target'
$t = Texts $s; Write-Host ($t -join ' | '); Assert ($t -contains '100.0 %') 'unreachable target has 100 % loss'
Press (El $s 'Reset'); $t = Texts $s; Write-Host ($t -join ' | '); Assert ($t -match '^00:00:00:0[0-2]$') 'reset restarts the elapsed time'
Shot $g 'gadget'
Press (El $s 'Close'); Start-Sleep 1
Click (El $g ([string][char]0x2699))
$w = Win '^Settings$'; Assert $w 'settings window'; Shot $w 'settings'
$c = El $w 'Start with Windows'; $tp = [Windows.Automation.TogglePattern]::Pattern
Assert ($c.GetCurrentPattern($tp).Current.ToggleState -eq 'Off') 'start with Windows is off'
$c.GetCurrentPattern($tp).Toggle(); Start-Sleep 1
if ($c.GetCurrentPattern($tp).Current.ToggleState -ne 'On' -or -not (Get-ItemProperty $run).ConnectivityGadget) { Click $c }
Assert ((Get-ItemProperty $run).ConnectivityGadget -eq "`"$exe`"") 'start with Windows writes the registry value'
Assert ($c.GetCurrentPattern($tp).Current.ToggleState -eq 'On') 'checkbox stays on'
Click $c; Assert (-not (Get-ItemProperty $run).ConnectivityGadget) 'turning it off removes the value'
Press (El $w 'Show settings file'); Start-Sleep 4
$n = Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -match 'settings\.json' }; $n | ForEach-Object { Write-Host "EDITOR $($_.Name) :: $($_.CommandLine)" }
Assert $n 'settings file opened in an editor'
$n | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Stop-Process $p -Force; Start-Sleep 1
Write-Host '--- desktop mode'
(New-Object -ComObject Shell.Application).MinimizeAll(); Start-Sleep 1
StartGadget $false
$g = Win '^Connectivity Gadget$'
if (-not $g) { $g = $AE::RootElement.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($AE::NameProperty,'Connectivity Gadget'))) }
Assert $g 'gadget window (desktop mode)'
Click (El $g 'Router') -right
Assert (Win '^Summary - Router$') 'right-click works in desktop mode'
Stop-Process $p -Force
