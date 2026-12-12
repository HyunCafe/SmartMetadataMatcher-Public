#!/usr/bin/env python3
"""Stage 5 UI wiring checks; not a Playnite or WPF runtime test."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent.parent


def check(root):
    def read(name):
        return (root / 'Source' / name).read_text(encoding='utf-8-sig')
    auto = read('LibraryWorkspacePreview.Automatic.cs')
    board = read('LibraryWorkspacePreview.Review.cs')
    matrix = read('LibraryWorkspacePreview.ReviewMatrix.cs')
    ui = read('LibraryWorkspacePreview.cs')
    scan = read('LibraryWorkspacePreview.Scan.cs')
    history = read('LibraryWorkspacePreview.History.cs')
    settings = scan.split('private void ShowWorkspaceSettings()',1)[1].split('private void ShowIgdbSettings()',1)[0] if 'private void ShowWorkspaceSettings()' in scan else ''
    worker = read('AutomaticScanOperation.cs')
    identity = read('WorkspaceIdentityReview.cs')
    cache = read('CatalogScanCache.cs')
    policy = read('WorkspaceRefreshPolicy.cs')
    contract = read('WorkspaceReviewContract.cs')
    confirmation = identity.split('internal void Confirm(CatalogInput live,')[1].split('internal void Forget')[0]
    choice = identity.split('internal void StageChoice(')[1].split('internal void Confirm(CatalogInput live,')[0]
    importer = read('WorkspaceNativeSingleImport.cs')
    lookup = read('WorkspaceCatalogLookup.cs')
    batch_choices=board.split('private void ConfirmWorkspaceChoices(',1)[1].split('private void SearchWorkspaceMatch(',1)[0]
    checks = {
        'shown recommendations use the visible set and preserve explicit choices':
            'shownReviewGames.Where(g=>g.CanChoose && !g.DiscoveryIncomplete && g.PendingChoice==null' in board and
            'ConfirmWorkspaceChoices(games,games.ToDictionary(g=>g.Id,g=>g.Choices.Single(c=>c.IsSuggested).Record))' in board,
        'inline comparison edits invalidate approval and rebind the normal draft':
            'ToggleReviewedField(((Button)sender).DataContext as ReviewGame,label)' in matrix and
            'reviewState.SaveDraft(game.Id,WorkspaceDraftPolicy.Save(input,game.Comparison,draft,library))' in board and
            'reviewBackup.IsChecked=false;' in board.split('private void ToggleReviewedField',1)[1].split('private void CustomizeWorkspaceReview',1)[0],
        'shortcuts target the current page and F5 respects pending work':
            '!ShowingScanResults ? search : null' in ui and
            'args.Key == Key.F5 && !ShowingScanResults && !BusyForNavigation()' in ui and
            'reviewSearch.IsKeyboardFocusWithin' in ui,
        'Playnite game menu passes only clicked game IDs to the workspace':
            'a.Games.Select(game => game.Id)' in read('Plugin.cs') and '.Show(ids)' in read('Plugin.cs') and
            'if (initialSelection != null) SelectFromPlaynite(initialSelection);' in ui and
            'table.SelectedItems.Clear();' in ui and 'Where(x => ids.Contains(x.GameId))' in ui,
        'result inspection preserves compatible filters and stays out of next steps':
            'if (!InScope(row, scope.SelectedIndex))' in auto and
            'if (!table.Items.Contains(row)) search.Clear();' in auto and
            'row.Action == ResultAction.None && current.ContainsKey(row.GameId)' in auto,

        'provider facts are bound when a strict discovery proof is created': 'record.ProviderFacts=CatalogSmartResolver.DecisionFacts(input,game,match.CollectionId,match.BaseReleaseId)' in lookup and 'CatalogId,Candidate,ScannedUtc,ProviderFacts' in cache,
        'changed facts route to existing bounded rediscovery before field comparison': 0 <= worker.find('!item.Saved.MatchesProviderFacts(input,exact)') < worker.find('WorkspaceRefreshPolicy.InvalidateMachineProof(input,item.Saved)') < worker.find('pending.Enqueue(item);',worker.index('WorkspaceRefreshPolicy.InvalidateMachineProof(input,item.Saved)')) < worker.find('WorkspaceLiveComparison.Build(input,exact,id,exact.Name)'),
        'prior policy negative availability cannot suppress machine requalification': 'saved.HasCurrentPolicyBinding()' in worker and 'cached.HasCurrentPolicyBinding()' in ui,
        'reviewed strict route checks exact decision facts and fresh winner': 'if (reusedProof && !review.MatchesProviderFacts(approvedIdentity,exact)) reusedProof=false;' in importer and 'CatalogSmartResolver.DecisionFacts(approvedIdentity,resolved.Game,resolved.CollectionId,resolved.BaseReleaseId)!=' in importer,

        'confirmation uses the shared exact platform gate': 'WorkspaceIdentityRules.MatchesExact(live,id,expectedTitle,exact)' in confirmation and '!CatalogCore.CoversPlatforms(exact.PlatformIds,platforms)' in identity,
        'correction validates before discarding previous choice': 'confirmChoice &&' in choice and choice.index('WorkspaceIdentityRules.MatchesExact') < choice.index('cache.SaveBatch') < choice.index('confirmations.Confirm') < choice.index('confirmations.Forget'),
        'durable conflict blocks stale write plans': 'record.IdentityConflict!=null' in contract and 'saved.IdentityConflict!=expected.IdentityConflict' in cache and 'rejected.StrictBinding=null' in policy,
        'durable recovery precedes field preparation in both scan modes': 'ExpectedConfirmation=confirmations.Get(row.GameId)' in auto and 'CatalogConfirmedIdentities.SameDecision(item.ExpectedConfirmation,choice)' in worker and 'cache.RecoverConfirmedIdentity(input,item.RecoveryPrior,item.ExpectedConfirmation,' in worker and 'cache.RecoverConfirmedIdentity(input,stored,choice,exact,DateTime.UtcNow,token,journal)' in lookup and worker.index('cache.RecoverConfirmedIdentity(') < worker.index('WorkspaceLiveComparison.Build(input,exact,id,exact.Name)') and 'x.CanAutoScan && x.CanReplanChoice' in scan,
        'same exact response renews field-only stale confirmed choice': 'ScheduleConfirmedRecovery(item,choice,stored,ready);' in worker and 'conflict=item.Saved.IdentityConflict;' in worker and 'WorkspaceRefreshPolicy.RefreshProtected(input,target,exact,nowUtc)' in cache and 'client,exact,false,persistence' in worker,
        'identity rejection precedes write': 0 <= worker.find('WorkspaceIdentityRules.ExactConflict(input,id,item.Saved.Candidate,exact)') < worker.find('WorkspaceNativeSingleImport.ExecuteCore') and 'cache.ReplaceCheckedIdentity(input,item.Saved,rejected' in worker,

        'bounded recovery reuses existing discovery and write path': 'while (ready.Count>0 || pending.Count>0)' in worker and 'if (scan==null && !WorkspaceRefreshPolicy.PreserveChoice' in worker and 'ready.Clear();' in worker and 'item.Saved=rejected;' in worker and worker.count('WorkspaceNativeSingleImport.ExecuteCore')==1,
        'first wave is bounded, later waves share one persistence owner': 'int nextWaveSize=CatalogScanCheckpoint.DefaultInterval;' in worker and 'nextWaveSize=IgdbReadOnly.ExactPageSize;' in worker and 'cache=persistence.Cache;' in worker and 'sharedCache:cache' in worker and worker.count('cache.CompactPending(')==1,
        'incomplete provider record cannot become durable conflict': 0 <= worker.find('!WorkspaceIdentityRules.HasComparableIdentity(exact,id)') < worker.find('cache.ReplaceCheckedIdentity(input,item.Saved,rejected'),
        'conflicts enter named scope without overriding protected choices': 'Group != WorkspaceTaskGroup.NotFound;' in ui and 'platformConflicts.Add(item);' in worker and 'saved.Queries == "Confirmed exact IGDB ID"' in policy and 'ForProtectedReview(result,input,conflict)' in worker,
        'protected conflict remains review and opens identity search on selection': 'result.ForIdentityReview(input,reason+" Saved choice retained.");' in worker and 'OpenWorkspaceReview(new WorkspaceReviewHandoff(ids),lastAutomaticResult.IdentityAlternatives,id,lastAutomaticResult)' in auto and all(x not in worker.split('private static void ForProtectedReview')[1].split('private static bool SameLookupSnapshot')[0] for x in ('ExecuteCore','SaveBatch','Confirm(','Forget(','Discover(','Fetch')),
        'prepared review leads skip duplicate search and retain exact explicit choice': 'leads.TryGetValue(item.GameId,out options)' in board and 'OpenWorkspaceReview(new WorkspaceReviewHandoff(ids),lastAutomaticResult.IdentityAlternatives,id,lastAutomaticResult)' in auto and 'returned=preparedAlternatives;' in ui and 'WorkspaceIdentityRules.RankOptions(local,games,rejected,out incompatible)' in ui and 'CandidateOptions(input,records,rejected,out omitted)' in identity and 'service.FetchExact(igdbId' in ui,
        'same scope for count and authorization': 'int selectedCount=ScanCount(WorkspaceScanScope.SelectedGames);' in scan and ').ToList() : AutomaticScope(expectedScope);' in auto,
        'scope remains bounded and explicit': 'x.CanAutoScan && x.MissingMask!=0' in auto and 'ScopedIds(eligible,requestedScope)' in auto and 'rows.Count>WorkspaceReviewHandoff.MaximumSelectedGames' in auto and 'WorkspaceScanSelection.ForScope(eligible.Select(x=>x.GameId),requestedScope,shown,markedIds,' in scan,
        'scope cannot widen during reload': 'expectedIds.SetEquals(rows.Select(x=>x.GameId))' in auto and auto.index('expectedIds.SetEquals') < auto.index('AutomaticScanOperation.Authorize'),
        'both modes share current selection': 'var pending=PendingScope(requestedScope);' in scan and 'return ScopedIds(items.Where(x=>x.Group==WorkspaceTaskGroup.CheckNeeded || (x.CanAutoScan && x.CanReplanChoice))' in scan and 'case WorkspaceScanScope.MarkedGames: selected=marked; break;' in read('WorkspaceScanSelection.cs') and 'case WorkspaceScanScope.CurrentView: selected=shown; break;' in read('WorkspaceScanSelection.cs'),
        'results stay in workspace with explicit readable selection': 'scanResultView.Child=root;' in auto and 'workspaceColumns.Visibility=Visibility.Collapsed;' in auto and 'list.ItemContainerStyle=ResultRowStyle();' in auto and 'rowText.SetValue(TextBlock.ForegroundProperty,Text);' in auto and 'Next steps (' in auto and 'All outcomes (' in auto and 'Back to library' in auto,
        'no new scans with hidden scope': 'bool idle=!BusyForNavigation() && !ShowingScanResults;' in scan and 'bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;' in scan and 'if (BusyForNavigation() || (ShowingScanResults && !retryId.HasValue)) return;' in auto,
        'technical checks optional and draft auto-checks': 'nextBody.Children.Add(editDraftButton);' in ui and 'Header="Field comparison"' in ui and 'CheckLiveFieldAvailability(()=>{' in ui and 'LiveFieldPreviewMatches(focused)) EditFocusedDraft();' in ui,
        'global scope disclosed': 'entire eligible library, regardless of filters' in scan and 'It checks compatible alternatives when a saved match conflicts.' in auto,
         'direct scan actions share optional review mode': 'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true' in ui and 'Content="Review first"' in ui and 'reviewMarksButton' not in ui+scan and 'scanAllPendingButton' not in ui+scan and 'if (!ReviewBeforeApplying) {StartAutomaticScan(null,requestedScope);return;}' in scan,
        'manual review captures scope without widening': 'var handoff=new WorkspaceReviewHandoff(selected);' in scan and 'StartDirectScan(pending, ()=>OpenScopedReview(handoff),requestedScope);' in scan and 'OpenWorkspaceReview(handoff,reviewDiscoveryLeads,Guid.Empty)' in scan and 'scope.Filter(items,x=>x.GameId)' in board and 'selected.Any(id=>!pending.Contains(id))' in scan,
        'manual discovery continues only on complete success': 'if (!wasCanceled && stoppedReason==null && finished==inputs.Count && continueReview!=null && window.IsVisible)' in scan and 'continueReview();' in scan and 'No metadata is written without separate itemized approval.' in ui,
        'manual review remains explicitly approved': 'PrepareReviewSelection(reviewScope, chosen, null);' in ui and 'WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails)' in ui and 'backup.IsChecked!=true' in ui,
        'focused review cannot widen to marked games': 'private void ShowMarkedPreview(Guid focusedGameId)' in ui and 'ShowMarkedPreview(null)' not in ui+auto,
        'result reachable after closing review': 'ShowLastAutomaticResult' in ui and 'lastAutomaticResult=result;' in auto and 'ShowAutomaticResult(lastAutomaticResult,lastAutomaticScopeCount)' in auto,
        'result selection retained and current eligibility checked': 'lastAutomaticSelection=selected.GameId' in auto and 'review && row.CanMark && row.FromSaved && lastAutomaticResult!=null' in auto and 'OpenWorkspaceReview(new WorkspaceReviewHandoff(ids)' in auto and 'table.ScrollIntoView(row)' in auto,
        'progress covers real outcomes': '(Applied+Unchanged+Exceptions.Count+NoCatalogMatch.Count+CouldNotCheck.Count+RecoveryRequired.Count)' in worker and worker.count('progress(result.Progress(scope.Count,') == 5,
        'cancel feedback cannot be overwritten by automatic progress': 'if (!token.IsCancellationRequested) scanStatus.Text=message;' in auto and 'Stopping at the next safe boundary. Completed updates are kept.' in ui,
        'field availability and writer share the same plan': 'new WorkspaceFieldPlan(exact,' in importer and 'new WorkspaceFieldPlan(catalog,' in read('CatalogEnrichmentWriter.cs') and 'new WorkspaceFieldPlan(exact,' in read('WorkspaceLiveComparison.cs'),
        'unavailable fields and incomplete checks are visible': 'result.NoChange(input,comparison.UnavailableFields)' in worker and 'result.NotChecked(input,"Identity check:' in worker and 'result.NoChangeDetails.Select' in auto and 'result.CouldNotCheck.Select' in auto,
        'provider failure cannot persist incomplete proof': 'incomplete.ProviderCheckIncomplete=true;' in read('CatalogSmartResolver.cs') and 'match.ProviderCheckIncomplete ||' in read('CatalogCore.cs') and lookup.index('if (match.ProviderCheckIncomplete)') < lookup.index('checkpoints.Add(record, DateTime.UtcNow)') and 'outcome.FailedProviderInput=input;' in lookup,
        'uncertain commit accounted separately and aborts': 'catch (ImportWriteOutcomeUnknownException ex)' in worker and 'result.NeedsRecovery(input,ex.Message);' in worker and 'throw; // never retry an uncertain commit' in worker and 'RecoveryRequired.Count' in worker and 'ResultAction.Recovery' in auto and 'throw new ImportWriteOutcomeUnknownException' in importer,
        'exact provider page failure does not become review': 'if (!IgdbReadOnly.IsProviderReadFailure(ex)) throw;' in worker and 'result.NotChecked(failed.Input,' in worker,
        'result reports actual journaled changes': 'result.UpdatedEntries.Add(outcome.Entry)' in worker and 'ChangedFields(entry)' in auto,
        'all missing fields are considered; no retired field facet': 'missingFilter' not in ui+scan+auto and 'VisibleInMissingScope(row.MissingMask' not in ui and 'x.CanAutoScan && x.MissingMask!=0' in auto,
        'no duplicate standalone scan or refresh entry points': all(x not in ui+scan+auto for x in ('StartSavedRefresh','private void StartDirectScan()','Check marked matches for automatic verification','Scan next 25 pending','ShowFocusedGameDetails','selectionSummary')),
        'customization automatically verifies and retains cancel': 'CheckLiveFieldAvailability(()=>{' in ui and 'cancelFieldCheckButton.Visibility = checkingLiveFields ? Visibility.Visible : Visibility.Collapsed;' in ui and 'reviewState.FocusedFields.Cancel()' in ui,
        'metadata comparison consolidated into customization': 'customFields.Children.Add(fieldComparison);' in ui and 'detail.Children.Add(fieldComparison);' not in ui,
        'secondary controls do not crowd default header': 'ActionButton("Advanced"' not in ui and 'ActionButton("Settings", "\\uE713", ShowWorkspaceSettings)' in ui and 'ActionButton("History", "\\uE81C", ShowHistoryPreview)' in ui,
        'maintenance and diagnostics are gated behind settings': all(x in settings for x in ('if (BusyForNavigation()) return;', '()=>open(ShowIgdbSettings)', '()=>open(StartFullRescan)', '()=>open(SafeReload)', '()=>open(ExportWorkspaceDiagnostics)', '()=>open(ShowWorkspaceShortcuts)', 'dialog.ShowDialog()==true && selected!=null && !BusyForNavigation()')) and 'DiagnosticExport.Run(api)' not in ui,
        'legacy undo lives in History and uses existing protected handler': 'LegacyTitleRecovery.UndoLegacyTitleBatch' not in ui and 'File.Exists(Path.Combine(dataPath,"rename-journal-v1.log"))' in history and 'LegacyTitleRecovery.UndoLegacyTitleBatch(api,window,new RenameJournal(dataPath),dataPath)' in history and 'finally {reviewState.Import.Complete(); SafeReload();}' in history,
        'recovery remains accessible if history fails to load': 'ActionButton("Recovery status"' in history and 'ShowWorkspaceRecoveryStatus();' in history.split('"History could not be loaded");',1)[-1] and 'Open History' in ui,
        'ignored filter does not introduce a separate state': 'case 6: return group == WorkspaceTaskGroup.Ignored;' in read('WorkspaceTaskClassifier.cs') and 'onlyIgnoredView' not in ui+auto and 'scope.SelectedIndex = ImproveView;' in ui and 'scope.SelectedIndex=AllGamesView;' in auto and 'ShowIgnoredGames()' not in ui,
        'no duplicate context history or misleading status': 'openHistory.Click' not in ui and 'No changes made' not in ui and 'chooseIdentity.Visibility=NeedsManualIdentity(item) ? Visibility.Collapsed : Visibility.Visible;' in ui,
        'default actionable queue uses actual automatic eligibility': 'NavigationTab("To improve", Text, ImproveView, out metricImprove)' in ui and 'scope.SelectedIndex = ImproveView;' in ui and 'WorkspaceTaskClassifier.InView(row.Group, row.MissingMask != 0, row.CanAutoScan, selectedIndex)' in ui and 'case 0: return canAutoScan && hasGaps;' in read('WorkspaceTaskClassifier.cs') and 'x.CanAutoScan && x.MissingMask!=0' in auto,
        'completed and unavailable states remain inspectable': all(x in read('WorkspaceTaskClassifier.cs') for x in ('case 3: return group == WorkspaceTaskGroup.Updated || (group == WorkspaceTaskGroup.NoNewInformation && !hasGaps);','case 4: return group == WorkspaceTaskGroup.NotFound ||','case 5: return true;')) and 'Header = "Status"' in ui and 'return "Complete";' in ui,
        'visible marks tri-state and bounded': 'Header = markShownCheck' in ui and 'IsThreeState=true' in ui and 'visibleMarked == visible.Count ? (bool?)true : null' in ui and 'MarkShown(visible.Any(x=>!x.Marked));' in ui and 'CanAddMarks(markedIds.Count, shown.Count)' in ui and 'Where(x => x.CanMark && x.Marked != mark)' in ui,
        'saved selections never silently change scope': 'scanScope' not in ui+scan+auto and 'StartSelectedWorkflow(WorkspaceScanScope.MarkedGames)' in ui and 'markedIds.Clear();' in ui and 'if (view != null && view.Contains(revised))' in ui,
        'direct selected scope is bounded to visible eligible rows': 'selected=highlighted.Intersect(shown); break;' in read('WorkspaceScanSelection.cs') and 'allowed.Contains(id)' in read('WorkspaceScanSelection.cs') and 'Highlighted().Select(x=>x.GameId)' in scan,
        'both buttons explicitly choose their own scope': 'StartSelectedWorkflow(WorkspaceScanScope.SelectedGames)' in ui and 'StartSelectedWorkflow(WorkspaceScanScope.CurrentView)' in ui and 'ScanActionLabel(WorkspaceScanScope.SelectedGames,selectedCount)' in scan and 'ScanActionLabel(WorkspaceScanScope.CurrentView,visibleCount)' in scan,
        'reload preserves selected visible IDs before exact scope comparison': 'var keepSelection = new HashSet<Guid>(Highlighted().Select(x=>x.GameId));' in ui and 'if (keepSelection.Contains(row.GameId) && !table.SelectedItems.Contains(row)) table.SelectedItems.Add(row);' in ui and 'expectedIds.SetEquals(rows.Select(x=>x.GameId))' in auto,
        'selection updates counts and no hidden scope switch': 'if (!restoringSelection) UpdateScanControls();' in ui and 'scanScope' not in ui+scan+auto and 'bool visibleReady=idle && visibleCount>0 && visibleCount<=limit;' in scan,
        'default footer hides saved selection controls until needed': 'markedScanButton.Visibility=markedIds.Count>0 ? Visibility.Visible : Visibility.Collapsed;' in scan and 'savedSelectionColumn.Visibility = Visibility.Collapsed;' in ui and 'markControls.Children.Add(automaticResultButton);' in ui,
        'no permanent bulk menu; triage remains selected and guarded': 'ActionButton("Bulk actions"' not in ui and 'ignoreSelected.Click+=(sender,args)=>SetHighlightedIgnored(true);' in ui and 'restoreSelected.Click+=(sender,args)=>SetHighlightedIgnored(false);' in ui and 'selected.Any(x => ignore ?' in ui and 'WorkspaceIgnoreDecision.SetMany(dataPath,' in ui,
        'resolved scan marks retired without scope widening': 'markedIds.ExceptWith(result.NoChangeDetails.Select(x=>x.Key))' in auto and 'markedIds.ExceptWith(result.UpdatedEntries.Where(x=>!omitted.Contains(x.GameId))' in auto and 'var omitted=new HashSet<Guid>(result.FieldWarnings.Select(x=>x.Key))' in auto,
        'review result diagnostics disclosed on demand': 'ReviewEvidence[input.Id]=match.Reason;' in worker and 'result.IdentityAlternatives[input.Id]=match.ReviewLeads;' in worker and 'Header="Check details"' in auto and 'evidencePanel.IsExpanded=false' in auto,
        'catalog absence needs completed evidence and is not a decision or write':
            'HasRecentNoCompatibleMatch' in cache and 'match.NoCompatibleMatch' in lookup and
            'cache.ReplaceCheckedIdentity(input,item.Saved,checkedRecord' in worker and
            'ResultAction.None' in auto and 'Catalog limits' in ui,
        'retry is authorized for only the selected incomplete game':
            'new HashSet<Guid>{retryId.Value}' in auto and 'previous.CouldNotCheck.Any(row=>row.Key==retryId.Value)' in auto and
            'previous.ReplaceIncomplete(retryId.Value,result)' in auto and 'case ResultAction.Recovery: ShowHistoryPreview();' in auto,
        'workbench saves explicit matching choice before field preparation':
            board.index('WorkspaceIdentityRules.ExactConflict(current,candidate.Id,candidate.Name,record)') <
            board.index('service.StageChoice(current,item.CachedCatalogId') <
            board.index('BindWorkspaceFields(game,ReviewLibraryGame(game.Id),exact[chosen[game.Id].Id],cache)'),
        'workbench approval is backed up and has the exact selected games visible':
            'if (reviewView != ReviewView.Selected)' in board and 'if (reviewBackup.IsChecked!=true) return;' in board and
            'g.Stage == ReviewStage.Ready && g.Included' in matrix and
            'shownReviewGames = finalReview ? SelectedWorkspaceChanges()' in matrix and
            'reviewSearchBox.Visibility = finalReview ? Visibility.Hidden' in matrix and
            'SetEquals(reviewGrid.Items.Cast<ReviewGame>())' in board and 'g.Snapshot.Matches(api.Database.Games[g.Id])' in board and
            'selected.ToDictionary(g=>g.Id,g=>g.Fields),()=>reviewBackup.IsChecked==true' in board and
            'if (approveInline==null ? !ConfirmWorkspaceBatch(reviewOwner,plan,verifiedDetails) : !approveInline()) return;' in ui and
            ui.index('frozen=WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails);') <
            ui.index('!approveInline()) return;') < ui.index('WorkspaceNativeConfirmedBatch.Execute(api,dataPath,frozen,ScanInput,'),
        'matrix uses extended highlight separate from approval':
            'SelectionMode = DataGridSelectionMode.Extended' in matrix and
            'if (!grid.SelectedItems.Contains(row.Item)) grid.SelectedItem = row.Item;' in matrix and
            'g.Stage == ReviewStage.Ready && g.Included' in matrix and
            'reviewGrid.SelectedItems.OfType<ReviewGame>()' in board,
        'ranked choices are pending and not import permission':
            'picker.SetBinding(Selector.SelectedItemProperty,new Binding("PendingChoice")' in matrix and
            'game.PendingChoice=option' in board and
            'ConfirmWorkspaceChoices(games,games.ToDictionary(g=>g.Id,g=>g.PendingChoice.Record))' in board and
            'service.ReadFieldPages(chosen.Values.Select(c=>c.Id)' in board and
            'snapshots[game.Id].Matches(api.Database.Games[game.Id])' in batch_choices and
            batch_choices.index('!snapshots[game.Id].Matches(api.Database.Games[game.Id])') <
            batch_choices.index('WorkspaceIdentityRules.ExactConflict(current,candidate.Id,candidate.Name,record)') <
            batch_choices.index('service.StageChoice(current,item.CachedCatalogId') <
            batch_choices.index('BindWorkspaceFields(game,ReviewLibraryGame(game.Id)') and
            'WorkspaceNativeConfirmedBatch.Execute(' not in batch_choices and 'StartNativeConfirmedBatch(' not in batch_choices,
        'recommendation dropdown retains implicit theme and visible lead':
            'picker.SetBinding(UIElement.VisibilityProperty,new Binding("HasChoicePicker") {Converter=new BooleanToVisibilityConverter()})' in matrix and
            'var pickerStyle=new Style(typeof(ComboBox))' not in matrix and 'new Binding("EvidenceLabel")' in matrix and
            'ReviewText("LeadDetail",11,Muted)' in matrix and 'new Condition(new Binding("PendingChoice"),null)' in matrix and 'choiceCell.AppendChild(lead)' in matrix,
        'row actions use the exact review workflow or open search and retry':
            'new RoutedEventHandler(ActivateReviewRow)' in matrix and
            'ChooseWorkspaceMatch(game,ReviewLibraryGame(game.Id),game.Choices[0].Record)' in matrix and
            'case WorkspaceReviewAction.Search:' in matrix and 'case WorkspaceReviewAction.Check:' in matrix and
            'ShowReviewInspector(game);' in matrix and
            'return game.ManualSearchLeads ? game.Leads : CatalogSmartResolver.ReviewReleaseLeads' in board and
            'game.VerifiedLeadId=CatalogCore.CanAutoPlan(match) ? match.Game.Id : 0;' in board,
        'find and suggest reuses explicit choices and targets incomplete discovery':
            'games.Where(g=>g.PendingChoice==null && CanDiscoverReviewChoice(g)' in board and
            '(!g.CanChoose || g.DiscoveryIncomplete)' in board and  'FindReviewChoices(discover,games)' in board and
            'ChooseSupportedSuggestions(games)' in board and 'This search did not save identities or import metadata.' in board and
            'game.Choices.FirstOrDefault(c=>c.IsSuggested)' in board,
        'incomplete discovery remains a check, not a forced match':
            'incompleteIds.Contains(x.GameId) && x.CanAutoScan' in board and
            'Stage=incomplete || NativeIdentityReady(item) ? ReviewStage.Check : ReviewStage.Match' in board and
            'RetryResultAction(ReviewLibraryGame(gameId))==ResultAction.Retry' in auto,
        'matrix selection changes immediately invalidate backup acknowledgment':
            'UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged' in matrix and
            'game.SelectionChanged = ReviewInclusionChanged' in matrix and
            'reviewBackup.IsChecked = false;' in matrix.split('private void ReviewInclusionChanged()', 1)[1].split('private void ', 1)[0],
        'review action colors follow enabled and primary state':
            'var foreground = enabled ? (primary ? Background : Text) : Muted;' in matrix and
            'button.Content = IconLabel(glyph, label, foreground);' in matrix and
            'SetReviewAction(reviewConfirmChoices' in matrix and 'SetReviewAction(reviewApply' in matrix,
        'import selection only appears for ready proposals':
            'check.SetBinding(UIElement.VisibilityProperty, new Binding("CanInclude")' in matrix and
            'reviewGrid.Columns[0].Visibility = eligible.Count != 0' in matrix and
            'public bool CanInclude { get { return Stage == ReviewStage.Ready; } }' in board,
        'confirmed batch reports actual outcomes and advances only to ready proposals':
            'reviewGames.Count(g=>g.Stage==ReviewStage.Check || g.Stage==ReviewStage.Match)' in batch_choices and
            'WorkspaceReviewMatrix.ConfirmationSummary(games.Count,accepted.Count,ready,complete,outstanding)' in batch_choices and
            'if (ready>0)' in batch_choices and 'reviewView=ReviewView.Ready;' in batch_choices and
            'WorkspaceReviewMatrix.NextInstruction(' in matrix and 'reviewDone.Visibility=' in matrix,
        'partial writes stay in review until all requested fields are resolved':
            'if (result.Unfinished.TryGetValue(game.Id, out problem))' in board and
            'RequireWorkspaceRecheck(game, updated ? "Updated in Playnite · " + problem : problem);' in board and
            'else if (result.ProcessedGameIds.Contains(game.Id))' in board and
            'with artwork unavailable' in board and 'not attempted' in board,
        'automatic artwork omissions offer inspection of the affected game':
            'warnings=result.FieldWarnings.ToDictionary(row=>row.Key,row=>row.Value)' in auto and
            'bool partial=warnings.TryGetValue(entry.GameId,out warning)' in auto and
            'Action=partial && current.ContainsKey(entry.GameId) ? ResultAction.InspectGame : ResultAction.None' in auto,
        'partial update keeps one outcome with its field warnings':
            '.Concat(result.FieldWarnings' not in auto and
            'ChangedFields(entry)+(partial ? ". "+warning : "")' in auto and
            'CatalogEnrichmentNeeds.Describe(comparison.IncompleteMask)' in worker and
            'if (outcome.HasOmissions) warnings.Add(' in worker and
            'result.FieldWarnings.Add(new KeyValuePair<Guid,string>(input.Id,String.Join(" ",warnings)))' in worker,
        'named authorization still required': 'if (dialog.ShowDialog()!=true || backup.IsChecked!=true) return;' in auto and 'AutomaticScanOperation.Authorize(scope,true,backup.IsChecked==true)' in auto,
    }
    for label, passed in checks.items():
        if not passed:
            raise AssertionError(label)
    return len(checks)


if __name__ == '__main__':
    root = Path(sys.argv[1]) if len(sys.argv)>1 else ROOT
    print('PASS:', check(root), 'Stage 5 scan workflow source checks; runtime unverified')
