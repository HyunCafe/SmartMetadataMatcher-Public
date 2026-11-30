#!/usr/bin/env python3
"""Source invariants for native marked-batch preview and default title cleanup."""
from pathlib import Path
from workspace_source import read_workspace
R=Path(__file__).resolve().parent.parent
ui=read_workspace(R)
plan=(R/'Source/WorkspaceBatchReview.cs').read_text(encoding='utf-8-sig')
tests=(R/'Tests/WorkspaceBatchReviewTests.cs').read_text(encoding='utf-8-sig')
project=(R/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
testproj=(R/'Tests/NameRulesTests.csproj').read_text(encoding='utf-8-sig')
runner=(R/'Tests/NameRulesTests.cs').read_text(encoding='utf-8-sig')
checks=0
def check(pred,msg):
    global checks
    checks+=1
    if not pred:raise AssertionError('FAIL: '+msg)
for text in ('WorkspaceBatchReview.Preview(all, library)',
    'new WorkspaceBatchReviewInput {','new DataGrid','"Title after import"',
    '"Identity"','"Draft"','"Next step"',
    'WorkspaceNativeConfirmedBatch.Execute(',
    'backup.IsChecked!=true',
    'WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)',
    'WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails)',
    'ApprovalFields(plan.SelectMany(x=>verifiedDetails[x.GameId]).ToList(),true)'):
    check(text in ui,'UI: '+text)
for text in ('EnrichmentJobPlanner.Create(candidates, names, true, true)',
    'StrictEvidence = x.StrictEvidence','ResolveTitle(current.GameName,current.CandidateTitle,',
    'current.GameId,current.Platform,plannedNames,true,draft)',
    'plannedNames[index] = Tuple.Create(current.GameId,title,current.Platform);',
    'WorkspaceReviewHandoff.MaximumSelectedGames',
    'selected.Any(x => x.Completed || x.Ignored || x.MissingCount <= 0)',
    'staleDraft = !hasId','current.DraftState.Matches(live, igdbId,current.CandidateTitle)',
    '"Eligible for live preflight · not approved"'):
    check(text in plan,'pure plan: '+text)
for bad in ('Database.Games.Update(', 'new IgdbReadOnly(','.SaveBatch(',
            'new EnrichmentJournal(', 'RunBatch(', 'File.Write', 'new MetadataJournal('):
    check(bad not in plan,'no write path in pure plan: '+bad)
check('Clean titles on import' not in ui, 'title cleanup has no extra checkbox')
check('CanSuggestDisplayTitle' in ui or 'CatalogImportDraft.ResolveTitle(' in plan,
      'native approval plans display-title changes')
check('WorkspaceBatchReviewTests.Run();' in runner,'C# runner wired')
check('<Compile Include="Source/WorkspaceBatchReview.cs" />' in project,'DLL compile wired')
check('<Compile Include="WorkspaceBatchReviewTests.cs" />' in testproj,'C# tests wired')
check('WorkspaceBatchReview.Preview(games,library)' in tests,'pure review tests present')
check('same-batch duplicate display titles blocked' in tests,'batch-wide title collision covered')
check('Session draft (not transferred to Classic)' not in plan,'draft handoff is no longer described as lost')
print('PASS:',checks,'native batch preview/default-title source checks; no Playnite or Windows compilation')
