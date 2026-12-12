using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace SmartMetadataMatcher
{
    internal enum WorkspaceReviewAction { None, Choose, ConfirmSingle, Search, Check }

    internal enum WorkspaceReviewValueKind { Keep, Add, Replace, Missing, Unchecked, Incomplete, Excluded }

    internal sealed class WorkspaceReviewValue
    {
        internal WorkspaceReviewValue(WorkspaceReviewValueKind kind, string current, string proposed, string note = null)
        {
            Kind = kind;
            Current = current;
            Proposed = proposed;
            Note = note;
            Value = CompactLine(current ?? proposed ?? "—");
            Cue = FormatCue(kind, proposed);
        }

        public WorkspaceReviewValueKind Kind { get; private set; }
        public string Current { get; private set; }
        public string Proposed { get; private set; }
        internal string Note { get; private set; }
        internal bool Changes { get { return Kind == WorkspaceReviewValueKind.Add || Kind == WorkspaceReviewValueKind.Replace; } }

        public string Value { get; private set; }
        public string Cue { get; private set; }

        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.CultureInvariant);
        internal static string CompactLine(string text)
        {
            var line = Spaces.Replace(text, " ").Trim();
            const int limit = 124;
            if (line.Length <= limit) return line;
            int end = Char.IsHighSurrogate(line[limit - 1]) ? limit - 1 : limit;
            return line.Substring(0, end).TrimEnd() + "…";
        }

        private static string FormatCue(WorkspaceReviewValueKind kind, string proposed)
        {
            switch (kind)
            {
                case WorkspaceReviewValueKind.Add: return "+ Add";
                case WorkspaceReviewValueKind.Replace: return "→ " + CompactLine(proposed);
                case WorkspaceReviewValueKind.Keep: return "= Keep";
                case WorkspaceReviewValueKind.Missing: return "Missing";
                case WorkspaceReviewValueKind.Unchecked: return "Not checked";
                case WorkspaceReviewValueKind.Incomplete: return "Check incomplete";
                default: return "Excluded";
            }
        }

        public bool CanToggle {get; internal set;}
        public string ToggleLabel {get {return Kind==WorkspaceReviewValueKind.Excluded ? "Include" : "Exclude";}}

        internal string State
        {
            get { return Kind == WorkspaceReviewValueKind.Replace ? "Replace" : Cue.TrimStart('+', '=', ' '); }
        }
    }

    // A display projection from the same verified fields and draft used by
    // native preflight. It cannot approve changes or produce import inputs.
    internal sealed class WorkspaceReviewMatrix
    {
        internal static readonly KeyValuePair<CatalogMissingField, string>[] Columns = {
            Field(CatalogMissingField.Release, "Release date"),
            Field(CatalogMissingField.Genres, "Genres"),
            Field(CatalogMissingField.Developers, "Developers"),
            Field(CatalogMissingField.Publishers, "Publishers"),
            Field(CatalogMissingField.Series, "Series"),
            Field(CatalogMissingField.Cover, "Cover"),
            Field(CatalogMissingField.Background, "Background"),
            Field(CatalogMissingField.Icon, "Icon"),
            Field(CatalogMissingField.Description, "Description")
        };

        private static KeyValuePair<CatalogMissingField, string> Field(CatalogMissingField field, string name)
        {
            return new KeyValuePair<CatalogMissingField, string>(field, name);
        }

        private readonly Dictionary<CatalogMissingField, WorkspaceReviewValue> fields =
            new Dictionary<CatalogMissingField, WorkspaceReviewValue>();
        public WorkspaceReviewValue Title { get; private set; }
        public WorkspaceReviewValue this[CatalogMissingField field] { get { return fields[field]; } }
        internal int ChangeCount { get { return fields.Values.Count(v => v.Changes) + (Title.Changes ? 1 : 0); } }

        private static readonly Regex HtmlTags = new Regex(@"<[^<>]*>", RegexOptions.CultureInvariant);
        private static string PlainDescription(string html)
        {
            // Display only. The library text and proposed writer payload stay intact.
            return html == null ? null : WebUtility.HtmlDecode(HtmlTags.Replace(html, " ")).Trim();
        }

        internal static bool CustomDescriptionChanges(CatalogImportDraft draft, string current)
        {
            return draft != null && draft.CustomDescriptionEnabled &&
                !String.Equals(current ?? "", MetadataPlan.HtmlFromSummary(draft.CustomDescription), StringComparison.Ordinal);
        }

        // Presentation only: these counts never grant identity or write permission.
        internal static string ConfirmationSummary(int attempted, int saved, int ready, int complete, int remaining)
        {
            return saved+" matches saved · "+ready+" ready to review · "+complete+" no changes needed"+
                (saved-ready-complete>0 ? " · "+(saved-ready-complete)+" still need field checks" : "")+
                (attempted-saved>0 ? " · "+(attempted-saved)+" matches not confirmed" : "")+
                ". "+remaining+" games still need attention. No metadata imported by confirmation.";
        }

        internal static WorkspaceReviewAction RowAction(bool needsMatch,bool needsCheck,bool incomplete,int choices)
        {
            if (needsCheck || incomplete) return WorkspaceReviewAction.Check;
            if (!needsMatch) return WorkspaceReviewAction.None;
            if (choices==0) return WorkspaceReviewAction.Search;
            return choices==1 ? WorkspaceReviewAction.ConfirmSingle : WorkspaceReviewAction.Choose;
        }

        internal static string NextInstruction(bool busy, bool inspecting, bool finalReview, bool backup,
            int chosen, int included, int ready, int remaining, bool anyPending, bool discovery, bool hasLeads)
        {
            if (busy) return "Working… You can stop at the next safe point.";
            if (inspecting) return "Inspect the game, then return to the comparison.";
            if (finalReview) return included==0 ? "No changes included. Return to All games and check the ready games to include." :
                backup ? "Next: Apply the included games. Only the reviewed changes will be submitted." :
                "Next: Review the exact changes and acknowledge your backup to enable Apply.";
            if (chosen>0) return "Next: Check the chosen matches in the highlighted rows, then confirm them together.";
            if (included>0) return "Next: Review the included games. Checkboxes include or exclude verified metadata changes.";
            if (ready>0) return "Next: Show Ready to apply and check the games to include in the import.";
            if (anyPending) return "Highlight the rows with chosen matches to confirm them. Unconfirmed choices are not saved.";
            if (remaining==0) return "Review complete. No further changes to apply. Choose Done for now.";
            if (discovery) return "Next: Find & suggest for highlighted games, choose a match, or finish for now.";
            if (hasLeads) return "Confirm a single match or choose among the releases, or finish for now.";
            return "Use the action beside each game to search or retry. You can finish for now.";
        }

        internal static WorkspaceReviewMatrix Build(string title, int missingMask,
            Func<CatalogMissingField, string> readCurrent, WorkspaceLiveComparisonResult evidence,
            string plannedTitle, CatalogImportDraft draft)
        {
            var matrix = new WorkspaceReviewMatrix();
            matrix.Title = !String.IsNullOrEmpty(plannedTitle) && title != plannedTitle
                ? new WorkspaceReviewValue(WorkspaceReviewValueKind.Replace, title, plannedTitle)
                : new WorkspaceReviewValue(WorkspaceReviewValueKind.Keep, title, null);
            var live = evidence == null ? null : evidence.Fields.ToDictionary(f => f.Field);
            foreach (var column in Columns)
            {
                bool missing = (missingMask & (int)column.Key) != 0;
                string raw = missing ? null : readCurrent(column.Key);
                string current = column.Key == CatalogMissingField.Description ? PlainDescription(raw) : raw;
                if (!missing && String.IsNullOrWhiteSpace(current)) current = "Present";
                WorkspaceLiveFieldRow checkedField = null;
                if (live != null) live.TryGetValue(column.Value, out checkedField);
                if (plannedTitle != null && column.Key == CatalogMissingField.Description &&
                    CustomDescriptionChanges(draft, raw))
                {
                    matrix.fields[column.Key] = new WorkspaceReviewValue(
                        missing ? WorkspaceReviewValueKind.Add : WorkspaceReviewValueKind.Replace,
                        current, draft.CustomDescription);
                }
                else if (!missing)
                    matrix.fields[column.Key] = new WorkspaceReviewValue(WorkspaceReviewValueKind.Keep, current, null);
                else if (evidence == null)
                    matrix.fields[column.Key] = new WorkspaceReviewValue(WorkspaceReviewValueKind.Unchecked, null, null);
                else if (checkedField != null && checkedField.MayAdd && plannedTitle != null)
                {
                    bool include = draft == null || WorkspaceDraftPolicy.Included(draft, checkedField.Field);
                    matrix.fields[column.Key] = include
                        ? new WorkspaceReviewValue(WorkspaceReviewValueKind.Add, null, checkedField.ProposedValue)
                        : new WorkspaceReviewValue(WorkspaceReviewValueKind.Excluded, null, null, "Excluded from this draft.");
                    matrix.fields[column.Key].CanToggle=true;
                }
                else
                {
                    var kind = checkedField != null && checkedField.MayAdd ? WorkspaceReviewValueKind.Unchecked :
                        (evidence.IncompleteMask & (int)column.Key) != 0 ? WorkspaceReviewValueKind.Incomplete :
                        WorkspaceReviewValueKind.Missing;
                    matrix.fields[column.Key] = new WorkspaceReviewValue(kind, null, null,
                        checkedField == null || kind == WorkspaceReviewValueKind.Unchecked ? null : checkedField.PossibleAction);
                }
            }
            return matrix;
        }
    }
}
