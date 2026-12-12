#!/usr/bin/env python3
"""v0.5.46 single-game native import safety and regression invariants (read-only)."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
service=(root/'Source/WorkspaceNativeSingleImport.cs').read_text(encoding='utf-8-sig')
shared=(root/'Source/WorkspaceImportCoordinator.cs').read_text(encoding='utf-8-sig')
identity=(root/'Source/WorkspaceIdentityReview.cs').read_text(encoding='utf-8-sig')
project=(root/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
assertions={
 'single native implementation compiled once':project.count('<Compile Include="Source/WorkspaceNativeSingleImport.cs" />')==1,
 'single game only': 'chosen.Count!=1 || plan.Count!=1' in ui and 'plan.Count==1' in ui,
 'exact field review required': 'WorkspaceBatchLivePreflight.DetailedPlanReady(plan,verifiedTargets,verifiedDetails)' in ui,
 'identity is confirmed or independently fresh-verified': 'if (!NativeIdentityReady(selected))' in ui and
    'if (!strict) EnsureConfirmedIdentity(current,target);' in ui and
    'WorkspaceNativeSingleImport.ExecuteStrict(api,dataPath,frozen,ScanInput,' in ui,
 'live confirmed store revalidation':ui.count('new CatalogConfirmedIdentities(dataPath)')>=2 and 'identities.TryMatch(current.Id,current.Name,current.Platform,' in ui,
 'read only previous state': 'WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails)' in ui,
 'verify frozen plan': 'frozen.EnsureSamePlan(new[] {Tuple.Create(' in ui,
 'verify immediately after approval': 'if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;' in ui and 'frozen.EnsureCurrent(id =>' in ui,
 'separate final approval': 'confirm.Title="Confirm changes to this game"' in ui and 'footer.Children.Add(BackupHelp());' in ui,
 'backup acknowledgement starts off': 'I verified a restorable backup of my Playnite library AND extension data.' in ui and 'approve.IsEnabled=false;' in ui,
 'backup unlocks apply only': 'backup.Checked+=(s,e)=>approve.IsEnabled=true;' in ui,
 'exact title prominently visible': 'Display title after import:' in ui,
 'itemized final fields': 'ApprovalFields(verifiedDetails[selected.GameId],false)' in ui,
 'no second writer in UI': 'CatalogEnrichmentWriter.ApplyOne(' not in ui and 'Database.Games.Update(' not in ui,
 'one native import service route':ui.count('WorkspaceNativeSingleImport.Execute(')==1,
 'no competing Classic writer': shared.count('CatalogEnrichmentWriter.ApplyOne(')==1,
 'same shared import coordinator': 'WorkspaceImportCoordinator.ApplyOne(api,journal,review,liveSnapshot,' in service,
 'live snapshot before fetching': 'dispatcher.Invoke(new Action(() => {' in service,
 'same snapshot before write':service.count('review.EnsureOneCurrent(gameId,current,catalogId,catalogTitle,approvedTitle,draft);')==2,
 'confirm identity at both boundaries':service.count('CheckIdentityDecision(dataPath,current,catalogId,catalogTitle,requireFreshStrict);')==2,
 'provider fetch is exact': 'exact = prepared ?? client.FetchById(catalogId,token);' in service,
 'provider ID and title strict': 'WorkspaceIdentityRules.MatchesExact(exactIdentity,catalogId,catalogTitle,exact)' in service and 'return ExactConflict(current,id,title,exact) == null;' in identity and 'exact.Id != id' in identity and '!String.Equals(exact.Name,title,StringComparison.Ordinal)' in identity,
 'provider console strict': 'var exactIdentity = approvedIdentity;' in service and 'CatalogCore.TargetPlatforms(current)' in identity and '!CatalogCore.CoversPlatforms(exact.PlatformIds,platforms)' in identity,
 'Playnite database writes via dispatcher':service.count('dispatcher.Invoke(new Action(() => {')==2,
 'existing journal only': 'var journal = persistence == null ? new EnrichmentJournal(dataPath) : persistence.Journal;' in service and 'new MetadataJournal(' not in service,
 'current metadata field snapshot': 'GameExtrasSnapshot.Capture(game)' in service,
 'existing metadata preserves': 'MetadataPlan.Missing(approved.Cover)' in service and 'MetadataPlan.Missing(approved.Icon)' in service,
 'existing user draft choices': 'CatalogImportDraft.ProviderFields(missingArtwork,draft)' in service and 'fields.Has(CatalogMissingField.Cover)' in service and 'fields.Has(CatalogMissingField.Background)' in service,
 'title cleaning on approved imports': 'bool rename=true' in service and 'rename,approved.Extras,approvedTitle,draft,String.Join(", ",omitted));' in service,
 'cancel before write': 'token.ThrowIfCancellationRequested();' in service,
 'no direct mutation':all(bad not in service for bad in ('Database.Games.Update(', 'journal.Prepare(', 'journal.Commit(', 'MediaStaging.Begin(', 'File.WriteAllBytes(')),
 'cancel safety for both modal & main':'reviewState.Import.Cancel();' in ui and 'reviewState.Cancel();' in ui,
 'no concurrent native apply': 'if (nativeApplying || checkingBatchFields || chosen.Count!=1 || plan.Count!=1)' in ui,
 'prevent stale approval replay': 'verifiedTargets.Clear();verifiedDetails.Clear();' in ui,
 'the native batch route remains distinct': 'StartNativeConfirmedBatch(chosen,plan,dialog' in ui and 'new CatalogWindow' not in ui,
 'unapproved review remains labeled': 'Not yet approved' in ui and
    'if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;' in ui,
}
for label,ok in assertions.items():
 if not ok:raise AssertionError('FAIL v0.5.46: '+label)
print('PASS:',len(assertions),'native single-import safety assertions; Playnite runtime not verified')
