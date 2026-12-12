#!/usr/bin/env python3
"""Static Design C interaction/contrast checks. NOT a WPF or Playnite runtime test."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
plugin=(root/'Source'/'Plugin.cs').read_text(encoding='utf-8-sig')
project=(root/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')

checks={
    'text is centered vertically in grid cells':
        'wrap ? VerticalAlignment.Top : VerticalAlignment.Center' in ui,
    'cell alignment explicitly centered':
        'cellStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));' in ui,
    'row alignment explicitly centered':
        'rows.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty,VerticalAlignment.Center));' in ui,
    'status glyph and caption explicitly centered':
        ui.count('SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center)') >= 3,
    'checkbox vertically centered':
        'check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);' in ui,
    'consistent horizontal cell breathing room':
        'cellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 2, 12, 2)));' in ui,
    'space retained for long platforms':
        'table.Columns[3].Width = new DataGridLength(1.30, DataGridLengthUnitType.Star)' in ui,
    'title and suggestion preserved as independent columns':
        'AddColumn(table, "Game in Playnite", "Title", 250);' in ui and
        'AddColumn(table, "IGDB suggestion", "Candidate", 190);' in ui,
    'tooltips retain full string for clipped values':
        'style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(property)));' in ui,
    'compact status with inspector verification':
        'case WorkspaceTaskGroup.Suggestions: return "Suggested";' in ui and
        'Live check required before applying metadata' not in ui and 'detailVerification.Text = row != null && row.IdentityConflict!=null ? row.IdentityConflict' in ui,
    'single preview guidance banner':
        'noticeFrame.Visibility = recoveryBlocked || needsSetup || items.Count == 0' in ui and
        'Saved suggestions aren\'t verified changes' not in ui,
    'specific suggestion next step':
        'Scan & apply checks what IGDB can add.' in ui and 'row.Missing.Replace("; ",", ")' in ui,
    'specific alternative match next step':
        'Choose the correct release to preview available changes.' in ui,
    'singular/plural field grammar':
        'count == 1 ? " missing field" : " missing fields"' in ui,
    'no guessed verified field additions':
        '0 verified additions in this preview' not in ui and
        'Check live availability' in ui,
    'consistent button description':
        'Review changes...' in ui and
        'Open Classic to scan / apply' not in ui,
    'unnecessary caution stripped from inspector':
        'Potential only · no verified additions' not in ui,
    'contextual selection actions':
        'markMenu.IsEnabled=idle && selectedRows.Any(x=>x.CanMark && !x.Marked);' in ui and
        'unmarkMenu.IsEnabled=idle && selectedRows.Any(x=>x.CanMark && x.Marked);' in ui and
        'savedSelectionColumn.Visibility = markedIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;' in ui,
    'mark counts and hidden counts preserved':
        'outside this view' in ui and 'markedIds.Count + " saved for later"' in ui,
    'primary action disabled for empty or oversized scope':
        'bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;' in ui,
    'marks have no separate review action':
        'reviewMarksButton' not in ui and 'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true' in ui,
    'primary caption reports exact selected mode count':
        '(ReviewBeforeApplying ? "Review " : "Scan & apply ")+target+" ("+count+")"' in ui,
    'explicit preview selection separate from import':
        'private readonly HashSet<Guid> markedIds' in ui and
        'Review changes...' in ui and
        'backup.IsChecked!=true' in ui,
    'only one workspace menu entry':
        plugin.count('yield return new MainMenuItem') == 1 and 'new CatalogWindow' not in plugin,
    'opt-in workspace remains available':
        'new LibraryWorkspacePreview(PlayniteApi, GetPluginUserDataPath()).Show()' in plugin,
    'new workspace compiled':
        '<Compile Include="Source/LibraryWorkspacePreview.cs" />' in project,
    'no Playnite metadata writes':
        all(token not in ui for token in ('Database.Games.Update(', 'Database.Games.Remove(',
          'Database.AddFile(', 'Database.RemoveFile(', '.SaveBatch(', '.Commit(', '.MarkUndone(')),
    'no new live IGDB requests': 'new IgdbReadOnly(' not in ui,
    'no file-writing calls':
        all(token not in ui for token in ('File.WriteAllText(', 'File.WriteAllLines(',
          'FileStream(path, FileMode.Create')),
    'existing keyboard controls preserved':
        all(token in ui for token in ('Key.F5', 'Key.Escape', 'Key.F', 'Key.M',
          'SelectionMode = DataGridSelectionMode.Extended')),
    'field comparison above artwork':
        ui.index('Metadata preview') < ui.index('Artwork · current and suggested'),
}
for label,ok in checks.items():
    if not ok: print('FAIL:', label)
if not all(checks.values()): raise SystemExit(1)
print('PASS:', len(checks), 'read-only Design C final-polish invariants. Windows/Playnite behavior unverified.')
