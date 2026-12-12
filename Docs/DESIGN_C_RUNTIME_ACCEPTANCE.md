# Playnite Desktop acceptance checks

Use a disposable Playnite 10 profile and a paired, restorable library and extension-data backup for acceptance, especially fault tests. Identify the exact package SHA-256 and source commit. Do not confuse build success with runtime acceptance.

| Scenario | Required observation |
| --- | --- |
| Installation/update | Opens in Playnite; previous settings and supported history remain readable |
| First use | Extensions opens the workspace directly. Check missing-field counts with no implicit selection. Right-click preserves selected games. Cancel setup without saving or starting a scan. |
| Connection | Use dedicated test credentials. Invalid, canceled and repeated submissions preserve existing settings. Only a successful check can save a replacement. |
| Large library | Filter 1,038 entries to 1,030 eligible games. Select 1,000 and then 30 in displayed order. Verify no overlap or write. |
| Selected versus all-shown scan | Exact named game IDs and counts; empty selections never expand to full view; filters and keyboard selection behave predictably |
| Identity conflicts | Check a Windows Steam game with a contradicting product ID and a verified control. Verify that a stale automatic choice cannot authorize the conflicting game. |
| Automatic scan | Verified missing-only writes; existing values, names, ROMs and launch actions retained; catalog limits, reviews and incomplete checks distinct |
| Review first | No metadata writes before approval; compare fields across multiple games; exact current proposals and selected IDs shown |
| Identity discovery | Rank compatible candidates; distinguish leads from verified decisions; recheck chosen exact records; preserve pending selections |
| Approval and stale data | Approve only selected verified proposals; changed live data blocks affected write; unaffected choices remain available |
| History and undo | Record precise before/after values and media operations; conditional undo restores only safe changes; current unrelated edits retained |
| Cancellation | Stop at a safe boundary; completed operations remain consistent; no unauthorized writes |
| Interrupted writes | Inject failure during prepare, media staging and commit in disposable data; restart, inspect journal and recovery status; no duplicate or speculative cleanup |

## Recorded observations

For v0.5.125, see [the evidence by test environment](../RELEASE_READINESS.md). Use the exact package when testing installation and live imports.

An earlier v0.5.115 build ran a selected scan of 20 games. History recorded one import; selected imported metadata and cover were visible in Playnite. The exact platform-specific artwork remains questionable. Earlier v0.5.113 batch confirmation saved ten identities without metadata proposals. These observations do not establish full batch import, cancellation, undo or recovery acceptance for a newly built public candidate. See [release readiness](../RELEASE_READINESS.md).
