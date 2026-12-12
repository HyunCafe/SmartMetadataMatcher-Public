using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SmartMetadataMatcher
{
    // Read-only provider discovery for saved suggestions. The cache binds each
    // completed proof after the caller checks the current Playnite inputs.
    // Not a writer, not a persisted identity, and never import authorization.
    internal static class WorkspaceFreshStrictLookup
    {
        internal static void Check(
            IList<Tuple<CatalogInput,long,string,string>> requests,
            string clientId,string clientSecret,CancellationToken token,
            Action<FreshStrictEvidence> accepted,
            Action<int> progress, IDictionary<Guid,string> releaseOrigins)
        {
            if(requests==null || accepted==null || progress==null)
                throw new ArgumentNullException("Fresh strict verification inputs");
            if(String.IsNullOrWhiteSpace(clientId) || String.IsNullOrWhiteSpace(clientSecret))
                throw new InvalidOperationException("IGDB credentials are required.");
            int done=0;
            using(var client=new IgdbReadOnly(clientId,clientSecret))
            {
                foreach(var request in requests)
                {
                    token.ThrowIfCancellationRequested();
                    if(request==null || request.Item1==null ||
                       request.Item1.Id==Guid.Empty || request.Item2<=0 ||
                       String.IsNullOrWhiteSpace(request.Item3) ||
                       String.IsNullOrWhiteSpace(request.Item4))
                        throw new InvalidOperationException("Invalid fresh strict lookup snapshot.");
                    var input=request.Item1;
                    input.CheckReleaseOrigin(releaseOrigins);
                    var variants=CatalogCore.QueryVariants(input.Name,input.Platform);
                    var matches=client.SearchVariants(variants.Select(x=>x.Text),token);
                    var resolved=CatalogSmartResolver.ResolveWithExactFallback(input,matches,client,token);
                    if(CatalogCore.CanAutoPlan(resolved) && resolved.Game!=null &&
                       resolved.Game.Id==request.Item2 &&
                       String.Equals(resolved.Game.Name,request.Item3,StringComparison.Ordinal))
                        accepted(new FreshStrictEvidence {
                            Snapshot=input,IgdbId=request.Item2,CatalogTitle=request.Item3,
                            CacheTimestamp=request.Item4,CollectionId=resolved.CollectionId,BaseReleaseId=resolved.BaseReleaseId,
                            ProviderFacts=CatalogSmartResolver.DecisionFacts(input,resolved.Game,resolved.CollectionId,resolved.BaseReleaseId)
                        });
                    done++;
                    progress(done);
                }
            }
        }
    }
}
