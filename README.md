<div align="center">

# Smart Metadata Matcher

**Fill missing game details and artwork in Playnite. Keep the edits you’ve already made.**

[![Windows build and tests](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml/badge.svg?branch=main)](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml)
[![Source version 0.5.125](https://img.shields.io/badge/source-v0.5.125-087F9B)](extension.yaml)
[![Playnite 10 Desktop](https://img.shields.io/badge/Playnite-10%20Desktop-485C85)](https://playnite.link/)
[![MIT license](https://img.shields.io/badge/license-MIT-536471)](LICENSE)

[Get started](#get-started) · [First scan](#your-first-scan) · [How matching works](#how-matching-works) · [Engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md)

</div>

Choose games in **Playnite 10 Desktop** and approve one scan. Smart Metadata Matcher checks each release against IGDB, fills missing fields and brings uncertain matches back for review. You can also preview every change.

![Playnite Desktop showing eight games, a search for Vale, one selected result and the switch to Review first](Docs/readme/v05125-walkthrough.gif)

*Sample library in Playnite 10.63. A search narrows eight games to two. Selecting Faraway Vale limits the review to one.* [View the first-use screen](Docs/readme/v05125-workspace.jpg)

## What it can do

- **Spot gaps.** See local counts for missing descriptions, release dates, genres, developers, publishers, series, covers, backgrounds and icons.
- **Distinguish releases.** Compare ports and editions while preserving sequel numbers, prototype labels and fan translation markers.
- **Keep control.** Automatic updates preserve existing fields and display titles. In **Review first**, compare releases and include or exclude individual fields.
- **Check results.** See updates and skipped fields together. Undo a recent import through **History** if the affected values still match the recorded update.

## Get started

**These instructions cover v0.5.125 on Windows.** You’ll need Playnite 10 Desktop and your own Twitch developer app for IGDB access. The [latest tagged download](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1) is an older experimental build, v0.5.115 Preview 1, with a different setup screen.

### Get the current build

Sign in to GitHub, open [Windows builds on main](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml?query=branch%3Amain+event%3Apush) and choose a successful run for the version you want. Under **Artifacts**, download the `candidate-…` archive and extract it. [Artifacts expire](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/download-workflow-artifacts). This workflow keeps them for 14 days.

<details>
<summary><strong>Build from source on Windows</strong></summary>

Install Git, the .NET 10 SDK, PowerShell 7 and Python 3.12. Make sure `python` is on your PATH. Run these commands in PowerShell.

```powershell
git clone https://github.com/HyunCafe/SmartMetadataMatcher-Public.git
Set-Location SmartMetadataMatcher-Public
pwsh -NoProfile -File .\Tools\Build-Candidate.ps1
```

The [build script](Tools/Build-Candidate.ps1) requires a clean checkout. It runs the source checks and offline C# tests, then verifies the packaged files. Find the `.pext`, `SHA256SUMS.txt` and `build-evidence.json` in `Releases/CI/`. Building and testing require no IGDB credentials or personal library.

</details>

### Install and connect

1. **Start with a disposable Playnite 10 Desktop profile.** Compare the package’s SHA-256 hash with `SHA256SUMS.txt`. In the extracted folder, run `Get-FileHash -Algorithm SHA256 -Path .\*.pext`. Open the matching `.pext` with Playnite, approve installation and restart.
2. **Open the workspace.** Choose **Playnite menu → Extensions → Smart Metadata Matcher**. To work with a selection, right-click games and choose **Open in Smart Metadata Matcher**.
3. **Choose Connect IGDB.** Enter your Twitch app’s Client ID and Client Secret, then select **Connect and save**. This checks access and saves the verified pair encrypted for your Windows account. Your games stay selected. No scan starts.

<details>
<summary><strong>Where do I get a Client ID and Client Secret?</strong></summary>

Enable two-factor authentication on your Twitch account. In the [Twitch developer console](https://dev.twitch.tv/console/apps), register an application with a unique name, `http://localhost` as the redirect URL and **Confidential** as the client type. Open **Manage**, copy the Client ID and choose **New Secret**. Generating a replacement invalidates the old secret.

Use the app secret in the extension. Keep it out of screenshots, logs and issues. [IGDB account setup](https://api-docs.igdb.com/#account-creation) · [Twitch app registration](https://dev.twitch.tv/docs/authentication/register-app/) · [Privacy](PRIVACY.md)

![The Connect to IGDB dialog with the setup instructions expanded and both fields empty](Docs/readme/v05125-connection.jpg)

</details>

## Your first scan

**Make a restorable backup before importing.** In Playnite, choose **Library → Create backup** from the main menu. Include **Library**, **Library files** and **Extensions data** together. [Playnite restarts to make a backup](https://api.playnite.link/docs/manual/library/backup.html), so do this before building a large selection.

Select a few games to try first. **Selected** uses highlighted eligible games. **All shown** uses every eligible game in the filtered view. Above 1,000 eligible games, use **Select a batch** to highlight one group at a time.

| Goal | Steps |
| --- | --- |
| Preview changes | Check **Review first** and choose **Review selected**. Highlight a row to inspect it. Check the row to include changes. Choose **Review included** to verify the list before applying. |
| Fill verified gaps automatically | Leave **Review first** off. Choose **Scan & apply selected**, check the game list and confirm your backup. |
| See what needs attention | Open **Next steps** for decisions and retries or **All outcomes** for every game. If updates are paused, open **Recovery status**. |

## How matching works

| When Playnite shows… | What the extension checks | What happens |
| --- | --- | --- |
| *Final Fantasy 2* on PSP | Two plausible editions fit the title and platform. | Compare the editions before choosing. |
| A unique title from Steam on Windows | The Steam product ID conflicts with the proposed IGDB record. | The title alone cannot authorize an update. |
| A collection with one verified playable member | The member, platform and release evidence agree. | Fill verified details and reserve the member’s artwork and release date for review. |

The [resolver](Source/CatalogSmartResolver.cs) uses deterministic rules and catalog evidence. **No language model or model API key is required at runtime.** Both modes use the [same writer](Source/CatalogEnrichmentWriter.cs). It rechecks the game before saving, records changes and stops when a conflicting edit makes an update unsafe. A stopped batch can contain earlier completed updates.

## Engineering and evidence

I built this extension to fix gaps in my own library. I use AI to investigate failures, propose changes and find counterexamples. I decide which behavior is safe to automate and what evidence a release needs. The [engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md) shows how a wrong Steam match led to a rule tested against ten variations.

**C# · WPF · .NET Framework 4.6.2 · Playnite SDK 6.18.0**

- [Architecture](Docs/ARCHITECTURE.md) · [Matching tests](Tests/CatalogSmartResolverTests.cs) · [Automation tests](Tests/Stage5IdentityAutomationTests.cs) · [Evaluation](Docs/EVALUATION.md)
- [Release readiness](RELEASE_READINESS.md) · [Changelog](CHANGELOG.md) · [Contributing](CONTRIBUTING.md) · [Report a problem](https://github.com/HyunCafe/SmartMetadataMatcher-Public/issues/new/choose)
- [Privacy](PRIVACY.md) · [Security](SECURITY.md) · [MIT license](LICENSE)

Tested in disposable Playnite 10.63 profiles. Installer upgrades, live imports and interrupted-write recovery still need verification. Playnite 11 support is unverified.
