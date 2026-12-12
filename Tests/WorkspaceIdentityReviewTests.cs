using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SmartMetadataMatcher
{
    internal static class WorkspaceIdentityReviewTests
    {
        private static int n;
        private static void Check(bool yes, string label)
        {
            n++;if (!yes) throw new Exception("Native identity review: " + label);
        }

        private static void CheckBulkConfirmation(string root)
        {
            var cache = new CatalogScanCache(root);
            var existing = new CatalogConfirmedIdentities(root);
            var prior = Guid.NewGuid();
            var first = new CatalogInput { Id=Guid.NewGuid(), Name="First Game", Platform="Nintendo SNES", MissingMask=1, MissingCount=1 };
            var second = new CatalogInput { Id=Guid.NewGuid(), Name="Second Game", Platform="Nintendo SNES", MissingMask=1, MissingCount=1 };
            var a = new CatalogGame { Id=41, Name="First Game", PlatformIds=new List<long> {19} };
            var b = new CatalogGame { Id=42, Name="Second Game", PlatformIds=new List<long> {19} };
            var now = DateTime.UtcNow;
            cache.SaveBatch(new[] { WorkspaceIdentityRules.ManualRecord(first,a,now),
                WorkspaceIdentityRules.ManualRecord(second,b,now) },now);
            existing.Load();
            existing.Confirm(prior,"An earlier game","Nintendo SNES",43,"An earlier game",now);
            var review = new WorkspaceIdentityReview(root);
            var choices = new[] { Tuple.Create(first,a), Tuple.Create(second,b) };
            b.PlatformIds[0] = 7;
            bool rejected = false;
            try { review.ConfirmBatch(choices); }
            catch (InvalidOperationException) { rejected = true; }
            existing.Load();
            Check(rejected && !existing.Has(first.Id) && !existing.Has(second.Id) && existing.Has(prior),
                "one invalid platform rejects both new decisions and preserves the earlier confirmation");
            b.PlatformIds[0] = 19;
            review.ConfirmBatch(choices);
            existing.Load();
            Check(existing.TryMatch(first.Id,first.Name,first.Platform,41,a.Name) &&
                existing.TryMatch(second.Id,second.Name,second.Platform,42,b.Name) && existing.Has(prior),
                "explicit bulk approval persists exactly both included identities and keeps the earlier confirmation");
        }
        internal static void RunStage2StaleChoice()
        {
            var now = DateTime.UtcNow;
            var folder = Path.Combine(Path.GetTempPath(),"SMM-StaleChoice-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var before = new CatalogInput {Id=Guid.NewGuid(),Name="Sample Game",Platform="Nintendo SNES",
                    MissingMask=1,MissingCount=1,LocalReleaseYear=1995};
                var game = new CatalogGame {Id=901,Name="Sample Game",PlatformIds=new List<long>{19}};
                var record = WorkspaceIdentityRules.ManualRecord(before,game,now);
                var cache = new CatalogScanCache(folder);cache.Load();cache.SaveBatch(new[]{record},now);
                var fields = new CatalogInput {Id=before.Id,Name=before.Name,Platform=before.Platform,
                    MissingMask=3,MissingCount=2,LocalReleaseYear=before.LocalReleaseYear};
                CatalogScanRecord found;
                Check(!cache.TryGet(fields,now,out found),"changed fields remain invalid for ordinary cache reads");
                var fieldKey = WorkspaceRefreshPolicy.StaleChoiceKey(cache,fields,now,false,false);
                Check(fieldKey != null,"invalidated manual choice retained for review");
                Check(cache.TryGetStored(before.Id,out found) && found.CatalogId=="901", "original manual record preserved");
                Check(WorkspaceRefreshPolicy.CanReplanProtected(fields,found,now),"field-only change permits exact recheck");
                var refreshed = WorkspaceRefreshPolicy.RefreshProtected(fields,found,game,now);
                Check(refreshed != null && refreshed.CatalogId=="901" && refreshed.MissingMask==3 &&
                    refreshed.StrictBinding==null && refreshed.NoAdditionsMask==null,"field recheck does not renew proof");
                var live = new CatalogInput {Id=before.Id,Name="Renamed Game",Platform=before.Platform,
                    MissingMask=3,MissingCount=2,LocalReleaseYear=before.LocalReleaseYear};
                Check(!WorkspaceRefreshPolicy.CanReplanProtected(live,found,now),"rename requires new choice");
                live.Name=before.Name;live.Platform="Nintendo Switch";
                Check(!WorkspaceRefreshPolicy.CanReplanProtected(live,found,now),"platform change requires new choice");
                live.Platform=before.Platform;live.LocalReleaseYear=1996;
                Check(!WorkspaceRefreshPolicy.CanReplanProtected(live,found,now),"year change requires new choice");
                live.Name="Renamed Game";
                var confirmations = new CatalogConfirmedIdentities(folder);
                confirmations.Confirm(before.Id,before.Name,before.Platform,game.Id,game.Name,now);
                var reopened = new CatalogScanCache(folder);reopened.Load();
                var key = WorkspaceRefreshPolicy.StaleChoiceKey(reopened,live,now,true,false);
                Check(key==fieldKey && WorkspaceRefreshPolicy.MatchesStaleChoice(reopened,live,now,key),"protected choice survives restart");
                Check(!WorkspaceRefreshPolicy.MatchesStaleChoice(reopened,before,now,key),"valid cache cannot use stale recovery path");
                var service = new WorkspaceIdentityReview(folder);
                var replacement = new CatalogGame {Id=902,Name="Renamed Game"};
                bool rejected=false;
                try {service.StageChoice(live,null,null,replacement,"wrong-key");}
                catch(InvalidOperationException){rejected=true;}
                confirmations.Load();
                Check(rejected && confirmations.Has(before.Id),"stale selection rejection preserves confirmation");
                service.StageChoice(live,null,null,replacement,key);
                reopened.Load();confirmations.Load();
                Check(reopened.TryGet(live,DateTime.UtcNow,out found) && found.CatalogId=="902" &&
                    found.Status=="Review" && found.StrictBinding==null && !confirmations.Has(before.Id),"explicit recovery stages unconfirmed choice only");
                Check(!WorkspaceRefreshPolicy.MatchesStaleChoice(reopened,live,DateTime.UtcNow,key),"old recovery key cannot be reused");
                var absent = new CatalogInput {Id=Guid.NewGuid(),Name="No cache",Platform=before.Platform,
                    MissingMask=1,MissingCount=1};
                Check(WorkspaceRefreshPolicy.StaleChoiceKey(reopened,absent,now,true,false)=="missing","confirmation without cache remains protected");
                Check(WorkspaceRefreshPolicy.StaleChoiceKey(reopened,absent,now,false,true)=="missing","draft without cache remains protected");
                Check(WorkspaceRefreshPolicy.StaleChoiceKey(reopened,absent,now,false,false)==null,"ordinary unscanned game still discoverable");
                Console.WriteLine("PASS: 16 Stage 2 invalidated choice and explicit recovery checks.");
            }
            finally {Directory.Delete(folder,true);}
        }

        private static void CheckRecommendationRanking()
        {
            var input=new CatalogInput {Id=Guid.NewGuid(),Name="Example Quest",Platform="PC (Windows)",
                TargetPlatformIds=new long[]{6},LocalReleaseYear=2010,ReviewDevelopers=new[]{"Studio A"}};
            var same=new CatalogGame {Id=11,Name="Example Quest",PlatformIds=new List<long>{6},GameTypeId=0,
                FirstReleaseYear=2010,ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2010}},
                Developers=new List<string>{"Studio A"}};
            var old=new CatalogGame {Id=10,Name="Example Quest",PlatformIds=new List<long>{6},GameTypeId=0,
                FirstReleaseYear=1998,ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=1998}}};
            var wrong=new CatalogGame {Id=9,Name="Example Quest",PlatformIds=new List<long>{24},GameTypeId=0};
            var unknown=new CatalogGame {Id=8,Name="Example Quest"};
            int omitted;
            var ranked=WorkspaceIdentityRules.RankOptions(input,new[]{old,wrong,unknown,same},new HashSet<long>(),out omitted);
            Check(omitted==1 && ranked.Count==3 && ranked[0].Game.Id==11,"compatible independent year ranks first; wrong platform omitted");
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==11,"one supported recommendation is offered, not confirmed");
            input.LocalReleaseYear=0;
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{same},new HashSet<long>(),out omitted);
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==0 &&
                WorkspaceIdentityRules.SuggestedChoice(ranked,11)==11 &&
                WorkspaceIdentityRules.SuggestedChoice(ranked,10)==0,
                "a sole lead receives the suggestion only when the resolver independently verified its ID");
            input.LocalReleaseYear=2010;
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{old,wrong,unknown,same},new HashSet<long>(),out omitted);
            Check(ranked[0].Evidence.Contains("Developer agrees") && ranked[0].Evidence.Contains("Platform year agrees"),"recommendation explains contextual evidence");
            var rival=new CatalogGame {Id=12,Name=same.Name,PlatformIds=new List<long>{6},GameTypeId=0,FirstReleaseYear=2010,
                ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2010}}};
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{rival,same},new HashSet<long>(),out omitted);
            Check(ranked[0].Game.Id==11 && WorkspaceIdentityRules.SuggestedChoice(ranked)==0,"context orders rivals but does not choose between supported identities");
            var multi=new CatalogGame {Id=13,Name=same.Name,PlatformIds=new List<long>{6,49},GameTypeId=0,FirstReleaseYear=2010,
                ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2010},new CatalogRelease{PlatformId=49,Year=2012}}};
            input.TargetPlatformIds=new long[]{6,49};
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{multi},new HashSet<long>(),out omitted);
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==13,"one applicable platform release year supports recommendation across ports");
            multi.ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2012},new CatalogRelease{PlatformId=49,Year=2013}};
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{multi},new HashSet<long>(),out omitted);
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==13 && ranked[0].Evidence.Contains("Original release year agrees"),"canonical original release year supports port recommendation");
            input.LocalReleaseFromMatcher=true;
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{multi},new HashSet<long>(),out omitted);
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==0,"imported original release year cannot support recommendation");
            input.TargetPlatformIds=new long[]{6};
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{same},new HashSet<long>(),out omitted);
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==0,"an imported year cannot establish independent recommendation evidence");
            input.SteamAppId=77;same.SteamAppIds=new List<uint>{77};
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{same,old},new HashSet<long>(),out omitted);
            Check(WorkspaceIdentityRules.SuggestedChoice(ranked)==11,"matching Steam product supports presentation recommendation");
            ranked=WorkspaceIdentityRules.RankOptions(input,new[]{same,old},new HashSet<long>{11},out omitted);
            Check(omitted==1 && WorkspaceIdentityRules.SuggestedChoice(ranked)==0,"explicitly rejected recommendation stays excluded");
        }

        internal static void Run()
        {
            CheckRecommendationRanking();
            var local=new CatalogInput {Id=Guid.NewGuid(),Name="Sample Game",Platform="Game Boy Advance"};
            var suitable=new CatalogGame {Id=71,Name="Sample Game",PlatformIds=new List<long>{24},GameTypeId=0};
            var wrong=new CatalogGame {Id=72,Name="Sample Game",PlatformIds=new List<long>{6},GameTypeId=0};
            var misleading=new CatalogGame {Id=73,Name="Sample Game",PlatformIds=new List<long>{24},GameTypeId=0};
            var contrary=new CatalogGame {Id=73,Name="Sample Game",PlatformIds=new List<long>{6},GameTypeId=0};
            var unknown=new CatalogGame {Id=74,Name="Sample Game"};
            var leads=CatalogSmartResolver.ReviewAlternatives(local,new[]{suitable,wrong,misleading,contrary,unknown,suitable});
            Check(leads.Count==1 && leads[0].Id==71,"review leads filter wrong, missing and contradictory platform IDs and deduplicate");
            var rejected=new CatalogGame {Id=71,Name="Sample Game",PlatformIds=new List<long>{6}};
            Check(CatalogSmartResolver.ReviewAlternatives(local,new[]{suitable},rejected).Count==0,
                "fresh exact platform contradiction excludes an otherwise suitable lead");
            Check(!WorkspaceIdentityRules.ValidSearch(null), "null query");
            Check(!WorkspaceIdentityRules.ValidSearch(" "), "blank query");
            Check(!WorkspaceIdentityRules.ValidSearch("a"), "short query");
            Check(!WorkspaceIdentityRules.ValidSearch(new string('x',121)), "long query");
            Check(!WorkspaceIdentityRules.ValidSearch("game\nother"), "control-character query");
            Check(WorkspaceIdentityRules.ValidSearch("Another Game"), "search title allowed");
            var id=Guid.NewGuid();
            var input = new CatalogInput {Id=id,Name="Sample Game",Platform="Game Boy Advance",
                MissingMask=1,MissingCount=1,LocalReleaseYear=2012};
            var game=new CatalogGame {Id=54321,Name="Sample Game: Complete",
                Platforms=new List<string>{"Game Boy Advance"},Summary="Description",CoverImageId="co123"};
            var record=WorkspaceIdentityRules.ManualRecord(input,game,DateTime.UtcNow);
            Check(record.Status=="Review", "manual selection never strong");
            Check(record.Score=="", "no invented match score");
            Check(record.GameId==id && record.MissingMask==1 && record.MissingCount==1, "exact game and field gaps");
            Check(record.LocalReleaseYear==2012, "actual Playnite year persists with the saved identity");
            Check(record.CatalogId=="54321" && record.Candidate==game.Name, "exact fetched ID and title");
            Check(record.AvailableMetadata.Contains("description") && record.AvailableMetadata.Contains("cover"), "field hints only");
            Check(record.Evidence.Contains("Not automatic"), "manual evidence disclaimer");
            Check(WorkspaceIdentityRules.SameSaved(record,"54321",game.Name,input), "identity unchanged");
            Check(!WorkspaceIdentityRules.SameSaved(record,"54322",game.Name,input), "changed ID rejected");
            Check(!WorkspaceIdentityRules.SameSaved(record,"54321","Sample Game",input), "changed title rejected");
            Check(!WorkspaceIdentityRules.SameSaved(record,"54321",game.Name,
                new CatalogInput {Id=id,Name=input.Name,Platform="Nintendo 3DS",MissingMask=1,MissingCount=1}),
                "platform change rejected");
            Check(!WorkspaceIdentityRules.SameSaved(record,"54321",game.Name,
                new CatalogInput {Id=id,Name=input.Name,Platform=input.Platform,MissingMask=2,MissingCount=1}),
                "missing fields change rejected");
            Check(!WorkspaceIdentityRules.SameSaved(record,"54321",game.Name,
                new CatalogInput {Id=Guid.NewGuid(),Name=input.Name,Platform=input.Platform,MissingMask=1,MissingCount=1}),
                "game ID change rejected");
            Check(!WorkspaceIdentityRules.SameSaved(record,"54321",game.Name,
                new CatalogInput {Id=id,Name=input.Name+"2",Platform=input.Platform,MissingMask=1,MissingCount=1}),
                "Playnite title change rejected");
            Check(!WorkspaceIdentityRules.SameSaved(null,"54321",game.Name,input), "absent cache rejected");
            try {WorkspaceIdentityRules.ManualRecord(input,new CatalogGame{Id=0,Name="No"},DateTime.UtcNow);throw new Exception("Invalid ID accepted");}
            catch (ArgumentException) {n++;}
            try {WorkspaceIdentityRules.ManualRecord(input,game,DateTime.Now);throw new Exception("Non-UTC accepted");}
            catch (ArgumentException) {n++;}
            string root=Path.Combine(Path.GetTempPath(),"SMM-Identity-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var cache=new CatalogScanCache(root);
                cache.SaveBatch(new[]{record},DateTime.UtcNow);
                var confirmations=new CatalogConfirmedIdentities(root);
                confirmations.Confirm(id,input.Name,input.Platform,54321,game.Name,DateTime.UtcNow);
                var service=new WorkspaceIdentityReview(root);
                var different=new CatalogGame{Id=54322,Name="Different edition",PlatformIds=new List<long>{24}};
                service.StageChoice(input,"54321",game.Name,different);
                cache.Load();CatalogScanRecord updated;
                Check(cache.TryGet(input,DateTime.UtcNow,out updated) && updated.CatalogId=="54322", "manual choice cached");
                Check(!cache.TryGet(new CatalogInput {Id=id,Name=input.Name,Platform=input.Platform,
                    MissingMask=1,MissingCount=1,LocalReleaseYear=2013},DateTime.UtcNow,out updated),
                    "a changed local year invalidates the cached manual choice");
                Check(cache.TryGet(input,DateTime.UtcNow,out updated), "unchanged dated game reuses its saved result");
                Check(updated.Status=="Review" && updated.Score=="", "corrected choice not auto eligible");
                confirmations.Load();
                Check(!confirmations.Has(id), "old confirmation forgotten on correction");
                try {service.Confirm(input,"54322",different.Name,new CatalogGame{Id=54322,Name="Changed on IGDB"});
                    throw new Exception("Changed title confirmed");}
                catch (InvalidOperationException) {n++;}
                // Same ID and title with the wrong platform used to pass single-game confirmation.
                var wrongPlatform=new CatalogGame{Id=54322,Name=different.Name,PlatformIds=new List<long>{6}};
                bool wrongRejected=false;
                try {service.Confirm(input,"54322",different.Name,wrongPlatform);}
                catch(InvalidOperationException ex){wrongRejected=ex.Message.Contains(input.Platform);}
                confirmations.Load();
                Check(wrongRejected && !confirmations.Has(id),"wrong platform cannot confirm a saved identity");
                service.Confirm(input,"54322",different.Name,different);
                confirmations.Load();
                Check(confirmations.TryMatch(id,input.Name,input.Platform,54322,different.Name),"confirmed exact ID and title");
                service.Forget(input,"54322",different.Name);
                confirmations.Load();Check(!confirmations.Has(id),"explicit forget");
                try {service.StageChoice(input,"54321",game.Name,game);throw new Exception("Stale identity accepted");}
                catch (InvalidOperationException) {n++;}
                CheckBulkConfirmation(root);
            }
            finally {if(Directory.Exists(root))Directory.Delete(root,true);}
            Console.WriteLine("PASS: "+n+" native manual identity and cache/confirmation safety assertions.");
            RunStage2StaleChoice();
            RunStage5IdentityJourney();
        }

        private static void RunStage5IdentityJourney()
        {
            var now=DateTime.UtcNow;
            var root=Path.Combine(Path.GetTempPath(),"SMM-Stage5-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var input=new CatalogInput {Id=Guid.NewGuid(),Name="Example Game",Platform="Nintendo Game Boy Advance",
                    LocalReleaseYear=2003,MissingMask=1,MissingCount=1};
                var exact=new CatalogGame {Id=801,Name="Example Game",PlatformIds=new List<long>{24},Summary="Available description"};
                var wrong=new CatalogGame {Id=801,Name=exact.Name,PlatformIds=new List<long>{6}};
                Check(WorkspaceIdentityRules.ExactConflict(input,801,exact.Name,exact)==null,"same exact game verifies");
                Check(WorkspaceIdentityRules.ExactConflict(input,801,exact.Name,wrong).Contains(input.Platform),"platform-specific rejection reason");
                Check(WorkspaceIdentityRules.ExactConflict(input,801,exact.Name,null)!=null,"missing exact record rejected");
                Check(WorkspaceIdentityRules.ExactConflict(input,802,exact.Name,exact)!=null,"wrong exact ID rejected");
                Check(WorkspaceIdentityRules.ExactConflict(input,801,"Different title",exact)!=null,"changed provider title rejected");
                var prior=WorkspaceIdentityRules.ManualRecord(input,exact,now);
                var cache=new CatalogScanCache(root);cache.SaveBatch(new[]{prior},now);
                var service=new WorkspaceIdentityReview(root);
                service.Confirm(input,"801",exact.Name,exact);
                var changedFields=new CatalogInput {Id=input.Id,Name=input.Name,Platform=input.Platform,
                    LocalReleaseYear=input.LocalReleaseYear,MissingMask=3,MissingCount=2};
                CatalogScanRecord record;
                cache.Load();
                Check(!cache.TryGet(changedFields,now,out record),"field-only change invalidates old field plan");
                Check(cache.TryGetStored(input.Id,out record),"old exact identity is retained");
                var refreshed=WorkspaceRefreshPolicy.RefreshProtected(changedFields,record,exact,now);
                Check(refreshed!=null && refreshed.MissingMask==3 && refreshed.StrictBinding==null,"reuse same exact response for changed fields without minting strict proof");
                cache.ReplaceCheckedIdentity(changedFields,record,refreshed,now,System.Threading.CancellationToken.None);
                cache=new CatalogScanCache(root);cache.Load();
                Check(cache.TryGet(changedFields,now,out record) && record.CatalogId=="801","refreshed choice survives reopen");
                var comparison=WorkspaceLiveComparison.Build(changedFields,exact,801,exact.Name);
                Check(comparison.PossibleAdditions==1,"same provider response plans available missing fields only");
                var review=WorkspaceReviewContract.MissingFields(changedFields,exact,record,null);
                review.EnsureSaved(cache,changedFields);
                var conflict=WorkspaceIdentityRules.ExactConflict(changedFields,801,exact.Name,wrong);
                var rejected=WorkspaceRefreshPolicy.RejectIdentity(changedFields,record,conflict);
                cache.ReplaceCheckedIdentity(changedFields,record,rejected,now,System.Threading.CancellationToken.None);
                cache=new CatalogScanCache(root);cache.Load();
                Check(cache.TryGet(changedFields,now,out record) && record.IdentityConflict==conflict && record.CatalogId=="801",
                    "conflict persists with original identity after reopening");
                Check(!record.HasFreshProof(now) && !record.HasRecentNoAdditions(changedFields,now) &&
                    !WorkspaceRefreshPolicy.CanReplanProtected(changedFields,record,now) &&
                    WorkspaceRefreshPolicy.PreserveChoice(record,false,false),"conflict cannot be promoted or silently replaced");
                bool writerBlocked=false;
                try {review.EnsureSaved(cache,changedFields);}catch(InvalidOperationException){writerBlocked=true;}
                Check(writerBlocked,"a previously prepared plan cannot cross the saved-identity boundary after conflict");
                var confirmations=new CatalogConfirmedIdentities(root);confirmations.Load();
                Check(confirmations.TryMatch(input.Id,input.Name,input.Platform,801,exact.Name),"prior explicit decision retained, not used as write proof");
                bool invalidChoice=false;
                try {service.StageChoice(changedFields,"801",exact.Name,wrong,null,true);}
                catch(InvalidOperationException){invalidChoice=true;}
                confirmations.Load();cache.Load();
                Check(invalidChoice && confirmations.Has(input.Id) && cache.TryGet(changedFields,now,out record) &&
                    record.IdentityConflict==conflict,"rejected correction preserves prior decision and conflict");
                var corrected=new CatalogGame {Id=802,Name="Example Game (GBA)",PlatformIds=new List<long>{24},Summary="Correct description"};
                service.StageChoice(changedFields,"801",exact.Name,corrected,null,true);
                cache.Load();confirmations.Load();
                Check(cache.TryGet(changedFields,DateTime.UtcNow,out record) && record.IdentityConflict==null &&
                    record.CatalogId=="802" && record.StrictBinding==null &&
                    confirmations.TryMatch(input.Id,input.Name,input.Platform,802,corrected.Name),
                    "one explicit correct choice replaces identity and resolves conflict without strict proof or write approval");
                Console.WriteLine("PASS: Stage 5 identity conflict, durable correction and field-only renewal fixture.");
            }
            finally {Directory.Delete(root,true);}
        }
    }
}
