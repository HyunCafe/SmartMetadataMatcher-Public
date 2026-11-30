#!/usr/bin/env python3
"""Read-only source guards for v0.5.51 ephemeral strict evidence; not runtime proof."""
from pathlib import Path
from workspace_source import read_workspace
state=(Path(__file__).resolve().parent.parent / "Source/WorkspaceReviewState.cs").read_text(encoding="utf-8-sig")
import re
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
plan=(root/'Source/WorkspaceBatchReview.cs').read_text(encoding='utf-8-sig')
service=(root/'Source/WorkspaceFreshStrictLookup.cs').read_text(encoding='utf-8-sig')
provider=(root/'Source/IgdbReadOnly.cs').read_text(encoding='utf-8-sig')
cache=(root/'Source/CatalogScanCache.cs').read_text(encoding='utf-8-sig')
checks={
 'session-only evidence dictionary':'private readonly Dictionary<Guid, FreshStrictEvidence> strict' in state,
 'exact game identity':all(k in state for k in ('Snapshot.Id == current.Id','Snapshot.Id != Guid.Empty','Snapshot.MissingMask == current.MissingMask','Snapshot.LocalReleaseYear == current.LocalReleaseYear')),
 'exact original name/platform':all(k in state for k in ('String.Equals(Snapshot.Name, current.Name, StringComparison.Ordinal)','String.Equals(Snapshot.Platform, current.Platform, StringComparison.Ordinal)')),
 'exact catalog title/id':all(k in state for k in ('value == IgdbId','String.Equals(CatalogTitle, title, StringComparison.Ordinal)')),
 'cache version invalidation':'String.Equals(CacheTimestamp, timestamp, StringComparison.Ordinal)' in state,
 'saved result required':'row.FromSaved &&' in ui and 'reviewState.IsFresh(input, row.CachedCatalogId' in ui,
 'typed proof in preview':'StrictEvidence=FreshStrictReady(x,input)' in ui,
 'fresh status only for proof':'MatchStatus=FreshStrictReady(x,input)?"Strong candidate":x.CachedMatchStatus' in ui,
 'planner DTO explicit field':'internal bool StrictEvidence;' in plan,
 'planner consumes typed proof':'StrictEvidence = x.StrictEvidence' in plan,
 'original saved-score bypass removed':'StrictEvidence = false' not in plan,
 'distinct strict UI state':'Fresh strict evidence · verify exact ID' in plan,
 'automatic verification within requested review':'Check marked matches for automatic verification' not in ui and 'VerifyFreshStrictEvidence(recheck, message => {' in ui,
 'strict check limited to captured review candidates':'var recheck = chosen.Where(x => x.CachedMatchStatus == "Strong candidate" && !NativeIdentityReady(x)).ToList();' in ui,
 'review mode is explicitly selected':'Content="Review first"' in ui and 'if (!ReviewBeforeApplying) {StartAutomaticScan(null,requestedScope);return;}' in ui,
 'original bounded resolver':'CatalogSmartResolver.ResolveWithExactFallback(input,matches,client,token)' in service,
 'official strict gate':'CatalogCore.CanAutoPlan(resolved)' in service,
 'same IGDB record as saved':'resolved.Game.Id==request.Item2' in service and 'String.Equals(resolved.Game.Name,request.Item3,StringComparison.Ordinal)' in service,
 'searches fully fresh':'client.SearchVariants(variants.Select(x=>x.Text),token)' in service,
 'cancellable':'scanOperation.Start();' in ui and 'token.ThrowIfCancellationRequested();' in service,
 'rate paced':'Wait(nextGameRequest - clock.ElapsedMilliseconds, ct);' in provider and
     'using(var client=new IgdbReadOnly' in service,
 'revalidate cache after worker':'proof.Matches(current,saved.CatalogId,saved.Candidate,saved.ScannedUtc)' in cache,
 'revalidate metadata after worker':'return game==null ? null : ScanInput(game);' in ui and 'var current=live(proof.Snapshot.Id);' in cache,
 'persist only revalidated proofs':'ready=cache.SaveVerified(proved,id=>' in ui and 'record.StrictBinding=record.IdentityBinding();' in cache and 'new CatalogScanRecord' not in ui.split('private void VerifyFreshStrictEvidence(List<LibraryWorkspaceItem>',1)[1].split('private void StartFullRescan()',1)[0],
 'invalidation after rescan':'reviewState.ClearStrict();' in ui,
 'invalidation after confirmation':'reviewState.ForgetStrict(row.Item.GameId);' in ui,
 'invalidation before strict recheck':'foreach(var request in requests)reviewState.ForgetStrict(request.Item1.Id);' in ui,
 'invalidation when reload differs':'!rowsById.TryGetValue(key,out savedRow) || !knownGames.TryGetValue(key,out currentGame)' in ui and 'reviewState.ForgetStrict(key);' in ui,
 'existing native importer':'WorkspaceNativeConfirmedBatch.Execute(' in ui and 'WorkspaceNativeSingleImport.Execute(' in ui,
 'fresh evidence stays on the native import route':'StartNativeConfirmedBatch(' in ui and 'new CatalogWindow' not in ui,
}
method=ui.split('private void VerifyFreshStrictEvidence(List<LibraryWorkspaceItem>',1)[1].split('private void StartFullRescan()',1)[0]
for name,phrase in {'no direct Playnite writes':'api.Database.Games.Update(',
 'no duplicate writer':'CatalogEnrichmentWriter.ApplyOne(',
 'no journal prepare':'.Prepare(',
 'no journal commit':'.Commit(',
 'no undo mutation':'.MarkUndone(',
 'no implicit identity confirmation':'review.Confirm(',
 'no native import':'WorkspaceNativeConfirmedBatch.Execute('}.items():
 checks[name]=phrase not in method
checks['no standalone technical confirmation']= 'if (continueReview == null)' not in method and 'Verify fresh strict evidence (read-only)' not in ui
checks['review automatically rechecks strong hints without treating them as proof'] = (
    'x.CachedMatchStatus == "Strong candidate" && !NativeIdentityReady(x)' in ui and
    'VerifyFreshStrictEvidence(recheck, message => {' in ui and
    'WorkspaceIdentityRules.SameSaved(saved,row.CachedCatalogId,row.CachedCatalogName,live)' in method and
    '!wasCanceled && continueReview != null && window.IsVisible' in method)
checks['provider isolated from WPF']='new IgdbReadOnly(' not in ui and 'new IgdbReadOnly(' in service and 'api.Database' not in service
checks['provider result before proof publication']=method.index('WorkspaceFreshStrictLookup.Check(')<method.index('ready=cache.SaveVerified(proved,id=>')
checks['no provider-side write or confirmation']=all(v not in service for v in ('CatalogEnrichmentWriter.ApplyOne(', 'api.Database.Games.Update(', 'review.Confirm(', 'new EnrichmentJournal('))
checks['service in project']='<Compile Include="Source/WorkspaceFreshStrictLookup.cs" />' in (root/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
checks['only reviewed live statuses eligible']='StrictEvidence = x.StrictEvidence' in plan and 'FromSavedScan = x.Saved' in plan
fail=[key for key,ok in checks.items() if not ok]
for k in fail:print('FAIL:',k)
if fail:raise SystemExit(1)
print('PASS:',len(checks),'fresh resolver, cache binding, cancellation, no-write and parity assertions; Windows/Playnite unverified')
