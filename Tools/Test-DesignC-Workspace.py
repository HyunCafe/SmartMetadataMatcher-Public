#!/usr/bin/env python3
"""Read-only source-invariant checks for Design C preview. Not UI automation."""
from pathlib import Path
from workspace_source import read_workspace
import re

root = Path(__file__).resolve().parent.parent
ui = read_workspace(root)
plugin = (root/'Source/Plugin.cs').read_text(encoding='utf-8-sig')
batch=ui.split("private void ShowBatchChoices()",1)[1].split("private void UpdateScanControls()",1)[0]
checks = {
 'no arbitrary selection on open or filter': 'table.SelectedItem = visible.FirstOrDefault();' not in ui and
    'if (row==null) UpdateOverview();' in ui and 'if (initialSelection != null) SelectFromPlaynite(initialSelection);' in ui,
 'large batches only highlight current eligible rows': all(token in batch for token in (
    'WorkspaceReviewHandoff.MaximumSelectedGames','table.Items.OfType<LibraryWorkspaceItem>()',
    'x.CanAutoScan && x.MissingMask!=0', 'Math.Min(limit,shown.Count-start)',
    'page.Any(x=>!available.Contains(x)', 'table.SelectedItems.Add(row)')) and
    all(token not in batch for token in ('StartAutomaticScan(', 'StartSelectedWorkflow(', 'StartDirectScan(', 'Authorize(', 'markedIds.')),
 'recovery prevents automatic writes and leaves read-only status reachable':
    'if (recoveryBlocked) {ShowWorkspaceRecoveryStatus();return;}' in ui and
    'undoLatest.IsEnabled=!recoveryBlocked' in ui and 'selectedUndo.IsEnabled=!recoveryBlocked' in ui,
 'extended WPF row selection': 'SelectionMode = DataGridSelectionMode.Extended' in ui,
 'explicit Mark column': 'Header = markShownCheck' in ui and 'Binding("Marked")' in ui,
 'marking limited to actionable games': 'public bool CanMark' in ui and 'WorkspaceTaskGroup.Updated' not in ui.split('public bool CanMark')[1].split('public bool Marked')[0],
 'marking separate from highlighting': 'private readonly HashSet<Guid> markedIds' in ui and 'table.SelectedItems.OfType<LibraryWorkspaceItem>()' in ui,
 'marking re-applied by GameId on reload': 'item.GameId)' in ui and 'item.Marked = item.CanMark && markedIds.Contains(item.GameId)' in ui,
 'context menu marks': 'new ContextMenu()' in ui and 'Add selected games' in ui,
 'explicit only-marked or focused review': all(x in ui for x in (
  'WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)',
  'reviewScope.Filter(items, x => x.GameId)',
  'chosen.Count != reviewScope.Count',
  'Review changes...')),
 'local image lookup': 'api.Database.GetFullFilePath(imageId)' in ui,
 'local artwork only from absolute disk paths': 'Path.IsPathRooted(path)' in ui and 'File.Exists(path)' in ui,
 'bounded local artwork decode': 'DecodePixelWidth = decodeWidth' in ui and '24 * 1024 * 1024' in ui,
 'opt-in suggested artwork': 'Preview suggested artwork (online)' in ui and 'LoadSuggestedArtwork' in ui,
 'fixed IGDB image host': 'https://images.igdb.com/igdb/image/upload/' in ui and 'if (!MetadataPlan.SafeImageId(id)) return null;' in ui,
 'preview and import use the same image ID policy': all('MetadataPlan.SafeImageId(row.'+field+')' in ui
  for field in ('SuggestedCoverId','SuggestedScreenshotId')),
 'search clear': 'searchClearButton' in ui and 'Clear search' in ui and 'searchClearButton.Click' in ui,
 'platform and status filters; all missing fields': 'platformFilter.SelectionChanged' in ui and 'scope.SelectionChanged' in ui and 'missingFilter' not in ui,
 'category shortcuts': 'NavigationTab(' in ui,
 'keyboard shortcuts': 'Key.F5' in ui and 'Key.F' in ui and 'Key.Escape' in ui,
 'scan preview chrome': 'PreviewLabel = "Library Workspace"' in ui and 'backup.IsChecked!=true' in ui and 'No changes made' not in ui,
 'only one workspace menu': plugin.count('yield return new MainMenuItem') == 1 and 'new CatalogWindow' not in plugin,
 'preview menu preserved': 'new LibraryWorkspacePreview(PlayniteApi, GetPluginUserDataPath()).Show()' in plugin,
 'no Playnite database writes': not any(x in ui for x in ('Database.Games.Update(', 'Database.RemoveFile(', 'Database.AddFile(')),
 'no new IGDB client calls': 'new IgdbReadOnly(' not in ui,
 'no user-data or journal writes': not any(x in ui for x in ('.SaveBatch(', 'File.WriteAllText(', 'File.WriteAllLines(', '.Commit(', '.MarkUndone(')),
 'recheck confirmed fields without asking for the same identity again': all(x in ui for x in (
  'recheckConfirmed = staleChoice != null && canReplanChoice', 'storedChoice.IdentityConflict == null',
  'storedChoice.CatalogId == choice.IgdbId.ToString(', 'SameDisplayText(storedChoice.Candidate,choice.CatalogTitle)',
  'uncheckedAbsence || recheckConfirmed ? WorkspaceLookupState.NotChecked',
  'row.Group == WorkspaceTaskGroup.CheckNeeded)) return row.Detail;', 'StaleChoiceKey = staleChoice')),
 'classifier remains presentation-only': 'WorkspaceTaskClassifier.Classify(state)' in ui,
}
failed = [name for name, condition in checks.items() if not condition]
for name in failed:
 print('FAIL:',name)
if failed:
 raise SystemExit(1)
print('PASS:',len(checks),'read-only Design C UX source-invariant checks; not a Playnite runtime certification.')
