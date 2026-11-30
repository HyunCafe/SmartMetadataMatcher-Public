# Smart Metadata Matcher

**Match hard-to-identify PC and emulated games in Playnite.**

Compare IGDB candidates by title, platform, and edition. Review the matches and fill in missing artwork and descriptions in one batch.

**[Download the public beta][beta]** · [Quick start](#quick-start) · [Matching engine](#how-matching-works) · [Support](#support-and-project-status)

`Playnite 10 Desktop` · `Windows` · `Twitch developer credentials required`

> **Release status (November 30, 2026):** **v0.5.17-beta.1** remains the downloadable public beta. This public branch contains **unreleased v0.5.70 Design C source**; its own native Playnite acceptance remains unverified. Newer **v0.5.115 private development** is illustrated in the [development showcase](#development-showcase) below. Neither v0.5.70 nor v0.5.115 is available as a public binary release.

![Smart Metadata Matcher 0.5.17 showing the candidate queue, proposed artwork and metadata, and update history.](Docs/readme/review-queue.png)

*The v0.5.17 review queue shows candidate matches, proposed metadata, and update history. The selected entry was manually confirmed for review and still shows a platform warning.*

## Development showcase

**Private development checkpoint: v0.5.115 (November 30, 2026).** The current direction is an intelligent, end-to-end enrichment workflow: automate safely supported work and reserve user decisions for genuine exceptions. The following is a development showcase, not a downloadable release or a claim that the public source contains these features.

![Multi-game metadata comparison grid, v0.5.111 design preview with sample data.](Docs/readme/design-v05111-game-details.png)

*Design preview using fictional sample data; the multi-game grid is implemented in the newer private build.*

| Development area | Current direction and progress |
| --- | --- |
| **Intelligent identity resolution** | Compare title, platform, edition, release dates, alternate titles and store identity evidence; distinguish ambiguous matches, catalog limitations and incomplete checks. |
| **Direct scan selection** | Select games with Ctrl/Shift, then scan the selected games or all games shown. An optional review-first mode separates inspection from applying changes. |
| **Interactive multi-game review** | Compare proposed field changes in rows and columns, discover and rank identity candidates, confirm choices in batches, and inspect individual games when necessary. |
| **Safe enrichment** | Keep existing values by default on automatic scans; use exact approved scope, a shared journaled writer, History and conditional undo/recovery safeguards. |

<p align="center">
  <a href="Docs/readme/development-v05115-scan.png"><img src="Docs/readme/development-v05115-scan.png" width="100%" alt="Actual v0.5.115 runtime in Playnite with a 20-game selected scan in progress" /></a><br />
  <sub>Native Playnite runtime: v0.5.115 direct selected-game scan.</sub>
</p>

<p align="center">
  <a href="Docs/readme/development-v05113-matches.png"><img src="Docs/readme/development-v05113-matches.png" width="100%" alt="Actual v0.5.113 review grid with a ranked identity dropdown" /></a><br />
  <sub>Native Playnite runtime: v0.5.113 inline identity recommendations.</sub>
</p>

<details>
<summary><strong>Artwork and description comparison design</strong></summary>

![Artwork and description comparison, v0.5.111 design preview with sample data.](Docs/readme/design-v05111-artwork.png)

</details>

### Validation so far

- The v0.5.115 private candidate passed its native Windows build, offline C# suite, 52 source regression scripts and package-integrity checks.
- Native testing used a real 1,367-game Playnite library. A 20-game selected-scope automatic scan completed with one recorded update, 11 no-change outcomes, seven catalog limits and one incomplete identity check. The imported metadata was inspected directly in Playnite.
- Batch identity confirmation was observed in an earlier development build: ten identities were saved and required no further metadata import. This is not evidence of ten metadata writes.
- Live review-first batch imports, conditional undo, cancellation and interrupted-write recovery still require acceptance. Matching coverage and platform-specific artwork remain areas for improvement. No comparative accuracy benchmark or public release claim is made.

The current public beta and public source are described below. Development continues privately until the newer workflow is ready for distribution.

## What the matcher checks

| Case | What the code demonstrates |
| --- | --- |
| **Numbered sequels** | `Ys 1` can resolve to *Ys I* with a unique candidate on the correct platform. `Final Fantasy 4` and *Final Fantasy IV* normalize to the same title. *Mega Man X* stays distinct from *Mega Man 10*. |
| **Same-title ports** | *Blade Dancer: Lineage of Light* has same-name catalog entries. The resolver can favor the dated PSP original when the competing record is a linked port without its own dated PSP release. A conflicting local year or a port with its own PSP date leaves the case for review. |
| **Compilations and editions** | The full title *Ys I & II Chronicles* can match the standard PSP bundle even with a Premium Edition candidate present. An abbreviated bundle title stays out of automatic selection unless there is enough catalog evidence. |
| **Ambiguous names** | `66 Sudoku` can refer to multiple GBA releases, including *Sudoku Fever* and *Sudoku Micro*. The automatic resolver leaves the entry for review. |

[Resolver tests](Tests/CatalogSmartResolverTests.cs) · [Generalization tests](Tests/UniversalMatchingTests.cs) · [Matching logic](Source/CatalogSmartResolver.cs)

The source uses shared rules rather than game-specific overrides. [Audit and limits](Docs/UNIVERSAL_MATCHING_AUDIT.md) explain the changes, supported platforms, and cases that still require review.

## Quick start

The downloadable beta is an earlier build. The matching changes described here are in source and have not been released. Playnite 11 compatibility remains unverified.

1. **Download the beta.** Get the `.pext` and `SHA256SUMS.txt` from the [release assets][beta].
2. **Verify the checksum.** Run this in PowerShell from your download folder and compare the result with `SHA256SUMS.txt`.

   ```powershell
   Get-FileHash -Algorithm SHA256 -LiteralPath '.\SmartMetadataMatcher-0.5.17-beta.1.pext'
   ```

3. **Install and connect.** Open the `.pext` with Playnite and restart. Go to **Main menu → Extensions → Smart Metadata Matcher → Open Smart Metadata Matcher…**. Under **IGDB settings**, enter your own Twitch developer Client ID and Client Secret, run **Test Connection**, and save. See the [IGDB account setup guide][igdb].
4. **Start with a few games.** Back up your Playnite library and extension data. Scan a small batch. Use **Apply verified matches** to gather qualifying results, then preview and approve the changes. Use **Review matches** for uncertain entries.

## How matching works

1. **Search without erasing identity.** Keep title numbers and edition markers. Potential list prefixes and platform tags produce search suggestions, not automatic match approval.
2. **Find and compare candidates.** If the initial match is weak, try exact-title and platform-filtered prefix lookups. Compare IGDB platform IDs, edition markers, release types, available dates, and competing records.
3. **Select the batch.** Gather fresh matches that meet the evidence rules. Leave ambiguous results for review and keep stale or unmatched entries out of automatic selection.

[Title and platform logic](Source/CatalogCore.cs) · [Expanded resolver](Source/CatalogSmartResolver.cs) · [Strict batch selection](Source/CatalogStrictBatchFlow.cs)

<details>
<summary><strong>How this differs from Playnite’s built-in metadata download</strong></summary>

Playnite supports automatic, bulk, and manual metadata downloads. Matcher adds a separate workflow for imperfect library titles. It runs targeted searches for weak matches, compares competing identities, and automatically gathers eligible games for batch approval. If the expanded lookup reaches its result cap, that resolver cannot promote the match.

[Playnite metadata workflow][playnite] · [Official IGDB provider source][provider]

</details>

## What changes in your library

| Route | What happens before changes |
| --- | --- |
| **Apply verified matches** | Matcher gathers eligible fresh matches and shows the proposed changes for approval. It rechecks each chosen IGDB identity before writing that game. |
| **Fully reviewed bulk import** | After you confirm the selected identities, Matcher checks the entire reviewed selection against IGDB before the first write. |

Imports can fill missing descriptions, covers, backgrounds, and icons. Existing values stay in place by default. Display-title changes are optional and previewed. ROM contents and launch paths stay intact.

Cancellation stops between games. Completed changes remain applied, and supported changes can be undone per game when the recovery record and current fields allow it. Large-batch UI and interruption testing are still tracked in the [release criteria](Docs/RELEASE_GATE.md).

## Engineering and validation

- **Identity before enrichment:** compare candidate titles, platforms, editions and rivals before collecting eligible matches for approval.
- **General rules, explicit counterexamples:** [generalization fixtures](Tests/UniversalMatchingTests.cs) exercise invariance across synthetic titles and platforms alongside cases that must remain in review. Assertion counts are not counts of independently verified games.
- **Recovery evidence:** [journal fault fixtures](Tests/JournalFaultMatrixTests.cs) and [consistency checks](Tests/CatalogRecoveryConsistencyTests.cs) test failure handling with disposable files. They do not prove real Playnite process-crash recovery.
- **Reproducible checks:** [Windows CI](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) builds the plugin, runs offline tests and verifies a candidate package. Check the result for the exact commit; CI artifacts are not approved releases.

No controlled accuracy comparison against Playnite's provider has been published. See the [evaluation plan](Docs/EVALUATION.md) for how correctness and review coverage will be measured.

## Development

[Design C runtime acceptance](Docs/DESIGN_C_RUNTIME_ACCEPTANCE.md)

[Architecture and safety boundaries](Docs/ARCHITECTURE.md) · [Contributing](CONTRIBUTING.md) · [Release readiness](RELEASE_READINESS.md)

[Resolver fixtures](Tests/CatalogSmartResolverTests.cs) cover cases such as abbreviated sequels, competing compilations, and same-title games. [Recovery fixtures](Tests/CatalogRecoveryConsistencyTests.cs) cover consistency checks for interrupted operations.

<details>
<summary><strong>Build and test on Windows</strong></summary>

The extension targets .NET Framework 4.6.2 and references Playnite SDK 6.18.0. Use the .NET 10 SDK, PowerShell 7 and Python 3 on Windows.

```powershell
pwsh -NoLogo -NoProfile -File .\Tools\Build-Candidate.ps1
```

The script builds and tests before producing a local candidate `.pext`, checksums and source-commit record. See [contribution guidance](CONTRIBUTING.md) and the [release criteria](Docs/RELEASE_GATE.md). For public clones, use the supported Build-Candidate.ps1 entry point; internal-only preview utilities are not distributed.

</details>

<details>
<summary><strong>Credentials, data and uninstalling</strong></summary>

IGDB lookups use your Twitch credentials and send game lookup terms to IGDB. Credentials are stored locally with Windows account encryption. See [Privacy](PRIVACY.md) for the network endpoints, local data and what diagnostic exports can contain.

To disable or uninstall the extension, open **Main menu → Add-ons → Installed**, then select **Smart Metadata Matcher**. Keep your extension data and backup if you may need the recovery history.

</details>

## Roadmap

1. Validate and publish a beta containing the title-independent matching revision.
2. Evaluate a broader, independently reviewed set of library titles, including false positives and deferred matches.
3. Complete host recovery/update checks and prepare Playnite submission when intake is available; test Playnite 11 separately.

## Support and project status

- **Report a bug.** Include your Playnite version, extension version and steps to reproduce. Redact credentials, local paths and private library details. [Open an issue][issues]
- **See what changed.** Read the [beta release notes][beta] and the [source changelog](CHANGELOG.md).
- **Follow Playnite distribution.** The [add-on](Manifests/addon-database.yaml) and [installer](Manifests/installer.yaml) manifests are drafts for future submission. See the [official add-on database](https://github.com/JosefNemec/PlayniteAddonDatabase) for intake status.

[Privacy](PRIVACY.md) · [Security](SECURITY.md) · [MIT License](LICENSE)

Maintained by **HyunCafe**, with AI assistance in development. The maintainer directs requirements, evaluates behavior and is responsible for reviewing and releasing changes.

[beta]: https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.17-beta.1
[issues]: https://github.com/HyunCafe/SmartMetadataMatcher-Public/issues
[igdb]: https://api-docs.igdb.com/#account-creation
[playnite]: https://api.playnite.link/docs/manual/library/games/metadata.html
[provider]: https://github.com/JosefNemec/PlayniteExtensions/blob/master/source/Metadata/IGDBMetadata/IgdbLazyMetadataProvider.cs#L1839
