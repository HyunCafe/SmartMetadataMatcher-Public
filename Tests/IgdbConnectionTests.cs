using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SmartMetadataMatcher;

internal static class IgdbConnectionTests
{
    private static int checks;
    private static void Check(bool good,string name)
    { checks++;if(!good)throw new Exception("FAIL: IGDB connection "+name); }
    private sealed class FakeHandler : HttpMessageHandler
    {
        internal Queue<Func<HttpRequestMessage,HttpResponseMessage>> Steps =
            new Queue<Func<HttpRequestMessage,HttpResponseMessage>>();
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage m,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls++;
            if(Steps.Count==0)throw new Exception("Unexpected request");
            return Task.FromResult(Steps.Dequeue()(m));
        }
    }
    private static HttpResponseMessage Response(int code,string body)
    { return new HttpResponseMessage((HttpStatusCode)code) {Content=new StringContent(body)}; }
    private static FakeHandler Handler(int auth,int api,string authBody,string apiBody)
    {
        var h=new FakeHandler();
        h.Steps.Enqueue(m=>{
            Check(m.RequestUri.AbsoluteUri=="https://id.twitch.tv/oauth2/token","fixed OAuth HTTPS host");
            Check(m.Method==HttpMethod.Post,"OAuth POST");
            var body=m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            Check(body.Contains("client_id=sample") && body.Contains("client_secret=example"),"OAuth form credentials");
            return Response(auth,authBody);
        });
        if(auth>=200 && auth<300)
            h.Steps.Enqueue(m=>{
                Check(m.RequestUri.AbsoluteUri=="https://api.igdb.com/v4/games","fixed IGDB HTTPS host");
                Check(m.Method==HttpMethod.Post,"IGDB query POST");
                Check(m.Headers.Authorization!=null && m.Headers.Authorization.Parameter=="test-token","Bearer token");
                Check(m.Headers.Contains("Client-ID"),"IGDB Client-ID header");
                var text=m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                Check(text=="fields id; limit 1;","bounded read-only game query");
                Check(!text.Contains("example") && !text.Contains("sample"),"secrets absent from API body");
                return Response(api,apiBody);
            });
        return h;
    }
    private static bool Test(int auth,int api,string authBody,string apiBody,int expectedCalls=-1)
    {
        var h=Handler(auth,api,authBody,apiBody);
        using(var client=new IgdbReadOnly("sample","example",h))
        {
            var result=client.TestConnection(CancellationToken.None);
            Check(result!=null && !String.IsNullOrEmpty(result.Message),"result has safe message");
            Check(!result.Message.Contains("test-token") && !result.Message.Contains("example"),
                "result never leaks tokens or secrets");
            Check(h.Calls==(expectedCalls<0?(auth>=200 && auth<300?2:1):expectedCalls),"request count");
            return result.Connected;
        }
    }

    private static void ExactDiscoveryKeepsEditionEvidence(string token)
    {
        var handler = new FakeHandler();
        handler.Steps.Enqueue(request => Response(200, token));
        handler.Steps.Enqueue(request => {
            var query = request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            Check(query.Contains("game_type,version_parent") && query.Contains("where name ~ \"Silver Horizon\""),
                "exact discovery requests the provider's edition evidence");
            return Response(200, "[{\"id\":901,\"name\":\"Silver Horizon\",\"game_type\":0," +
                "\"version_parent\":812,\"version_title\":\"Limited Edition\",\"total_rating_count\":17," +
                "\"platforms\":[{\"id\":19,\"name\":\"Super Nintendo\"}]} ," +
                "{\"id\":902,\"name\":\"Silver Horizon II\",\"game_type\":0}]");
        });
        using (var client = new IgdbReadOnly("sample", "example", handler))
        {
            var found = client.SearchExactTitle("Silver Horizon", CancellationToken.None);
            Check(found.Count == 1 && found[0].Id == 901 && found[0].PlatformIds.Contains(19),
                "exact title rejects the sequel and retains the structured platform");
            Check(found[0].GameTypeId == 0 && found[0].VersionParentId == 812 &&
                found[0].VersionTitle == "Limited Edition" && found[0].RatingCount == 17,
                "exact discovery preserves the release type and edition instead of treating them as absent");
            client.SearchExactTitle("Silver Horizon", CancellationToken.None);
            Check(handler.Calls == 2, "a repeated discovery avoids a redundant network request");
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                try { client.SearchExactTitle("Silver Horizon", cancellation.Token); }
                catch (OperationCanceledException) { return; }
                throw new Exception("A cache hit returned after cancellation");
            }
        }
    }

    private static void SharedRequestPolicy(string token)
    {
        var handler = new FakeHandler();
        handler.Steps.Enqueue(_ => Response(200, token));
        foreach (var game in new[] {"Silver Star", "Silver Stars", "Silver Star II"})
        {
            var expected = game;
            handler.Steps.Enqueue(request => {
                Check(request.Content.ReadAsStringAsync().Result.Contains("search \"" + expected + "\""),
                    "overlapping search variants preserve request order and reuse individual queries");
                return Response(200, "[]");
            });
        }
        handler.Steps.Enqueue(_ => Response(503, "provider body"));
        handler.Steps.Enqueue(_ => Response(200, "[{\"id\":42,\"name\":\"Silver Star\"}]"));
        handler.Steps.Enqueue(_ => Response(200, "[{\"id\":42,\"name\":\"Silver Star Revised\"}]"));
        using (var client = new IgdbReadOnly("sample", "example", handler))
        {
            client.SearchVariants(new[] {"Silver Star", "Silver Stars"}, CancellationToken.None);
            client.SearchVariants(new[] {"Silver Stars", "Silver Star II"}, CancellationToken.None);
            Check(handler.Calls == 4, "one OAuth and three distinct discovery requests");
            Check(client.FetchById(42, CancellationToken.None).Name=="Silver Star" &&
                client.FetchById(42, CancellationToken.None).Name=="Silver Star Revised" && handler.Calls==7,
                "exact fetch retries transient errors and never returns a cached identity");
        }

        var limited = new FakeHandler();
        limited.Steps.Enqueue(_ => Response(200, token));
        limited.Steps.Enqueue(_ => {
            var response = Response(429, "untrusted provider response body");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
            return response;
        });
        using (var client = new IgdbReadOnly("sample", "example", limited))
        {
            bool stopped = false;
            try { client.SearchVariants(new[] {"Missing title"}, CancellationToken.None); }
            catch (InvalidOperationException issue) { stopped = issue.Message.Contains("HTTP 429") && !issue.Message.Contains("untrusted"); }
            Check(stopped && limited.Calls == 2, "long rate-limit delay stops safely without leaking the provider body");
        }
    }

    private static void TransportTimeoutIsNotUserCancellation(string token)
    {
        foreach (bool duringAuthentication in new[] { true, false })
        {
            var handler = new FakeHandler();
            if (!duringAuthentication) handler.Steps.Enqueue(_ => Response(200, token));
            handler.Steps.Enqueue(_ => { throw new TaskCanceledException("untrusted transport detail"); });
            using (var client = new IgdbReadOnly("sample", "example", handler))
            {
                try { client.SearchVariants(new[] { "Silver Star" }, CancellationToken.None); }
                catch (TimeoutException issue)
                {
                    Check(issue.Message.Contains("timed out") && !issue.Message.Contains("untrusted"),
                        "transport timeout has a safe error and cannot report a user cancellation");
                    continue;
                }
                throw new Exception("A transport timeout must be reported as a timeout");
            }
        }
    }

    private static void BulkExactIdentityLookups(string token)
    {
        var handler = new FakeHandler();
        handler.Steps.Enqueue(_ => Response(200, token));
        for (int start = 1; start <= 392; start += 50)
        {
            var page = Enumerable.Range(start, Math.Min(50, 393 - start)).ToArray();
            handler.Steps.Enqueue(request => {
                var query = request.Content.ReadAsStringAsync().Result;
                Check(query.Contains("where id = (" + String.Join(",", page) + "); limit " + page.Length + ";"),
                    "exact identity page contains only the expected bounded IDs");
                string records = String.Join(",", page.Where(id => id != 392).Reverse().Select(id =>
                    "{\"id\":" + id + ",\"name\":\"Exact title\",\"platforms\":[{\"id\":19}]}"));
                return Response(200, "[" + records + "]");
            });
        }
        using (var client = new IgdbReadOnly("sample", "example", handler))
        {
            var result = client.FetchIdentities(Enumerable.Range(1, 392).Select(id => (long)id).Concat(new[] { 1L }),
                CancellationToken.None);
            Check(handler.Calls == 9 && result.Count == 391 && !result.ContainsKey(392) &&
                result[1].PlatformIds.SequenceEqual(new[] { 19L }),
                "392 distinct lookups use eight pages and one OAuth call; a missing ID stays missing");
        }
        foreach (var payload in new[] { "[{\"id\":2}]", "[{\"id\":1},{\"id\":1}]" })
        {
            var bad = new FakeHandler();
            bad.Steps.Enqueue(_ => Response(200, token));
            bad.Steps.Enqueue(_ => Response(200, payload));
            using (var client = new IgdbReadOnly("sample", "example", bad))
            {
                try { client.FetchIdentities(new[] { 1L }, CancellationToken.None); }
                catch (InvalidDataException) { checks++; continue; }
                throw new Exception("Unexpected or duplicate ID accepted for bulk approval");
            }
        }
    }
    private static void ExactFieldPage(string token)
    {
        var handler = new FakeHandler();
        handler.Steps.Enqueue(_ => Response(200,token));
        handler.Steps.Enqueue(request => {
            var query = request.Content.ReadAsStringAsync().Result;
            Check(query.Contains("genres.name") && query.Contains("involved_companies.publisher") &&
                query.Contains("release_dates.y") && query.Contains("release_dates.platform.id") &&
                query.EndsWith("; where id = (71,72); limit 2;",StringComparison.Ordinal),
                "field pages request current metadata for just the requested identities");
            return Response(200,"[{\"id\":71,\"name\":\"Portal\",\"platforms\":[{\"id\":6}]," +
                "\"genres\":[{\"name\":\"Puzzle\"}],\"collections\":[{\"name\":\"Portal\"}]," +
                "\"involved_companies\":[{\"developer\":true,\"company\":{\"name\":\"Example\"}}]}]");
        });
        using (var client = new IgdbReadOnly("sample","example",handler))
        {
            var page = client.FetchExactPage(new List<long> {71,72},CancellationToken.None);
            Check(page.Count == 1 && page[71].Genres.Single() == "Puzzle" &&
                page[71].Developers.Single() == "Example" && page[71].Publishers.Count == 0 &&
                page[71].SeriesNames.Single() == "Portal" && page[71].PlatformIds.Single() == 6,
                "missing record stays absent and exact metadata matches the single-record representation");
            var cancel = new CancellationToken(true);
            try { client.FetchExactPage(new List<long> {71},cancel); throw new Exception("Canceled page accepted."); }
            catch (OperationCanceledException) { Check(handler.Calls == 2,"canceled page makes no request"); }
        }
    }
    private static void StrictRivalCoverage(string token)
    {
        const string record="{\"id\":901,\"name\":\"Silver Horizon\",\"game_type\":0,\"first_release_date\":1262304000,"+
            "\"platforms\":[{\"id\":6}],\"release_dates\":[{\"platform\":{\"id\":6},\"date\":1262304000}]}";
        foreach (string scenario in new[]{"hidden rival","wrong year","missing","prefix only","truncated","unavailable","unique"})
        {
            var input=new CatalogInput {Id=Guid.NewGuid(),Name="Silver Horizon",Platform="PC (Windows)",
                LocalReleaseYear=scenario=="wrong year"?2018:0,MissingCount=1,MissingMask=1};
            var h=new FakeHandler();
            h.Steps.Enqueue(_=>Response(200,token));
            h.Steps.Enqueue(_=>Response(200,scenario=="prefix only"?"[]":"["+record+"]"));
            var exact=scenario=="missing" || scenario=="prefix only"?"[]":scenario=="hidden rival"?
                "["+record+","+record.Replace("901","902")+"]":scenario=="truncated"?
                "["+String.Join(",",Enumerable.Range(901,101).Select(id=>record.Replace("901",id.ToString())))+"]":
                "["+record+"]";
            h.Steps.Enqueue(_=>Response(scenario=="unavailable"?403:200,exact));
            h.Steps.Enqueue(_=>Response(200,scenario=="prefix only"?"["+record+"]":exact));
            h.Steps.Enqueue(_=>Response(200,"[]"));
            using(var client=new IgdbReadOnly("sample","example",h))
            {
                var found=client.SearchVariants(new[]{input.Name},CancellationToken.None);
                var match=CatalogSmartResolver.ResolveWithExactFallback(input,found,client,CancellationToken.None);
                Check(CatalogCore.CanAutoPlan(match)==(scenario=="unique"),"independent rival verdict: "+scenario);
                Check(match.ProviderCheckIncomplete==(scenario=="unavailable"),"provider failure distinct from completed ambiguous search: "+scenario);
                if (scenario=="unique")
                {
                    Check(h.Calls==3 && match.Game.Id==901,
                        "canonical strict needs only discovery and one complete exact-name query");
                    match.ProviderCheckIncomplete=true;
                    Check(!CatalogCore.CanAutoPlan(match),"failed provider evidence cannot authorize even a strong candidate");
                }
            }
        }
    }


    private static void TargetedDiscoveryRecovery(string token)
    {
        const string exact="{\"id\":901,\"name\":\"Silver Horizon\",\"game_type\":0,\"first_release_date\":1262304000,"+
            "\"platforms\":[{\"id\":6}],\"release_dates\":[{\"platform\":{\"id\":6},\"date\":1262304000}]}";
        string single="["+exact+"]";
        string broad="["+String.Join(",",Enumerable.Range(1000,40).Select(id=>exact.Replace("901",id.ToString())
            .Replace("Silver Horizon","Unrelated "+id).Replace("\"id\":6","\"id\":24")))+"]";
        foreach(string scenario in new[]{"recovered","paged","scoped overflow","overlapping page","later rival",
            "wrong platform","material disagreement","same platform rival"})
        {
            var input=new CatalogInput {Id=Guid.NewGuid(),Name="Silver Horizon",Platform="PC (Windows)",MissingCount=1,MissingMask=1};
            var h=new FakeHandler();
            bool scopedQuery=false,exactQuery=false,prefixQuery=false;
            bool needsSecond=scenario=="paged" || scenario=="scoped overflow" ||
                scenario=="overlapping page" || scenario=="later rival";
            bool secondSeen=false;
            string scopedNoise="["+String.Join(",",new[]{exact}.Concat(Enumerable.Range(1500,39)
                .Select(id=>exact.Replace("901",id.ToString()).Replace("Silver Horizon","Unrelated "+id))))+"]";
            h.Steps.Enqueue(_=>Response(200,token));
            h.Steps.Enqueue(_=>Response(200,broad));
            h.Steps.Enqueue(m=>{
                var query=m.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                scopedQuery=query.Contains("search \"Silver Horizon\"") && query.Contains("where platforms = 6; limit 40;");
                var body=needsSecond ? scopedNoise :
                    scenario=="wrong platform"?single.Replace("\"id\":6","\"id\":24"):
                    scenario=="material disagreement"?single.Replace("\"game_type\":0","\"game_type\":8"):
                    scenario=="same platform rival"?"["+exact+","+exact.Replace("901","902")+"]":single;
                return Response(200,body);
            });
            if (needsSecond) h.Steps.Enqueue(m=>{
                secondSeen=m.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("limit 40; offset 40;");
                return Response(200,scenario=="paged" ? "[]" : scenario=="overlapping page" ? single :
                    scenario=="later rival" ? "["+exact.Replace("901","902")+"]" :
                    "["+String.Join(",",Enumerable.Range(1700,40).Select(id=>exact.Replace("901",id.ToString())))+"]");
            });
            var exactBody=scenario=="same platform rival"?"["+exact+","+exact.Replace("901","902")+"]":single;
            h.Steps.Enqueue(m=>{exactQuery=m.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("where name ~ \"Silver Horizon\"");return Response(200,exactBody);});
            h.Steps.Enqueue(m=>{prefixQuery=m.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("where platforms = 6 & name ~ \"Silver Horizon\"*");return Response(200,exactBody);});
            h.Steps.Enqueue(_=>Response(200,exactBody));
            using(var client=new IgdbReadOnly("sample","example",h))
            {
                var found=client.SearchVariants(new[]{input.Name},CancellationToken.None);
                var match=CatalogSmartResolver.ResolveWithExactFallback(input,found,client,CancellationToken.None);
                Check(scopedQuery && exactQuery && prefixQuery && secondSeen==needsSecond,
                    "saturated search completes bounded target and rival queries: "+scenario);
                Check(CatalogCore.CanAutoPlan(match)==(scenario=="recovered" || scenario=="paged"),
                    "targeted recovery verdict: "+scenario);
                if(scenario=="recovered") Check(match.Game.Id==901 && h.Calls==5,"targeted unique identity and request count");
                if(scenario=="paged") Check(match.Game.Id==901 && h.Calls==6,"one extra page recovers the unique canonical ID");
            }
        }
        // Stripping a leading number can discover a candidate, not establish identity.
        var indexed=new CatalogInput {Id=Guid.NewGuid(),Name="66 Sudoku",Platform="Game Boy Advance",MissingMask=1,MissingCount=1};
        var candidate="[{\"id\":903,\"name\":\"Sudoku\",\"game_type\":0,\"first_release_date\":1262304000,\"platforms\":[{\"id\":24}]}]";
        var handler=new FakeHandler();
        bool leadQuery=false;
        handler.Steps.Enqueue(_=>Response(200,token));
        handler.Steps.Enqueue(_=>Response(200,"[]"));
        handler.Steps.Enqueue(m=>{leadQuery=m.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("where platforms = 24 & name ~ \"Sudoku\"*");return Response(200,candidate);});
        handler.Steps.Enqueue(_=>Response(200,"[]"));
        handler.Steps.Enqueue(_=>Response(200,"[]"));
        handler.Steps.Enqueue(_=>Response(200,candidate));
        using(var client=new IgdbReadOnly("sample","example",handler))
        {
            var found=client.SearchVariants(new[]{indexed.Name},CancellationToken.None);
            var match=CatalogSmartResolver.ResolveWithExactFallback(indexed,found,client,CancellationToken.None);
            Check(leadQuery && match.CandidatesFound>0,"indexed title searches the target platform for the derived lead");
            Check(!CatalogCore.CanAutoPlan(match),"index stripping alone never proves identity");
        }
    }

    internal static void RunStage1()
    {
        const string token = "{\"access_token\":\"test-token\"}";
        const string title = "Silver Horizon";
        const string main = "{\"id\":901,\"name\":\"Silver Horizon\",\"game_type\":0,\"first_release_date\":1262304000,\"platforms\":[{\"id\":6}],\"release_dates\":[{\"platform\":{\"id\":6},\"date\":1262304000}]}";
        string rival = main.Replace("901", "902");
        string unknown = rival.Replace("\"game_type\":0,", "");
        string otherPlatform = rival.Replace("\"id\":6", "\"id\":24");
        string remake = rival.Replace("\"game_type\":0", "\"game_type\":8");
        string dlc = rival.Replace("\"game_type\":0", "\"game_type\":1");
        string ordinal = main.Replace("Silver Horizon", "Silver Horizon II");
        string sequel = main.Replace("Silver Horizon", "Silver Horizon III");
        string edition = main.Replace("Silver Horizon", "Silver Horizon Remastered");
        string single = "[" + main + "]";
        string numbered=main.Replace("Silver Horizon", "Silver Horizon 2");
        string unknownOrdinal=ordinal.Replace("901", "902").Replace("\"game_type\":0,", "");
        string unknownSequel=sequel.Replace("901", "902").Replace("\"game_type\":0,", "");
        string sparse=main.Replace("\"game_type\":0,", "");
        // Expected IDs are fixed by the fixture's declared identity, not by the matcher output.
        // Zero means no unattended identity is justified, not necessarily Unmatched.
        var cases = new[] {
            Tuple.Create("unique canonical", title, single, single, single, 0, 901L),
            Tuple.Create("same title other platform", title, single, "["+main+","+otherPlatform+"]", single, 0, 901L),
            Tuple.Create("known non-playable DLC rival", title, single, "["+main+","+dlc+"]", "["+main+","+dlc+"]", 0, 901L),
            Tuple.Create("hidden same-platform rival", title, single, "["+main+","+rival+"]", "["+main+","+rival+"]", 0, 0L),
            Tuple.Create("unclassified same-platform rival", title, single, "["+main+","+unknown+"]", "["+main+","+unknown+"]", 0, 0L),
            Tuple.Create("unclassified other-platform rival", title, single, "["+main+","+otherPlatform.Replace("\"game_type\":0,", "")+"]", single, 0, 901L),
            Tuple.Create("same-title remake", title, single, "["+main+","+remake+"]", "["+main+","+remake+"]", 0, 0L),
            Tuple.Create("release-year conflict", title, single, single, single, 2018, 0L),
            Tuple.Create("incomplete exact query", title, single, "["+String.Join(",", Enumerable.Range(1000,101).Select(id=>main.Replace("901",id.ToString())))+"]", single, 0, 0L),
            Tuple.Create("ordinal alias", title+" 2", "["+ordinal+"]", "[]", "[]", 0, 901L),
            Tuple.Create("different sequel", title+" 2", "["+sequel+"]", "[]", "[]", 0, 0L),
            Tuple.Create("different edition", title, "["+edition+"]", "[]", "["+edition+"]", 0, 0L),
            Tuple.Create("no catalog candidate", title, "[]", "[]", "[]", 0, 0L),
            Tuple.Create("unclassified ordinal rival in discovery", title+" 2", "["+numbered+","+unknownOrdinal+"]", "["+numbered+"]", "["+numbered+"]", 0, 0L),
            Tuple.Create("unclassified different sequel", title, "["+main+","+unknownSequel+"]", single, single, 0, 901L),
            Tuple.Create("same ID type supplied by exact lookup", title, "["+sparse+"]", single, single, 0, 901L)
        };
        int failed=0, accepted=0, wrong=0, positives=0, correct=0;
        foreach (var c in cases)
        {
            var input=new CatalogInput { Id=Guid.NewGuid(), Name=c.Item2, Platform="PC (Windows)",
                LocalReleaseYear=c.Item6, MissingMask=1, MissingCount=1 };
            var h=new FakeHandler();
            h.Steps.Enqueue(_=>Response(200,token));
            h.Steps.Enqueue(_=>Response(200,c.Item3));
            h.Steps.Enqueue(_=>Response(200,c.Item4));
            h.Steps.Enqueue(_=>Response(200,c.Item5));
            h.Steps.Enqueue(_=>Response(200,"[]"));
            using(var client=new IgdbReadOnly("sample","example",h))
            {
                var found=client.SearchVariants(new[]{input.Name},CancellationToken.None);
                var match=CatalogSmartResolver.ResolveWithExactFallback(input,found,client,CancellationToken.None);
                long actual=CatalogCore.CanAutoPlan(match) && match.Game!=null ? match.Game.Id : 0;
                if(c.Item7!=0)positives++;
                if(actual!=0){accepted++;if(actual==c.Item7)correct++;else wrong++;}
                bool ok=actual==c.Item7 && h.Calls>=3 && h.Calls<=5 &&
                    (c.Item1!="no catalog candidate" || match.MatchStatus=="Unmatched");
                if(!ok)failed++;
                Console.WriteLine("STAGE1 {0}: {1} expected={2} actual={3} requests={4} status={5}",
                    ok?"PASS":"FAIL",c.Item1,c.Item7,actual,h.Calls-1,match.MatchStatus);
            }
        }
        Console.WriteLine("STAGE1 TOTAL cases={0} passed={1} expected_positive={2} accepted={3} correct_accepted={4} wrong_accepted={5}",
            cases.Length,cases.Length-failed,positives,accepted,correct,wrong);
        if(failed!=0)throw new Exception("STAGE1 corpus has "+failed+" failed case(s).");
    }

    internal static void RunStage4Discovery(bool expectReuse)
    {
        const string auth = "{\"access_token\":\"test-token\"}";
        const string complete = "{\"id\":901,\"name\":\"Silver Horizon\",\"game_type\":0,\"first_release_date\":1262304000,\"platforms\":[{\"id\":6}],\"release_dates\":[{\"platform\":{\"id\":6},\"date\":1262304000}]}";
        string rival=complete.Replace("901","902");
        foreach(bool sparse in new[]{false,true})
        {
            var body="["+complete+","+(sparse ? rival.Replace(",\"release_dates\":[{\"platform\":{\"id\":6},\"date\":1262304000}]","") : rival)+"]";
            var input=new CatalogInput {Id=Guid.NewGuid(),Name="Silver Horizon",Platform="PC (Windows)",MissingMask=1,MissingCount=1};
            var h=new FakeHandler();
            h.Steps.Enqueue(_=>Response(200,auth));
            h.Steps.Enqueue(_=>Response(200,"["+complete+"]"));
            h.Steps.Enqueue(_=>Response(200,body));
            h.Steps.Enqueue(_=>Response(200,body));
            h.Steps.Enqueue(_=>Response(200,"["+rival+"]"));
            using(var client=new IgdbReadOnly("sample","example",h))
            {
                var sw=System.Diagnostics.Stopwatch.StartNew();
                var found=client.SearchVariants(new[]{input.Name},CancellationToken.None);
                var match=CatalogSmartResolver.ResolveWithExactFallback(input,found,client,CancellationToken.None);
                bool reused=expectReuse && !sparse;
                Check(match.MatchStatus=="Review" && !CatalogCore.CanAutoPlan(match),"Stage4 discovery preserves ambiguous identity review");
                Check(h.Calls==(reused?4:5) && client.DiscoveryRequests==(reused?3:4),"Stage4 discovery request count and sparse fallback");
                Check(match.Reason.Contains("type #0") && match.Reason.Contains("platform year 2010") &&
                    match.Reason.Contains("not an automatic identity approval"),"Stage4 diagnostic evidence retained");
                Check(match.Reason.Contains("discovery evidence reused")==reused,"Stage4 diagnostic provenance");
                Console.WriteLine("STAGE4 DISCOVERY sparse={0} requests={1} elapsed_ms={2} verdict={3}",sparse,client.DiscoveryRequests,sw.ElapsedMilliseconds,match.MatchStatus);
            }
        }
        Console.WriteLine("PASS: Stage4 discovery comparison, two complete/sparse review fixtures.");
    }

    internal static void Run()
    {
        using(var handler=IgdbReadOnly.CreateEndpointHandler())
            Check(!handler.AllowAutoRedirect && !handler.UseCookies,
                "production endpoint handler rejects automatic redirects and ambient cookies");
        var token="{\"access_token\":\"test-token\"}";
        Check(Test(200,200,token,"[]"),"OAuth + IGDB both succeed (empty catalog valid)");
        Check(!Test(400,200,"{}","[]"),"Twitch bad credentials");
        Check(!Test(401,200,"{}","[]"),"Twitch unauthorized");
        Check(!Test(200,403,token,"[]"),"IGDB denied access");
        Check(!Test(200,429,token,"[]"),"IGDB rate limited");
        Check(!Test(503,200,"{}","[]"),"OAuth service unavailable");
        Check(!Test(200,200,token,"<html>bad</html>"),"malformed IGDB response");
        Check(!Test(200,200,"{}","[]",1),"missing OAuth access token");
        Check(IgdbConnectionResult.FromHttp(400,true).Message.Contains("Client ID"),"actionable OAuth message");
        Check(IgdbConnectionResult.FromHttp(429,false).Message.Contains("rate-limiting"),"rate-limit message");
        Check(IgdbConnectionResult.FromHttp(503,false).Message.Contains("temporarily"),"server problem message");
        Check(IgdbConnectionResult.Timeout().Message.Contains("timed out"),"timeout message");
        Check(IgdbConnectionResult.Network().Message.Contains("internet"),"network message");
        var cancel=new CancellationTokenSource();cancel.Cancel();
        var rejected=false;
        using(var client=new IgdbReadOnly("sample","example",Handler(200,200,token,"[]")))
        {
            try { client.TestConnection(cancel.Token); }
            catch(OperationCanceledException) {rejected=true;}
        }
        Check(rejected,"cancelled connection cannot become success");
        ExactDiscoveryKeepsEditionEvidence(token);
        SharedRequestPolicy(token);
        TransportTimeoutIsNotUserCancellation(token);
        BulkExactIdentityLookups(token);
        ExactFieldPage(token);
        StrictRivalCoverage(token);
        TargetedDiscoveryRecovery(token);
        RunStage1();
        RunStage4Discovery(true);
        Console.WriteLine("PASS: "+checks+" offline mocked Twitch/IGDB connection checks; no network access.");
    }
}
