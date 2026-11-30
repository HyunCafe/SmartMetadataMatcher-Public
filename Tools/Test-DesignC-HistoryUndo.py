#!/usr/bin/env python3
"""v0.5.53 native history and safe latest-undo static contract."""
from pathlib import Path
from workspace_source import read_workspace
import re
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
code=(root/'Source/WorkspaceHistoryUndo.cs').read_text(encoding='utf-8')
titles=(root/'Source/WorkspaceHistoryTitleCorrection.cs').read_text(encoding='utf-8')
modern=(root/'Source/CatalogEnrichmentWriter.cs').read_text(encoding='utf-8')
legacy=(root/'Source/CatalogMetadataWriter.cs').read_text(encoding='utf-8')
proj=(root/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8')
assertions={
  'latest and selected use one existing writer':code.count('CatalogEnrichmentWriter.UndoLast(')==2 and 'CatalogEnrichmentWriter.UndoLast(api,journal);' in code,
  'no duplicate journal implementation':'class EnrichmentJournal' not in code and 'journal.Prepare(' not in code,
  'fresh journal read after consent':'var preview = PreviewLatest(dataPath);' in code,
  'operation identity invalidation':'preview.OperationId != approvedOperationId' in code,
  'two-ledger recovery guard':'CatalogRecoveryConsistency.Inspect(' in code and 'journal.MediaStaging.AllStages()' in code and 'journal.AllEntries()' in code,
  'blocks uncommitted and undone':'!latest.Committed || latest.Undone' in code,
  'pre-undo game existence':'api.Database.Games[preview.GameId]' in code,
  'no provider or separate importer':'new IgdbReadOnly(' not in code and 'CatalogEnrichmentWriter.ApplyOne(' not in code,
  'explicit user approval': 'if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;' in ui,
  'backup acknowledgement':'backup.Checked+=(s,e)=>undo.IsEnabled=true;' in ui and 'backup.Unchecked+=(s,e)=>undo.IsEnabled=false;' in ui,
  'undo initially disabled':'undo.IsEnabled=false;' in ui,
  'approval bound to latest ID and journal':'WorkspaceHistoryUndo.UndoLatest(api,dataPath,latest.OperationId,latest.LegacyMetadata)' in ui,
  'UI no direct writer':'CatalogEnrichmentWriter.UndoLast(' not in ui,
  'UI no recovery writes':'journal.MarkUndone(' not in ui,
  'active operations excluded':'scanning || checkingLiveFields || checkingBatchFields || nativeApplying' in ui,
  'legacy fallback after modern stack with existing writer':
      'if (latest == null)' in code and 'new MetadataJournal(dataPath).LatestPending()' in code and
      'preview.LegacyMetadata != approvedLegacyMetadata' in code and
      'return CatalogMetadataWriter.UndoLast(api,new MetadataJournal(dataPath));' in code,
  'read-only recovery status':'InspectRecovery(dataPath)' in ui,
  'history stays visible':'private void ShowHistoryPreview()' in ui and 'AllEntries()' in ui,
  'history retains latest and adds strict selected prefix':'Undo latest import...' in ui and 'Undo selected recent...' in ui and 'EnrichmentPlan.IsLatestUndoPrefix(' in code,
  'legacy history reads old records without a schema change':'new MetadataJournal(dataPath).AllEntries()' in ui,
  'legacy and current undo preserve media references across all artwork slots':
      'CatalogEnrichmentWriter.MediaIsReferenced(api,entry.AfterCover)' in legacy and
      'if(!MediaIsReferenced(api,mediaId))' in modern and
      all('String.Equals(g.'+slot+',mediaId,StringComparison.Ordinal)' in modern
          for slot in ('CoverImage','Icon','BackgroundImage')),
  'title correction rechecks the approved plan and uses existing writer':
      'var current = Preview(api,dataPath,operationIds);' in titles and
      'current.Zip(approved,(x,y)=>x.SamePlan(y)).All(x=>x)' in titles and
      'CatalogEnrichmentWriter.RenameDisplayTitle(api,journal' in titles and
      '.Games.Update(' not in titles,
  'title correction requires a backup and approval':
      'apply.IsEnabled=false;' in ui and 'confirm.ShowDialog()!=true || backup.IsChecked!=true' in ui and
      'WorkspaceHistoryTitleCorrection.Apply(api,dataPath,ids,plan)' in ui,
  'build includes new service':proj.count('Compile Include="Source/WorkspaceHistoryUndo.cs"')==1,
}
for label,ok in assertions.items():
 if not ok:raise AssertionError('FAIL: '+label)
print('PASS:',len(assertions),'native latest-undo, recovery, approval and single-writer safeguards; Windows/Playnite runtime unverified')
