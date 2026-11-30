<div align="center">

# Smart Metadata Matcher

**Intelligent metadata enrichment for Playnite libraries.**

Evidence-based game identity resolution, safe metadata automation and multi-game review — built through human-directed AI engineering and native desktop testing.

![Development version](https://img.shields.io/badge/development-v0.5.115-00a6d6?style=flat-square) ![Playnite](https://img.shields.io/badge/Playnite-10%20Desktop-1768ac?style=flat-square) ![Stack](https://img.shields.io/badge/C%23-WPF%20%2F%20.NET%204.6.2-7855ad?style=flat-square) ![Status](https://img.shields.io/badge/status-development%20source-d6a34a?style=flat-square)

[Download preview](#download-and-install) · [Workflow](#the-workflow) · [Interactive review](#interactive-multi-game-review) · [Matching engine](#matching-engine) · [Engineering](#engineering-and-validation) · [AI engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md) · [Build from source](#build-from-source)

</div>

> **Current public source: v0.5.115 · November 30, 2026.** The current development build is available as an experimental [v0.5.115 pre-release][preview]. The older [v0.5.17-beta.1][beta] remains available. Native review-first batch imports, cancellation, undo and interrupted-write recovery still require acceptance.

![Native Playnite library workspace in v0.5.115, showing a selected 20-game scan and separate all-shown action](Docs/readme/development-v05115-scan.png)

*Actual v0.5.115 runtime: standard row selection, direct selected-game and all-shown actions, optional review-first mode and progress feedback.*

## Engineering at a glance

| Engineering challenge | Approach |
| --- | --- |
| Ambiguous entity resolution | Investigate competing identities using title, alias, edition, platform and release evidence; defer unresolved matches instead of guessing. |
| Safe automation | One authorized scan, missing-only automatic writes, durable identity decisions, a shared journaled writer and conditional undo. |
| Efficiency and fault tolerance | Bounded provider requests, incremental persistence, evidence reuse and verified-first processing in bounded waves. |
| AI-assisted development | Human-directed architecture, independent model-assisted reviews, regression fixtures, Git checkpoints and native acceptance. |

**Public verification:** [Windows build, test and package CI passed](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/runs/46514903692) on public commit `d8369e2` (November 30, 2026). A native selected-scope scan also processed all 20 selected games and recorded one automatic import. Full native acceptance remains open.

| Historical measured workload | Before | After |
| --- | ---: | ---: |
| In-process matcher, v0.5.76 → v0.5.77 | 784 ms | 126 ms |
| Cache checkpoint persistence, v0.5.77 → v0.5.79 | 404 ms | 119 ms |
| Disposable Playnite 12-game read-only scan, v0.5.77 → v0.5.79 | 18.09 s | 9.49 s |

These are specific older-version workloads, not current whole-library benchmarks or population-level accuracy claims. See the [evaluation record](Docs/EVALUATION.md) for workload details and limitations.

**Technical reviewers:** [AI engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md) · [Architecture](Docs/ARCHITECTURE.md) · [Regression tests](Tests/) · [Release gates](Docs/RELEASE_GATE.md)


## Why this project exists

Large PC and emulated-game libraries often contain abbreviated titles, ROM-list prefixes, regional releases, ports, compilations and incomplete catalog information. A similar name is not sufficient to establish that two records describe the same game. At the same time, requiring users to research every missing field individually defeats the purpose of automation.

Smart Metadata Matcher is designed around a single authorized scan: resolve identities using available evidence, apply safely verified missing fields, and reserve human decisions for genuine exceptions. The goal is an intelligent library-management workflow rather than a sequence of administrative dialogs.

## The workflow

| Step | What the extension does |
| --- | --- |
| **Select** | Choose games with Ctrl/Shift selection, or scan all games in the current filtered view. Exact counts identify the intended scope. |
| **Scan & apply** | With explicit scope and backup authorization, investigate identities and fill verified missing fields. Existing metadata and display titles stay intact in automatic mode. |
| **Review first** | Optionally prepare the proposed changes for explicit approval instead of automatic metadata writes. |
| **Resolve exceptions** | Inspect ranked candidate identities, request additional discovery and confirm chosen matches in batches. Unsupported or incomplete matches stay distinct from verified identities. |
| **Review metadata** | Compare multiple games, inspect full field values, customize proposals and approve the exact eligible batch. |
| **Finish** | See completed work and remaining exceptions, or open History for conditional undo and recovery information. |

## Interactive multi-game review

![Native v0.5.113 review workspace showing ranked identity dropdowns, field columns and batch selection](Docs/readme/development-v05113-matches.png)

*Actual v0.5.113 runtime: evidence-ranked candidates appear directly in the multi-game grid. v0.5.114–115 subsequently simplified action visibility and scan selection.*

The review matrix shows proposed metadata across many games simultaneously. Users can switch between game details and artwork/text, distinguish additions from retained or replaced values, and inspect individual games only when necessary.

<table>
<tr>
<td width="50%"><a href="Docs/readme/design-v05111-game-details.png"><img src="Docs/readme/design-v05111-game-details.png" alt="Game details comparison design preview" width="100%"></a><br><strong>Game details</strong><br><sub>Release dates, genres, developers, publishers and series.</sub></td>
<td width="50%"><a href="Docs/readme/design-v05111-artwork.png"><img src="Docs/readme/design-v05111-artwork.png" alt="Artwork and description comparison design preview" width="100%"></a><br><strong>Artwork and text</strong><br><sub>Cover, background, icon and description changes.</sub></td>
</tr>
</table>

*The paired images are v0.5.111 design previews with fictional sample data, not runtime screenshots or measured results. The native interface has since evolved.*

**Find & suggest** evaluates the selected games, reuses existing leads and performs targeted discovery where needed. Candidate recommendations remain separate from verified identity decisions and metadata approval. This supports efficient batch work without allowing a similarity score alone to authorize a write.

## Matching engine

The resolver uses shared evidence rules instead of a list of hardcoded game fixes:

- Title and alternate-title normalization preserves meaningful sequel numbers, edition markers and release distinctions.
- Platform compatibility, platform-specific release dates, catalog relationships, and independently available identity evidence help distinguish competing records.
- Targeted searches, bounded additional pages and exact catalog ID checks help recover incomplete discoveries. Reciprocal Steam product links can corroborate qualifying PC identities.
- Existing metadata can inform recommendations when it is independent evidence. Conflicting, incomplete or unverified evidence remains subject to review.
- Metadata availability is evaluated separately from identity: a correct match may still have no useful missing fields to import.

| Example | Why identity evidence matters |
| --- | --- |
| **Numbered sequels** | `Ys 1` and `Ys I` can represent the same game; `Mega Man X` and `Mega Man 10` must remain distinct. |
| **Ports and editions** | Identical titles can describe different releases. Platform-specific dates and catalog relationships can distinguish them. |
| **Ambiguous titles** | A numbered Sudoku entry may have multiple plausible records; the resolver must not guess from a name alone. |

[Resolver source](Source/CatalogSmartResolver.cs) · [Identity rules](Source/CatalogCore.cs) · [Resolver tests](Tests/CatalogSmartResolverTests.cs) · [Generalization tests](Tests/UniversalMatchingTests.cs)

## Engineering and validation

### Safety by design

- Automatic writes are missing-only, bounded to the authorized game set and use fresh identity checks. Existing values and display titles are preserved in this mode.
- Reviewed imports freeze the selected games and proposed values, require backup acknowledgement and revalidate current data before writing. Explicitly approved title changes affect Playnite display titles only, not ROMs, launch paths or emulator configuration.
- Automatic and reviewed imports share the same journaled writer, with staged media tracking, cancellation boundaries, conditional undo and recovery checks. These are implemented safeguards, not a claim that all failure modes have passed native acceptance.

```mermaid
flowchart TD
    A[Authorized game scope] --> B[Read-only catalog discovery]
    B --> C[Identity and field evidence]
    C --> D{Verified and authorized?}
    D -->|Yes| E[Missing-only import or reviewed proposal]
    D -->|No| F[Ranked choices or incomplete check]
    F --> G[Explicit identity and field review]
    G --> E
    E --> H[Shared journaled writer]
    H --> I[History and conditional recovery]
```

[Architecture and trust boundaries](Docs/ARCHITECTURE.md) · [Privacy](PRIVACY.md) · [Security](SECURITY.md)

### Evidence from development

| Check | Latest verified status |
| --- | --- |
| Windows Release build | Passed on v0.5.115 candidate; [public Windows CI passed](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/runs/46514903692) |
| Offline C# tests and package integrity | Passed |
| Full source regression gate | 52 scripts passed |
| Native UI and selected scope | Observed: exactly 20 selected games processed |
| Batch identity confirmation | Observed on v0.5.113: 10 identities saved; no useful import proposals for those games |
| Automatic import and History | Observed on v0.5.115: one game updated; imported values and History visible |
| Review-first batch import, cancellation, undo and interrupted-write recovery | Native acceptance remains pending |

<details>
<summary><strong>Actual selected-scope scan results</strong></summary>

![Native v0.5.115 results: one update, 11 no changes, seven catalog limits, one incomplete](Docs/readme/development-v05115-results.png)

</details>

The selected 20-game runtime scan returned one update, 11 no-change results, seven catalog limits and one incomplete check. The results demonstrate scoped execution and an actual write, not a controlled matching-accuracy benchmark. The 41 outstanding attention cases before that scan were not automatically resolved by repeated discovery. Platform-specific artwork quality remains a known limitation. Full host-path performance verification is deferred. See the [evaluation plan and measured historical benchmarks](Docs/EVALUATION.md).

[Runtime acceptance](Docs/DESIGN_C_RUNTIME_ACCEPTANCE.md) · [Release gate](Docs/RELEASE_GATE.md) · [Evaluation plan](Docs/EVALUATION.md) · [Changelog](CHANGELOG.md)

## Build from source

**Stack:** C#, WPF, .NET Framework 4.6.2, Playnite 10 SDK, IGDB/Twitch API, Python and PowerShell verification tools. Playnite 11 compatibility is not verified.

The public repository contains the current application implementation, offline tests and source checks. Build an experimental candidate locally on Windows using Git, .NET 10 SDK, PowerShell 7 and Python 3:

```powershell
pwsh -NoLogo -NoProfile -File .\Tools\Build-Candidate.ps1
```

The supported build entry point runs the full source gate, compiles the plugin, runs offline C# tests and checks the resulting `.pext` against the compiled DLL and manifest. It produces candidate evidence under ignored `Releases/CI/`; no package is installed or published. The [Windows CI workflow](.github/workflows/windows-ci.yml) uses the same entry point. Check the result for the exact public commit. Private continuity data and machine-specific release scripts are not distributed; the generic preview and audit helpers remain for regression coverage.

[Contributor guide](CONTRIBUTING.md) · [CI runs](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) · [Release readiness](RELEASE_READINESS.md)

## Download and install

**[Download v0.5.115 Preview 1][preview]** from GitHub Releases. Back up your library and extension data before testing. The previous [v0.5.17 beta][beta] remains available. The older beta has its own review interface and does not contain the development features shown above.

1. Download the `.pext` and release checksums; verify the package SHA-256 against the release's `SHA256SUMS.txt`.
2. Open the `.pext` with Playnite 10 Desktop and restart. Open **Main menu → Extensions → Smart Metadata Matcher**.
3. In IGDB settings, enter your own Twitch developer Client ID and Client Secret, test the connection and save. See [IGDB account setup](https://api-docs.igdb.com/#account-creation).
4. Back up both the Playnite library and extension data. Begin with a small reviewed batch. The new preview supports direct selected-game scanning and optional review-first operation.

<details>
<summary>Older downloadable beta interface</summary>

![Released beta review queue](Docs/readme/review-queue.png)

</details>

## Roadmap

Complete representative review-first batch acceptance and conditional undo; validate cancellation and deliberate interruption recovery on a disposable profile; then investigate remaining identity and artwork limitations using per-game evidence. Recovery acceptance remains a production-release blocker. The experimental preview is available with explicit limitations.

---

## How I build with AI

I started Smart Metadata Matcher to solve a problem in my own game library. I direct the product vision, requirements, system design, trade-offs and acceptance testing, and use AI as an implementation and research partner. I work iteratively: examine real behavior, challenge assumptions, test general rules against counterexamples, review changes independently, and verify the exact candidate before integration. The interface evolved through real Playnite testing, not just mockups.

AI-assisted development is part of the project's engineering process, not a claim that every line was written manually or that the implementation is fully validated. I remain responsible for review, testing and release decisions.

[Read the AI engineering case study](Docs/AI_ENGINEERING_CASE_STUDY.md) for collaboration methods, architecture decisions, measured progress and remaining acceptance gates.

Maintained by **HyunCafe**.

[Contributing](CONTRIBUTING.md) · [MIT License](LICENSE) · [Public beta][beta] · [Report an issue](https://github.com/HyunCafe/SmartMetadataMatcher-Public/issues)

[beta]: https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.17-beta.1

[preview]: https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1
