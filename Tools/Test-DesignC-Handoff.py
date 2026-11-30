#!/usr/bin/env python3
"""Verify retirement and exact selection through the retained workspace."""
from pathlib import Path
from workspace_source import read_workspace

root = Path(__file__).resolve().parents[1]
ui = read_workspace(root)
plugin = (root / "Source/Plugin.cs").read_text(encoding="utf-8-sig")
project = (root / "SmartMetadataMatcher.csproj").read_text(encoding="utf-8-sig")
workflow = (root / "Source/WorkspaceImportCoordinator.cs").read_text(encoding="utf-8-sig")
approval = ui.split("private void ShowMarkedPreview(Guid focusedGameId)", 1)[1].split(
    "private void ConfirmMarkedIdentities(", 1)[0]

assert plugin.count("yield return new MainMenuItem") == 1
assert "new LibraryWorkspacePreview(" in plugin
assert all(route not in plugin + ui for route in (
    "new CatalogWindow(", "Continue to Classic review", "Open Classic Matcher", "new PreviewWindow("))
assert all(path not in project for path in ("Source/CatalogWindow.cs", "Source/PreviewWindow.cs"))
assert all(not (root / "Source" / filename).exists() for filename in (
    "CatalogWindow.cs", "PreviewWindow.cs", "WorkspaceReturnState.cs",
))
assert "LegacyTitleRecovery.UndoLegacyTitleBatch(" in ui
assert "WorkspaceHistoryUndo.UndoLatest(" in ui
assert "WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)" in approval
assert "reviewScope.Filter(items, x => x.GameId)" in approval
assert "chosen.Count != reviewScope.Count || chosen.Any(x => !x.CanMark)" in approval
assert "Marked=reviewScope.Includes(x.GameId)" in approval
assert "WorkspaceBatchReview.Preview(all, library)" in approval
assert "WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails)" in ui
assert workflow.count("CatalogEnrichmentWriter.ApplyOne(") == 1
assert "CatalogEnrichmentWriter.ApplyOne(" not in ui
print("PASS: sole workspace entry, exact scoped approval, existing writer and legacy recovery")
