using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace SmartMetadataMatcher
{
    // Lifecycle is owned by the workspace dispatcher. Workers receive tokens
    // and never mutate the operation or its cancellation source.
    internal sealed class WorkspaceOperation
    {
        private CancellationTokenSource source;
        internal bool IsActive { get { return source != null; } }

        internal CancellationToken Start()
        {
            if (IsActive) throw new InvalidOperationException("The workspace operation is already active.");
            source = new CancellationTokenSource();
            return source.Token;
        }

        internal void Cancel()
        {
            if (source != null) source.Cancel();
        }

        internal void Complete()
        {
            if (source == null) return;
            source.Dispose();
            source = null;
        }
    }

    // Session-only state. A draft or cached result never grants approval.
    internal sealed class WorkspaceReviewState
    {
        internal readonly WorkspaceOperation FocusedFields = new WorkspaceOperation();
        internal readonly WorkspaceOperation BatchFields = new WorkspaceOperation();
        internal readonly WorkspaceOperation Import = new WorkspaceOperation();
        private readonly Dictionary<Guid, WorkspaceDraftState> drafts = new Dictionary<Guid, WorkspaceDraftState>();
        private readonly Dictionary<Guid, FreshStrictEvidence> strict = new Dictionary<Guid, FreshStrictEvidence>();

        internal WorkspaceLiveComparisonResult LiveFields { get; set; }

        internal bool HasDraft(Guid id) { return drafts.ContainsKey(id); }
        internal bool TryDraft(Guid id, out WorkspaceDraftState value) { return drafts.TryGetValue(id, out value); }
        internal void SaveDraft(Guid id, WorkspaceDraftState value) { drafts[id] = value; }
        internal void ForgetDraft(Guid id) { drafts.Remove(id); }
        internal void ClearDrafts() { drafts.Clear(); }

        internal IEnumerable<Guid> StrictIds { get { return strict.Keys; } }
        internal void RememberStrict(FreshStrictEvidence evidence) { strict[evidence.Snapshot.Id] = evidence; }
        internal void ForgetStrict(Guid id) { strict.Remove(id); }
        internal void ClearStrict() { strict.Clear(); }

        internal FreshStrictEvidence Proof(Guid id)
        {
            FreshStrictEvidence proof;
            return strict.TryGetValue(id,out proof) ? proof : null;
        }

        internal bool IsFresh(CatalogInput live, string id, string title, string timestamp)
        {
            FreshStrictEvidence proof;
            return live != null && strict.TryGetValue(live.Id, out proof) && proof.Matches(live, id, title, timestamp);
        }

        internal void Cancel()
        {
            FocusedFields.Cancel();
            BatchFields.Cancel();
            Import.Cancel();
        }
    }

    // Created only by a fresh strict resolver run with a live Playnite snapshot.
    internal sealed class FreshStrictEvidence
    {
        internal CatalogInput Snapshot;
        internal long IgdbId, CollectionId, BaseReleaseId;
        internal string CatalogTitle, CacheTimestamp, ProviderFacts;
        internal DateTime VerifiedUtc = DateTime.UtcNow;

        internal bool Matches(CatalogInput current, string id, string title, string timestamp)
        {
            long value;
            var now = DateTime.UtcNow;
            return !String.IsNullOrEmpty(ProviderFacts) && VerifiedUtc.Kind == DateTimeKind.Utc && VerifiedUtc <= now &&
                now - VerifiedUtc <= TimeSpan.FromHours(24) && Snapshot != null && current != null &&
                Snapshot.Id == current.Id && Snapshot.Id != Guid.Empty &&
                String.Equals(Snapshot.Name, current.Name, StringComparison.Ordinal) &&
                String.Equals(Snapshot.Platform, current.Platform, StringComparison.Ordinal) &&
                Snapshot.MissingMask == current.MissingMask &&
                Snapshot.MissingCount == current.MissingCount &&
                Snapshot.LocalReleaseYear == current.LocalReleaseYear &&
                Snapshot.SteamAppId == current.SteamAppId &&
                Int64.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value == IgdbId &&
                String.Equals(CatalogTitle, title, StringComparison.Ordinal) &&
                String.Equals(CacheTimestamp, timestamp, StringComparison.Ordinal);
        }
    }
}
