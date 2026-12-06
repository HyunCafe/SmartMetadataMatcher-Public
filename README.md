# Smart Metadata Matcher

**Fill missing Playnite metadata in one bulk scan. Review the games that still need a human decision.**

A title such as *Final Fantasy 2* looks straightforward until two PSP releases fit the same library entry. Smart Metadata Matcher checks competing catalog identities before writing. A clear match can receive missing metadata automatically. An ambiguous game goes to a comparison grid with the evidence already gathered.

**Public development source · v0.5.119 · Playnite 10 Desktop · C# / WPF / .NET Framework 4.6.2**

[Try or build the extension](#try-it) · [Matching examples](#how-it-decides) · [Evaluation](#what-we-tested) · [AI engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md)

![Playnite Desktop showing the Smart Metadata Matcher workspace, selected games and scan actions](Docs/readme/development-v05115-scan.png)

*Native workspace in v0.5.115. The current source also supports opening the workspace directly from selected games in Playnite.*

## From library selection to a finished batch

1. **Select games in Playnite.** Right-click and choose **Open in Smart Metadata Matcher**. Scan the selection, or explicitly choose all games in the filtered view. Each action shows its scope.
2. **Choose how to apply changes.** An authorized automatic scan fills verified missing fields and preserves existing values and display titles. Choose **Review first** to see proposals before importing.
3. **Resolve exceptions in one grid.** Compare the leading release, the alternatives and the evidence. **Confirm shown suggestions** applies to eligible recommendations in the current view and preserves explicit alternatives. Use **Exclude** or **Include** in a field cell to adjust the draft without leaving the row.
4. **Approve and check the result.** **Review included (N)** identifies the checked games. History records committed changes. If artwork fails after other metadata saves, the affected game stays under **Need a check**. Conditional undo preserves later manual edits.

![Earlier native multi-game review showing candidate selectors and metadata columns in one grid](Docs/readme/development-v05113-matches.png)

*Native review grid in v0.5.113. Inline field inclusion and batch suggestion confirmation arrived in v0.5.118.*

## How it decides

| Library case | What the evidence supports | User-visible outcome |
| --- | --- | --- |
| *Final Fantasy 2* on PSP | The plain title and platform fit two editions. v0.5.118 selected one automatically. | v0.5.119 presents both for review. |
| *Shadow Warrior* or *Tomb Raider* | In the staged same-title cases, a local developer credit distinguished one catalog release. | The grid names the matching developer and recommends the supported release for confirmation. |
| *Coin Digger* on GBA | The game identity can be supported while the catalog image is shared across platforms. | A development run imported four metadata groups and left the artwork for review. |
| Prototype, ROM hack or fan translation | Removing the qualifier can turn a distinct work into an apparent match for the base game. | These markers survive title processing. Japanese kana voicing is also preserved where it changes the word. |

The runtime resolver uses catalog evidence and deterministic rules. It requires no LLM subscription or model API key. Discovery, identity confirmation, and permission to write are separate decisions. Automatic and reviewed imports use the same writer, which rechecks the affected games and records the changes. [Resolver](Source/CatalogSmartResolver.cs) · [Title rules](Source/CatalogCore.cs) · [Approval contract](Source/WorkspaceReviewContract.cs) · [Journaled writer](Source/CatalogEnrichmentWriter.cs)

## What we tested

| Evaluation | Result | What it establishes |
| --- | --- | --- |
| Same 17 labeled development fixtures, v0.5.117 → v0.5.118 | Correct automatic matches rose from 3/6 to 6/6 eligible cases. Wrong automatic matches fell from 4/17 to 0/17. | Specific regressions involving platform labels, ROM titles and look-alike releases. These cases helped develop the rules. |
| Separate v0.5.119 replay of 24 historical and staged inputs | 9 automatic, 2 suggested, 11 manual comparisons, 2 without a compatible match. | How the resolver routed this batch. Original user-confirmed identities were unavailable, so these counts cannot estimate library-wide accuracy. |
| Disposable Playnite database rehearsal | The reopened database and History reflected the automatic Sonic match, an explicit Shadow Warrior override and the Tomb Raider approval. An excluded genre and a control game retained their original values. | The tested write path respected the user's choices. The complete native click-through is still pending. |

The development package loaded in Playnite 10.63. The public Windows workflow builds the extension, runs the offline tests, and compares the packaged DLL and manifest with the build output. Native interruption recovery and full-library performance remain open. [Windows CI runs](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) · [Release readiness](RELEASE_READINESS.md) · [Historical performance measurements](Docs/EVALUATION.md)

## How I build with AI

I started this project to fix gaps in my own game library. I set the product goals, choose which tradeoffs are acceptable, and make release decisions. I use AI to investigate competing explanations, implement changes, and find counterexamples to proposed rules.

The PSP case illustrates the process. An earlier change correctly automated more labeled cases. Replaying different inputs then exposed a wrong automatic choice between editions. The fix keeps both candidates visible. A separate database rehearsal tested whether a user's explicit override survived batch confirmation all the way into History. That combination of a counterexample, a code change and an observable outcome is how I evaluate these iterations.

[Engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md) · [Architecture](Docs/ARCHITECTURE.md) · [Resolver regression tests](Tests/CatalogSmartResolverTests.cs) · [Project history](CHANGELOG.md)

## Try it

**For v0.5.119**, build from this checkout on Windows with the .NET 10 SDK, PowerShell 7, Python 3 and Git. Run the following from the clean repository root:

```powershell
pwsh -NoLogo -NoProfile -File .\Tools\Build-Candidate.ps1
```

The build writes a candidate `.pext`, `SHA256SUMS.txt` and `build-evidence.json` under `Releases/CI/`. The [Windows workflow](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) also attaches these files to successful runs for a limited time.

**For a tagged download**, [v0.5.115 Preview 1](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1) is the earlier experimental package. The [v0.5.17 beta](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.17-beta.1) remains archived.

1. Back up both your Playnite library and extension data. Verify the package against its accompanying SHA-256 checksum.
2. Open the `.pext` with Playnite 10 Desktop and restart. Open **Main menu → Extensions → Smart Metadata Matcher**.
3. In **Settings → IGDB connection**, enter your own Twitch developer credentials, test the connection and save. Start with a small selection in **Review first**. [IGDB account setup](https://api-docs.igdb.com/#account-creation)

Playnite 11 compatibility is unverified. [Privacy](PRIVACY.md) · [Security](SECURITY.md) · [Contributing](CONTRIBUTING.md) · [MIT license](LICENSE)
