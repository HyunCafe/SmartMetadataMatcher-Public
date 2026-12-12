using System;

namespace SmartMetadataMatcher
{
    // A fresh lookup is only new evidence, never identity confirmation or write approval.
    // This policy preserves decisions and detects changed catalog identities.
    internal static class WorkspaceRefreshPolicy
    {
        internal static bool IsManualChoice(CatalogScanRecord saved)
        {
            return saved != null && saved.Queries == "Manual exact IGDB ID";
        }

        internal static bool PreserveChoice(CatalogScanRecord saved, bool confirmed, bool hasDraft)
        {
            // A rejected machine suggestion is not a user decision. Retain
            // explicit provenance even if the confirmation store is missing.
            return confirmed || hasDraft || IsManualChoice(saved) ||
                (saved != null && saved.Queries == "Confirmed exact IGDB ID");
        }

        // A stale local snapshot may still contain a protected identity decision.
        // Its key is for explicit re-selection only, not a reusable cache result.
        internal static string StoredChoiceKey(CatalogScanRecord prior)
        {
            return prior == null ? "missing" : prior.IdentityBinding() + ":" +
                prior.MissingCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                (prior.MissingMask.HasValue ? prior.MissingMask.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "legacy");
        }

        internal static string StaleChoiceKey(CatalogScanCache cache,CatalogInput input,
            DateTime now,bool confirmed,bool hasDraft)
        {
            CatalogScanRecord prior;
            if (cache.TryGet(input,now,out prior)) return null;
            cache.TryGetStored(input.Id,out prior);
            return PreserveChoice(prior,confirmed,hasDraft) ? StoredChoiceKey(prior) : null;
        }

        internal static bool MatchesStaleChoice(CatalogScanCache cache,CatalogInput input,
            DateTime now,string expectedKey)
        {
            CatalogScanRecord prior;
            if (expectedKey == null || cache.TryGet(input,now,out prior)) return false;
            cache.TryGetStored(input.Id,out prior);
            return String.Equals(expectedKey,StoredChoiceKey(prior),StringComparison.Ordinal);
        }

        // A field-only change can be rechecked by exact ID. Identity-affecting
        // edits cannot be silently rebound to the old choice.
        internal static bool CanReplanProtected(CatalogInput input,CatalogScanRecord prior,DateTime now)
        {
            long id;
            DateTime stamp;
            return prior != null && prior.IdentityConflict == null && input != null && input.Id == prior.GameId &&
                input.Name == prior.Name && input.Platform == prior.Platform &&
                input.LocalReleaseYear == prior.LocalReleaseYear.GetValueOrDefault() &&
                Int64.TryParse(prior.CatalogId,out id) && id > 0 &&
                !String.IsNullOrWhiteSpace(prior.Candidate) &&
                DateTime.TryParseExact(prior.ScannedUtc,"o",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,out stamp) &&
                stamp.Kind == DateTimeKind.Utc && now.Kind == DateTimeKind.Utc && stamp <= now;
        }

        // A confirmation is the authority for its own ID. A cache record is
        // optional, but conflicting cached intent or material local edits block recovery.
        internal static bool CanRecoverConfirmation(CatalogInput input,ConfirmedIdentity choice,
            CatalogScanRecord prior,bool hasDraft,DateTime now,System.Collections.Generic.IEnumerable<EnrichmentEntry> history=null)
        {
            if (hasDraft || input==null || choice==null || input.Id!=choice.GameId ||
                choice.IgdbId<=0 || String.IsNullOrWhiteSpace(choice.CatalogTitle) ||
                !CatalogConfirmedIdentities.SamePlatformScope(input.Platform,choice.Platform) ||
                CatalogCore.TargetPlatforms(input).Length==0) return false;
            DateTime confirmedAt;
            if (now.Kind!=DateTimeKind.Utc || !DateTime.TryParseExact(choice.ConfirmedUtc,"o",
                System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,
                out confirmedAt) || confirmedAt.Kind!=DateTimeKind.Utc || confirmedAt>now ||
                !CatalogConfirmedIdentities.MatchesLocalTitle(choice,input.Name,history,now)) return false;
            if (prior==null) return true;
            if (prior.GameId!=input.Id) return false;
            // Cached machine guesses have no authority over a durable decision.
            // An explicit pending replacement (or orphan confirmed cache entry)
            // remains protected even if the older confirmation is still valid.
            long priorId;
            bool sameId=Int64.TryParse(prior.CatalogId,out priorId) && priorId==choice.IgdbId;
            if (PreserveChoice(prior,false,false) && (!sameId ||
                !CatalogConfirmedIdentities.SameDisplayText(prior.Candidate,choice.CatalogTitle)))
                return false;
            int previousYear=prior.LocalReleaseYear.GetValueOrDefault();
            return !sameId || previousYear==input.LocalReleaseYear ||
                CatalogConfirmedIdentities.ProvesReleaseChange(choice,input,previousYear,history,now);
        }

        // Build only an in-memory lookup target; never save it as evidence.
        internal static CatalogScanRecord ConfirmationTarget(CatalogInput input,ConfirmedIdentity choice)
        {
            return new CatalogScanRecord {GameId=input.Id,Name=input.Name,Platform=input.Platform,
                LocalReleaseYear=input.LocalReleaseYear,MissingCount=input.MissingCount,MissingMask=input.MissingMask,
                CatalogId=choice.IgdbId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Candidate=choice.CatalogTitle,ScannedUtc=choice.ConfirmedUtc,Status="Review",
                Queries="Confirmed exact IGDB ID"};
        }

        // A different machine suggestion requires fresh strict evidence. An
        // inconclusive recheck must revoke the old proof, not renew it or keep
        // presenting the old result as a strong match.
        internal static CatalogScanRecord ResolveDiscovery(CatalogScanRecord prior,
            CatalogScanRecord refreshed, CatalogInput input, bool strict)
        {
            if (prior == null || String.IsNullOrEmpty(prior.CatalogId) ||
                SameIdentity(prior.CatalogId, prior.Candidate, refreshed.CatalogId, refreshed.Candidate) || strict)
                return refreshed;
            var retained = prior.ForFields(input);
            retained.Status = "Review";
            retained.Evidence = "Fresh discovery did not verify the saved identity. Review the game before import.";
            retained.StrictBinding = null;
            retained.ProviderFacts = null;
            retained.CollectionId = 0;
            retained.BaseReleaseId = 0;
            retained.NoAdditionsMask = null;
            retained.NoAdditionsUtc = null;
            retained.CandidateAvailabilityBinding = null;
            retained.CandidateCheckIncomplete=false;
            retained.IncompleteFieldMask=0;
            retained.NoCompatibleMatch=false;
            retained.NoCompatibleChoice=null;
            retained.SteamAppId=input.SteamAppId;
            retained.ScannedUtc = refreshed.ScannedUtc;
            retained.AssessmentPolicy = refreshed.AssessmentPolicy;
            retained.Alternatives = refreshed.Alternatives;
            return retained;
        }

        internal static bool ReplacedIdentity(CatalogScanRecord prior, CatalogScanRecord refreshed)
        {
            return prior != null && !String.IsNullOrEmpty(prior.CatalogId) && refreshed != null &&
                !SameIdentity(prior.CatalogId, prior.Candidate, refreshed.CatalogId, refreshed.Candidate);
        }

        internal static CatalogScanRecord RejectIdentity(CatalogInput input,CatalogScanRecord prior,string reason)
        {
            if (prior == null || input == null || prior.GameId!=input.Id || prior.Name!=input.Name ||
                prior.Platform!=input.Platform || prior.LocalReleaseYear.GetValueOrDefault()!=input.LocalReleaseYear ||
                String.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Cannot mark an unrelated identity conflict.");
            var rejected=prior.ForFields(input);
            rejected.LocalReleaseYear=input.LocalReleaseYear;
            rejected.Status="Review";
            rejected.StrictBinding=null;
            rejected.ProviderFacts=null;
            rejected.CollectionId=0;
            rejected.BaseReleaseId=0;
            rejected.NoAdditionsMask=null;
            rejected.NoAdditionsUtc=null;
            rejected.CandidateAvailabilityBinding=null;
            rejected.CandidateCheckIncomplete=false;
            rejected.IncompleteFieldMask=0;
            rejected.NoCompatibleMatch=false;
            rejected.NoCompatibleChoice=null;
            rejected.IdentityConflict=reason;
            rejected.Evidence=reason;
            return rejected;
        }

        // Changed evidence need not mean the identity is wrong. Revoke the
        // machine proof and its availability; do not persist a contradiction.
        internal static CatalogScanRecord InvalidateMachineProof(CatalogInput input,CatalogScanRecord prior)
        {
            var renewed=RejectIdentity(input,prior,"Decision evidence changed; fresh matching required.");
            renewed.IdentityConflict=null;
            return renewed;
        }

        internal static CatalogScanRecord RefreshProtected(CatalogInput input, CatalogScanRecord prior,
            CatalogGame exact, DateTime now)
        {
            long id;
            if (!CanReplanProtected(input,prior,now) || !Int64.TryParse(prior.CatalogId, out id) ||
                !WorkspaceIdentityRules.MatchesExact(input, id, prior.Candidate, exact))
                return null;
            var refreshed = WorkspaceIdentityRules.ManualRecord(input, exact, now);
            if (!IsManualChoice(prior))
            {
                refreshed.Queries = "Confirmed exact IGDB ID";
                refreshed.Evidence = "Exact confirmed identity rechecked. Not automatic match evidence or import approval.";
            }
            return refreshed;
        }

        internal static bool SameIdentity(string previousId, string previousName,
            string refreshedId, string refreshedName)
        {
            long before, after;
            return Int64.TryParse(previousId, out before) && before > 0 &&
                Int64.TryParse(refreshedId, out after) && after == before &&
                !String.IsNullOrWhiteSpace(previousName) &&
                String.Equals(previousName, refreshedName, StringComparison.Ordinal);
        }
    }
}
