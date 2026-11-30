using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using SmartMetadataMatcher;

// Diagnostic only: actual production cache and journal methods, no Playnite API,
// provider calls, UI dispatcher, or real library. Seeding is outside the timer.
internal static class Stage4PersistenceTests
{
    private const int CacheRows=1371, Batch=24;
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    private static Guid Id(int number, int group)
    { return new Guid(number,(short)group,0,new byte[8]); }
    private static void Require(bool ok,string message)
    { if(!ok) throw new InvalidOperationException("FIXTURE FAIL: "+message); }
    private static double Time(Action action)
    { var w=Stopwatch.StartNew(); action(); return w.Elapsed.TotalMilliseconds; }
    private static string Ms(double value) { return value.ToString("F2",Inv); }
    private static string Encode(EnrichmentEntry e)
    {
        using(var stream=new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(EnrichmentEntry)).WriteObject(stream,e);
            return Convert.ToBase64String(stream.ToArray());
        }
    }
    private static string MediaId(int number) { return "synthetic-cover-"+number; }
    private static EnrichmentEntry Entry(int number,Guid game,bool artwork,DateTime now)
    {
        return new EnrichmentEntry {OperationId=Id(number,2),GameId=game,IgdbId=10000+number,
            BeforeName="Synthetic game "+number,AfterName="Synthetic game "+number,
            BeforeDescription="",AfterDescription=new string('d',320),ChangedDescription=true,
            BeforeCover="",AfterCover=artwork?MediaId(number):"",ChangedCover=artwork,
            PreparedUtc=now};
    }
    private static void SeedHistory(string dir,int history,DateTime now)
    {
        var fields=new StringBuilder(); var media=new StringBuilder();
        for(int i=1;i<=history;i++)
        {
            var e=Entry(i,Id(i,1),i%3!=0,now.AddDays(-1));
            string op=e.OperationId.ToString("N");
            fields.Append("P|").Append(Encode(e)).Append('\n');
            fields.Append("C|").Append(op).Append('|').Append(now.Ticks).Append('\n');
            if(i%5==0) fields.Append("U|").Append(op).Append('|').Append(now.Ticks).Append('\n');
            media.Append("B|").Append(op).Append('|').Append(e.GameId.ToString("N")).Append('\n');
            if(e.ChangedCover) media.Append("M|").Append(op).Append("|cover|")
                .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(e.AfterCover))).Append('\n');
            media.Append("H|").Append(op).Append('\n');
        }
        File.WriteAllText(Path.Combine(dir,"enrichment-journal-v2.log"),fields.ToString(),new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir,"media-staging-v1.log"),media.ToString(),new UTF8Encoding(false));
    }
    private static CatalogInput Input(int i)
    {
        int mask=i%4==0 || i%4==1 ? 1 : 3;
        return new CatalogInput {Id=Id(i,3),Name="Synthetic game "+i,Platform="PC (Windows)",
            MissingMask=mask,MissingCount=CatalogEnrichmentNeeds.Count(mask),LocalReleaseYear=0};
    }
    private static CatalogGame Exact(int i)
    {
        return new CatalogGame {Id=20000+i,Name="Synthetic game "+i,
            PlatformIds=new List<long>{6},GameTypeId=0,
            Summary=i%4==0?null:new string('d',320),CoverImageId=i%4>=2?"syntheticcover":null};
    }
    private static void CheckRecovery(EnrichmentJournal journal,int expected)
    {
        var stages=journal.MediaStaging.AllStages(); var entries=journal.AllEntries();
        var report=CatalogRecoveryConsistency.Inspect(stages,entries);
        Require(report.AllowsWrites && report.JournalOperations==expected && report.MediaStages==expected,
            "recovery reconciliation: expected "+expected+" operations; "+String.Join("; ",report.Problems.Take(2)));
    }
    private static EnrichmentJournal OperationJournal(string dir)
    {
        return new EnrichmentJournal(dir,true);
    }
    private static CatalogScanCache OperationCache(string dir)
    {
        return new CatalogScanCache(dir,true);
    }
    private static void RunCase(int history,int trial)
    {
        var dir=Path.Combine(Path.GetTempPath(),"SMM-stage4-fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var now=DateTime.UtcNow;
            SeedHistory(dir,history,now);
            var seed=new CatalogScanCache(dir); seed.Load();
            var rows=new List<CatalogScanRecord>();
            for(int i=1;i<=CacheRows;i++)
            {
                var record=WorkspaceIdentityRules.ManualRecord(Input(i),Exact(i),now);
                record.Status="Strong candidate"; record.ProviderFacts=CatalogSmartResolver.DecisionFacts(Input(i),Exact(i));
                record.StrictBinding=record.IdentityBinding(); rows.Add(record);
            }
            seed.SaveBatch(rows,now);
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            var total=Stopwatch.StartNew();
            var cache=new CatalogScanCache(dir);
            double initialCache=Time(()=>cache.Load());
            var journal=OperationJournal(dir);
            double initialRecovery=Time(()=>CheckRecovery(journal,history));
#if STAGE4_CACHE
            var commitReader=OperationCache(dir);
#endif
            double fields=0,commitCache=0,recovery=0,media=0,metadata=0;
            int writes=0,unchanged=0,artwork=0;
            for(int i=1;i<=Batch;i++)
            {
                var input=Input(i); var exact=Exact(i); CatalogScanRecord saved=null;
                WorkspaceLiveComparisonResult compared=null;
                fields+=Time(()=>{
                    Require(cache.TryGet(input,now,out saved) && saved.HasFreshProof(now),"saved identity");
                    Require(WorkspaceIdentityRules.MatchesExact(input,exact.Id,exact.Name,exact),"exact identity");
                    compared=WorkspaceLiveComparison.Build(input,exact,exact.Id,exact.Name);
                    bool published=cache.SaveExactAvailability(input,saved,compared,now,CancellationToken.None);
                    Require(published==(i%4==0),"expected availability publication");
                });
                Require(compared.PossibleAdditions==(i%4==0?0:i%4==1?1:2),"expected missing additions");
                if(compared.PossibleAdditions==0) { unchanged++; continue; }
                commitCache+=Time(()=>{
#if STAGE4_CACHE
                    var reopened=commitReader;
#else
                    var reopened=new CatalogScanCache(dir);
#endif
                    reopened.Load(); CatalogScanRecord current;
                    Require(reopened.TryGet(input,now,out current) && current.HasFreshProof(now),"commit cache reload");
                });
                recovery+=Time(()=>CheckRecovery(journal,history+writes));
                bool withCover=i%4>=2;
                var e=Entry(history+i,input.Id,withCover,now); e.IgdbId=exact.Id;
                e.BeforeName=input.Name; e.AfterName=input.Name;
                media+=Time(()=>{
                    journal.MediaStaging.Begin(e.OperationId,e.GameId);
                    if(withCover) journal.MediaStaging.Track(e.OperationId,"cover",e.AfterCover);
                });
                metadata+=Time(()=>journal.Prepare(e));
                media+=Time(()=>journal.MediaStaging.HandOff(e.OperationId));
                // No Playnite database update here. Only the real durable C marker.
                metadata+=Time(()=>journal.Commit(e.OperationId));
                writes++; if(withCover) artwork++;
            }
            double compact=Time(()=>cache.CompactPending(now));
            double finalReload=Time(()=>{
                var reopened=new CatalogScanCache(dir); reopened.Load();
                var finalJournal=new EnrichmentJournal(dir); CheckRecovery(finalJournal,history+18);
                var entries=finalJournal.AllEntries();
                for(int i=1;i<=Batch;i++)
                {
                    var input=Input(i); CatalogScanRecord current;
                    Require(reopened.TryGet(input,now,out current),"final saved row");
                    Require(current.HasRecentNoAdditions(input,now)==(i%4==0),"final availability");
                    var added=entries.SingleOrDefault(e=>e.OperationId==Id(history+i,2));
                    if(i%4==0) Require(added==null,"unexpected write for no additions");
                    else Require(added!=null && added.Committed && !added.Undone && added.GameId==input.Id &&
                        added.IgdbId==Exact(i).Id && added.ChangedDescription && added.ChangedCover==(i%4>=2),"durable result");
                }
            });
            total.Stop();
            g0=GC.CollectionCount(0)-g0;g1=GC.CollectionCount(1)-g1;g2=GC.CollectionCount(2)-g2;
            Require(writes==18 && unchanged==6 && artwork==12,"mixed batch counts");
            // Negative ownership probe: corrupt a detached replay, not the disk.
            var check=new EnrichmentJournal(dir); var stages=check.MediaStaging.AllStages(); var owners=check.AllEntries();
            var target=stages.First(x=>x.Media.ContainsKey("cover"));
            target.Media["cover"]="wrong-fixture-owner";
            Require(!CatalogRecoveryConsistency.Inspect(stages,owners).AllowsWrites,"ownership violation rejected");
            CheckRecovery(check,history+18);
            Console.WriteLine("STAGE4 history="+history+" cache_rows="+CacheRows+" trial="+trial+
                " batch="+Batch+" committed="+writes+" unchanged="+unchanged+" artwork="+artwork+
                " initial_cache_ms="+Ms(initialCache)+" initial_recovery_ms="+Ms(initialRecovery)+
                " fields_ms="+Ms(fields)+" commit_cache_ms="+Ms(commitCache)+" commit_recovery_ms="+Ms(recovery)+
                " media_ledger_ms="+Ms(media)+" metadata_ledger_ms="+Ms(metadata)+" compact_ms="+Ms(compact)+
                " final_reload_ms="+Ms(finalReload)+" total_ms="+Ms(total.Elapsed.TotalMilliseconds));
            Console.WriteLine("GC history="+history+" trial="+trial+" gen0="+g0+" gen1="+g1+" gen2="+g2);
        }
        finally { Directory.Delete(dir,true); }
    }
    private static void Reject(EnrichmentJournal journal,string why)
    {
        bool rejected=false;
        try { journal.AllEntries(); }
        catch(InvalidDataException) { rejected=true; }
        Require(rejected,why);
    }
    private static void ReplaySafety()
    {
        var dir=Path.Combine(Path.GetTempPath(),"SMM-stage4-replay-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path=Path.Combine(dir,"enrichment-journal-v2.log");
            var journal=OperationJournal(dir);
            var e=Entry(1,Id(1,1),true,DateTime.UtcNow);
            e.BeforeGenres=new List<Guid>{Id(10,4)}; e.AfterGenres=new List<Guid>{Id(11,4)};
            e.BeforeDevelopers=new List<Guid>{Id(12,4)}; e.AfterDevelopers=new List<Guid>{Id(13,4)};
            e.BeforePublishers=new List<Guid>{Id(14,4)}; e.AfterPublishers=new List<Guid>{Id(15,4)};
            e.BeforeSeries=new List<Guid>{Id(16,4)}; e.AfterSeries=new List<Guid>{Id(17,4)};
            var op=e.OperationId.ToString("N");
            string prepared="P|"+Encode(e)+"\n", committed="C|"+op+"\n", undone="U|"+op+"\n";
            var utf8=new UTF8Encoding(false);
            File.WriteAllText(path,prepared+committed,utf8);
            journal.MediaStaging.Begin(e.OperationId,e.GameId);
            journal.MediaStaging.Track(e.OperationId,"cover",e.AfterCover);
            journal.MediaStaging.HandOff(e.OperationId);
            CheckRecovery(journal,1);
            var replay=journal.AllEntries().Single();
            Require(replay.Committed && !replay.Undone,"committed marker");
            replay.BeforeGenres.Clear();replay.AfterGenres.Clear();
            replay.BeforeDevelopers.Clear();replay.AfterDevelopers.Clear();
            replay.BeforePublishers.Clear();replay.AfterPublishers.Clear();
            replay.BeforeSeries.Clear();replay.AfterSeries.Clear();
            replay.AfterCover="caller-edit";replay.Undone=true;
            var fresh=journal.AllEntries().Single();
            Require(fresh.BeforeGenres.SequenceEqual(e.BeforeGenres) && fresh.AfterGenres.SequenceEqual(e.AfterGenres) &&
                fresh.BeforeDevelopers.SequenceEqual(e.BeforeDevelopers) && fresh.AfterDevelopers.SequenceEqual(e.AfterDevelopers) &&
                fresh.BeforePublishers.SequenceEqual(e.BeforePublishers) && fresh.AfterPublishers.SequenceEqual(e.AfterPublishers) &&
                fresh.BeforeSeries.SequenceEqual(e.BeforeSeries) && fresh.AfterSeries.SequenceEqual(e.AfterSeries) &&
                fresh.AfterCover==e.AfterCover && fresh.Committed && !fresh.Undone,"mutable replay isolation");
            // Rewrite the exact same operation using different content and restore mtime.
            var oldStamp=File.GetLastWriteTimeUtc(path); var oldLength=new FileInfo(path).Length;
            e.AfterCover="X"+e.AfterCover.Substring(1);
            var modified="P|"+Encode(e)+"\n"+committed;
            File.WriteAllText(path,modified,utf8); File.SetLastWriteTimeUtc(path,oldStamp);
            Require(new FileInfo(path).Length==oldLength && File.GetLastWriteTimeUtc(path)==oldStamp,"same size/time fixture");
            Require(journal.AllEntries().Single().AfterCover==e.AfterCover,"same-size external payload change observed");
            Require(!CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),journal.AllEntries()).AllowsWrites,
                "external artwork ownership change blocks");
            File.WriteAllText(path,prepared,utf8);
            Require(!journal.AllEntries().Single().Committed &&
                !CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),journal.AllEntries()).AllowsWrites,
                "removed commit observed, pending operation blocks");
            File.AppendAllText(path,committed+undone,utf8);
            Require(journal.AllEntries().Single().Undone && journal.OpenEntries().Count==0,"external undo observed");
            File.WriteAllText(path,prepared+committed,utf8); CheckRecovery(journal,1);
            File.AppendAllText(path,committed,utf8); Reject(journal,"duplicate commit on reused reader");
            File.WriteAllText(path,prepared+prepared,utf8); Reject(journal,"duplicate prepare on reused reader");
            File.WriteAllText(path,prepared+"broken\n",utf8); Reject(journal,"malformed record on reused reader");
            File.WriteAllText(path,"P|invalid-base64\n",utf8); Reject(journal,"invalid payload on reused reader");
            File.WriteAllText(path,prepared+committed,utf8); CheckRecovery(journal,1);
            File.Delete(path);
            Require(journal.AllEntries().Count==0,"deleted journal observed");
            Require(!CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),journal.AllEntries()).AllowsWrites,
                "orphan media blocks after delete");
            File.WriteAllText(path,prepared+committed,utf8); CheckRecovery(journal,1);
            var second=Entry(2,Id(2,1),false,DateTime.UtcNow);
            string secondText="P|"+Encode(second)+"\nC|"+second.OperationId.ToString("N")+"\n";
            File.WriteAllText(path,prepared+committed+secondText,utf8);
            Require(journal.AllEntries().Select(x=>x.OperationId).SequenceEqual(new[]{second.OperationId,e.OperationId}),"appended prepare order");
            File.WriteAllText(path,secondText+prepared+committed,utf8);
            Require(journal.AllEntries().Select(x=>x.OperationId).SequenceEqual(new[]{e.OperationId,second.OperationId}),"reordered prepare order");
            File.WriteAllText(path,secondText,utf8);
            Require(journal.AllEntries().Single().OperationId==second.OperationId,"removed prepare observed");
            File.WriteAllText(path,prepared+committed,utf8); CheckRecovery(journal,1);
            Console.WriteLine("PASS: replay isolation, same-size/time replacement, pending/undo, corrupt markers, deletion, reordering and recovery ownership.");
        }
        finally { Directory.Delete(dir,true); }
    }
    private static void MediaReject(CatalogMediaStagingJournal ledger,string why)
    {
        bool rejected=false;
        try { ledger.AllStages(); }
        catch(InvalidDataException) { rejected=true; }
        Require(rejected,why);
    }
    private static void MediaSafety()
    {
        var dir=Path.Combine(Path.GetTempPath(),"SMM-stage4-media-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var journal=OperationJournal(dir);
            var ledger=journal.MediaStaging;
            var path=Path.Combine(dir,"media-staging-v1.log");
            var utf8=new UTF8Encoding(false);
            var e=Entry(1,Id(1,1),true,DateTime.UtcNow);
            ledger.Begin(e.OperationId,e.GameId);
            var detachedOpen=ledger.AllStages().Single();
            ledger.Track(e.OperationId,"cover",e.AfterCover);
            Require(detachedOpen.Media.Count==0 && !detachedOpen.Closed,"open snapshot stays detached");
            journal.Prepare(e); ledger.HandOff(e.OperationId); journal.Commit(e.OperationId);
            CheckRecovery(journal,1);
            var detachedClosed=ledger.AllStages().Single();
            detachedClosed.Media.Clear();detachedClosed.Outcome="A";detachedClosed.Closed=false;
            CheckRecovery(journal,1);
            var clean=File.ReadAllText(path,utf8);
            var stamp=File.GetLastWriteTimeUtc(path);var length=new FileInfo(path).Length;
            var oldId=Convert.ToBase64String(utf8.GetBytes(e.AfterCover));
            var newId=Convert.ToBase64String(utf8.GetBytes("X"+e.AfterCover.Substring(1)));
            var changed=clean.Replace(oldId,newId);
            Require(changed!=clean && changed.Length==clean.Length,"same-size fixture setup");
            File.WriteAllText(path,changed,utf8);File.SetLastWriteTimeUtc(path,stamp);
            Require(new FileInfo(path).Length==length && File.GetLastWriteTimeUtc(path)==stamp,"same-size/time media fixture");
            Require(ledger.AllStages().Single().Media["cover"]=="X"+e.AfterCover.Substring(1),"same-size media edit observed");
            Require(!CatalogRecoveryConsistency.Inspect(ledger.AllStages(),journal.AllEntries()).AllowsWrites,"changed media owner blocks");
            File.WriteAllText(path,clean,utf8);CheckRecovery(journal,1);
            var lines=File.ReadAllLines(path,utf8);
            Require(lines.Length==3,"three original events");
            File.WriteAllLines(path,lines.Take(2),utf8);
            Require(ledger.Unresolved().Single().OperationId==e.OperationId,"removed handoff observed");
            Require(!CatalogRecoveryConsistency.Inspect(ledger.AllStages(),journal.AllEntries()).AllowsWrites,"reopened stage blocks");
            File.WriteAllText(path,clean,utf8);CheckRecovery(journal,1);
            var second=Entry(2,Id(2,1),false,DateTime.UtcNow);
            string begin="B|"+second.OperationId.ToString("N")+"|"+second.GameId.ToString("N")+"\n";
            string abandon="A|"+second.OperationId.ToString("N")+"\n";
            File.AppendAllText(path,begin+"BROKEN|EVENT\n",utf8);
            MediaReject(ledger,"corrupt append rejected after valid begin");
            File.WriteAllText(path,clean+begin+abandon,utf8);
            Require(ledger.AllStages().Count==2 && ledger.Unresolved().Count==0,"repaired append after failed replay");
            File.AppendAllText(path,abandon,utf8);MediaReject(ledger,"duplicate close rejected");
            File.WriteAllText(path,begin+abandon+clean,utf8);
            Require(ledger.AllStages().Select(x=>x.OperationId).SequenceEqual(new[]{second.OperationId,e.OperationId}),"reordered prefix observed");
            File.WriteAllText(path,clean,utf8);CheckRecovery(journal,1);
            File.Delete(path);Require(ledger.AllStages().Count==0,"deleted media ledger observed");
            File.WriteAllText(path,clean,utf8);CheckRecovery(journal,1);
            Console.WriteLine("PASS: media prefix isolation, same-size/time edit, truncation, invalid suffix, duplicate close, reordering, deletion and recovery ownership.");
        }
        finally { Directory.Delete(dir,true); }
    }
    private static void CacheSafety()
    {
        var dir=Path.Combine(Path.GetTempPath(),"SMM-stage4-cache-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var now=DateTime.UtcNow; var input=Input(1);
            var seed=new CatalogScanCache(dir);seed.Load();
            var first=WorkspaceIdentityRules.ManualRecord(input,Exact(1),now);
            seed.SaveBatch(new[]{first},now);
            var reader=OperationCache(dir);reader.Load();
            CatalogScanRecord row;
            Require(reader.TryGetStored(input.Id,out row) && row.Name==input.Name,"initial base record");
            row.Name="caller edit";reader.Load();
            Require(reader.TryGetStored(input.Id,out row) && row.Name==input.Name,"base memo detached");
            var path=Path.Combine(dir,"catalog-scans-v1.json");
            var utf8=new UTF8Encoding(false);
            var clean=File.ReadAllText(path,utf8);var stamp=File.GetLastWriteTimeUtc(path);
            var changed=clean.Replace("Synthetic game 1","Synthetic game X");
            Require(changed!=clean && changed.Length==clean.Length,"cache edit fixture");
            var length=new FileInfo(path).Length;
            File.WriteAllText(path,changed,utf8);File.SetLastWriteTimeUtc(path,stamp);
            Require(new FileInfo(path).Length==length && File.GetLastWriteTimeUtc(path)==stamp,"same size/time cache fixture");
            reader.Load();Require(reader.TryGetStored(input.Id,out row) && row.Name=="Synthetic game X","same-size cache edit observed");
            File.WriteAllText(path,clean,utf8);reader.Load();
            var input2=Input(2);var second=WorkspaceIdentityRules.ManualRecord(input2,Exact(2),now);
            seed.AppendCheckpoint(new[]{second},now);reader.Load();
            Require(reader.TryGetStored(input2.Id,out row) && row.Name==input2.Name,"new checkpoint visible");
            var chunk=Directory.GetFiles(Path.Combine(dir,"scan-chunks"),"*.json").Single();
            row.Name="caller checkpoint edit";reader.Load();
            Require(reader.TryGetStored(input2.Id,out row) && row.Name==input2.Name,"checkpoint copy is detached");
            var chunkText=File.ReadAllText(chunk,utf8);
            var chunkStamp=File.GetLastWriteTimeUtc(chunk);var chunkLength=new FileInfo(chunk).Length;
            File.WriteAllText(chunk,chunkText.Replace("Synthetic game 2","Synthetic game Y"),utf8);
            File.SetLastWriteTimeUtc(chunk,chunkStamp);
            Require(new FileInfo(chunk).Length==chunkLength && File.GetLastWriteTimeUtc(chunk)==chunkStamp,
                "same size/time checkpoint fixture");
            reader.Load();Require(reader.TryGetStored(input2.Id,out row) && row.Name=="Synthetic game Y",
                "same-size external checkpoint change is observed");
            File.WriteAllText(chunk,"{",utf8);bool rejected=false;
            try { reader.Load(); } catch(InvalidDataException) { rejected=true; }
            Require(rejected,"invalid checkpoint rejected");
            File.WriteAllText(chunk,chunkText,utf8);reader.Load();
            Require(reader.TryGetStored(input2.Id,out row) && row.Name==input2.Name,"repaired checkpoint visible");
            File.Delete(chunk);reader.Load();Require(!reader.TryGetStored(input2.Id,out row),"deleted checkpoint observed");
            File.WriteAllText(path,"{",utf8);rejected=false;
            try { reader.Load(); } catch(InvalidDataException) { rejected=true; }
            Require(rejected,"invalid base rejected");
            File.Delete(path);reader.Load();Require(!reader.TryGetStored(input.Id,out row),"deleted base observed");
            File.WriteAllText(path,clean,utf8);reader.Load();
            Require(reader.TryGetStored(input.Id,out row) && row.Name==input.Name,"restored base visible");
            Console.WriteLine("PASS: private base isolation, exact-content edits, checkpoint updates, corruption, deletion and repair.");
        }
        finally {Directory.Delete(dir,true);}
    }
    internal static void Run()
    {
        ReplaySafety();
        MediaSafety();
        CacheSafety();
    }
    internal static void RunBenchmark()
    {
        for(int trial=1;trial<=3;trial++)
            foreach(int history in new[]{300,3000}) RunCase(history,trial);
    }
}
