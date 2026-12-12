# Architecture and safety boundaries

This guide follows the [current source](../extension.yaml) from library selection to conditional undo. See [release readiness](../RELEASE_READINESS.md) for the builds and behaviors verified in Playnite.

## Execution model

Smart Metadata Matcher is a Playnite 10 .NET Framework 4.6.2 `GenericPlugin`. It executes **inside Playnite**, with the permissions of its Windows user; it is not sandboxed. The extension does not run an independent background service.

```text
Playnite menu / extension entry point
  Source/Plugin.cs
      |
      v
Library Workspace and History presentation
  Source/LibraryWorkspacePreview.cs
  Source/LibraryWorkspacePreview.History.cs
  Source/LibraryWorkspacePreview.Scan.cs
  Source/LibraryWorkspacePreview.Review.cs / ReviewMatrix.cs
  Source/LibraryWorkspacePreview.Automatic.cs
      |
      +-- Read-only discovery and identity evidence
      |     WorkspaceCatalogLookup -> IgdbReadOnly, CatalogCore, CatalogSmartResolver
      |     CatalogCandidateEvidence / CatalogScanCache
      |
      +-- Selection and approval
      |     WorkspaceBatchReview / WorkspaceReviewContract
      |     WorkspaceFreshStrictLookup / CatalogConfirmedIdentities
      |     WorkspaceNativeSingleImport / WorkspaceNativeConfirmedBatch
      |
      +-- Approved metadata writes and conditional undo
            WorkspaceImportCoordinator -> CatalogEnrichmentWriter / EnrichmentPlan
            EnrichmentJournal / CatalogMediaStagingJournal
            CatalogRecoveryConsistency
```

The diagram groups responsibilities; it does not imply that each component directly calls the next or that the whole batch is one transaction.

## Scan and review

One authorized scan must resolve identities, check fields and apply verified missing-only changes automatically within its authorized scope. Manual intervention is for genuine exceptions (uncertain identity, protected choices requiring a new decision, drafts, conflicts or safety failures), not routine cache refresh or field verification. Keep review-first and explicit overrides available. No broadening of write permissions: exact identity checks, backup acknowledgement, current-value guards, shared writer, journal, undo and recovery remain mandatory. Internal state should drive actionable user-visible outcomes rather than expose required implementation steps. This is a continuing acceptance requirement, not a claim of current end-to-end parity.

The main menu opens a local overview with no selected game. The game menu passes explicit game IDs. Filtering never substitutes a different game for a hidden selection. The batch picker uses the visible order and selects up to 1,000 eligible games. Selecting a batch or saving a connection never authorizes a scan.

For Windows-only games from the supported Steam integration, the resolver checks product evidence even when one exact title appears unique. A competing product can prevent automatic approval. A missing link leaves other independent evidence available. For an identified collection member, the writer rechecks the collection link and holds back the member’s artwork and release date. For a linked platform edition, it verifies the link to the parent again.

Automatic scan applies already verified identities first. It then alternates bounded discovery, exact-ID pages, and the same missing-field commit path. Earlier commits remain durable when later waves stop. Protected choices stay visible. Discovery passes compatible leads to the review workspace even when the available evidence cannot authorize an import.

Scan results and Review first use the same review workspace. An explicit match choice still checks the exact catalog record and saves a separate identity decision. The workspace reuses the exact field projection and freezes the selected games and values when the user approves the ready list. One acknowledged backup covers this named batch. The same native batch coordinator applies one or more reviewed games through the original journaled writer. Status updates stay in the workspace. Per-game draft editing remains available.

## Data flow and trust boundaries

| Stage | Principal code | Boundary and behavior |
| --- | --- | --- |
| Read local game state | [`LibraryWorkspacePreview`](../Source/LibraryWorkspacePreview.cs), [`WorkspaceTaskClassifier`](../Source/WorkspaceTaskClassifier.cs) | Reads Playnite title, platform and metadata through the SDK. Local inspection and review discovery leave game data unchanged. Approved imports can update Playnite metadata. ROMs and launch actions stay untouched. |
| Query remote catalog | [`IgdbReadOnly`](../Source/IgdbReadOnly.cs) | Requests Twitch OAuth and IGDB search/identity data. Game lookup terms and network information leave the machine; a successful lookup is not identity proof. |
| Evaluate candidates | [`CatalogCore`](../Source/CatalogCore.cs), [`CatalogSmartResolver`](../Source/CatalogSmartResolver.cs) | Compares title, platform, ordinals, editions, release data and plausible rivals. Similarity and ranking points are heuristics, not calibrated correctness probabilities. Search results are bounded and may be incomplete. |
| Prepare a reviewed selection | [`WorkspaceBatchReview`](../Source/WorkspaceBatchReview.cs), [`WorkspaceFreshStrictLookup`](../Source/WorkspaceFreshStrictLookup.cs) | Treats fresh strict evidence and user confirmation as distinct entry points to live, exact-field review. |
| Approve and recheck | [`WorkspaceReviewContract`](../Source/WorkspaceReviewContract.cs), [`WorkspaceImportCoordinator`](../Source/WorkspaceImportCoordinator.cs) | Freezes the selected games, exact IDs, drafts and proposed titles after field review. Review-first requires itemized approval and backup acknowledgement. The default scan-and-apply operation accepts a bounded list of games and a separate backup acknowledgement up front. It fills missing fields only and sends uncertain identities and drafts to review. The coordinator rechecks each live Playnite snapshot. |
| Apply and recover | [`CatalogEnrichmentWriter`](../Source/CatalogEnrichmentWriter.cs), [`EnrichmentJournal`](../Source/EnrichmentJournal.cs), [`CatalogMediaStagingJournal`](../Source/CatalogMediaStagingJournal.cs) | Writes approved Playnite metadata serially, records write-ahead intent and staged media, and stops on failure. Completed changes are not rolled back atomically as a batch. |

## Persistence and recovery

- **User data:** Scan cache, saved identity decisions, ignored entries, history and journals reside in the Playnite extension's local user-data area, not in the public `.pext`. See [privacy](../PRIVACY.md).
- **Credentials:** The user supplies Twitch developer credentials; the source stores them locally with Windows CurrentUser DPAPI, while the OAuth token remains in memory. Code running under the same Windows user remains inside the trust boundary.
- **Lookup:** A scan reuses one IGDB client and retains at most 64 individual discovery query results in memory. Discovery, diagnostics and exact-ID reads share the same paced transport. Requests within a session start at least 310 ms apart. Unresolved Steam games with one Windows platform can use a unique reciprocal product link and exact title to corroborate identity. Exact alternate names can recover candidates after a complete title search finds no plausible identity. Exact-ID checks fetch fresh data for their planned commit page. The IGDB HTTP handler disables redirects and cookies. [IGDB rate limits](https://api-docs.igdb.com/#rate-limits)
- **Scan persistence:** Every ten completed results publish a new atomic chunk. Only chunks tied to the current v1 snapshot are replayed. An automatic run reuses one scan cache and defers routine compaction to the end. The commit reader checks the exact content of the base and current checkpoints before reusing parsed records. Normal completion, cancellation, and a handled scan error can fold the saved results into one v1 snapshot. After an abrupt exit, older builds read the last v1 snapshot and newer builds can replay its completed chunks. The cache invalidates dated results when the local release year changes.
- **Workspace state:** The dispatcher owns operation lifetimes. Workers receive cancellation tokens. The review state owns transient drafts and field comparisons. The scan cache can carry versioned resolver evidence for 24 hours, bound to game ID, local title, platform, release year, catalog ID and title, and scan timestamp. This short reuse window limits exposure to catalog changes across sessions. Each operation prepares exact field values against the current missing fields.
- **Field protection:** The writer compares live game state with the approved snapshot. Existing metadata values are preserved by default; deliberate edited descriptions or display-title changes require their respective approval flow. Shared Playnite genre/company/series entries are not automatically deleted by undo.
- **Crash and undo:** Per-operation field and media-staging journals support conditional undo and recovery checks. An unresolved or inconsistent journal blocks new writes rather than guessing a cleanup. These logs are **not a cross-file atomic database transaction**, and successful offline fault fixtures do not prove recovery after an actual Playnite process crash.
- **Scope:** ROM contents, emulator configuration, executable paths and launch actions are outside the writer's intended mutation scope.

## Navigation for reviewers and contributors

| Purpose | Start here |
| --- | --- |
| Plugin entry point and user workflow | [`Source/Plugin.cs`](../Source/Plugin.cs), [`Source/LibraryWorkspacePreview.cs`](../Source/LibraryWorkspacePreview.cs) |
| Title and platform matching | [`Source/CatalogCore.cs`](../Source/CatalogCore.cs), [`Source/CatalogSmartResolver.cs`](../Source/CatalogSmartResolver.cs), [`Source/NameRules.cs`](../Source/NameRules.cs) |
| Batch approval and identity persistence | [`Source/WorkspaceReviewContract.cs`](../Source/WorkspaceReviewContract.cs), [`Source/CatalogConfirmedIdentities.cs`](../Source/CatalogConfirmedIdentities.cs) |
| Metadata writing, history and recovery | [`Source/CatalogEnrichmentWriter.cs`](../Source/CatalogEnrichmentWriter.cs), [`Source/EnrichmentJournal.cs`](../Source/EnrichmentJournal.cs), [`Source/CatalogRecoveryConsistency.cs`](../Source/CatalogRecoveryConsistency.cs) |
| Offline tests | [`Tests/NameRulesTests.cs`](../Tests/NameRulesTests.cs), [`Tests/UniversalMatchingTests.cs`](../Tests/UniversalMatchingTests.cs), [`Tests/JournalFaultMatrixTests.cs`](../Tests/JournalFaultMatrixTests.cs) |
| Reproducible Windows candidate build | [`Tools/Build-Candidate.ps1`](../Tools/Build-Candidate.ps1), [Windows CI](../.github/workflows/windows-ci.yml) |

The current supported build entry point compiles the Playnite extension, runs offline tests and checks a local candidate `.pext`. CI artifacts are **not approved releases**. Source checks, synthetic matching tests and disposable-file journal tests do not establish real-world matching accuracy, dependency trust or Playnite host behavior.

For the remaining verification gates see [release readiness](../RELEASE_READINESS.md), [release criteria](RELEASE_GATE.md) and the [evaluation plan](EVALUATION.md). For historical rationale see [design decisions](../DECISIONS.md); those decisions record past checkpoints, not current approval.

## Remaining maintenance priorities

- The consolidated multi-game review matrix is implemented in the workspace partials. Native review-first batch imports, cancellation, conditional undo after later edits and interruption recovery still require acceptance.
- Cache compaction and startup still process the entire v1 snapshot. Measure larger libraries near the storage cap before changing that format.
- A separate review action can start a separate IGDB session. The common transport keeps exact reads fresh and discovery reuse local to a session.
- Keep compile and package checks for structural invariants. Prefer behavioral tests for edition evidence, write scope, and error paths as those areas change.
