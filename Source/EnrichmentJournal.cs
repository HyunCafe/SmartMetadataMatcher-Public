using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SmartMetadataMatcher
{
    // Separate v2 journal: the existing v0.4.0 description/cover journal remains
    // readable and undoable. The v2 log tracks ALL changed fields in one operation.
    [DataContract]
    internal sealed class EnrichmentEntry
    {
        [DataMember] public Guid OperationId;
        [DataMember] public Guid GameId;
        [DataMember] public long IgdbId;
        [DataMember] public string CatalogTitle;
        [DataMember] public string BeforeName, AfterName;
        [DataMember] public string BeforeSorting, AfterSorting;
        [DataMember] public string BeforeDescription, AfterDescription;
        [DataMember] public string BeforeCover, AfterCover;
        [DataMember] public string BeforeIcon, AfterIcon;
        [DataMember] public string BeforeBackground, AfterBackground;
        [DataMember] public bool ChangedName, ChangedSorting, ChangedDescription;
        [DataMember] public bool ChangedCover, ChangedIcon, ChangedBackground;
        [DataMember] public string BeforeRelease, AfterRelease;
        [DataMember] public List<Guid> BeforeGenres, AfterGenres;
        [DataMember] public List<Guid> BeforeDevelopers, AfterDevelopers;
        [DataMember] public List<Guid> BeforePublishers, AfterPublishers;
        [DataMember] public List<Guid> BeforeSeries, AfterSeries;
        [DataMember] public bool ChangedRelease, ChangedGenres, ChangedDevelopers,
            ChangedPublishers, ChangedSeries;
        [DataMember] public string Note;
        // Older v2 records have no timestamps: leave them unknown, never infer dates.
        [DataMember(EmitDefaultValue=false)] public DateTime PreparedUtc;
        public DateTime CommittedUtc;
        public DateTime UndoneUtc;
        public bool Committed;
        public bool Undone;

        // Parsed prepare records are private templates. Replay callers must own
        // their field lists and runtime marker state, including on a cache hit.
        internal EnrichmentEntry CopyForReplay()
        {
            var copy=(EnrichmentEntry)MemberwiseClone();
            copy.BeforeGenres=BeforeGenres==null?null:new List<Guid>(BeforeGenres);
            copy.AfterGenres=AfterGenres==null?null:new List<Guid>(AfterGenres);
            copy.BeforeDevelopers=BeforeDevelopers==null?null:new List<Guid>(BeforeDevelopers);
            copy.AfterDevelopers=AfterDevelopers==null?null:new List<Guid>(AfterDevelopers);
            copy.BeforePublishers=BeforePublishers==null?null:new List<Guid>(BeforePublishers);
            copy.AfterPublishers=AfterPublishers==null?null:new List<Guid>(AfterPublishers);
            copy.BeforeSeries=BeforeSeries==null?null:new List<Guid>(BeforeSeries);
            copy.AfterSeries=AfterSeries==null?null:new List<Guid>(AfterSeries);
            return copy;
        }
    }

    // P = write-ahead intent, C = confirmed DB write, U = undo completed.
    // All records are flushed. An interrupted P remains undoable after restart.
    internal sealed class EnrichmentJournal
    {
        private readonly string path;
        private readonly object sync = new object();
        internal readonly CatalogMediaStagingJournal MediaStaging;
        // Opt-in per-operation memo of exact prepare payloads, NOT journal state.
        // Bounded retention; callers outside a batch keep the original behavior.
        private const int MaxMemoEntries=8192, MaxMemoChars=16*1024*1024;
        private readonly bool reusePrepares;
        private List<KeyValuePair<string,EnrichmentEntry>> preparedMemo;
        internal EnrichmentJournal(string dataDir,bool reusePrepares=false)
        {
            if (String.IsNullOrWhiteSpace(dataDir)) throw new ArgumentException("Missing private plugin data directory");
            this.reusePrepares=reusePrepares;
            path=Path.Combine(dataDir,"enrichment-journal-v2.log");
            MediaStaging=new CatalogMediaStagingJournal(dataDir,reusePrepares);
        }
        private static string Serialize(EnrichmentEntry entry)
        {
            var ser=new DataContractJsonSerializer(typeof(EnrichmentEntry));
            using (var ms=new MemoryStream())
            {
                ser.WriteObject(ms,entry);
                return Convert.ToBase64String(ms.ToArray());
            }
        }
        private static EnrichmentEntry Deserialize(string encoded)
        {
            var ser=new DataContractJsonSerializer(typeof(EnrichmentEntry));
            using (var ms=new MemoryStream(Convert.FromBase64String(encoded)))
                return (EnrichmentEntry)ser.ReadObject(ms);
        }
        private void Append(string record)
        {
            lock(sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var fs=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.Read))
                {
                    var bytes=new UTF8Encoding(false).GetBytes(record+"\n");
                    fs.Write(bytes,0,bytes.Length);
                    fs.Flush(true);
                }
            }
        }
        internal void Prepare(EnrichmentEntry entry)
        {
            if (entry==null || entry.OperationId==Guid.Empty || entry.GameId==Guid.Empty || entry.IgdbId<=0 ||
                !(entry.ChangedName || entry.ChangedSorting || entry.ChangedDescription ||
                  entry.ChangedCover || entry.ChangedIcon || entry.ChangedBackground ||
                  entry.ChangedRelease || entry.ChangedGenres || entry.ChangedDevelopers ||
                  entry.ChangedPublishers || entry.ChangedSeries))
                throw new ArgumentException("No valid enrichment change to journal");
            if(entry.PreparedUtc==default(DateTime)) entry.PreparedUtc=DateTime.UtcNow;
            Append("P|"+Serialize(entry));
        }
        // Date-bearing markers are backward-compatible with legacy C|guid and U|guid.
        internal void Commit(Guid op) { if(op==Guid.Empty) throw new ArgumentException("Invalid operation"); Append("C|"+op.ToString("N")+"|"+DateTime.UtcNow.Ticks); }
        internal void MarkUndone(Guid op) { if(op==Guid.Empty) throw new ArgumentException("Invalid operation"); Append("U|"+op.ToString("N")+"|"+DateTime.UtcNow.Ticks); }
        internal List<EnrichmentEntry> OpenEntries()
        {
            return AllEntries().Where(x=>!x.Undone).ToList();
        }
        // Includes historical undone operations for read-only history; not eligible for redo/undo.
        internal List<EnrichmentEntry> AllEntries()
        {
            lock(sync)
            {
                var entries=new List<EnrichmentEntry>();
                // Always reread disk and replay every marker. Only decoding an
                // identical prepare payload may be reused. No timestamp/size shortcut.
                var byId=new Dictionary<Guid,EnrichmentEntry>();
                var previous=preparedMemo;
                preparedMemo=null; // no reuse after missing or failed replay
                // Journals normally append. Retain only a bounded prepare prefix;
                // exact line equality, never the position alone, permits reuse.
                var next=reusePrepares?new List<KeyValuePair<string,EnrichmentEntry>>():null;
                int memoChars=0,prepareIndex=0;
                string[] lines;
                try { lines=File.ReadAllLines(path,Encoding.UTF8); }
                catch (FileNotFoundException) { return entries; }
                catch (DirectoryNotFoundException) { return entries; }
                foreach(var line in lines)
                {
                    if(String.IsNullOrWhiteSpace(line)) continue;
                    EnrichmentEntry template=null;
                    if(previous!=null && prepareIndex<previous.Count &&
                       line.StartsWith("P|",StringComparison.Ordinal) &&
                       String.Equals(line,previous[prepareIndex].Key,StringComparison.Ordinal))
                        template=previous[prepareIndex].Value;
                    // On an exact prepare hit the original split and decoding
                    // are unnecessary. All other lines use the unchanged parser.
                    var parts=template==null?line.Split('|'):null; Guid id;
                    if(template!=null || (parts.Length==2 && parts[0]=="P"))
                    {
                        EnrichmentEntry e;
                        if(template!=null) e=template.CopyForReplay();
                        else
                        {
                            try { e=Deserialize(parts[1]); }
                            catch(Exception ex) { throw new InvalidDataException("Invalid enrichment journal entry",ex); }
                        }
                        if(e==null || e.OperationId==Guid.Empty || e.GameId==Guid.Empty || e.IgdbId<=0 ||
                           byId.ContainsKey(e.OperationId))
                            throw new InvalidDataException("Invalid/duplicate enrichment operation");
                        entries.Add(e);
                        byId.Add(e.OperationId,e);
                        if(next!=null && next.Count==prepareIndex && next.Count<MaxMemoEntries &&
                           line.Length<=MaxMemoChars-memoChars)
                        {
                            next.Add(new KeyValuePair<string,EnrichmentEntry>(line,template??e.CopyForReplay()));
                            memoChars+=line.Length;
                        }
                        prepareIndex++;
                    }
                    else if((parts.Length==2 || parts.Length==3) &&
                            Guid.TryParseExact(parts[1],"N",out id) &&
                            (parts[0]=="C" || parts[0]=="U"))
                    {
                        DateTime timestamp=default(DateTime);
                        if(parts.Length==3)
                        {
                            long ticks;
                            if(!Int64.TryParse(parts[2],out ticks) ||
                                ticks<DateTime.MinValue.Ticks || ticks>DateTime.MaxValue.Ticks)
                                throw new InvalidDataException("Invalid enrichment journal timestamp");
                            timestamp=new DateTime(ticks,DateTimeKind.Utc);
                        }
                        EnrichmentEntry e;
                        if(!byId.TryGetValue(id,out e) || e.Undone)
                            throw new InvalidDataException("Unmatched enrichment journal marker");
                        if(parts[0]=="C")
                        {
                            if(e.Committed) throw new InvalidDataException("Duplicate enrichment commit");
                            e.Committed=true;e.CommittedUtc=timestamp;
                        }
                        else {e.Undone=true;e.UndoneUtc=timestamp;}
                    }
                    else throw new InvalidDataException("Unrecognized/truncated enrichment journal; refusing writes");
                }
                entries.Reverse();
                preparedMemo=next; // publish only after complete successful replay
                return entries;
            }
        }
        internal EnrichmentEntry LatestOpen() { return OpenEntries().FirstOrDefault(); }
        internal Dictionary<Guid,string> ImportedReleaseValues()
        {
            return OpenEntries().Where(e=>e.Committed && e.ChangedRelease)
                .GroupBy(e=>e.GameId).ToDictionary(g=>g.Key,g=>g.First().AfterRelease);
        }

        internal List<EnrichmentEntry> Committed() { return OpenEntries().Where(x=>x.Committed).ToList(); }
    }
}
