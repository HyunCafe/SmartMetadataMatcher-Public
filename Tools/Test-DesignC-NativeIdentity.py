#!/usr/bin/env python3
"""Native identity review structural invariants; not Windows/runtime certification."""
from pathlib import Path
from workspace_source import read_workspace
p=Path(__file__).resolve().parent.parent
ui=read_workspace(p)
service=(p/'Source/WorkspaceIdentityReview.cs').read_text(encoding='utf-8-sig')
tests=(p/'Tests/WorkspaceIdentityReviewTests.cs').read_text(encoding='utf-8-sig')
proj=(p/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
testproj=(p/'Tests/NameRulesTests.csproj').read_text(encoding='utf-8-sig')
runner=(p/'Tests/NameRulesTests.cs').read_text(encoding='utf-8-sig')
checks={
 'manual title search explicit': 'ActionButton("Search IGDB"' in ui and 'service.Search(term' in ui,
 'manual exact ID permitted': 'ActionButton("Check exact ID"' in ui and 'Int64.TryParse(idField.Text.Trim()' in ui,
 'alternative explicit selection': 'Check selected match' in ui and 'results.SelectedItem as IdentityChoiceRow' in ui,
 'exact IGDB ID verified before stage': 'service.FetchExact(igdbId' in ui and 'service.StageChoice(readCurrent(),' in ui,
 'manual changes require explicit confirmation after exact check': 'checkedChoice=final;' in ui and '"Confirm match"' in ui,
 'identity confirmation explicit': 'ActionButton("Confirm saved identity"' in ui and 'StartConfirmIdentity' in ui,
 'confirmation re-fetches exact record': 'new WorkspaceIdentityReview(dataPath).FetchExact(igdbId' in ui,
 'confirmation checks exact fetched ID, title and platform': 'WorkspaceIdentityRules.ExactConflict(before,igdbId,selected.CachedCatalogName,fetched)' in ui and 'WorkspaceIdentityRules.MatchesExact(live,id,expectedTitle,exact)' in service and '!String.Equals(exact.Name,title,StringComparison.Ordinal)' in service and '!CatalogCore.CoversPlatforms(exact.PlatformIds,platforms)' in service,
 'confirmation requires affirmative': '"Confirm IGDB identity", MessageBoxButton.YesNo' in ui,
 'confirmation is not import approval': 'No Playnite metadata changed or import authorized' in ui,
 'forget is opt-in': 'ActionButton("Forget confirmation"' in ui and '"Forget IGDB identity", MessageBoxButton.YesNo' in ui,
 'forget hidden unless confirmed': 'row.IdentityConfirmed ?' in ui,
 'live game state rechecked': 'private CatalogInput CurrentIdentityInput' in ui and 'live.MissingMask != before.MissingMask' in ui and 'live.LocalReleaseYear != before.LocalReleaseYear' in ui,
 'old mark cleared on correction': 'markedIds.Remove(selected.GameId)' in ui,
 'cache validation before mutation': 'cache.Load(); // Fail closed' in service and 'cache.TryGet(live, DateTime.UtcNow' in service,
 'cache exact title and ID': 'String.Equals(saved.CatalogId, id, StringComparison.Ordinal)' in service and 'String.Equals(saved.Candidate, title, StringComparison.Ordinal)' in service,
 'manual record only Review': 'Status = "Review", Score = ""' in service,
 'old confirmation invalidated': 'confirmations.Forget(live.Id);' in service,
 'cache stage uses existing atomic store': 'cache.SaveBatch(new [] {record}, DateTime.UtcNow)' in service,
 'persistent confirmation only direct explicit action': 'confirmations.Confirm(live.Id, live.Name, live.Platform, exact.Id' in service,
 'deduplicated bounded search': '.GroupBy(g=>g.Id)' in service and '.ThenBy(x=>x.Game.Id).ToList()' in service and 'ranked.Take(25)' in ui,
 'same IGDB library': 'new IgdbReadOnly(clientId, clientSecret)' in service,
 'same exact-ID implementation': 'client.FetchById(id, token)' in service,
 'no Playnite database writes in service': all(x not in service for x in ('Database.Games.Update(', 'RunBatch(', '.MarkUndone(', 'new MetadataJournal(', 'new EnrichmentJournal(')),
 'no network or file mutation in UI': all(x not in ui for x in ('new IgdbReadOnly(', 'Database.Games.Update(', '.SaveBatch(', 'File.WriteAllBytes(', '.Commit(')),
 'new service in plugin compile list': 'Source/WorkspaceIdentityReview.cs' in proj,
 'new service and tests in unit project': 'WorkspaceIdentityReview.cs' in testproj and 'WorkspaceIdentityReviewTests.cs' in testproj,
 'offline runner invokes tests': 'WorkspaceIdentityReviewTests.Run();' in runner,
 'offline tests include staged cache and confirmed store': 'service.StageChoice(input' in tests and 'confirmations.TryMatch(' in tests,
 'one native exact review path': 'new CatalogWindow' not in ui and 'CheckMarkedLiveFields(' in ui,
 'existing native scans preserved': 'new WorkspaceCatalogLookup(dataPath).Run(inputs,' in ui,
  'native automatic protected renewal retained': 'StartSavedRefresh' not in ui and 'cache.RecoverConfirmedIdentity(input,item.RecoveryPrior,item.ExpectedConfirmation,' in (p/'Source/AutomaticScanOperation.cs').read_text(encoding='utf-8-sig'),
 'no second matcher': 'CatalogSmartResolver.ResolveWithExactFallback' not in service,
}
failed=[k for k,v in checks.items() if not v]
for f in failed:print('FAIL:',f)
if failed:raise SystemExit(1)
print('PASS:',len(checks),'native IGDB identity-review and correction source checks; Windows and Playnite unverified')
