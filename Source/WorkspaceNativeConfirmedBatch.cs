using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    // Immutable-per-operation input, captured before a single batch approval.
    // Never interpret a selected row or cached score as import authorization.
    internal sealed class WorkspaceNativeBatchEntry
    {
        internal Guid GameId;
        internal long IgdbId;
        internal string CatalogTitle, ApprovedTitle;
        internal CatalogImportDraft Draft;
        // Fresh independently resolved evidence may come from this scan or its bound cache record.
        // Recomputed at final approval; never inferred from cached Strong status.
        internal bool FreshStrict;
        internal WorkspaceNativeApprovedSnapshot Snapshot;
    }

    internal sealed class WorkspaceNativeBatchResult
    {
        internal int Total, Applied, Skipped, Failed;
        internal bool Canceled;
        internal string Failure;
        internal readonly List<Guid> ProcessedGameIds = new List<Guid>();
        internal readonly List<Guid> AppliedGameIds = new List<Guid>();
        internal readonly Dictionary<Guid,string> Unfinished = new Dictionary<Guid,string>();
        internal readonly List<string> ItemFailures = new List<string>();
        internal readonly List<string> ArtworkWarnings = new List<string>();

        internal static WorkspaceNativeBatchResult Fatal(int total, string reason)
        {
            return new WorkspaceNativeBatchResult {
                Total=total, Failure=reason ?? "Batch setup failed."
            };
        }
    }

    // Sequential, fail-closed orchestration. Only WorkspaceNativeSingleImport
    // invokes the existing shared coordinator/writer and durable journals.
    // A batch is NOT a transaction. Committed entries retain independent undo.
    internal static class WorkspaceNativeConfirmedBatch
    {
        internal static WorkspaceNativeBatchResult Execute(IPlayniteAPI api,
            string dataPath, WorkspaceReviewContract reviewed,
            Func<Game,CatalogInput> liveSnapshot, Dispatcher dispatcher,
            IList<WorkspaceNativeBatchEntry> entries, string clientId,
            string clientSecret, CancellationToken cancellation,
            Action<int,int,int,string> onProgress, IgdbReadOnly sharedClient=null)
        {
            if (api==null || reviewed==null || liveSnapshot==null || dispatcher==null ||
                entries==null || entries.Count==0 ||
                entries.Count>WorkspaceReviewHandoff.MaximumSelectedGames ||
                reviewed.Count!=entries.Count ||
                String.IsNullOrWhiteSpace(clientId) ||
                String.IsNullOrWhiteSpace(clientSecret) ||
                entries.Any(x=>x==null || x.GameId==Guid.Empty || x.IgdbId<=0 ||
                    x.Snapshot==null || x.Snapshot.GameId!=x.GameId ||
                    String.IsNullOrWhiteSpace(x.CatalogTitle) ||
                    String.IsNullOrWhiteSpace(x.ApprovedTitle) ||
                    (x.Draft!=null && !CatalogImportDraft.Valid(x.Draft))) ||
                entries.Select(x=>x.GameId).Distinct().Count()!=entries.Count)
                throw new InvalidOperationException("Confirmed batch has incomplete or repeated game identities.");
            // Batch membership and every proposed title/draft are exact. This
            // read-only gate runs before any IGDB request or Playnite update.
            reviewed.EnsureSamePlan(entries.Select(x=>Tuple.Create(x.GameId,x.IgdbId,
                x.CatalogTitle,x.ApprovedTitle,x.Draft)));
            var result=new WorkspaceNativeBatchResult {Total=entries.Count};
            var persistence=new WorkspaceNativeSingleImport.BatchPersistence(dataPath);
            using (var owned=sharedClient==null ? new IgdbReadOnly(clientId,clientSecret) : null)
            {
                var client=sharedClient ?? owned;
                var ids=entries.Select(x=>x.IgdbId).Distinct().ToList();
                var exact=new Dictionary<long,CatalogGame>();
                for (int start=0;start<ids.Count;start+=IgdbReadOnly.ExactPageSize)
                {
                    if (cancellation.IsCancellationRequested) {result.Canceled=true;return result;}
                    var page=ids.GetRange(start,Math.Min(IgdbReadOnly.ExactPageSize,ids.Count-start));
                    try
                    {
                        foreach(var pair in client.FetchExactPage(page,cancellation)) exact.Add(pair.Key,pair.Value);
                    }
                    catch(OperationCanceledException)
                    {
                        if (!cancellation.IsCancellationRequested) throw;
                        result.Canceled=true;return result;
                    }
                }
                foreach (var entry in entries)
                {
                    if (cancellation.IsCancellationRequested)
                    {
                        result.Canceled=true;
                        break;
                    }
                    try
                    {
                        // Rechecks user-confirmed identity on disk, live Playnite
                        // snapshot, exact IGDB ID/title/platform, and recovery ledger
                        // before calling the one established journaled writer.
                        CatalogGame record;
                        if (!exact.TryGetValue(entry.IgdbId,out record))
                            throw new ImportItemUnavailableException("Exact IGDB record is missing.");
                        var outcome=entry.FreshStrict ?
                            WorkspaceNativeSingleImport.ExecuteStrict(api,dataPath,reviewed,liveSnapshot,entry.Snapshot,
                                dispatcher,entry.GameId,entry.IgdbId,entry.CatalogTitle,entry.ApprovedTitle,entry.Draft,
                                clientId,clientSecret,cancellation,client,record,persistence) :
                            WorkspaceNativeSingleImport.Execute(api,dataPath,reviewed,liveSnapshot,entry.Snapshot,
                                dispatcher,entry.GameId,entry.IgdbId,entry.CatalogTitle,entry.ApprovedTitle,entry.Draft,
                                clientId,clientSecret,cancellation,client,record,persistence);
                        if (outcome==null)
                            throw new InvalidOperationException("Native importer returned no result.");
                        if (outcome.NoChanges && outcome.HasOmissions)
                            result.Failed++;
                        else if (outcome.NoChanges) result.Skipped++;
                        else
                        {
                            result.Applied++;
                            result.AppliedGameIds.Add(entry.GameId);
                        }
                        if (outcome.HasOmissions)
                        {
                            result.ArtworkWarnings.Add(entry.Snapshot.Name+": omitted "+outcome.OmittedArtwork);
                            result.Unfinished[entry.GameId]="Artwork unavailable: "+outcome.OmittedArtwork;
                        }
                        else result.ProcessedGameIds.Add(entry.GameId);
                        if (onProgress!=null)
                        {
                            try {onProgress(result.Applied+result.Skipped+result.Failed,result.Total,
                                result.Applied,entry.Snapshot.Name);}
                            catch (Exception) { /* UI progress cannot rewrite a committed outcome. */ }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        // A cancellation is checked before the next write. No
                        // already-started journaled transaction is interrupted.
                        if (cancellation.IsCancellationRequested) result.Canceled=true;
                        else {result.Failed++;result.Failure=entry.Snapshot.Name+": unexpected interruption; inspect recovery.";}
                        break;
                    }
                    catch (Exception ex)
                    {
                        result.Failed++;
                        result.Unfinished[entry.GameId]=ex.Message;
                        if (ImportFailurePolicy.CanContinue(dataPath,ex))
                        {
                            result.ItemFailures.Add(entry.Snapshot.Name+": "+ex.Message);
                            continue;
                        }
                        result.Failure=entry.Snapshot.Name+": "+ex.Message+
                            (ex is ImportItemUnavailableException ? " Recovery check did not permit continuation." : "");
                        break;
                    }
                }
            }
            return result;
        }
    }
}
