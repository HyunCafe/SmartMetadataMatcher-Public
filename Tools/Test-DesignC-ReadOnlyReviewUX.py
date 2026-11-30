#!/usr/bin/env python3
"""Protect readable approval grids and distinguish them from interactive grids."""
from pathlib import Path
from workspace_source import read_workspace

ui = read_workspace(Path(__file__).resolve().parents[1])
helper = ui.split("private static void ConfigureReadOnlyReviewGrid(", 1)[1].split(
    "private static ScrollViewer ReviewScrollViewer(", 1)[0]
approval = ui.split("private static DataGrid ApprovalFields(", 1)[1].split("private static Button ActionButton(", 1)[0]

assert "grid.PreviewMouseLeftButtonDown += preventRowSelection;" in helper
assert "grid.PreviewMouseRightButtonDown += preventRowSelection;" in helper
assert "hit != grid && !(hit is DataGridRow)" in helper
assert "if (hit is DataGridRow) args.Handled = true;" in helper
assert "grid.IsSynchronizedWithCurrentItem = false;" in helper
assert "grid.AlternatingRowBackground = Panel;" in helper
assert "GridRowTemplate()" in helper and "grid.RowStyle = rows;" in helper
assert "hoveredRow.Setters.Add(new Setter(Control.BackgroundProperty, Panel));" in helper
assert "grid.IsHitTestVisible = false" not in helper and "grid.PreviewMouseWheel" not in helper
assert "if (keyboardScroll) grid.PreviewKeyDown += ScrollReviewGrid;" in helper
assert "ConfigureReadOnlyReviewGrid(fields,true);" in approval
assert "grid.ColumnHeaderStyle = ReadableHeaders();" in helper
assert "VirtualizingPanel.SetScrollUnit(fields,ScrollUnit.Pixel);" in approval
assert 'rows.GroupDescriptions.Add(new PropertyGroupDescription("GameId"));' in approval
assert 'new Binding("Items[0].GameIdentity")' in approval
assert all(property in approval for property in ('"Field"', '"Current"', '"Igdb"', '"PlannedAction"'))
assert 'TextWrappingProperty, TextWrapping.Wrap' in ui
assert ui.count("ApprovalFields(plan.SelectMany(x=>verifiedDetails[x.GameId]).ToList(),true)") == 2
assert "ApprovalFields(verifiedDetails[selected.GameId],false)" in ui
assert "table.RowStyle = SelectableRows();" in ui
assert "var choiceRowStyle = SelectableRows();" in ui
assert "if (target != null && !target.IsSelected) table.SelectedItem=target.Item;" in ui
assert ui.count("if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;") >= 3
assert "CatalogEnrichmentWriter.ApplyOne(" not in ui and "Database.Games.Update(" not in ui
print("PASS: shared inert approval rows, wrapped exact values, keyboard scrolling, native safety gates")
