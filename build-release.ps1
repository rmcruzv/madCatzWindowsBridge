# Builds dist\MadCatzBridge-vX.Y.Z.zip (ready to share) and dist\MadCatzBridge-vX.Y.Z-source.zip.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { $env:Path = "C:\Program Files\dotnet;" + $env:Path }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = 1

$pub = Join-Path $root 'dist\publish'
$stage = Join-Path $env:TEMP "MadCatzBridge-stage-$PID"   # temporary: never run from here
Remove-Item $pub, $stage -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish (Join-Path $root 'src\MadCatzBridge\MadCatzBridge.csproj') -c Release -o $pub
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item (Join-Path $pub 'MadCatzBridge.exe') $stage
Copy-Item (Join-Path $root 'installer\*.cmd') $stage
foreach ($f in 'README.md', 'README.es.md', 'LICENSE', 'CHANGELOG.md') {
    if (Test-Path (Join-Path $root $f)) { Copy-Item (Join-Path $root $f) $stage }
}
# The READMEs link to the FAQ
New-Item -ItemType Directory -Force (Join-Path $stage 'docs') | Out-Null
Copy-Item (Join-Path $root 'docs\FAQ*.md') (Join-Path $stage 'docs')

# PowerShell 5.1 reads .ps1 files without a BOM as ANSI: save them as UTF-8 with BOM to keep accents.
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
foreach ($f in Get-ChildItem (Join-Path $root 'installer\*.ps1')) {
    [IO.File]::WriteAllText((Join-Path $stage $f.Name), [IO.File]::ReadAllText($f.FullName), $utf8Bom)
}

$ver = (Get-Item (Join-Path $stage 'MadCatzBridge.exe')).VersionInfo.ProductVersion -replace '\+.*$', ''
$zip = Join-Path $root "dist\MadCatzBridge-v$ver.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Remove-Item $stage -Recurse -Force

# Source ZIP: everything except build output, captures and third-party binaries (same as .gitignore)
$srcStage = Join-Path $env:TEMP "MadCatzBridge-src-$PID\MadCatzBridge-src"
$skip = '\\(bin|obj|dist|scratch-build|captures|\.vs|\.git)(\\|$)|\.user$|GameInputRedist\.dll$'
Get-ChildItem $root -Recurse -File -Force | Where-Object { $_.FullName.Substring($root.Length) -notmatch $skip } | ForEach-Object {
    $dest = Join-Path $srcStage $_.FullName.Substring($root.Length + 1)
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Copy-Item $_.FullName $dest
}
$srcZip = Join-Path $root "dist\MadCatzBridge-v$ver-source.zip"
Remove-Item $srcZip -ErrorAction SilentlyContinue
Compress-Archive -Path $srcStage -DestinationPath $srcZip
Remove-Item (Split-Path $srcStage) -Recurse -Force

# Extracted copy to test the installer on this PC
$test = Join-Path $root 'dist\instalador'
# Never half-delete it while the app is running from there.
$busy = Get-Process MadCatzBridge -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$test\*" }
if (-not $busy) { Remove-Item $test -Recurse -Force -ErrorAction SilentlyContinue }
if (-not (Test-Path $test)) { Expand-Archive $zip $test } else { Write-Host "Warning: $test is in use; not updated." -ForegroundColor Yellow }
Write-Host "Done: $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"
Write-Host "      $srcZip ($([math]::Round((Get-Item $srcZip).Length / 1KB)) KB)"
