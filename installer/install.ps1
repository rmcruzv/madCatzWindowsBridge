# MadCatzBridge installer / instalador
# Prepares Windows for the Mad Catz Xbox One Force Feedback Racing Wheel (USB 0738:4503):
#   0. .NET 8 Desktop Runtime (if missing)
#   1. vJoy 2.1.9.1 (virtual joystick with force feedback)
#   2. vJoy device 1 configured (axes X/Y/Z/Rz, 16 buttons, FFB)
#   3. WinUSB driver for the wheel (with Zadig)
#   4. MadCatzBridge in Program Files, Start menu shortcuts and start with Windows
# Texts are shown in Spanish when Windows' UI language is Spanish, English otherwise.

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest is much faster without a progress bar

# --- Elevate to administrator ---
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Start-Process powershell.exe -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    exit
}

$Es = (Get-UICulture).TwoLetterISOLanguageName -eq 'es'
function T($es, $en) { if ($Es) { $es } else { $en } }

# USB identity of the wheel (keep in sync with src/Gip/WheelIds.cs)
$WheelVid   = '0738'
$WheelPid   = '4503'
$DotnetUrl  ='https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe'
$VJoyUrl    = 'https://github.com/jshafer817/vJoy/releases/download/v2.1.9.1/vJoySetup.exe'
$ZadigUrl   = 'https://github.com/pbatard/libwdi/releases/download/v1.5.1/zadig-2.9.exe'
$VJoyDir    = Join-Path $env:ProgramFiles 'vJoy\x64'
$VJoyConfig = Join-Path $VJoyDir 'vJoyConfig.exe'
$AppDir     = Join-Path $env:ProgramFiles 'MadCatzBridge'
$AppExe     = Join-Path $AppDir 'MadCatzBridge.exe'
$Src        = $PSScriptRoot
$Tmp        = Join-Path $env:TEMP 'MadCatzBridge-setup'
New-Item -ItemType Directory -Force $Tmp | Out-Null

function Step($n, $text) { Write-Host ""; Write-Host "[$n/4] $text" -ForegroundColor Cyan }
function Ok($text)   { Write-Host "  OK  $text" -ForegroundColor Green }
function Info($text) { Write-Host "      $text" }
function Warn($text) { Write-Host "  !!  $text" -ForegroundColor Yellow }
function Fail($text) {
    Write-Host ""; Write-Host "  ERROR: $text" -ForegroundColor Red
    Read-Host (T 'Presiona Enter para salir' 'Press Enter to exit') | Out-Null
    exit 1
}
function Ask($question, $default = $null) {
    $y = T 'S' 'Y'
    $hint = if ($default -eq $true) { "[$y/n]" } elseif ($default -eq $false) { "[$($y.ToLower())/N]" } else { "[$y/N]" }
    while ($true) {
        $a = (Read-Host "$question $hint").Trim().ToUpper()
        if ($a -eq '' -and $null -ne $default) { return $default }
        if ($a -in 'S', 'SI', 'SÍ', 'Y', 'YES') { return $true }
        if ($a -in 'N', 'NO') { return $false }
    }
}
function Download($url, $file) {
    $path = Join-Path $Tmp $file
    Info ((T 'Descargando ' 'Downloading ') + $url)
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $url -OutFile $path -UseBasicParsing
    return $path
}
function Get-Wheel { Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -like "USB\VID_$WheelVid&PID_$WheelPid\*" } | Select-Object -First 1 }
# Name Zadig lists the device under (the USB product string), falling back to the Windows name
function Get-WheelName($dev) {
    $n = (Get-PnpDeviceProperty -InstanceId $dev.InstanceId -KeyName 'DEVPKEY_Device_BusReportedDeviceDesc' -ErrorAction SilentlyContinue).Data
    if (-not $n) { $n = $dev.FriendlyName }
    if (-not $n) { $n = "USB $WheelVid`:$WheelPid" }
    $n
}
function Get-ServiceOf($dev) { (Get-PnpDeviceProperty -InstanceId $dev.InstanceId -KeyName 'DEVPKEY_Device_Service' -ErrorAction SilentlyContinue).Data }

Write-Host "=============================================" -ForegroundColor Cyan
Write-Host ("  MadCatzBridge - " + (T 'instalador' 'installer')) -ForegroundColor Cyan
Write-Host ("  " + (T 'Volante Mad Catz Xbox One FFB -> PC (vJoy)' 'Mad Catz Xbox One FFB wheel -> PC (vJoy)')) -ForegroundColor Cyan
Write-Host "=============================================" -ForegroundColor Cyan

if (-not (Test-Path (Join-Path $Src 'MadCatzBridge.exe'))) {
    Fail (T 'No encuentro MadCatzBridge.exe junto a este instalador. Descomprime todo el ZIP antes de ejecutarlo.' `
            'MadCatzBridge.exe not found next to this installer. Extract the whole ZIP before running it.')
}

# Close a running previous version (it holds vJoy and the wheel)
# Its safety guard (--guard) is left alive: it zeroes the wheel's force and then exits by itself.
Get-CimInstance Win32_Process -Filter "Name='MadCatzBridge.exe'" | Where-Object { $_.CommandLine -notmatch '--guard' } | ForEach-Object {
    Info ((T 'Cerrando MadCatzBridge en ejecución' 'Closing running MadCatzBridge') + " (PID $($_.ProcessId))")
    Stop-Process -Id $_.ProcessId -Force
}
Get-Process MadCatzBridge -ErrorAction SilentlyContinue | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
Get-Process MadCatzBridge -ErrorAction SilentlyContinue | Stop-Process -Force

# ---------------------------------------------------------------- 0. .NET 8 Desktop Runtime
$fx = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App'
$hasNet8 = [bool](Get-ChildItem $fx -Directory -Filter '8.*' -ErrorAction SilentlyContinue)
if (-not $hasNet8) {
    Write-Host ''
    Info (T 'Se necesita .NET 8 Desktop Runtime (Microsoft). Instalando...' '.NET 8 Desktop Runtime (Microsoft) is required. Installing...')
    $rt = Download $DotnetUrl 'windowsdesktop-runtime-8-x64.exe'
    $p = Start-Process $rt -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
    if ($p.ExitCode -notin 0, 3010, 1641) {
        Fail ((T "No se pudo instalar .NET 8 Desktop Runtime (código $($p.ExitCode)). Descárgalo de " `
                 "Could not install .NET 8 Desktop Runtime (code $($p.ExitCode)). Download it from ") + $DotnetUrl)
    }
    Ok (T '.NET 8 Desktop Runtime instalado.' '.NET 8 Desktop Runtime installed.')
}

# ---------------------------------------------------------------- 1. vJoy
Step 1 'vJoy'
# vJoyConfig.exe existing is not enough: the kernel driver can be missing or disabled
# (e.g. removed by a Windows update) while the program files remain.
function Test-VJoyDriver {
    if (-not (Test-Path $VJoyConfig)) { return $false }
    $out = (& $VJoyConfig -t 1 2>&1 | Out-String)
    return ($out -notmatch 'driver is not installed or disabled')
}
function Install-VJoy {
    Info (T 'Se instalará vJoy 2.1.9.1 (github.com/jshafer817/vJoy).' 'vJoy 2.1.9.1 will be installed (github.com/jshafer817/vJoy).')
    Info (T 'Windows puede preguntar si confías en el software de "Shaul Eizikovich": responde Instalar.' 'Windows may ask whether to trust software from "Shaul Eizikovich": answer Install.')
    $setup = Download $VJoyUrl 'vJoySetup.exe'
    $p = Start-Process $setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
    Start-Sleep -Seconds 2
    return $p
}
$memIntegrity = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' -ErrorAction SilentlyContinue).Enabled -eq 1
$driverHelp = (T 'Causas habituales: Windows quitó el driver, hace falta reiniciar, o "Integridad de memoria" (Seguridad de Windows > Seguridad del dispositivo > Aislamiento del núcleo) lo bloquea. Reinicia el PC y ejecuta este instalador otra vez.' `
                 'Common causes: Windows removed the driver, a restart is pending, or "Memory integrity" (Windows Security > Device security > Core isolation) blocks it. Restart the PC and run this installer again.')
if ($memIntegrity) { $driverHelp += ' ' + (T '(Integridad de memoria está ACTIVADA en este PC.)' '(Memory integrity is ON on this PC.)') }

if (Test-VJoyDriver) {
    Ok (T 'vJoy ya está instalado y su driver funciona.' 'vJoy is already installed and its driver works.')
} else {
    if (Test-Path $VJoyConfig) {
        Warn (T 'vJoy está instalado pero su driver no está activo (falta o está deshabilitado). Se reinstalará.' 'vJoy is installed but its driver is not active (missing or disabled). It will be reinstalled.')
        $unins = Join-Path $env:ProgramFiles 'vJoy\unins000.exe'
        if (Test-Path $unins) {
            Info (T 'Desinstalando la copia dañada de vJoy...' 'Uninstalling the damaged vJoy copy...')
            Start-Process $unins -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait | Out-Null
            Start-Sleep -Seconds 2
        }
    } else {
        Info (T 'vJoy no está instalado.' 'vJoy is not installed.')
    }
    $p = Install-VJoy
    if (-not (Test-Path $VJoyConfig)) {
        Fail ((T "La instalación de vJoy no terminó (código $($p.ExitCode)). Instálalo manualmente desde $VJoyUrl y vuelve a ejecutar este instalador. " `
                 "The vJoy installation did not finish (code $($p.ExitCode)). Install it manually from $VJoyUrl and run this installer again. ") + $driverHelp)
    }
    if (-not (Test-VJoyDriver)) {
        Fail ((T 'vJoy se instaló pero su driver sigue sin activarse. ' 'vJoy installed but its driver still does not activate. ') + $driverHelp)
    }
    Ok (T 'vJoy instalado y driver activo.' 'vJoy installed and driver active.')
}

# ---------------------------------------------------------------- 2. Configure vJoy
Step 2 (T 'Configurar el dispositivo vJoy 1' 'Configure vJoy device 1')
$cfg = (& $VJoyConfig -t 1 | Out-String)
$axes = if ($cfg -match 'Axes:\s*(.*)') { $Matches[1].Trim() -split '\s+' } else { @() }
$buttons = if ($cfg -match 'Buttons:\s*(\d+)') { [int]$Matches[1] } else { 0 }
$ffbLine = if ($cfg -match 'FFB Effects:\s*(.*)') { $Matches[1].Trim() } else { '' }
$exists = $cfg -match 'Device:\s*1' -and $buttons -gt 0
$good = ('X' -in $axes) -and ('Y' -in $axes) -and ('Z' -in $axes) -and ('Rz' -in $axes) -and $buttons -ge 13 -and ($ffbLine -match 'All Effects|Const')
$current = (T 'ejes' 'axes') + ": $($axes -join ' '), " + (T 'botones' 'buttons') + ": $buttons, FFB: $ffbLine"

if ($good) {
    Ok ((T 'vJoy 1 ya está listo' 'vJoy 1 is already set up') + " ($current).")
} else {
    # Our earlier setup lacked only the Rz axis: update it without asking.
    $upgrade = ('X' -in $axes) -and ('Y' -in $axes) -and ('Z' -in $axes) -and $buttons -eq 16 -and ($ffbLine -match 'All Effects')
    if ($exists -and -not $upgrade) {
        Warn ((T 'vJoy 1 ya existe con otra configuración' 'vJoy 1 already exists with a different configuration') + " ($current).")
        if (-not (Ask (T '¿Reemplazarla por la que necesita el volante (X/Y/Z/Rz, 16 botones, FFB)?' 'Replace it with the one the wheel needs (X/Y/Z/Rz, 16 buttons, FFB)?'))) {
            Fail (T 'Configura vJoy 1 a mano con vJoyConf: ejes X, Y, Z, Rz; 16 botones; Enable Effects.' 'Configure vJoy 1 manually with vJoyConf: axes X, Y, Z, Rz; 16 buttons; Enable Effects.')
        }
    }
    & $VJoyConfig 1 -f -a x y z rz -b 16 -e all | Out-Null
    $cfg = (& $VJoyConfig -t 1 | Out-String)
    if ($cfg -notmatch 'FFB Effects:\s*(All Effects|.*Const)') { Fail ((T 'No se pudo configurar vJoy:' 'Could not configure vJoy:') + "`n$cfg`n" + $driverHelp) }
    Ok (T 'vJoy 1 configurado: ejes X (volante), Y (acelerador), Z (freno), Rz, 16 botones, force feedback.' 'vJoy 1 configured: axes X (steering), Y (throttle), Z (brake), Rz, 16 buttons, force feedback.')
}

# ---------------------------------------------------------------- 3. WinUSB driver
Step 3 (T 'Driver WinUSB del volante' 'WinUSB driver for the wheel')
$wheel = Get-Wheel
while (-not $wheel) {
    Warn (T 'No veo el volante. Conéctalo por USB (y a la corriente si lo usas con fuente).' 'Wheel not found. Plug it in via USB (and into power if you use its power supply).')
    $r = Read-Host (T '      Presiona Enter cuando esté conectado (o escribe O para omitir este paso)' '      Press Enter once it is plugged in (or type S to skip this step)')
    if ($r.Trim().ToUpper() -eq (T 'O' 'S')) { break }
    $wheel = Get-Wheel
}
if ($wheel) {
    $svc = Get-ServiceOf $wheel
    if ($svc -eq 'WinUSB') {
        Ok (T 'El volante ya usa el driver WinUSB.' 'The wheel already uses the WinUSB driver.')
    } else {
        $wheelName = Get-WheelName $wheel
        Info (T "El volante usa ahora el driver '$svc' de Windows, que no lo expone a los juegos." "The wheel currently uses Windows' '$svc' driver, which does not expose it to games.")
        Info (T 'Se abrirá Zadig (github.com/pbatard/libwdi) para cambiarlo a WinUSB. En Zadig:' 'Zadig (github.com/pbatard/libwdi) will open to switch it to WinUSB. In Zadig:')
        Write-Host ''
        Write-Host (T '        1. Menú Options -> marca "List All Devices".' '        1. Options menu -> check "List All Devices".') -ForegroundColor White
        Write-Host (T "        2. En la lista elige: $wheelName" "        2. In the list pick: $wheelName") -ForegroundColor White
        Write-Host (T "           (comprueba que debajo de la lista el USB ID sea $WheelVid $WheelPid; si hay varias entradas con ese nombre, elige la que tenga ese ID)." "           (check that the USB ID shown below the list is $WheelVid $WheelPid; if several entries share that name, pick the one with that ID).") -ForegroundColor Gray
        Write-Host (T '        3. A la derecha de la flecha verde elige "WinUSB".' '        3. To the right of the green arrow choose "WinUSB".') -ForegroundColor White
        Write-Host (T '        4. Pulsa "Replace Driver" (o "Install Driver") y espera a que termine.' '        4. Click "Replace Driver" (or "Install Driver") and wait for it to finish.') -ForegroundColor White
        Write-Host (T '        5. Cierra Zadig.' '        5. Close Zadig.') -ForegroundColor White
        Write-Host ''
        Write-Host (T '      Cuidado: no cambies el driver de ningún otro dispositivo.' '      Careful: do not change the driver of any other device.') -ForegroundColor Yellow
        Read-Host (T '      Presiona Enter para abrir Zadig' '      Press Enter to open Zadig') | Out-Null
        $zadig = Download $ZadigUrl 'zadig.exe'
        Start-Process $zadig -Wait
        Start-Sleep -Seconds 2
        $wheel = Get-Wheel
        $svc = if ($wheel) { Get-ServiceOf $wheel } else { $null }
        if ($svc -eq 'WinUSB') { Ok (T 'Driver WinUSB instalado.' 'WinUSB driver installed.') }
        else { Warn (T "El volante sigue con el driver '$svc'. Puedes repetir este instalador para intentarlo de nuevo." "The wheel still uses the '$svc' driver. You can run this installer again to retry.") }
    }
} else {
    Warn (T 'Paso omitido: ejecuta el instalador otra vez con el volante conectado.' 'Step skipped: run the installer again with the wheel plugged in.')
}

# ---------------------------------------------------------------- 4. MadCatzBridge
Step 4 (T 'Instalar MadCatzBridge' 'Install MadCatzBridge')
New-Item -ItemType Directory -Force $AppDir | Out-Null
foreach ($f in 'MadCatzBridge.exe', 'uninstall.ps1', 'uninstall.cmd', 'README.md', 'README.es.md', 'LICENSE', 'CHANGELOG.md', 'docs') {
    $from = Join-Path $Src $f
    if (Test-Path $from) { Copy-Item $from $AppDir -Recurse -Force }
}
Get-ChildItem $AppDir -Recurse -File | Unblock-File
Ok ((T 'Copiado en ' 'Copied to ') + $AppDir)

$shell = New-Object -ComObject WScript.Shell
$startMenu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
Remove-Item (Join-Path $startMenu 'MadCatzBridge*.lnk') -ErrorAction SilentlyContinue
$lnk = $shell.CreateShortcut((Join-Path $startMenu 'MadCatzBridge.lnk'))
$lnk.TargetPath = $AppExe; $lnk.WorkingDirectory = $AppDir; $lnk.Description = 'Mad Catz wheel -> vJoy'; $lnk.Save()
$lnk = $shell.CreateShortcut((Join-Path $startMenu ((T 'MadCatzBridge (diagnóstico)' 'MadCatzBridge (diagnostics)') + '.lnk')))
$lnk.TargetPath = $AppExe; $lnk.Arguments = '--console --verbose'; $lnk.WorkingDirectory = $AppDir; $lnk.Save()
Ok (T 'Accesos directos creados en el menú Inicio.' 'Start menu shortcuts created.')

# Uninstall entry (shows in Settings > Apps)
$un = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MadCatzBridge'
New-Item -Force $un | Out-Null
$ver = (Get-Item $AppExe).VersionInfo.ProductVersion -replace '\+.*$', ''
Set-ItemProperty $un -Name DisplayName -Value (T 'MadCatzBridge (volante Mad Catz Xbox One)' 'MadCatzBridge (Mad Catz Xbox One wheel)')
Set-ItemProperty $un -Name DisplayVersion -Value $ver
Set-ItemProperty $un -Name Publisher -Value 'MadCatzBridge'
Set-ItemProperty $un -Name DisplayIcon -Value $AppExe
Set-ItemProperty $un -Name InstallLocation -Value $AppDir
Set-ItemProperty $un -Name UninstallString -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$AppDir\uninstall.ps1`""
Set-ItemProperty $un -Name NoModify -Value 1 -Type DWord
Set-ItemProperty $un -Name NoRepair -Value 1 -Type DWord

Write-Host ''
Info (T 'Recomendado: iniciar con Windows. La app queda junto al reloj, gasta casi nada' 'Recommended: start with Windows. The app sits next to the clock, uses almost nothing')
Info (T 'y toma el volante en cuanto lo conectas (sin abrir nada antes de jugar).' 'and picks up the wheel as soon as you plug it in (nothing to open before playing).')
if (Ask (T '¿Iniciar MadCatzBridge automáticamente con Windows?' 'Start MadCatzBridge automatically with Windows?') $true) {
    Start-Process $AppExe -ArgumentList '--autostart', 'on' -Wait
    Ok (T 'Se iniciará con Windows. Puedes cambiarlo en la ventana de configuración.' 'It will start with Windows. You can change this in the settings window.')
} else {
    Start-Process $AppExe -ArgumentList '--autostart', 'off' -Wait
    Info (T 'No se iniciará con Windows. Ábrelo desde el menú Inicio > MadCatzBridge antes de jugar.' 'It will not start with Windows. Open it from Start menu > MadCatzBridge before playing.')
}

# Open the app as a normal user (not as administrator)
Start-Process explorer.exe -ArgumentList "`"$AppExe`""

Write-Host ''
Write-Host '=============================================' -ForegroundColor Green
Write-Host (T '  Listo.' '  Done.') -ForegroundColor Green
Write-Host '=============================================' -ForegroundColor Green
Write-Host (T '  - Busca el icono del volante junto al reloj (verde = conectado).' '  - Look for the wheel icon next to the clock (green = connected).')
Write-Host (T '    Clic: configuración (fuerza, pedales, invertir y más).' '    Click: settings (force, pedals, invert and more).')
Write-Host (T '  - En el juego elige "Mad Catz Racing Wheel" (o "vJoy Device") y asigna:' '  - In game choose "Mad Catz Racing Wheel" (or "vJoy Device") and assign:')
Write-Host (T '    volante = eje X, acelerador = eje Y, freno = eje Z.' '    steering = X axis, throttle = Y axis, brake = Z axis.')
Write-Host ''
Read-Host (T 'Presiona Enter para cerrar' 'Press Enter to close') | Out-Null
