#!/usr/bin/env python3
"""v0.5.45 read-only regression: shared import coordinator owns write boundary."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
contract=(root/'Source/WorkspaceReviewContract.cs').read_text(encoding='utf-8-sig')
coordinator=(root/'Source/WorkspaceImportCoordinator.cs').read_text(encoding='utf-8-sig')
tests=(root/'Tests/WorkspaceBatchReviewTests.cs').read_text(encoding='utf-8-sig')
ui=read_workspace(root)
single=(root/'Source/WorkspaceNativeSingleImport.cs').read_text(encoding='utf-8-sig')
automatic=(root/'Source/AutomaticScanOperation.cs').read_text(encoding='utf-8-sig')
checks={
 'bounded one-time automation': 'new WorkspaceReviewHandoff(selected.Select(x=>x.Input.Id))' in automatic and
   'if (!accepted || !backupAcknowledged)' in automatic and 'if (Interlocked.Exchange(ref started,1)!=0)' in automatic,
 'named scope and separate backup gate': 'scope.Select(x=>x.Input.Name+' in ui and
   'if (dialog.ShowDialog()!=true || backup.IsChecked!=true) return;' in ui,
 'automatic path uses shared missing-only commit': 'WorkspaceNativeSingleImport.ExecuteCore(' in automatic and
   'token,strict,client,exact,false,persistence)' in automatic and 'new WorkspaceImportCoordinator' not in automatic,
 'draft and identity conflicts stay in review': 'if (item.HasDraft ||' in automatic and
   'choice!=null && !WorkspaceRefreshPolicy.CanRecoverConfirmation(' in automatic and
   'if (conflict!=null || factsChanged)' in automatic and 'ForProtectedReview(result,input,conflict)' in automatic,
 'commit respects later manual decisions': 'if (strict && !decisions.Has(input.Id)) return;' in single and
   'if (!decisions.TryMatch(input.Id, input.Name, input.Platform,' in single,

 'contract per-game snapshot': 'internal void EnsureOneCurrent(Guid gameId, CatalogInput current, long igdbId,' in contract,
 'field-mask guard': 'current.MissingMask != expected.MissingMask' in contract,
 'release-year guard': 'current.LocalReleaseYear != expected.LocalReleaseYear' in contract,
 'exact IGDB ID guard': 'igdbId != expected.IgdbId' in contract,
 'approved title guard': 'expected.PlannedTitle' in contract,
 'draft guard': 'WorkspaceBatchLivePreflight.SameDraft(expected.Draft, draft)' in contract,
 'mandatory approved scope': 'if (reviewed == null) throw' in coordinator,
 'coordinator checks live database': 'var liveGame = api.Database.Games[gameId];' in coordinator,
 'coordinator requires live snapshot': 'if (liveSnapshot == null)' in coordinator,
 'coordinator calls frozen review': 'reviewed.EnsureOneCurrent(gameId,' in coordinator,
 'coordinator delegates to existing writer': 'return CatalogEnrichmentWriter.ApplyOne(api, journal, gameId,' in coordinator,
 'only one writer invocation': coordinator.count('CatalogEnrichmentWriter.ApplyOne(')==1,
 'commit validation precedes writer': coordinator.index('reviewed.EnsureOneCurrent(gameId,') <
   coordinator.index('return CatalogEnrichmentWriter.ApplyOne('),
 'existing C# draft regression': 'changed opt-in draft blocked at write boundary' in tests,
 'existing C# identity regression': 'unreviewed game cannot be written through native contract' in tests,
 'existing C# snapshot regression': 'changed Playnite metadata gaps blocked at write boundary' in tests,
 'single commit dispatches to Playnite': 'dispatcher.Invoke(' in single,
 'batch and single receive the real workspace dispatcher': ui.count('reviewOwner.Dispatcher,') >= 2,
}
for label,yes in checks.items():
 if not yes:raise AssertionError('FAIL v0.5.45: '+label)
for forbidden in ('Database.Games.Update(', 'journal.Commit(', 'journal.Prepare(',
                  'MediaStaging.Begin(', 'File.WriteAllBytes('):
 if forbidden in coordinator or forbidden in automatic:raise AssertionError('FAIL independent writer: '+forbidden)
print('PASS:',len(checks),'shared importer write-boundary invariants')
