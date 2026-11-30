#!/usr/bin/env python3
"""Targeted source contract: quick review navigation without changing approval.

No WPF runtime, Playnite API, credentials, or metadata writes are exercised.
"""
from pathlib import Path
from workspace_source import read_workspace
root = Path(__file__).resolve().parents[1]
ui = read_workspace(root)
click = ui.split('table.MouseDoubleClick += (sender, args) => {',1)[1].split(
    'table.PreviewMouseRightButtonDown +=',1)[0]
keys = ui.split('table.PreviewKeyDown += (sender, args) => {',1)[1].split(
    'table.MouseDoubleClick +=',1)[0]
menu = ui.split('var context = new ContextMenu();',1)[1].split('table.ContextMenu = context;',1)[0]
details = ui.split('private void UpdateInspector()',1)[1].split('private CatalogInput CurrentIdentityInput',1)[0]
focused = ui.split('private void ReviewFocusedGame()',1)[1].split(
    'private void ShowMarkedPreview(Guid focusedGameId)',1)[0]
checks = {
    'double click targets real row rather than selected stale row':
        'var hitRow = visual as DataGridRow;' in click and
        'if (hitRow == null' in click and
        'if (table.SelectedItem != current) table.SelectedItem = current;' in click,
    'double click mark is excluded':
        'if (visual is CheckBox) return;' in click and
        'clickedCell.Column == checkedColumn' in click,
    'no dialog on blank or header clicks':
        'if (hitRow == null' in click and 'if (current == null) return;' in click,
    'eligible double click reuses existing focused review':
        'reviewFocusedButton.IsEnabled' in click and 'ReviewFocusedGame();' in click and
        'ShowMarkedPreview(' not in click,
    'ineligible double click stays in inspector':
        'else UpdateInspector();' in click,
    'Ctrl Enter only uses enabled focused review':
        'args.Key == Key.Enter' in keys and
        'Keyboard.Modifiers == ModifierKeys.Control' in keys and
        'reviewFocusedButton.IsEnabled' in keys and 'ReviewFocusedGame();' in keys,
    'Ctrl M mark shortcut remains separate':
        'args.Key == Key.M' in keys and 'MarkHighlighted(true)' in keys,
    'retired details dialog replaced by inspector':
        'ShowFocusedGameDetails' not in ui and 'View game details (read-only)' not in menu and
        'detailHelp.ToolTip = row == null ? null : row.Detail;' in details,
    'inspector remains read-only and does not look up IGDB':
        'FetchExact' not in details and 'Database.Games.Update' not in details,
    'focused review continues to enforce eligibility and busy gate':
        'BusyForNavigation()' in focused and
        'row.FromSaved' in focused and 'row.CanMark' in focused and
        'OpenWorkspaceReview(new WorkspaceReviewHandoff(new[]{row.GameId}),null,row.GameId)' in focused and
        'Int64.Parse(row.CachedCatalogId,CultureInfo.InvariantCulture)' in ui,
    'context focused review unaffected':
        'reviewOne.Click += (sender,args) => ReviewFocusedGame();' in menu,
    'shortcuts documented in UI':
        'Ctrl+Enter or double-click a game: review or resolve its match' in ui,
    'no new writer or silent mark in navigation':
        all(x not in click+keys+details for x in
            ('Database.Games.Update(', 'markedIds.Add(', '.Marked = true',
             'CatalogEnrichmentWriter', 'StartNativeSingleImport(', 'StartNativeConfirmedBatch(')),
}
for name, ok in checks.items():
    if not ok: raise AssertionError(name)
print('PASS: %d quick-review navigation and preservation source guards; WPF runtime unverified' % len(checks))
