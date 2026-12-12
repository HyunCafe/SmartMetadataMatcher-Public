using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    internal sealed class AutomaticScanItem
    {
        internal CatalogInput Input;
        internal WorkspaceNativeApprovedSnapshot Before;
        internal CatalogScanRecord Saved;
        internal bool HasDraft;
        internal string StaleChoiceKey;
        internal ConfirmedIdentity ExpectedConfirmation;
        internal CatalogScanRecord RecoveryPrior;
        internal bool RecoverConfirmation;
    }

    internal sealed class AutomaticScanResult
    {
        internal int Applied, Unchanged;
        internal readonly List<EnrichmentEntry> UpdatedEntries = new List<EnrichmentEntry>();
        internal readonly List<KeyValuePair<Guid,string>> NoChangeDetails = new List<KeyValuePair<Guid,string>>();
        internal readonly List<KeyValuePair<Guid,string>> NoCatalogMatch = new List<KeyValuePair<Guid,string>>();
        internal readonly List<KeyValuePair<Guid,string>> CouldNotCheck = new List<KeyValuePair<Guid,string>>();
        internal void NoChange(CatalogInput input,string reason)
        {
            Unchanged++;
            NoChangeDetails.Add(new KeyValuePair<Guid,string>(input.Id,input.Name+" — No change: "+reason));
        }
        internal void NotChecked(CatalogInput input,string reason)
        {
            CouldNotCheck.Add(new KeyValuePair<Guid,string>(input.Id,input.Name+" — Incomplete: "+reason));
        }
        internal void NoMatch(CatalogInput input,CatalogScanRecord saved)
        {
            NoCatalogMatch.Add(new KeyValuePair<Guid,string>(input.Id,
                input.Name+" — No compatible record in the checked catalog."));
            ReviewEvidence[input.Id]=saved.Evidence;
        }
        internal readonly List<KeyValuePair<Guid,string>> RecoveryRequired = new List<KeyValuePair<Guid,string>>();
        internal void NeedsRecovery(CatalogInput input,string reason)
        {
            RecoveryRequired.Add(new KeyValuePair<Guid,string>(input.Id,input.Name+" — Write outcome requires inspection: "+reason));
        }
        internal string StopReason;
        internal readonly List<KeyValuePair<Guid,string>> FieldWarnings = new List<KeyValuePair<Guid,string>>();
        internal readonly List<KeyValuePair<Guid,string>> Exceptions = new List<KeyValuePair<Guid,string>>();
        internal readonly HashSet<Guid> IdentityExceptions = new HashSet<Guid>();
        internal readonly Dictionary<Guid,List<CatalogGame>> IdentityAlternatives = new Dictionary<Guid,List<CatalogGame>>();
        internal readonly Dictionary<Guid,string> ReviewEvidence = new Dictionary<Guid,string>();
        internal void ForIdentityReview(CatalogInput input,string reason,string evidence=null)
        {
            IdentityExceptions.Add(input.Id);
            if (!String.IsNullOrWhiteSpace(evidence)) ReviewEvidence[input.Id]=evidence;
            ForReview(input,reason);
        }
        internal void ForReview(CatalogInput input,string reason)
        {
            Exceptions.Add(new KeyValuePair<Guid,string>(input.Id,input.Name+" · "+input.Platform+" — "+reason));
        }
        internal bool ReplaceIncomplete(Guid id,AutomaticScanResult retry)
        {
            if (!CouldNotCheck.Any(row=>row.Key==id) ||
                retry.UpdatedEntries.Any(entry=>entry.GameId!=id) ||
                retry.NoChangeDetails.Concat(retry.Exceptions).Concat(retry.NoCatalogMatch)
                    .Concat(retry.CouldNotCheck).Concat(retry.RecoveryRequired).Any(row=>row.Key!=id) ||
                retry.Applied+retry.Unchanged+retry.Exceptions.Count+retry.NoCatalogMatch.Count+
                    retry.CouldNotCheck.Count+retry.RecoveryRequired.Count!=1) return false;
            CouldNotCheck.RemoveAll(row=>row.Key==id);
            ReviewEvidence.Remove(id);
            Applied+=retry.Applied;
            Unchanged+=retry.Unchanged;
            UpdatedEntries.AddRange(retry.UpdatedEntries);
            FieldWarnings.AddRange(retry.FieldWarnings);
            NoChangeDetails.AddRange(retry.NoChangeDetails);
            NoCatalogMatch.AddRange(retry.NoCatalogMatch);
            CouldNotCheck.AddRange(retry.CouldNotCheck);
            RecoveryRequired.AddRange(retry.RecoveryRequired);
            Exceptions.AddRange(retry.Exceptions);
            IdentityExceptions.UnionWith(retry.IdentityExceptions);
            foreach (var row in retry.IdentityAlternatives) IdentityAlternatives[row.Key]=row.Value;
            foreach (var row in retry.ReviewEvidence) ReviewEvidence[row.Key]=row.Value;
            return true;
        }
        internal int NotProcessed(int count)
        {
            return count-Applied-Unchanged-Exceptions.Count-NoCatalogMatch.Count-CouldNotCheck.Count-RecoveryRequired.Count;
        }
        internal string Progress(int count,string phase)
        {
            return (Applied+Unchanged+Exceptions.Count+NoCatalogMatch.Count+CouldNotCheck.Count+RecoveryRequired.Count)+" / "+count+" finished · "+phase;
        }
        internal string Summary(int count)
        {
            var totals=new List<string>{Applied+" updated"};
            if (Unchanged>0) totals.Add(Unchanged+" with no changes");
            if (Exceptions.Count>0) totals.Add(Exceptions.Count+" for review");
            if (NoCatalogMatch.Count>0) totals.Add(NoCatalogMatch.Count+" without a catalog match");
            if (CouldNotCheck.Count>0) totals.Add(CouldNotCheck.Count+" incomplete");
            if (RecoveryRequired.Count>0) totals.Add(RecoveryRequired.Count+" need recovery inspection");
            if (NotProcessed(count)>0) totals.Add(NotProcessed(count)+" not processed");
            return String.Join("  ·  ",totals)+
                (FieldWarnings.Count==0 ? "" : "\n"+FieldWarnings.Count+" updated with fields left for review.")+
                (StopReason==null ? "" : "\n"+StopReason);
        }
    }

    // A single invocation owns this named scope. Authorization never enters the cache.
    internal sealed class AutomaticScanOperation
    {
        private readonly List<AutomaticScanItem> scope;
        private int started;
        private AutomaticScanOperation(List<AutomaticScanItem> items) {scope=items;}

        internal static AutomaticScanOperation Authorize(IEnumerable<AutomaticScanItem> items,
            bool accepted, bool backupAcknowledged)
        {
            if (!accepted || !backupAcknowledged) throw new InvalidOperationException("Backup and operation approval required.");
            var selected=items.ToList();
            new WorkspaceReviewHandoff(selected.Select(x=>x.Input.Id));
            if (selected.Any(x=>x.Before == null || x.Before.GameId!=x.Input.Id || x.Input.MissingCount<=0))
                throw new InvalidOperationException("Invalid automatic scan scope.");
            return new AutomaticScanOperation(selected);
        }

        // The saved choice remains actionable. The existing resolver opens
        // alternative search when the player selects this decision.
        private static void ForProtectedReview(AutomaticScanResult result,CatalogInput input,string reason)
        {
            result.ForIdentityReview(input,reason+" Saved choice retained.");
        }

        private static bool SameLookupSnapshot(CatalogScanRecord current,CatalogScanRecord expected)
        {
            return current==null || expected==null ? current==expected :
                current.IdentityBinding()==expected.IdentityBinding() && current.Status==expected.Status &&
                current.Queries==expected.Queries && current.IdentityConflict==expected.IdentityConflict &&
                current.NoCompatibleMatch==expected.NoCompatibleMatch &&
                current.CandidateCheckIncomplete==expected.CandidateCheckIncomplete;
        }

        private static void ScheduleConfirmedRecovery(AutomaticScanItem item,ConfirmedIdentity choice,
            CatalogScanRecord stored,List<AutomaticScanItem> eligible)
        {
            item.RecoveryPrior=stored==null ? null : stored.DetachedCopy();
            item.Saved=WorkspaceRefreshPolicy.ConfirmationTarget(item.Input,choice);
            item.RecoverConfirmation=true;
            eligible.Add(item);
        }

        private static void ReportUnresolved(AutomaticScanItem item,CatalogScanRecord saved,
            WorkspaceScanOutcome scan,AutomaticScanResult result,Dispatcher dispatcher,IPlayniteAPI api)
        {
            var input=item.Input;
            bool current=false;
            dispatcher.Invoke(new Action(()=>current=item.Before.Matches(api.Database.Games[input.Id])));
            if (!current)
            {
                result.ForReview(input,"Local game changed.");
                return;
            }
            if (saved!=null && saved.HasRecentCandidateNoAdditions(input,DateTime.UtcNow))
            {
                result.NoChange(input,CatalogScanRecord.CandidateNoAdditionsReason);
                return;
            }
            if (saved!=null && saved.HasRecentNoCompatibleMatch(input,null,DateTime.UtcNow))
            {
                result.NoMatch(input,saved);
                return;
            }
            CatalogMatch match;
            if (scan!=null && scan.Unresolved.TryGetValue(input.Id,out match))
            {
                result.ReviewEvidence[input.Id]=match.Reason;
                if (match.ReviewLeads.Count>0)
                    result.IdentityAlternatives[input.Id]=match.ReviewLeads;
                if (match.LookupLimited)
                {
                    result.NotChecked(input,"Could not finish checking the catalog.");
                    return;
                }
                if (scan.AvailabilityIncomplete.Contains(input.Id))
                {
                    result.NotChecked(input,"Could not establish missing-field availability for the candidate set.");
                    return;
                }
            }
            result.ForIdentityReview(input,"Verify the intended game or release.");
        }

        private static void InvestigatePlatformConflict(AutomaticScanItem item,CatalogScanCache cache,
            CatalogConfirmedIdentities confirmations,IgdbReadOnly client,CancellationToken token,AutomaticScanResult result,
            Dispatcher dispatcher,IPlayniteAPI api)
        {
            var input=item.Input;
            var pool=new List<CatalogGame>();
            var match=WorkspaceCatalogLookup.Discover(input,CatalogCore.QueryVariants(input.Name,input.Platform),client,token,pool);
            bool unchanged=false;
            dispatcher.Invoke(new Action(()=>unchanged=item.Before.Matches(api.Database.Games[input.Id])));
            confirmations.Load();
            if (!unchanged || !CatalogConfirmedIdentities.SameDecision(item.ExpectedConfirmation,confirmations.Get(input.Id)))
            {
                result.ForReview(input,"The local game or saved choice changed during lookup.");
                return;
            }
            long savedId=item.ExpectedConfirmation.IgdbId;
            bool savedIdDisagrees=pool.Any(g=>g.Id==savedId &&
                WorkspaceIdentityRules.CandidatePlatform(input,g)==IdentityPlatformFit.Compatible);
            if (match.LookupLimited || match.ProviderCheckIncomplete || savedIdDisagrees)
            {
                var incomplete=item.Saved.DetachedCopy();
                incomplete.CandidateCheckIncomplete=true;
                incomplete.Evidence=savedIdDisagrees ? "Exact and discovery results disagree on the saved ID's platform." : match.Reason;
                cache.ReplaceCheckedIdentity(input,item.Saved,incomplete,DateTime.UtcNow,token);
                result.ReviewEvidence[input.Id]=incomplete.Evidence;
                result.NotChecked(input,"Replacement catalog lookup was incomplete. Saved choice retained.");
                if (match.ReviewLeads!=null && !savedIdDisagrees)
                {
                    var checkedLeads=match.ReviewLeads.Where(g=>g.Id!=savedId).ToList();
                    if (checkedLeads.Count>0) result.IdentityAlternatives[input.Id]=checkedLeads;
                }
                if (match.ProviderCheckIncomplete) throw new InvalidOperationException("Provider replacement lookup failed.");
                return;
            }
            if (match.NoCompatibleMatch)
            {
                var checkedRecord=item.Saved.DetachedCopy();
                checkedRecord.NoCompatibleMatch=true;
                checkedRecord.NoCompatibleChoice=item.ExpectedConfirmation.ConfirmedUtc;
                checkedRecord.AssessmentPolicy=CatalogScanRecord.CurrentAssessmentPolicy;
                checkedRecord.SteamAppId=input.SteamAppId;
                checkedRecord.Evidence=item.Saved.IdentityConflict+" Saved choice retained. "+match.Reason;
                cache.ReplaceCheckedIdentity(input,item.Saved,checkedRecord,DateTime.UtcNow,token);
                result.NoMatch(input,checkedRecord);
                return;
            }
            var leads=match.ReviewLeads ?? CatalogSmartResolver.ReviewAlternatives(input,pool);
            leads=leads.Where(g=>g.Id!=savedId).ToList();
            if (leads.Count>0) result.IdentityAlternatives[input.Id]=leads;
            result.ForIdentityReview(input,"The saved match conflicts with this platform. Saved choice retained.",match.Reason);
        }

        internal AutomaticScanResult Run(IPlayniteAPI api,string path,Dispatcher dispatcher,
            Func<Game,CatalogInput> live,CatalogCredentialData credentials,CancellationToken token,Action<string> progress,IgdbReadOnly sharedClient=null)
        {
            if (Interlocked.Exchange(ref started,1)!=0)
                throw new InvalidOperationException("This scan authorization has already been used.");
            var result=new AutomaticScanResult();
            CatalogScanCache cache=null;
            bool needsCompaction=false;
            try
            {
                var persistence=new WorkspaceNativeSingleImport.BatchPersistence(path);
                var journal=persistence.Journal;
                var history=journal.AllEntries();
                if (!CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),history).AllowsWrites)
                    throw new InvalidOperationException("Resolve pending recovery in History first.");
                using (var owned=sharedClient==null ? new IgdbReadOnly(credentials.ClientId,credentials.ClientSecret) : null)
                {
                    var client=sharedClient ?? owned;
                    var confirmations=new CatalogConfirmedIdentities(path);
                    confirmations.Load();
                    cache=persistence.Cache;
                    cache.Load();
                    var ready=new List<AutomaticScanItem>();
                    var platformConflicts=new List<AutomaticScanItem>();
                    var pending=new Queue<AutomaticScanItem>();
                    progress(result.Progress(scope.Count,"Checking authorized scope"));
                    foreach (var item in scope)
                    {
                        token.ThrowIfCancellationRequested();
                        CatalogScanRecord saved;
                        cache.TryGet(item.Input,DateTime.UtcNow,out saved);
                        var choice=confirmations.Get(item.Input.Id);
                        if (!CatalogConfirmedIdentities.SameDecision(item.ExpectedConfirmation,choice))
                        {
                            result.ForReview(item.Input,"Saved identity decision changed; review required.");
                            continue;
                        }
                        var now=DateTime.UtcNow;
                        CatalogScanRecord stored;
                        cache.TryGetStored(item.Input.Id,out stored);
                        bool stale=item.StaleChoiceKey!=null;
                        if (item.HasDraft || (stale ?
                            !WorkspaceRefreshPolicy.MatchesStaleChoice(cache,item.Input,now,item.StaleChoiceKey) :
                            !SameLookupSnapshot(saved,item.Saved)))
                        {
                            result.ForReview(item.Input,"A draft or saved choice needs review.");
                            continue;
                        }
                        if (choice!=null && !WorkspaceRefreshPolicy.CanRecoverConfirmation(
                            item.Input,choice,stored,item.HasDraft,now,history))
                        {
                            ForProtectedReview(result,item.Input,"Saved choice needs a new decision.");
                            continue;
                        }
                        if (choice==null && WorkspaceRefreshPolicy.PreserveChoice(stored,false,item.HasDraft))
                        {
                            ForProtectedReview(result,item.Input,"Confirm the saved game and platform.");
                            continue;
                        }
                        if (saved!=null && saved.HasRecentNoCompatibleMatch(item.Input,choice,now))
                        {
                            bool unchanged=false;
                            dispatcher.Invoke(new Action(()=>unchanged=item.Before.Matches(api.Database.Games[item.Input.Id])));
                            if (unchanged) result.NoMatch(item.Input,saved);
                            else result.ForReview(item.Input,"Local game changed.");
                            continue;
                        }
                        bool confirmed=saved!=null && choice!=null &&
                            confirmations.TryMatch(item.Input.Id,item.Input.Name,item.Input.Platform,choice.IgdbId,saved.Candidate,history) &&
                            saved.CatalogId==choice.IgdbId.ToString(CultureInfo.InvariantCulture);
                        if (saved!=null && (confirmed || saved.HasCurrentPolicyBinding()) &&
                            saved.HasRecentNoAdditions(item.Input,now))
                        {
                            bool unchanged=false;
                            dispatcher.Invoke(new Action(()=>unchanged=item.Before.Matches(api.Database.Games[item.Input.Id])));
                            if (unchanged) result.NoChange(item.Input,"Recent exact check found no additions for: "+CatalogEnrichmentNeeds.Describe(item.Input.MissingMask));
                            else result.ForReview(item.Input,"Local game changed.");
                            continue;
                        }
                        if (choice!=null)
                        {
                            ScheduleConfirmedRecovery(item,choice,stored,ready);
                            continue;
                        }
                        if (CatalogCore.TargetPlatforms(item.Input).Length==0)
                        {
                            result.NotChecked(item.Input,"Playnite platform mapping is unavailable.");
                            continue;
                        }
                        if (saved!=null && saved.HasRecentCandidateNoAdditions(item.Input,now))
                        {
                            bool unchanged=false;
                            dispatcher.Invoke(new Action(()=>unchanged=item.Before.Matches(api.Database.Games[item.Input.Id])));
                            if (unchanged) result.NoChange(item.Input,CatalogScanRecord.CandidateNoAdditionsReason);
                            else result.ForReview(item.Input,"Local game changed.");
                            continue;
                        }
                        if (saved==null || !saved.HasFreshProof(now)) pending.Enqueue(item);
                        else ready.Add(item);
                    }
                    var phase=System.Diagnostics.Stopwatch.StartNew();
                    long discoveryMs=0, fieldsMs=0;
                    int discoveryCount=0;
                    int nextWaveSize=CatalogScanCheckpoint.DefaultInterval;
                    var releaseOrigins=history.Where(e=>e.Committed && !e.Undone && e.ChangedRelease)
                        .GroupBy(e=>e.GameId).ToDictionary(g=>g.Key,g=>g.First().AfterRelease);
                    while (ready.Count>0 || pending.Count>0)
                    {
                        token.ThrowIfCancellationRequested();
                        WorkspaceScanOutcome scan=null;
                        if (ready.Count==0)
                        {
                            // Fast first result and efficient later exact pages.
                            while (ready.Count<nextWaveSize && pending.Count>0) ready.Add(pending.Dequeue());
                            nextWaveSize=IgdbReadOnly.ExactPageSize;
                            var previous=ready.Where(x=>x.Saved!=null).ToDictionary(x=>x.Input.Id,x=>x.Saved);
                            phase.Restart();
                            needsCompaction=true;
                            scan=new WorkspaceCatalogLookup(path).Run(ready.Select(x=>x.Input),credentials.ClientId,
                                credentials.ClientSecret,token,(done,total)=>progress(result.Progress(scope.Count,"Matching "+done+" / "+total)),
                                client,previous,sharedCache:cache,releaseOrigins:releaseOrigins);
                            discoveryMs+=phase.ElapsedMilliseconds;
                            discoveryCount+=scan.Completed;
                            token.ThrowIfCancellationRequested();
                            if (scan.Error!=null)
                            {
                                if (scan.FailedProviderInput!=null)
                                    result.NotChecked(scan.FailedProviderInput,scan.Error);
                                throw new InvalidOperationException(scan.Error);
                            }
                        }
                        var byId=new Dictionary<long,List<AutomaticScanItem>>();
                        foreach (var item in ready)
                        {
                            CatalogScanRecord saved;
                            long id;
                            if (item.RecoverConfirmation || item.StaleChoiceKey!=null) saved=item.Saved;
                            else cache.TryGet(item.Input,DateTime.UtcNow,out saved);
                            if (saved==null || !Int64.TryParse(saved.CatalogId,out id) || id<=0 ||
                                (!item.RecoverConfirmation && !saved.HasFreshProof(DateTime.UtcNow)))
                            {
                                ReportUnresolved(item,saved,scan,result,dispatcher,api);
                                continue;
                            }
                            // An unprotected machine suggestion may be replaced by
                            // newly proven strict evidence during the authorized scan.
                            // No saved manual decision or draft may be silently replaced.
                            if (WorkspaceRefreshPolicy.ReplacedIdentity(item.Saved,saved) &&
                                (!saved.HasFreshProof(DateTime.UtcNow) || WorkspaceRefreshPolicy.PreserveChoice(
                                    item.Saved,confirmations.Has(item.Input.Id),item.HasDraft)))
                            {
                                result.ForIdentityReview(item.Input,"The new suggestion differs from the previous match. Choose the correct game.");
                                continue;
                            }
                            item.Saved=saved;
                            if (!byId.ContainsKey(id)) byId.Add(id,new List<AutomaticScanItem>());
                            byId[id].Add(item);
                        }
                        var ids=byId.Keys.ToList();
                        for (int start=0;start<ids.Count;start+=IgdbReadOnly.ExactPageSize)
                        {
                            token.ThrowIfCancellationRequested();
                            var page=ids.GetRange(start,Math.Min(IgdbReadOnly.ExactPageSize,ids.Count-start));
                            progress(result.Progress(scope.Count,"Checking exact fields for "+page.Count+" identities"));
                            phase.Restart();
                            Dictionary<long,CatalogGame> records;
                            try { records=client.FetchExactPage(page,token); }
                            catch (Exception ex)
                            {
                                if (!IgdbReadOnly.IsProviderReadFailure(ex)) throw;
                                foreach (var failedId in page)
                                foreach (var failed in byId[failedId])
                                    result.NotChecked(failed.Input,"Exact identity and field check for IGDB "+failedId+". "+
                                        IgdbReadOnly.ReadFailureDescription(ex));
                                throw; // stop on a systemic provider failure, do not hammer subsequent pages
                            }
                            fieldsMs+=phase.ElapsedMilliseconds;
                            foreach (var id in page)
                            foreach (var item in byId[id])
                            {
                                token.ThrowIfCancellationRequested();
                                var input=item.Input;
                                CatalogGame exact;
                                bool strict=!item.RecoverConfirmation;
                                records.TryGetValue(id,out exact);
                                string conflict=WorkspaceIdentityRules.ExactConflict(input,id,item.Saved.Candidate,exact);
                                bool unchanged=false;
                                dispatcher.Invoke(new Action(()=>unchanged=item.Before.Matches(api.Database.Games[input.Id])));
                                if (!unchanged)
                                {
                                    result.ForReview(input,"local game changed");
                                    continue;
                                }
                                if (!WorkspaceIdentityRules.HasComparableIdentity(exact,id))
                                {
                                    result.NotChecked(input,"Identity check: IGDB did not return a verifiable record for ID "+id+".");
                                    continue;
                                }
                                if (item.RecoverConfirmation)
                                {
                                    item.Saved=cache.RecoverConfirmedIdentity(input,item.RecoveryPrior,item.ExpectedConfirmation,
                                        exact,DateTime.UtcNow,token,journal);
                                    conflict=item.Saved.IdentityConflict;
                                    needsCompaction=true;
                                }
                                bool factsChanged=conflict==null && strict &&
                                    (!item.Saved.MatchesProviderFacts(input,exact) || !CatalogSmartResolver.LiveIdentityCompatible(input,exact,collectionId:item.Saved.CollectionId,baseReleaseId:item.Saved.BaseReleaseId));
                                if (conflict!=null || factsChanged)
                                {
                                    var rejected=item.RecoverConfirmation ? item.Saved :
                                        factsChanged ? WorkspaceRefreshPolicy.InvalidateMachineProof(input,item.Saved) :
                                        WorkspaceRefreshPolicy.RejectIdentity(input,item.Saved,conflict);
                                    if (!item.RecoverConfirmation)
                                        cache.ReplaceCheckedIdentity(input,item.Saved,rejected,DateTime.UtcNow,token);
                                    needsCompaction=true;
                                    // Only a warm machine proof gets a rediscovery attempt.
                                    // A wave's new proof and a protected choice already had their check.
                                    if (scan==null && !WorkspaceRefreshPolicy.PreserveChoice(item.Saved,
                                        confirmations.Has(input.Id),item.HasDraft))
                                    {
                                        item.Saved=rejected;
                                        pending.Enqueue(item);
                                    }
                                    else if (factsChanged) result.NotChecked(input,"IGDB decision evidence changed during matching; no metadata changed. Try again later.");
                                    else if (item.RecoverConfirmation &&
                                        CatalogConfirmedIdentities.SameDisplayText(item.ExpectedConfirmation.CatalogTitle,exact.Name) &&
                                        WorkspaceIdentityRules.CandidatePlatform(input,exact)==IdentityPlatformFit.Incompatible)
                                        platformConflicts.Add(item);
                                    else if (WorkspaceRefreshPolicy.PreserveChoice(item.Saved,confirmations.Has(input.Id),item.HasDraft))
                                        ForProtectedReview(result,input,conflict);
                                    else result.ForIdentityReview(input,conflict);
                                    continue;
                                }
                                if (strict && !item.Saved.HasFreshProof(DateTime.UtcNow))
                                {
                                    result.NotChecked(input,"Match verification expired during this scan. Retry the game.");
                                    continue;
                                }
                                var comparison=WorkspaceLiveComparison.Build(input,exact,id,exact.Name);
                                needsCompaction = cache.SaveExactAvailability(input,item.Saved,comparison,DateTime.UtcNow,token) || needsCompaction;
                                if (comparison.PossibleAdditions==0)
                                {
                                    if (comparison.IncompleteMask!=0) result.NotChecked(input,"Exact field check · IGDB "+id+" — "+comparison.UnavailableFields);
                                    else result.NoChange(input,comparison.UnavailableFields);
                                    continue;
                                }
                                // A member's release date and images may describe its standalone release.
                                // Automatic mode can still import other verified missing member fields.
                                bool collection=strict && item.Saved.CollectionId>0;
                                var held=collection ? comparison.Fields.Where(field=>field.MayAdd &&
                                    (field.Field=="Release date" || field.Field=="Cover" || field.Field=="Background" ||
                                     field.Field=="Icon")).Select(field=>field.Field).ToList() : comparison.ArtworkForReview;
                                CatalogImportDraft fieldLimits=null;
                                var warnings=new List<string>();
                                if (comparison.IncompleteMask!=0)
                                    warnings.Add("Incomplete IGDB data for "+CatalogEnrichmentNeeds.Describe(comparison.IncompleteMask)+".");
                                if (held.Count>0)
                                {
                                    fieldLimits=WorkspaceDraftPolicy.New(input,comparison);
                                    foreach (var field in held) WorkspaceDraftPolicy.SetIncluded(fieldLimits,field,false);
                                    warnings.Add("Review "+String.Join(", ",held)+(collection
                                        ? ": IGDB lists these for the member and does not verify them for this collection release."
                                        : ": IGDB lists several platforms without identifying the artwork's platform."));
                                    if (held.Count==comparison.PossibleAdditions)
                                    {
                                        result.ForReview(input,String.Join(" ",warnings));
                                        continue;
                                    }
                                }
                                var proof=strict ? item.Saved.RestoreProof(input,id) : null;
                                var review=WorkspaceReviewContract.MissingFields(input,exact,item.Saved,proof,fieldLimits);
                                progress(result.Progress(scope.Count,"Applying verified missing fields: "+input.Name));
                                try
                                {
                                    var outcome=WorkspaceNativeSingleImport.ExecuteCore(api,path,review,live,item.Before,
                                        dispatcher,input.Id,id,exact.Name,input.Name,fieldLimits,credentials.ClientId,
                                        credentials.ClientSecret,token,strict,client,exact,false,persistence);
                                    if (outcome.HasOmissions) warnings.Add("Omitted artwork: "+outcome.OmittedArtwork+".");
                                    if (outcome.NoChanges && outcome.HasOmissions)
                                        result.NotChecked(input,String.Join(" ",warnings));
                                    else if (outcome.NoChanges && warnings.Count>0) result.ForReview(input,String.Join(" ",warnings));
                                    else if (outcome.NoChanges) result.NoChange(input,"Writer completed without changes; no journaled update.");
                                    else
                                    {
                                        result.Applied++;
                                        result.UpdatedEntries.Add(outcome.Entry);
                                        if (warnings.Count>0)
                                            result.FieldWarnings.Add(new KeyValuePair<Guid,string>(input.Id,String.Join(" ",warnings)));
                                    }
                                }
                                catch (ImportItemUnavailableException ex)
                                {
                                    if (!ImportFailurePolicy.CanContinue(path,ex))
                                    {
                                        result.NeedsRecovery(input,"Recovery check did not permit continuation.");
                                        throw new InvalidOperationException("Recovery check did not permit continuation.",ex);
                                    }
                                    result.NotChecked(input,ex.Message);
                                }
                                catch (ImportWriteOutcomeUnknownException ex)
                                {
                                    result.NeedsRecovery(input,ex.Message);
                                    throw; // never retry an uncertain commit
                                }
                            }
                        }
                        ready.Clear();
                    }
                    foreach (var item in platformConflicts)
                    {
                        token.ThrowIfCancellationRequested();
                        progress(result.Progress(scope.Count,"Checking alternatives for "+item.Input.Name));
                        phase.Restart();
                        InvestigatePlatformConflict(item,cache,confirmations,client,token,result,dispatcher,api);
                        discoveryMs+=phase.ElapsedMilliseconds;
                        discoveryCount++;
                    }
                    Playnite.SDK.LogManager.GetLogger().Info(String.Format(CultureInfo.InvariantCulture,
                        "SMM scan/apply: discovery={0}/{1}ms exact={2}/{3}ms oauth={4} media={5}/{6}ms commit={7}ms updated={8} scope={9} matched_games={10} review={11} cache_hits={12} rival_details_reused={13}",
                        client.DiscoveryRequests,discoveryMs,client.ExactRequests,fieldsMs,client.OAuthRequests,
                        client.MediaRequests,client.MediaMilliseconds,client.CommitMilliseconds,result.Applied,
                        scope.Count,discoveryCount,result.Exceptions.Count,client.DiscoveryCacheHits,client.ReusedRivalDetails));
                }
            }
            catch(OperationCanceledException) { result.StopReason=token.IsCancellationRequested ?
                "Stopped at a safe boundary." : "Unexpected interruption; inspect History / Recovery."; }
            catch(Exception ex) {result.StopReason="Stopped: "+ex.Message;}
            finally
            {
                if (needsCompaction)
                {
                    try
                    {
                        cache.Load();
                        cache.CompactPending(DateTime.UtcNow);
                    }
                    catch (Exception ex)
                    {
                        result.StopReason=(result.StopReason??"")+" Saved lookup checkpoints could not be compacted: "+ex.Message;
                    }
                }
            }
            return result;
        }
    }
}
