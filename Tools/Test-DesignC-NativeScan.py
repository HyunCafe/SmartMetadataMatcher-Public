#!/usr/bin/env python3
"""Static integration gate: native Design C scanning must never import metadata."""
from pathlib import Path
from workspace_source import read_workspace
r=Path(__file__).resolve().parent.parent
ui=read_workspace(r)
lookup=(r/'Source/WorkspaceCatalogLookup.cs').read_text(encoding='utf-8-sig')
selection=(r/'Source/WorkspaceScanSelection.cs').read_text(encoding='utf-8-sig')
resolver=(r/'Source/CatalogSmartResolver.cs').read_text(encoding='utf-8-sig')
proj=(r/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
tproj=(r/'Tests/NameRulesTests.csproj').read_text(encoding='utf-8-sig')
runner=(r/'Tests/NameRulesTests.cs').read_text(encoding='utf-8-sig')
tests=(r/'Tests/WorkspaceScanSelectionTests.cs').read_text(encoding='utf-8-sig')
checks=0
def check(ok,detail):
 global checks
 checks+=1
 if not ok:raise AssertionError('FAIL: '+detail)
for marker in ('ShowIgdbSettings()', 'new CatalogCredentialStore(dataPath).Save(clientId.Text, clientSecret.Password)',
  'new CatalogCredentialStore(dataPath).Load()',
  'ShowConnectionDialog(WorkspaceCatalogLookup.TestConnection);', 'result=check(id,secret,token);',
  'scanOperation.Cancel()', 'if (scanning) return;',
  'selected.Any(id=>!pending.Contains(id))',
  'live.MissingCount <= 0 || live.MissingMask != prior.MissingMask',
  'Task.Run(() => {', 'new WorkspaceCatalogLookup(dataPath).Run(inputs,',
  'SafeReload();', 'UpdateScanControls();',
  'bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;',
  'WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)'):
 check(marker in ui,'Design C UI retains '+marker)
setup=ui.split("private void ShowConnectionDialog(",1)[1].split("private List<Guid> ScopedIds(",1)[0]
check('dialog.Closed+=(sender,args)=>testToken.Cancel()' in setup and
      'if (!dialog.IsVisible || token.IsCancellationRequested) return;' in setup and
      setup.index('result=check(id,secret,token)') < setup.index('if (id!=clientId.Text.Trim() || secret!=clientSecret.Password.Trim()) return;') <
      setup.index('if (!result.Connected || testOnly) return;') < setup.index('.Save(clientId.Text, clientSecret.Password)'),
      "only save matching credentials after a successful check in an open dialog")
check(all(x not in setup for x in ('StartAutomaticScan(', 'StartDirectScan(', 'StartSelectedWorkflow(', 'Database.Games.')),
      "connection setup cannot implicitly start a scan or change a game")
check('ShowWorkspaceRecoveryStatus();return;' in ui and 'if (needsSetup) {ShowIgdbSettings();return;}' in ui and
      'noticeAction=ActionButton("Connect IGDB"' in ui and 'private static Expander BackupHelp()' in ui,
      "setup, recovery and backup help are directly accessible")
for banned in ('new IgdbReadOnly(', '.SaveBatch(', 'Database.Games.Update(',
               '.Commit(', 'File.WriteAllText(', 'File.WriteAllBytes(', 'RunBatch('):
 check(banned not in ui,'UI must not become second importer: '+banned)
for marker in ('sharedCache ?? new CatalogScanCache(dataPath)', 'cache.Load();', 'new CatalogScanCheckpoint(cache)',
 'CatalogCore.QueryVariants(input.Name, input.Platform)',
 'CatalogSmartResolver.ResolveWithExactFallback(input,found,client,token,pool)',
 'client.SearchVariants(queries.Select(q=>q.Text),token)',
 'LocalReleaseYear = input.LocalReleaseYear',
 'checkpoints.Add(record, DateTime.UtcNow)',
 'checkpoints.Flush(DateTime.UtcNow,sharedCache==null)',
 'catch (OperationCanceledException) { outcome.Canceled = true; }',
 'new IgdbReadOnly(clientId, clientSecret)',
 'client.TestConnection(token)'):
 check(marker in lookup,'shared lookup '+marker)
for banned in ('Database.Games.Update(', 'new MetadataJournal(', '.Prepare(', '.Commit(', '.MarkUndone(',
               'RunBatch(', 'CatalogCredentialStore', 'File.WriteAllText(', '.ArchiveAndClear('):
 check(banned not in lookup,'lookup does not write Playnite/credentials: '+banned)
check('internal static CatalogMatch ResolveWithExactFallback(' in resolver,
      'shared identity resolver entry point retained')
check('WorkspaceReviewHandoff.MaximumSelectedGames' in ui and 'BatchLimit' not in selection, 'single explicit operation cap')
check('case WorkspaceScanScope.MarkedGames: selected=marked; break;' in selection, 'marked-only scope')
check('eligible.Where(id=>id!=Guid.Empty && allowed.Contains(id)).Distinct().ToList()' in selection,'deduplicate queue')
check('WorkspaceScanSelectionTests.Run();' in runner,'offline test invoked')
check('WorkspaceScanSelectionTests.cs' in tproj,'offline test compiled')
check('WorkspaceScanSelection.cs' in tproj,'pure selection linked to tests')
check('Source/WorkspaceScanSelection.cs' in proj,'selection in plugin')
check('Source/WorkspaceCatalogLookup.cs' in proj,'native lookup in plugin')
check('18 Design C native scan-selection policy checks' in tests,'selection cases present')
print('PASS:',checks,'native Design C settings and scan source safeguards; Windows build still required')
