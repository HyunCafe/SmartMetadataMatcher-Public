# Matching evaluation plan

No controlled accuracy benchmark against Playnite's official provider has been completed. Synthetic fixtures check specific rules; they do not estimate real-library accuracy.

## v0.5.79 scan performance

The cache benchmark used both packaged DLLs, 2,000 existing results, and 200 new results added in groups of ten. The measurements include checkpoint writes and final compaction. They exclude creation of the starting snapshot.

| Checkpoint workload | v0.5.77 | v0.5.79 |
| --- | ---: | ---: |
| Full snapshot replacements | 20 | 1 |
| Cache payload written | 39,993,200 bytes | 2,280,753 bytes |
| Median elapsed time, three runs | 404 ms | 119 ms |
| Median managed allocation | 218.4 MB | 12.5 MB |

The v0.5.77 reader opened the v0.5.79 compacted v1 cache and retrieved both an original record and one acquired in the new scan.

The live lookup comparison used the same 26 public-title examples across PC and nine console and handheld platforms, including ports, sequel and edition near-misses, a mixed platform label, and a filename-style title. Both builds returned the intended candidate for all 21 primary identity cases and produced 19 correct strict results with zero false strict results. The tagged Yoshi's Island case changed from unmatched to the intended candidate in review. Timing fell from 31.61 to 15.37 seconds and measured allocation from 13.1 to 9.0 MB. The overall request count stayed at 48. IGDB lookups went from 46 to 47 and OAuth requests from two to one. This was a single live comparison and provider latency can vary.

In disposable Playnite, the same twelve-game scan took 18.09 seconds in v0.5.77 and 9.49 seconds in v0.5.79, measured from invoking Scan to publication of the full cache. The new version published a ten-record chunk before the final snapshot. All twelve records were reusable after reload, and the database and journals matched their starting snapshots after normal exit.

## v0.5.77 matching regression and performance

The v0.5.76 package marked `Midnight Conversion` versus `Midnight Con` and `The Arctic Inversion` versus `The Arctic In` as exact during discovery. The v0.5.77 package sends both to review without exact evidence. The offline tests also preserve the real standalone `Version` convention and reject mixed-platform aliases.

Both package DLLs ran the same synthetic matcher benchmark on Windows. Each measured round made 60 calls over 120 candidate records with three aliases per candidate. After warm-up, the median of four rounds went from 784 ms to 126 ms. Gen 0 collections per round fell from 115 to 14. This benchmark covers in-process candidate comparison. End-to-end scan time also depends on IGDB requests and local checkpoints.

The packaged resolver passed six read-only live IGDB examples. Celeste matched on Microsoft Windows, EarthBound on the expanded SNES label, and GoldenEye 007 on Nintendo 64. Hades returned the intended candidate for review. A combined Windows/Linux label stayed in review and an invented Hades installment stayed unmatched. Treat this as targeted coverage of those inputs, with representative accuracy still open.

In disposable Playnite, scanning only the marked Portal record saved its local 2007 release year and exact IGDB ID. The workspace reloaded with four pending games and kept the dated result out of the queue. After normal exit, the cache persisted and the library and journals matched their pre-scan snapshots.

## Dataset and procedure

1. Assemble permission-safe cases spanning PC and emulator platforms, clean and messy titles, numeral variants, aliases, editions, ports, bundles, short names and unknown platforms. Keep some cases held out from rule development.
2. Have each expected identity independently checked against catalog/platform/release evidence. Record disputed cases as unresolved instead of assigning convenient ground truth.
3. Freeze source commit, settings, catalog observation date, input fields and expected IDs. Avoid private library exports; publish only an explicitly reviewed minimal dataset.
4. Run read-only matching. Record selected IGDB ID, automatic eligibility, review/unmatched status and error class. Do not apply metadata during evaluation.
5. For a Playnite comparison, use the same cases and input information, record the provider/version/settings, and distinguish different automation policies. Do not assume deferred cases are incorrect matches.

## Report

- Automatic-match precision: correct automatically eligible matches / adjudicated automatically eligible matches.
- Automation coverage: automatically eligible cases / all evaluated cases.
- Review and unmatched rates, unresolved ground-truth count and sample sizes.
- Wrong identity, platform, sequel and edition counts; show failure examples as well as successes.
- Results by platform and naming category, with held-out results separated from development fixtures.

A conservative matcher can improve precision while reducing coverage. Report both; no single score establishes universal superiority. Synthetic assertion counts, UI history counts and completed imports are not substitutes for adjudicated matching outcomes.
