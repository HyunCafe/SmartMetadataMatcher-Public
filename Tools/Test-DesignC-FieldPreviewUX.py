#!/usr/bin/env python3
"""v0.5.59 source-only UX guards; not a substitute for WPF/Playnite runtime tests."""
from pathlib import Path
from workspace_source import read_workspace
root = Path(__file__).resolve().parents[1]
ui = read_workspace(root)
plugin = (root/'Source/Plugin.cs').read_text(encoding='utf-8-sig')
menu = plugin.split('new MainMenuItem',1)[1].split('};',1)[0]
assert 'private void EditFocusedDraft()' in ui
assert 'if (!LiveFieldPreviewMatches(selected))' in ui and 'CheckLiveFieldAvailability(()=>{' in ui and 'LiveFieldPreviewMatches(focused)) EditFocusedDraft();' in ui
assert 'WorkspaceDraftPolicy.Save(current, compared, draft, library)' in ui
assert 'if (!LiveFieldPreviewMatches(selected))' in ui
# The inspector, not the selected game table, owns the decorative preview.
a = ui.index('var proposedTitle = Label("Metadata preview · read-only"')
b = ui.index('customFields.Children.Add(fieldComparison);', a)
preview = ui[a:b]
style = ui.split('private static void ConfigureReadOnlyReviewGrid(',1)[1].split('private static ScrollViewer ReviewScrollViewer(',1)[0]
checks = {
    'editor comes before decorative grid': ui.index('editDraftButton = ActionButton("Customize metadata"') < a,
    'editor requires live evidence': 'editDraftButton.IsEnabled = !BusyForNavigation() && hasSavedId && row.IdentityConflict==null;' in ui and 'if (!LiveFieldPreviewMatches(selected))' in ui and 'WorkspaceDraftPolicy.CheckComparison(before, compared);' in ui,
    'custom editor checks prerequisite internally': 'Checks exact IGDB fields automatically.' in ui and 'CheckLiveFieldAvailability(()=>{' in ui and 'LiveFieldPreviewMatches(focused)) EditFocusedDraft();' in ui and 'ToolTipService.SetShowOnDisabled(editDraftButton, true);' in ui,
    'read-only title announces intent': 'Metadata preview · read-only' in preview,
    'comparison does not accept text edits': 'IsReadOnly = true' in preview,
    'only comparison row clicks suppressed': 'if (hit is DataGridRow) args.Handled = true;' in style,
    'click interception stops at grid': 'hit != grid' in style and 'ConfigureReadOnlyReviewGrid(fieldComparison,true);' in preview,
    'both pointer buttons covered': 'grid.PreviewMouseLeftButtonDown += preventRowSelection;' in style and 'grid.PreviewMouseRightButtonDown += preventRowSelection;' in style,
    'scrollbars not suppressed globally': 'fieldComparison.IsHitTestVisible = false' not in preview and 'fieldComparison.PreviewMouseWheel' not in preview,
    'preview cells nonfocusable': 'cells.Setters.Add(new Setter(UIElement.FocusableProperty, false));' in style,
    'preview rows nonfocusable': 'rows.Setters.Add(new Setter(UIElement.FocusableProperty, false));' in style,
    'main game selection preserved': 'table.SelectionChanged += (sender, args) => {if (!restoringSelection) UpdateScanControls();};' in ui,
    'main right-click menu remains': 'table.PreviewMouseRightButtonDown += (sender,args) =>' in ui and 'table.ContextMenu = context;' in ui,
    'no accidental addition of Playnite write': all(x not in ui for x in ('api.Database.Games.Update(', 'CatalogEnrichmentWriter.ApplyOne(', 'CatalogEnrichmentWriter.UndoLast(', 'new IgdbReadOnly(')),
    'still uses existing session-only draft': 'reviewState.SaveDraft(selected.GameId, saved);' in ui,
    'workable importer clearly named': 'Review changes...' in ui and
        'StartNativeSingleImport(chosen,plan,dialog' in ui and
        'StartNativeConfirmedBatch(chosen,plan,dialog' in ui,
    'no stale Classic-only import claim': 'imports still use Classic' not in ui,
    'direct named command in Extensions without a one-item submenu':
        'Description = "Smart Metadata Matcher..."' in menu and 'MenuSection = "@"' in menu
        and 'read-only' not in menu.lower() and 'new LibraryWorkspacePreview(' in menu and '.Show()' in menu,
}
fail = [name for name, value in checks.items() if not value]
if fail: raise SystemExit('FAIL: '+', '.join(fail))
print('PASS:', len(checks), 'field-preview and draft-entry UX source guards; verify pointer behavior in Windows/Playnite')
