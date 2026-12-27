# Owner usage analytics

How many people are using Hex Voice Assistant, and how many have downloaded it? This guide is the owner's answer key: what can be measured, from where, what the numbers actually mean, and what cannot be known without telemetry. It accompanies the read-only report [`tools/usage-report.ps1`](../tools/usage-report.ps1); the baseline below is the output from this machine on 26 December 2026. **Current status update (27 December 2026): the Pro add-on `9MTRVT81M9J5` is now in the Store** (listed; US$9.99 one-time add-on) — the 26 Dec raw snapshot below predates that and showed a 404.

> **In one paragraph.** As of 26 December 2026 the public signals are: **238 GitHub EXE downloads across 54 releases** (latest v0.47.0: 3), a **live Microsoft Store listing** (released 24 Dec 2026 19:50 UTC, 0 ratings), **14-day repo traffic of 29 views / 8 uniques** and **2,184 clones / 492 uniques** (mostly automation), and **0 open issues** (1 open PR). These are downloads and traffic, **not unique people or active users**. Store installs, acquisitions, active devices and DAU are **not public**; they are only in Partner Center. Hex Voice Assistant has **no telemetry**, and 0.48 adds none. The **Pro add-on `9MTRVT81M9J5` is in the Store** (listed 27 Dec 2026); add-on sales, installs and revenue are still Partner Center-only.

## Baseline snapshot - 26 December 2026

Captured with `pwsh tools/usage-report.ps1` (PowerShell 7.7.1) at **2026-12-26 17:16 NZDT = 2026-12-26T04:16:18Z**, repo `Revolx/HexVoiceAssistant`, Store market `US`, locale `en-US`, device family `Windows.Desktop`. The full text output is in Appendix A and per-release numbers in Appendix B. Counts grow; re-run for current numbers.

> **Pro add-on status update (27 Dec 2026).** `9MTRVT81M9J5` is now **in the Store** (listed, US$9.99 one-time). The 26 Dec snapshot rows and raw Appendix A output still show “not publicly listed (HTTP 404)” because that is what the check returned that day; it is historical. Add-on purchases, installs and revenue are not public — use **Partner Center → Add-on acquisitions**.

| Signal | Snapshot value | What it is |
| --- | --- | --- |
| GitHub EXE downloads, all releases | **238** across **54** releases (90 `.exe` assets) | **Downloads**, not people; cumulative; every download counted |
| Latest release | **v0.47.0** - **3** EXE downloads, published 2026-12-24T10:24:31Z | Newest non-prerelease release |
| Latest release asset split | `HexVoiceAssistant.exe` 3; `HexVoiceAssistant-0.47.0.exe` 0 | Both EXE assets are summed |
| GitHub traffic, 14-day window | Views **29** (**8** unique); clones **2,184** (**492** unique) | Window 2026-12-11 to 2026-12-24 UTC (UTC dates); clones mostly CI/automation; not users |
| Microsoft Store public listing | **Live**; released **2026-12-24T19:50:08Z**; last updated 2026-12-24T19:49:57Z | Public listing metadata only; title **Hex Voice Assistant**, product `9P78DSH18B13` |
| Store rating | **0.0** from **0** ratings | No ratings yet; says nothing about installs |
| Pro add-on `9MTRVT81M9J5` | **In the Store** (listed 27 Dec 2026; US$9.99 one-time) — the 26 Dec snapshot showed HTTP 404 | Public listing only; add-on sales/installs/revenue are Partner Center-only |
| GitHub open issues | **0** issues; **1** open PR (#70, Dependabot test dependencies) | GitHub's `open_issues_count` = 1 includes PRs; script reports both |

**Recent releases (EXE downloads):** v0.47.0=3, v0.46.0=2, v0.45.0=5, v0.44.0=2, v0.43.0=2, v0.42.0=2, v0.41.0=2, v0.40.0=1, v0.39.0=2, v0.38.0=3, v0.37.0=5, v0.36.0=4.

**Highest-count releases:** v0.18.0=11, v0.24.0=10, v0.32.0=8, v0.22.1=8, v0.23.1=8, v0.23.0=8, v0.17.0=7, v0.10.2=6. Every release has at least one EXE download. Of the 238 total, 168 come from the generic `HexVoiceAssistant.exe` (54 assets) and 70 from `HexVoiceAssistant-<version>.exe` (36 assets); 18 older releases shipped only the generic name, while the 36 releases from v0.18.0 onward shipped both.

**Read this first:** the 54 releases were published in a burst between 18 and 24 December 2026. Many of those 238 downloads are the same testers downloading successive builds (plus retries/updates/bots). 238 is an activity count, not an audience count.

### What can be known, and from where

| Question | Source | Access | What it really tells you |
| --- | --- | --- | --- |
| How many direct EXE downloads, per release and in total? | GitHub Releases API: `assets[].download_count` | Public; the script does this | Download events for release assets; cumulative; **not unique people**; includes updates, retries, repeat downloads, automation |
| Repo views and clones (recent only)? | GitHub traffic API `/traffic/views`, `/traffic/clones` | Needs authenticated `gh` CLI with **push access**; script handles 403 | 14-day rolling window only; clones are mostly CI/automation; views are page views, not installs |
| Is the Store listing live? Title, release/update times, rating? | Microsoft Store public product API (storeedgefd) | Public; the script does this | Listing metadata only; no installs, acquisitions or usage |
| Store installs and acquisitions? | **Partner Center -> Insights -> Apps and games -> Acquisitions** | Owner sign-in only; **not public** | Installs, page views, conversion, install success rate for the **Store edition**; may lag |
| Store active usage / DAU? | **Partner Center -> Insights -> Apps and games -> Usage** | Owner sign-in only; **not public** | Active **devices** (MAD, DAD/MAD), sessions, engagement duration, retention, uninstalls; not unique people |
| Pro add-on sales/installs? | **Partner Center -> Add-on acquisitions** for the add-on | Owner sign-in only; **not public** | Add-on is in the Store (listed since 27 Dec 2026); purchases/revenue still cannot be known publicly |
| Open issues? | GitHub issues API | Public; script does this | Script counts non-PR issues; open PRs separately because GitHub's `open_issues_count` includes them |
| Unique users, active users, feature usage, retention of the GitHub/direct edition? | **Nothing today** | n/a | No telemetry and no account. Would need an explicit opt-in backend (not added in 0.48; would change the privacy story) |

## GitHub releases: EXE downloads

The script requests every release, keeps assets whose name ends in `.exe`, and sums their `download_count` per release and overall. Both asset names are counted: `HexVoiceAssistant.exe` and `HexVoiceAssistant-<version>.exe`. Non-EXE assets (`LICENSE`, `SHA256SUMS.txt`, `THIRD_PARTY_NOTICES.md`) are excluded. The latest release is the newest published non-prerelease; the total includes all non-draft releases with EXE assets (no prereleases exist at this snapshot).

**How GitHub counts:** each successful download of a release asset increments its count. GitHub does not deduplicate people, machines, IPs, retries or updates; downloading the same asset twice counts twice. The app's direct-edition updater (when it downloads an EXE asset), `gh release download`, scripts, malware scanners and bots can all add to the number. So **downloads are not installs, users or active users**. Do not present 238 as "238 users".

**Reading the numbers:** 238 downloads across 54 releases in a rapid release burst is mostly repeat activity; the latest v0.47.0 has 3 downloads after ~1.8 days. Downloads are cumulative per asset, so they only grow. To estimate recent download activity, keep dated snapshots and subtract, but that still counts download events, not people.

Manual checks:

```powershell
gh release list -R Revolx/HexVoiceAssistant --limit 15
gh release view v0.47.0 -R Revolx/HexVoiceAssistant --json tagName,publishedAt,assets
```

API used: `https://api.github.com/repos/Revolx/HexVoiceAssistant/releases?per_page=100&page=N`. Public access is rate-limited to 60 requests/hour per IP; if `gh` is authenticated the script uses its token in memory for a higher limit (never printed or written), and falls back to public requests if the token is refused. If GitHub is unreachable the report says so and continues with the other sections.

## GitHub traffic: 14-day views and clones

The traffic API returns only the **last 14 days**, not history. On 26 December the window returned was **2026-12-11 to 2026-12-24 UTC** (GitHub traffic can lag a day or two behind the check date). Snapshot: **views 29 (8 unique visitors)** and **clones 2,184 (492 unique cloners)**.

- **Views** are repository page views (GitHub's unique-visitor estimate), not release-asset downloads and not installs.
- **Clones** are git clones. A clone count of 2,184 against 29 views and 8 unique visitors is overwhelmingly automation (CI, mirrors, bots, tooling); treat clones as noise, not users.
- The traffic API needs an authenticated `gh` CLI whose account has **push access** to the repository. It is not public. Without `gh`, or without access, the script prints `Traffic unavailable` with the reason (e.g. HTTP 403) and still produces the rest of the report.
- Because the window rolls, today's report cannot reconstruct older traffic. If a trend matters, keep dated `-Json` snapshots (this script writes nothing itself).

Manual checks:

```powershell
gh auth status
gh api repos/Revolx/HexVoiceAssistant/traffic/views
gh api repos/Revolx/HexVoiceAssistant/traffic/clones
```

## Microsoft Store public listing

Public endpoint used (no sign-in):

```text
https://storeedgefd.dsx.mp.microsoft.com/v9.0/products/9P78DSH18B13?market=US&locale=en-US&deviceFamily=Windows.Desktop
```

Snapshot at 26 Dec 2026 04:16 UTC (market US):

- **Status: Live** - the public product endpoint returned a listing.
- **Title:** Hex Voice Assistant; **product ID:** 9P78DSH18B13; price **Free**; publisher/developer **Revolx**.
- **Released (UTC):** 2026-12-24T19:50:08Z; **last updated (UTC):** 2026-12-24T19:49:57Z.
- **Rating:** 0.0 from 0 ratings. Zero ratings just means nobody has rated it yet; it is not an install count.
- Listing: <https://apps.microsoft.com/detail/9P78DSH18B13>

What this endpoint **does** tell you: that the listing is publicly live, its title, release/update timestamps and public rating summary in the queried market. What it **does not** give you: installs, acquisitions, page views, active devices/users, DAU, revenue or the package version (the `Version` field was blank at check). The endpoint is a storefront service (not a documented analytics API) and may be cached or change; treat it as a live status check, not a contract.

**Pro add-on 9MTRVT81M9J5:** the Pro add-on is now **in the Store** (listed 27 December 2026; US$9.99 one-time). At the 26 Dec snapshot the same product endpoint returned **HTTP 404** (not publicly listed yet), which the script reports explicitly (`proAddonListing.listed = false`, `statusCode = 404`) — that output in Appendix A is historical. Re-run the script to read the current `proAddonListing` status. Add-on sales, installs and revenue are still not public; use Partner Center → Add-on acquisitions.

## Partner Center: the reliable source for Store installs and usage

Everything about Store installs, acquisitions, active devices and DAU lives behind the owner's Partner Center login. There is no public, unauthenticated API for it; this script does not (and cannot) fetch it. Do not share the owner account or paste credentials anywhere.

Open **Partner Center -> Insights -> Apps and games -> Hex Voice Assistant** (older docs or UI may call the section *Analytics*), or the Insights dashboard at <https://partner.microsoft.com/dashboard/insights/analytics/reports/summary>. The relevant reports:

| Report | What it shows | Useful for |
| --- | --- | --- |
| **Acquisitions** | How users discover and acquire the app: page views, **installs**, conversion, install success rate, acquisition funnel | "How many installs?" The **Installs** metric is part of this report; there is no separate "Installs" report page in the current docs |
| **Usage** | **Monthly Active Devices (MAD)**, sessions, engagement duration, DAD/MAD stickiness, cohort retention, user-initiated uninstalls | "Are people using it?" The nearest thing to active users/DAU - measured in **devices**, not people |
| **Add-on acquisitions** | Add-on purchases and revenue (subscription, durable and consumable add-ons; date-range and market filters) — the Pro add-on is in the Store since 27 Dec 2026 | Pro purchases/revenue |

**Date range and filters (per Microsoft docs):** Acquisitions defaults to *Last 1 month* and supports 3, 6 or 12 months or a custom range, with filters for market, device type, OS version and campaign ID; a *recent data view* gives near-real-time acquisition data for some reports. Usage has 1-month, 3-month, 6-month and custom ranges and filters for market, device type, package version and OS version. Add-on acquisitions has date-range and market filters.

**Store vs direct:** Partner Center covers the **Microsoft Store (MSIX) edition only**. The GitHub direct EXE downloads and the Store installs are separate populations and different units; never add them together as a user total. Someone may install both, but neither source can tell you that. The Store build makes no GitHub requests; the direct build does not appear in Store analytics.

**Lag and definitions:** Partner Center analytics are aggregated and not instantaneous - reports can lag behind the event, and a freshly released or low-volume product may show incomplete data for a period. Re-check after a few days and use the recent data view where offered. Store ratings/counts also update with delay. "Active devices" is device-based and is not the same as unique people; DAD/MAD is a daily/monthly active-device ratio (stickiness), not a raw DAU count. Store metrics should be read as **Store edition** usage only.

Microsoft documentation (checked 26 Dec 2026):

- [Apps and games insights overview](https://learn.microsoft.com/en-us/partner-center/insights/apps-and-games-overview)
- [Acquisitions report](https://learn.microsoft.com/en-us/partner-center/insights/apps-and-msix-games-acquisitions-report)
- [Usage report](https://learn.microsoft.com/en-us/partner-center/insights/usage-report)
- [Add-on acquisitions report](https://learn.microsoft.com/en-us/partner-center/insights/apps-and-msix-games-add-on-acquisitions-report)

## Open issues

GitHub's `/issues?state=open` endpoint returns both issues and pull requests. The script counts **non-PR issues** as `openIssues` and separately reports `openPullRequests`. GitHub's repo `open_issues_count` is the sum (here 1) because it includes PRs, so do not quote it as "1 open issue".

Snapshot: **0 open issues**; **1 open PR** - #70 "Bump the test-dependencies group with 1 update" (opened 2026-12-25; excluded from the issue count).

Manual checks:

```powershell
gh issue list -R Revolx/HexVoiceAssistant --state open
gh pr list -R Revolx/HexVoiceAssistant --state open
```

## Telemetry: what is not collected (and would be needed)

The privacy policy is explicit - see [`PRIVACY.md`](PRIVACY.md#network-and-telemetry):

> **No telemetry and no cloud service.** The app does not collect analytics or send speech or usage data to this project or any third party.

> The app has no account, advertising, analytics or developer telemetry. Store builds make **no GitHub requests**; ...

0.48 adds **no** in-app analytics, usage ping, device fingerprint or backend. The report script is run by the owner, is read-only, writes no files and prints no tokens; it only reads public GitHub/Store endpoints and (for traffic) the existing `gh` login in memory. The direct edition's update check is a read-only GitHub release request, not analytics, and Store builds do not make it.

To know unique users, active users or feature usage for the direct/GitHub edition you would need something the app does not have today: a backend endpoint and storage, an anonymous install/usage identifier, **explicit opt-in consent** (not silent/default), a privacy-policy and Store-listing change, retention rules and an opt-out. That would contradict the current "no telemetry" statement until the policy and disclosures are deliberately changed. It is **not** part of 0.48. Until then, the only usage signals are the public download/Store/traffic numbers above, and Partner Center's Store analytics.

## Running the report

Requires **PowerShell 7+** (`pwsh`; Windows PowerShell 5.1 is not supported - the script starts with `#Requires -Version 7.0`). Network access is needed. `gh` is optional and is used only for traffic (and, when signed in, for a higher GitHub API rate limit).

```powershell
# human-readable report
pwsh tools/usage-report.ps1

# machine-readable JSON (one object to stdout; nothing else is printed)
pwsh tools/usage-report.ps1 -Json
pwsh tools/usage-report.ps1 -Json | ConvertFrom-Json

# options
pwsh tools/usage-report.ps1 -Repo https://github.com/Revolx/HexVoiceAssistant -TimeoutSec 15
pwsh tools/usage-report.ps1 -StoreProductId 9P78DSH18B13 -ProAddonId 9MTRVT81M9J5 -Market US -Locale en-US
```

Parameters: `-Repo` (default `Revolx/HexVoiceAssistant`; `owner/name` or a GitHub URL), `-StoreProductId` (default `9P78DSH18B13`), `-ProAddonId` (default `9MTRVT81M9J5`), `-Market` (default `US`), `-Locale` (default `en-US`), `-DeviceFamily` (default `Windows.Desktop`), `-TimeoutSec` (per request, 5-120, default 20), `-Json`.

**Behaviour:** GET requests only; no files written; no tokens printed (any token-like text in an error is redacted). Every HTTP request has a timeout. If the network is down, or `gh` is missing/unauthenticated/lacks push access, the script still prints a report: each section carries `ok` plus an explanatory `error`, and the text output says "unavailable" with the reason. Exit code is **0 whenever a report is produced**, even partial; inspect each section's `ok` in JSON. Bad arguments throw and exit non-zero. Public releases/issues/Store work with no login; traffic additionally needs `gh auth login` on an account with push access to the repo. The unauthenticated GitHub API is limited to 60 requests/hour; the script mostly makes two GitHub requests (one releases page, one issues page).

**`-Json` shape (schemaVersion 1):** top-level `generatedAtUtc`, `generatedAtLocal`, `repo`, `storeProductId`, `proAddonId`, `market`, `locale`, `deviceFamily`; `github.releases` (`ok`, `error`, `count`, `exeDownloadsTotal`, `exeAssetCount`, `latestRelease`, `items[]` with per-release EXE assets; `claim`), `github.traffic` (`ok`, `windowDays: 14`, `views`, `clones`, `error`, `note`), `github.issues` (`ok`, `openIssues`, `openPullRequests`, `items`, `error`, `note`); `storeListing` (`ok`, `listingStatus`, `title`, `releaseDateUtc`, `lastUpdateDateUtc`, `averageRating`, `ratingCount`, `error`, ...); `proAddonListing` (`ok`, `listed`, `statusCode`, `productId`, `error`, `note`); `caveats[]`. Timestamps are UTC ISO-8601 (`...Z`), market is the queried market.

## How often to check

- **After every release** (and at least weekly while the launch is active): GitHub downloads are cumulative, so a dated snapshot lets you see the increase; traffic only covers 14 days, so weekly checks avoid losing the window.
- **Store:** check the listing status/rating periodically (the public snapshot), and **Partner Center a few days after each Store release/update** - Store analytics lag and early data is incomplete. There is no public install number to wait for.
- **Baseline:** keep this 26 Dec 2026 snapshot as Baseline 1; save future `-Json` output next to your notes and compare like for like (same market, same queries). The script itself never writes; saving is a manual owner decision. Example: `pwsh tools/usage-report.ps1 -Json > snapshot-2026-12-26.json`.

## Snapshot limitations (quick list)

- Downloads count events, not people: retries, updates, repeat downloads, same-person multiple versions, CI/bots. 238 does not mean 238 users.
- Traffic is only the last 14 days, clones are mostly automation, views are not installs; unique counts are estimates, not verified people.
- Store public data is listing metadata only. Installs, acquisitions, active users/devices, DAU and revenue are Partner Center-only; Store metrics are devices, Store-edition-only, aggregated and lagging.
- Store analytics and GitHub downloads use different units and populations; never add them or treat either as a total user count.
- Pro add-on is **in the Store** (listed 27 Dec 2026); public data is listing metadata only — sales, installs and revenue are Partner Center-only. The 26 Dec snapshot showed 404 (historical).
- No telemetry exists. The direct edition has no unique/active user metric; adding one would require an opt-in backend and a privacy-policy change (not in 0.48).
- The public Store endpoint and GitHub traffic API can be unavailable, rate-limited or changed; the script reports sections as unavailable rather than guessing. GitHub traffic needs push access.
- Snapshot is point-in-time (26 Dec 2026 04:16 UTC); public numbers move. The v0.47.0 release was only ~1.8 days old and the Store listing ~1.3 days old, so both are early.

<a id="appendix-a"></a>
## Appendix A - raw snapshot output

Actual stdout of `pwsh tools/usage-report.ps1` on 26 Dec 2026 at 17:16:18 +13:00 (UTC 04:16:18). **Historical note:** this snapshot predates the Pro add-on being listed in the Store (27 Dec 2026), so its “Pro add-on … not publicly listed (HTTP 404)” lines are out of date.

<details>
<summary>Expand the 99-line text report</summary>

```text
Hex Voice Assistant - owner usage report
Generated: 2026-12-26 17:16:18 +13:00  (UTC 2026-12-26T04:16:18Z)
Repository: Revolx/HexVoiceAssistant
Store: 9P78DSH18B13  |  market US  |  locale en-US  |  Windows.Desktop
Read-only report. Not a user count. No telemetry is collected by the app; see docs/ANALYTICS.md.

== GitHub releases - EXE DOWNLOADS (DOWNLOADS, not unique people) ==
Total: 238 EXE downloads across 54 releases (90 EXE assets).
  GitHub counts every download (retries, updates, repeat downloads, automation). Cumulative. Not users.
Latest release: v0.47.0 - 3 EXE downloads (published 2026-12-24T10:24:31Z)
  HexVoiceAssistant-0.47.0.exe: 0
  HexVoiceAssistant.exe: 3

Per release (newest first):  tag | published (UTC) | EXE downloads | EXE assets
  v0.47.0      | 2026-12-24 10:24 | 3 | 2
  v0.46.0      | 2026-12-24 09:39 | 2 | 2
  v0.45.0      | 2026-12-24 07:56 | 5 | 2
  v0.44.0      | 2026-12-24 06:46 | 2 | 2
  v0.43.0      | 2026-12-24 05:31 | 2 | 2
  v0.42.0      | 2026-12-24 04:37 | 2 | 2
  v0.41.0      | 2026-12-24 02:19 | 2 | 2
  v0.40.0      | 2026-12-24 01:03 | 1 | 2
  v0.39.0      | 2026-12-23 23:59 | 2 | 2
  v0.38.0      | 2026-12-22 11:56 | 3 | 2
  v0.37.0      | 2026-12-22 09:45 | 5 | 2
  v0.36.0      | 2026-12-22 08:06 | 4 | 2
  v0.35.0      | 2026-12-22 03:47 | 4 | 2
  v0.34.0      | 2026-12-22 01:28 | 4 | 2
  v0.33.0      | 2026-12-21 07:21 | 6 | 2
  v0.32.0      | 2026-12-21 05:54 | 8 | 2
  v0.31.0      | 2026-12-21 04:10 | 6 | 2
  v0.30.0      | 2026-12-21 02:52 | 4 | 2
  v0.29.0      | 2026-12-21 01:35 | 4 | 2
  v0.28.0      | 2026-12-21 00:16 | 4 | 2
  v0.27.0      | 2026-12-20 23:10 | 4 | 2
  v0.26.0      | 2026-12-20 22:16 | 4 | 2
  v0.25.0      | 2026-12-20 20:33 | 4 | 2
  v0.24.1      | 2026-12-20 19:52 | 5 | 2
  v0.24.0      | 2026-12-20 03:22 | 10 | 2
  v0.23.1      | 2026-12-20 02:30 | 8 | 2
  v0.23.0      | 2026-12-20 01:23 | 8 | 2
  v0.22.1      | 2026-12-20 00:16 | 8 | 2
  v0.22.0      | 2026-12-19 23:43 | 4 | 2
  v0.21.2      | 2026-12-19 22:57 | 4 | 2
  v0.21.1      | 2026-12-19 22:28 | 4 | 2
  v0.21.0      | 2026-12-19 22:08 | 4 | 2
  v0.20.0      | 2026-12-19 21:34 | 5 | 2
  v0.19.1      | 2026-12-19 20:36 | 5 | 2
  v0.19.0      | 2026-12-19 19:47 | 5 | 2
  v0.18.0      | 2026-12-19 09:07 | 11 | 2
  v0.17.0      | 2026-12-19 08:13 | 7 | 1
  v0.16.0      | 2026-12-19 07:43 | 2 | 1
  v0.15.0      | 2026-12-19 06:55 | 4 | 1
  v0.14.0      | 2026-12-19 06:36 | 3 | 1
  v0.13.0      | 2026-12-19 05:48 | 5 | 1
  v0.12.0      | 2026-12-19 04:22 | 5 | 1
  v0.11.0      | 2026-12-19 01:34 | 5 | 1
  v0.10.2      | 2026-12-18 23:32 | 6 | 1
  v0.10.1      | 2026-12-18 23:11 | 4 | 1
  v0.10.0      | 2026-12-18 22:57 | 2 | 1
  v0.9.4       | 2026-12-18 06:52 | 4 | 1
  v0.9.3       | 2026-12-18 05:47 | 5 | 1
  v0.9.2       | 2026-12-18 05:29 | 5 | 1
  v0.9.1       | 2026-12-18 05:16 | 4 | 1
  v0.9.0       | 2026-12-18 04:59 | 3 | 1
  v0.8.0       | 2026-12-18 04:12 | 2 | 1
  v0.7.0       | 2026-12-18 03:39 | 3 | 1
  v0.6.0       | 2026-12-18 03:28 | 3 | 1

== GitHub open items ==
Open issues: 0   (non-PR issues only)
Open pull requests: 1   (GitHub open_issues_count includes PRs; not counted as issues here)

== GitHub traffic - last 14 days (authenticated gh CLI only) ==
Views: 29 (8 unique visitors)  window 2026-12-11 to 2026-12-24 UTC
Clones: 2184 (492 unique cloners)  window 2026-12-11 to 2026-12-24 UTC - mostly CI/automation, not users
  Rolling 14-day window, not cumulative. Views are not installs; clones are largely bots/CI. Requires gh auth + push access.

== Microsoft Store - public listing ==
Status: Live (public Store API returned a listing)  |  title: Hex Voice Assistant  |  product: 9P78DSH18B13
Released (UTC): 2026-12-24T19:50:08Z
Last updated (UTC): 2026-12-24T19:49:57Z
Rating: 0 from 0 ratings
Price: Free  |  publisher: Revolx
Listing: https://apps.microsoft.com/detail/9P78DSH18B13
  Installs, acquisitions, active devices/users and DAU are NOT public. Use Partner Center (Insights -> Apps and games -> Acquisitions / Usage).

== Microsoft Store - Pro add-on ==
Product 9MTRVT81M9J5: not publicly listed (HTTP 404 at check).
  Add-on sales/installs are not public; if listed, Partner Center Add-on acquisitions / Usage is the source.

== What these numbers do and do not tell you ==
- GitHub EXE downloads are DOWNLOADS, not unique people or active users. GitHub counts every download, including retries, updates, the same person downloading several versions, and automated/CI downloads. Counts are cumulative.
- GitHub traffic is a 14-day rolling window only (the API may lag a day or two); clones are mostly CI/automation; views are not installs. It needs an authenticated gh CLI with push access.
- Microsoft Store installs, acquisitions, active devices/users and DAU are not public. They are only in Partner Center -> Insights -> Apps and games -> Acquisitions / Usage (or Add-on acquisitions for Pro). Store analytics can lag.
- The app has no account, analytics or developer telemetry; no usage ping exists in 0.48. Store builds make no GitHub requests. See docs/PRIVACY.md.
- The Pro add-on is not publicly listed at check (HTTP 404). Its sales would only appear in Partner Center.

Full guide and the 26 Dec 2026 snapshot: docs/ANALYTICS.md
```

</details>

<a id="appendix-b"></a>
## Appendix B - per-release EXE downloads

Newest first; from the same 26 Dec 2026 snapshot (`github.releases.items` in `-Json`). All 54 releases are listed; published dates are UTC dates.

| Release | Published (UTC date) | EXE downloads |
| --- | --- | --- |
| v0.47.0 | 2026-12-24 | 3 |
| v0.46.0 | 2026-12-24 | 2 |
| v0.45.0 | 2026-12-24 | 5 |
| v0.44.0 | 2026-12-24 | 2 |
| v0.43.0 | 2026-12-24 | 2 |
| v0.42.0 | 2026-12-24 | 2 |
| v0.41.0 | 2026-12-24 | 2 |
| v0.40.0 | 2026-12-24 | 1 |
| v0.39.0 | 2026-12-23 | 2 |
| v0.38.0 | 2026-12-22 | 3 |
| v0.37.0 | 2026-12-22 | 5 |
| v0.36.0 | 2026-12-22 | 4 |
| v0.35.0 | 2026-12-22 | 4 |
| v0.34.0 | 2026-12-22 | 4 |
| v0.33.0 | 2026-12-21 | 6 |
| v0.32.0 | 2026-12-21 | 8 |
| v0.31.0 | 2026-12-21 | 6 |
| v0.30.0 | 2026-12-21 | 4 |
| v0.29.0 | 2026-12-21 | 4 |
| v0.28.0 | 2026-12-21 | 4 |
| v0.27.0 | 2026-12-20 | 4 |
| v0.26.0 | 2026-12-20 | 4 |
| v0.25.0 | 2026-12-20 | 4 |
| v0.24.1 | 2026-12-20 | 5 |
| v0.24.0 | 2026-12-20 | 10 |
| v0.23.1 | 2026-12-20 | 8 |
| v0.23.0 | 2026-12-20 | 8 |
| v0.22.1 | 2026-12-20 | 8 |
| v0.22.0 | 2026-12-19 | 4 |
| v0.21.2 | 2026-12-19 | 4 |
| v0.21.1 | 2026-12-19 | 4 |
| v0.21.0 | 2026-12-19 | 4 |
| v0.20.0 | 2026-12-19 | 5 |
| v0.19.1 | 2026-12-19 | 5 |
| v0.19.0 | 2026-12-19 | 5 |
| v0.18.0 | 2026-12-19 | 11 |
| v0.17.0 | 2026-12-19 | 7 |
| v0.16.0 | 2026-12-19 | 2 |
| v0.15.0 | 2026-12-19 | 4 |
| v0.14.0 | 2026-12-19 | 3 |
| v0.13.0 | 2026-12-19 | 5 |
| v0.12.0 | 2026-12-19 | 5 |
| v0.11.0 | 2026-12-19 | 5 |
| v0.10.2 | 2026-12-18 | 6 |
| v0.10.1 | 2026-12-18 | 4 |
| v0.10.0 | 2026-12-18 | 2 |
| v0.9.4 | 2026-12-18 | 4 |
| v0.9.3 | 2026-12-18 | 5 |
| v0.9.2 | 2026-12-18 | 5 |
| v0.9.1 | 2026-12-18 | 4 |
| v0.9.0 | 2026-12-18 | 3 |
| v0.8.0 | 2026-12-18 | 2 |
| v0.7.0 | 2026-12-18 | 3 |
| v0.6.0 | 2026-12-18 | 3 |
| **Total** | | **238** |

Assets per release: `HexVoiceAssistant.exe` on every release, plus `HexVoiceAssistant-<version>.exe` from v0.18.0 onward. The script's `-Json` output lists each EXE asset name and its individual count for all 54 releases.
