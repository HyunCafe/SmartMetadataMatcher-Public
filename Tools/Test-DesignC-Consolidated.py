#!/usr/bin/env python3
"""Read-only source invariants for 0.5.24 UX; not a runtime UI or WPF compiler test."""
from pathlib import Path
from workspace_source import read_workspace

root = Path(__file__).resolve().parent.parent
ui = read_workspace(root)
plugin = (root / 'Source/Plugin.cs').read_text(encoding='utf-8-sig')
checks = {
    'task navigation and one library status filter': 'NavigationTab("To improve"' in ui and 'NavigationTab("Needs attention"' in ui and 'filterRow.Children.Add(scope);' in ui,
    'eight status filters including actionable and complete': 'LibraryViews = {"To improve", "Needs attention", "To check", "Complete", "Catalog limits", "All games", "Ignored", "Suggestions"}' in ui and 'scope.Items.Add(new ComboBoxItem {Content=label})' in ui,
    'category changes view scope only': 'ShowLibraryView(); scope.SelectedIndex = index;' in ui and 'ShowLibraryView(); ApplyFilter();' in ui,
    'explicit history read-only': ('private void ShowHistoryPreview()' in ui and 'journal.AllEntries()' in ui and 'DataGrid {AutoGenerateColumns = false, IsReadOnly = true' in ui and 'UndoLatestFromHistory(dialog)' in ui and 'WorkspaceHistoryUndo.PreviewLatest(dataPath)' in ui and 'WorkspaceHistoryUndo.UndoLatest(api,dataPath,latest.OperationId,latest.LegacyMetadata)' in ui and 'WorkspaceHistoryUndo.InspectRecovery(dataPath)' in ui and 'if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;' in ui and 'backup.Checked+=(s,e)=>undo.IsEnabled=true;' in ui and 'backup.Unchecked+=(s,e)=>undo.IsEnabled=false;' in ui and 'CatalogEnrichmentWriter.UndoLast(' not in ui),
    'no ambiguous check-or-update label': 'Check or update games' not in ui and
        'new CatalogWindow' not in ui,
    'single search control': 'search = new TextBox' in ui and
        'searchClearButton.Click' in ui and 'toolbarResetButton' in ui,
    'persistent across filters via GameId': 'markedIds' in ui and
        'item.Marked = item.CanMark && markedIds.Contains(item.GameId)' in ui,
    'highlight remains distinct from checked marks': 'SelectionMode = DataGridSelectionMode.Extended' in ui
        and 'Add selected games' in ui and 'Binding("Marked")' in ui,
    'mark tray warns about outside-filter marks': 'outside this view' in ui,
    'marked list requires explicit confirmation before handoff': 'OpenScopedReview(handoff)' in ui and
        'WorkspaceNativeConfirmedBatch.Execute(' in ui and
        'Review changes...' in ui and 'backup.IsChecked!=true' in ui,
    'no imported state by checkbox': 'DataGridSelectionMode.Extended' in ui and
        'No metadata is written without separate itemized approval.' in ui and 'AutomaticScanOperation.Authorize(scope,true,backup.IsChecked==true)' in ui,
    'compact current cover': 'headlineCover' in ui and
        'headlineArtFallback' in ui,
    'comparison above gallery': ui.index('Metadata preview') < ui.index('Artwork · current and suggested'),
    'suggested art collapsed': 'IsExpanded = false' in ui,
    'extra local artwork decoded only when expanded': 'galleryOpen && ShowExisting(existingIcon' in ui and
        'galleryOpen && ShowExisting(existingBackground' in ui and 'artworkExpander.Expanded' in ui,
    'one cover decoder reused for gallery': 'existingCover.Source = galleryOpen ? headlineCover.Source : null' in ui,
    'no passive provider requests': 'new IgdbReadOnly(' not in ui,
    'field hints strictly potential': 'Candidate may have it · verify' in ui and
        'Check live availability' in ui,
    'existing fields preserved': 'Keep existing' in ui,
    'separate rename': 'renaming is separate' in ui,
    'no guessed verified count': 'Check live availability' in ui and 'count == 1 ? " missing field"' in ui,
    'navigation respects filtered list': 'MoveFocused(int offset)' in ui and
        'table.Items.Cast<object>()' in ui,
    'previous/next buttons': 'ActionButton("Previous"' in ui and 'ActionButton("Next"' in ui,
    'still respects original classifier': 'WorkspaceTaskClassifier.Classify(state)' in ui,
    'no new database writes': all(x not in ui for x in (
        'Database.Games.Update(', 'Database.Games.Remove(', 'Database.AddFile(',
        'Database.RemoveFile(')),
    'no journal/cache mutations': all(x not in ui for x in (
        '.Commit(', '.SaveBatch(', 'File.WriteAllText(', 'File.WriteAllLines(', '.MarkUndone(')),
    'only one compiled workspace entry':
        plugin.count('yield return new MainMenuItem') == 1 and 'new CatalogWindow' not in plugin,
    'opt-in preview menu stays intact':
        'new LibraryWorkspacePreview(PlayniteApi, GetPluginUserDataPath()).Show()' in plugin,
    'release preview clearly bounded': 'PreviewLabel = "Library Workspace"' in ui and 'backup.IsChecked!=true' in ui
        and 'No changes made' not in ui,
    'loading errors fail visibly': 'Read-only data check failed:' in ui and 'noticeFrame.Visibility = Visibility.Visible;' in ui,
}
failures = [label for label, passed in checks.items() if not passed]
for failure in failures:
    print('FAIL:', failure)
if failures:
    raise SystemExit(1)
print('PASS:', len(checks), 'consolidated Design C UX source checks; Windows/Playnite runtime unverified')
