using System;
using System.Collections.Generic;
using System.Linq;
using SmartMetadataMatcher;

internal static class WorkspaceReviewMatrixTests
{
    private static int checks;
    private static void Check(bool condition, string reason)
    {
        checks++;
        if (!condition) throw new Exception("Review matrix: " + reason);
    }

    private static CatalogGame Record()
    {
        var exact = new CatalogGame {Id = 42, Name = "Survey of Aster", Summary = "Catalog text <as supplied>",
            CoverImageId = "cover42", ScreenshotImageId = "invalid/id",
            IncompleteMetadataMask = (int)CatalogMissingField.Background,
            Genres = new List<string> {"Adventure", "Simulation", "Puzzle", "Visual Novel"},
            Publishers = new List<string> {"Wide Shore"},
            ReleaseDates = new List<CatalogRelease> {
                new CatalogRelease {PlatformId = CatalogCore.PlatformId("Nintendo Game Boy Advance"), Year = 2005},
                new CatalogRelease {PlatformId = CatalogCore.PlatformId("PC (Windows)"), Year = 2001}
            }};
        return exact;
    }

    private static WorkspaceLiveComparisonResult Evidence(CatalogGame exact, int missing)
    {
        var input = new CatalogInput {Id = Guid.NewGuid(), Name = "64 Survey of Aster",
            Platform = "Nintendo Game Boy Advance", MissingMask = missing,
            MissingCount = CatalogEnrichmentNeeds.Count(missing)};
        return WorkspaceLiveComparison.Build(input, exact, exact.Id, exact.Name);
    }

    private static string Existing(CatalogMissingField field)
    {
        switch (field)
        {
            case CatalogMissingField.Description: return "<p>Saved &amp; edited</p>";
            case CatalogMissingField.Developers: return "Missing";
            case CatalogMissingField.Icon: return "Existing icon";
            default: throw new InvalidOperationException("Unexpected read of a missing field: " + field);
        }
    }

    internal static void Run()
    {
        var noChanges=WorkspaceReviewMatrix.ConfirmationSummary(10,10,0,10,41);
        Check(noChanges.Contains("10 no changes needed") && noChanges.Contains("41 games still need attention") &&
            noChanges.Contains("No metadata imported"), "no-change confirmation describes the entire remaining queue");
        var mixed=WorkspaceReviewMatrix.ConfirmationSummary(4,3,1,1,7);
        Check(mixed.Contains("1 ready to review") && mixed.Contains("1 still need field checks") &&
            mixed.Contains("1 matches not confirmed"), "partial confirmation distinguishes ready, finished, checks and rejected");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,false,false,10,0,0,51,true,false,true).Contains("confirm"), "pending choices lead to confirmation");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,false,false,0,2,2,41,false,false,true).Contains("Review the included"), "ready proposals lead to review");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,true,false,0,2,2,41,false,false,false).Contains("acknowledge"), "final approval requires backup");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,true,true,0,2,2,41,false,false,false).Contains("Apply the included"), "acknowledged approval leads to apply");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,false,false,0,0,0,41,false,false,true).Contains("finish for now"), "no-change confirmation with unresolved games offers a clear exit");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,false,false,0,0,0,0,false,false,false).Contains("Review complete"), "finished review does not request another import");
        Check(WorkspaceReviewMatrix.NextInstruction(false,false,false,false,0,0,0,41,true,false,true).Contains("Unconfirmed choices are not saved"), "hidden pending choices remain discoverable");
        Check(WorkspaceReviewMatrix.RowAction(true,false,false,0)==WorkspaceReviewAction.Search &&
            WorkspaceReviewMatrix.RowAction(true,false,false,1)==WorkspaceReviewAction.ConfirmSingle &&
            WorkspaceReviewMatrix.RowAction(true,false,false,2)==WorkspaceReviewAction.Choose,
            "decision controls reflect zero, one or multiple candidates");
        Check(WorkspaceReviewMatrix.RowAction(false,true,true,1)==WorkspaceReviewAction.Check &&
            WorkspaceReviewMatrix.RowAction(false,true,false,0)==WorkspaceReviewAction.Check &&
            WorkspaceReviewMatrix.RowAction(false,false,false,1)==WorkspaceReviewAction.None,
            "incomplete checks can be investigated and finished rows cannot confirm a match");
        Check(WorkspaceReviewMatrix.NextInstruction(true,false,false,false,10,0,0,51,true,true,true).Contains("Working"), "busy operation overrides the next action");
        var exact = Record();
        var missing = CatalogEnrichmentNeeds.AllMask & ~(1 | 8 | 64);
        var live = Evidence(exact, missing);
        var draft = new CatalogImportDraft {CustomDescriptionEnabled = true, CustomDescription = "My <saved> draft",
            Publishers = false};
        var row = WorkspaceReviewMatrix.Build(live.GameName, missing, Existing, live, exact.Name, draft);
        Check(row.Title.Kind == WorkspaceReviewValueKind.Replace && row.Title.Current == live.GameName &&
            row.Title.Proposed == exact.Name, "renames display both current and exact proposed title");
        var desc = row[CatalogMissingField.Description];
        Check(desc.Kind == WorkspaceReviewValueKind.Replace && desc.Current == "Saved & edited" &&
            desc.Proposed == draft.CustomDescription && desc.Cue.StartsWith("→ "), "safe plain text and draft replacement");
        Check(row[CatalogMissingField.Cover].Kind == WorkspaceReviewValueKind.Add &&
            row[CatalogMissingField.Cover].Current == null, "cover proposal leaves current missing");
        Check(row[CatalogMissingField.Icon].Kind == WorkspaceReviewValueKind.Keep, "existing icon kept independently");
        Check(row[CatalogMissingField.Background].Kind == WorkspaceReviewValueKind.Incomplete, "incomplete field differs from absence");
        Check(row[CatalogMissingField.Developers].Kind == WorkspaceReviewValueKind.Keep &&
            row[CatalogMissingField.Developers].Value == "Missing", "literal value cannot become a missing sentinel");
        Check(row[CatalogMissingField.Series].Kind == WorkspaceReviewValueKind.Missing, "completed check found no series");
        Check(row[CatalogMissingField.Publishers].Kind == WorkspaceReviewValueKind.Excluded &&
            row[CatalogMissingField.Publishers].Proposed == null, "draft-excluded value cannot look approved");
        Check(row[CatalogMissingField.Release].Proposed == "2005", "use target platform year displayed by the writer");
        Check(row[CatalogMissingField.Genres].CanToggle && row[CatalogMissingField.Genres].ToggleLabel=="Exclude" &&
            row[CatalogMissingField.Publishers].CanToggle && row[CatalogMissingField.Publishers].ToggleLabel=="Include" &&
            !row[CatalogMissingField.Icon].CanToggle, "only eligible provider proposals have reversible inline controls");
        Check(row[CatalogMissingField.Genres].Proposed == "Adventure, Simulation, Puzzle, Visual Novel", "full provider values");
        Check(row.ChangeCount == 5, "count changes across both views, including the title");

        var pending = WorkspaceReviewMatrix.Build(live.GameName, missing, Existing, null, null, draft);
        Check(pending.ChangeCount == 0 && pending[CatalogMissingField.Release].Kind == WorkspaceReviewValueKind.Unchecked &&
            pending[CatalogMissingField.Description].Kind == WorkspaceReviewValueKind.Keep, "no proposal without exact evidence and plan");
        var withoutPlan = WorkspaceReviewMatrix.Build(live.GameName, missing, Existing, live, null, draft);
        Check(withoutPlan.ChangeCount == 0 && withoutPlan[CatalogMissingField.Cover].Kind == WorkspaceReviewValueKind.Unchecked &&
            withoutPlan[CatalogMissingField.Series].Kind == WorkspaceReviewValueKind.Missing, "invalid plan cannot preview ready changes");
        var unchanged = new CatalogImportDraft {CustomDescriptionEnabled = true, CustomDescription = "Saved & edited"};
        var kept = WorkspaceReviewMatrix.Build(live.GameName, missing, Existing, live, live.GameName, unchanged);
        Check(kept[CatalogMissingField.Description].Kind == WorkspaceReviewValueKind.Keep &&
            !WorkspaceReviewMatrix.CustomDescriptionChanges(unchanged, Existing(CatalogMissingField.Description)),
            "an identical encoded description is not a replacement");

        exact.Summary = "Paragraph one.\r\nParagraph two. " + new String('x', 400);
        var descriptionEvidence = Evidence(exact, (int)CatalogMissingField.Description);
        var longText = WorkspaceReviewMatrix.Build(exact.Name, (int)CatalogMissingField.Description,
            x => "Present", descriptionEvidence, exact.Name, null)[CatalogMissingField.Description];
        Check(longText.Value.StartsWith("Paragraph one. Paragraph two.") &&
            longText.Value.Length <= 125 && longText.Proposed == exact.Summary,
            "a long multi-line value stays compact in the grid and intact in details");

        foreach (var field in new[] {CatalogMissingField.Cover, CatalogMissingField.Icon, CatalogMissingField.Description})
        {
            var evidence = Evidence(exact, (int)field);
            var providerOnly = WorkspaceReviewMatrix.Build(exact.Name, (int)field, x => "Present", evidence, exact.Name, null);
            Check(providerOnly[field].Kind == WorkspaceReviewValueKind.Add && providerOnly.ChangeCount == 1,
                "single field available without marking existing fields as changes: " + field);
        }

        // Dozens of rows with different availability patterns. Check every projected
        // addition against ground truth rather than relying on shared caption text.
        const int available = 1 | 2 | 8 | 16 | 32 | 128;
        int rows = 0;
        for (int mask = 1; mask <= CatalogEnrichmentNeeds.AllMask; mask += 7)
        {
            var multi = Evidence(exact, mask);
            var values = WorkspaceReviewMatrix.Build(exact.Name, mask, f => "Existing " + f, multi, exact.Name, null);
            Check(values.ChangeCount == CatalogEnrichmentNeeds.Count(mask & available), "coverage for mask " + mask);
            foreach (var field in WorkspaceReviewMatrix.Columns)
            {
                bool empty = (mask & (int)field.Key) != 0;
                var expected = !empty ? WorkspaceReviewValueKind.Keep :
                    (available & (int)field.Key) != 0 ? WorkspaceReviewValueKind.Add :
                    field.Key == CatalogMissingField.Background ? WorkspaceReviewValueKind.Incomplete : WorkspaceReviewValueKind.Missing;
                Check(values[field.Key].Kind == expected, "independent field state for mask " + mask + ", " + field.Key);
            }
            rows++;
        }
        Console.WriteLine("PASS: " + checks + " review matrix checks, including " + rows + " mixed field masks.");
    }
}
