<div align="center">

# Smart Metadata Matcher

**Match games in Playnite, fill missing details and artwork, and keep your edits.**

[![Windows build and tests](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml/badge.svg?branch=main)](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml)
[![Source version 0.5.125](https://img.shields.io/badge/source-v0.5.125-087F9B)](extension.yaml)

[Get started](#get-started) · [See a scan](#one-scan-seven-games) · [Matching rules](#how-matching-works) · [Engineering](#engineering-and-evidence)

</div>

![Illustrated example for the fictional PC game Fourth Rail. The matcher added the release year 2010 and the Puzzle genre and kept the existing description.](Docs/readme/fourth-rail.png)

*Illustrated test result. The matcher added two fields to Fourth Rail and kept its hand-written description.* [See the actual results](Docs/readme/v05125-results.png)

## Why I built it

I built this for my own **1,374-game Playnite library**. I had 520 games installed locally and 854 uninstalled. That total included 300+ emulator and ROM entries.

Playnite can [download metadata in bulk](https://api.playnite.link/docs/manual/library/games/metadata.html). In my library, I still spent too much time correcting matches and looking up missing details. Was that the right port? The right edition? Even when the game matched, details like the release date, developer or cover could still be missing.

I wanted to **review just the exceptions**. Smart Metadata Matcher checks each release against the Internet Game Database (IGDB), fills the gaps it can verify and shows what it skipped. When I want more control, I can preview every change for a whole batch in one place.

## One scan, seven games

I [selected seven of eight games](Docs/readme/v05125-selection.png) in a test library and ran **Scan & apply selected**. With simulated IGDB replies, the result was **four updates, two games for review and one without a match**. The eighth game stayed untouched.

<a href="Docs/readme/v05125-results.png">
  <picture>
    <source media="(max-width: 700px)" srcset="Docs/readme/v05125-summary.png">
    <img src="Docs/readme/v05125-results.png" alt="Seven scan results. Four games were updated, two need review and one has no match. Two of the updates still have missing fields.">
  </picture>
</a>

[Full scan results](Docs/readme/v05125-results.png) · [Compare the two unresolved matches](Docs/readme/v05125-matches.png)

Three rows explain why matching and filling fields are separate decisions.

- **Fourth Rail** already had a description. The scan added its release year and genre without replacing the text.
- **Coral Signal** matched the title and platform exactly. Its Steam product ID pointed elsewhere, so the extension held the update for review.
- **Amber Vale** gained a description, release date and genre. The catalog lacked a usable developer credit, so the result called out that gap.

The screenshots show the v0.5.125 interface rendered with Playnite’s default theme and fictional games. Accuracy across other libraries remains unmeasured. [How I evaluate matches](Docs/EVALUATION.md)

### Review several games at once

In **Review first**, highlight a game to inspect it. Its checkbox controls whether to include it. Use **Exclude** on a single field to keep the other changes for that game.

<a href="Docs/readme/v05125-review.png">
  <picture>
    <source media="(max-width: 700px)" srcset="Docs/readme/v05125-fields.png">
    <img src="Docs/readme/v05125-comparison.png" alt="Review grid with four games. The first row has its genre excluded and the release year still included. The highlighted third row proposes 2010 and Puzzle.">
  </picture>
</a>

*In this separate preview, I excluded the first game’s genre. The other proposals stayed selected. Nothing was written.* [Open the full review grid](Docs/readme/v05125-review.png)

If several releases look plausible, use **Find & suggest** to look for more candidates. **Confirm shown suggestions** accepts eligible matches together. You can still change which fields to include before choosing **Review included**.

## Get started

> [!IMPORTANT]
> **v0.5.125 is a development build for Playnite 10 Desktop on Windows.** Try it in a disposable profile. The [latest tagged download](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1) is v0.5.115 Preview 1 and has a different setup screen. [Release readiness](RELEASE_READINESS.md)

### Get the current build

1. Sign in to GitHub and open [Windows builds on main](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml?query=branch%3Amain+event%3Apush). Choose the latest successful run.
2. Under **Artifacts**, download and extract the `candidate-…` archive. This workflow keeps [build artifacts](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/download-workflow-artifacts) for 14 days. If the download has expired, use the source instructions below.
3. In the extracted folder, run `Get-FileHash -Algorithm SHA256 -Path .\*.pext` in PowerShell. Compare the result with `SHA256SUMS.txt`. If it matches, open the `.pext` with your test copy of Playnite, approve installation and restart.

<details>
<summary><strong>Build and test from source on Windows</strong></summary>

Install Git, the .NET 10 SDK, PowerShell 7 and Python 3.12. Make sure `python` is on your PATH. No IGDB credentials or Playnite library are needed for these checks.

```powershell
git clone https://github.com/HyunCafe/SmartMetadataMatcher-Public.git
Set-Location SmartMetadataMatcher-Public
pwsh -NoProfile -File .\Tools\Build-Candidate.ps1
```

The [build script](Tools/Build-Candidate.ps1) starts from a clean checkout, runs the source checks and offline C# tests, then verifies the package. Look in `Releases/CI/` for the `.pext`, `SHA256SUMS.txt` and `build-evidence.json`.

</details>

### Connect IGDB once

1. Open **Playnite menu → Extensions → Smart Metadata Matcher**. The [first screen](Docs/readme/v05125-workspace.png) counts missing details and artwork locally.
2. Choose **Connect IGDB** and enter your Twitch developer app’s Client ID and Client Secret.
3. Choose **Connect and save**. This tests access and encrypts the verified pair for your Windows account. Your selection stays intact. No scan starts.

<details>
<summary><strong>Set up a Twitch app and see the connection screen</strong></summary>

1. Enable two-factor authentication on Twitch. Open the [Twitch developer console](https://dev.twitch.tv/console/apps) and register an application.
2. Give it a unique name. Enter `http://localhost` as the redirect URL and choose **Confidential** as the client type.
3. Open **Manage**. Copy the Client ID and choose **New Secret**. Creating a replacement invalidates the previous secret. Keep the app secret out of screenshots, logs and issues.

<img src="Docs/readme/v05125-connect.png" width="627" alt="Connect to the Internet Game Database dialog with setup steps expanded and empty Client ID and Client Secret fields.">

To test or replace saved details, open **Settings → IGDB connection**. [IGDB setup](https://api-docs.igdb.com/#account-creation) · [Twitch registration](https://dev.twitch.tv/docs/authentication/register-app/) · [Data handling](PRIVACY.md)

</details>

### Your first scan

Before importing, make a [restorable Playnite backup](https://api.playnite.link/docs/manual/library/backup.html) from **Library → Create backup**. Include **Library**, **Library files** and **Extensions data** together. Playnite restarts during backup.

1. Select a few games in Playnite, right-click and choose **Open in Smart Metadata Matcher**. Check the selection count. **All shown** includes every eligible game in the filtered view.
2. Choose how to proceed. For a preview, check **Review first**, choose **Review selected** and [inspect the proposed fields](#review-several-games-at-once). For automatic updates, leave it off, choose **Scan & apply selected** and confirm the games and backup.
3. After a scan, open **Next steps** for decisions or retries. **All outcomes** also shows completed games and skipped fields.

<details>
<summary><strong>Working with more than 1,000 games</strong></summary>

Use **Select a batch** to highlight up to 1,000 eligible games at a time. **Clear selection** returns to the overview and keeps the filters. Use <kbd>Ctrl</kbd> + <kbd>F</kbd> to search, <kbd>Ctrl</kbd> + <kbd>M</kbd> to save a selection across filters and <kbd>Ctrl</kbd> + <kbd>Enter</kbd> to inspect a match.

</details>

<details>
<summary><strong>Undo an update or investigate a paused import</strong></summary>

Open **History** to inspect recorded changes. **Undo latest** can restore the latest import when the affected values still match the recorded update. To undo several, select consecutive imports starting with the newest. A stopped batch can contain completed updates.

If writes are paused, open **History → Recovery status** and keep the message. Close Playnite and preserve the library, extension data, journals and staged files together. Test any restore in a separate profile. [Recovery checks](Docs/ARCHITECTURE.md#persistence-and-recovery)

</details>

## How matching works

The resolver compares titles and aliases, then checks platforms, release dates, catalog relationships and supported store IDs. A likely candidate can be useful for review even when the evidence falls short of an automatic update.

| Example | Decision |
| --- | --- |
| *Ys 1* and *Ys I* | Treat the numbers as equivalent when comparing titles. [Title tests](Tests/CatalogSmartResolverTests.cs#L112-L130) |
| *Mega Man X* and *Mega Man 10* | Keep the series marker distinct from the number ten. |
| *Final Fantasy II* on PSP | If two editions still fit the evidence, offer a comparison. |
| A Steam game on Windows | Check the product ID when Playnite’s Steam integration lists Windows as the only platform. A conflicting link blocks that candidate. A missing link leaves the other evidence in play. |

Once the release is clear, the extension evaluates descriptions, release dates, genres, developers, publishers, series, covers, backgrounds and icons separately. Automatic mode preserves existing values and display titles. A reviewed title change affects the Playnite display name. ROM files, launch paths and emulator settings stay untouched.

## Engineering and evidence

**C# · WPF · .NET Framework 4.6.2 · Playnite SDK 6.18.0**

### The bug a ranking test would have missed

In v0.5.122, *Coral Signal* passed an exact-title check before the resolver consulted the Steam product ID. The wrong description reached the database. I reproduced it in an isolated library, then checked the saved game and its History after reopening the database.

I used AI to trace the shortcut, generate counterexamples and implement a rule that applies across titles. I set the conditions for automatic updates and checked the results against the earlier build. The [regression test](Tests/Stage5IdentityAutomationTests.cs#L671-L711) covers ten variations of the conflict. **Matching runs locally with deterministic rules and IGDB data. It requires no language model or AI API key.**

[Read the engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md) · [Inspect the resolver](Source/CatalogSmartResolver.cs) · [Explore the architecture](Docs/ARCHITECTURE.md)

### From a match to a saved change

1. The [automatic scan](Source/AutomaticScanOperation.cs) limits work to the authorized games. The [review contract](Source/WorkspaceReviewContract.cs) records the approved games and field values for a reviewed import.
2. Both paths use the [same writer](Source/CatalogEnrichmentWriter.cs). It rechecks the game before saving and stops if an intervening edit makes the update unsafe.
3. The [journal](Source/EnrichmentJournal.cs) records operations for History, conditional undo and recovery checks.

### What has been verified

| Check | Observed result |
| --- | --- |
| [Windows CI](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) | The Release build, 52 source checks, offline C# tests and package verification passed for v0.5.125. |
| WPF with a synthetic library | Filtering 1,038 games left 1,030 eligible entries. Batches of 1,000 and 30 had no overlap and made no writes. |
| Reviewed import with simulated replies | Canceling before the first write left zero updates. Canceling after one left one. A full run saved both. History agreed after reopening. |
| Playnite Desktop 10.63 | In a disposable profile, undo restored the latest of two imports. The earlier update and both saved matches survived reopening. |

I still need to verify package installation and upgrades, live imports, cancellation and interrupted writes in Playnite Desktop. Playnite 11 support is unverified. [Acceptance plan](Docs/DESIGN_C_RUNTIME_ACCEPTANCE.md) · [Release checklist](Docs/RELEASE_GATE.md)

## Help and contributions

If you find a bad match, [open an issue](https://github.com/HyunCafe/SmartMetadataMatcher-Public/issues/new/choose) with the title, platform, expected release and what happened. A second example that should behave differently helps test the rule. Redact library paths, credentials and unrelated game details.

[Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [Privacy](PRIVACY.md) · [Security](SECURITY.md) · [MIT license](LICENSE)
