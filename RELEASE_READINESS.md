# Release readiness

**Public development source v0.5.119 · December 6, 2026.** The [tagged v0.5.115 preview](https://github.com/HyunCafe/SmartMetadataMatcher-Public/releases/tag/v0.5.115-preview.1) remains available. Build the current source with the [Windows candidate workflow](.github/workflows/windows-ci.yml).

| Evidence | Status |
| --- | --- |
| v0.5.119 development package | Windows build, offline C# tests and package checks passed in the maintainer’s environment. The package loaded in disposable Playnite 10.63. |
| Mixed-batch rehearsal | The reopened database and History preserved a manual override, a field exclusion and an untouched control. |
| Public build | See the [Windows CI result for the commit you use](https://github.com/HyunCafe/SmartMetadataMatcher-Public/actions/workflows/windows-ci.yml). |
| Historical v0.5.115 native Playnite 10 selected-scope automatic scan | 20 selected, 20 processed; one recorded import, 11 no changes, seven catalog limits, one incomplete |
| Native identity confirmation | Earlier v0.5.113 run saved ten identities; no additional fields proposed |
| Native review-first click-through, cancellation and supported undo on the current candidate | Pending |
| Large-batch interruption recovery | Pending; release blocker |
| Controlled matching accuracy benchmark and full host-path performance verification | Pending |
| Playnite 11 compatibility and add-on listing | Unverified; submission manifests are drafts |

## Before distributing a new beta

1. Freeze the intended version and clean public source commit. Run the Windows candidate build and verify exact package bytes and dependency provenance.
2. Validate the same package in a disposable Playnite 10 profile with paired library and extension-data backup. Verify installation/update, exact scope, review-first, imports, cancellation and supported undo.
3. Complete controlled interrupted-write recovery with deliberate failure cases in the disposable profile. Fix any defect and repeat the affected gates on the new candidate.
4. Publish only the tested artifact and its checksums with accurate limitations. Preserve existing tags and release assets. See [release gates](Docs/RELEASE_GATE.md) and [runtime acceptance](Docs/DESIGN_C_RUNTIME_ACCEPTANCE.md).

The [Windows CI workflow](.github/workflows/windows-ci.yml) provides reproducible candidate evidence, not automatic release approval. CI artifacts are experimental and expire. Historical readiness documents describe earlier versions.
