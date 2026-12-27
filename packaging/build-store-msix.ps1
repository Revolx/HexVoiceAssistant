<#
.SYNOPSIS
    Builds the Microsoft Store (MSIX) package for Hex Voice Assistant.

.DESCRIPTION
    Publishes the self-contained win-x64 EXE, combines it with the Store assets and a generated
    AppxManifest.xml, packs an .msix with the Windows SDK MakeAppx, and (by default) signs it with a
    local self-signed development certificate whose subject exactly matches the manifest Publisher.

    Store flow:
      1. Reserve the app name in Partner Center and open the Product identity page.
      2. Copy store-identity.example.json to store-identity.json and fill in the three identity values
         (Name, Publisher, PublisherDisplayName) exactly as Partner Center shows them.
      3. Run this script (Windows PowerShell 5.1):  powershell -ExecutionPolicy Bypass -File packaging\build-store-msix.ps1
      4. Upload the resulting .msix and complete the Store listing. The Store re-signs the package.

    -Dev builds a local-only package with a test identity (never submit -Dev output).
    -InstallTest exports/trusts the dev certificate for the current user and installs the package.
#>
param(
    [switch]$Dev,
    [string]$IdentityFile = (Join-Path $PSScriptRoot 'store-identity.json'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'out'),
    [switch]$SkipPublish,
    [switch]$NoSign,
    [switch]$InstallTest,
    [switch]$RegisterLoose,
    [switch]$SkipTimestamp
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repo 'src\HexVoiceAssistant\HexVoiceAssistant.csproj'
$work = Join-Path $PSScriptRoot '.work'
$publishDir = Join-Path $work 'publish'
$stage = Join-Path $work 'stage'

# ----- version from the project -----
[xml]$project = Get-Content -Raw -LiteralPath $csproj
$rawVersion = @($project.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $rawVersion) { throw 'Could not read Version from the project file.' }
$parts = ([string]$rawVersion).Split('.')
if ($parts.Count -eq 3) { $parts = @($parts[0], $parts[1], $parts[2], '0') }
if ($parts.Count -ne 4) { throw ('MSIX needs a 4-part version; project version is ' + $rawVersion) }
$version = $parts -join '.'
$displayVersion = @($parts | Select-Object -First 3) -join '.'

# ----- identity -----
if ($Dev) {
    $identity = [pscustomobject]@{
        identityName = 'Revolx.HexVoiceAssistantDev'
        publisher = 'CN=RevolxDev'
        publisherDisplayName = 'Revolx (dev)'
        displayName = 'Hex Voice Assistant'
        shortName = 'Hex Voice Assistant'
        description = 'Voice commands and a live System dashboard for Windows.'
    }
    Write-Host 'Using DEV identity (local testing only; never submit a -Dev package).' -ForegroundColor Yellow
} else {
    if (-not (Test-Path -LiteralPath $IdentityFile)) {
        throw ('Missing ' + $IdentityFile + '. Copy store-identity.example.json to store-identity.json and fill in the exact Package/Identity/Name, Package/Identity/Publisher and PublisherDisplayName values from Partner Center -> Product identity. For a local test run: -Dev')
    }
    $identity = Get-Content -Raw -LiteralPath $IdentityFile | ConvertFrom-Json
    foreach ($field in @('identityName', 'publisher', 'publisherDisplayName', 'displayName', 'shortName', 'description')) {
        $value = [string]$identity.$field
        if ([string]::IsNullOrWhiteSpace($value) -or $value -like '*REPLACE*') {
            throw ('store-identity.json field ' + $field + ' is missing or still a placeholder.')
        }
    }
    if ([string]$identity.publisher -notmatch '^CN=') {
        throw 'store-identity.json publisher must be the full Store Publisher value (it starts with CN=).'
    }
}
if (([string]$identity.displayName).Length -gt 256 -or ([string]$identity.description).Length -gt 2048) { throw 'DisplayName/Description too long for the manifest.' }

$out = if ([System.IO.Path]::IsPathRooted($OutDir)) { $OutDir } else { Join-Path $repo $OutDir }
New-Item -ItemType Directory -Force -Path $out | Out-Null

# ----- publish the app -----
if (-not $SkipPublish) {
    if (Test-Path -LiteralPath $publishDir) { Remove-Item -LiteralPath $publishDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
    Write-Host ('Publishing self-contained win-x64 app for v' + $displayVersion + ' ...') -ForegroundColor Cyan
    & dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=false -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $publishDir
    if ($LASTEXITCODE -ne 0) { throw ('dotnet publish failed with exit code ' + $LASTEXITCODE) }
}
$exe = Join-Path $publishDir 'HexVoiceAssistant.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw ('Published EXE not found: ' + $exe) }

# ----- stage -----
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item -LiteralPath $exe -Destination (Join-Path $stage 'HexVoiceAssistant.exe')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Assets') -Destination (Join-Path $stage 'Assets') -Recurse
Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $stage 'LICENSE')
Copy-Item -LiteralPath (Join-Path $repo 'THIRD_PARTY_NOTICES.md') -Destination (Join-Path $stage 'THIRD_PARTY_NOTICES.md')

$template = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'AppxManifest.template.xml')
$values = @{
    '{{IDENTITY_NAME}}' = [string]$identity.identityName
    '{{PUBLISHER}}' = [string]$identity.publisher
    '{{PUBLISHER_DISPLAY_NAME}}' = [string]$identity.publisherDisplayName
    '{{DISPLAY_NAME}}' = [string]$identity.displayName
    '{{SHORT_NAME}}' = [string]$identity.shortName
    '{{DESCRIPTION}}' = [string]$identity.description
    '{{VERSION}}' = $version
}
foreach ($key in $values.Keys) {
    $template = $template.Replace($key, [System.Security.SecurityElement]::Escape($values[$key]))
}
$utf8 = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Join-Path $stage 'AppxManifest.xml'), $template, $utf8)

# ----- MakeAppx / SignTool from the Windows SDK -----
$kits = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$makeappx = Get-ChildItem -LiteralPath $kits -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '[\\/]x64[\\/]makeappx.exe$' } | Sort-Object FullName -Descending | Select-Object -First 1
$signtool = Get-ChildItem -LiteralPath $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '[\\/]x64[\\/]signtool.exe$' } | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeappx) { throw 'makeappx.exe not found. Install the Windows 10/11 SDK (Windows Kits 10).' }
if (-not $NoSign -and -not $signtool) { throw 'signtool.exe not found. Install the Windows 10/11 SDK (Windows Kits 10).' }

$suffix = if ($Dev) { '-dev' } else { '' }
$msix = Join-Path $out ('HexVoiceAssistant-' + $displayVersion + '-x64' + $suffix + '.msix')
if (Test-Path -LiteralPath $msix) { Remove-Item -LiteralPath $msix -Force }
Write-Host ('Packing ' + $msix + ' ...') -ForegroundColor Cyan
& $makeappx.FullName pack /d $stage /p $msix /o
if ($LASTEXITCODE -ne 0) { throw ('MakeAppx failed with exit code ' + $LASTEXITCODE) }

# ----- sign with a local development certificate (subject must equal manifest Publisher) -----
$cert = $null
if (-not $NoSign) {
    $subject = [string]$identity.publisher
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object {
        $_.Subject -eq $subject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date)
    } | Sort-Object NotAfter -Descending | Select-Object -First 1
    if (-not $cert) {
        Write-Host ('Creating a local development signing certificate for ' + $subject + ' ...') -ForegroundColor Cyan
        $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject -FriendlyName ('Hex Voice Assistant local signing (' + $identity.identityName + ')') -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 -CertStoreLocation 'Cert:\CurrentUser\My' -NotAfter (Get-Date).AddYears(1)
    }
    # SignTool for AppX/MSIX needs a PFX file path (the /sha1 store lookup is not supported for package signing).
    $pfx = Join-Path $work 'local-signing.pfx'
    $pfxPass = [Guid]::NewGuid().ToString('N')
    $securePfxPass = ConvertTo-SecureString -String $pfxPass -AsPlainText -Force
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $securePfxPass -Force | Out-Null
    $signed = $false
    if (-not $SkipTimestamp) {
        & $signtool.FullName sign /fd SHA256 /f $pfx /p $pfxPass /tr 'http://timestamp.digicert.com' /td SHA256 $msix
        if ($LASTEXITCODE -eq 0) { $signed = $true }
        else { Write-Host 'Timestamped signing failed; retrying without a timestamp ...' -ForegroundColor Yellow }
    }
    if (-not $signed) {
        & $signtool.FullName sign /fd SHA256 /f $pfx /p $pfxPass $msix
        if ($LASTEXITCODE -ne 0) { throw ('signtool failed with exit code ' + $LASTEXITCODE + '. The package was built unsigned at ' + $msix) }
    }
    Write-Host ('Signed with local development certificate ' + $cert.Thumbprint + ' (subject ' + $cert.Subject + ').') -ForegroundColor Green
    Write-Host 'A local development certificate is fine for local testing and Store submission; the Store re-signs the package. Do not distribute this certificate or package outside the Store.' -ForegroundColor Yellow
}

# ----- optional local loose-layout registration (developer mode; no admin trust needed) -----
if ($RegisterLoose) {
    $manifestPath = Join-Path $stage 'AppxManifest.xml'
    Write-Host ('Registering loose layout for local testing: ' + $manifestPath) -ForegroundColor Cyan
    Add-AppxPackage -Register $manifestPath -ForceApplicationShutdown
    $pkg = Get-AppxPackage | Where-Object { $_.Name -eq $identity.identityName } | Select-Object -First 1
    if ($pkg) { Write-Host ('Registered: ' + $pkg.PackageFullName + ' -> ' + $pkg.InstallLocation) -ForegroundColor Green }
    Write-Host 'Loose registration needs Windows Settings > System > For developers > Developer Mode on; it points at packaging\.work\stage (rebuilds update it). Use -InstallTest (admin/dev cert trust) for a normal installed-package test.' -ForegroundColor Yellow
}

# ----- optional local install test -----
if ($InstallTest) {
    if (-not $cert) { throw '-InstallTest needs a signed package (do not combine with -NoSign).' }
    $cer = Join-Path $out ('HexVoiceAssistant' + $suffix + '-devcert.cer')
    Export-Certificate -Cert $cert -FilePath $cer -Force | Out-Null
    Write-Host ('Trusting ' + $cer + ' for the current user (TrustedPeople) ...') -ForegroundColor Cyan
    Import-Certificate -CertStoreLocation 'Cert:\CurrentUser\TrustedPeople' -FilePath $cer | Out-Null
    Write-Host ('Installing ' + $msix + ' ...') -ForegroundColor Cyan
    try { Add-AppxPackage -Path $msix -ForceApplicationShutdown -ErrorAction Stop }
    catch { Write-Host ('Installing the signed package failed: ' + $_.Exception.Message) -ForegroundColor Yellow; Write-Host 'For a local test without admin, enable Developer Mode and use -RegisterLoose (or trust the .cer in LocalMachine\Root/TrustedPeople as admin).' -ForegroundColor Yellow; throw }
    $pkg = Get-AppxPackage | Where-Object { $_.Name -eq $identity.identityName } | Select-Object -First 1
    if ($pkg) { Write-Host ('Installed: ' + $pkg.PackageFullName + ' -> ' + $pkg.InstallLocation) -ForegroundColor Green }
}

$sha = (Get-FileHash -LiteralPath $msix -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host ''
Write-Host ('MSIX: ' + $msix)
Write-Host ('Size: ' + (Get-Item -LiteralPath $msix).Length + ' bytes')
Write-Host ('SHA256: ' + $sha)
Write-Host ('Identity: Name=' + $identity.identityName + '; Publisher=' + $identity.publisher + '; PublisherDisplayName=' + $identity.publisherDisplayName + '; Version=' + $version)
if ($Dev) { Write-Host 'DEV package - for local testing only. Do not submit it to the Store.' -ForegroundColor Yellow }
else { Write-Host 'Store-ready identity used. Submit this .msix in Partner Center; the Store re-signs it with Microsoft certificate.' -ForegroundColor Green }
