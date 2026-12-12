# How one exact match became a regression test

**Smart Metadata Matcher · Engineering case study · v0.5.125 · December 12, 2026**

[Project overview](../README.md) · [Matching code](../Source/CatalogSmartResolver.cs) · [Regression tests](../Tests/Stage5IdentityAutomationTests.cs) · [Release evidence](../RELEASE_READINESS.md)

A game called *Coral Signal* had one exact title match on Windows. The extension confidently filled its description. A second identifier, the Steam product ID, pointed to a different game.

I use cases like this to decide where automatic updates earn their place. The goal is to save people the work of comparing every game while protecting the data they already curated.

## Reproducing the error

*Coral Signal* is a fictional game in a disposable Playnite database. The catalog responses were simulated. This made it possible to repeat the same conflict and inspect the database after each run.

1. Give the local game a Windows platform and an ID from Playnite’s Steam integration.
2. Return one exact title match from the catalog. For the product ID, return another record.
3. Run an authorized scan. Reopen the database and compare the description and History with an independent control game.

In v0.5.122 a shortcut accepted the title before consulting the product link. The wrong description reached the database. A test that looked only at the ranking of the title candidate would have missed the failure.

## Changing the rule

The [resolver](../Source/CatalogSmartResolver.cs) now checks the Steam product when the game comes from the supported integration and the requested platform is Windows only. The change applies across titles. A missing link and a contradictory link carry different information.

| Evidence | Expected decision |
| --- | --- |
| The exact candidate and product agree | Continue with the remaining identity and field checks. Avoid a redundant lookup. |
| No product link exists | Evaluate the independent title, platform and release evidence. Absence alone does not disqualify a match. |
| The link contradicts the proposed game | Withhold automatic approval of that candidate. Keep a supported alternative available for review. |
| The provider cannot finish the check | Mark the check incomplete and leave the game unchanged. |

The [`CompetingStoreEvidence` test](../Tests/Stage5IdentityAutomationTests.cs) covers ten variations, including multiple records, inconsistent links and an unavailable provider. It checks the chosen ID where automation is allowed and counts the product requests. A separate [generalization suite](../Tests/UniversalMatchingTests.cs) challenges the rules with changed inputs.

## Following the decision into Playnite

An eligible identity still needs a missing field, a named scope and permission to update it. A [saved identity](../Source/CatalogConfirmedIdentities.cs) can outlive a lookup. The [approval contract](../Source/WorkspaceReviewContract.cs) and [journaled writer](../Source/CatalogEnrichmentWriter.cs) apply to both automatic and reviewed changes.

```mermaid
flowchart TD
    A[Chosen Playnite games] --> B{Evidence supports one release?}
    B -->|Uncertain| C[Compare releases or retry]
    B -->|Yes| D[Check missing fields and approval]
    C -->|Confirmed by user| D
    D --> E{Game still matches the approved snapshot?}
    E -->|Changed| F[Preserve intervening edit]
    E -->|Unchanged| G[Write approved fields and record History]
```

In another test, the game changed while the extension was preparing shared metadata. A check made only at the start of the operation would have been too early. The writer now checks the game again after staging. The intervening edit survived, no import was committed, and the unresolved operation blocked further writes.

## What I delegated to AI

I set the product goal and the boundaries for writes. I used AI to trace the early return across the resolver, cache and writer, develop counterexamples, implement the general rule and compare results against the earlier build. The decision to ship depends on repeatable observations, including which records actually changed.

The same method helped with usability. Opening the workspace from the main menu used to select the first game. That made a one-game scan look like the default. For v0.5.125 a separate WPF test opened a library, filtered out a selection and verified that the workspace chose no replacement. Opening from a right-click still preserves the selected games.

## Evidence and limits

| v0.5.125 check | Observation | Scope |
| --- | --- | --- |
| Automatic scan of seven games | Four updated, two held for review and one without a match. The conflicting product stayed untouched. | Simulated replies and an isolated Playnite database |
| Cancel a two-game reviewed import | Zero committed before starting, one after the first update, two without cancellation. Reopened History agreed. | Simulated replies and an isolated database |
| Filter 1,038 games to 1,030 eligible entries | Two nonoverlapping selections of 1,000 and 30, with no writes. | WPF workspace with synthetic games |
| Undo the latest of two previous imports | The earlier import and both saved identity choices survived reopening. | Playnite Desktop 10.63 with a disposable profile |

These checks cover specific failures. Measuring accuracy requires a separate, independently labeled set of games. Live provider testing, installation and controlled interruptions inside Desktop remain open. See the [acceptance plan](DESIGN_C_RUNTIME_ACCEPTANCE.md).

<details>
<summary><strong>Earlier matching and performance experiments</strong></summary>

On 17 labeled development examples, v0.5.118 raised correct automation from three to six of the six eligible games and reduced incorrect automatic choices from four to zero. A separate replay still exposed a case where two PSP editions of *Final Fantasy II* fit the same short title. Version 0.5.119 kept both for review. The 24-input replay yielded nine automatic decisions, two suggestions, eleven manual comparisons and two cases without a compatible match. It lacked original user-confirmed IDs, so those counts describe routing only.

A separate database rehearsal checked whether a manual *Shadow Warrior* override survived batch confirmation. It did, and an excluded genre and an out-of-scope control retained their earlier values.

| Workload | Baseline | Candidate | Observed result |
| --- | --- | --- | --- |
| Synthetic matcher, median of four measured rounds | v0.5.76 | v0.5.77 | 784 → 126 ms, Gen 0 collections 115 → 14 |
| Cache persistence, 2,000 existing + 200 new records, median of three runs | v0.5.77 | v0.5.79 | 404 → 119 ms, allocation 218.4 → 12.5 MB, full snapshot replacements 20 → 1 |
| Same 26 public-title live lookup examples | v0.5.77 | v0.5.79 | 31.61 → 15.37 s, both returned 19 correct strict results and zero false strict results |
| Same twelve-game disposable Playnite read-only scan | v0.5.77 | v0.5.79 | 18.09 → 9.49 s, records reusable after reload |

These are historical measurements for specific workloads. The live comparison was a single run. [Evaluation method and caveats](EVALUATION.md)

</details>

## Reproduce the automated checks

Use the [Windows build instructions](../README.md#get-the-current-build) or inspect the [workflow](../.github/workflows/windows-ci.yml). The repository includes the C# regression tests. The Desktop checks above used separate disposable profiles. The [architecture guide](ARCHITECTURE.md) maps the components and the [release checklist](RELEASE_GATE.md) describes what remains before distribution.
