# Changelog

## v0.5.125 - First use and library navigation

- Open Smart Metadata Matcher directly from Playnite’s Extensions menu or right-click selected games.
- Connect IGDB from the workspace. In-app instructions lead to the Twitch developer console. The connection check saves working credentials in one action and leaves existing settings intact if the check fails.
- Open the library with a summary of missing fields. Opening from Playnite games preserves their selection. A filter no longer picks a different game when a selection disappears.
- Select visible games in groups of up to 1,000 without changing the import limit. Review the exact list before applying anything.
- Reach metadata customization directly, see backup instructions at approval and open recovery status from the warning. Recovery blocks automatic imports and undo.

## v0.5.123 - Product checks, safe staging and scan results

- Check Windows Steam product links before accepting a unique title. Recheck older automatic matches and keep manual decisions.
- Reject extra installment numbers on inferred platform editions. Route completed searches with only unrelated add-ons or sequels to catalog limits.
- Stop if a game changes while Playnite stages artwork or shared metadata. Preserve intervening edits and block further writes when recovery is needed.
- Put confirmed games due for a field recheck in To check. Keep identity changes and conflicts visible for review.
- Restore Settings, Review first and scan controls as soon as the latest or selected undo finishes.
- Show each updated game once with its applied fields, incomplete data and omitted artwork. Preview and import now validate image IDs the same way.

## v0.5.122 - Verified platform editions

- Resolve an exact original title to its uniquely linked port, remaster or expanded release when the catalog excludes the original on the requested platform and the evidence agrees.
- Exclude unrelated add-ons and explicit later installments from automatically offered review leads. Exact titles and scoped aliases still appear for review.
- Recheck a verified platform edition's parent link before authorized missing-field writes.

## v0.5.121 - Actions that match the available evidence

- Confirm one matching lead directly, choose among several, or open the right search or check for a row without a choice.
- Keep release qualifiers when evaluating leads from shortened searches. Carry a verified identity from review discovery into the suggestion without granting import approval.
- Keep incomplete checks and catalog limits visible. Manual confirmation, exact verification and review of metadata changes remain separate steps.

## v0.5.120 - Verified collection members

- Automatically resolve one exact playable member of a verified collection when the platform and release evidence agree and the checked candidates leave a unique match.
- Fill verified missing fields in the authorized scan. Leave the member’s artwork and release date for review when the local entry names the collection.

## v0.5.119 - Same-title review

- Check for competing editions before selecting a multi-platform remaster or port released later on the requested platform. A bare title can refer to either PSP release of Final Fantasy II.

- When a completed search finds several games with the exact title on the selected platform, compare those identities in review. A unique matching developer can now explain a recommendation even when the broader search also returned sequels. The user still chooses whether to confirm it.

## v0.5.118 - Bulk matching and field review (candidate)

- Recognize Sega Genesis and numbered PlayStation 1 labels. A trailing ROM region can identify a release when the canonical title and an independent platform year agree after rival checks.
- Preserve Japanese kana voicing and protect prototype, ROM hack and fan translation distinctions. Automatic imports leave shared-platform images for review while filling verified text and other fields.
- Show the reason for a recommendation in the comparison grid. Distinct developer credits can support a same-title recommendation. Confirm the shown suggestions together, leaving explicit alternatives and hidden rows alone. Include or exclude an available field directly in its cell.

## v0.5.117 - Workspace navigation and approval clarity (candidate)

- Open the workspace from selected Playnite games. The compact footer gives more space to the list. Search and reload shortcuts target the current page.
- View a game from scan outcomes and retain compatible filters. Review names the checked batch as included games.
- History lists sorting-title changes. Undo latest identifies the affected game and fields across all History, with scrollable detail and a separate confirmation area.

## v0.5.116 - Batch review follow-up (candidate)

- When metadata is saved but artwork is unavailable, Review keeps the game under **Need a check**. History retains the committed fields. The batch summary counts games with unavailable artwork and games never attempted. Automatic scan results also offer **View game** for an artwork omission under **Next steps**.

## v0.5.115 - Direct scan selection (candidate)

- Scan selected or all shown directly, with explicit eligible counts and review-first mode. No extra marking or scope change needed.
- Saved selections across filters remain available in the context menu; they never override the chosen action. Reopen last results from the secondary action area.
- Preserve selected IDs on reload and reject changed scope before authorization; keep exact approval and writer safeguards. Native interaction acceptance pending.

## v0.5.114 - Clear review next steps (candidate)

- Make enabled confirmation and review actions readable; only show actions with applicable work. Explain matching highlights separately from verified import selection.
- Hide import checkboxes until ready changes exist. After confirming identities, show ready proposals automatically or explain why nothing can be imported and what remains.
- Offer Done for now when there is no pending confirmation or selected import. Keep exact approval, backup, preflight, writer and recovery safeguards unchanged.
- Native review-to-import and recovery acceptance pending.

## v0.5.113 - Readable recommendations and targeted discovery (candidate)

- In-grid match selectors inherit the Playnite theme; short titles and years with full evidence tooltips. Show the leading candidate and distinguish supported suggestions from unconfirmed leads.
- Find & suggest reuses current choices, investigates missing or incomplete discovery, preserves existing pending choices and reports outstanding decisions separately from missing discovery. Full retry remains in the context menu.
- Recommendation-only year evidence supports staggered platform releases and exact canonical original release dates. Imported dates cannot establish independent support. Automatic import policy and exact confirmation/write gates remain unchanged.
- Native WPF and live recommendation acceptance pending.

## v0.5.112 - Interactive identity review (candidate)

- Multi-row Ctrl/Shift selection and context actions separate highlighting from import inclusion.
- Ranked inline identity choices use title/alias, platform, release and Steam evidence; suggestions do not confirm identities. Explicit batch confirmation rechecks exact IDs and live snapshots before preparing metadata.
- Keep incomplete discovery distinct from match decisions in the review matrix.
- Native build and live acceptance pending; no automatic match policy relaxation.

## v0.5.111 - Compare metadata across games (candidate)

- Review proposed metadata in a full-width comparison grid. Freeze the game column while comparing release dates, genres, developers, publishers, and series. Switch to artwork and descriptions from the same view.
- See additions, replacements, retained values, unavailable fields and incomplete checks at a glance. Inspect a game's full values, choose a compatible match, retry a check, or customize its fields when needed.
- Find games by title or platform, select ready games from the grid, and review the exact selected batch before applying it with one backup acknowledgement.
- Return stale games to field checking while preserving the other selections. Review completed work in the grid and open History for undo.

## v0.5.110 - Review and apply in one workspace (candidate)

- Use one review workspace from Scan results or Review first. Choose matches, preview verified fields, customize a game, and approve a selected batch with one backup acknowledgement.
- Show scan and import outcomes inline. Keep detailed evidence available on demand.
- Continue a full platform search with one bounded page. Require complete, consistent coverage before an automatic identity decision.
- Carry compatible search leads into review. Accept a bare platform abbreviation as a title wrapper only when an independent local year matches a catalog release on the requested platform.

## v0.5.109 - Investigate before asking for a decision (candidate)

- Check compatible alternatives when a saved match conflicts with the local platform. Keep the saved decision. Record a completed catalog limit for the checked local context and renew it when it expires.
- Use independent platform release years to rule out dated rivals and verify an exact alternate title through a unique Steam product link. Check derived alternate titles for additional review leads.
- Show decisions, retries and recovery under **Next steps**, with every result under **All outcomes**. Retry one authorized game without losing the scan results.
- Exclude platform-incompatible choices from the picker. Check a selected record or known IGDB ID and confirm it in the same window. Metadata still requires its own approval.

## v0.5.108 - Recover stronger identity evidence (candidate)

- Use a unique cross-checked Steam product link for unresolved exact PC titles. Require the same local and catalog identity at import.
- Look up exact alternate titles, preserve compatible alias rivals, and offer linked collection members for review. Keep literal underscores in title queries.
- Use structured release years for the requested platforms. Persist incomplete checks as retryable outcomes.

## v0.5.107 - Bounded automation and workflow integrity (candidate)

- Apply verified ready games before discovery, then commit bounded waves. Keep completed updates when a later provider read fails. Protected decisions open alternative search when selected.
- Keep explicit alias rivals when provider rows disagree. Report definitively incompatible checked results as no compatible match. Persist incomplete candidate-field checks as retryable outcomes.
- Reuse parsed checkpoint pages only for byte-identical files. Share selected-field rules and avoid staging an empty transaction.
- Disable redirects and cookies on the IGDB client and share source gates between preview and CI.

## v0.5.106 - Stage 5 identity and availability automation (candidate)

- Recheck decisive rival evidence, recover confirmed IDs through committed journal history, verify every mapped platform, and distinguish useful metadata from bounded no-additions observations. Preserve approval, missing-only writes and recovery boundaries. Runtime acceptance remains open.

## v0.5.105 - Stage 5 durable identity recovery (candidate)

- Recover a compatible explicit confirmation by its saved IGDB ID when the scan cache is missing, fields change or a prior exact conflict can be rechecked. Rebuild lookup evidence only after a comparable exact provider response; retain incompatible choices and drafts. Both scan modes use the same guarded cache renewal. No matching or writer policy changes.
- Local title/platform and known year changes remain conservative pending journal-proven identity migration. Runtime acceptance remains open.

## v0.5.104 - Stage 5 date evidence and scan result cleanup

- Match actual target-platform release years, including later regional or full releases. Preserve strict date contradictions, complete rival coverage and manual choices; compare known date sets for duplicate provider IDs.
- Keep protected-choice result summaries concise with matching evidence available on demand. Clear resolved marks only; retain unresolved, incomplete and unrelated selections. Runtime acceptance remains open.

## v0.5.103 - Stage 5 actionable queue and compact selection

- Default to To improve using automatic eligibility; keep exceptions, complete, no-additions, ignored and all-games views accessible. Use current-condition Status labels rather than history.
- Replace Bulk actions with a tri-state visible-game mark checkbox and selected-game context actions. Keep marks outside filters and explicit scope; compact the footer and retain review, cancel, result and authorization paths. Runtime acceptance remains open.

## v0.5.102 - Stage 5 secondary action cleanup

- Keep the default workspace limited to Library, Needs attention, Settings, History and the selection-to-scan action bar. Move maintenance, diagnostics and shortcuts to on-demand Settings; move legacy title undo and secondary history tools into History.
- Integrate ignored games into the existing status filter, remove redundant context History entry and misleading static inspector status; preserve reviewed approval, explicit identity decisions, online artwork consent and recovery gates. Runtime acceptance remains open.

## v0.5.101 - Stage 5 legacy workflow retirement

- Always consider all supported missing fields. Keep platform/source and status filters alongside search; retain explicit scope and optional review.
- Retire standalone limited scans, strict checks, saved-result refresh and duplicate details popup. Normal scan and reviewed preparation own verification; customization performs its exact field check automatically.
- Compact the inspector and place the read-only field comparison within metadata customization. Preserve game-specific manual actions, recovery, history and undo. Runtime acceptance remains open.

## v0.5.100 - Stage 5 unified bottom action bar

- Move selection, shared scope, review mode and primary scan action into one full-width bottom bar. Remove the oversized top task card and separate list tray; keep status and cancellation visible. Hide selection controls in results. No processing or writer policy change.
- Runtime acceptance remains open, including successful automatic imports.

## v0.5.99 - Stage 5 single primary workflow

- One primary scan action, with optional Review before applying mode. Marks select scope only; remove the separate marked-review button. Scoped review discovers pending games before preparing the existing reviewed import plan and leaves unresolved games for attention.
- Preserve explicit automatic authorization, itemized reviewed approval, strict matching, missing-only automatic writes, history and recovery. Runtime acceptance remains open.

## v0.5.98 - Stage 5 task-oriented workspace (runtime candidate)

- Lead with automatic missing-only processing and keep review-first separate. Explicit shared scope: entire library, current filtered view, or marked games; empty selections never widen. Recheck exact automatic scope after reload before authorization.
- Start in Library; keep Needs attention prominent, retain all status filters in one selector. Move technical field checks and custom drafts into a disclosure. Keep matching, field preparation, approval, history and writer contracts unchanged.
- Show persistent in-workspace scan results with readable selection, direct decisions, history and return navigation. Runtime acceptance remains open, including real imports.

## v0.5.97 - Stage 5 provider and write outcome accounting (integrated preview candidate)

- Distinguish failed mandatory provider reads from completed matching results; do not persist failed rival lookups or create false manual decisions. Stop on systemic provider failure with affected games and unprocessed counts separated.
- Account for uncertain commit outcomes separately and stop without automatic retry. Preserve existing journal/recovery gates. Wrap result details and disclose excluded marked games. No live write or recovery acceptance claimed.

## v0.5.96 - Stage 5 shared field eligibility (development slice)

- Share a pure missing-only provider field plan across exact preview, artwork preparation and the writer. Keep exact review binding, draft options, live-state preflight and journal unchanged. Blank reference values and invalid media IDs cannot authorize a field.
- Report per-game unavailable fields and clean no-op reasons; distinguish selected incomplete checks from identity decisions. Broader run failure/recovery classification and integrated acceptance remain open.

## v0.5.95 - Stage 5 protected-choice alternatives (development slice)

- Investigate protected identity conflicts and stale choices inside the authorized scope without silently replacing choices. Use bounded shared discovery and show platform-compatible, relevant review leads in the existing picker; selection still requires fresh exact verification and explicit approval.
- Preserve old confirmation until replacement cache record is saved; confirmation mismatch remains fail-closed. No changes to the automatic writer. Shared field planning, typed outcomes and integrated runtime acceptance remain open; interrupted-write recovery remains a release blocker.

## v0.5.94 - Stage 5 decision-fact proof renewal (development slice)

- Bind machine proofs to decision-relevant winner facts (platform, aliases, dates, type and edition lineage). Requalify prior proofs and reuse bounded discovery when facts change; treat evidence drift separately from confirmed contradictions. Verify the exact record in the reviewed strict import route as well. Preserve manual choices and the existing writer.
- Protected-choice alternatives, field planning/outcomes and full runtime acceptance remain open. Existing Stage 3/4 deferred gates and interrupted-write recovery blocker remain open.

## v0.5.93 - Stage 5 targeted candidate retrieval (development slice)

- Continue saturated broad searches with bounded target-platform queries and exact/prefix rival checks. Search derived index-free leads without treating them as identity proof. Retain contradictory provider representations and abstain on material disagreement. Invalidate older machine proof policy; preserve explicit decisions.
- Host acceptance, decision-fact proof renewal, protected-choice alternatives and unified field outcomes remain open.

## v0.5.92 - Stage 5 bounded machine identity recovery (development slice)

- Rediscover rejected unprotected saved identities once inside the same authorized operation; reuse existing resolver, exact pages and writer. Retain explicit manual choices and drafts. Incomplete provider identity data is not a durable contradiction.
- Stage 5 design reconciliation: further candidate coverage and proof improvements, protected-choice alternatives, field outcomes and full-path runtime acceptance remain open. No successful automatic import established by v0.5.91. Interrupted-write recovery remains a release blocker.

## v0.5.91 - Stage 5 automated identity resolution (private preview candidate)

- Align exact ID, title and platform validation across confirmation and import; persist specific conflicts and route them to match correction instead of repeating blocked reviews.
- Renew confirmed field-only stale choices internally using the same exact provider record; allow fresh strict machine-only replacement within the authorized scan. Preserve manual choices, drafts, strict evidence, missing-only writes and recovery gates.
- Two primary scan actions; retain bounded scan and refresh under Advanced, contextual results and stop, loaded assembly version in title. Explicit correction is an identity decision, not approval to write.
- v0.5.90 desktop launch, 25-game review-first scan, named marked scope and result return observed. Automatic writes not yet demonstrated; v0.5.91 Windows and whole-path runtime acceptance pending. Interrupted-write recovery remains a release blocker.

## v0.5.90 - Stage 5 scan workflow clarity (private preview candidate)

- Distinguish review-first and authorized scan-and-apply; show the eligible scope count before authorization, explain global versus marked scope and disclose protected choices excluded from the operation.
- Show overall finished counts during automatic matching, exact checks and writes; preserve safe cancellation and retain the most recent consolidated result within the workspace session, including after opening individual games.
- Open current game state when a result is not eligible for saved-match review. No change to write eligibility, matching rules, title policy, persistence or authorization. Mixed-library runtime acceptance remains pending.

## v0.5.89 - Discovery request reuse (private preview candidate)

- Reuse existing diagnostic fields for complete unresolved rival samples; retain the optional numeric-ID lookup when platform, type or platform release evidence is incomplete. Matching rules, strict proof policy, exact-ID preflight and request pacing are unchanged.
- Compare identical mocked complete and sparse review cases at the actual resolver entry point; retain request-count and evidence-provenance regression checks. Provider multiquery remains deferred.
- Add aggregate scope, rediscovery, cache-hit and reused-rival counts plus worker, result callback and reload-attempt timings for normal authorized scans. No user titles or credentials added to logs. Real whole-path performance remains unverified.

## v0.5.88 - Batch persistence performance (private preview candidate)

- Reuse exact-content-validated journal payloads, media prefixes and scan snapshots for the lifetime of an automatic or reviewed batch. Retain disk reads, recovery checks, field checks, durable flushes and isolated replay results.
- Rev90 paired disposable 24-game persistence fixture: median 894.25 to 532.58 ms at 300 historical operations and 2712.83 to 1286.32 ms at 3000. Includes 18 durable journal commits (12 artwork), not actual Playnite database or network operations. Host end-to-end timing remains unverified.
- Retain replay, external-change, corruption and mutable-result safety tests and the optional persistence benchmark. No change to write authorization or UI workflow.

## v0.5.87 - Import failure isolation (private preview candidate)

- Continue only after explicitly classified pre-write item failures and a fresh clean recovery check; stop on authorization, unexpected, journal and writer failures.
- Treat cover, icon and background downloads consistently; disclose omitted artwork, preserve cancellation and keep missing-only writes journaled.
- Preserve staged media when prepare or another external write is uncertain; reject unreadable journal files.

## v0.5.86 - Availability state correction (private preview)

- Persist completed exact-field availability from focused checks, batch review and authorized automatic scan; clear obsolete negative results when new additions are found. Reclassify the workspace without treating a cache result as permission to import.
- Preserve confirmation conflicts for review and keep unavailable metadata out of automatic processing during the existing retry window.

## v0.5.85 - Matching and metadata state (private preview)

- Preserve unresolved matching rivals and expire outdated or future strict identity proof.
- Revisit partial imports; retain explicit ignore and exact no-additions results with a seven-day retry interval.
- Refresh saved suggestions with strict evidence and preserve confirmed identities, invalidated manual choices and drafts for review.

## v0.5.84 - Scan and apply verified missing fields

- Choose a named set of games and acknowledge a restorable backup to fill missing metadata and artwork in one operation. The result lists games that need judgment and opens History for undo. Review-first remains the default.
- Verified identities survive a workspace restart for up to 24 hours. Changed identity inputs and incomplete rival searches require fresh evidence or review. Missing-field changes trigger a new field plan.
- Share provider access across the operation, fetch exact metadata in pages and check approved field values before writing.

## v0.5.83 - Bulk review from scan to approval

- Reuse strict matches established during the current scan. Older suggestions still go through the existing identity checks.
- Review exceptions together, check exact metadata in pages, and open the itemized approval automatically. A partial field check can continue with an explicitly reduced selection.

## v0.5.82 - Bulk identity review

- Confirm checked IGDB identities together, leave individual games out, and continue to the existing metadata approval after checking exact fields.
- Recheck strong suggestions with the existing strict resolver when review opens, so independently verified identities can proceed without manual confirmation.

## v0.5.81 - Identity review scope

- Leave declined or failed identity rows out of the current review. Rebuild the remaining plan and require a fresh field check, including when one game remains.

## v0.5.80 - Release candidate

- Discover titles from structured ROM region, language, disc, and verification tags while retaining the original title for identity checks.
- Report provider timeouts separately from operator cancellation.

## v0.5.79 — Preserve parenthetical title words (private preview)

- Require a numeric or single-letter revision identifier before removing a parenthetical revision tag from a search hint.

## v0.5.78 — Scan checkpoints and IGDB sessions (private preview)

- Write incremental scan checkpoints and publish the compatible v1 snapshot at the end of a scan. Keep completed checkpoints after an interruption.
- Reuse IGDB sessions and individual discovery queries. Use one request pacing and retry policy with fresh exact-ID checks for imports.
- Move scan presentation and review operation state into dedicated components. Keep region and revision tags and billing variants as discovery hints.

## v0.5.77 — Matching and architecture maintenance (private preview)

- Remove retired Classic screens, policies, and the obsolete metadata import path. Keep legacy undo and its journal formats.
- Match platform aliases through one reference table and distinguish the standalone word “Version” from words such as “Conversion.”
- Preserve release evidence across IGDB discovery methods and keep a bounded lookup cache. Dated Playnite games now retain their saved scan results until their local year changes.
- Reduce matching work and replay the metadata journal once per workspace reload. Move History presentation into its own source file.

## v0.5.76 — Accessible batch approval (private preview)

- Give each batch approval group an accessible name with its game, platform and exact IGDB ID.

## v0.5.75 — Approval table readability (private preview)

- Set explicit high-contrast table headings and allow smooth scrolling through long comparison values. Align field labels with the start of their values.

## v0.5.74 — One library workspace (private preview)

- Retire Classic from Playnite navigation. Keep the existing matcher, import safeguards, legacy metadata and title undo, and journal recovery.
- Make the first pending scan easier to find. Show duplicate scan actions only when they offer a different scope, and put less frequent tools under Advanced.
- Give approval tables consistent read-only rows, wrapped values, and keyboard scrolling. Group batch changes by game and show the proposed changes directly from review.
- Improve compact window layouts, keyboard focus, accessibility labels, and visible recovery guidance.

## v0.5.73 — Preserve shared artwork during legacy undo (private preview)

- Preserve imported artwork still referenced as a cover, icon, or background when undoing an earlier import.

## v0.5.72 — Design C history and recovery (private preview)

- Show earlier description and cover imports in History and restore them through Undo latest after newer imports have been undone.
- Preview and approve display-title corrections for previously imported games through History. Corrections use the existing journal and preserve custom sorting names.
- Offer undo for existing legacy title-cleanup batches in Advanced when the legacy journal is present.

## v0.5.71 — SNES platform alias (private preview)

- Recognize the exact Playnite platform name `Nintendo SNES` when verifying IGDB's Super Nintendo platform ID. Mixed platform labels still require review.

## v0.5.70 — Bounded review selection feedback (private preview)

- Prevent bulk Mark highlighted and Mark all shown from selecting more than the existing 1000-game review limit; reject the entire over-limit action without partially changing marks.
- Prevent individual Mark checkboxes from exceeding that limit, and show an actionable message instead of silently dismissing an invalid Review request.
- Preserve current marks, all IGDB exact-identity and approval gates, shared importer, journals, undo, and Classic fallback. No Playnite metadata writes performed by marking.
- Pure C# boundary cases and source guard regressions added. Real Playnite/WPF behavior and import/undo/recovery remain unverified.

## v0.5.69 — Review plan interaction clarity (private preview)

- Make both read-only review grids non-selectable by mouse, remove alternating/highlight-like row fills, and preserve scrolling and full-text hover tips. The main game list and IGDB identity chooser remain selectable.
- Simplify review instructions and state the return-to-review / field-plan / Apply path; do not imply that merely reading or selecting a proposal approves it.
- Preserve exact IGDB verification, explicit backup/final approval, automatic safe Playnite display-title cleanup, shared writer, recovery/undo and Classic fallback unchanged.
- Source tests are not WPF or Playnite acceptance; Windows build, live navigation, import, undo and recovery remain to be verified.

## v0.5.68 — Contextual identity recovery (private preview)

- No-match games now open the existing exact-ID IGDB search instead of a blocked review. A chosen suggestion returns to the same focused/marked review scope; review marks are not import approval.
- Focused review/double-click/context menus expose **Find IGDB match** when appropriate; unscanned games receive a clear scan-first message.
- Preserved exact identity confirmation, live fields, final approval, writer, journal, undo and Classic fallback. Continuity records only current unresolved work.

## 0.5.67 — Cohesive Design C workspace presentation (private preview)

- Prioritize **Review marked games** in the library selection tray while preserving explicit marking, unmarking, bulk triage, search, and per-GameId review scope.
- Turn the inspector into a task-oriented panel: primary focused review, live IGDB field comparison, and optional draft choices appear together; lesser-used refresh, identity-management, ignore/restore, and saved evidence live in a clearly labeled expandable section. The original event handlers and eligibility checks are retained.
- Separate identity and field-check prerequisites from final Apply / Classic / Close actions in the existing review dialog. Reduce the one-game review's unused grid height without changing any import preflight, title planning, approval or backup gate.
- Simplify History copy and group view-only hide/restore under a single Visibility menu; emphasize conditional Undo Latest while keeping newest-first selected undo and recovery inspection.
- Keep the dark blue/cyan identity and existing keyboard and context-menu shortcuts. No importer, journal, cache, credential, recovery or Playnite database write logic was modified.
- Source regression tests only. Windows/WPF appearance and real Playnite import/undo/recovery remain separate acceptance gates. Classic stays available.

## 0.5.66 — Compact review presentation (private preview)

- Use one compact review layout for either a focused game or a single marked game; keep exact ID scopes isolated.
- Condense the batch overview from ten overlapping columns to seven task-driving columns, with complete cell text still available on hover and exact field details in the existing verified plan.
- Show concise ordered review instructions, hide unnecessary identity confirmation when all identities are confirmed, and reveal the field-by-field plan button only after a complete exact-field check.
- Prevent decorative click selection in read-only review rows. Preserve scrollbars, tooltips, original verification, approval, writer, history, undo, recovery, and Classic fallback.
- Real Playnite metadata import, undo, and recovery remain unverified release gates.

## 0.5.65 — Quick focused review navigation (private preview)

- Double-click a saved eligible game row to open the existing focused review directly, without marking it or creating a new import path; a game without a usable saved match still opens its familiar read-only details.
- Ignore double-clicks on Mark checkboxes, blank table space and headers so routine marking never opens a review unexpectedly.
- Preserve the full read-only game-details popup under the row context menu, and provide Ctrl+Enter as a keyboard route to the same focused review. Existing Ctrl+M marking and batch review remain distinct.
- Preserve exact GameId scoping, live identity and field preflight, explicit approval, automatic safe display-title cleanup, shared writer, journals, undo and Classic fallback unchanged.
- Tested by source regression guards only; Windows build, Playnite navigation and real metadata import/undo/recovery remain separate verification gates.

## 0.5.64 — Contextual review workflow consolidation (private preview)

- Show one context-appropriate **Apply** action for focused-game or marked-batch review; the existing native single/batch import paths, all preflight gates, and final confirmation remain unchanged.
- Present a compact one-game review with current/proposed display title, exact identity status, and next step rather than a ten-column horizontal-scrolling batch table; retain the full multi-game details and separate verified field-by-field plan.
- Make the native Design C action primary, keep Classic as a secondary fallback, disable redundant identity review when all selected games are already confirmed, and shorten contextual instructions.
- Correct live-check completion wording so it no longer insists Classic is the sole path. Never treat read-only field checks or cached suggestions as import authorization.
- New targeted source assertions verify review scope, focused/batch action separation, and unchanged writer boundaries. Real import, undo, and recovery remain deferred public-release gates.

## 0.5.63 — Automatic title cleanup and functional consolidation (private preview)

- Remove the last internal Classic title-cleanup checkbox and its state dependencies. Eligible approved imports always plan safe Playnite display-title cleanup, with no additional user option.
- Retain exact-title preview, explicit final approval, duplicate/edition and custom-title safety. Smart-inferred identities without manual confirmation continue to preserve their original titles.
- Refresh the legacy 48-item parity gate as a current preservation checklist, not an obsolete to-do list; clarify that native code paths are present but real import, undo, and recovery remain unverified.
- Preserve the existing single writer, recovery journals, Classic fallback, and guarded source/build workflow. No new metadata-writing path.

## 0.5.62 — Focused-game review (private preview)

- Review one selected saved IGDB candidate directly from the inspector or right-click menu, without first marking it or including other already-marked games.
- Reuse the exact existing native/Classic review, live-field preflight, approval, draft, journaled import and undo paths; reviewing does not authorize a write.
- Keep the multi-game marked-review action unchanged; correct its tooltip to acknowledge native Design C imports.
- Focused review is unavailable without a valid saved IGDB identity, and is blocked during active scans, field checks or imports.
- Do not mark deferred live import/undo/recovery acceptance as passed. Classic remains available.

## v0.5.61 — Safe workspace transitions and recovery navigation (private preview)

- Prevent opening Classic during *any* active Design C scan, single/batch field check, or native import. Show an actionable message rather than silently ignoring the request.
- Respect a canceled/blocked WPF window close before launching Classic, including selected-review handoff, so an active workspace cannot coexist with an unintended second matcher.
- Point recovery warnings to the native read-only recovery inspector under Advanced; retain Classic for legacy recovery and preserve all write/undo gates.
- No changes to matching, credentials, import planning, approved writer, journals, undo, ROM paths, or release identity.
- Real Playnite import, undo and recovery acceptance remains unverified and is not a prerequisite for this private UI safety patch; Classic cannot be retired yet.

## v0.5.60 — Design C interface copy and draft discoverability (private preview)

- Corrected obsolete "Classic-only" import descriptions: Design C has its own verified single-game and batch approval paths; Classic remains an explicit advanced fallback while runtime acceptance is pending.
- Changed the draft action to "Choose fields / custom text", explained that IGDB field checkboxes select catalog values rather than edit them, and moved optional custom title/description text boxes above the field list.
- Shortened the crowded marked-game review introduction without removing exact-identity, field verification, backup acknowledgment or explicit final approval requirements.
- The Playnite menu no longer calls the active Design C workspace "read-only". No import, undo, journal, credential, or media-write code changed.
- Runtime write/undo acceptance is **unverified at user request**; do not promote to public release or retire Classic on that basis.

# 0.5.59 — Build workflow continuity update (tooling only; installed extension unchanged)

- Bring the guarded preview builder into the source checkout as `Tools/Build-Preview.py` and optional `.cmd`; build, regression-test, package, checksum-check, archive lower-version previews, then directly open `.pext` on request (no Explorer/Documents popup).
- Preserve workflow instructions in `AGENTS.md`, `Docs/DEVELOPMENT_WORKFLOW.md`, and the full-source handoff exporter, rather than only an external ZIP or chat instructions.
- Add disposable preview-packaging regression fixtures and the pending Design C real Playnite import/undo/recovery acceptance procedure. Do not promote Classic retirement until actual host behavior is verified.

# 0.5.59 — Read-only field preview and draft-editor guidance (source candidate)

- Keep the proposed-field table explicitly read-only: pointer clicks do not select or highlight rows, while its scrollbars and tooltips remain available.
- Place the existing draft editor above the comparison, with a visible prerequisite and disabled-button tooltip until a fresh exact-ID field check completes.
- Preserve session-only draft validation, separate identity confirmation, journaled import, explicit final approval, History/undo, and Classic fallback unchanged.
- Windows build, Playnite UI behavior, real imports and undo require separate verification; do not promote this candidate based solely on source checks.

# 0.5.58 — Design C library triage and console platform coverage

- Exact console IGDB platform-ID aliases for common PS3, Nintendo, Sega and Xbox emulators; unknown/mixed platforms remain manual-review only.
- Filter by Playnite Source using the existing platform selector; source is display-only and cannot authorize an import.
- Show meaningful missing-field gaps or Series-only gaps; scan meaningful gaps first without excluding any eligible game.
- Retain the shared exact-ID importer, final approval, title cleanup, journals, undo and Classic fallback.

## 0.5.57 — Bulk triage in Design C

- Add filtered-view Mark shown / Unmark shown for eligible games; mark state is never import consent.
- Add highlighted batch Ignore / Restore via one atomic existing ignored-ID preference write, after explicit review and live game-state checks.
- Preserve cached matches, user-confirmed identities, journals and Playnite metadata; reject mixed/stale selections without partial changes.
- Keep the four commands and quick **Show ignored games** filter in a compact Bulk actions menu to avoid another permanent toolbar row.

## 0.5.56 — Design C parity and review-access bundle (preview)
- Native History supports search, applied/undone filters, and shared hide/restore visibility preferences; no journal or metadata is changed by visibility actions.
- Advanced exposes the existing full-library diagnostic CSV exporter, plus a keyboard/review shortcut reference.
- Right-click selected games for native IGDB field comparison, identity correction, draft editing, ignore/restore, History, and clipboard actions; all use existing guarded commands.
- Import, approval, journaled writer, title-cleanup, and undo logic unchanged; Classic retained for remaining legacy tasks.

## 0.5.55 — Native selected recent undo

- Design C History can reverse an explicitly selected contiguous newest-first prefix of applied imports.
- Itemized approval, backup acknowledgement, journal/recovery revalidation per operation and fail-fast partial-result reporting.
- Reuses the established undo writer; newest-only undo and Classic legacy fallback remain. No ROM files or executables changed.

## 0.5.54 - Native Ignore/Restore in Design C
- The focused game can be ignored/restored directly from the Design C inspector with confirmation.
- Reuses CatalogIgnored private ID store; saved match/identity retained; never edits Playnite games or ROM files.
- Clears stale marks, drafts and session-only strict evidence; preserves filters and shows relocated game.
- Adds offline native preference-state regression coverage and retains Classic fallback.

## 0.5.53 - Native History/Latest Undo
- Design C exposes the newest completed metadata import undo, with backup acknowledgement and fresh recovery-ledger recheck.
- The original journaled writer remains authoritative; legacy and older-history recovery remain in Classic.

# Changelog

## 0.5.19 — direct cached-refresh action (private preview)

- Add a visible Refresh required (N) button in the main toolbar.
- Refresh only cached strong matches requiring new IGDB evidence; other pending games
  and previously completed/ignored/user-confirmed games remain untouched.
- Reuse the existing cancellable read-only selective-refresh worker, with a
  confirmation before large batches; do not approve or apply metadata automatically.
- Add regression cases for exact refresh-required classification.

## 0.5.18 — incremental scan preview (private test candidate)

- Keep valid unchanged read-only IGDB scan results beyond seven days; only new games and
  records invalidated by title, platform, local release year, or missing-field changes require new lookups.
- Separate saved-result counts from pending IGDB lookups in the dashboard summary.
- Preserve explicit Tools > Rescan all behavior, which archives previous saved results.
- Cached identities never regain automatic metadata-write approval; live validation
  and user-reviewed decisions remain mandatory.
- Add regression tests for long-term reuse, new ROMs, changed title/platform/missing-count/year.

## Unreleased

- Replace game-specific matching overrides with shared title, platform, ordinal, edition and rival-evidence rules; preserve meaningful numbers and `+` markers.
- Expand discovery hints without allowing stripped prefixes or platform tags to establish identity automatically; add generalization and negative fixtures.
- Consolidate private and public histories into the existing public repository, retaining original commits and development records.
- Add Windows build/test/candidate-package automation, contribution guidance and issue forms; reconcile current release status and maintain the versioned design-decision history.

These source changes are not included in the existing beta package.

## 0.5.17-beta.1 — experimental public beta

- Expand manually reviewed identity-confirmation batch from 50 to 1000 games, retaining explicit whole-selection confirmation and live preflight before any writes.
- Allow all strict-ready candidates to be marked even when previously confirmed selections exist; no silent truncation to five.
- Present IGDB identity-preflight progress in 50-game groups. Grouping is display-only; per-game recovery journals remain unchanged.
- Add boundary and persistence tests for 51, 431, 831, 1000 and 1001 selected identities.
- Prepare release-source, security/privacy documentation and separate Playnite add-on manifest templates.

## 0.5.16 — private development build

- Prevent checkbox double-clicks from closing the Review matches window.
- Show live identity-preflight progress for manually reviewed batches.

## 0.5.15 — private development build

- Improve PSP paired-compilation and original/port matching distinctions.

The reviewed Git histories and historical development records are now retained in this repository. Historical entries describe their original checkpoints, not current release approval.

## Earlier development

The [complete development changelog](Docs/DevelopmentHistory/CHANGELOG.md) preserves the private-development entries.
