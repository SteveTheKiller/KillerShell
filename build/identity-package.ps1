# identity-package.ps1 - packs and signs KillerShell's sparse identity package.
#
# Package\AppxManifest.xml becomes obj\identity\KillerShell.Identity.msix, which the csproj embeds in
# the exe and Services\PackageIdentity.cs registers for each user. Windows only accepts the package
# when it is signed by the certificate its manifest's Publisher names, so release.ps1 runs this with
# the same signing arguments it uses for the exe. -CertArgs may name a test certificate for a lab run.
# Compatible with Windows PowerShell 5.1 and PowerShell 7.
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$SignTool,
    [Parameter(Mandatory)][string[]]$CertArgs,
    [string]$Timestamp = 'http://timestamp.digicert.com',
    [string]$ProjectDir = (Split-Path $PSScriptRoot -Parent)
)
$ErrorActionPreference = 'Stop'

$out = Join-Path $ProjectDir 'obj\identity'
$stage = Join-Path $out 'stage'
$msix = Join-Path $out 'KillerShell.Identity.msix'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'Assets') | Out-Null

# The manifest, with the app's version in the four parts a package needs.
$parts = ($Version -split '\.') + @('0', '0', '0')
$packageVersion = ($parts[0..3]) -join '.'
$manifest = Get-Content (Join-Path $ProjectDir 'Package\AppxManifest.xml') -Raw -Encoding UTF8
[IO.File]::WriteAllText((Join-Path $stage 'AppxManifest.xml'), $manifest.Replace('$VERSION$', $packageVersion), (New-Object Text.UTF8Encoding($false)))

# The logos a manifest must name, drawn from the app's own icon so the repo holds no copies.
Add-Type -AssemblyName System.Drawing
$source = [Drawing.Image]::FromFile((Join-Path $ProjectDir 'Resources\app-icon-master.png'))
try {
    foreach ($logo in @(@{ Name = 'StoreLogo.png'; Size = 50 }, @{ Name = 'Square150x150Logo.png'; Size = 150 }, @{ Name = 'Square44x44Logo.png'; Size = 44 })) {
        $bitmap = New-Object Drawing.Bitmap $logo.Size, $logo.Size
        $draw = [Drawing.Graphics]::FromImage($bitmap)
        $draw.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $draw.DrawImage($source, 0, 0, $logo.Size, $logo.Size)
        $draw.Dispose()
        $bitmap.Save((Join-Path $stage "Assets\$($logo.Name)"), [Drawing.Imaging.ImageFormat]::Png)
        $bitmap.Dispose()
    }
} finally { $source.Dispose() }

$makeappx = Join-Path (Split-Path $SignTool -Parent) 'makeappx.exe'
if (-not (Test-Path $makeappx)) {
    $makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
                Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $makeappx) { throw 'makeappx.exe not found. Install the Windows SDK.' }

& $makeappx pack /o /nv /d $stage /p $msix
if ($LASTEXITCODE -ne 0) { throw "makeappx failed (exit $LASTEXITCODE)" }

$timestampArgs = if ($Timestamp) { @('/tr', $Timestamp, '/td', 'sha256') } else { @() }
& $SignTool sign /fd sha256 @timestampArgs @CertArgs $msix
if ($LASTEXITCODE -ne 0) { throw "Signing the identity package failed (exit $LASTEXITCODE)" }

Remove-Item $stage -Recurse -Force
Write-Host "Identity package: $msix ($packageVersion)"
