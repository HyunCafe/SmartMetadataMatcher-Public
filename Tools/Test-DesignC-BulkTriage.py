#!/usr/bin/env python3
"""v0.5.60: explicit selected bulk ignore/restore and scoped mark actions."""
from pathlib import Path
from workspace_source import read_workspace
import re
r=Path(__file__).resolve().parent.parent
ui=read_workspace(r)
service=(r/'Source/WorkspaceIgnoreDecision.cs').read_text(encoding='utf8')
test=(r/'Tests/WorkspaceIgnoreDecisionTests.cs').read_text(encoding='utf8')
store=(r/'Source/CatalogIgnored.cs').read_text(encoding='utf8')
# Version alignment is a live contract, not pinned to the version when this test was first written.
manifest_version = re.search(r"(?m)^Version: (\d+\.\d+\.\d+)\s*$",
    (r/'extension.yaml').read_text(encoding='utf-8-sig'))
plugin_source = (r/'Source/Plugin.cs').read_text(encoding='utf-8-sig')
version_aligned = False
if manifest_version:
    v = manifest_version.group(1)
    version_aligned = tuple(map(int, v.split('.'))) >= (0, 5, 60) and all(
        f'{attribute}("{v}.0")' in plugin_source for attribute in ('AssemblyVersion', 'AssemblyFileVersion'))
checks={
 'visible selection checkbox and contextual bulk triage': all(x in ui for x in ('Header = markShownCheck','MarkShown(visible.Any(x=>!x.Marked));','Ignore selected games...','Restore selected ignored games...','context.Items.Add(ignoreSelected);','context.Items.Add(restoreSelected);')) and 'ActionButton("Bulk actions"' not in ui,
 'ignored status facet': '"All games", "Ignored", "Suggestions"};' in ui and 'case 6: return group == WorkspaceTaskGroup.Ignored;' in (r/'Source/WorkspaceTaskClassifier.cs').read_text(),
 'exact ignored filter': 'if (row == null || !InScope(row, selected)) return false;' in ui,
 'filter can be reset': 'scope.SelectedIndex = ImproveView;' in ui and 'scope.SelectedIndex != ImproveView' in ui,
 'ignored filter is presentation only': 'onlyIgnoredView' not in ui and 'ShowIgnoredGames()' not in ui and 'scope.SelectionChanged += (sender, args)' in ui,
 'view-local marking': 'table.Items.Cast<object>().OfType<LibraryWorkspaceItem>()' in ui and 'Where(x => x.CanMark && x.Marked != mark)' in ui,
 'marks never authorize import': 'MarkShown(bool mark)' in ui and 'marked for review only. No metadata changed.' not in ui and 'No metadata changed.' in ui,
 'marks retained outside view': 'Where(x => x.CanMark && x.Marked != mark)' in ui and 'markedIds.Clear();' in ui,
 'bulk action blocked while busy': 'private void SetHighlightedIgnored(bool ignore)' in ui and 'if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying ||' in ui,
 'reject mixed selection': 'selected.Any(x => ignore ?' in ui and 'x.Group != WorkspaceTaskGroup.Ignored' in ui and 'x.Group == WorkspaceTaskGroup.Updated' in ui,
 'no identity guess': 'selected.Select(x => x.GameId).Distinct().Count() != selected.Count' in ui,
 'live game state check': 'api.Database.Games[row.GameId]' in ui and 'ScanInput(live).Platform,row.Platform' in ui,
 'explicit complete batch approval': 'verb + " highlighted games",MessageBoxButton.YesNo' in ui and 'selected.Take(10)' in ui,
 'service used exactly once in UI': ui.count('WorkspaceIgnoreDecision.SetMany(dataPath,')==1,
 'one existing preference store': 'new CatalogIgnored(dataPath)' in service and 'catalog-ignored-ids.txt' in store,
 'service rejects malformed and races': 'before.Contains(id) != expectedIgnored' in service and 'ids.Distinct().Count() != ids.Count' in service,
 'one atomic batch write': service.count('store.Save(next)')==1 and 'store.Load().SetEquals(next)' in service,
 'no new metadata writer': all(x not in service for x in ('api.Database.Games.Update(','new EnrichmentJournal(','CatalogEnrichmentWriter','IgdbReadOnly','File.WriteAllText(')),
 'UI no new metadata writer': all(x not in ui for x in ('api.Database.Games.Update(', 'CatalogEnrichmentWriter.ApplyOne(', 'CatalogEnrichmentWriter.UndoLast(', 'new IgdbReadOnly(')),
 'state invalidation after success': all(x in ui for x in ('markedIds.Remove(row.GameId);','reviewState.ForgetDraft(row.GameId);','reviewState.ForgetStrict(row.GameId);','reviewState.LiveFields=null;')),
 'failed bulk has no deliberate partial update': 'Mixed saved ignored state must reject entire batch.' in test and 'Rejected mixed batch made partial changes.' in test,
 'unit tests invoke SetMany': test.count('WorkspaceIgnoreDecision.SetMany(')>=8,
 'existing single ignore preserved': 'WorkspaceIgnoreDecision.Set(dataPath, selected.GameId, ignored, !ignored)' in ui,
 'old undo and import intact': 'WorkspaceHistoryUndo.UndoSelected(api,dataPath,ids)' in ui and 'WorkspaceNativeConfirmedBatch' in ui,
 'build version updated': version_aligned,
 'documented new mode': all(x in (r/'CHANGELOG.md').read_text(encoding='utf-8-sig') for x in ('## 0.5.57', 'Mark shown / Unmark shown', 'one atomic', 'Bulk actions menu')),
}
failed=[k for k,v in checks.items() if not v]
if failed:raise SystemExit('FAIL: '+', '.join(failed))
print('PASS:',len(checks),'bulk triage safety/selection checks; Windows/Playnite unverified')
