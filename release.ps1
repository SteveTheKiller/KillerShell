#Requires -Version 7
# release.ps1 - releases the KillerShell version named in KillerShell.csproj.
#
#   .\release.ps1                      # the release
#   .\release.ps1 -DryRun              # a rehearsal: everything up to step 9, signed
#   .\release.ps1 -DryRun -SkipSign    # the same without signing
#   .\release.ps1 -Choco               # the release, and how to retry Chocolatey at the end
#
# The steps, their messages, the signing and the publishing come from build\kit\ReleaseSteps.ps1, which is the same in
# every Killer app. This file holds what only KillerShell needs. Everything has to be committed and on origin first, and
# nothing leaves this PC before step 10. Steps 6 and 12 are for apps with Linux or Android packages, so they are left out.
#
# No tests run here. test.ps1 does that, and step 2 reads the result it saved.
#
# WinGet and Chocolatey are left out on purpose. .github/workflows/winget-release.yml and chocolatey-release.yml start
# by themselves when the release is published, so submitting here too would do it twice.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing certificate (40 hex characters). Without it the certificate is found by name.
    [string]$CertThumbprint = '',
    [string]$CertName = 'Open Source Developer Stephen Riley',
    [switch]$SkipSign,
    [switch]$Choco,
    [string]$ChocoApiKey = $env:CHOCO_API_KEY
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'build\kit\ReleaseSteps.ps1')

# The pages step 8 rewrites, as Git spells them. A rerun accepts an unpushed docs commit that touches only these.
$factFiles = 'README.md', 'shell-landing/index.html', 'shell-landing/about.html', 'shell-landing/technical.html', 'shell-landing/help.html'

# Published sizes read the same whatever region this PC uses. -f would follow the region.
function Get-Size([string]$Path) { [string]::Format([cultureinfo]::InvariantCulture, '{0:N2} MB', ((Get-Item -LiteralPath $Path).Length / 1MB)) }

# These two are asked again before everything that publishes. The first makes sure the exe is still the signed one that
# SHA256SUMS.txt names.
function Assert-PublishableArtifact {
    if ($SkipSign -or $DryRun) { Fail 'A rehearsal or an unsigned build must never be published.' }
    if ((Get-AuthenticodeSignature -LiteralPath $exe).Status -ne 'Valid') { Fail 'KillerShell.exe has no valid trusted signature.' }
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $exeHash) { Fail 'KillerShell.exe changed after its checksum was written.' }
}
# The second makes sure nothing changed here since the build, except for step 8's own commit.
function Assert-ReleaseSource {
    if ((git rev-parse HEAD).Trim() -ne $commit) { Fail 'Another commit was added during the release.' }
    $dirty = @(git status --porcelain)
    if ($LASTEXITCODE -ne 0) { Fail 'Git could not read the working tree.' }
    if ($dirty.Count) { Fail "These files changed during the release:`n$($dirty -join "`n")" }
    if ($commit -eq $repo.Commit) { return }
    if ((git rev-parse "$commit^").Trim() -ne $repo.Commit) { Fail 'The release facts were committed on top of another commit.' }
    $other = @(git diff --name-only --no-renames $repo.Commit $commit | Where-Object { $_ -cnotin $factFiles })
    if ($LASTEXITCODE -ne 0 -or $other.Count) { Fail "The commit with the release facts holds other files too: $($other -join ', ')" }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 1    # Reading the version and options
Assert-ReleaseOptions -DryRun:$DryRun -SkipSign:$SkipSign
$csproj = Get-Content -Path 'KillerShell.csproj' -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'KillerShell.csproj has no <Version>x.y.z</Version>.' }
$Version = $Matches[1]
$Tag = "v$Version"
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') { Fail 'KillerShell.csproj has no <ReleaseDate>yyyy-MM-dd</ReleaseDate>.' }
$projectDate = $Matches[1]
Write-Host "    KillerShell $Tag"

# ---------------------------------------------------------------------------------------------------------------------
Step 2    # Quick checks
$repo = Assert-ReleaseRepository -Version $Version -FactFiles $factFiles
Assert-TestPass -Repository $PSScriptRoot -Helper (Join-Path $PSScriptRoot 'build\docs-only-tests.ps1') -HowToTest 'Run .\test.ps1 first.'
if (-not $SkipSign) {
    Assert-SimplySign
    # SHA256SUMS.txt is signed with the package key. This looks only for the names and never reads the passphrase.
    $packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
    if (-not (cmdkey /list | Select-String -SimpleMatch 'KillerTools.PackageSigningPassphrase')) {
        Fail 'KillerTools.PackageSigningPassphrase is not in Credential Manager, so SHA256SUMS.txt cannot be signed.'
    }
    $packageSecret = & wsl.exe --exec gpg --batch --list-secret-keys --with-colons $packageKey | Out-String
    if ($LASTEXITCODE -ne 0 -or $packageSecret -notmatch $packageKey) { Fail 'WSL has no package signing key, so SHA256SUMS.txt cannot be signed.' }
    Write-Host '    The package signing key is ready'
}

# The Store is asked for its submission after the release is public, so its login is checked now.
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8LHMMMD8KJ3K'; PackageUrl = "https://killershell.net/store/$Version/KillerShell.exe" }
try { Invoke-Quiet -Warnings { & $storeScript @storeArgs -PreflightOnly } }
catch { Fail "The Microsoft Store is not ready for a submission: $($_.Exception.Message)" }
Write-Host '    The Microsoft Store login works'

# ---------------------------------------------------------------------------------------------------------------------
Step 3    # Text and package checks
$releaseDate = Assert-ReleaseDate -Version $Version -ReleaseDate $projectDate
$notesFile = Join-Path $env:TEMP "KillerShell-$Version-notes.md"
Save-ReleaseNotes -Version $Version -Path $notesFile
Assert-Translations 'Strings'
Assert-NoLongDashes

# KillerShell.Tests\Automation\Test-ReleaseAudit.ps1 runs this function against made-up reports.
function Assert-NoVulnerablePackages {
    Invoke-Quiet -Warnings { dotnet restore KillerShell.sln }
    if ($LASTEXITCODE -ne 0) { Fail 'The package restore failed, so the packages could not be checked.' }
    $scan = dotnet list KillerShell.csproj package --vulnerable --include-transitive --format json --output-version 1 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { Write-Host $scan; Fail 'The check for vulnerable packages could not run.' }
    try { $audit = $scan | ConvertFrom-Json -ErrorAction Stop }
    catch { Write-Host $scan; Fail 'The check for vulnerable packages returned no valid JSON.' }
    # A report that leaves something out must not pass for a clean one.
    $projects = @($audit.projects)
    if ($audit.version -ne 1 -or $audit.parameters -notmatch '(?:^|\s)--vulnerable(?:\s|$)' -or $audit.parameters -notmatch '(?:^|\s)--include-transitive(?:\s|$)' -or
        -not @($audit.sources | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }).Count -or $projects.Count -ne 1 -or
        [IO.Path]::GetFileName([string]$projects[0].path) -ne 'KillerShell.csproj') {
        Write-Host $scan
        Fail 'The check for vulnerable packages is incomplete or covers the wrong project.'
    }
    $unknown = @($audit.PSObject.Properties.Name | Where-Object { $_ -notin 'version', 'parameters', 'sources', 'projects' }) +
        @($projects[0].PSObject.Properties.Name | Where-Object { $_ -notin 'path', 'frameworks' })
    if ($unknown.Count) { Write-Host $scan; Fail "The check for vulnerable packages reports something else too: $($unknown -join ', ')" }
    foreach ($framework in $projects[0].frameworks) {
        foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            if ($null -ne $package) { Write-Host $scan; Fail "Vulnerable package $($package.id) found. Resolve it before releasing." }
        }
    }
    Write-Host '    Packages: none has a known vulnerability'
}
Assert-NoVulnerablePackages

# A page can say an old number of languages or themes, before the word ("fourteen themes") or after it ("Themes: 14").
# That is worth a warning, not a stop.
$numbers = @{}
$words = 'one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen' -split ' '
for ($i = 0; $i -lt $words.Count; $i++) { $numbers[$words[$i]] = $i + 1 }
foreach ($ten in @{ Word = 'twenty'; Value = 20 }, @{ Word = 'thirty'; Value = 30 }) {
    $numbers[$ten.Word] = $ten.Value
    for ($i = 0; $i -lt 9; $i++) { $numbers["$($ten.Word)-$($words[$i])"] = $ten.Value + $i + 1 }
}
$number = "(?:[0-9]+|$(($numbers.Keys | Sort-Object Length -Descending) -join '|'))"
foreach ($kind in @{ Noun = 'languages'; Folder = 'Strings' }, @{ Noun = 'themes'; Folder = 'Themes' }) {
    $count = @(Get-ChildItem $kind.Folder -Filter '*.xaml').Count
    $claim = "(?i)(?<!\b(?:on|across|of|in)\s+)(?<![\w-])(?<said>$number)\s+(?:killer\s+)?$($kind.Noun)\b" +
        "|(?<!\b$number\s+)\b$($kind.Noun)\b\s*(?:</b>)?\s*[-:,\uFF1A\uFF0C]\s*(?<said>$number)\b"
    foreach ($page in $factFiles + 'shell-landing/ks-i18n.js') {
        foreach ($match in [regex]::Matches((Get-Content -LiteralPath $page -Raw), $claim)) {
            $said = $match.Groups['said'].Value.ToLowerInvariant()
            $claimed = if ($numbers.ContainsKey($said)) { $numbers[$said] } else { [int]$said }
            if ($claimed -ne $count) { Write-Host "WARNING: $page says '$($match.Value.Trim())', but $count $($kind.Noun) ship." -ForegroundColor Yellow }
        }
    }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 4    # Building the Windows app
# The exe carries the identity package inside it, so that one is packed and signed first. Windows only takes it when the
# certificate is the exe's own. An unsigned build has none, and the app then runs without an identity.
$identityDir = Join-Path $PSScriptRoot 'obj\identity'
if (Test-Path $identityDir) { Remove-Item $identityDir -Recurse -Force }
if (-not $SkipSign) {
    Substep 'Identity package'
    $signtool = Get-SignTool
    $certArgs = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }
    try { Invoke-Quiet { & (Join-Path $PSScriptRoot 'build\identity-package.ps1') -Version $Version -SignTool $signtool -CertArgs $certArgs } }
    catch { Fail "The identity package could not be packed or signed: $($_.Exception.Message)" }
    if ($LASTEXITCODE -ne 0) { Fail 'The identity package could not be packed or signed.' }
    Invoke-Quiet { & $signtool verify /pa (Join-Path $identityDir 'KillerShell.Identity.msix') }
    if ($LASTEXITCODE -ne 0) { Fail 'Windows does not trust the signature on the identity package. DO NOT RELEASE.' }
    Write-Host '    KillerShell.Identity.msix is packed, signed and verified' -ForegroundColor Green
    Substep 'KillerShell.exe'
}

# A build that was stopped leaves files in obj\Release that Clean doesn't know about. The next one would use them again and
# say nothing about their warnings.
foreach ($folder in 'bin\Release', 'obj\Release') { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force } }
$msbuild = $null
$vsWhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (Test-Path $vsWhere) {
    $vsPath = & $vsWhere -latest -requires Microsoft.Component.MSBuild -property installationPath 2>$null
    if ($vsPath -and (Test-Path "$vsPath\MSBuild\Current\Bin\MSBuild.exe")) { $msbuild = "$vsPath\MSBuild\Current\Bin\MSBuild.exe" }
}
# Cleaned first, because an old list in obj\Release can still name a file the build no longer makes, and then the publish
# fails.
if ($msbuild) {
    Invoke-Quiet -Warnings { & $msbuild KillerShell.csproj '/t:Clean;Publish' /p:PublishProfile=FolderProfile /p:Configuration=Release /m /nologo /v:m }
} else {
    Invoke-Quiet { dotnet clean KillerShell.csproj -c Release }
    if ($LASTEXITCODE -ne 0) { Fail 'The old build could not be cleaned away.' }
    Invoke-Quiet -Warnings { dotnet publish KillerShell.csproj /p:PublishProfile=FolderProfile -c Release }
}
if ($LASTEXITCODE -ne 0) { Fail 'The build failed.' }
$outDir = Join-Path $PSScriptRoot 'bin\Release\net48\publish'
$exe = Join-Path $outDir 'KillerShell.exe'
if (-not (Test-Path $exe)) { Fail "The build made no $exe." }
$fileVersion = (Get-Item $exe).VersionInfo.FileVersion
if ($fileVersion -notlike "$Version*") { Fail "KillerShell.exe says it is version $fileVersion, not $Version." }
Write-Host "    KillerShell.exe $fileVersion, $(Get-Size $exe) before signing"

# ---------------------------------------------------------------------------------------------------------------------
Step 5    # Signing and verifying
if ($SkipSign) { Write-Host '    -SkipSign: KillerShell.exe is NOT signed. Do not release this build.' -ForegroundColor Red }
else { Invoke-CodeSign -Path $exe -Description 'KillerShell' -Url 'https://killershell.net' -CertThumbprint $CertThumbprint -CertName $CertName }

# ---------------------------------------------------------------------------------------------------------------------
Step 7    # Source zip and checksums
# The landing site is left out: it isn't app source, and the exe's own hash on it can't be right inside the source the
# exe is built from.
$srcZip = Join-Path $outDir "KillerShell-$Version-src.zip"
Save-SourceZip -Name 'KillerShell' -Version $Version -Commit $repo.Commit -Path $srcZip -Exclude 'shell-landing'
# The update button in the app (Services/UpdateService.cs) looks for its download by name here and takes the word after it
# as the hash. The first line names the release, so an older signed list can't pass for this one.
$exeHash = (Get-FileHash $exe -Algorithm SHA256).Hash
$srcHash = (Get-FileHash $srcZip -Algorithm SHA256).Hash
$sumsLines = "Version  $Version", ('{0,-26} {1}' -f 'KillerShell.exe', $exeHash), ('{0,-26} {1}' -f (Split-Path $srcZip -Leaf), $srcHash)
$sumsFile = Join-Path $outDir 'SHA256SUMS.txt'
Set-Content -Path $sumsFile -Encoding ascii -Value $sumsLines
Write-Host "    $($sumsLines -join "`n    ")"
$assets = @($exe, $srcZip) + @(Save-SumsSignature $sumsFile -SkipSign:$SkipSign)

# ---------------------------------------------------------------------------------------------------------------------
Step 8    # README and landing page facts
$pages = [ordered]@{}
foreach ($page in $factFiles) { $pages[$page] = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $page)) }
$readme, $index = $factFiles[0, 1]
# README.md links the latest release today, so this only matters when a link to one version comes back.
$pages[$readme] = $pages[$readme] -replace '/releases/download/v[0-9]+\.[0-9]+\.[0-9]+/KillerShell-[0-9]+\.[0-9]+\.[0-9]+-src\.zip', "/releases/download/$Tag/KillerShell-$Version-src.zip"
$pages[$index] = Edit-SiteFact $pages[$index] '(<span class="k"[^>]*>version</span>&nbsp;<span class="v">)KillerShell v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "KillerShell $Tag") 'the version in index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(<span class="k"[^>]*>released</span>&nbsp;<span class="v">)[0-9]{4}-[0-9]{2}-[0-9]{2}' ('${1}' + $releaseDate) 'the release date in index.html'

# The list between the two markers is written whole, so a download that comes or goes never leaves an old row behind.
function Get-SumRow([string]$Path, [string]$Label, [string]$Hash) {
    '<div class="sum"><span class="sum-file">' + (Split-Path $Path -Leaf) + '</span><span class="sum-meta">' + $Label + ', ' + (Get-Size $Path) +
        '</span><span class="v hash">' + $Hash.Substring(0, 32) + '<br>' + $Hash.Substring(32, 32) + '</span></div>'
}
$sumRows = (Get-SumRow $exe 'Windows 10/11 x64' $exeHash), (Get-SumRow $srcZip 'Source code' $srcHash) -join "`n"
$pages[$index] = Edit-SiteFact $pages[$index] '(?s)(<!-- sums: release\.ps1 writes this list -->\r?\n).*?(\r?\n<!-- /sums -->)' ('${1}' + $sumRows.Replace('$', '$$') + '${2}') 'the checksums list in index.html'
$pages[$index] = Edit-SiteFact $pages[$index] '(<p class="sums-ver">)KillerShell v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + "KillerShell $Tag") 'the checksums version in index.html'

foreach ($page in $factFiles -like '*.html') {
    $pages[$page] = Edit-SiteFact $pages[$page] '(id="verEgg"[^>]*>)v[0-9]+\.[0-9]+\.[0-9]+' ('${1}' + $Tag) "the footer version in $page"
}
if (-not $DryRun) { Assert-PublishableArtifact }
$commit = Save-ReleaseFacts -Version $Version -Commit $repo.Commit -Pages $pages -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 9    # Last stop before publishing
Stop-Rehearsal -Name 'KillerShell' -Version $Version -Assets $assets -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 10    # Pushing the commits and the tag
Assert-ReleaseSource
Assert-PublishableArtifact
Publish-Commits -Name 'KillerShell' -Version $Version -Branch $repo.Branch -Commit $commit

# ---------------------------------------------------------------------------------------------------------------------
Step 11    # Creating the GitHub release
Assert-PublishableArtifact
New-GitHubRelease -Name 'KillerShell' -Version $Version -NotesFile $notesFile -Assets $assets

# ---------------------------------------------------------------------------------------------------------------------
Step 13    # Refreshing thekiller.net
Assert-PublishableArtifact
Update-TheKillerSite

# ---------------------------------------------------------------------------------------------------------------------
Step 14    # Submitting to the Microsoft Store
# The Store downloads the installer from killershell.net/store, which serves it from the GitHub release.
Invoke-AfterRelease -What 'The Microsoft Store submission' -Retry "& '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl)" -Action {
    Write-Host '    Waiting for the Store to fetch the installer. This can take a while.'
    Invoke-Quiet -Warnings { & $storeScript @storeArgs }
    Write-Host "    $Tag is submitted. Certification takes up to three business days."
}

# ---------------------------------------------------------------------------------------------------------------------
Step 15    # What is live, and what is left
$live = @('WinGet and Chocolatey started by themselves on GitHub. A failure shows on the Actions tab.')
if ($Choco) {
    $live += "To retry Chocolatey, look at that run first, then start chocolatey-release.yml again with the tag $Tag."
    if ($ChocoApiKey) { $live += 'The Chocolatey API key given here is not used. The workflow has its own.' }
}
Show-ReleaseResult -Name 'KillerShell' -Version $Version -Url "https://github.com/SteveTheKiller/KillerShell/releases/tag/$Tag" `
    -Live $live -ByHand "Upload the landing page to Cloudflare Pages:  $PSScriptRoot\shell-landing"
