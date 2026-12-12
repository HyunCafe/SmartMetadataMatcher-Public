#!/usr/bin/env python3
"""v0.5.33 interface structure/selection invariants. Static, not a WPF runtime test."""
from pathlib import Path
from workspace_source import read_workspace
r=Path(__file__).resolve().parent.parent
ui=read_workspace(r)
service=(r/'Source/WorkspaceIdentityReview.cs').read_text(encoding='utf-8-sig')
checks={
 'settings in top-right header': 'settingsButton = ActionButton("Settings", "\\uE713", ShowWorkspaceSettings);' in ui and 'trailing.Children.Add(settingsButton);' in ui,
 'no settings in scan commands': 'scanBar.Children.Add(settingsButton);' not in ui,
 'workspace is the only user flow': 'new CatalogWindow' not in ui,
 'history remains in header': 'trailing.Children.Add(ActionButton("History",' in ui,
 'scan controls fixed grouping': 'var scanBar = new StackPanel' in ui and 'var scanActions = new WrapPanel' in ui,
 'scanner separate from filters': 'scanBar.Children.Add(scanStatus);' in ui and 'var filterRow = new Grid' in ui,
 'status line no redundant banner': 'noticeFrame.Visibility = Visibility.Collapsed;' in ui,
 'settings still encrypted': 'new CatalogCredentialStore(dataPath).Save(clientId.Text, clientSecret.Password)' in ui,
 'connection test still present': 'ShowConnectionDialog(WorkspaceCatalogLookup.TestConnection);' in ui and 'result=check(id,secret,token);' in ui,
  'unified scan replaces limited scan': 'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true' in ui and 'Scan next 25 pending (review first)' not in ui,
  'standalone refresh retired': 'StartSavedRefresh' not in ui and 'VerifyFreshStrictEvidence(recheck, message => {' in ui,
 'stop reachable': 'scanOperation.Cancel()' in ui,
 'dialog uses structured columns': all(('AddColumn(results, '+x) in ui for x in ['"IGDB game"','"Platform(s)"','"Year"','"IGDB ID"']),
 'explicit dark candidate grid headers': 'results.ColumnHeaderStyle = choiceHeaderStyle;' in ui and 'choiceHeaderStyle.Setters.Add(new Setter(Control.BackgroundProperty, PanelRaised));' in ui,
 'candidate chooser not one long label': 'results.DisplayMemberPath = "Description";' not in ui and 'var results = new DataGrid' in ui,
 'results are relevance first': '.OrderByDescending(x=>x.Fit==IdentityPlatformFit.Compatible).ThenBy(x=>x.Conflict)' in service and '.ThenByDescending(x=>x.Steam).ThenByDescending(x=>x.Title).ThenByDescending(x=>x.Date)' in service,
 'exact title rank': 'match.ExactTrustedTitleEvidence && !match.AliasOnlyUnrelatedTitle' in service,
 'uncertain platform and title clearly labeled': '"Platform evidence missing"' in service,
 'platform eligibility uses structured IDs': 'WorkspaceIdentityRules.RankOptions(local,games,rejected,out incompatible)' in ui and 'CandidateOptions(input,records,rejected,out omitted)' in service and 'CatalogCore.CoversPlatforms(candidate.PlatformIds,targets)' in service,
 'never assume matching eligibility': 'Presentation order only.' in ui and 'not matching evidence' in ui,
 'never preselect fuzzy result': 'results.ItemsSource=visible;\n                results.SelectedItem=null;' in ui,
 'explicit use button': 'ActionButton("Check selected match"' in ui and 'results.SelectedItem as IdentityChoiceRow' in ui,
 'live exact verification still mandatory': 'service.FetchExact(igdbId' in ui and 'service.StageChoice(readCurrent(),' in ui,
 'identity can be forgotten separately': 'ActionButton("Forget confirmation"' in ui,
 'native undo and existing shared writer': 'WorkspaceHistoryUndo.UndoLatest(' in ui and 'WorkspaceNativeConfirmedBatch.Execute(' in ui,
 'no UI metadata or cache writes': all(x not in ui for x in ('Database.Games.Update(', 'new IgdbReadOnly(', '.SaveBatch(', '.Commit(', 'RunBatch(', 'File.WriteAllBytes(')),
 'no write service changes': 'confirmations.Forget(live.Id);' in service and 'cache.SaveBatch(new [] {record}, DateTime.UtcNow)' in service,
}
for k,v in checks.items():
 if not v: print('FAIL:',k)
if not all(checks.values()):raise SystemExit(1)
print('PASS:',len(checks),'Design C interface consolidation and identity-dialog safeguards; Windows/Playnite unverified')
