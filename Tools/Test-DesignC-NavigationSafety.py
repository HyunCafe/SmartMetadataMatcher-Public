#!/usr/bin/env python3
"""Guard safe cancellation when closing the workspace or a review."""
from pathlib import Path
from workspace_source import read_workspace

src = read_workspace(Path(__file__).resolve().parents[1])
state = (Path(__file__).resolve().parents[1] / 'Source/WorkspaceReviewState.cs').read_text(encoding='utf-8-sig')
busy = src.split("private bool BusyForNavigation()", 1)[1].split("private static void AddColumn", 1)[0]
closing = src.split("window.Closing += (sender, args) => {", 1)[1].split("var root = new DockPanel", 1)[0]
review_closing = src.split("dialog.Closing += (sender, args) => {", 1)[1].split("grid = new DataGrid", 1)[0]
assert "scanning || checkingLiveFields || checkingBatchFields || nativeApplying" in busy
assert closing.index("if (!BusyForNavigation()) return;") < closing.index("args.Cancel = true;")
assert "scanOperation.Cancel();" in closing and "reviewState.Cancel();" in closing
for activity in ("FocusedFields", "BatchFields", "Import"):
    assert activity + ".Cancel();" in state
assert "if (!checkingBatchFields && !nativeApplying) return;" in review_closing
assert "args.Cancel = true;" in review_closing
assert "reviewState.Import.Cancel()" in review_closing
assert "reviewState.BatchFields.Cancel()" in review_closing
assert "noticeFrame.Visibility = recoveryBlocked || needsSetup || items.Count == 0" in src
assert "ShowWorkspaceRecoveryStatus" in src and "LegacyTitleRecovery.UndoLegacyTitleBatch" in src
print("PASS: safe close and cancellation, visible recovery guidance, legacy action remains accessible")
