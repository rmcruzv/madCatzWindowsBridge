# MadCatzBridge uninstaller / desinstalador
$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    exit
}

$Es = (Get-UICulture).TwoLetterISOLanguageName -eq 'es'
function T($es, $en) { if ($Es) { $es } else { $en } }
function Ask($question) {
    $y = T 'S' 'Y'
    while ($true) {
        $a = (Read-Host "$question [$y/N]").Trim().ToUpper()
        if ($a -in 'S', 'SI', 'SÍ', 'Y', 'YES') { return $true }
        if ($a -in 'N', 'NO', '') { return $false }
    }
}

$AppDir = Join-Path $env:ProgramFiles 'MadCatzBridge'
# USB identity of the wheel (keep in sync with src/Gip/WheelIds.cs)
$WheelVid = '0738'
$WheelPid = '4503'
Write-Host (T 'Desinstalando MadCatzBridge...' 'Uninstalling MadCatzBridge...') -ForegroundColor Cyan

# The safety guard (--guard) is left alive so it can zero the wheel's force; it exits by itself.
Get-CimInstance Win32_Process -Filter "Name='MadCatzBridge.exe'" | Where-Object { $_.CommandLine -notmatch '--guard' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Get-Process MadCatzBridge -ErrorAction SilentlyContinue | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
Get-Process MadCatzBridge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name MadCatzBridge -ErrorAction SilentlyContinue
# Give the vJoy device its original name back (the app renames it for games)
$oem = 'HKCU:\System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1234&PID_BEAD'
if ((Get-ItemProperty $oem -Name OEMName -ErrorAction SilentlyContinue).OEMName -eq 'Mad Catz Racing Wheel') {
    Set-ItemProperty $oem -Name OEMName -Value 'vJoy Device'
}
$startMenu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
Remove-Item (Join-Path $startMenu 'MadCatzBridge*.lnk') -ErrorAction SilentlyContinue
Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MadCatzBridge' -Recurse -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA 'MadCatzBridge') -Recurse -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:LOCALAPPDATA 'MadCatzBridge') -Recurse -ErrorAction SilentlyContinue
Write-Host (T '  OK  Programa, accesos directos e inicio automático eliminados.' '  OK  Program, shortcuts and autostart removed.') -ForegroundColor Green

# Give the wheel back to the Microsoft driver (remove the WinUSB package installed by Zadig)
$wheel = Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -like "USB\VID_$WheelVid&PID_$WheelPid\*" } | Select-Object -First 1
if ($wheel) {
    $svc = (Get-PnpDeviceProperty -InstanceId $wheel.InstanceId -KeyName 'DEVPKEY_Device_Service' -ErrorAction SilentlyContinue).Data
    $inf = (Get-PnpDeviceProperty -InstanceId $wheel.InstanceId -KeyName 'DEVPKEY_Device_DriverInfPath' -ErrorAction SilentlyContinue).Data
    if ($svc -eq 'WinUSB' -and $inf -like 'oem*.inf') {
        if (Ask (T "¿Devolver el volante al driver original de Windows? (quita el driver WinUSB $inf)" "Give the wheel back to the original Windows driver? (removes the WinUSB driver $inf)")) {
            pnputil /remove-device "$($wheel.InstanceId)" | Out-Null
            pnputil /delete-driver $inf /uninstall /force | Out-Null
            pnputil /scan-devices | Out-Null
            Write-Host (T '  OK  Driver WinUSB quitado. Desconecta y vuelve a conectar el volante.' '  OK  WinUSB driver removed. Unplug the wheel and plug it back in.') -ForegroundColor Green
        }
    }
}

Write-Host ''
Write-Host (T 'vJoy no se desinstala porque otros programas pueden usarlo.' 'vJoy is not uninstalled because other programs may use it.')
Write-Host (T 'Si no lo necesitas, quítalo desde Configuración > Aplicaciones > vJoy.' 'If you do not need it, remove it from Settings > Apps > vJoy.')

# The program folder is removed last (this script may live inside it)
Set-Location $env:TEMP
Remove-Item $AppDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
Read-Host (T 'Listo. Presiona Enter para cerrar' 'Done. Press Enter to close') | Out-Null
