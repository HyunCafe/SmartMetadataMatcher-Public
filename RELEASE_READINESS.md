# Release readiness

**v0.5.125 · Development source · December 12, 2026**

The [tagged v0.5.115 preview](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1) is still the latest packaged release. [Build the current candidate](README.md#get-the-current-build) for isolated testing. Public builds have their own package hash and commit in `build-evidence.json`.

## Evidence for v0.5.125

| Check | Observation |
| --- | --- |
| Build and offline tests | The Windows Release build, 52 source regression scripts and the offline C# suite passed locally. The public source produced the same DLL as the tested development build. [Windows CI](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml) records each public run. |
| Playnite Desktop 10.63 | Loaded the extracted extension in disposable profiles. Verified the Extensions command, right-click selection, local overview, setup and keyboard cancellation. |
| Connection and selection | WPF tests with simulated replies preserved encrypted settings on failure or cancellation. The filtered batch picker selected 1,000 and 30 distinct games without importing. |
| Import and cancellation | With simulated catalog replies, four of seven games updated, two required review and one had no match. Canceling a two-game reviewed import before or during the operation committed zero or one game respectively. |
| History | In Desktop, undo restored the latest of two synthetic imports. The earlier update and both saved matches survived reopening the database. |
| Large-batch interruption recovery | An interrupted test record blocked automatic writes and undo. A simulated intervening edit survived. Recovery from a real interruption during a Desktop write remains unverified. |

The [case study](Docs/AI_ENGINEERING_CASE_STUDY.md) explains the examples and their limits. Historical tests and selected fixtures cannot estimate accuracy across other libraries.

## Before distributing a new package

1. Verify the intended public commit, Windows build evidence, dependencies, package contents and SHA-256 checksum.
2. Install and upgrade that exact package in a disposable Playnite 10 profile with a restorable library and extension-data backup. Check a live IGDB connection, automatic and reviewed imports, cancellation and supported undo operations. Verify that a later manual edit blocks a conflicting undo.
3. Interrupt writes and artwork staging in the disposable profile. Verify recovery after restart and restore the paired backup. This is a release blocker.
4. Check the manifests, support policy and download links against the [release gates](Docs/RELEASE_GATE.md). Preserve older releases. See the [Desktop acceptance plan](Docs/DESIGN_C_RUNTIME_ACCEPTANCE.md).

Playnite 11 compatibility, independent matching accuracy and full-library performance remain open. The add-on listing and installer manifests are drafts.
