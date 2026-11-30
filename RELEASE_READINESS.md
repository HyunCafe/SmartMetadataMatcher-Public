# Release readiness

**November 30, 2026 — public development source v0.5.115.** The application source and tests are the audited export of the latest development checkpoint; public build/documentation adaptations are separate. The downloadable [v0.5.17-beta.1](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.17-beta.1) remains available. The [v0.5.115 experimental pre-release](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1) is now published with outstanding runtime limitations.

| Evidence | Status |
| --- | --- |
| v0.5.115 development candidate Windows Release build, offline C# tests, 52 source scripts and package integrity | Passed in maintainer's Windows environment; [public Windows CI also passed](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/runs/46514903692) on commit `d8369e2` |
| Native Playnite 10 selected-scope automatic scan | 20 selected, 20 processed; one recorded import, 11 no changes, seven catalog limits, one incomplete |
| Native identity confirmation | Earlier v0.5.113 run saved ten identities; no additional fields proposed |
| Review-first batch writes, cancellation and supported undo on the current candidate | Pending |
| Large-batch interruption recovery | Pending; release blocker |
| Controlled matching accuracy benchmark and full host-path performance verification | Pending |
| Playnite 11 compatibility and add-on listing | Unverified; submission manifests are drafts |

## Before distributing a new beta

1. Freeze the intended version and clean public source commit. Run the Windows candidate build and verify exact package bytes and dependency provenance.
2. Validate the same package in a disposable Playnite 10 profile with paired library and extension-data backup. Verify installation/update, exact scope, review-first, imports, cancellation and supported undo.
3. Complete controlled interrupted-write recovery with deliberate failure cases in the disposable profile. Fix any defect and repeat the affected gates on the new candidate.
4. Publish only the tested artifact and its checksums with accurate limitations. Preserve existing tags and release assets. See [release gates](Docs/RELEASE_GATE.md) and [runtime acceptance](Docs/DESIGN_C_RUNTIME_ACCEPTANCE.md).

The [Windows CI workflow](.github/workflows/windows-ci.yml) provides reproducible candidate evidence, not automatic release approval. CI artifacts are experimental and expire. Historical readiness documents describe earlier versions.
