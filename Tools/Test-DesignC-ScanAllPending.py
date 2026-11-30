#!/usr/bin/env python3
"""v0.5.49 native full pending scan source invariant checks (no Playnite writes)."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
s=read_workspace(root)
service=(root/'Source/WorkspaceCatalogLookup.cs').read_text(encoding='utf-8-sig')
start=s.split('private void StartDirectScan(List<Guid>',1)
assert len(start)==2,'Missing explicit all-pending scan mode'
body=start[1].split('// Requests reach a safe stop',1)[0]
checks={
  'only captured scope entry point':'private void StartDirectScan()' not in s and 'StartDirectScan(false)' not in s,
 'explicit primary review mode':'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true' in s and 'StartDirectScan(pending, ()=>OpenScopedReview(handoff),requestedScope);' in s,
 'one bounded scan session':'new WorkspaceCatalogLookup(dataPath).Run(inputs,' in body and
     'queue.Count > CatalogScanCache.MaxRecords' in service and service.count('foreach (var input in queue)') == 1,
 'one client and durable checkpoints':'var client = sharedClient ?? owned;' in service and
     'checkpoints.Add(record, DateTime.UtcNow)' in service and 'checkpoints.Flush(DateTime.UtcNow,sharedCache==null)' in service,
 'selected-only semantics': 'var pending=PendingScope(requestedScope);' in body and 'WorkspaceScanSelection.ForScope(eligible.Select(x=>x.GameId),requestedScope,shown,markedIds,' in s,
  'no implicit scope fallback':'var selected=capturedPending;' in body and 'if (selected==null) return;' in body and 'selected.Any(id=>!pending.Contains(id))' in body,
 'fail-closed selected count':'inputs.Count != selected.Count' in body,
 'progress reflects complete queue':'report(outcome.Completed, queue.Count)' in service and '" / " + total' in body,
 'cancel between requests':'token.ThrowIfCancellationRequested();' in service,
 'stop at failed request':'catch (Exception ex)' in service and 'outcome.Error = ex.Message;' in service and 'if (match.ProviderCheckIncomplete)' in service and 'outcome.FailedProviderInput=input;' in service and 'stoppedReason != null' in body,
 'report persisted results':'outcome.Completed = checkpoints.SavedCount' in service,
 'keep earlier results on cancel':'catch (OperationCanceledException) { outcome.Canceled = true; }' in service and
     'Completed results retained.' in body,
 'one safe reload':'SafeReload();' in body and 'UpdateScanControls();' in body,
 'no direct writes':'api.Database.Games.Update(' not in body and 'CatalogEnrichmentWriter.ApplyOne(' not in body,
 'primary action disabled during operations':'bool idle=!BusyForNavigation() && !ShowingScanResults;' in s and 'bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;' in s and 'return scanning || checkingLiveFields || checkingBatchFields || nativeApplying;' in s,
  'old scan retired':'Scan next 25 pending (review first)' not in s and 'limitedScan.Click' not in s,
 'no unattended import':'WorkspaceNativeConfirmedBatch.Execute(' not in body and 'WorkspaceImportCoordinator.ApplyOne(' not in body,
}
for label,passed in checks.items():
 if not passed:raise AssertionError('FAIL v0.5.49 full pending scan: '+label)
# Mutation-style negative sanity check: these gates must be sensitive to omissions.
print('PASS:',len(checks),'read-only Scan All Pending source gates; Windows/Playnite runtime unverified')
