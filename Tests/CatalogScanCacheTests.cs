using System;
using System.IO;
using System.Linq;
using System.Text;
using SmartMetadataMatcher;

internal static class CatalogScanCacheTests
{
    private static int checks;
    private static void Check(bool value,string label)
    {
        checks++;
        if(!value)throw new Exception("FAIL: catalog scan cache: "+label);
    }
    internal static void RunStage1Policy()
    {
        var stamp=new DateTime(2026,11,28,12,0,0,DateTimeKind.Utc);
        var legacy=new CatalogScanRecord {GameId=new Guid("11111111-2222-3333-4444-555555555555"),
            Name="Silver Horizon",Platform="PC (Windows)",LocalReleaseYear=0,
            CatalogId="901",Candidate="Silver Horizon",ScannedUtc="2026-11-28T12:00:00.0000000Z",
            Status="Strong candidate",StrictBinding="J7AXH5W+T5yB/mOzHqQhT925iADsaNjQ8a332qpE5I4="};
        // Fixed fixture independently encoded using the revision-77 policy.
        Check(!legacy.HasFreshProof(stamp),"old resolver policy must not restore strict proof");
        legacy.StrictBinding=legacy.IdentityBinding();
        Check(!legacy.HasFreshProof(stamp) && !legacy.HasCurrentPolicyBinding(),
            "unbound facts cannot restore proof or suppress new discovery");
        var proofInput=new CatalogInput {Id=legacy.GameId,Name=legacy.Name,Platform=legacy.Platform};
        var proofGame=new CatalogGame {Id=901,Name=legacy.Candidate,GameTypeId=0,
            PlatformIds=new System.Collections.Generic.List<long>{6},FirstReleaseYear=2001,
            ReleaseDates=new System.Collections.Generic.List<CatalogRelease>{new CatalogRelease{PlatformId=6,Year=2001}}};
        legacy.ProviderFacts=CatalogSmartResolver.DecisionFacts(proofInput,proofGame);
        legacy.StrictBinding=legacy.IdentityBinding();
        Check(legacy.HasFreshProof(stamp.AddHours(24)),"current policy proof valid at 24-hour boundary");
        Check(!legacy.HasFreshProof(stamp.AddHours(24).AddTicks(1)) && legacy.HasCurrentPolicyBinding(),
            "proof expires beyond 24 hours without invalidating separate negative availability lifetime");
        Check(!legacy.HasFreshProof(stamp.AddTicks(-1)),"future proof is invalid");
        Console.WriteLine("PASS: strict proof policy rollover and 24-hour boundaries");

        // Exercise the session and prepared-review gates with identical evidence.
        var input = new CatalogInput {Id=legacy.GameId,Name=legacy.Name,Platform=legacy.Platform,
            MissingCount=1,MissingMask=1,LocalReleaseYear=0};
        var exact = proofGame;
        exact.Summary="Fixture description";
        var now = DateTime.UtcNow;
        var proof = new FreshStrictEvidence {Snapshot=input,IgdbId=901,CatalogTitle=legacy.Candidate,
            CacheTimestamp=legacy.ScannedUtc,ProviderFacts=legacy.ProviderFacts,VerifiedUtc=now.AddMinutes(10)};
        var session = new WorkspaceReviewState();
        session.RememberStrict(proof);
        var prepared = WorkspaceReviewContract.MissingFields(input,exact,legacy,proof);
        Check(!session.IsFresh(input,"901",legacy.Candidate,legacy.ScannedUtc),
            "future session proof must not authorize readiness");
        Check(!prepared.HasCurrentProof(input),"future proof must not authorize prepared review");
        proof.VerifiedUtc=now.AddHours(-25);
        Check(!session.IsFresh(input,"901",legacy.Candidate,legacy.ScannedUtc) &&
            !prepared.HasCurrentProof(input),"expired session and prepared proof rejected");
        proof.VerifiedUtc=DateTime.SpecifyKind(now.AddHours(-1),DateTimeKind.Unspecified);
        Check(!session.IsFresh(input,"901",legacy.Candidate,legacy.ScannedUtc) &&
            !prepared.HasCurrentProof(input),"non-UTC session and prepared proof rejected");
        proof.VerifiedUtc=now.AddHours(-1);
        Check(session.IsFresh(input,"901",legacy.Candidate,legacy.ScannedUtc) &&
            prepared.HasCurrentProof(input),"valid session and prepared proof retained");
        var changed=new CatalogInput {Id=input.Id,Name=input.Name,Platform=input.Platform,
            MissingCount=1,MissingMask=1,LocalReleaseYear=2001};
        Check(!session.IsFresh(changed,"901",legacy.Candidate,legacy.ScannedUtc) &&
            !prepared.HasCurrentProof(changed),"changed release year invalidates session and prepared proof");
        Check(!session.IsFresh(input,"902",legacy.Candidate,legacy.ScannedUtc) &&
            !session.IsFresh(input,"901",legacy.Candidate,"replaced-suggestion"),
            "changed catalog ID or cache version invalidates session proof");
        Check(legacy.MatchesProviderFacts(input,exact) && prepared.MatchesProviderFacts(input,exact),
            "exact record corroborates discovery facts");
        exact.Summary="New descriptive text";
        exact.CoverImageId="co_new";
        Check(legacy.MatchesProviderFacts(input,exact),"metadata changes do not invalidate dated identity proof");
        exact.ReleaseDates.Clear();
        Check(CatalogSmartResolver.LiveIdentityCompatible(input,exact),"loss of platform date alone passes previous exact gate");
        Check(!legacy.MatchesProviderFacts(input,exact) && !prepared.MatchesProviderFacts(input,exact),
            "lost decision-relevant platform date invalidates reused proof");
        exact.ReleaseDates.Add(new CatalogRelease{PlatformId=6,Year=2001});
        Check(legacy.MatchesProviderFacts(input,exact),"restored identity facts match the bound proof");
        exact.GameTypeId=11;
        Check(!legacy.MatchesProviderFacts(input,exact),"changed release type requires re-resolution");
        exact.GameTypeId=0;
        exact.VersionParentId=123;
        Check(!legacy.MatchesProviderFacts(input,exact),"changed edition lineage requires re-resolution");
        exact.VersionParentId=null;
        exact.Aliases=new System.Collections.Generic.List<string>{"Silver Horizon Alias","Another alias"};
        Check(!legacy.MatchesProviderFacts(input,exact),"alias evidence change requires re-resolution");
        var orderIndependent=CatalogSmartResolver.DecisionFacts(input,exact);
        exact.Aliases.Reverse();
        Check(orderIndependent==CatalogSmartResolver.DecisionFacts(input,exact),"provider list order does not invalidate proof");
        var tampered=legacy.DetachedCopy();
        tampered.ProviderFacts=orderIndependent;
        Check(!tampered.HasCurrentPolicyBinding() && !tampered.HasFreshProof(stamp),"changing saved facts cannot renew the binding");
        var revoked=WorkspaceRefreshPolicy.InvalidateMachineProof(input,legacy);
        Check(revoked.IdentityConflict==null && revoked.ProviderFacts==null && !revoked.HasFreshProof(stamp),
            "evidence renewal is not a durable identity contradiction");
        Console.WriteLine("PASS: session, prepared-review and provider-fact proof safety checks");
    }
    internal static void RunStage2Availability()
    {
        var now=DateTime.UtcNow;
        var folder=Path.Combine(Path.GetTempPath(),"SMM-availability-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var input=new CatalogInput {Id=Guid.NewGuid(),Name="Fixture",Platform="PC (Windows)",
                MissingMask=1,MissingCount=1,LocalReleaseYear=0};
            var exact=new CatalogGame {Id=901,Name="Fixture"};
            var entry=WorkspaceIdentityRules.ManualRecord(input,exact,now);
            Check(!entry.HasRecentNoAdditions(input,now),"legacy record does not suppress fields");
            entry.StrictBinding=entry.IdentityBinding();
            var comparison=WorkspaceLiveComparison.Build(input,exact,901,"Fixture");
            var cache=new CatalogScanCache(folder);cache.Load();
            cache.SaveBatch(new[]{entry},now);
            var checkedEntry=entry.WithNoAdditions(input,comparison,now);
            Check(checkedEntry.ScannedUtc==entry.ScannedUtc && checkedEntry.StrictBinding==entry.StrictBinding,
                "field availability never renews identity proof");
            cache.AppendCheckpoint(new[]{checkedEntry},now);
            var reopened=new CatalogScanCache(folder);reopened.Load();
            CatalogScanRecord found;
            Check(reopened.TryGet(input,now,out found) && found.HasRecentNoAdditions(input,now),
                "completed no-additions result survives restart without compaction");
            Check(found.HasRecentNoAdditions(input,now.AddDays(7)),"retry window boundary");
            Check(!found.HasRecentNoAdditions(input,now.AddDays(7).AddTicks(1)),"availability expires");
            Check(!found.HasRecentNoAdditions(input,now.AddTicks(-1)),"future field timestamp rejected");
            var changed=new CatalogInput {Id=input.Id,Name=input.Name,Platform=input.Platform,
                MissingMask=3,MissingCount=2,LocalReleaseYear=0};
            Check(!found.HasRecentNoAdditions(changed,now),"changed missing fields rechecked");
            changed.MissingMask=1;changed.MissingCount=1;changed.LocalReleaseYear=2000;
            Check(!found.HasRecentNoAdditions(changed,now),"changed release year rechecked");
            changed.LocalReleaseYear=0;changed.Name="Different title";
            Check(!found.HasRecentNoAdditions(changed,now),"changed title rechecked");
            changed.Name=input.Name;changed.Platform="Nintendo Switch";
            Check(!found.HasRecentNoAdditions(changed,now),"changed platform rechecked");
            exact.Summary="Available description";
            bool rejected=false;
            try {entry.WithNoAdditions(input,WorkspaceLiveComparison.Build(input,exact,901,"Fixture"),now);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected,"available field cannot be recorded as unavailable");
            cache.SaveBatch(new[]{WorkspaceIdentityRules.ManualRecord(input,exact,now)},now);
            reopened.Load();
            Check(reopened.TryGet(input,now,out found) && !found.HasRecentNoAdditions(input,now),
                "replacement lookup clears unavailable-field evidence");
            Console.WriteLine("PASS: Stage 2 exact availability persistence and invalidation checks");
        }
        finally {Directory.Delete(folder,true);}
    }
    internal static void RunStage2AvailabilityPublication()
    {
        var now = DateTime.UtcNow;
        var folder = Path.Combine(Path.GetTempPath(), "SMM-exact-availability-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var input = new CatalogInput {Id=Guid.NewGuid(),Name="Fixture",Platform="PC (Windows)",
                MissingMask=1,MissingCount=1,LocalReleaseYear=0};
            var exact = new CatalogGame {Id=901,Name="Fixture"};
            var entry = WorkspaceIdentityRules.ManualRecord(input,exact,now);
            entry.StrictBinding=entry.IdentityBinding();
            var cache=new CatalogScanCache(folder);cache.Load();cache.SaveBatch(new[]{entry},now);
            var zero=WorkspaceLiveComparison.Build(input,exact,901,"Fixture");
            var token=System.Threading.CancellationToken.None;
            Check(cache.SaveExactAvailability(input,entry,zero,now,token),"zero result published");
            var reopened=new CatalogScanCache(folder);reopened.Load();
            CatalogScanRecord saved;
            Check(reopened.TryGet(input,now,out saved) && saved.HasRecentNoAdditions(input,now),
                "shared publication survives restart");
            Check(saved.ScannedUtc==entry.ScannedUtc && saved.StrictBinding==entry.StrictBinding &&
                saved.Status==entry.Status && saved.Queries==entry.Queries,"publication preserves identity evidence");
            var decision=WorkspaceTaskClassifier.Classify(new WorkspaceTaskInput {
                Lookup=WorkspaceLookupState.Saved, Identity=WorkspaceIdentityState.UserConfirmed,
                Fields=saved.HasRecentNoAdditions(input,now)?WorkspaceFieldsState.VerifiedNoChanges:WorkspaceFieldsState.Potential,
                Write=WorkspaceWriteState.Applied,HasSupportedMetadataGaps=true});
            Check(decision.Group==WorkspaceTaskGroup.NoNewInformation && !decision.RequiresLivePreflight,
                "reloaded partial import with no additions is not actionable");
            exact.Summary="Now available";
            var positive=WorkspaceLiveComparison.Build(input,exact,901,"Fixture");
            bool rejected=false;
            try {cache.SaveExactAvailability(input,entry,positive,now,token);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected,"stale comparison cannot replace newer availability");
            using(var cancel=new System.Threading.CancellationTokenSource())
            {
                cancel.Cancel();rejected=false;
                try {reopened.SaveExactAvailability(input,saved,positive,now,cancel.Token);}
                catch(OperationCanceledException){rejected=true;}
                Check(rejected,"canceled comparison cannot publish");
            }
            reopened.Load();
            Check(reopened.TryGet(input,now,out saved) && saved.HasRecentNoAdditions(input,now),
                "cancellation retains prior complete result");
            Check(reopened.SaveExactAvailability(input,saved,positive,now,token),"positive result clears prior suppression");
            cache.Load();
            Check(cache.TryGet(input,now,out saved) && !saved.HasRecentNoAdditions(input,now),
                "cleared suppression persists across restart");
            Check(!cache.SaveExactAvailability(input,saved,positive,now,token),"positive repeat avoids redundant cache write");
            var changed=new CatalogInput {Id=input.Id,Name=input.Name,Platform=input.Platform,
                MissingMask=3,MissingCount=2,LocalReleaseYear=0};
            rejected=false;
            try {cache.SaveExactAvailability(changed,saved,zero,now,token);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected,"changed local snapshot cannot publish stale field result");
            var replacement=WorkspaceIdentityRules.ManualRecord(input,new CatalogGame {Id=902,Name="Rival"},now);
            cache.SaveBatch(new[]{replacement},now);rejected=false;
            try {reopened.SaveExactAvailability(input,saved,zero,now,token);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected,"changed identity cannot be overwritten by availability");
            reopened.Load();
            Check(reopened.TryGet(input,now,out saved) && saved.CatalogId=="902","new manual choice preserved");
            Console.WriteLine("PASS: 13 shared availability publication, reload, invalidation and cancellation checks.");
        }
        finally {Directory.Delete(folder,true);}
    }
    internal static void RunDurableConfirmationRecovery()
    {
        var folder=Path.Combine(Path.GetTempPath(),"SMM-recover-choice-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var now=DateTime.UtcNow;
            var token=System.Threading.CancellationToken.None;
            var input=new CatalogInput {Id=Guid.NewGuid(),Name="Aster Quest",Platform="Nintendo SNES",
                LocalReleaseYear=1995,MissingCount=1,MissingMask=1};
            var store=new CatalogConfirmedIdentities(folder);
            store.Load();store.Confirm(input.Id,input.Name,input.Platform,701,"Aster Quest",now.AddDays(-40));
            var choice=store.Get(input.Id);
            var file=Path.Combine(folder,"confirmed-igdb-identities-v1.json");
            var original=File.ReadAllBytes(file);
            var cache=new CatalogScanCache(folder);cache.Load();
            CatalogScanRecord saved;
            Check(!cache.TryGetStored(input.Id,out saved),"recovery fixture starts without cache");
            Check(WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,null,false,now),"detached legacy confirmation recoverable");
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,null,true,now),"draft blocks recovery");
            var exact=new CatalogGame {Id=701,Name="Aster Quest",Summary="Independently expected text",
                PlatformIds=new System.Collections.Generic.List<long>{19}};
            Check(cache.RecoverConfirmedIdentity(input,null,choice,null,now,token)==null && !cache.TryGetStored(input.Id,out saved),
                "incomplete provider response cannot rebuild cache");
            var returned=cache.RecoverConfirmedIdentity(input,null,choice,exact,now,token);
            Check(returned!=null && returned.CatalogId=="701" && returned.Candidate=="Aster Quest" &&
                returned.IdentityConflict==null && returned.StrictBinding==null && returned.ProviderFacts==null &&
                returned.NoAdditionsMask==null && returned.Queries=="Confirmed exact IGDB ID","same ID recovered without machine proof");
            cache=new CatalogScanCache(folder);cache.Load();
            Check(cache.TryGet(input,now,out saved) && saved.CatalogId=="701" && saved.Summary==exact.Summary,
                "recovered lookup survives restart");
            var comparison=WorkspaceLiveComparison.Build(input,exact,701,"Aster Quest");
            Check(comparison.PossibleAdditions==1,"recovered identity reaches positive exact comparison");
            Check(WorkspaceReviewContract.MissingFields(input,exact,saved,null)!=null,"recovered cache supports normal preparation");
            Check(original.SequenceEqual(File.ReadAllBytes(file)),"recovery never rewrites explicit decision");
            var changed=new CatalogInput {Id=input.Id,Name=input.Name,Platform=input.Platform,LocalReleaseYear=1995,
                MissingCount=2,MissingMask=3};
            Check(!cache.TryGet(changed,now,out returned) && WorkspaceRefreshPolicy.CanRecoverConfirmation(changed,choice,saved,false,now),
                "field-only change recoverable");
            returned=cache.RecoverConfirmedIdentity(changed,saved,choice,exact,now,token);
            Check(returned.MissingMask==3 && returned.CatalogId=="701","field mask refreshed for same ID");
            changed.LocalReleaseYear=1996;
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(changed,choice,returned,false,now),"unexplained year change remains protected");
            changed.LocalReleaseYear=1995;changed.Name="Aster Quest II";
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(changed,choice,returned,false,now),"edition change remains protected");
            changed.Name=input.Name;changed.Platform="Nintendo Game Boy";
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(changed,choice,returned,false,now),"local platform change remains protected");
            changed.Platform=input.Platform;
            exact.PlatformIds=new System.Collections.Generic.List<long>{4};
            var blocked=cache.RecoverConfirmedIdentity(changed,returned,choice,exact,now,token);
            Check(blocked.IdentityConflict!=null && blocked.StrictBinding==null && blocked.NoAdditionsMask==null,
                "wrong provider platform persists contradiction without proof");
            cache=new CatalogScanCache(folder);cache.Load();cache.TryGetStored(input.Id,out saved);
            Check(saved.IdentityConflict!=null && WorkspaceRefreshPolicy.CanRecoverConfirmation(changed,choice,saved,false,now),
                "prior conflict can be rechecked, not silently cleared");
            exact.PlatformIds=new System.Collections.Generic.List<long>{19};
            returned=cache.RecoverConfirmedIdentity(changed,saved,choice,exact,now,token);
            Check(returned.IdentityConflict==null && returned.CatalogId=="701","corrected same-ID provider evidence resolves conflict");
            using(var cancel=new System.Threading.CancellationTokenSource())
            {
                cancel.Cancel();bool denied=false;
                try {cache.RecoverConfirmedIdentity(changed,returned,choice,exact,now,cancel.Token);}
                catch(OperationCanceledException){denied=true;}
                Check(denied,"canceled renewal rejected");
            }
            var other=WorkspaceIdentityRules.ManualRecord(changed,new CatalogGame {Id=702,Name="Other edition"},now);
            cache.SaveBatch(new[]{other},now);
            Check(!WorkspaceRefreshPolicy.CanRecoverConfirmation(changed,choice,other,false,now),"different staged ID blocks recovery");
            bool rejected=false;
            try {cache.RecoverConfirmedIdentity(changed,returned,choice,exact,now,token);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected && cache.TryGetStored(input.Id,out saved) && saved.CatalogId=="702","stale renewal cannot erase pending choice");
            cache.SaveBatch(new[]{returned},now);
            store.Forget(input.Id);
            rejected=false;
            try {cache.RecoverConfirmedIdentity(changed,returned,choice,exact,now,token);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected,"forgotten decision cannot be resurrected");
            Check(cache.TryGetStored(input.Id,out saved) && saved.CatalogId=="701","failed renewal preserves observed cache");
            Console.WriteLine("PASS: durable confirmed identity recovery, conflict, cancellation and stale decision checks.");
        }
        finally {Directory.Delete(folder,true);}
    }

    internal static void Run()
    {
        RunDurableConfirmationRecovery();
        RunStage2AvailabilityPublication();
        RunStage2Availability();
        RunStage1Policy();
        var folder=Path.Combine(Path.GetTempPath(),"SMM-cache-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var cache=new CatalogScanCache(folder);
            cache.Load();
            var now=DateTime.UtcNow;
            var input=new CatalogInput{Id=Guid.NewGuid(),Name="05 Super Mario Adv",
                Platform="Nintendo Game Boy Advance",MissingCount=3};
            CatalogScanRecord found;
            Check(!cache.TryGet(input,now,out found),"empty cache miss");
            var entry=new CatalogScanRecord {GameId=input.Id,Name=input.Name,Platform=input.Platform,
                MissingCount=3,ScannedUtc=now.ToString("o",System.Globalization.CultureInfo.InvariantCulture),Candidate="Super Mario Advance",
                Status="Strong candidate",CatalogId="81197",Score="1.000",
                Evidence="correct platform",Summary="アドバンス title test",
                CoverId="co123",ScreenshotId="sc123",AvailableMetadata="cover icon",
                Queries="Super Mario Advance",FoundCount="8",ReleaseYear="2001"};
            cache.SaveBatch(new[]{entry},now);
            var reload=new CatalogScanCache(folder);reload.Load();
            Check(reload.TryGet(input,now,out found),"valid entry restored");
            Check(found.CatalogId=="81197" && found.Summary==entry.Summary,"Unicode round trip");
            Check(!reload.TryGet(new CatalogInput{Id=input.Id,Name="Super Mario Advance",
                Platform=input.Platform,MissingCount=3},now,out found),"rename invalidates");
            Check(!reload.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform="Nintendo Game Boy",MissingCount=3},now,out found),"platform invalidates");
            Check(!reload.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform=input.Platform,MissingCount=2},now,out found),"missing-field change invalidates");
            Check(reload.TryGet(input,now.AddDays(8),out found),"unchanged eight-day cache reused");
            Check(reload.TryGet(input,now.AddYears(2),out found),"unchanged long-term cache reused");
            Check(!reload.TryGet(input,now.AddMinutes(-10),out found),"future cache invalidates");

            // 0.5.18: adding new games after many days must not discard the
            // unchanged older results; only newly discovered games need lookup.
            var strictRecord = entry.ForFields(input);
            strictRecord.LocalReleaseYear=0;
            strictRecord.MissingMask=7;
            strictRecord.ProviderFacts=CatalogSmartResolver.DecisionFacts(input,new CatalogGame {
                Id=81197,Name=entry.Candidate,GameTypeId=0,PlatformIds=new System.Collections.Generic.List<long>{24},FirstReleaseYear=2001});
            strictRecord.StrictBinding=strictRecord.IdentityBinding();
            Check(!entry.HasFreshProof(now),"a legacy strong label cannot restore proof");
            Check(strictRecord.HasFreshProof(now) && !strictRecord.HasFreshProof(now.AddDays(2)),
                "versioned rival proof expires after one day");
            var proofCache=new CatalogScanCache(Path.Combine(folder,"proof"));
            proofCache.SaveBatch(new[]{strictRecord},now);
            var reopened=new CatalogScanCache(Path.Combine(folder,"proof")); reopened.Load();
            var changedFields=new CatalogInput {Id=input.Id,Name=input.Name,Platform=input.Platform,MissingMask=1,MissingCount=1};
            Check(reopened.TryGet(changedFields,now,out found) && found.MissingMask==1 &&
                found.RestoreProof(changedFields,81197)!=null,"persisted evidence survives reopening and field replanning");
            var checkedProof=found.RestoreProof(changedFields,81197);
            checkedProof.CacheTimestamp="obsolete";
            Check(reopened.SaveVerified(new[]{checkedProof},id=>changedFields)==0,"obsolete worker result cannot replace a newer scan");
            checkedProof.CacheTimestamp=found.ScannedUtc;
            Check(reopened.SaveVerified(new[]{checkedProof},id=>null)==0,"removed games keep no new proof");
            Check(reopened.SaveVerified(new[]{checkedProof},id=>changedFields)==1,"completed verification can be saved independently");
            strictRecord.CatalogId="81198";
            Check(!strictRecord.HasFreshProof(now),"different catalog identity invalidates the proof");
            var later=now.AddDays(90);
            var newInput=new CatalogInput{Id=Guid.NewGuid(),Name="New PSP ROM",
                Platform="Sony PlayStation Portable",MissingCount=2};
            reload.SaveBatch(new[]{new CatalogScanRecord{GameId=newInput.Id,Name=newInput.Name,
                Platform=newInput.Platform,MissingCount=2,
                ScannedUtc=later.ToString("o",System.Globalization.CultureInfo.InvariantCulture),
                Status="Unmatched",Candidate="(none)"}},later);
            var persisted=new CatalogScanCache(folder);persisted.Load();
            Check(persisted.TryGet(input,later,out found),"older unchanged record survives newer scan");
            Check(persisted.TryGet(newInput,later,out found),"new game cached alongside existing games");
            Check(!persisted.TryGet(new CatalogInput{Id=input.Id,Name="Renamed Game",
                Platform=input.Platform,MissingCount=3},later,out found),
                "old record still invalidates when title changes");
            Check(!persisted.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform="Different Platform",MissingCount=3},later,out found),
                "old record still invalidates when platform changes");
            Check(!persisted.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform=input.Platform,MissingCount=42},later,out found),
                "old record still invalidates when missing-field count changes");

            var datedInput=new CatalogInput{Id=Guid.NewGuid(),Name="Dated Game",
                Platform="Sony PlayStation Portable",MissingCount=3,LocalReleaseYear=2004};
            reload.SaveBatch(new[]{new CatalogScanRecord{GameId=datedInput.Id,
                Name=datedInput.Name,Platform=datedInput.Platform,MissingCount=3,
                LocalReleaseYear=2004,ScannedUtc=now.ToString("o",
                    System.Globalization.CultureInfo.InvariantCulture),
                Status="Review",Candidate="Dated Game"}},now);
            var datedSaved=new CatalogScanCache(folder);datedSaved.Load();
            Check(datedSaved.TryGet(datedInput,now.AddDays(30),out found),
                "unchanged dated game remains cached");
            Check(!datedSaved.TryGet(new CatalogInput{Id=datedInput.Id,
                Name=datedInput.Name,Platform=datedInput.Platform,MissingCount=3,
                LocalReleaseYear=2005},now.AddDays(30),out found),
                "changed local release year invalidates candidate");
            Check(!datedSaved.TryGet(new CatalogInput{Id=datedInput.Id,
                Name=datedInput.Name,Platform=datedInput.Platform,MissingCount=3,
                LocalReleaseYear=0},now.AddDays(30),out found),
                "removed local release year invalidates candidate");
            Check(!datedSaved.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform=input.Platform,MissingCount=3,LocalReleaseYear=2004},
                now.AddDays(30),out found),
                "legacy entry with unknown year requires refresh for a dated game");

            // v0.5.6: simulate a large scan with a process restart between
            // checkpoints. A new cache instance sees only fully saved chunks.
            var progressFolder=Path.Combine(folder,"progress");
            Directory.CreateDirectory(progressFolder);
            var progressCache=new CatalogScanCache(progressFolder);
            progressCache.Load();
            var checkpoint=new CatalogScanCheckpoint(progressCache);
            Check(CatalogScanCheckpoint.DefaultInterval==10,"bounded default checkpoint interval");
            var progressInputs=new System.Collections.Generic.List<CatalogInput>();
            for(int i=0;i<25;i++)
            {
                var item=new CatalogInput {Id=Guid.NewGuid(),Name="Scanned Game "+i,
                    Platform="Nintendo Game Boy Advance",MissingCount=1};
                progressInputs.Add(item);
                checkpoint.Add(new CatalogScanRecord {GameId=item.Id,Name=item.Name,
                    Platform=item.Platform,MissingCount=item.MissingCount,
                    ScannedUtc=now.ToString("o",System.Globalization.CultureInfo.InvariantCulture),
                    Status="Review",Candidate="Candidate "+i},now);
                if(i==8)
                {
                    Check(!File.Exists(Path.Combine(progressFolder,"catalog-scans-v1.json")),
                        "under ten results remain in memory until checkpoint");
                }
                if(i==9 || i==19)
                {
                    Check(!File.Exists(Path.Combine(progressFolder,"catalog-scans-v1.json")),
                        "intermediate durability does not rewrite a full v1 snapshot");
                    var restarted=new CatalogScanCache(progressFolder);restarted.Load();
                    CatalogScanRecord saved;
                    Check(restarted.TryGet(progressInputs[i],now,out saved),
                        "last result in completed checkpoint survives restart");
                    Check(checkpoint.SavedCount==i+1 && checkpoint.PendingCount==0,
                        "completed checkpoint clears only persisted buffer");
                }
            }
            Check(checkpoint.SavedCount==20 && checkpoint.PendingCount==5,
                "unsaved short tail retained for cancellation");
            var beforeFlush=new CatalogScanCache(progressFolder);beforeFlush.Load();
            CatalogScanRecord progressFound;
            Check(!beforeFlush.TryGet(progressInputs[24],now,out progressFound),
                "abrupt exit can lose only uncheckpointed short tail");
            checkpoint.Flush(now); // Mimics normal completion / cancellation.
            var snapshot = Path.Combine(progressFolder, "catalog-scans-v1.json");
            Check(File.Exists(snapshot) && !Directory.Exists(Path.Combine(progressFolder, "scan-chunks")),
                "normal completion publishes v1 and retires recovery chunks");
            var afterFlush=new CatalogScanCache(progressFolder);afterFlush.Load();
            Check(afterFlush.TryGet(progressInputs[24],now,out progressFound),
                "cancellation/completion flush persists short tail");
            Check(checkpoint.SavedCount==25 && checkpoint.PendingCount==0,
                "final flush reports all persisted records");
            checkpoint.Flush(now);
            Check(checkpoint.SavedCount==25,"empty flush is idempotent");
            // Rejected malformed checkpoint cannot replace a prior valid snapshot.
            var invalidCheckpoint=new CatalogScanCheckpoint(afterFlush,1);
            bool failedCheckpoint=false;
            try {invalidCheckpoint.Add(new CatalogScanRecord(),now);}
            catch(InvalidDataException){failedCheckpoint=true;}
            Check(failedCheckpoint && invalidCheckpoint.PendingCount==1,
                "invalid checkpoint fails without dropping unsaved entries");
            var afterFailure=new CatalogScanCache(progressFolder);afterFailure.Load();
            Check(afterFailure.TryGet(progressInputs[24],now,out progressFound),
                "previously persisted results survive failed checkpoint");
            bool invalidInterval=false;
            try {new CatalogScanCheckpoint(afterFailure,0);}
            catch(ArgumentOutOfRangeException){invalidInterval=true;}
            Check(invalidInterval,"zero-length checkpoint prohibited");

            var committed = File.ReadAllBytes(snapshot);
            var refreshed = new CatalogScanRecord {GameId=progressInputs[0].Id, Name=progressInputs[0].Name,
                Platform=progressInputs[0].Platform, MissingCount=1, ScannedUtc=now.ToString("o"),
                Status="Review", Candidate="A refreshed candidate"};
            var interrupted = new CatalogScanCheckpoint(afterFailure, 1);
            interrupted.Add(refreshed, now);
            var checkpointFolder = Path.Combine(progressFolder, "scan-chunks");
            var segment = Directory.GetFiles(checkpointFolder, "*.json").Single();
            var bytes = File.ReadAllBytes(segment);
            Check(bytes.Length * 10 < committed.Length && committed.SequenceEqual(File.ReadAllBytes(snapshot)),
                "checkpoint writes only the changed record and leaves the base unchanged");
            // Unknown temporary files cannot become durable records.
            var abandoned = Path.Combine(checkpointFolder, "abandoned.tmp");
            File.WriteAllText(abandoned, "interrupted write");
            var recovered = new CatalogScanCache(progressFolder);
            recovered.Load();
            Check(recovered.TryGet(progressInputs[0], now, out progressFound) && progressFound.Candidate==refreshed.Candidate,
                "restart replays the committed chunk and ignores an unpublished temp");
            File.WriteAllText(segment, "{invalid committed chunk");
            bool corruptChunk = false;
            try { recovered.Load(); }
            catch (InvalidDataException) { corruptChunk = true; }
            Check(corruptChunk && committed.SequenceEqual(File.ReadAllBytes(snapshot)),
                "invalid committed chunks fail closed without replacing the base");
            File.WriteAllBytes(segment, bytes);
            File.Delete(abandoned);
            using (File.Open(snapshot, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool couldNotCompact = false;
                try { interrupted.Flush(now); }
                catch (IOException) { couldNotCompact = true; }
                Check(couldNotCompact && File.Exists(segment),
                    "an unsuccessful compact keeps the durable chunk for restart");
            }
            interrupted.Flush(now);
            refreshed.Candidate = "Later manual choice";
            afterFailure.SaveBatch(new[] {refreshed}, now);
            Directory.CreateDirectory(checkpointFolder);
            File.WriteAllBytes(segment, bytes);
            var compacted = new CatalogScanCache(progressFolder);
            compacted.Load();
            Check(compacted.TryGet(progressInputs[0], now, out progressFound) && progressFound.Candidate==refreshed.Candidate,
                "a retired lineage cannot invalidate a newer snapshot");
            var combinedArchive = compacted.ArchiveAndClear(now);
            Check(File.Exists(combinedArchive) && !Directory.Exists(checkpointFolder) &&
                !compacted.TryGet(progressInputs[0], now, out progressFound),
                "explicit rescan archives the snapshot and detaches earlier chunks");

            // Old v1 snapshots have no field mask, and remain read-only reusable
            // when the three original primary fields agree.
            var expanded=new CatalogInput{Id=input.Id,Name=input.Name,Platform=input.Platform,
                MissingMask=CatalogEnrichmentNeeds.AllMask,MissingCount=9};
            Check(reload.TryGet(expanded,now,out found),"legacy candidate survives secondary-field expansion");
            Check(!reload.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform=input.Platform,MissingMask=8,MissingCount=1},now,out found),
                "legacy candidate invalidated on primary change");
            var updated=new CatalogScanRecord{GameId=entry.GameId,Name=entry.Name,Platform=entry.Platform,
                MissingMask=CatalogEnrichmentNeeds.AllMask,MissingCount=9,
                ScannedUtc=entry.ScannedUtc,Status=entry.Status,Candidate=entry.Candidate};
            reload.SaveBatch(new[]{updated},now);
            var latest=new CatalogScanCache(folder);latest.Load();
            Check(latest.TryGet(expanded,now,out found),"new missing-field mask roundtrip");
            Check(!latest.TryGet(new CatalogInput{Id=input.Id,Name=input.Name,
                Platform=input.Platform,MissingMask=CatalogEnrichmentNeeds.AllMask^8,
                MissingCount=8},now,out found),"icon-only missingness change invalidates new cache");
            // Continue older assertions against legacy snapshot below, not the updated one.
            var archive=reload.ArchiveAndClear(now);
            Check(File.Exists(archive),"fresh scan archives old data");
            Check(!reload.TryGet(input,now,out found),"fresh scan invalidates memory");
            // No partial overwrite when malformed entries are submitted.
            bool rejected=false;
            try {reload.SaveBatch(new[]{new CatalogScanRecord()},now);}
            catch(InvalidDataException){rejected=true;}
            Check(rejected,"invalid data rejected");
            var corrupt=Path.Combine(folder,"catalog-scans-v1.json");
            File.WriteAllText(corrupt,"{not valid JSON",Encoding.UTF8);
            var original=File.ReadAllBytes(corrupt);
            rejected=false;
            try {new CatalogScanCache(folder).Load();}
            catch(Exception){rejected=true;}
            Check(rejected && original.SequenceEqual(File.ReadAllBytes(corrupt)),"corruption preserved");
            Check(!String.Join(" ",Directory.GetFiles(folder)).Contains("secret"),"no credential artifacts");
        }
        finally {Directory.Delete(folder,true);}
        Console.WriteLine("PASS: "+checks+" read-only scan resume/cache safety checks.");
    }
}
