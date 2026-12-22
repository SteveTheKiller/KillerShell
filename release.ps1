# release.ps1 - KillerShell release workflow
# Builds, signs (Certum via SimplySign, family convention), refreshes the landing page,
# tags, and publishes a GitHub release.
# Compatible with Windows PowerShell 5.1 and PowerShell 7.
#
# Usage:
#   .\release.ps1              # full release for the version in the csproj
#   .\release.ps1 -DryRun      # everything except the site push, tag push and gh release
#   .\release.ps1 -SkipSign -DryRun # local test build only
#   .\release.ps1 -Choco       # show Chocolatey workflow status and retry guidance
#
# winget is NOT submitted from here. Like KillerScan, this repo has
# .github/workflows/winget-release.yml, which fires on "release: published" and runs komac
# itself - so adding a komac call here would double-submit. Do not add one.
#
# The site is NOT deployed from here. killershell.net is a manual Cloudflare Pages drop, so
# this script rewrites shell-landing/ with the real release facts and commits it; you drag the
# folder over when you are ready. Committing before the tag is what makes the tag match what
# the site claims.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing cert (40 hex chars). Preferred over CertName.
    [string]$CertThumbprint = "",
    # Fallback: CN match in the Windows cert store, as in the other Killer release scripts.
    [string]$CertName = "Open Source Developer Stephen Riley",
    [switch]$SkipSign,
    [switch]$Choco,
    [string]$ChocoApiKey = $env:CHOCO_API_KEY
)

$ErrorActionPreference = 'Stop'

function Fail([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

if ($SkipSign -and -not $DryRun) {
    Fail 'SkipSign requires DryRun. Unsigned builds cannot be published.'
}
Set-Location -Path $PSScriptRoot

function Assert-PublishableArtifact {
    if ($SkipSign -or $DryRun) { Fail 'Local-only builds cannot be published.' }
    $signature = Get-AuthenticodeSignature -LiteralPath $exe
    if ($signature.Status -ne 'Valid') { Fail 'The final executable does not have a valid trusted signature.' }
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $exeHash) {
        Fail 'The final executable changed after its release checksum was recorded.'
    }
}

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# Resolve the repo's default branch instead of hardcoding it, so the same script works across
# the Killer family. origin/HEAD is the best hint but it can go stale - it keeps naming a
# branch that was renamed away - so a candidate is only accepted if it still exists on the
# remote. Order: whatever origin/HEAD claims, then main, then master.
function Get-DefaultBranch {
    $remoteHeads = @(git ls-remote --heads origin 2>$null) |
        ForEach-Object { ($_ -split '\s+')[-1] -replace '^refs/heads/', '' }
    if (-not $remoteHeads) { return $null }

    $candidates = @()
    $originHead = git symbolic-ref --quiet refs/remotes/origin/HEAD 2>$null
    if ($originHead) { $candidates += (($originHead -replace '^refs/remotes/origin/', '').Trim()) }
    foreach ($c in @('main', 'master')) { if ($candidates -notcontains $c) { $candidates += $c } }

    foreach ($c in $candidates) {
        if ($c -and $remoteHeads -contains $c) { return $c }
    }
    return $null
}

# --- 1. Read version from the csproj (single source of truth) ---
Step "Reading version from KillerShell.csproj"
$csproj = Get-Content -Path 'KillerShell.csproj' -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') {
    Fail 'No <Version>x.y.z</Version> found in KillerShell.csproj'
}
$Version = $Matches[1]
$Tag = "v$Version"
Write-Host "Version: $Version (tag $Tag)"

# --- 2. Preflight: clean tree, on the default branch, up to date, tag free ---
Step "Preflight checks"
$defaultBranch = Get-DefaultBranch
if (-not $defaultBranch) { Fail 'Could not determine the default branch from origin' }
Write-Host "Default branch: $defaultBranch"

$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($branch -ne $defaultBranch) { Fail "On branch '$branch', expected $defaultBranch" }

$dirty = git status --porcelain
if ($dirty) { Fail "Working tree is not clean. Commit or stash first:`n$($dirty -join "`n")" }

git fetch origin $defaultBranch --quiet
if ($LASTEXITCODE -ne 0) { Fail 'Could not fetch the default branch from origin.' }
$local = (git rev-parse HEAD).Trim()
$remote = (git rev-parse "origin/$defaultBranch").Trim()
if ($local -ne $remote) { Fail "Local $defaultBranch and origin/$defaultBranch differ. Push or pull first." }

$existing = git tag --list $Tag
if ($existing) { Fail "Tag $Tag already exists" }

$remoteTag = git ls-remote --tags origin $Tag
if ($remoteTag) { Fail "Tag $Tag already exists on origin" }

# CHANGELOG must have a dated section for this version
$changelog = Get-Content -Path 'CHANGELOG.md' -Raw
if ($changelog -match [regex]::Escape("## [$Version] - Unreleased")) {
    Fail "CHANGELOG.md section [$Version] is still marked Unreleased"
}
if ($changelog -notmatch [regex]::Escape("## [$Version]")) {
    Fail "CHANGELOG.md has no [$Version] section"
}

# The About card shows <ReleaseDate> next to the version so users can tell how old their
# build is. It is a hand-edited csproj field, so it silently goes stale unless something
# checks it - that something is here. It must equal the date on this version's CHANGELOG
# section, which is the date the release actually goes out.
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') {
    Fail 'No <ReleaseDate>yyyy-MM-dd</ReleaseDate> found in KillerShell.csproj'
}
$csprojReleaseDate = $Matches[1]
if ($changelog -notmatch ('## \[' + [regex]::Escape($Version) + '\] - ([0-9]{4}-[0-9]{2}-[0-9]{2})')) {
    Fail "CHANGELOG.md section [$Version] has no yyyy-MM-dd date"
}
$changelogDate = $Matches[1]
if ($csprojReleaseDate -ne $changelogDate) {
    Fail "csproj <ReleaseDate> is $csprojReleaseDate but CHANGELOG [$Version] is dated $changelogDate. Bump the csproj."
}
Write-Host "Release date: $csprojReleaseDate"

Write-Host 'Preflight OK'

# The Microsoft Store listing installs the versioned installer the Cloudflare Worker serves from
# the GitHub release. Check the Store credentials and that no submission is in progress now, so a
# problem stops the release before anything is built or published.
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8LHMMMD8KJ3K'; PackageUrl = "https://killershell.net/store/$Version/KillerShell.exe" }
& $storeScript @storeArgs -PreflightOnly

# Signing SHA256SUMS.txt needs the package key in WSL and its saved passphrase. Check both now, so a problem stops the
# release before anything is built. This only looks for the entry's name and never reads the passphrase.
if (-not $SkipSign) {
    if (-not (cmdkey /list | Select-String -SimpleMatch 'KillerTools.PackageSigningPassphrase')) {
        Fail 'KillerTools.PackageSigningPassphrase is not in Credential Manager, so SHA256SUMS.txt cannot be signed.'
    }
    $packageSecret = & wsl.exe --exec gpg --batch --list-secret-keys --with-colons 4E56189FB92F45E209477D2434EB09426BAF83A0 | Out-String
    if ($LASTEXITCODE -ne 0 -or $packageSecret -notmatch '4E56189FB92F45E209477D2434EB09426BAF83A0') {
        Fail 'WSL has no package signing key, so SHA256SUMS.txt cannot be signed.'
    }
}

# --- 3. Vulnerable package scan (required at every release) ---
Step "Scanning for vulnerable packages"
dotnet restore | Out-Null
if ($LASTEXITCODE -ne 0) { Fail 'Package restore failed. Release audit is incomplete.' }
$scan = dotnet list KillerShell.csproj package --vulnerable --include-transitive --format json --output-version 1 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { Write-Host $scan; Fail 'Package vulnerability audit failed. Resolve the audit error before releasing.' }
try { $audit = $scan | ConvertFrom-Json -ErrorAction Stop }
catch { Write-Host $scan; Fail 'Package vulnerability audit did not return valid JSON.' }
if ($audit.version -ne 1 -or $audit.parameters -notmatch '(?:^|\s)--vulnerable(?:\s|$)' -or
    $audit.parameters -notmatch '(?:^|\s)--include-transitive(?:\s|$)' -or
    @($audit.sources | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }).Count -eq 0 -or @($audit.projects).Count -ne 1 -or
    [IO.Path]::GetFileName([string]$audit.projects[0].path) -ne 'KillerShell.csproj') {
    Fail 'Package vulnerability audit is incomplete or covers the wrong project.'
}
if (@($audit.PSObject.Properties.Name | Where-Object { $_ -notin @('version', 'parameters', 'sources', 'projects') }).Count -or
    @($audit.projects[0].PSObject.Properties.Name | Where-Object { $_ -notin @('path', 'frameworks') }).Count) {
    Fail 'Package vulnerability audit contains diagnostics or unsupported data. Review it before releasing.'
}
foreach ($framework in $audit.projects[0].frameworks) {
    foreach ($package in (@($framework.topLevelPackages) + @($framework.transitivePackages))) {
        if ($null -ne $package) { Fail 'Vulnerable packages found. Resolve before releasing.' }
    }
}

# The test suite is not run here. The app is tested before a release is started, and the
# window tests (Category=Window) must never run from a script on the desktop.

# --- 3c. Translation gate ---
# Every localization must contain the complete English key set. Matching placeholders are
# required because a translated string can load successfully and still fail at runtime when
# string.Format receives a value the translation discarded or renumbered.
Step "Checking translations"
function Read-StringMap([string]$Path) {
    # -Encoding UTF8 is load-bearing. The locale files are BOM-less UTF-8, and a bare Get-Content
    # picks the ANSI codepage on PS 5.1 but UTF-8 on PS 7, so the same gate saw 13,015 Bengali
    # characters on one shell and zero on the other. Keys and {0} placeholders are ASCII either
    # way, which is why this never failed a release - but nothing that reads a VALUE can be
    # trusted until the read agrees on both shells.
    [xml]$document = Get-Content -Path $Path -Raw -Encoding UTF8
    $map = @{}
    foreach ($node in $document.ResourceDictionary.ChildNodes) {
        if ($node.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }
        $key = $node.GetAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
        if ($key) { $map[$key] = [string]$node.InnerText }
    }
    return $map
}

$englishStrings = Read-StringMap (Join-Path $PSScriptRoot 'Strings\en-US.xaml')
if ($englishStrings.Count -eq 0) { Fail 'English translation file contains no resource keys' }
foreach ($localeFile in Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml') {
    if ($localeFile.Name -eq 'en-US.xaml') { continue }
    $localized = Read-StringMap $localeFile.FullName
    $missing = @($englishStrings.Keys | Where-Object { -not $localized.ContainsKey($_) })
    $extra = @($localized.Keys | Where-Object { -not $englishStrings.ContainsKey($_) })
    $empty = @($localized.Keys | Where-Object { [string]::IsNullOrWhiteSpace($localized[$_]) })
    $placeholderMismatch = @()
    foreach ($key in $englishStrings.Keys) {
        if (-not $localized.ContainsKey($key)) { continue }
        $englishPlaceholders = @([regex]::Matches($englishStrings[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        $localizedPlaceholders = @([regex]::Matches($localized[$key], '\{\d+(?::[^}]*)?\}') |
            ForEach-Object Value | Sort-Object)
        if ([string]::Join('|', $englishPlaceholders) -ne
            [string]::Join('|', $localizedPlaceholders)) {
            $placeholderMismatch += $key
        }
    }
    if ($missing.Count -or $extra.Count -or $empty.Count -or $placeholderMismatch.Count) {
        Fail "$($localeFile.Name) is incomplete: missing=$($missing.Count), extra=$($extra.Count), empty=$($empty.Count), placeholder mismatches=$($placeholderMismatch.Count)"
    }
}
Write-Host "Translations OK: $($englishStrings.Count) keys across $((Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml').Count) languages"

# --- 3c. Punctuation gate ---
# No en or em dashes anywhere, translated content included - the house style wins over
# per-language convention. Runs with NO exclusions, matching KillerNotes. At release time the
# clean-tree check guarantees every candidate file is tracked, so git grep covers everything.
Step "Checking punctuation"
$dashMatches = @(git grep -n -I -P '[\x{2013}\x{2014}]' -- . 2>$null)
$dashGrepExit = $LASTEXITCODE
if ($dashGrepExit -notin 0, 1) { Fail "Punctuation scan failed with exit code $dashGrepExit" }
if ($dashMatches.Count -gt 0) {
    Fail "Text contains an en or em dash:`n$($dashMatches -join "`n")"
}
Write-Host 'Punctuation OK'

# --- 4a. Package identity (Package\AppxManifest.xml, build\identity-package.ps1) ---
# Packed and signed BEFORE the build, because the exe carries it inside. It must be signed by the
# same certificate as the exe, the one its manifest's Publisher names, or Windows refuses it. An
# unsigned build carries none, so the app simply runs without an identity.
$identityDir = Join-Path $PSScriptRoot 'obj\identity'
if (Test-Path $identityDir) { Remove-Item $identityDir -Recurse -Force }
if (-not $SkipSign) {
    Step "Packing and signing the identity package"
    if (-not (Get-Process -Name 'SimplySignDesktop' -ErrorAction SilentlyContinue)) {
        Write-Warning 'SimplySign Desktop does not appear to be running.'
        Write-Host 'Start it and wait for Connected, then press Enter to continue (Ctrl+C aborts).'
        $null = Read-Host
    }
    $identitySignTool = (Get-Command signtool -ErrorAction SilentlyContinue).Source
    if (-not $identitySignTool) {
        $identitySignTool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
                            Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $identitySignTool) { Fail 'signtool.exe not found. Install the Windows SDK.' }
    $identityCert = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }
    & (Join-Path $PSScriptRoot 'build\identity-package.ps1') -Version $Version -SignTool $identitySignTool -CertArgs $identityCert
    if (-not $?) { Fail 'The identity package could not be packed or signed.' }
    & $identitySignTool verify /pa (Join-Path $identityDir 'KillerShell.Identity.msix')
    if ($LASTEXITCODE -ne 0) { Fail 'The identity package does not pass trust validation. DO NOT RELEASE.' }
}

# --- 4. Clean Release publish (FolderProfile: net48, win-x64) ---
Step "Building Release (publish)"
if (Test-Path 'bin\Release') { Remove-Item 'bin\Release' -Recurse -Force }

$msbuild = $null
$vsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (Test-Path $vsWhere) {
    $vsPath = & $vsWhere -latest -requires Microsoft.Component.MSBuild -property installationPath 2>$null
    if ($vsPath) {
        $candidate = Join-Path $vsPath "MSBuild\Current\Bin\MSBuild.exe"
        if (Test-Path $candidate) { $msbuild = $candidate }
    }
}
if ($msbuild) {
    # Clean the intermediate tree as well as bin. A stale obj\Release publish manifest can
    # retain an old expected output (notably KillerShell.exe.config) and make an otherwise valid
    # publish fail while copying a file the current build no longer produces.
    & $msbuild 'KillerShell.csproj' '/t:Clean;Publish' /p:PublishProfile=FolderProfile /p:Configuration=Release /m /nologo /v:m
} else {
    & dotnet clean 'KillerShell.csproj' -c Release
    if ($LASTEXITCODE -ne 0) { Fail 'Clean failed' }
    & dotnet publish 'KillerShell.csproj' /p:PublishProfile=FolderProfile -c Release
}
if ($LASTEXITCODE -ne 0) { Fail 'Build failed' }

$publishDir = 'bin\Release\net48\publish'
$exe = Join-Path $publishDir 'KillerShell.exe'
if (-not (Test-Path $exe)) { Fail "Expected output not found: $exe" }

# Sanity check: built file version matches the csproj version
$fileVersion = (Get-Item $exe).VersionInfo.FileVersion
Write-Host "Built KillerShell.exe FileVersion $fileVersion"
if ($fileVersion -notlike "$Version*") {
    Fail "Built FileVersion $fileVersion does not match csproj version $Version"
}

# --- 5. Sign (Certum via SimplySign, same flow as the other Killer release scripts) ---
if ($SkipSign) {
    Write-Host ""
    Write-Host 'SkipSign: KillerShell.exe will be UNSIGNED - do not release this build' -ForegroundColor Red
} else {
    Step "Signing KillerShell.exe"
    $ssProc = Get-Process -Name 'SimplySignDesktop' -ErrorAction SilentlyContinue
    if (-not $ssProc) {
        Write-Warning 'SimplySign Desktop does not appear to be running.'
        Write-Host 'Start it and wait for Connected, then press Enter to continue (Ctrl+C aborts).'
        $null = Read-Host
    }

    # PATH first (covers shells where ProgramFiles(x86) is not in the environment), then the SDK kit dir.
    $signtool = (Get-Command signtool -ErrorAction SilentlyContinue).Source
    if (-not $signtool) {
        $kitBase = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
        if (-not (Test-Path $kitBase)) { $kitBase = 'C:\Program Files (x86)\Windows Kits\10\bin' }
        if (Test-Path $kitBase) {
            $signtool = Get-ChildItem "$kitBase\*\x64\signtool.exe" -Recurse -ErrorAction SilentlyContinue |
                        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
        }
    }
    if (-not $signtool) { Fail 'signtool.exe not found. Install the Windows SDK.' }
    Write-Host "signtool: $signtool"

    $certArgs = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }

    # TSA endpoints - tried in order; first success wins.
    $tsaList = @(
        'http://timestamp.digicert.com',
        'http://timestamp.sectigo.com',
        'http://ts.ssl.com'
    )
    $signedOk = $false
    foreach ($tsa in $tsaList) {
        Write-Host "Trying TSA: $tsa"
        & $signtool sign /fd sha256 /tr $tsa /td sha256 @certArgs /d 'KillerShell' /du 'https://killershell.net' /v $exe
        if ($LASTEXITCODE -eq 0) { $signedOk = $true; break }
        Write-Warning "TSA $tsa failed (exit $LASTEXITCODE). Trying next..."
        Start-Sleep -Seconds 3
    }
    if (-not $signedOk) { Fail 'Signing failed on all TSA endpoints. Is SimplySign Desktop connected?' }

    # Post-sign gate: abort if the chain does not validate to a trusted root.
    & $signtool verify /pa /v $exe
    if ($LASTEXITCODE -ne 0) { Fail 'signtool verify FAILED - the signed exe does not pass trust validation. DO NOT RELEASE.' }
    Write-Host 'Signed, timestamped, and chain-verified' -ForegroundColor Green
}

# --- 6. Source bundle (GPL3 family convention) ---
# The Publish target already runs bundle-source.ps1, but call it again as a safety net:
# it never overwrites an existing bundle, so this is a no-op when the zip is already there.
Step "Bundling source"
& (Join-Path $PSScriptRoot 'build\bundle-source.ps1') -ProjectDir $PSScriptRoot -Version $Version -AppName 'KillerShell' -PublishDir $publishDir
$srcZip = Join-Path $publishDir "KillerShell-$Version-src.zip"
if (-not (Test-Path $srcZip)) { Fail "Source bundle not produced: $srcZip (is git installed and is this a repo?)" }
$srcZipMB = '{0:N2} MB' -f ((Get-Item $srcZip).Length / 1MB)
Write-Host "Source bundle: $srcZip ($srcZipMB)"

# --- 6b. Checksums (SHA256SUMS.txt) ---
# About.cs DoSelfUpdateAsync downloads this asset from the release, next to the exe, and
# verifies the download against it. WITHOUT it the Update button falls back to just opening
# the releases page. The updater matches the line starting with KillerShell.exe and takes the
# LAST whitespace token as the hash, so the padded columns below are fine.
Step "Writing SHA256SUMS.txt"
# Size and hash both come from the exe in its FINAL, signed state - this is the file people
# actually download, so it is what the landing page must describe.
$exeMB    = '{0:N2} MB' -f ((Get-Item $exe).Length / 1MB)
Write-Host "Signed KillerShell.exe is $exeMB"
$exeHash  = (Get-FileHash $exe -Algorithm SHA256).Hash
$srcHash  = (Get-FileHash $srcZip -Algorithm SHA256).Hash
$sumsFile = Join-Path $publishDir 'SHA256SUMS.txt'
# A Linux AppImage update takes only a signed list that names the release it is offered, so an older signed list can't
# take an app back a version (KillerUI Linux/Kit/LinuxUpdateRules.cs SignedReleaseIsNewer).
$sumsLines = @(
    "Version  $Version",
    ('{0,-26} {1}' -f 'KillerShell.exe', $exeHash),
    ('{0,-26} {1}' -f (Split-Path $srcZip -Leaf), $srcHash)
)
Set-Content -Path $sumsFile -Value $sumsLines -Encoding ascii
Write-Host ($sumsLines -join "`n")

# Sign SHA256SUMS.txt with the package key, the one that signs packages.killertools.net. A Linux AppImage update takes
# only a binary detached signature with SHA-512 (KillerUI Linux/Kit/ReleaseSignature.cs), so there is no --armor and the
# digest is named. The passphrase is the generic Credential Manager entry KillerTools.PackageSigningPassphrase and reaches
# WSL's gpg on stdin, never on a command line or in the environment. The helpers are copied from KillerPDF's release.ps1.
$packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
function ConvertTo-WslPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}
# A good signature from any key in WSL's keyring is not enough: gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $ErrorActionPreference = 'Continue'    # Windows PowerShell 5.1 would stop on gpg's normal stderr text
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { throw $Failure }
}
if (-not ('KillerTools.PackageSecret' -as [type])) {
    Add-Type -Namespace KillerTools -Name PackageSecret -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
private struct CREDENTIAL
{
    public int Flags; public int Type; public System.IntPtr TargetName; public System.IntPtr Comment;
    public long LastWritten; public int CredentialBlobSize; public System.IntPtr CredentialBlob;
    public int Persist; public int AttributeCount; public System.IntPtr Attributes;
    public System.IntPtr TargetAlias; public System.IntPtr UserName;
}
[System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, int type, int flags, out System.IntPtr credential);
[System.Runtime.InteropServices.DllImport("advapi32.dll")]
private static extern void CredFree(System.IntPtr credential);
public static string Read(string target)
{
    System.IntPtr handle;
    if (!CredReadW(target, 1, 0, out handle)) return null;
    try
    {
        var credential = (CREDENTIAL)System.Runtime.InteropServices.Marshal.PtrToStructure(handle, typeof(CREDENTIAL));
        var bytes = new byte[credential.CredentialBlobSize];
        System.Runtime.InteropServices.Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
        return System.Text.Encoding.Unicode.GetString(bytes);
    }
    finally { CredFree(handle); }
}
'@
}
$sigFile = "$sumsFile.sig"
if ($SkipSign) {
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    Write-Host "-SkipSign: SHA256SUMS.txt is not signed with the package key." -ForegroundColor Yellow
} else {
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { throw 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigFile) (ConvertTo-WslPath $sumsFile)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigFile)) { throw 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigFile $sumsFile $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host "SHA256SUMS.txt signed with the package key: $sigFile" -ForegroundColor Green
}

# --- 7. Landing page + README release info ---
# killershell.net is a MANUAL Cloudflare Pages drop, so nothing here deploys. The hero block
# (version, released, size, sha256), the verEgg footer on every page, and the README's GPL3
# source-zip link all carry release facts the script already knows, so they are rewritten and
# committed BEFORE the tag. The hero carries a size row like KillerScan's, but the hash is
# stored UPPERCASE here, so the patterns below match this site, not that one.
# ReadAllText/WriteAllText keep the files BOM-less UTF-8 (PS 5.1 Set-Content -Encoding UTF8 adds a BOM).
Step "Updating shell-landing and README release info"
# ONE source of truth for the release date: the csproj <ReleaseDate> that preflight already
# checked against the CHANGELOG, and that the About card reads out of the assembly. Using
# Get-Date here would stamp the site with whatever day the script happened to run, so bumping
# the version one day and releasing the next would silently disagree with the app.
$releaseDate = $csprojReleaseDate
$hashUpper   = $exeHash.ToUpper()
$siteDir     = Join-Path (Get-Location).Path 'shell-landing'

$indexPath = Join-Path $siteDir 'index.html'
$indexRaw  = [System.IO.File]::ReadAllText($indexPath)
$indexNew  = $indexRaw
$indexNew  = $indexNew -replace '(<span class="k"(?: data-i18n="release_version")?>version</span>&nbsp;<span class="v">)KillerShell v[0-9]+\.[0-9]+\.[0-9]+', ('${1}' + "KillerShell v$Version")
$indexNew  = $indexNew -replace '(<span class="k"(?: data-i18n="release_date")?>released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}', ('${1}' + $releaseDate)
# The checksums dialog lists every download. The block between its two markers is rewritten whole,
# so a file added or dropped here never leaves a stale row behind.
function Format-SumRow([string]$File, [string]$Meta, [string]$Hash) {
    $h = $Hash.ToUpper()
    return '<div class="sum"><span class="sum-file">' + $File + '</span><span class="sum-meta">' + $Meta +
        '</span><span class="v hash">' + $h.Substring(0, 32) + '<br>' + $h.Substring(32, 32) + '</span></div>'
}
$sumRows = @(
    (Format-SumRow 'KillerShell.exe' "Windows 10/11 x64, $exeMB" $exeHash),
    (Format-SumRow (Split-Path $srcZip -Leaf) "Source code, $srcZipMB" $srcHash)
) -join "`n"
$sumsPattern = '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)'
if ($indexRaw -notmatch $sumsPattern) { Fail 'index.html has no checksums list markers.' }
$indexNew  = $indexNew -replace $sumsPattern, ('${1}' + $sumRows.Replace('$', '$$') + '${2}')
$indexNew  = $indexNew -replace '(<p class="sums-ver">)KillerShell v[0-9]+\.[0-9]+\.[0-9]+', ('${1}' + "KillerShell v$Version")
if ($indexNew -eq $indexRaw) {
    Write-Warning 'index.html hero block did not change - check the release-info markup still matches the patterns in this script.'
}

# README: the GPL3 corresponding-source link must point at THIS release's zip.
$readmePath = Join-Path (Get-Location).Path 'README.md'
$readmeRaw  = [System.IO.File]::ReadAllText($readmePath)
$readmeNew  = $readmeRaw -replace '/releases/download/v[0-9]+\.[0-9]+\.[0-9]+/KillerShell-[0-9]+\.[0-9]+\.[0-9]+-src\.zip', "/releases/download/$Tag/KillerShell-$Version-src.zip"

# DryRun must not touch the working tree. Writing here would leave the tree dirty, and the
# preflight on the NEXT (real) run would then fail on the very files this run modified.
if ($DryRun) {
    Write-Host "DryRun: would write these release facts and commit them:" -ForegroundColor Yellow
    Write-Host "  version  : KillerShell v$Version"
    Write-Host "  released : $releaseDate"
    Write-Host "  checksums: KillerShell.exe $exeMB, $(Split-Path $srcZip -Leaf) $srcZipMB"
    Write-Host "  verEgg   : v$Version on index, about, technical, help"
    Write-Host "  README   : source zip link -> $Tag$(if ($readmeNew -eq $readmeRaw) { ' (already current)' })"
    Write-Host "DryRun: working tree left untouched." -ForegroundColor Yellow
} else {
    Assert-PublishableArtifact
    if ($indexNew -ne $indexRaw) { [System.IO.File]::WriteAllText($indexPath, $indexNew) }

    foreach ($page in 'index.html', 'about.html', 'technical.html', 'help.html') {
        $p   = Join-Path $siteDir $page
        $raw = [System.IO.File]::ReadAllText($p)
        $new = $raw -replace '(id="verEgg"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+', ('${1}' + "v$Version")
        if ($new -ne $raw) { [System.IO.File]::WriteAllText($p, $new) }
    }

    if ($readmeNew -ne $readmeRaw) { [System.IO.File]::WriteAllText($readmePath, $readmeNew) }
}

# Claim check. Everything above rewrites facts the script KNOWS (version, date, size, hash).
# These are the claims it does not know and cannot compute a replacement for - counts written by
# hand in prose, which go stale silently the moment a locale or a theme is added. 1.2.0 shipped
# seven new themes and index.html still said "Six themes" until it was caught by hand, which is
# exactly the failure this is here to prevent. Non-fatal - they are docs claims, not build
# inputs - but none of them should be wrong at a tag.
#
# Both spellings are checked: the README writes digits ("10 languages"), the landing pages write
# words ("thirteen themes"), and ks-i18n.js carries the same sentences again per locale.
$numberWords = @{
    1 = 'one'; 2 = 'two'; 3 = 'three'; 4 = 'four'; 5 = 'five'; 6 = 'six'; 7 = 'seven'
    8 = 'eight'; 9 = 'nine'; 10 = 'ten'; 11 = 'eleven'; 12 = 'twelve'; 13 = 'thirteen'
    14 = 'fourteen'; 15 = 'fifteen'; 16 = 'sixteen'; 17 = 'seventeen'; 18 = 'eighteen'
    19 = 'nineteen'; 20 = 'twenty'; 30 = 'thirty'
}
$ones = @('one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine')
for ($i = 1; $i -le 9; $i++) { $numberWords[20 + $i] = 'twenty-' + $ones[$i - 1] }

function Test-CountClaim {
    param([string]$Label, [int]$Actual, [string]$Noun, [string[]]$Paths)

    $word = $numberWords[$Actual]
    foreach ($p in $Paths) {
        if (-not (Test-Path $p)) { continue }
        $text = [System.IO.File]::ReadAllText($p)
        $name = Split-Path $p -Leaf

        # BOTH word orders. "<number> <noun>" is the obvious one, but the hero feature list writes
        # it the other way round - "<b>Themes</b> - six, with live accent colors" - and a check
        # that only looked forwards sailed straight past a stale six on the front page through a
        # whole release (2026-08-10). The reverse form allows a little punctuation between the two,
        # since the list uses a dash and the CJK locales use a full-width colon.
        # "twenty-two" goes first and no match may start right after a hyphen, so the "two" at
        # the end of "twenty-two languages" is never read as a claim of its own.
        $num = '([0-9]+|twenty-(?:one|two|three|four|five|six|seven|eight|nine)|twenty|thirty|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen)'
        $numAny = '(?:' + $num.Substring(1)
        $patterns = @(
            "(?i)(?<!\b(?:on|across|of|in)\s+)(?<!-)\b$num\s+(?:killer\s+)?$Noun\b",           # six themes
            "(?i)(?<!\b$numAny\s+)\b$Noun\b\s*(?:</b>)?\s*[-:,：]\s*$num\b"   # Themes - six
        )
        foreach ($pat in $patterns) {
            foreach ($m in [regex]::Matches($text, $pat)) {
                $said = $m.Groups[1].Value
                $ok = if ($said -match '^[0-9]+$') { [int]$said -eq $Actual } else { $said.ToLower() -eq $word }
                if (-not $ok) {
                    Write-Warning "$name claims '$($m.Value.Trim())' but the repo ships $Actual ($Label). Fix it before releasing."
                }
            }
        }
    }
}

$siteFiles = @('index.html', 'about.html', 'technical.html', 'help.html', 'ks-i18n.js') |
             ForEach-Object { Join-Path $siteDir $_ }
$docFiles  = @($readmePath) + $siteFiles

$localeCount = (Get-ChildItem (Join-Path $PSScriptRoot 'Strings') -Filter '*.xaml' -ErrorAction SilentlyContinue).Count
if ($localeCount -gt 0) { Test-CountClaim 'Strings\*.xaml' $localeCount 'languages' $docFiles }

# Themes\*.xaml is the palette set the picker offers - the same count the About card and the
# theme flyout show.
$themeCount = (Get-ChildItem (Join-Path $PSScriptRoot 'Themes') -Filter '*.xaml' -ErrorAction SilentlyContinue).Count
if ($themeCount -gt 0) { Test-CountClaim 'Themes\*.xaml' $themeCount 'themes' $docFiles }

if ($DryRun) {
    Write-Host "DryRun: would commit and push shell-landing + README for v$Version"
} else {
    $releaseCommit = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $releaseCommit -ne $local) { Fail 'Source commit changed during release preparation.' }
    $siteDirty = git status --porcelain shell-landing README.md
    if ($LASTEXITCODE -ne 0) { Fail 'Could not inspect release metadata changes.' }
    if ($siteDirty) {
        git add shell-landing README.md
        if ($LASTEXITCODE -ne 0) { Fail 'Could not stage release metadata.' }
        $stagedPaths = git diff --cached --name-only
        if ($LASTEXITCODE -ne 0 -or @($stagedPaths | Where-Object { $_ -ne 'README.md' -and $_ -notlike 'shell-landing/*' }).Count) {
            Fail 'The release index contains unexpected source changes.'
        }
        $expectedTree = git write-tree
        if ($LASTEXITCODE -ne 0 -or -not $expectedTree) { Fail 'Could not identify the staged release metadata.' }
        git commit -m "v${Version} - docs: site and README release info" --quiet
        if ($LASTEXITCODE -ne 0) { Fail 'Release metadata commit failed. Nothing was published.' }
        $committedTree = git rev-parse 'HEAD^{tree}'
        if ($LASTEXITCODE -ne 0 -or $committedTree -ne $expectedTree) { Fail 'Committed release metadata differs from the staged candidate.' }
        $commitParent = git rev-parse 'HEAD^'
        if ($LASTEXITCODE -ne 0 -or $commitParent -ne $local) { Fail 'Release metadata was committed over unexpected source changes.' }
        $releaseCommit = git rev-parse HEAD
        if ($LASTEXITCODE -ne 0 -or -not $releaseCommit) { Fail 'Could not identify the release commit.' }
        $remainingChanges = git status --porcelain
        if ($LASTEXITCODE -ne 0 -or $remainingChanges) { Fail 'Concurrent changes remain after the release metadata commit.' }
        Assert-PublishableArtifact
        git push origin "${releaseCommit}:refs/heads/$defaultBranch" --quiet
        if ($LASTEXITCODE -ne 0) { Fail 'Landing page / README commit failed to push' }
        Write-Host "shell-landing and README updated to v$Version and pushed"
        Write-Host 'Remember: killershell.net does NOT auto-deploy. Drag shell-landing/ into Cloudflare Pages.' -ForegroundColor Yellow
    } else {
        Write-Host 'shell-landing and README already current'
    }
}

# --- 8. Release notes from the CHANGELOG section ---
Step "Extracting release notes from CHANGELOG.md"
$lines = Get-Content -Path 'CHANGELOG.md'
$notes = New-Object System.Collections.Generic.List[string]
$inSection = $false
foreach ($line in $lines) {
    if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
    if ($inSection -and $line -match '^## \[') { break }
    if ($inSection) { $notes.Add($line) }
}
if ($notes.Count -eq 0) { Fail "Could not extract [$Version] notes from CHANGELOG.md" }
$notesFile = Join-Path $env:TEMP "KillerShell-$Version-notes.md"
$notes -join "`r`n" | Set-Content -Path $notesFile -Encoding UTF8
Write-Host "Notes written to $notesFile ($($notes.Count) lines)"

if ($DryRun) {
    Step "DryRun: stopping before tag and release"
    Write-Host "Would create tag $Tag, push it, and publish a release with:"
    Write-Host "  KillerShell.exe ($exeMB)"
    Write-Host "  $(Split-Path $srcZip -Leaf) ($srcZipMB)"
    Write-Host "  SHA256SUMS.txt"
    if (-not $SkipSign) { Write-Host "  SHA256SUMS.txt.sig" }
    exit 0
}

# --- 9. Tag and push ---
Step "Tagging $Tag"
$currentHead = git rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $currentHead -ne $releaseCommit) { Fail 'Source commit changed before release tagging.' }
$remainingChanges = git status --porcelain
if ($LASTEXITCODE -ne 0 -or $remainingChanges) { Fail 'Uncommitted changes remain before release tagging.' }
Assert-PublishableArtifact
git tag -a $Tag $releaseCommit -m "KillerShell $Tag"
if ($LASTEXITCODE -ne 0) { Fail 'Release tag creation failed. The tag was not published.' }
$tagCommit = git rev-parse "${Tag}^{}"
if ($LASTEXITCODE -ne 0 -or $tagCommit -ne $releaseCommit) { Fail 'Release tag does not identify the verified source commit.' }
Assert-PublishableArtifact
git push origin $Tag
if ($LASTEXITCODE -ne 0) { Fail 'Tag push failed' }

# --- 10. GitHub release ---
# Publishing this release is also what fires .github/workflows/winget-release.yml, which
# submits to winget-pkgs via komac. Do NOT add a komac call here - it would double-submit.
# That workflow uses `komac update`, which only works once the package already exists in
# winget-pkgs; the very first submission has to be `komac new` by hand (see the workflow).
Step "Creating GitHub release"
Assert-PublishableArtifact
gh release create $Tag $exe $srcZip $sumsFile $sigFile --title "KillerShell $Tag" --notes-file $notesFile --verify-tag
if ($LASTEXITCODE -ne 0) { Fail 'gh release create failed' }

Step "Refreshing thekiller.net software page"
Assert-PublishableArtifact
gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site
if ($LASTEXITCODE -ne 0) {
    Write-Warning 'The release is published, but thekiller.net refresh could not be started. Run: gh workflow run deploy.yml --repo SteveTheKiller/thekiller-site'
}

# --- 11. Chocolatey workflow guidance (opt-in) ---
# The release event owns initial submission. Local invocation must never submit again.
if ($Choco) {
    Step 'Chocolatey submission is owned by the release workflow'
    Write-Host 'Check the Chocolatey Release workflow for submission and validation status. This local release does not confirm package acceptance.'
    Write-Host "For an intentional retry, dispatch chocolatey-release.yml with tag $Tag after reviewing the existing run."
    if ($ChocoApiKey) { Write-Warning 'The local Chocolatey API key is unused. Configure the workflow secret instead.' }
}

Step "Submitting $Tag to the Microsoft Store"
# The GitHub release is already published, so a Store failure is reported with the exact retry
# command rather than failing the release.
try { & $storeScript @storeArgs }
catch {
    Write-Host "WARNING: The Microsoft Store submission did not finish: $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Retry only the Store step with:" -ForegroundColor Yellow
    Write-Host "  & '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)" -ForegroundColor Yellow
}

Step "Done"
Write-Host "Release $Tag published:"
gh release view $Tag --json url --jq '.url'
Write-Host ""
Write-Host "  winget: submitted by .github/workflows/winget-release.yml (needs the WINGET_TOKEN secret)" -ForegroundColor Yellow
Write-Host "  site  : shell-landing/ is committed and current - drag it into Cloudflare Pages to deploy." -ForegroundColor Yellow
