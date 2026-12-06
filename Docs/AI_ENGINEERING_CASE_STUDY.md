# AI-assisted engineering case study

**Smart Metadata Matcher · v0.5.119 development source · December 6, 2026**

[Project overview](../README.md) · [Source](../Source/) · [Tests](../Tests/) · [Earlier v0.5.115 download](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1)

## The engineering problem

A game library presents an entity-resolution problem with noisy inputs, incomplete third-party data and consequential writes. Similar names can refer to different sequels, editions, ports or platforms. The challenge is to automate useful work without treating a plausible match as permission to change a user's library.

The project began with a practical need in my own Playnite library. I direct product goals, requirements, architectural trade-offs and acceptance decisions, using AI as a research, design, implementation and review partner. This is a working C#/WPF desktop extension, not a standalone demonstration of generated code. Runtime matching uses structured catalog evidence and deterministic rules; it does not require an LLM service.

## How I collaborate with AI

| Responsibility | Practice |
| --- | --- |
| Product direction | Define the desired user outcome, safety invariants and acceptance criteria; evaluate real UI behavior. |
| Technical coordination | Maintain a central development plan, bounded assignments, Git checkpoints and explicit handoffs when changing sessions. |
| Implementation | Use AI-assisted source changes, local builds, targeted tests and counterexamples rather than accepting plausible-looking code as complete. |
| Independent review | Use fresh model-assisted reviews to challenge existing logic, trace dependencies and identify root causes. Compare proposed changes against a known baseline. |
| Acceptance | Inspect actual application behavior, distinguish fixture evidence from native observations, and retain human control over data writes and release decisions. |

This workflow evolved because isolated fixes and successful source checks did not necessarily deliver a coherent user experience. Independent assessments shifted the emphasis from individual features and queue counts toward the full discovery-to-write path. The project is a practical example of maintaining context and engineering accountability over a long-running AI-assisted development effort. Independent model-assisted review is not third-party certification.

## Three representative engineering decisions

### 1. Resolve identities with evidence, not just similarity

A ranking helps decide which candidate to investigate first; it is not sufficient authorization. Edition and sequel distinctions, platform compatibility, relevant release dates and plausible rival identities matter. The resolver distinguishes recommendations, verified evidence and explicit user decisions. When coverage or identity remains uncertain, the safe result is review or an incomplete check.

Inspect: [resolver](../Source/CatalogSmartResolver.cs), [core identity rules](../Source/CatalogCore.cs), [generalization tests](../Tests/UniversalMatchingTests.cs), [resolver tests](../Tests/CatalogSmartResolverTests.cs).

### 2. Separate durable intent, discovery evidence and write authorization

A saved user choice is not the same thing as a temporary lookup result. Identity evidence, metadata availability and approval have different responsibilities and lifetimes. A correct identity may have no useful missing metadata. Automatic writes are scoped and missing-only; reviewed writes require explicit approval and live checks. Both paths use the shared writer.

Inspect: [saved identities](../Source/CatalogConfirmedIdentities.cs), [scan workflow](../Source/AutomaticScanOperation.cs), [approval contract](../Source/WorkspaceReviewContract.cs), [writer](../Source/CatalogEnrichmentWriter.cs).

### 3. Improve orchestration without weakening safety

Earlier automation waited for discovery to complete before writing. The v0.5.107 change processes verified ready games first, then works in bounded waves, preserving earlier completed commits when a later provider read fails. It also preserves credible alias rivals and distinguishes definitively incompatible results from incomplete checks. Cache changes reduce redundant persistence work while retaining content checks.

Inspect: [development history](../CHANGELOG.md), [scan workflow](../Source/AutomaticScanOperation.cs), [cache](../Source/CatalogScanCache.cs), [automation tests](../Tests/Stage5IdentityAutomationTests.cs).

## Measured results and evidence quality

The following historical comparisons are documented in the [evaluation record](EVALUATION.md).

| Workload | Baseline | Candidate | Observed result |
| --- | --- | --- | --- |
| Synthetic matcher, median of four measured rounds | v0.5.76 | v0.5.77 | 784 → 126 ms; Gen 0 collections 115 → 14 |
| Cache persistence, 2,000 existing + 200 new records, median of three runs | v0.5.77 | v0.5.79 | 404 → 119 ms; allocation 218.4 → 12.5 MB; full snapshot replacements 20 → 1 |
| Same 26 public-title live lookup examples | v0.5.77 | v0.5.79 | 31.61 → 15.37 s; both returned 19 correct strict results and zero false strict results |
| Same twelve-game disposable Playnite read-only scan | v0.5.77 | v0.5.79 | 18.09 → 9.49 s; records reusable after reload |

These comparisons cover particular workloads and older versions. They do not establish population-level accuracy or v0.5.115 end-to-end throughput. The live provider comparison is a single run and latency may vary.

**From fixture improvement to a new counterexample.** On the same 17 labeled development fixtures, v0.5.118 correctly automated six of six eligible cases, up from three, and eliminated four incorrect automatic choices. Replaying different inputs exposed a remaining problem: the plain PSP title *Final Fantasy 2* fit two editions. v0.5.119 holds that decision for review. For staged *Shadow Warrior* and *Tomb Raider* entries, the matching developer credit now explains which release leads. The 24-input replay produced nine automatic matches, two suggestions, eleven manual comparisons and two cases without a compatible match. It had no collection of original user-confirmed identities from which to estimate accuracy.

A disposable database rehearsal exercised the override and approval path. After reopening the database, History agreed with three saved identities, including the user's chosen Shadow Warrior release. An excluded genre and an out-of-scope game retained their original values. The package also loaded in disposable Playnite 10.63. The complete native review walkthrough and interrupted-write recovery acceptance remain open. [Public Windows CI](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) · [Release readiness](../RELEASE_READINESS.md)

![Actual selected-scope scan results from v0.5.115](readme/development-v05115-results.png)

## Why this is a demanding AI-assisted workflow

The engineering work spans C# and WPF, asynchronous desktop UI state, provider APIs, evidence-based matching, persistence, media staging, write authorization, failure recovery, compatibility, packaging and repeatable tests. Changes in one area can invalidate assumptions in another. Fresh reviews, larger-context architectural reasoning and targeted behavioral testing are useful when reconciling those dependencies, especially when a symptom spans multiple components.

The development objective is correct, useful enrichment with the fewest necessary user decisions, not maximum code generation or minimum review counts. Higher automation is worthwhile only when evidence supports it.

## Next validation milestones

- Complete representative native review-first imports, cancellation and conditional undo.
- Demonstrate interrupted-write recovery and paired-backup restoration on disposable profiles before production release.
- Evaluate independently labeled held-out identity cases, field-level enrichment and native full-path performance; investigate remaining catalog and platform-specific artwork limitations.

No claim is made that all runtime acceptance gates are complete, that the matcher outperforms other providers, or that the development approach establishes a general AI model benchmark.

## Reproduce or inspect

Start with the [Windows candidate build](../Tools/Build-Candidate.ps1), [CI workflow](../.github/workflows/windows-ci.yml), [architecture and trust boundaries](ARCHITECTURE.md), [evaluation protocol](EVALUATION.md), and [release criteria](RELEASE_GATE.md). The public source can be built as an experimental candidate for testing with paired backups. The repository deliberately excludes private library exports, credentials and local development state.
