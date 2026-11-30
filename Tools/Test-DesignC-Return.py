#!/usr/bin/env python3
"""After review and reload, keep exact game scope in the same workspace."""
from pathlib import Path
from workspace_source import read_workspace

ui = read_workspace(Path(__file__).resolve().parents[1])
reload = ui.split("private void ReadLocalLibrary()", 1)[1].split("private void OnMarkedChanged", 1)[0]
assert "rowsById.TryGetValue(keepFocus, out focused)" in reload
assert "currentView.Contains(focused)" in reload
assert "if (keepSelection.Contains(row.GameId) && !table.SelectedItems.Contains(row)) table.SelectedItems.Add(row);" in reload
assert "platformFilter.Items.Contains(oldPlatform)" in reload
assert "item.Marked = item.CanMark && markedIds.Contains(item.GameId);" in reload
assert "markedIds.RemoveWhere(id => !rowsById.ContainsKey(id) || !rowsById[id].CanMark);" in reload
assert reload.count("journal.AllEntries()") == 1 and "journal.Committed()" not in reload
assert "foreach(var done in result.ProcessedGameIds)markedIds.Remove(done);" in ui
assert "WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)" in ui
assert "reviewScope.Includes(x.GameId)" in ui and "chosen.Count != reviewScope.Count" in ui
assert "new LibraryWorkspacePreview(" not in ui and "new CatalogWindow(" not in ui
assert all(x not in reload for x in ("Database.Games.Update(", ".Commit(", ".SaveBatch("))
print("PASS: reload retains eligible marks, scope, filters and focus without recreating the workspace")
