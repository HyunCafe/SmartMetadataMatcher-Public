#!/usr/bin/env python3
"""v0.5.48 native reviewed-identity flow invariants (read-only source tests).

Source checks supplement, but do not replace, Windows compilation and live Playnite
checks of IGDB fetch, confirmation persistence, cancellation, and import/undo.
"""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
batch=(root/'Source/WorkspaceNativeConfirmedBatch.cs').read_text(encoding='utf-8-sig')
single=(root/'Source/WorkspaceNativeSingleImport.cs').read_text(encoding='utf-8-sig')
shared=(root/'Source/WorkspaceImportCoordinator.cs').read_text(encoding='utf-8-sig')
identity=(root/'Source/WorkspaceIdentityReview.cs').read_text(encoding='utf-8-sig')
transport=(root/'Source/IgdbReadOnly.cs').read_text(encoding='utf-8-sig')
old_help='Multi-game reviews continue through Classic; confirmed identities can also be imported in one native batch.'
method=ui.split('private void ConfirmMarkedIdentities(',1)[-1].split('private void StartNativeConfirmedBatch(',1)[0]
checks={
 'one bulk approval surface with per-row exclusions': 'ShowBulkIdentityReview(' in method and
   'new Binding("Included")' in method and 'MessageBoxButton.YesNoCancel' not in method,
 'new button explicitly labeled': 'Review unconfirmed identities...' in ui,
 'only one implementation':ui.count('private void ConfirmMarkedIdentities(')==1,
 'button calls native method':ui.count('ConfirmMarkedIdentities(chosen,plan,dialog,grid,liveStatus,')==1,
 'old workflow help removed':old_help not in ui,
 'confirmation is per unconfirmed item and preserves fresh batch evidence':
   'chosen.Where(x => !NativeIdentityReady(x)).ToList()' in method,
 'no duplicate identities promoted':'if (pending.Count == 0)' in method,
 'fresh bounded exact provider fetch':'review.FetchIdentities(' in method and 'QueryGames(query, ct)' in transport.split('FetchIdentities(',1)[1].split('private static CatalogGame',1)[0],
 'fetch checks cancellation':'credentials.ClientSecret, cancellation)' in method,
 'explicit modal approval': 'return confirm.ShowDialog() == true;' in method and 'if (!ShowBulkIdentityReview(dialog, rows))' in method,
 'exact catalog id and title':'exact.Id != id' in identity and '!String.Equals(exact.Name,title,StringComparison.Ordinal)' in identity and 'return ExactConflict(current,id,title,exact) == null;' in identity,
 'platform expected structured id':'CatalogCore.TargetPlatforms(current)' in identity and '!CatalogCore.CoversPlatforms(exact.PlatformIds,platforms)' in identity,
 'cache snapshot rechecked':'WorkspaceIdentityRules.SameSaved(' in method and 'WorkspaceIdentityRules.SameSaved(' in identity,
 'included decisions saved atomically':'review.ConfirmBatch(included.Select(' in method and 'confirmations.ConfirmMany(records);' in identity,
 'no import from identity review':'WorkspaceNativeSingleImport.Execute(' not in method and 'WorkspaceNativeConfirmedBatch.Execute(' not in method,
 'never call original writer in review':'CatalogEnrichmentWriter.ApplyOne(' not in method,
 'invalidates cached field data':'verifiedTargets.Clear(); verifiedDetails.Clear();' in method,
 'stops stale field plan':'row.LiveCheck="Not checked";' in method and 'row.AvailableFields="—";' in method,
 'approval disabled':'nativeBatchButton.IsEnabled=false;' in method and 'singleButton.IsEnabled=false;' in method,
 'fresh field verification follows new plan':'if (excluded != null && dialog.IsVisible) reopenReducedReview' in method,
 'current data fetched again for included games':'CurrentIdentityInput(row.Item), row.Exact' in method,
 'stale game is unavailable for confirmation':'catch (InvalidOperationException ex) { row.Error = ex.Message; }' in method and
   'WorkspaceIdentityRules.MatchesExact(current, row.CatalogId,' in method and 'row.Included && row.CanInclude' in method,
 'UI thread provider async':'Task.Run(() => {' in method and 'review.FetchIdentities(' in method.split('dialog.Dispatcher.BeginInvoke',1)[0],
 'modal runs on dispatcher':'ShowBulkIdentityReview(dialog, rows)' in method.split('dialog.Dispatcher.BeginInvoke',1)[1],
 'cancel before recording': 'cancellation.ThrowIfCancellationRequested();' in method.split(
   'if (!ShowBulkIdentityReview(dialog, rows))', 1)[1].split('review.ConfirmBatch(', 1)[0],
 'cancel closes whole table without saving': 'confirm.DialogResult = false' in method and
   'status.Text = "Identity review canceled. Review identities to continue.";\n                            return;' in method,
 'unchecked games are excluded on confirmation': 'rows.Select(row => row.Item.GameId).Where(id => !includedIds.Contains(id))' in method,
 'failed rows are removed from effective review': 'reviewScope.Excluding(excluded)' in ui and
   'row.Included && row.CanInclude' in method,
 'exclusions reopen a freshly planned reduced review': 'ShowReviewPlan(reviewScope, chosen, notice)' in ui and
   'WorkspaceBatchReview.Preview(all, library)' in ui,
 'exclusions do not persist ignore or update state': all(call not in method for call in (
   'ApplyIgnore', 'markedIds.Remove', 'WorkspaceTaskGroup.Updated', 'CatalogIgnored')),
 'no auto preflight before real check':'nativeBatchButton.IsEnabled=false;' in method and 'checkButton.IsEnabled = true;' in method,
 'same known shared writer unchanged':shared.count('CatalogEnrichmentWriter.ApplyOne(')==1 and single.count('WorkspaceImportCoordinator.ApplyOne(')==1,
 'native batch keeps both validated identity paths': 'WorkspaceNativeSingleImport.Execute(' in batch and 'WorkspaceNativeSingleImport.ExecuteStrict(' in batch and
   'entries.Select(x=>x.GameId).Distinct().Count()!=entries.Count' in batch,
 'no direct Playnite DB writes in UI': 'api.Database.Games.Update(' not in ui,
}
for label,ok in checks.items():
 if not ok: raise AssertionError('FAIL v0.5.48 reviewed identities: '+label)
print('PASS:',len(checks),'native in-review identity safety assertions; Windows/Playnite runtime unverified')
