# test.ps1 - the release readiness tests, run before release.ps1.
# Works in Windows PowerShell 5.1 and PowerShell 7.
#
#   .\test.ps1
#
# Window tests show real windows and DisposableVm tests belong to a Hyper-V guest, so both stay out
# of this host run. They run on a test machine.

Set-Location -Path $PSScriptRoot

function Fail([string]$Message) {
    Write-Host ""
    Write-Host "RED: $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# These files never need the tests again. Anything a test reads must stay out of this list.
$docs = '^shell-landing/(?!(help\.html|shortcuts\.generated\.js)$)|^docs/|^(README|CONTRIBUTING|TRANSLATING)\.md$'
. (Join-Path $PSScriptRoot 'build\docs-only-tests.ps1')
$pass = Start-TestPass $PSScriptRoot $docs
if ($pass.Kept) { exit 0 }

# WPF FontCache requires WINDIR even for isolated resource tests.
if (-not $env:WINDIR) { $env:WINDIR = $env:SYSTEMROOT }

Step "Building KillerShell (Release)"
dotnet build (Join-Path $PSScriptRoot 'KillerShell.csproj') -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Fail 'Release build failed - fix it before releasing' }

Step "Running the host-safe Release tests"
dotnet test (Join-Path $PSScriptRoot 'KillerShell.Tests\KillerShell.Tests.csproj') -c Release --nologo -v quiet --filter 'Category!=Window&Category!=DisposableVm'
if ($LASTEXITCODE -ne 0) { Fail 'Release tests failed - fix them before releasing' }

Step "Checking the release and Chocolatey automation"
foreach ($check in 'Test-ReleaseAudit', 'Test-ReleaseGit', 'Test-ReleaseSafety', 'Test-ChocolateySubmission', 'Test-ChocolateyValidation') {
    try { & (Join-Path $PSScriptRoot "KillerShell.Tests\Automation\$check.ps1") }
    catch { Fail "$check failed - fix it before releasing: $($_.Exception.Message)" }
}

Save-TestPass $pass
Write-Host ""
Write-Host "GREEN: release.ps1 is clear to run." -ForegroundColor Green
exit 0
