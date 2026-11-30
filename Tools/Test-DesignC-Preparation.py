#!/usr/bin/env python3
"""Read-only static invariants for v0.5.28 selected-only guided preparation."""
from pathlib import Path
from workspace_source import read_workspace
root=Path(__file__).resolve().parent.parent
ui=read_workspace(root)
tests=(root/'Tests/NameRulesTests.cs').read_text(encoding='utf-8-sig')
testproj=(root/'Tests/NameRulesTests.csproj').read_text(encoding='utf-8-sig')
csproj=(root/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig')
checks=0
def expect(value,description):
    global checks
    checks+=1
    if not value:raise AssertionError('FAIL: '+description)
expect('WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId)' in ui,'selected-only scope preserved')
expect('Check exact fields (read-only)' in ui and
       'FreshStrictReady(x,input)' in ui,
       'read-only network check and saved-evidence limits disclosed')
expect('backup.IsChecked!=true' in ui and
       'I verified a restorable backup' in ui and
       'Review changes' in ui and
       'ShowVerifiedBatchDetails(dialog,plan,verifiedTargets,verifiedDetails)' in ui,
       'final approval and itemized review requirement disclosed')
for banned in ('new IgdbReadOnly(', 'Database.Games.Update(', '.SaveBatch(', '.Commit('):
    expect(banned not in ui,'UI no provider/writer side effects: '+banned)
print('PASS:',checks,'guided selected-only preparation static guards; Windows/Playnite runtime unverified')
