#!/usr/bin/env python3
"""Source invariants for native Design C cache-only IGDB refresh; no Playnite runtime certification."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
lookup=(root/'Source/WorkspaceCatalogLookup.cs').read_text(encoding='utf-8-sig')
policy=(root/'Source/WorkspaceRefreshPolicy.cs').read_text(encoding='utf-8-sig')
projects=(root/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
testsproject=(root/'Tests/NameRulesTests.csproj').read_text(encoding='utf-8-sig')
runner=(root/'Tests/NameRulesTests.cs').read_text(encoding='utf-8-sig')
worker=(root/'Source/AutomaticScanOperation.cs').read_text(encoding='utf-8-sig')
checks={
  'standalone refresh retired': 'StartSavedRefresh' not in ui and 'Refresh this IGDB match' not in ui,
  'named scope includes saved eligible identities': ').ToList() : AutomaticScope(expectedScope);' in ui and 'x.CanAutoScan && x.MissingMask!=0' in ui,
  'scope bounded and cannot widen': 'rows.Count>WorkspaceReviewHandoff.MaximumSelectedGames' in ui and 'expectedIds.SetEquals(rows.Select(x=>x.GameId))' in ui,
  'pending and saved handled by same worker': 'cache.Load();' in worker and 'WorkspaceCatalogLookup(path).Run(ready.Select(x=>x.Input)' in worker,
  'protected refresh requires replan policy': 'item.Input,choice,stored,item.HasDraft,now,history)' in worker and 'WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,stored,hasDraft,DateTime.UtcNow,history)' in lookup,
  'normal workflow explicit authorization': 'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true' in ui and 'AutomaticScanOperation.Authorize(scope,true,backup.IsChecked==true)' in ui,
 'secrets read through shared DPAPI store': 'new CatalogCredentialStore(dataPath).Load()' in ui,
 'missing credentials open settings only': 'ShowIgdbSettings();return;' in ui,
  'validate cache before lookup': worker.index('cache.Load();') < worker.index('new WorkspaceCatalogLookup(path).Run(ready.Select(x=>x.Input)'),
  'validate live title': 'String.Equals(row.Title,live.Name,StringComparison.Ordinal)' in ui and 'WorkspaceIdentityRules.ExactConflict(input,id,item.Saved.Candidate,exact)' in worker,
 'validate live platform': 'String.Equals(live.Platform, before.Platform, StringComparison.Ordinal)' in ui,
 'validate missing fields': 'live.MissingMask != before.MissingMask' in ui,
  'validate current cached record': 'WorkspaceIdentityRules.SameSaved(saved,row.CachedCatalogId,row.CachedCatalogName,live)' in ui and 'cache.RecoverConfirmedIdentity(input,item.RecoveryPrior,item.ExpectedConfirmation,' in worker,
 'same resolver/cache backend reused': 'new WorkspaceCatalogLookup(dataPath).Run(inputs,' in ui and 'CatalogSmartResolver.ResolveWithExactFallback(input,found,client,token,pool)' in lookup,
 'scan/refresh serialized': 'if (scanning || table == null) return;' in ui and 'scanOperation.Start();' in ui,
 'cancel token passed to same network worker': 'scanOperation.Start();' in ui and 'credentials.ClientId, credentials.ClientSecret, token,' in ui,
 'progress bound to dispatched UI': 'window.Dispatcher.BeginInvoke(new Action(() =>' in ui,
  'lookup and preflight share the verified cache': 'cache=persistence.Cache;' in worker and 'sharedCache:cache' in worker and 'cache.Load();' in worker,
  'changed identity cannot silently override protected decision': 'WorkspaceRefreshPolicy.ReplacedIdentity(item.Saved,saved)' in worker and 'WorkspaceRefreshPolicy.PreserveChoice(' in worker and 'result.ForIdentityReview(item.Input' in worker,
 'reloaded library uses cache': 'SafeReload();' in ui and 'scanCache.TryGet(input, now, out cached)' in ui,
 'errors and cancellations surfaced': 'result.Error' in ui and 'result.Canceled' in ui and 'Scan canceled' in ui,
  'explicit separate approval': 'No metadata is written without separate itemized approval.' in ui and 'identity not newly confirmed' in ui.lower(),
 'score not probability': 'ranking score ' in ui and '(not a probability)' in ui,
 'saved evidence bounded': 'evidence.Length > 380' in ui and 'evidence.Substring(0, 380)' in ui,
 'saved IGDB ID displayed': 'IGDB ID " + row.CachedCatalogId' in ui,
 'saved lookup UTC date displayed': 'row.CachedScannedUtc' in ui,
 'cannot refresh completed or ignored': 'row.FromSaved && row.CanMark' in ui,
 'bulk-mark updates refresh controls': ui.count('UpdateSelectionSummary(); UpdateScanControls();}') >= 2 and 'CanAddMarks(markedIds.Count, additions)' in ui and 'CanAddMarks(markedIds.Count, shown.Count)' in ui,
  'scope count is shared with authorization': 'int selectedCount=ScanCount(WorkspaceScanScope.SelectedGames);' in ui and ').ToList() : AutomaticScope(expectedScope);' in ui,
 'clear marks updates refresh controls': 'markedIds.Clear();\n            UpdateSelectionSummary(); UpdateScanControls();' in ui,
 'no live fetch on inspector change': 'private void UpdateInspector()' in ui and 'new IgdbReadOnly(' not in ui,
 'no metadata writer in UI': all(x not in ui for x in ('Database.Games.Update(', '.SaveBatch(', 'RunBatch(', '.Commit(', 'File.WriteAllBytes(')),
 'no metadata writer in lookup': all(x not in lookup for x in ('Database.Games.Update(', '.Prepare(', '.Commit(', '.MarkUndone(', 'new MetadataJournal(', 'RunBatch(', '.ArchiveAndClear(')),
 'policy rejects invalid IGDB ids': 'before > 0' in policy and 'after == before' in policy,
 'policy exact title equality': 'StringComparison.Ordinal' in policy,
 'obsolete 25-item selection helper retired': 'ChooseMarked(' not in policy and 'WorkspaceScanSelection.ForScope(' in ui,
 'test project includes new policy and tests': 'WorkspaceRefreshPolicyTests.cs' in testsproject and 'WorkspaceRefreshPolicy.cs' in testsproject,
 'plugin project includes new policy': 'Source/WorkspaceRefreshPolicy.cs' in projects,
 'offline policy tests wired': 'WorkspaceRefreshPolicyTests.Run();' in runner,
 'scope still exact after refresh': 'WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)' in ui,
 'refresh continues in workspace': 'new CatalogWindow' not in ui and 'SafeReload();' in ui,
}
failed=[k for k,v in checks.items() if not v]
for f in failed:print('FAIL:',f)
if failed:raise SystemExit(1)
print('PASS:',len(checks),'native read-only refresh/identity-change source checks; Windows and Playnite unverified')
