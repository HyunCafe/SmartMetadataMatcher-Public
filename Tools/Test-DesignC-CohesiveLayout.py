#!/usr/bin/env python3
"""v0.5.67 coordinated Design C presentation checks, not WPF runtime tests."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parents[1]
s=read_workspace(root)
show=s.split('internal void Show()',1)[1].split('private void SafeReload()',1)[0]
review=s.split('private void ShowMarkedPreview(Guid focusedGameId)',1)[1].split('// Native multi-game import:',1)[0]
history=s.split('private void ShowHistoryPreview()',1)[1]
checks={
 'selection tray has no processing action':
    'reviewMarksButton' not in show and 'markControls.Children.Insert(0,markTraySummary);' in show,
 'selection and processing share a bottom-docked action bar':
    all(x in show for x in ('taskCard.Child=scanBar;', 'actionRow.Children.Add(markControls);',
         'Grid.SetColumn(scanActions,1); actionRow.Children.Add(scanActions);', 'scanBar.Children.Add(actionRow);',
         'DockPanel.SetDock(taskCard, Dock.Bottom); root.Children.Add(taskCard);')) and
    show.index('root.Children.Add(taskCard);') < show.index('root.Children.Add(workspaceContent);') and
    'header.Children.Add(taskCard);' not in show and 'listLayout.Children.Add(tray);' not in show,
 'review option precedes primary action and stop remains in same bar':
    show.index('scanActions.Children.Add(reviewBeforeApplying);') < show.index('scanActions.Children.Add(automaticScanButton);') and
    'scanActions.Children.Add(cancelScanButton);' in show and 'scanBar.Children.Add(scanStatus);' in show,
 'marks hidden on results and disabled while busy':
    'markControls.Visibility=ShowingScanResults ? Visibility.Collapsed : Visibility.Visible;' in s and
    'markControls.IsEnabled=idle;' in s,
 'marking and review still distinct':
    'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true' in show and 'MarkHighlighted(true)' in show,
 'one-game primary review remains scoped':
    'ReviewFocusedGame' in show and 'WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)' in review,
 'game action card is above comparison':
    show.index('detail.Children.Add(nextCard);') < show.index('var proposedTitle = Label('),
 'existing live-check and draft handlers retained':
    '() => reviewState.FocusedFields.Cancel()' in show and 'CheckLiveFieldAvailability(()=>{' in s and 'EditFocusedDraft);' in show,
 'secondary match controls grouped':
    'Header = "Game actions"' in show and 'manageBody.Children.Add(identityActions);' in show,
 'identity control methods are unchanged and redundant refresh retired':
    'StartSavedRefresh' not in s and all(x in show for x in ('ShowIdentitySearch);','StartConfirmIdentity);','ForgetFocusedIdentity);','ToggleFocusedIgnore);')),
 'review dialog separates preparation from approval':
    all(x in review for x in ('preparationActions.Children.Add(confirmBatchIdentitiesButton);','preparationActions.Children.Add(liveCheckButton);','preparationActions.Children.Add(detailsButton);','decisionActions.Children.Add(chosen.Count == 1 ? nativeApplyButton : nativeBatchButton);')),
 'final approval stays in the workspace':
    'Review changes...' in review and 'backup.IsChecked!=true' in s and 'new CatalogWindow' not in review,
 'one-item review does not fill an oversized empty grid':
    'grid.MaxHeight = 105;' in review and 'FitWindow(dialog, singleGameReview ? 880 : 1050, singleGameReview ? 350 : 600, 570, 320);' in review,
 'History conditional undo still accessible':
    'UndoLatestFromHistory(dialog)' in history and 'UndoSelectedFromHistory(dialog,grid)' in history,
 'History visibility options are view-only':
    'ChangeHistoryVisibility(grid,true,refreshHistoryView)' in history and 'ChangeHistoryVisibility(grid,false,refreshHistoryView)' in history and 'journal.AllEntries()' in history,
 'no direct Playnite writes introduced':
    all(x not in s for x in ('Database.Games.Update(','.SaveBatch(','.MarkUndone(','.Commit(')),
}
fail=[k for k,v in checks.items() if not v]
for x in fail:print('FAIL:',x)
if fail:raise SystemExit(1)
print('PASS:',len(checks),'cohesive layout and unchanged navigation/write-boundary source checks; runtime unverified')
