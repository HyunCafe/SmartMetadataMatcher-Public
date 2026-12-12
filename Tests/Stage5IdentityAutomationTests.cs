using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SmartMetadataMatcher;

internal static class Stage5IdentityAutomationTests
{
    private const string Pc="PC (Windows)";
    private const string Combined="Microsoft Xbox One, Microsoft Xbox Series, PC (Windows)";
    private const int Series=(int)CatalogMissingField.Series;
    private static int checks;

    private static void Check(bool yes,string label)
    {
        checks++;
        if (!yes) throw new Exception("FAIL: Stage 5 identity automation: "+label);
    }

    private static CatalogInput Local(string title,string platform=Pc,int missing=Series,int year=0)
    {
        return new CatalogInput {Id=Guid.NewGuid(),Name=title,Platform=platform,
            MissingMask=missing,MissingCount=CatalogEnrichmentNeeds.Count(missing),LocalReleaseYear=year};
    }

    private static long EpochYear(int year)
    {
        return (long)(new DateTime(year,1,1)-new DateTime(1970,1,1)).TotalSeconds;
    }

    private static string Record(long id,string title,long[] platforms,int year=2010,
        string metadata="",int? first=null,int? type=0)
    {
        return "{\"id\":"+id+",\"name\":\""+title+"\""+
            (type.HasValue ? ",\"game_type\":"+type.Value : "")+
            ",\"first_release_date\":"+EpochYear(first??year)+
            (platforms==null ? "" : ",\"platforms\":["+
                String.Join(",",platforms.Select(p=>"{\"id\":"+p+"}"))+
                "],\"release_dates\":["+
                String.Join(",",platforms.Select(p=>"{\"platform\":{\"id\":"+p+"},\"date\":"+EpochYear(year)+"}"))+
                "]")+metadata+"}";
    }

    private static string Rows(params string[] games)
    {
        return "["+String.Join(",",games)+"]";
    }

    private sealed class Transport : HttpMessageHandler
    {
        private readonly Func<string,string,string> reply;
        internal readonly List<string> Queries=new List<string>();
        internal Transport(Func<string,string> replyForQuery)
            : this((path,query)=>path=="/v4/games" ? replyForQuery(query) : "[]") { }
        internal Transport(Func<string,string,string> replyForEndpoint) {reply=replyForEndpoint;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.RequestUri.Host=="id.twitch.tv") return Respond("{\"access_token\":\"fixture\"}");
            if (request.RequestUri.Host!="api.igdb.com") throw new Exception("Unexpected fixture host.");
            var query=request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            Queries.Add(query);
            Check(request.Method==HttpMethod.Post && request.RequestUri.Scheme=="https","read-only catalog transport");
            var body=reply(request.RequestUri.AbsolutePath,query);
            return body==null ? Respond("{}",HttpStatusCode.Forbidden) : Respond(body);
        }
        private static Task<HttpResponseMessage> Respond(string body,HttpStatusCode status=HttpStatusCode.OK)
        {
            return Task.FromResult(new HttpResponseMessage(status) {Content=new StringContent(body)});
        }
    }

    private static CatalogMatch Discover(CatalogInput input,IgdbReadOnly client)
    {
        return WorkspaceCatalogLookup.Discover(input,CatalogCore.QueryVariants(input.Name,input.Platform),
            client,CancellationToken.None);
    }

    private static void TargetedRivalFacts()
    {
        const string title="Ivory Harbor";
        var input=Local(title);
        var windows=Record(801,title,new[]{6L},metadata:",\"collections\":[{\"name\":\"Ivory Almanac\"}]");
        var sparse=Record(802,title,null);
        var gba=Record(802,title,new[]{24L});
        var replaced=Record(802,title,new[]{6L});
        foreach (var test in new[]{"resolved","missing","still compatible","foreign ID","changed type"})
        {
            using (var transport=new Transport(query=>{
                if (query.Contains("where id = (802)"))
                {
                    if (test=="resolved") return Rows(gba);
                    if (test=="still compatible") return Rows(replaced);
                    if (test=="foreign ID") return Rows(Record(803,title,new[]{24L}));
                    if (test=="changed type") return Rows(Record(802,title,new[]{24L},type:8));
                    return Rows();
                }
                return query.Contains(" & name ~ ") ? Rows(windows) : Rows(windows,sparse);
            }))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var match=Discover(input,client);
                bool expected=test=="resolved";
                Check(CatalogCore.CanAutoPlan(match)==expected && (!expected || match.Game.Id==801),
                    test+" decisive rival facts");
                Check(transport.Queries.Count==4 && transport.Queries.Count(q=>q.Contains("where id = (802)"))==1,
                    "only one bounded read of the missing rival details");
                if (expected)
                {
                    var exact=client.FetchExactPage(new List<long>{801,802},CancellationToken.None)[801];
                    var plan=WorkspaceLiveComparison.Build(input,exact,801,title);
                    Check(plan.PossibleAdditions==1 && plan.Fields.Single(f=>f.MayAdd).PossibleAction=="Ivory Almanac",
                        "correct Series reaches the missing-field preview");
                    var saved=WorkspaceIdentityRules.ManualRecord(input,exact,DateTime.UtcNow);
                    var review=WorkspaceReviewContract.MissingFields(input,exact,saved,null);
                    review.EnsurePrepared(input.Id,exact);
                    exact.SeriesNames[0]="Wrong value";
                    bool rejected=false;
                    try {review.EnsurePrepared(input.Id,exact);}
                    catch (InvalidOperationException) {rejected=true;}
                    Check(rejected,"frozen field plan rejects a changed Series value");
                }
                if (test=="foreign ID") Check(match.ProviderCheckIncomplete,"unexpected exact ID spoils the check");
            }
        }
    }

    private static void PlatformScopeAndDateContext()
    {
        var input=Local("Verdant Orbit",Combined,Series|(int)CatalogMissingField.Release);
        var main=new CatalogGame {Id=841,Name=input.Name,GameTypeId=0,FirstReleaseYear=2018,
            PlatformIds=new List<long>{6,49,169},SeriesNames=new List<string>{"Verdant"},
            ReleaseDates=new List<CatalogRelease> {
                new CatalogRelease{PlatformId=6,Year=2020},new CatalogRelease{PlatformId=49,Year=2018},
                new CatalogRelease{PlatformId=169,Year=2021}}};
        var partial=new CatalogGame {Id=842,Name=input.Name,GameTypeId=0,FirstReleaseYear=2018,
            PlatformIds=new List<long>{6}};
        var candidates=new[]{partial,main};
        var match=CatalogSmartResolver.Resolve(input,candidates,CatalogCore.Choose(input,candidates),true);
        Check(CatalogCore.CanAutoPlan(match) && match.Game.Id==841,"one ID covers every actual target");
        Check(!WorkspaceIdentityRules.MatchesExact(input,842,input.Name,partial),"partial platform set rejected");
        Check(CatalogSmartResolver.BuildPrefixQuery(input.Name,Combined).Contains("platforms = [6,49,169]"),
            "scoped discovery requires all mapped targets");
        var comparison=WorkspaceLiveComparison.Build(input,main,841,input.Name);
        Check(comparison.PossibleAdditions==1 && comparison.Fields.Single(x=>x.MayAdd).Field=="Series",
            "identity-wide Series can be offered while conflicting platform dates are omitted");
        foreach (var r in main.ReleaseDates) r.Year=2018;
        Check(WorkspaceLiveComparison.Build(input,main,841,input.Name).PossibleAdditions==2,
            "all target platforms corroborate the same year");
        input.Platform="PC (Windows), Microsoft Xbox Series, Microsoft Xbox One";
        Check(WorkspaceIdentityRules.MatchesExact(input,841,input.Name,main),
            "reordering does not change the target set");
        input.TargetPlatformIds=new long[0];
        Check(!WorkspaceIdentityRules.MatchesExact(input,841,input.Name,main),
            "an unmapped actual platform cannot inherit a flattened label's IDs");

        input=Local("Amber Constellation",Pc,Series,1997);
        main.Name=input.Name;main.FirstReleaseYear=1997;
        main.ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2014}};
        partial.Name=input.Name;
        Check(CatalogSmartResolver.Resolve(input,new[]{main},CatalogCore.Choose(input,new[]{main}),true).SmartAutoEvidence,
            "sole full canonical title accepts known original release year as context");
        Check(!CatalogSmartResolver.Resolve(input,candidates,CatalogCore.Choose(input,candidates),true).SmartAutoEvidence,
            "same global year does not justify elimination");
        main.ReleaseDates[0].Year=1997;
        partial.ReleaseDates=new List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2010}};
        Check(CatalogSmartResolver.Resolve(input,candidates,CatalogCore.Choose(input,candidates),true).SmartAutoEvidence,
            "comparable non-overlapping target years justify elimination");
        input.LocalReleaseFromMatcher=true;
        Check(!CatalogSmartResolver.Resolve(input,candidates,CatalogCore.Choose(input,candidates),true).SmartAutoEvidence,
            "a year previously written by this matcher cannot eliminate a rival");

        var unknown=Local("Quartz Ledger");
        main.Name=unknown.Name;partial.Name=unknown.Name;
        var third=new CatalogGame {Id=843,Name=unknown.Name,GameTypeId=0,FirstReleaseYear=2019,
            PlatformIds=new List<long>{6},RatingCount=40};
        main.RatingCount=5000;partial.RatingCount=100;
        candidates=new[]{main,partial,third};
        foreach (var ordered in new[]{candidates,candidates.Reverse().ToArray()})
            Check(!CatalogSmartResolver.Resolve(unknown,ordered,CatalogCore.Choose(unknown,ordered),true).SmartAutoEvidence,
                "all canonical contenders survive rating and order changes");
        var beta=Local("Quartz Ledger Playtest");
        third.Name=beta.Name;
        Check(!CatalogSmartResolver.Resolve(beta,new[]{third},CatalogCore.Choose(beta,new[]{third}),true).SmartAutoEvidence,
            "a canonically named test client does not enter automatic enrichment");
        third.Name=unknown.Name;
        third.GameTypeId=99;
        var future=new[]{main,third};
        Check(!CatalogSmartResolver.Resolve(unknown,future,CatalogCore.Choose(unknown,future),true).SmartAutoEvidence,
            "unknown future type remains a possible rival");
    }

    private static void PlatformWrapper()
    {
        var input=Local("Lunar Scriptorium (PC)");
        var main=Record(871,"Lunar Scriptorium",new[]{6L});
        var explicitName=Record(872,input.Name,new[]{6L});
        foreach (bool rival in new[]{false,true})
        {
            using (var transport=new Transport(query=>{
                if (query.Contains("where name ~ \""+input.Name+"\"") || query.Contains("name ~ \""+input.Name+"\"*"))
                    return rival ? Rows(explicitName) : Rows();
                return Rows(main);
            }))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var result=Discover(input,client);
                Check(CatalogCore.CanAutoPlan(result)==!rival && (rival || result.Game.Id==871),
                    "matching platform wrapper checks the literal name, rival="+rival+" ("+result.Reason+")");
            }
        }
    }

    private static void CandidateAvailability()
    {
        var absent=Local("Copper Causeway");
        var useful=Local("Cobalt Gardens");
        var malformed=Local("Gilded Estuary");
        var fault=Local("Pewter Vale");
        var none=Local("Lilac Galley");
        var scope=new[]{absent,useful,malformed,fault,none};
        var groups=new Dictionary<string,string[]> {
            {absent.Name,new[]{Record(811,absent.Name,new[]{6L}),Record(812,absent.Name,new[]{6L})}},
            {useful.Name,new[]{Record(821,useful.Name,new[]{6L}),
                Record(822,useful.Name,new[]{6L},metadata:",\"collections\":[{\"name\":\"Cobalt Tales\"}]")}},
            {malformed.Name,new[]{Record(831,malformed.Name,new[]{6L}),
                Record(832,malformed.Name,new[]{6L},metadata:",\"collections\":[{\"id\":99}]")}},
            {fault.Name,new[]{Record(861,fault.Name,new[]{6L}),Record(862,fault.Name,new[]{6L})}},
            {none.Name,new string[0]}
        };
        InPrivateFolder(folder=>{
            using (var transport=new Transport(query=>{
                if (query.Contains("where id = ("))
                    return Rows(groups.Where(g=>g.Key!=fault.Name).SelectMany(g=>g.Value).ToArray());
                return Rows(groups.Single(g=>query.Contains("\""+g.Key+"\"")).Value);
            }))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var run=new WorkspaceCatalogLookup(folder).Run(scope,"test","test",
                    CancellationToken.None,null,client);
                Check(run.Error==null && run.Completed==scope.Length && run.Strict.Count==0,
                    "normal read-only scan accounts for all games without manufacturing strict proof");
                Check(client.ExactRequests==1 && run.Unresolved.Count==scope.Length,
                    "four candidate sets share one exact-page read");
                var cache=new CatalogScanCache(folder);cache.Load();
                var now=DateTime.UtcNow;
                CatalogScanRecord saved;
                Check(cache.TryGet(absent,now,out saved) && saved.HasRecentCandidateNoAdditions(absent,now) &&
                    !saved.HasRecentNoAdditions(absent,now) && !saved.HasFreshProof(now),
                    "all-absent candidate set persists with unresolved identity, independently of strict proof");
                Check(!saved.HasRecentCandidateNoAdditions(absent,now.AddHours(25)),"candidate observation expires");
                absent.MissingMask=1;absent.MissingCount=1;
                Check(!saved.HasRecentCandidateNoAdditions(absent,now),"different requested field invalidates candidate observation");
                Check(cache.TryGet(useful,now,out saved) && !saved.HasRecentCandidateNoAdditions(useful,now) &&
                    !run.AvailabilityIncomplete.Contains(useful.Id),"possible Series keeps identity review actionable");
                foreach (var item in new[]{malformed,fault})
                    Check(cache.TryGet(item,now,out saved) && !saved.HasRecentCandidateNoAdditions(item,now) &&
                        run.AvailabilityIncomplete.Contains(item.Id) && saved.CandidateCheckIncomplete,
                        "partial metadata or omitted ID persists as retry, without negative availability");
                Check(run.Unresolved[none.Id].CandidateScopeChecked && run.Unresolved[none.Id].PlausibleCandidates.Count==0,
                    "complete empty lookup is distinguishable from an availability negative");
                Check(!new CatalogConfirmedIdentities(folder).Has(absent.Id),"candidate check does not create a user choice");
            }
        });
    }

    private static void JournalChoice()
    {
        InPrivateFolder(folder=>{
            var input=Local("Cedar Embassy",Pc,Series,2011);
            input.LocalReleaseValue="2011";
            var decisions=new CatalogConfirmedIdentities(folder);
            decisions.Confirm(input.Id,"Cedar Embassy Alpha",Pc,891,input.Name,DateTime.UtcNow.AddDays(-2));
            var choice=decisions.Get(input.Id);
            var originalBytes=File.ReadAllBytes(Path.Combine(folder,"confirmed-igdb-identities-v1.json"));
            var oldInput=Local(choice.GameName);
            oldInput.Id=input.Id;
            var exact=new CatalogGame {Id=891,Name=input.Name,PlatformIds=new List<long>{6}};
            var old=WorkspaceIdentityRules.ManualRecord(oldInput,exact,DateTime.UtcNow);
            var cache=new CatalogScanCache(folder);cache.Load();cache.SaveBatch(new[]{old},DateTime.UtcNow);
            var journal=new EnrichmentJournal(folder);
            var change=new EnrichmentEntry {GameId=input.Id,OperationId=Guid.NewGuid(),IgdbId=891,
                CatalogTitle=input.Name,ChangedName=true,BeforeName=choice.GameName,AfterName=input.Name,
                ChangedRelease=true,BeforeRelease="",AfterRelease="2011"};
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,old,false,DateTime.UtcNow),
                "local rename and date remain protected without journal");
            journal.Prepare(change);
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,old,false,DateTime.UtcNow,journal.AllEntries()),
                "uncommitted rename is insufficient");
            journal.Commit(change.OperationId);
            Check(WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,old,false,DateTime.UtcNow,journal.AllEntries()),
                "committed same-ID title and exact release value explain local drift");
            exact.Name="Cedar embassy";
            var result=cache.RecoverConfirmedIdentity(input,old,choice,exact,DateTime.UtcNow,CancellationToken.None);
            Check(result.IdentityConflict==null && result.CatalogId=="891" && result.Candidate==exact.Name &&
                decisions.TryMatch(input.Id,input.Name,input.Platform,891,exact.Name),
                "cosmetic provider text and journal migration lead to same-ID exact preparation");
            Check(File.ReadAllBytes(Path.Combine(folder,"confirmed-igdb-identities-v1.json")).SequenceEqual(originalBytes),
                "explicit decision bytes retained");
            journal.MarkUndone(change.OperationId);
            Check(!decisions.TryMatch(input.Id,input.Name,input.Platform,891,exact.Name),
                "an undone rename does not prove current identity");
            change.OperationId=Guid.NewGuid();change.IgdbId=892;
            journal.Prepare(change);journal.Commit(change.OperationId);
            Check(!decisions.TryMatch(input.Id,input.Name,input.Platform,891,exact.Name),
                "a changed ID cannot support old decision migration");

            input.Name=choice.GameName;input.LocalReleaseYear=0;input.LocalReleaseValue="";
            var guess=WorkspaceIdentityRules.ManualRecord(input,new CatalogGame {Id=892,Name="Machine guess"},DateTime.UtcNow);
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,guess,false,DateTime.UtcNow),
                "a pending explicit replacement remains untouched");
            guess.Queries="machine lookup";
            Check(WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,guess,false,DateTime.UtcNow),
                "a stale machine guess cannot veto exact revalidation of human intent");
        });
    }

    private static void ExactArtworkProjection()
    {
        var name="Wicker Sundial";
        var input=Local(name,Pc,(int)CatalogMissingField.Background);
        var row=Record(899,name,new[]{6L},metadata:",\"screenshots\":[null,{\"image_id\":\"bad / id\"},{\"image_id\":\"valid_899\"}]");
        using (var transport=new Transport(query=>Rows(row)))
        using (var client=new IgdbReadOnly("test","test",transport))
        {
            var exact=client.FetchById(899,CancellationToken.None);
            Check(exact.ScreenshotImageId=="valid_899" &&
                WorkspaceLiveComparison.Build(input,exact,899,name).PossibleAdditions==1,
                "a later valid screenshot becomes eligible when earlier rows are unusable");
        }
    }

    private static void InPrivateFolder(Action<string> test)
    {
        var folder=Path.Combine(Path.GetTempPath(),"SMM-identity-automation-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {test(folder);}
        finally {Directory.Delete(folder,true);}
    }

    private static void AliasAcrossDuplicateRows()
    {
        var input=Local("Scarlet Harbor");
        var original=new CatalogGame {Id=1301,Name=input.Name,PlatformIds=new List<long>{6},
            FirstReleaseYear=2010,GameTypeId=0};
        var alias=new CatalogGame {Id=1302,Name="Translated Coast",PlatformIds=new List<long>{6},
            Aliases=new List<string>{input.Name},FirstReleaseYear=2010,GameTypeId=0};
        var richer=new CatalogGame {Id=alias.Id,Name=alias.Name,PlatformIds=new List<long>{6,49,169},
            Aliases=new List<string>(),FirstReleaseYear=2010,GameTypeId=0};
        var records=new[]{original,alias,richer};
        foreach(var order in new[]{records,records.Reverse().ToArray()})
        {
            var result=CatalogSmartResolver.Resolve(input,order,CatalogCore.Choose(input,order),true);
            Check(!CatalogCore.CanAutoPlan(result),"a richer duplicate row cannot erase an observed exact alias rival");
        }
        alias.PlatformIds=richer.PlatformIds=new List<long>{24};
        var otherPlatform=CatalogSmartResolver.Resolve(input,records,CatalogCore.Choose(input,records),true);
        Check(CatalogCore.CanAutoPlan(otherPlatform) && otherPlatform.Game.Id==1301,
            "independent wrong-platform evidence excludes the alias rival");
    }

    private static void IncompatiblePlatformOnly()
    {
        var input=Local("Oxbow Chronicle");
        var wrong=new CatalogGame {Id=1311,Name=input.Name,PlatformIds=new List<long>{48},
            FirstReleaseYear=2010,GameTypeId=0};
        var rows=new[]{wrong};
        var checkedMatch=CatalogSmartResolver.Resolve(input,rows,CatalogCore.Choose(input,rows),true);
        Check(checkedMatch.MatchStatus=="Unmatched" && checkedMatch.CandidateScopeChecked &&
            checkedMatch.AllCandidatesIncompatible && checkedMatch.Game==null &&
            !CatalogCore.CanAutoPlan(checkedMatch),"exhausted incompatible results leave no identity to select");
        var incomplete=CatalogSmartResolver.Resolve(input,rows,CatalogCore.Choose(input,rows),false);
        Check(!incomplete.AllCandidatesIncompatible && !incomplete.CandidateScopeChecked &&
            !CatalogCore.CanAutoPlan(incomplete),"incomplete search cannot settle the platform-only result");
        var unknown=new CatalogGame {Id=wrong.Id,Name=input.Name,FirstReleaseYear=2010,GameTypeId=0};
        var conflicting=new[]{wrong,unknown};
        var unresolved=CatalogSmartResolver.Resolve(input,conflicting,CatalogCore.Choose(input,conflicting),true);
        Check(!unresolved.AllCandidatesIncompatible && unresolved.MatchStatus=="Review" &&
            !CatalogCore.CanAutoPlan(unresolved),"an unchecked platform row prevents definitive exclusion");
    }

    private static void StoreIdentity()
    {
        const string title="Luminous Orchard";
        var input=Local(title,year:2021);
        var steam=new Guid("CB91DFC9-B977-43BF-8E70-55F46E410FAB");
        input.SteamAppId=CatalogCore.PlayniteSteamAppId(steam,"747");
        Check(input.SteamAppId==747 && CatalogCore.PlayniteSteamAppId(Guid.NewGuid(),"747")==0 &&
            CatalogCore.PlayniteSteamAppId(steam,"0747")==0,"only a canonical product ID from the official library is trusted");
        const string link=",\"external_games\":[{\"uid\":\"747\",\"external_game_source\":1}]";
        const string external="{\"game\":1341,\"uid\":\"747\",\"external_game_source\":1}";
        string winner=Record(1341,title,new[]{6L},metadata:link);
        string rival=Record(1342,title,new[]{6L},2021);
        string broad=Rows(new[]{winner,rival}.Concat(Enumerable.Range(1400,38)
            .Select(i=>Record(i,"Fixture Noise "+i,new[]{6L}))).ToArray());
        foreach (string scenario in new[]{"unique","conflicting","missing reverse link","wrong platform","other source","multi-platform"})
        {
            var local=Local(title,scenario=="multi-platform" ? Combined : Pc,year:2021);
            local.SteamAppId=input.SteamAppId;
            int linkReads=0;
            using (var transport=new Transport((path,query)=>{
                if (path=="/v4/external_games")
                {
                    linkReads++;
                    Check(query.Contains("external_game_source = 1 & uid = \"747\"; limit 12;"),"bounded exact source and UID filter");
                    if (scenario=="other source") return Rows(external.Replace("\"external_game_source\":1","\"external_game_source\":5"));
                    return scenario=="conflicting" ? Rows(external,external.Replace("1341","1342")) : Rows(external);
                }
                if (query.Contains("where id = (1341)"))
                {
                    if (scenario=="missing reverse link") return Rows(Record(1341,title,new[]{6L}));
                    if (scenario=="wrong platform") return Rows(Record(1341,title,new[]{48L},metadata:link));
                    return Rows(winner);
                }
                return query.Contains("search ") ? broad : Rows(winner,rival);
            }))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var match=Discover(local,client);
                bool ok=scenario=="unique";
                Check(CatalogCore.CanAutoPlan(match)==ok && (!ok || match.Game.Id==1341),"direct identity "+scenario);
                Check(linkReads==(scenario=="multi-platform"?0:1),"single product lookup only in supported platform scope");
                if (ok)
                {
                    var evidence=CatalogSmartResolver.DecisionFacts(local,match.Game);
                    var changed=Local(title,year:2021);changed.SteamAppId=748;
                    Check(!CatalogSmartResolver.LiveIdentityCompatible(changed,match.Game) &&
                        CatalogSmartResolver.DecisionFacts(changed,match.Game)!=evidence,"changed source identity revokes proof");
                    match.Game.SteamAppIds.Clear();
                    Check(!CatalogSmartResolver.LiveIdentityCompatible(local,match.Game) &&
                        CatalogSmartResolver.DecisionFacts(local,match.Game)!=evidence,"lost exact product link revokes proof");
                }
            }
        }
    }

    private static void EvidenceRecovery()
    {
        const string literal="Star_Lantern's Voyage";
        var input=Local(literal);
        var exact=Record(1361,literal,new[]{6L});
        using (var transport=new Transport(query=>Rows(exact)))
        using (var client=new IgdbReadOnly("test","test",transport))
        {
            Check(CatalogCore.CanAutoPlan(Discover(input,client)) &&
                transport.Queries.Any(q=>q.Contains("where name ~ \""+literal+"\";")),
                "literal underscore can be independently confirmed");
        }
        foreach (string caseName in new[]{"related","translated","malformed","wrong platform"})
        {
            string localTitle=caseName=="related" ? "Ivory Orchard Tales" : "Key of Heaven";
            string canonical=caseName=="related" ? "Ivory Orchard Saga" : "Kingdom of Paradise";
            var local=Local(localTitle,"Sony PlayStation Portable");
            string match=Record(1362,canonical,new[]{caseName=="wrong platform"?6L:38L},
                metadata:",\"alternative_names\":[{\"name\":\""+localTitle+"\"}]");
            using (var transport=new Transport((path,q)=>path=="/v4/alternative_names" ?
                Rows("{\"game\":1362,\"name\":\""+(caseName=="malformed"?"Wrong":localTitle)+"\"}") :
                q.Contains("where id = (1362)") ? Rows(match) : "[]"))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var pool=new List<CatalogGame>();
                var result=WorkspaceCatalogLookup.Discover(local,CatalogCore.QueryVariants(local.Name,local.Platform),
                    client,CancellationToken.None,pool);
                Check(CatalogCore.CanAutoPlan(result)==(caseName=="related"),"exact alternative-title link "+caseName);
                if (caseName=="translated") Check(result.MatchStatus=="Review" &&
                    CatalogSmartResolver.ReviewAlternatives(local,pool).Any(g=>g.Id==1362),
                    "verified translated title stays an actionable review lead");
                if (caseName=="malformed") Check(result.LookupLimited && !result.CandidateScopeChecked,
                    "malformed alternate response cannot close the search");
            }
        }
        var bundle=Local("Lunar Collection - Lantern II","Sony PlayStation");
        string pack=Record(1371,"Lunar Collection",new[]{7L},type:3);
        string member=Record(1372,"Lantern II",new[]{7L},metadata:",\"bundles\":[1371]");
        foreach (long rivalPlatform in new[]{6L,7L,0L})
        {
            string unrelatedEdition=Record(1373,"Lantern II",rivalPlatform==0 ? new long[0] : new[]{rivalPlatform});
            using (var transport=new Transport((path,q)=>path=="/v4/alternative_names" ? "[]" :
                q.Contains("where name ~ \"Lantern II\";") ? Rows(member,unrelatedEdition) :
                q.Contains("name ~ \"Lantern II\"*") ? Rows(member) : Rows(pack)))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var result=Discover(bundle,client);
                if (rivalPlatform==6)
                    Check(CatalogCore.CanAutoPlan(result) && result.Game.Id==1372 && result.CollectionId==1371,
                        "named collection and member links establish the sole platform-compatible identity");
                else
                    Check(!CatalogCore.CanAutoPlan(result) &&
                        result.ReviewLeads.Select(g=>g.Id).SequenceEqual(new[]{1372L,1373L}),
                        "same or unknown platform rival stays visible and prevents automatic collection matching");
            }
        }
    }

    private static void ScopedReleaseAvailability()
    {
        var input=Local("Rosewood Atlas",missing:(int)CatalogMissingField.Release);
        const string year=",\"release_dates\":[{\"platform\":{\"id\":6},\"y\":2012},{\"platform\":{\"id\":48}}]";
        string exact="{\"id\":1381,\"name\":\"Rosewood Atlas\",\"platforms\":[{\"id\":6},{\"id\":48}],\"game_type\":0"+year+"}";
        foreach (string scenario in new[]{"target year","unknown platform","disagreeing year"})
        {
            var body=scenario=="unknown platform"?exact.Replace("{\"platform\":{\"id\":48}}","{}"):
                scenario=="disagreeing year"?exact.Replace("\"y\":2012","\"y\":2012,\"date\":"+EpochYear(2011)):exact;
            using (var transport=new Transport(_=>Rows(body)))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var record=client.FetchById(1381,CancellationToken.None);
                var result=WorkspaceLiveComparison.Build(input,record,1381,input.Name);
                bool available=scenario=="target year";
                Check(result.PossibleAdditions==(available?1:0) &&
                    result.IncompleteMask==(available?0:(int)CatalogMissingField.Release),"scoped release data "+scenario);
                if (!available) InPrivateFolder(folder=>{
                    var dated=Local(input.Name,year:2012);
                    Check(CatalogSmartResolver.LiveIdentityCompatible(dated,record)==(scenario=="unknown platform"),
                        "contradictory year evidence is distinct from omitted release dates");
                    var now=DateTime.UtcNow;
                    var saved=WorkspaceIdentityRules.ManualRecord(input,record,now);
                    var cache=new CatalogScanCache(folder);cache.Load();cache.SaveBatch(new[]{saved},now);
                    Check(cache.SaveExactAvailability(input,saved,result,now,CancellationToken.None),"persist exact field failure");
                    cache.Load();
                    CatalogScanRecord reopened;
                    Check(cache.TryGet(input,now,out reopened) && reopened.IncompleteFieldMask==result.IncompleteMask &&
                        !reopened.HasRecentNoAdditions(input,now),"incomplete exact field stays retryable on restart");
                });
            }
        }
    }

    private static void CheckedCatalogDisposition()
    {
        foreach (var scenario in new[]{"no compatible record","alternate title","unknown platform","invalid alias response"})
        InPrivateFolder(folder=>{
            var input=Local("69 Willow Signal","Nintendo Game Boy Advance");
            var wrong=Record(1490,"Willow Signal",new[]{6L});
            var linked=Record(1491,"Beacon of Willows",new[]{24L},metadata:",\"alternative_names\":[{\"name\":\"Willow Signal\"}]");
            using (var transport=new Transport((path,q)=>{
                bool derived=q.Contains("\"Willow Signal\"");
                if (path.EndsWith("/alternative_names",StringComparison.Ordinal))
                {
                    if (!derived) return "[]";
                    if (scenario=="invalid alias response") return Rows("{\"game\":1491,\"name\":\"Other\"}");
                    return scenario=="alternate title" ? Rows("{\"game\":1491,\"name\":\"Willow Signal\"}") : "[]";
                }
                if (q.Contains("where id = (1491)")) return Rows(linked);
                if (q.Contains("where platforms = ")) return "[]";
                if (scenario=="unknown platform") return Rows(Record(1492,input.Name,null));
                return Rows(wrong);
            }))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var result=new WorkspaceCatalogLookup(folder).Run(new[]{input},"test","test",CancellationToken.None,null,client);
                var match=result.Unresolved[input.Id];
                bool terminal=scenario=="no compatible record";
                Check(match.NoCompatibleMatch==terminal && !CatalogCore.CanAutoPlan(match),scenario+" catalog disposition");
                var cache=new CatalogScanCache(folder);cache.Load();
                var now=DateTime.UtcNow;
                CatalogScanRecord record;
                Check(cache.TryGet(input,now,out record) &&
                    record.HasRecentNoCompatibleMatch(input,null,now)==terminal,scenario+" persisted catalog disposition");
                if (terminal)
                {
                    Check(!record.HasRecentNoCompatibleMatch(input,null,now.AddHours(25)) &&
                        !record.HasRecentNoAdditions(input,now),"catalog absence expires and cannot stand for exact field evidence");
                    input.LocalReleaseYear=2008;
                    Check(!record.HasRecentNoCompatibleMatch(input,null,now),"catalog absence binds the local release context");
                }
                if (scenario=="alternate title") Check(match.ReviewLeads.Single().Id==1491,"derived alternate title becomes a review lead");
                if (scenario=="unknown platform" || scenario=="invalid alias response")
                    Check(match.LookupLimited && record.CandidateCheckIncomplete,"inconclusive provider evidence stays retryable");
            }
        });
    }

    private static void ReleaseQualifiedReviewLeads()
    {
        var bundle=Local("Copper River + Marsh Route DLC",Pc);
        var bundleRecord=new CatalogGame {Id=1503,Name="Copper River Premium Pack",
            Aliases=new List<string>{bundle.Name},PlatformIds=new List<long>{6},GameTypeId=3};
        Check(CatalogSmartResolver.ReviewAlternatives(bundle,new[]{bundleRecord}).Single().Id==1503,
            "an explicit provider alias keeps a named bundle available for review");
        foreach (string qualifier in new[]{"Beta","Playtest","Launcher","DLC"})
        {
            var local=Local("Copper River ("+qualifier+")",Pc);
            var baseRelease=Record(1501,"Copper River",new[]{6L});
            var namedRelease=Record(1502,local.Name,new[]{6L});
            using (var baseOnly=new Transport(q=>q.Contains("where name =") ? "[]" : Rows(baseRelease)))
            using (var client=new IgdbReadOnly("test","test",baseOnly))
            {
                var match=Discover(local,client);
                Check(!CatalogCore.CanAutoPlan(match) &&
                    (match.ReviewLeads==null || match.ReviewLeads.All(g=>g.Id!=1501)),
                    "a base release cannot stand in for an explicit "+qualifier+" qualifier");
            }
            using (var exact=new Transport(_=>Rows(baseRelease,namedRelease)))
            using (var client=new IgdbReadOnly("test","test",exact))
            {
                var match=Discover(local,client);
                Check(!CatalogCore.CanAutoPlan(match) && match.ReviewLeads.Select(g=>g.Id).SequenceEqual(new[]{1502L}),
                    "an explicitly labeled catalog record can still be checked in review: "+qualifier);
            }
        }
    }

    private static void LinkedPlatformReleases()
    {
        foreach (var target in new[]{Tuple.Create(Pc,6L),Tuple.Create("Sony PlayStation",7L)})
        foreach (var scenario in new[]{"verified","unrelated local year","unknown rival platform"})
        {
            var input=Local("Silver Causeway",target.Item1,year:scenario=="unrelated local year"?2025:2002);
            var original=Record(1513,input.Name,new[]{33L},year:2002,first:2000);
            var release=Record(1514,input.Name+": Expanded Edition",new[]{target.Item2},year:2014,
                metadata:",\"parent_game\":1513",type:10);
            var rival=Record(1515,input.Name+": Remastered Edition",null,type:9);
            using (var transport=new Transport(q=>q.Contains("where name ~ \""+input.Name+"\";") ? Rows(original) :
                q.Contains("where platforms = ") ? scenario=="unknown rival platform" ? Rows(release,rival) : Rows(release) :
                Rows(original,release)))
            using (var client=new IgdbReadOnly("fixture","fixture",transport))
            {
                var result=Discover(input,client);
                bool verified=scenario=="verified";
                Check(CatalogCore.CanAutoPlan(result)==verified,scenario+" linked platform release");
                if (verified)
                    Check(result.Game.Id==1514 && result.BaseReleaseId==1513,"the exact original anchors only its unique platform edition");
            }
        }
    }

    private static void PickerPlatformOptions()
    {
        var local=Local("Willow Signal",Combined);
        var wrong=new CatalogGame {Id=1510,Name=local.Name,PlatformIds=new List<long>{6},Platforms=new List<string>{Combined}};
        var full=new CatalogGame {Id=1511,Name=local.Name,PlatformIds=new List<long>{6,49,169}};
        var unknown=new CatalogGame {Id=1512,Name=local.Name};
        var inconsistent=new CatalogGame {Id=full.Id,Name=full.Name,PlatformIds=new List<long>{6}};
        int omitted;
        var options=WorkspaceIdentityRules.CandidateOptions(local,new[]{wrong,full,unknown},new HashSet<long>(),out omitted);
        Check(omitted==1 && options.Select(x=>x.Id).SequenceEqual(new[]{full.Id,unknown.Id}) &&
            !WorkspaceIdentityRules.MatchesExact(local,unknown.Id,unknown.Name,unknown),"picker uses structured IDs and exact check for sparse rows");
        options=WorkspaceIdentityRules.CandidateOptions(local,new[]{full,inconsistent,unknown},new HashSet<long>{unknown.Id},out omitted);
        Check(omitted==2 && options.Count==0,"conflicting and previously rejected copies cannot be offered again");
    }

    private static void IndependentStoreAlias()
    {
        var input=Local("Morning Lighthouse");
        input.SteamAppId=747;
        const string translated="Evening Lookout";
        const string link=",\"external_games\":[{\"uid\":\"747\",\"external_game_source\":1}]";
        const string alias=",\"alternative_names\":[{\"name\":\"Morning Lighthouse\"}]";
        foreach (var scenario in new[]{"corroborated","missing alias","different edition","wrong platform","no reverse link"})
        {
            var title=scenario=="different edition" ? translated+" Deluxe Edition" : translated;
            var row=Record(1520,title,new[]{scenario=="wrong platform" ? 48L : 6L},metadata:
                (scenario=="no reverse link" ? "" : link)+(scenario=="missing alias" ? "" : alias));
            using (var transport=new Transport((path,q)=>path.EndsWith("/external_games",StringComparison.Ordinal) ?
                Rows("{\"game\":1520,\"uid\":\"747\",\"external_game_source\":1}") :
                q.Contains("where id = (1520)") || q.Contains("search ") ? Rows(row) : "[]"))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var match=Discover(input,client);
                Check(CatalogCore.CanAutoPlan(match)==(scenario=="corroborated"),scenario+" translated Steam identity");
            }
        }
    }

    private static void CompetingStoreEvidence()
    {
        const string title="Coral Signal";
        const string link=",\"external_games\":[{\"uid\":\"747\",\"external_game_source\":1}]";
        const string product="{\"game\":1602,\"uid\":\"747\",\"external_game_source\":1}";
        foreach (string scenario in new[]{"other record","two links","missing reverse","different product","no links","corroborated","unavailable",
            "unconfirmed link","inconsistent links","same product"})
        {
            var input=Local(title);
            input.SteamAppId=747;
            string first=Record(1601,title,new[]{6L},metadata:scenario=="different product" ? link.Replace("747","999") :
                scenario=="unconfirmed link" || scenario=="inconsistent links" || scenario=="same product" ? link : "");
            string second=Record(1602,scenario=="corroborated" || scenario=="inconsistent links" ? title : "Unrelated Signal",new[]{6L},
                metadata:scenario=="missing reverse" ? "" : link);
            int reads=0;
            using (var transport=new Transport((path,q)=>{
                if (path=="/v4/external_games")
                {
                    reads++;
                    if (scenario=="two links") return Rows(product,product.Replace("1602","1601"));
                    if (scenario=="unavailable") return null;
                    if (scenario=="same product") return Rows(product.Replace("1602","1601"));
                    if (scenario=="no links" || scenario=="different product" || scenario=="unconfirmed link") return "[]";
                    return Rows(product);
                }
                return q.Contains("where id = (1602)") ? Rows(second) : Rows(first);
            }))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var match=Discover(input,client);
                bool allowed=scenario=="same product" || scenario=="no links" || scenario=="corroborated";
                Check(CatalogCore.CanAutoPlan(match)==allowed && (!allowed ||
                    match.Game.Id==(scenario=="corroborated" ? 1602 : 1601)),scenario+" with an exact title");
                if (scenario=="same product")
                    Check(!transport.Queries.Any(q=>q.Contains("where id = (1601)")),
                        "a corroborated exact hit needs no duplicate discovery read");
                Check(reads==1 && (scenario!="unavailable" || match.ProviderCheckIncomplete),
                    "bounded product check before title approval: "+scenario);
            }
        }
    }

    private static void EditionAndReviewBoundaries()
    {
        foreach (string suffix in new[]{": II Remastered Edition",": 3 Expanded Edition",": Expanded Edition"})
        {
            var input=Local("Silver Causeway");
            var original=Record(1610,input.Name,new[]{33L});
            var release=Record(1611,input.Name+suffix,new[]{6L},metadata:",\"parent_game\":1610",type:10);
            using (var transport=new Transport(q=>q.Contains("where name ~ \"Silver Causeway\";") ? Rows(original) :
                q.Contains("where platforms = ") ? Rows(release) : Rows(original,release)))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var match=Discover(input,client);
                Check(CatalogCore.CanAutoPlan(match)==(suffix==": Expanded Edition"),"platform title must preserve installment "+suffix);
            }
        }
        foreach (var other in new[]{Record(1620,"Silver Causeway II",new[]{6L}),
            Record(1621,"Silver Causeway: Founder's Pack",new[]{6L},type:1)})
        {
            var input=Local("Silver Causeway");
            using (var transport=new Transport(q=>q.Contains("where name ~ \"Silver Causeway\";") ? "[]" : Rows(other)))
            using (var client=new IgdbReadOnly("test","test",transport))
            {
                var match=Discover(input,client);
                Check(!CatalogCore.CanAutoPlan(match) && match.NoCompatibleMatch,"only incompatible hits after complete lookup");
            }
        }
    }

    internal static void Run()
    {
        TargetedRivalFacts();
        AliasAcrossDuplicateRows();
        IncompatiblePlatformOnly();
        StoreIdentity();
        CompetingStoreEvidence();
        EditionAndReviewBoundaries();
        EvidenceRecovery();
        ScopedReleaseAvailability();
        PlatformScopeAndDateContext();
        PlatformWrapper();
        CandidateAvailability();
        JournalChoice();
        ExactArtworkProjection();
        CheckedCatalogDisposition();
        ReleaseQualifiedReviewLeads();
        LinkedPlatformReleases();
        PickerPlatformOptions();
        IndependentStoreAlias();
        Console.WriteLine("PASS: "+checks+" Stage 5 identity, availability and exact-plan checks with offline provider fixtures.");
    }
}
