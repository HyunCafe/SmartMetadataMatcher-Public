using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace SmartMetadataMatcher
{
    internal sealed class WorkspaceScanOutcome
    {
        internal int Completed, Retained;
        internal readonly List<FreshStrictEvidence> Strict = new List<FreshStrictEvidence>();
        internal readonly Dictionary<Guid,CatalogMatch> Unresolved = new Dictionary<Guid,CatalogMatch>();
        internal readonly HashSet<Guid> AvailabilityIncomplete = new HashSet<Guid>();
        internal bool AvailabilityProbeFailed, Canceled;
        internal CatalogInput FailedProviderInput;
        internal string Error;
    }

    // Read-only scans use the shared resolver and atomic catalog checkpoints.
    // No Playnite database, journal, identity confirmation, or approval writes.
    internal sealed class WorkspaceCatalogLookup
    {
        private const int MaxCandidatesForAvailability=5;
        private sealed class CandidateFieldCheck
        {
            internal CatalogInput Input;
            internal CatalogScanRecord Record;
            internal List<CatalogGame> Candidates;
        }

        private readonly string dataPath;
        internal WorkspaceCatalogLookup(string pluginDataPath)
        {
            if (String.IsNullOrWhiteSpace(pluginDataPath))
                throw new ArgumentException("Plugin data path required");
            dataPath = pluginDataPath;
        }

        internal static IgdbConnectionResult TestConnection(string id, string secret,
            CancellationToken token)
        {
            using (var client = new IgdbReadOnly(id, secret))
                return client.TestConnection(token);
        }

        internal static CatalogMatch Discover(CatalogInput input,List<CatalogQuery> queries,
            IgdbReadOnly client,CancellationToken token,List<CatalogGame> reviewPool=null)
        {
            if (CatalogCore.TargetPlatforms(input).Length==0)
                return new CatalogMatch {Input=input,MatchStatus="Unmatched",LookupLimited=true,Reason="Playnite platform mapping is unavailable."};
            var found=client.SearchVariants(queries.Select(q=>q.Text),token);
            var pool=reviewPool ?? new List<CatalogGame>();
            var match=CatalogSmartResolver.ResolveWithExactFallback(input,found,client,token,pool);
            if (match.ReviewLeads==null && !CatalogCore.CanAutoPlan(match) && !match.NoCompatibleMatch)
                match.ReviewLeads=CatalogSmartResolver.ReviewLeads(input,pool,match);
            if (match.Game!=null && match.ReviewLeads!=null && match.ReviewLeads.Count==0 &&
                !match.LookupLimited && !match.ProviderCheckIncomplete &&
                WorkspaceIdentityRules.CandidatePlatform(input,match.Game)==IdentityPlatformFit.Unknown)
                match.Reason="IGDB #"+match.Game.Id+" ("+match.Game.Name+") has no verified platform for this game. "+match.Reason;
            return match;
        }

        private static void CheckCandidateFields(List<CandidateFieldCheck> checks,IgdbReadOnly client,
            CatalogScanCheckpoint checkpoints,WorkspaceScanOutcome outcome,CancellationToken token)
        {
            if (checks.Count==0) return;
            var ids=checks.SelectMany(x=>x.Candidates).Select(g=>g.Id).Distinct().ToList();
            var exact=new Dictionary<long,CatalogGame>();
            if (!outcome.AvailabilityProbeFailed)
            {
                try { exact=client.FetchExactPage(ids,token); }
                catch (Exception ex)
                {
                    if (!IgdbReadOnly.IsProviderReadFailure(ex)) throw;
                    outcome.AvailabilityProbeFailed=true;
                }
            }
            // Preserve earlier completed records if a later publication fails.
            while (checks.Count>0)
            {
                token.ThrowIfCancellationRequested();
                var check=checks[0];
                var input=check.Input;
                var platforms=CatalogCore.TargetPlatforms(input);
                bool incomplete=false, anyUseful=false;
                foreach (var candidate in check.Candidates)
                {
                    CatalogGame record;
                    if (!exact.TryGetValue(candidate.Id,out record) ||
                        !WorkspaceIdentityRules.MatchesExact(input,candidate.Id,candidate.Name,record) ||
                        CatalogSmartResolver.DecisionFacts(input,record)!=CatalogSmartResolver.DecisionFacts(input,candidate))
                    {
                        incomplete=true;
                        continue;
                    }
                    var fields=new WorkspaceFieldPlan(record,platforms,input.MissingMask);
                    incomplete |= fields.IncompleteMask!=0;
                    anyUseful |= fields.AvailableMask!=0;
                }
                if (!anyUseful && !incomplete)
                {
                    check.Record.RecordCandidateNoAdditions();
                    check.Record.Evidence+="; "+CatalogScanRecord.CandidateNoAdditionsReason;
                }
                else if (!anyUseful)
                {
                    outcome.AvailabilityIncomplete.Add(input.Id);
                    check.Record.CandidateCheckIncomplete=true;
                    check.Record.Evidence+="; Exact candidate field data could not be verified. Retry the lookup.";
                }
                checks.RemoveAt(0);
                checkpoints.Add(check.Record,DateTime.UtcNow);
            }
        }

        internal WorkspaceScanOutcome Run(IEnumerable<CatalogInput> inputs,
            string clientId, string clientSecret, CancellationToken token,
            Action<int, int> report, IgdbReadOnly sharedClient = null,
            IDictionary<Guid,CatalogScanRecord> previous = null, ISet<Guid> draftIds = null,
            CatalogScanCache sharedCache = null, IDictionary<Guid,string> releaseOrigins = null)
        {
            if (inputs == null) throw new ArgumentNullException("inputs");
            if (String.IsNullOrWhiteSpace(clientId) || String.IsNullOrWhiteSpace(clientSecret))
                throw new ArgumentException("Configure Twitch / IGDB credentials first");
            var queue = inputs.ToList();
            if (queue.Count == 0 || queue.Count > CatalogScanCache.MaxRecords ||
                queue.Any(x => x == null || x.Id == Guid.Empty || x.MissingCount <= 0) ||
                queue.Select(x => x.Id).Distinct().Count() != queue.Count)
                throw new ArgumentException("Invalid or unbounded scan selection");

            var cache = sharedCache ?? new CatalogScanCache(dataPath);
            // Fail closed on damaged history. Every wave shares the same checked cache.
            if (sharedCache==null) cache.Load();
            else if (!cache.BelongsTo(dataPath))
                throw new InvalidOperationException("Lookup cache directory mismatch.");
            var confirmations = new CatalogConfirmedIdentities(dataPath);
            confirmations.Load();
            var checkpoints = new CatalogScanCheckpoint(cache);
            var outcome = new WorkspaceScanOutcome();
            CatalogInput checking = null;
            int completedWithoutCheckpoint=0;
            var pendingFields=new List<CandidateFieldCheck>();
            var journal=new EnrichmentJournal(dataPath,true);
            try
            {
                using (var owned = sharedClient == null ? new IgdbReadOnly(clientId, clientSecret) : null)
                {
                    var client = sharedClient ?? owned;
                    var origins=releaseOrigins ?? journal.ImportedReleaseValues();
                    foreach (var input in queue)
                    {
                        token.ThrowIfCancellationRequested();
                        input.CheckReleaseOrigin(origins);
                        CatalogScanRecord prior;
                        bool reusable = cache.TryGet(input,DateTime.UtcNow,out prior);
                        if (!reusable) cache.TryGetStored(input.Id,out prior);
                        bool hasDraft = draftIds != null && draftIds.Contains(input.Id);
                        bool confirmed = confirmations.Has(input.Id);
                        CatalogScanRecord expected;
                        // A stale caller snapshot must not overwrite a newer saved choice.
                        if (previous != null && previous.TryGetValue(input.Id,out expected) &&
                            !String.Equals(WorkspaceRefreshPolicy.StoredChoiceKey(expected),
                                WorkspaceRefreshPolicy.StoredChoiceKey(prior),StringComparison.Ordinal))
                        {
                            outcome.Retained++;
                            completedWithoutCheckpoint++;
                            if (report != null) report(++outcome.Completed,queue.Count);
                            else outcome.Completed++;
                            continue;
                        }
                        if (WorkspaceRefreshPolicy.PreserveChoice(prior, confirmed, hasDraft))
                        {
                            var choice=confirmations.Get(input.Id);
                            CatalogScanRecord stored;
                            cache.TryGetStored(input.Id,out stored);
                            var history=CatalogScanCache.NeedsDecisionHistory(input,choice,stored) ? journal.AllEntries() : null;
                            if (WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,stored,hasDraft,DateTime.UtcNow,history))
                            {
                                checking=input;
                                CatalogGame exact;
                                client.FetchExactPage(new List<long>{choice.IgdbId},token).TryGetValue(choice.IgdbId,out exact);
                                checking=null;
                                token.ThrowIfCancellationRequested();
                                var recovered=cache.RecoverConfirmedIdentity(input,stored,choice,exact,DateTime.UtcNow,token,journal);
                                if (recovered==null) outcome.AvailabilityIncomplete.Add(input.Id);
                                completedWithoutCheckpoint++;
                                if (report!=null) report(++outcome.Completed,queue.Count);
                                else outcome.Completed++;
                                continue;
                            }
                            long protectedId = 0;
                            bool canRefresh = !confirmed && !hasDraft && prior != null && prior.IdentityConflict==null &&
                                (reusable || WorkspaceRefreshPolicy.CanReplanProtected(input,prior,DateTime.UtcNow)) &&
                                Int64.TryParse(prior.CatalogId, out protectedId) && protectedId > 0;
                            if (canRefresh)
                            {
                                checking=input;
                                var exact = client.FetchById(protectedId, token);
                                checking=null;
                                token.ThrowIfCancellationRequested();
                                var refreshed = WorkspaceRefreshPolicy.RefreshProtected(input,prior,exact,DateTime.UtcNow);
                                if (refreshed != null) checkpoints.Add(refreshed,DateTime.UtcNow);
                                else {outcome.Retained++; completedWithoutCheckpoint++;}
                            }
                            else {outcome.Retained++; completedWithoutCheckpoint++;}
                            if (report != null) report(++outcome.Completed,queue.Count);
                            else outcome.Completed++;
                            continue;
                        }
                        // An invalid machine lookup is not current match evidence.
                        // Retain its identity only when local identity inputs still agree.
                        if (!reusable && !WorkspaceRefreshPolicy.CanReplanProtected(input,prior,DateTime.UtcNow)) prior = null;
                        var queries = CatalogCore.QueryVariants(input.Name, input.Platform);
                        checking=input;
                        var reviewPool=new List<CatalogGame>();
                        var match = Discover(input,queries,client,token,reviewPool);
                        if (match.ProviderCheckIncomplete)
                        {
                            outcome.FailedProviderInput=input;
                            outcome.Error=match.Reason;
                            break; // do not persist incomplete results or repeat a systemic failure
                        }
                        long savedId;
                        if (match.NoCompatibleMatch && prior!=null && Int64.TryParse(prior.CatalogId,out savedId) &&
                            savedId>0 && !reviewPool.Any(g=>g.Id==savedId &&
                                WorkspaceIdentityRules.CandidatePlatform(input,g)==IdentityPlatformFit.Incompatible))
                        {
                            var old=client.InspectCandidateIds(new List<long>{savedId},token,true).SingleOrDefault();
                            var fit=WorkspaceIdentityRules.CandidatePlatform(input,old);
                            if (fit!=IdentityPlatformFit.Incompatible)
                            {
                                match.NoCompatibleMatch=false;
                                match.LookupLimited=fit==IdentityPlatformFit.Unknown;
                                match.Reason=match.LookupLimited ? "Could not verify the former catalog suggestion." :
                                    "The former catalog suggestion still lists this platform. Check the intended release.";
                                if (!match.LookupLimited)
                                {
                                    match.MatchStatus="Review";
                                    match.ReviewLeads=new List<CatalogGame>{old};
                                }
                            }
                        }
                        checking=null;
                        var game = match.Game;
                        var record = new CatalogScanRecord {
                            GameId = input.Id, Name = input.Name, Platform = input.Platform,
                            MissingCount = input.MissingCount, MissingMask = input.MissingMask,
                            LocalReleaseYear = input.LocalReleaseYear,
                            SteamAppId = input.SteamAppId,
                            ScannedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                            NoCompatibleMatch=match.NoCompatibleMatch,
                            Candidate = game == null ? "(none)" : game.Name,
                            Status = match.MatchStatus, Evidence = match.Reason, AssessmentPolicy=CatalogScanRecord.CurrentAssessmentPolicy,
                            CatalogId = game == null ? "" : game.Id.ToString(CultureInfo.InvariantCulture),
                            Score = match.Score.ToString("0.000", CultureInfo.InvariantCulture),
                            AvailableMetadata = game == null ? "" :
                                (String.IsNullOrWhiteSpace(game.Summary) ? "" : "description ") +
                                (String.IsNullOrWhiteSpace(game.CoverImageId) ? "" : "cover ") +
                                (String.IsNullOrWhiteSpace(game.ScreenshotImageId) ? "" : "screenshot"),
                            Summary = game == null ? null : game.Summary,
                            CoverId = game == null ? null : game.CoverImageId,
                            ScreenshotId = game == null ? null : game.ScreenshotImageId,
                            Queries = String.Join(" | ", queries.Select(q => q.Text)),
                            FoundCount = match.CandidatesFound.ToString(CultureInfo.InvariantCulture),
                            ReleaseYear = game == null || game.FirstReleaseYear == 0 ? "" :
                                game.FirstReleaseYear.ToString(CultureInfo.InvariantCulture),
                            Alternatives = match.Alternatives == null ? "" : String.Join(" | ",
                                match.Alternatives.Select(g => g.Name + " [" + g.Id + "; " +
                                    String.Join("/", (g.Platforms ?? new List<string>()).Take(2)) + "]"))
                        };
                        token.ThrowIfCancellationRequested();
                        bool strict = CatalogCore.CanAutoPlan(match);
                        long priorId;
                        // This branch only handles machine suggestions. Discard a
                        // prior suggestion if the checked results include and rule it out.
                        bool ruledOut=match.AllCandidatesIncompatible && prior!=null &&
                            Int64.TryParse(prior.CatalogId,out priorId) && reviewPool.Any(g=>g.Id==priorId);
                        record = WorkspaceRefreshPolicy.ResolveDiscovery(ruledOut || match.NoCompatibleMatch ? null : prior,record,input,strict);
                        if (strict)
                        {
                            record.CollectionId=match.CollectionId;
                            record.BaseReleaseId=match.BaseReleaseId;
                            record.ProviderFacts=CatalogSmartResolver.DecisionFacts(input,game,match.CollectionId,match.BaseReleaseId);
                            record.StrictBinding = record.IdentityBinding();
                        }
                        if (!strict)
                        {
                            record.CandidateCheckIncomplete=match.LookupLimited && record.IdentityConflict==null;
                            match.ReviewLeads=match.ReviewLeads ?? new List<CatalogGame>();
                            outcome.Unresolved.Add(input.Id,match);
                        }
                        var plausible=match.PlausibleCandidates;
                        if (!strict && game!=null && match.CandidateScopeChecked && record.CatalogId.Length>0 && record.Status=="Review" &&
                            plausible!=null && plausible.Count>0 && plausible.Count<=MaxCandidatesForAvailability &&
                            plausible.Any(candidate=>candidate.Id==game.Id) &&
                            !match.ReviewLeads.Any(g=>!plausible.Any(candidate=>candidate.Id==g.Id)))
                        {
                            pendingFields.Add(new CandidateFieldCheck {Input=input,Record=record,Candidates=plausible});
                            if (pendingFields.Count==IgdbReadOnly.ExactPageSize/MaxCandidatesForAvailability)
                                CheckCandidateFields(pendingFields,client,checkpoints,outcome,token);
                        }
                        else checkpoints.Add(record, DateTime.UtcNow);
                        if (strict && game != null)
                            outcome.Strict.Add(new FreshStrictEvidence {Snapshot=input, IgdbId=game.Id,
                                CatalogTitle=game.Name, CacheTimestamp=record.ScannedUtc,ProviderFacts=record.ProviderFacts,CollectionId=record.CollectionId,BaseReleaseId=record.BaseReleaseId});
                        outcome.Completed++;
                        if (report != null) report(outcome.Completed, queue.Count);
                    }
                    if (outcome.Error==null) CheckCandidateFields(pendingFields,client,checkpoints,outcome,token);
                }
            }
            catch (OperationCanceledException) { outcome.Canceled = true; }
            catch (Exception ex)
            {
                outcome.Error = ex.Message;
                if (checking!=null && IgdbReadOnly.IsProviderReadFailure(ex)) outcome.FailedProviderInput=checking;
            }
            // Save the final short tail after success, cancellation, or error.
            // Existing fully checkpointed records remain intact on any failure.
            try
            {
                // Keep completed discovery on cancellation or failed field reads.
                // No unfinished candidate check can leave a negative marker.
                foreach (var check in pendingFields)
                    checkpoints.Add(check.Record,DateTime.UtcNow);
                checkpoints.Flush(DateTime.UtcNow,sharedCache==null);
            }
            catch (Exception ex)
            {
                outcome.Error = String.IsNullOrWhiteSpace(outcome.Error) ?
                    "Catalog cache could not be saved: " + ex.Message :
                    outcome.Error + "; cache save failed: " + ex.Message;
            }
            outcome.Completed = checkpoints.SavedCount + completedWithoutCheckpoint;
            return outcome;
        }
    }
}
