#Requires -Version 7.0
<#
.SYNOPSIS
    Read-only owner usage report for Hex Voice Assistant: GitHub downloads/traffic, public Microsoft Store listing and open issues.

.DESCRIPTION
    Answers the owner's 'how many people are using / downloading the software?' question as far as public data allows,
    without adding telemetry or writing anything to disk.

    * GitHub releases: sums ONLY .exe release assets (HexVoiceAssistant.exe and HexVoiceAssistant-<version>.exe) per
      release and in total. These are DOWNLOADS, not unique people: GitHub counts every download, including retries,
      updates and automated downloads. Downloads are cumulative over the life of each asset.
    * Latest published (non-prerelease) release: tag, published time, EXE downloads and the EXE asset breakdown.
    * GitHub 14-day traffic (views / clones, count and uniques) when the gh CLI is installed AND authenticated with
      push access to the repo. Traffic is a 14-day rolling window only; clones are largely CI/automation. Without gh
      or push access this section is reported as unavailable instead of failing.
    * Microsoft Store public listing (product 9P78DSH18B13, market US by default): title, release/update times,
      average rating and rating count. Public Store APIs do NOT expose installs, acquisitions, active devices/users or
      DAU; those live only in Partner Center -> Insights -> Apps and games -> Acquisitions / Usage.
    * Pro add-on 9MTRVT81M9J5: whether its public Store listing resolves (it is not publicly listed at the time of
      writing; 404 is expected and reported as 'not listed').
    * GitHub open issues (non-PR issues) and open pull requests separately. GitHub's open_issues_count includes PRs.

    GitHub releases/issues use public HTTPS via Invoke-RestMethod (no login required; if gh is authenticated its token
    is used in memory for a higher rate limit and is never printed or written). The Store endpoints are public HTTPS.
    The script performs GET requests only. It never writes files, never adds telemetry and never prints a token.

    Exit code is 0 whenever a report is produced, even if some sources are unavailable (each section has an 'ok'
    field in -Json and an explanatory line in the text output). Bad arguments throw and exit non-zero.

.PARAMETER Repo
    GitHub repository as owner/name (default Revolx/HexVoiceAssistant). A https://github.com/owner/name URL is also accepted.

.PARAMETER StoreProductId
    Microsoft Store product ID (default 9P78DSH18B13 = Hex Voice Assistant).

.PARAMETER ProAddonId
    Microsoft Store add-on ID to check for a public listing (default 9MTRVT81M9J5 = HexVoiceAssistantPro).

.PARAMETER Market
    Store market code (default US). Included in the Store API query and the report timestamp/market context.

.PARAMETER Locale
    Store locale (default en-US).

.PARAMETER DeviceFamily
    Store device family (default Windows.Desktop).

.PARAMETER TimeoutSec
    Per-request HTTP timeout in seconds, 5-120 (default 20). Applies to releases, issues, traffic and Store requests.

.PARAMETER Json
    Emit one JSON object (schemaVersion 1) instead of the human-readable report. Useful for snapshots:
    pwsh tools/usage-report.ps1 -Json | Set-Content (but note this script itself writes nothing).

.EXAMPLE
    pwsh tools/usage-report.ps1

.EXAMPLE
    pwsh tools/usage-report.ps1 -Json | ConvertFrom-Json

.EXAMPLE
    pwsh tools/usage-report.ps1 -Repo https://github.com/Revolx/HexVoiceAssistant -TimeoutSec 15

.NOTES
    Owner report; read-only. Requires PowerShell 7+. GitHub traffic needs an authenticated gh CLI with push access.
    See docs/ANALYTICS.md for definitions, caveats and the current snapshot.
#>
[CmdletBinding()]
param(
    [string]$Repo = 'Revolx/HexVoiceAssistant',
    [string]$StoreProductId = '9P78DSH18B13',
    [string]$ProAddonId = '9MTRVT81M9J5',
    [string]$Market = 'US',
    [string]$Locale = 'en-US',
    [string]$DeviceFamily = 'Windows.Desktop',
    [ValidateRange(5, 120)]
    [int]$TimeoutSec = 20,
    [switch]$Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# ---- small helpers ----------------------------------------------------------------------------------------------

function Get-Prop {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

# Never echo a token-like value from an error message, even though this script only ever puts tokens in request headers.
function Protect-Text {
    param([AllowNull()][string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return '' }
    $clean = $Text -replace '(?i)(gho_|ghp_|ghs_|ghr_|github_pat_)[A-Za-z0-9_]+', '[redacted]'
    $clean = $clean -replace '(?i)(authorization|bearer|token)\s*[:=]\s*\S+', '$1 [redacted]'
    return ($clean -replace '\s+', ' ').Trim()
}

function Get-ErrorStatusCode {
    param($ErrorRecord)
    try {
        $response = $ErrorRecord.Exception.Response
        if ($null -eq $response) { return $null }
        $status = Get-Prop $response 'StatusCode'
        if ($null -eq $status) { return $null }
        return [int]$status
    } catch { return $null }
}

function Get-RequestFailure {
    param($ErrorRecord)
    $code = Get-ErrorStatusCode $ErrorRecord
    if ($null -ne $code) {
        switch ($code) {
            401 { return 'HTTP 401 Unauthorized' }
            403 { return 'HTTP 403 Forbidden' }
            404 { return 'HTTP 404 Not Found' }
            429 { return 'HTTP 429 Too Many Requests' }
            default { return 'HTTP ' + $code }
        }
    }
    $message = Protect-Text ([string]$ErrorRecord.Exception.Message)
    if ($message -match 'timed out|timeout') { return 'request timed out' }
    if ([string]::IsNullOrWhiteSpace($message)) { return 'network error' }
    return $message
}

function Get-TextFailure {
    param($ErrorRecord, [string]$Label)
    $code = Get-ErrorStatusCode $ErrorRecord
    $base = Get-RequestFailure $ErrorRecord
    switch ($code) {
        404 { return "$Label returned HTTP 404 (not found, or not visible to this account)." }
        403 { return "$Label returned HTTP 403 (permission denied or rate limited)." }
        401 { return "$Label returned HTTP 401 (not signed in or token expired)." }
        default { return "$Label failed: $base" }
    }
}

function Format-Utc {
    param($Value)
    if ($null -eq $Value) { return $null }
    $invariant = [System.Globalization.CultureInfo]::InvariantCulture
    # PowerShell 7's Invoke-RestMethod converts ISO date strings to [DateTime] (UTC kind) by default; strings may also
    # arrive from other hosts. Handle both without a local-time shift.
    if ($Value -is [DateTimeOffset]) { return $Value.UtcDateTime.ToString('yyyy-MM-ddTHH:mm:ssZ', $invariant) }
    if ($Value -is [DateTime]) {
        if ($Value.Kind -eq [DateTimeKind]::Utc) { return $Value.ToString('yyyy-MM-ddTHH:mm:ssZ', $invariant) }
        if ($Value.Kind -eq [DateTimeKind]::Unspecified) { return [DateTime]::SpecifyKind($Value, [DateTimeKind]::Utc).ToString('yyyy-MM-ddTHH:mm:ssZ', $invariant) }
        return $Value.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ', $invariant)
    }
    $text = [string]$Value
    if ([string]::IsNullOrWhiteSpace($text)) { return $null }
    try {
        return [DateTimeOffset]::Parse($text, $invariant, [System.Globalization.DateTimeStyles]::AssumeUniversal -bor [System.Globalization.DateTimeStyles]::AdjustToUniversal).UtcDateTime.ToString('yyyy-MM-ddTHH:mm:ssZ', $invariant)
    } catch { return $text }
}

function Format-UtcMinute {
    param([AllowNull()][string]$Value)
    $utc = Format-Utc $Value
    if ($null -eq $utc -or $utc.Length -lt 16) { return $utc }
    return $utc.Substring(0, 16).Replace('T', ' ')
}

function Get-GhPath {
    $command = Get-Command gh -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $command -and -not [string]::IsNullOrWhiteSpace([string]$command.Source)) { return [string]$command.Source }
    $candidates = @(
        (Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'GitHub CLI\gh.exe')
    )
    foreach ($candidate in $candidates) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate)) { return $candidate }
    }
    return $null
}

# Uses the gh CLI only to read its existing login token into memory. The token is never printed or written.
function Get-GhToken {
    param([string]$GhPath)
    if ([string]::IsNullOrWhiteSpace($GhPath)) { return $null }
    $previousPrompt = $env:GH_PROMPT_DISABLED
    try {
        $env:GH_PROMPT_DISABLED = '1'
        # Capture the command output first (no pipeline) so $LASTEXITCODE is reliable in PowerShell 7.
        $raw = & $GhPath auth token --hostname github.com 2>$null
        $exitCode = $LASTEXITCODE
        $first = @($raw) | Select-Object -First 1
        if ($null -eq $exitCode -or $exitCode -ne 0 -or [string]::IsNullOrWhiteSpace([string]$first)) { return $null }
        return ([string]$first).Trim()
    } catch { return $null }
    finally {
        if ($null -eq $previousPrompt) { Remove-Item Env:GH_PROMPT_DISABLED -ErrorAction SilentlyContinue }
        else { $env:GH_PROMPT_DISABLED = $previousPrompt }
    }
}

# ---- arguments ---------------------------------------------------------------------------------------------------

$repoInput = $Repo.Trim().TrimEnd('/')
if ($repoInput -match '^https?://(?:www\.)?github\.com/(.+)$') { $repoInput = $Matches[1] }
if ($repoInput.EndsWith('.git', [StringComparison]::OrdinalIgnoreCase)) { $repoInput = $repoInput.Substring(0, $repoInput.Length - 4).TrimEnd('/') }
$repoParts = @($repoInput -split '/')
if ($repoParts.Count -ne 2 -or $repoParts[0] -notmatch '^[A-Za-z0-9_.-]+$' -or $repoParts[1] -notmatch '^[A-Za-z0-9_.-]+$') {
    throw "Invalid -Repo '$Repo'. Use owner/name, for example Revolx/HexVoiceAssistant, or a GitHub repository URL."
}
$Repo = "$($repoParts[0])/$($repoParts[1])"
$repoApi = 'https://api.github.com/repos/' + $repoParts[0] + '/' + $repoParts[1]

$storeId = $StoreProductId.Trim()
$proId = $ProAddonId.Trim()
if ([string]::IsNullOrWhiteSpace($storeId)) { throw 'Invalid -StoreProductId: enter a Microsoft Store product ID.' }
if ([string]::IsNullOrWhiteSpace($proId)) { throw 'Invalid -ProAddonId: enter a Microsoft Store add-on product ID.' }
foreach ($pair in @(@('Market', $Market), @('Locale', $Locale), @('DeviceFamily', $DeviceFamily))) {
    if ([string]::IsNullOrWhiteSpace([string]$pair[1]) -or $pair[1] -notmatch '^[A-Za-z0-9._-]+$') {
        throw "Invalid -$($pair[0]). Use letters, digits, dots, hyphens or underscores (for example US, en-US, Windows.Desktop)."
    }
}
$Market = $Market.Trim(); $Locale = $Locale.Trim(); $DeviceFamily = $DeviceFamily.Trim()

$generated = [DateTimeOffset]::Now
$invariant = [System.Globalization.CultureInfo]::InvariantCulture
$generatedAtUtc = $generated.UtcDateTime.ToString('yyyy-MM-ddTHH:mm:ssZ', $invariant)
$generatedAtLocal = $generated.ToString('yyyy-MM-ddTHH:mm:sszzz', $invariant)
$generatedHuman = $generated.ToString('yyyy-MM-dd HH:mm:ss zzz', $invariant)

$ghPath = Get-GhPath
$ghToken = Get-GhToken $ghPath

$publicGitHubHeaders = @{
    'User-Agent' = 'hexvoice-usage-report/1.0'
    'Accept' = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
}
$authGitHubHeaders = @{}
foreach ($key in $publicGitHubHeaders.Keys) { $authGitHubHeaders[$key] = $publicGitHubHeaders[$key] }
if ($null -ne $ghToken) { $authGitHubHeaders['Authorization'] = 'Bearer ' + $ghToken }

function Invoke-GitHubJson {
    param([string]$Uri, [hashtable]$Headers, [int]$TimeoutSec)
    return Invoke-RestMethod -Uri $Uri -Headers $Headers -Method Get -TimeoutSec $TimeoutSec -ErrorAction Stop
}

# Prefer the gh token (higher rate limit) but fall back to unauthenticated public access if the token is refused.
function Invoke-GitHubJsonSafe {
    param([string]$Uri, [hashtable]$AuthHeaders, [hashtable]$PublicHeaders, [int]$TimeoutSec)
    try {
        return Invoke-GitHubJson -Uri $Uri -Headers $AuthHeaders -TimeoutSec $TimeoutSec
    } catch {
        $code = Get-ErrorStatusCode $_
        if ($AuthHeaders.ContainsKey('Authorization') -and ($code -eq 401 -or $code -eq 403)) {
            return Invoke-GitHubJson -Uri $Uri -Headers $PublicHeaders -TimeoutSec $TimeoutSec
        }
        throw
    }
}

function Get-GitHubFailure {
    param($ErrorRecord)
    $code = Get-ErrorStatusCode $ErrorRecord
    $base = Get-RequestFailure $ErrorRecord
    if ($code -eq 404) { return "$base - repository '$Repo' was not found or is not public." }
    if ($code -eq 403 -or $code -eq 429) { return "$base - the GitHub API may be rate-limiting this IP (unauthenticated: 60 requests/hour) or the token lacks access; try again later." }
    return "$base"
}

# ---- GitHub releases + EXE downloads -----------------------------------------------------------------------------

$releaseItems = @()
$exeDownloadsTotal = $null
$exeAssetCount = $null
$latestRelease = $null
$releasesOk = $false
$releasesError = $null
$allReleases = [System.Collections.Generic.List[object]]::new()
try {
    for ($page = 1; $page -le 20; $page++) {
        # Invoke-RestMethod returns a JSON array as one Object[] value in PowerShell 7; unwrap it explicitly.
        $batchResult = Invoke-GitHubJsonSafe -Uri "$repoApi/releases?per_page=100&page=$page" -AuthHeaders $authGitHubHeaders -PublicHeaders $publicGitHubHeaders -TimeoutSec $TimeoutSec
        $batch = @($batchResult)
        if ($batch.Count -eq 0) { break }
        foreach ($release in $batch) { $allReleases.Add($release) }
        if ($batch.Count -lt 100) { break }
    }

    $total = [long]0
    $assetTotal = 0
    $items = [System.Collections.Generic.List[object]]::new()
    foreach ($release in $allReleases) {
        if ((Get-Prop $release 'draft') -eq $true) { continue }
        $assets = @(Get-Prop $release 'assets')
        $exeAssets = [System.Collections.Generic.List[object]]::new()
        $downloads = [long]0
        foreach ($asset in $assets) {
            $assetName = [string](Get-Prop $asset 'name')
            if ($assetName -notmatch '(?i)\.exe$') { continue }
            $downloadCount = [long](Get-Prop $asset 'download_count')
            $exeAssets.Add([pscustomobject][ordered]@{ name = $assetName; downloads = $downloadCount })
            $downloads += $downloadCount
        }
        $total += $downloads
        $assetTotal += $exeAssets.Count
        $items.Add([pscustomobject][ordered]@{
            tag = [string](Get-Prop $release 'tag_name')
            name = [string](Get-Prop $release 'name')
            publishedAtUtc = Format-Utc ([string](Get-Prop $release 'published_at'))
            prerelease = [bool](Get-Prop $release 'prerelease')
            htmlUrl = [string](Get-Prop $release 'html_url')
            exeDownloads = $downloads
            exeAssets = @($exeAssets)
        })
    }

    $sorted = @($items | Sort-Object -Property @{ Expression = { if ($_.publishedAtUtc) { $_.publishedAtUtc } else { '' } }; Descending = $true }, @{ Expression = { $_.tag }; Descending = $false })
    $latest = @($sorted | Where-Object { -not $_.prerelease } | Select-Object -First 1)
    if ($latest.Count -gt 0) { $latestRelease = $latest[0] }
    $releaseItems = @($sorted)
    $exeDownloadsTotal = $total
    $exeAssetCount = $assetTotal
    $releasesOk = $true
} catch {
    $releasesOk = $false
    $releasesError = Get-GitHubFailure $_
    $releaseItems = @()
    $exeDownloadsTotal = $null
    $exeAssetCount = $null
    $latestRelease = $null
}

# ---- GitHub open issues (excludes pull requests) -----------------------------------------------------------------

$issuesOk = $false
$issuesError = $null
$openIssues = $null
$openPullRequests = $null
$issueItems = @()
$issuesTruncated = $false
try {
    $allOpen = [System.Collections.Generic.List[object]]::new()
    for ($page = 1; $page -le 10; $page++) {
        $batchResult = Invoke-GitHubJsonSafe -Uri "$repoApi/issues?state=open&per_page=100&page=$page" -AuthHeaders $authGitHubHeaders -PublicHeaders $publicGitHubHeaders -TimeoutSec $TimeoutSec
        $batch = @($batchResult)
        if ($batch.Count -eq 0) { break }
        foreach ($entry in $batch) { $allOpen.Add($entry) }
        if ($batch.Count -lt 100) { break }
        if ($page -eq 10) { $issuesTruncated = $true }
    }
    $issueList = [System.Collections.Generic.List[object]]::new()
    $prCount = 0
    foreach ($entry in $allOpen) {
        if ($null -ne (Get-Prop $entry 'pull_request')) { $prCount++; continue }
        $issueList.Add([pscustomobject][ordered]@{
            number = [int](Get-Prop $entry 'number')
            title = [string](Get-Prop $entry 'title')
            createdAtUtc = Format-Utc ([string](Get-Prop $entry 'created_at'))
            htmlUrl = [string](Get-Prop $entry 'html_url')
        })
    }
    $issueItems = @($issueList)
    $openIssues = $issueList.Count
    $openPullRequests = $prCount
    $issuesOk = $true
} catch {
    $issuesOk = $false
    $issuesError = Get-GitHubFailure $_
    $openIssues = $null
    $openPullRequests = $null
    $issueItems = @()
}

# ---- GitHub traffic (14-day window; needs authenticated gh with push access) ---------------------------------------

$trafficOk = $false
$trafficError = $null
$viewsInfo = $null
$clonesInfo = $null
$trafficNote = '14-day rolling window from the GitHub traffic API. Clones are repository clones and are often CI/automation, not users; views are page views, not installs.'
if ($null -eq $ghPath) {
    $trafficError = 'gh CLI not found. Install GitHub CLI, run "gh auth login" with an account that has push access to the repo, then re-run. Releases/issues/Store above work without gh.'
} elseif ($null -eq $ghToken) {
    $trafficError = 'gh CLI is installed but not authenticated. Run "gh auth login" with an account that has push access to the repo; the traffic API is not public.'
} else {
    $trafficHeaders = @{ 'User-Agent' = 'hexvoice-usage-report/1.0'; 'Accept' = 'application/vnd.github+json'; 'X-GitHub-Api-Version' = '2022-11-28'; 'Authorization' = 'Bearer ' + $ghToken }
    $viewsError = $null
    $clonesError = $null
    try {
        $viewsRaw = Invoke-RestMethod -Uri "$repoApi/traffic/views" -Headers $trafficHeaders -Method Get -TimeoutSec $TimeoutSec -ErrorAction Stop
        $days = @(Get-Prop $viewsRaw 'views')
        $start = $null; $end = $null
        if ($days.Count -gt 0) {
            $start = Format-Utc ([string](Get-Prop $days[0] 'timestamp')); $end = Format-Utc ([string](Get-Prop $days[$days.Count - 1] 'timestamp'))
            if ($null -ne $start -and $start.Length -ge 10) { $start = $start.Substring(0, 10) }
            if ($null -ne $end -and $end.Length -ge 10) { $end = $end.Substring(0, 10) }
        }
        $viewsInfo = [pscustomobject][ordered]@{ count = [long](Get-Prop $viewsRaw 'count'); uniques = [long](Get-Prop $viewsRaw 'uniques'); windowStartUtc = $start; windowEndUtc = $end }
    } catch {
        $code = Get-ErrorStatusCode $_
        if ($code -eq 403) { $viewsError = 'views: HTTP 403 - GitHub traffic needs push access for the authenticated gh account; it is not public.' }
        elseif ($code -eq 404) { $viewsError = 'views: HTTP 404 - repository not found or no push access.' }
        else { $viewsError = 'views: ' + (Get-RequestFailure $_) }
    }
    try {
        $clonesRaw = Invoke-RestMethod -Uri "$repoApi/traffic/clones" -Headers $trafficHeaders -Method Get -TimeoutSec $TimeoutSec -ErrorAction Stop
        $days = @(Get-Prop $clonesRaw 'clones')
        $start = $null; $end = $null
        if ($days.Count -gt 0) {
            $start = Format-Utc ([string](Get-Prop $days[0] 'timestamp')); $end = Format-Utc ([string](Get-Prop $days[$days.Count - 1] 'timestamp'))
            if ($null -ne $start -and $start.Length -ge 10) { $start = $start.Substring(0, 10) }
            if ($null -ne $end -and $end.Length -ge 10) { $end = $end.Substring(0, 10) }
        }
        $clonesInfo = [pscustomobject][ordered]@{ count = [long](Get-Prop $clonesRaw 'count'); uniques = [long](Get-Prop $clonesRaw 'uniques'); windowStartUtc = $start; windowEndUtc = $end }
    } catch {
        $code = Get-ErrorStatusCode $_
        if ($code -eq 403) { $clonesError = 'clones: HTTP 403 - GitHub traffic needs push access for the authenticated gh account; it is not public.' }
        elseif ($code -eq 404) { $clonesError = 'clones: HTTP 404 - repository not found or no push access.' }
        else { $clonesError = 'clones: ' + (Get-RequestFailure $_) }
    }
    if ($null -ne $viewsInfo -and $null -ne $clonesInfo) { $trafficOk = $true }
    else {
        $parts = @()
        if ($null -ne $viewsError) { $parts += $viewsError }
        if ($null -ne $clonesError) { $parts += $clonesError }
        if ($parts.Count -eq 0) { $parts += 'GitHub traffic API did not return data.' }
        $trafficError = ($parts -join ' | ')
    }
}

# ---- Microsoft Store public listing -------------------------------------------------------------------------------

$storeBase = 'https://storeedgefd.dsx.mp.microsoft.com/v9.0/products/'
$storeQuery = '?market=' + [uri]::EscapeDataString($Market) + '&locale=' + [uri]::EscapeDataString($Locale) + '&deviceFamily=' + [uri]::EscapeDataString($DeviceFamily)
$storeHeaders = @{ 'User-Agent' = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) hexvoice-usage-report/1.0'; 'Accept' = 'application/json' }
$storeListingUrl = 'https://apps.microsoft.com/detail/' + [uri]::EscapeDataString($storeId)

$storeOk = $false
$storeListingStatus = 'unavailable'
$storeError = $null
$storeInfo = $null
try {
    $storeRaw = Invoke-RestMethod -Uri ($storeBase + [uri]::EscapeDataString($storeId) + $storeQuery) -Headers $storeHeaders -Method Get -TimeoutSec $TimeoutSec -ErrorAction Stop
    $payload = Get-Prop $storeRaw 'Payload'
    $title = [string](Get-Prop $payload 'Title')
    if ($null -eq $payload -or [string]::IsNullOrWhiteSpace($title)) {
        $storeListingStatus = 'unavailable'
        $storeError = 'the Store API returned no product listing payload.'
    } else {
        $average = Get-Prop $payload 'AverageRating'
        $ratingCountRaw = Get-Prop $payload 'RatingCount'
        $averageValue = $null; if ($null -ne $average) { $averageValue = [double]$average }
        $ratingCountValue = $null; if ($null -ne $ratingCountRaw) { $ratingCountValue = [int]$ratingCountRaw }
        $storeInfo = [pscustomobject][ordered]@{
            ok = $true
            listingStatus = 'live'
            error = $null
            title = $title
            productId = $storeId
            releaseDateUtc = Format-Utc ([string](Get-Prop $payload 'ReleaseDateUtc'))
            lastUpdateDateUtc = Format-Utc ([string](Get-Prop $payload 'LastUpdateDateUtc'))
            averageRating = $averageValue
            ratingCount = $ratingCountValue
            displayPrice = [string](Get-Prop $payload 'DisplayPrice')
            publisherName = [string](Get-Prop $payload 'PublisherName')
            developerName = [string](Get-Prop $payload 'DeveloperName')
            isDownloadable = (Get-Prop $payload 'IsDownloadable')
            packageFamilyNames = @(Get-Prop $payload 'PackageFamilyNames')
            listingUrl = $storeListingUrl
            market = $Market
            locale = $Locale
            deviceFamily = $DeviceFamily
            note = 'Public listing metadata only. Installs, acquisitions, active devices/users and DAU are not public; see Partner Center Insights (Acquisitions / Usage).'
        }
        $storeOk = $true
        $storeListingStatus = 'live'
    }
} catch {
    $code = Get-ErrorStatusCode $_
    if ($code -eq 404) {
        $storeListingStatus = 'not-found'
        $storeError = "Public Store listing was not found (HTTP 404) for product $storeId in market $Market."
    } else {
        $storeListingStatus = 'unavailable'
        $storeError = 'Store listing unavailable: ' + (Get-RequestFailure $_)
    }
}
if ($null -eq $storeInfo) {
    $storeInfo = [pscustomobject][ordered]@{
        ok = $false
        listingStatus = $storeListingStatus
        error = $storeError
        productId = $storeId
        listingUrl = $storeListingUrl
        market = $Market
        locale = $Locale
        deviceFamily = $DeviceFamily
    }
}

# ---- Pro add-on listing (expected 404 while not publicly listed) ---------------------------------------------------

$proOk = $false
$proListed = $null
$proStatusCode = $null
$proTitle = $null
$proError = $null
$proInfo = $null
try {
    $proRaw = Invoke-RestMethod -Uri ($storeBase + [uri]::EscapeDataString($proId) + $storeQuery) -Headers $storeHeaders -Method Get -TimeoutSec $TimeoutSec -ErrorAction Stop
    $proPayload = Get-Prop $proRaw 'Payload'
    $proTitle = [string](Get-Prop $proPayload 'Title')
    $proOk = $true
    $proListed = -not [string]::IsNullOrWhiteSpace($proTitle)
    $proStatusCode = 200
} catch {
    $code = Get-ErrorStatusCode $_
    $proStatusCode = $code
    if ($code -eq 404) {
        $proOk = $true
        $proListed = $false
    } else {
        $proOk = $false
        $proListed = $null
        $proError = 'Add-on listing check failed: ' + (Get-RequestFailure $_)
    }
}
$proNote = if ($proListed -eq $true) {
    'Public add-on listing found. Add-on acquisitions/sales are only in Partner Center (Add-on acquisitions).'
} elseif ($proListed -eq $false) {
    'Not publicly listed: the Store product endpoint returned HTTP 404 at check. Add-on sales/installs are not public; if it becomes listed, Partner Center add-on acquisitions/usage is the source.'
} else {
    'Could not determine whether the add-on is publicly listed.'
}
$proInfo = [pscustomobject][ordered]@{
    ok = $proOk
    listed = $proListed
    statusCode = $proStatusCode
    productId = $proId
    title = $proTitle
    listingUrl = $(if ($proListed -eq $true) { 'https://apps.microsoft.com/detail/' + [uri]::EscapeDataString($proId) } else { $null })
    error = $proError
    note = $proNote
    market = $Market
    locale = $Locale
}

# ---- report object -----------------------------------------------------------------------------------------------

$caveats = @(
    'GitHub EXE downloads are DOWNLOADS, not unique people or active users. GitHub counts every download, including retries, updates, the same person downloading several versions, and automated/CI downloads. Counts are cumulative.',
    'GitHub traffic is a 14-day rolling window only (the API may lag a day or two); clones are mostly CI/automation; views are not installs. It needs an authenticated gh CLI with push access.',
    'Microsoft Store installs, acquisitions, active devices/users and DAU are not public. They are only in Partner Center -> Insights -> Apps and games -> Acquisitions / Usage (or Add-on acquisitions for Pro). Store analytics can lag.',
    'The app has no account, analytics or developer telemetry; no usage ping exists in 0.48. Store builds make no GitHub requests. See docs/PRIVACY.md.',
    'The Pro add-on is not publicly listed at check (HTTP 404). Its sales would only appear in Partner Center.'
)

$report = [pscustomobject][ordered]@{
    schemaVersion = 1
    report = 'hexvoice-usage-report'
    generatedAtUtc = $generatedAtUtc
    generatedAtLocal = $generatedAtLocal
    repo = $Repo
    storeProductId = $storeId
    proAddonId = $proId
    market = $Market
    locale = $Locale
    deviceFamily = $DeviceFamily
    github = [pscustomobject][ordered]@{
        releases = [pscustomobject][ordered]@{
            ok = $releasesOk
            error = $releasesError
            count = $(if ($releasesOk) { $releaseItems.Count } else { $null })
            exeDownloadsTotal = $exeDownloadsTotal
            exeAssetCount = $exeAssetCount
            claim = 'DOWNLOADS, not unique people. Sum of .exe release-asset download counts (cumulative).'
            latestRelease = $latestRelease
            items = @($releaseItems)
        }
        traffic = [pscustomobject][ordered]@{
            ok = $trafficOk
            error = $trafficError
            windowDays = 14
            views = $viewsInfo
            clones = $clonesInfo
            note = $trafficNote
        }
        issues = [pscustomobject][ordered]@{
            ok = $issuesOk
            error = $issuesError
            openIssues = $openIssues
            openPullRequests = $openPullRequests
            items = @($issueItems)
            truncated = $issuesTruncated
            note = 'openIssues counts only non-PR issues. GitHub open_issues_count also includes pull requests; openPullRequests is reported separately.'
        }
    }
    storeListing = $storeInfo
    proAddonListing = $proInfo
    caveats = @($caveats)
}

# ---- JSON output -------------------------------------------------------------------------------------------------

if ($Json) {
    $report | ConvertTo-Json -Depth 10
    exit 0
}

# ---- human-readable output ---------------------------------------------------------------------------------------

$lines = [System.Collections.Generic.List[string]]::new()
function Add-Line { param([string]$Text = '') [void]$lines.Add($Text) }

Add-Line 'Hex Voice Assistant - owner usage report'
Add-Line ('Generated: ' + $generatedHuman + '  (UTC ' + $generatedAtUtc + ')')
Add-Line ('Repository: ' + $Repo)
Add-Line ('Store: ' + $storeId + '  |  market ' + $Market + '  |  locale ' + $Locale + '  |  ' + $DeviceFamily)
Add-Line 'Read-only report. Not a user count. No telemetry is collected by the app; see docs/ANALYTICS.md.'
Add-Line ''

Add-Line '== GitHub releases - EXE DOWNLOADS (DOWNLOADS, not unique people) =='
if ($releasesOk) {
    Add-Line ('Total: ' + $exeDownloadsTotal + ' EXE downloads across ' + $releaseItems.Count + ' releases (' + $exeAssetCount + ' EXE assets).')
    Add-Line '  GitHub counts every download (retries, updates, repeat downloads, automation). Cumulative. Not users.'
    if ($null -ne $latestRelease) {
        Add-Line ('Latest release: ' + $latestRelease.tag + ' - ' + $latestRelease.exeDownloads + ' EXE downloads (published ' + $latestRelease.publishedAtUtc + ')')
        if (@($latestRelease.exeAssets).Count -gt 0) {
            foreach ($asset in @($latestRelease.exeAssets)) { Add-Line ('  ' + $asset.name + ': ' + $asset.downloads) }
        } else { Add-Line '  (no .exe assets on the latest release)' }
    } else { Add-Line 'Latest release: none found.' }
    Add-Line ''
    Add-Line 'Per release (newest first):  tag | published (UTC) | EXE downloads | EXE assets'
    foreach ($item in $releaseItems) {
        $tagText = if ($item.tag.Length -lt 12) { $item.tag.PadRight(12) } else { $item.tag }
        Add-Line ('  ' + $tagText + ' | ' + (Format-UtcMinute $item.publishedAtUtc) + ' | ' + $item.exeDownloads + ' | ' + @($item.exeAssets).Count)
    }
} else {
    Add-Line ('Releases unavailable: ' + $releasesError)
    Add-Line '  Re-run when GitHub is reachable (or set -TimeoutSec higher).'
}
Add-Line ''

Add-Line '== GitHub open items =='
if ($issuesOk) {
    Add-Line ('Open issues: ' + $openIssues + '   (non-PR issues only)')
    Add-Line ('Open pull requests: ' + $openPullRequests + '   (GitHub open_issues_count includes PRs; not counted as issues here)')
    foreach ($issue in $issueItems) { Add-Line ('  #' + $issue.number + ' ' + $issue.title) }
    if ($issuesTruncated) { Add-Line '  (more than 1,000 open items; count is a lower bound)' }
} else {
    Add-Line ('Open issues unavailable: ' + $issuesError)
}
Add-Line ''

Add-Line '== GitHub traffic - last 14 days (authenticated gh CLI only) =='
if ($null -ne $viewsInfo) {
    $window = ''
    if ($viewsInfo.windowStartUtc -and $viewsInfo.windowEndUtc) { $window = '  window ' + $viewsInfo.windowStartUtc + ' to ' + $viewsInfo.windowEndUtc + ' UTC' }
    Add-Line ('Views: ' + $viewsInfo.count + ' (' + $viewsInfo.uniques + ' unique visitors)' + $window)
}
if ($null -ne $clonesInfo) {
    $window = ''
    if ($clonesInfo.windowStartUtc -and $clonesInfo.windowEndUtc) { $window = '  window ' + $clonesInfo.windowStartUtc + ' to ' + $clonesInfo.windowEndUtc + ' UTC' }
    Add-Line ('Clones: ' + $clonesInfo.count + ' (' + $clonesInfo.uniques + ' unique cloners)' + $window + ' - mostly CI/automation, not users')
}
if (-not $trafficOk) { Add-Line ('Traffic unavailable: ' + $trafficError) }
Add-Line '  Rolling 14-day window, not cumulative. Views are not installs; clones are largely bots/CI. Requires gh auth + push access.'
Add-Line ''

Add-Line '== Microsoft Store - public listing =='
if ($storeOk) {
    Add-Line ('Status: Live (public Store API returned a listing)  |  title: ' + $storeInfo.title + '  |  product: ' + $storeInfo.productId)
    Add-Line ('Released (UTC): ' + $storeInfo.releaseDateUtc)
    Add-Line ('Last updated (UTC): ' + $storeInfo.lastUpdateDateUtc)
    Add-Line ('Rating: ' + $storeInfo.averageRating + ' from ' + $storeInfo.ratingCount + ' ratings')
    Add-Line ('Price: ' + $storeInfo.displayPrice + '  |  publisher: ' + $storeInfo.publisherName)
    Add-Line ('Listing: ' + $storeInfo.listingUrl)
} else {
    Add-Line ('Store listing status: ' + $storeListingStatus + ' - ' + $storeError)
}
Add-Line '  Installs, acquisitions, active devices/users and DAU are NOT public. Use Partner Center (Insights -> Apps and games -> Acquisitions / Usage).'
Add-Line ''

Add-Line '== Microsoft Store - Pro add-on =='
if ($proListed -eq $true) {
    Add-Line ('Product ' + $proId + ': publicly listed' + $(if ($proTitle) { ' - ' + $proTitle } else { '' }))
} elseif ($proListed -eq $false) {
    Add-Line ('Product ' + $proId + ': not publicly listed (HTTP 404 at check).')
} else {
    Add-Line ('Product ' + $proId + ': listing check failed - ' + $proError)
}
Add-Line '  Add-on sales/installs are not public; if listed, Partner Center Add-on acquisitions / Usage is the source.'
Add-Line ''

Add-Line '== What these numbers do and do not tell you =='
foreach ($caveat in $caveats) { Add-Line ('- ' + $caveat) }
Add-Line ''
Add-Line 'Full guide and the 26 Dec 2026 snapshot: docs/ANALYTICS.md'

$lines -join [Environment]::NewLine | Write-Output
exit 0
