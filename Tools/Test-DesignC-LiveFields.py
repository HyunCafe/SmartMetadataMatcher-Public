#!/usr/bin/env python3
"""Design C v0.5.35 read-only live field preview static invariants.

Windows compilation and Playnite runtime acceptance remain mandatory.
"""
from pathlib import Path
from workspace_source import read_workspace
state=(Path(__file__).resolve().parent.parent / "Source/WorkspaceReviewState.cs").read_text(encoding="utf-8-sig")
p=Path(__file__).resolve().parents[1]
ui=read_workspace(p)
policy=(p/'Source/WorkspaceLiveComparison.cs').read_text(encoding='utf-8-sig')
tests=(p/'Tests/WorkspaceLiveComparisonTests.cs').read_text(encoding='utf-8-sig')
checks={
  'inspector uses exact ID fetch': 'new WorkspaceIdentityReview(dataPath).FetchExact(igdbId,' in ui,
  'live Playnite preflight': 'input = CurrentIdentityInput(selected);' in ui,
  'pre-and-post cache checks': ui.count('ConfirmUnchangedLookup(')>=3,
  'cache match compares immutable ID/title': 'WorkspaceIdentityRules.SameSaved(record, id, title, live)' in ui,
  'async off WPF thread': 'Task.Run(() => {' in ui,
  'customization explicitly starts lookup': 'editDraftButton = ActionButton("Customize metadata"' in ui and 'CheckLiveFieldAvailability(()=>{' in ui,
  'cancel is visible only during check': 'cancelFieldCheckButton.Visibility = checkingLiveFields ? Visibility.Visible : Visibility.Collapsed;' in ui,
  'live-field lookup disables primary scan': 'return scanning || checkingLiveFields || checkingBatchFields || nativeApplying;' in ui and 'bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;' in ui,
  'user can cancel field lookup': '"Cancel field check"' in ui and 'reviewState.FocusedFields.Cancel();' in ui,
  'window close cancels field fetch': 'reviewState.Cancel();' in ui,
  'session preview plus durable availability': 'WorkspaceLiveComparisonResult LiveFields { get; set; }' in state and 'reviewState.LiveFields' in ui and 'cache.SaveExactAvailability(current,expected,compared,DateTime.UtcNow,cancellation)' in ui,
  'focused publishes and reprojects completed availability': 'cache.SaveExactAvailability(current,expected,compared,DateTime.UtcNow,cancellation))\n                                SafeReload();' in ui,
  'batch shares availability publication': 'cache.SaveExactAvailability(current,expected,compared,DateTime.UtcNow,cancellation);' in ui,
  'automatic shares availability publication': 'cache.SaveExactAvailability(input,item.Saved,comparison,DateTime.UtcNow,token)' in (p/'Source/AutomaticScanOperation.cs').read_text(encoding='utf-8-sig'),
  'read-only preview resets on reload': 'reviewState.LiveFields = null; // Revalidate data and identity' in ui,
  'no hidden identity confirmation': 'WorkspaceLiveComparison.Build(current, exact,' in ui,
  'same field list as preview': 'fieldComparison.ItemsSource = hasLiveFields' in ui,
  'no duplicate import writer': all(s not in ui for s in ('Database.Games.Update(', 'RunBatch(', 'new IgdbReadOnly(', '.SaveBatch(')),
  'policy validates exact ID': 'exact.Id != expectedId' in policy,
  'policy validates exact title': 'String.Equals(exact.Name, expectedTitle, StringComparison.Ordinal)' in policy,
  'policy compares missing mask': 'current.MissingCount != CatalogEnrichmentNeeds.Count(current.MissingMask)' in policy,
  'policy preserves existing values': 'if (!missing && name != "Cover") return;' in policy,
  'image availability is not download proof': 'verify JPEG download on import' in policy,
  'valid image ID check': 'MetadataPlan.SafeImageId' in policy,
  'release years are platform specific': 'years[id].DefaultIfEmpty(0).Min()' in policy and 'earliest.Count==1' in policy,
  'uses existing platform mapper': 'CatalogCore.TargetPlatforms(current)' in policy,
  'generic release year never used': 'exact.FirstReleaseYear' not in policy,
  'series genres companies included': all('"'+s+'"' in policy for s in ['Series','Genres','Developers','Publishers']),
  'title remains unchanged': 'Keep existing · renaming requires separate approval' in policy,
  'no policy-side file or data writes': all(s not in policy for s in ['File.Write','SaveBatch(','Database.Games.Update(','ConfirmMany(','new MetadataJournal(']),
  'unit tests release port mismatch': 'wrong-platform release year' in tests,
  'unit tests exact title mismatch': 'changed exact title rejected' in tests,
  'unit tests preserve existing': 'existing cover retained' in tests,
  'unit tests malformed field mask': 'inconsistent missing field mask' in tests,
  'tests compiled in runner': 'WorkspaceLiveComparisonTests.Run();' in (p/'Tests/NameRulesTests.cs').read_text(encoding='utf-8-sig'),
  'source compiled in plugin': 'Source/WorkspaceLiveComparison.cs' in (p/'SmartMetadataMatcher.csproj').read_text(encoding='utf-8-sig'),
  'source compiled in offline tests': '../Source/WorkspaceLiveComparison.cs' in (p/'Tests/NameRulesTests.csproj').read_text(encoding='utf-8-sig'),
}
for label,ok in checks.items():
 if not ok:print('FAIL:',label)
if not all(checks.values()):raise SystemExit(1)
print('PASS:',len(checks),'native live-field availability static assertions; Windows/Playnite runtime unverified')
