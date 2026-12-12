using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace SmartMetadataMatcher
{
    // Private read-only lookup continuity. No API credentials, game files,
    // Playnite metadata, or write authorization are stored in this cache.
    [DataContract]
    internal sealed class CatalogScanRecord
    {
        [DataMember] public Guid GameId;
        [DataMember] public string Name;
        [DataMember] public string Platform;
        [DataMember] public int MissingCount;
        // Nullable preserves v1 cache snapshots created before the expanded field mask.
        [DataMember(EmitDefaultValue=false)] public int? MissingMask;
        // Local release-year affects matching even when missing-field flags do not.
        [DataMember(EmitDefaultValue=false)] public int? LocalReleaseYear;
        [DataMember(EmitDefaultValue=false)] public uint SteamAppId;
        [DataMember(EmitDefaultValue=false)] public string StrictBinding;
        [DataMember(EmitDefaultValue=false)] public string ProviderFacts;
        [DataMember(EmitDefaultValue=false)] public long CollectionId;
        [DataMember(EmitDefaultValue=false)] public long BaseReleaseId;
        // A contradictory exact identity check revokes proof and availability.
        // A machine choice may be rediscovered; explicit decisions stay protected.
        [DataMember(EmitDefaultValue=false)] public string IdentityConflict;
        [DataMember] public string ScannedUtc;
        // Exact field availability is separate from match proof and authorization.
        [DataMember(EmitDefaultValue=false)] public int? NoAdditionsMask;
        [DataMember(EmitDefaultValue=false)] public string NoAdditionsUtc;
        [DataMember(EmitDefaultValue=false)] public int AvailabilityPolicy;
        [DataMember(EmitDefaultValue=false)] public string CandidateAvailabilityBinding;
        [DataMember(EmitDefaultValue=false)] public bool CandidateCheckIncomplete;
        [DataMember(EmitDefaultValue=false)] public int IncompleteFieldMask;
        [DataMember(EmitDefaultValue=false)] public bool NoCompatibleMatch;
        [DataMember(EmitDefaultValue=false)] public string NoCompatibleChoice;

        private const int CurrentAvailabilityPolicy=2;
        internal const int CurrentAssessmentPolicy=9;
        [DataMember(EmitDefaultValue=false)] public int AssessmentPolicy;

        internal bool HasRecentAssessment(DateTime now)
        {
            DateTime stamp;
            return AssessmentPolicy==CurrentAssessmentPolicy &&
                DateTime.TryParseExact(ScannedUtc,"o",CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,out stamp) && stamp.Kind==DateTimeKind.Utc &&
                stamp<=now && now-stamp<=TimeSpan.FromHours(24);
        }
        internal const string CandidateNoAdditionsReason =
            "No requested additions in the checked candidate set. Game identity still needs verification.";

        internal bool HasRecentNoCompatibleMatch(CatalogInput input,ConfirmedIdentity choice,DateTime now)
        {
            return NoCompatibleMatch && HasRecentAssessment(now) && input!=null &&
                CatalogCore.TargetPlatforms(input).Length>0 &&
                input.Id==GameId && input.Name==Name && input.Platform==Platform &&
                input.LocalReleaseYear==LocalReleaseYear && input.MissingMask==MissingMask && input.SteamAppId==SteamAppId &&
                (choice==null ? NoCompatibleChoice==null && Status=="Unmatched" :
                    NoCompatibleChoice==choice.ConfirmedUtc && IdentityConflict!=null &&
                    CatalogId==choice.IgdbId.ToString(CultureInfo.InvariantCulture));
        }

        internal bool HasRecentCandidateNoAdditions(CatalogInput input,DateTime now)
        {
            DateTime stamp;
            return input!=null && now.Kind==DateTimeKind.Utc && Status=="Review" &&
                IdentityConflict==null && CandidateAvailabilityBinding!=null &&
                CandidateAvailabilityBinding==CandidateAvailabilityKey() &&
                input.Id==GameId && input.Name==Name && input.Platform==Platform &&
                input.LocalReleaseYear==LocalReleaseYear && input.MissingMask==MissingMask && input.SteamAppId==SteamAppId &&
                DateTime.TryParseExact(ScannedUtc,"o",CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,out stamp) && stamp.Kind==DateTimeKind.Utc &&
                stamp<=now && now-stamp<=TimeSpan.FromHours(24);
        }

        internal void RecordCandidateNoAdditions()
        {
            CandidateAvailabilityBinding=CandidateAvailabilityKey();
        }

        private string CandidateAvailabilityKey()
        {
            return "candidate-availability-v1:"+MissingMask.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)+
                ":"+IdentityBinding();
        }

        internal bool HasRecentNoAdditions(CatalogInput input, DateTime now)
        {
            DateTime checkedUtc;
            long id;
            return (AvailabilityPolicy==CurrentAvailabilityPolicy ||
                    (AvailabilityPolicy==1 && (NoAdditionsMask.GetValueOrDefault()&(int)CatalogMissingField.Release)==0)) &&
                IdentityConflict == null && input != null && now.Kind == DateTimeKind.Utc &&
                input.Id == GameId && input.Name == Name && input.Platform == Platform &&
                input.LocalReleaseYear == LocalReleaseYear && input.MissingMask > 0 &&
                input.MissingCount == CatalogEnrichmentNeeds.Count(input.MissingMask) &&
                input.MissingMask == NoAdditionsMask &&
                Int64.TryParse(CatalogId, out id) && id > 0 &&
                !String.IsNullOrWhiteSpace(Candidate) &&
                DateTime.TryParseExact(NoAdditionsUtc, "o", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out checkedUtc) && checkedUtc.Kind == DateTimeKind.Utc &&
                checkedUtc <= now && now - checkedUtc <= TimeSpan.FromDays(7);
        }

        internal CatalogScanRecord WithNoAdditions(CatalogInput input,
            WorkspaceLiveComparisonResult exact, DateTime now)
        {
            if (exact == null || exact.PossibleAdditions != 0 || exact.IncompleteMask != 0)
                throw new InvalidOperationException("Exact field result contains available additions.");
            return WithAvailability(input, exact, now);
        }

        internal CatalogScanRecord WithAvailability(CatalogInput input,
            WorkspaceLiveComparisonResult exact, DateTime now)
        {
            if (input == null || exact == null || now.Kind != DateTimeKind.Utc ||
                GameId != input.Id || Name != input.Name || Platform != input.Platform ||
                input.LocalReleaseYear != LocalReleaseYear.GetValueOrDefault() || exact.GameId != input.Id ||
                exact.GameName != input.Name || exact.Platform != input.Platform ||
                exact.MissingMask != input.MissingMask || input.MissingMask <= 0 ||
                input.MissingCount != CatalogEnrichmentNeeds.Count(input.MissingMask) ||
                (input.MissingMask & ~CatalogEnrichmentNeeds.AllMask) != 0 ||
                exact.IgdbId <= 0 || exact.IgdbId.ToString(CultureInfo.InvariantCulture) != CatalogId ||
                exact.IgdbName != Candidate)
                throw new InvalidOperationException("Exact field result does not match saved lookup.");
            var copy = ForFields(input);
            copy.LocalReleaseYear = input.LocalReleaseYear;
            bool completeNegative=exact.PossibleAdditions==0 && exact.IncompleteMask==0;
            copy.NoAdditionsMask=completeNegative ? (int?)input.MissingMask : null;
            copy.NoAdditionsUtc=completeNegative ? now.ToString("o",CultureInfo.InvariantCulture) : null;
            copy.AvailabilityPolicy=completeNegative ? CurrentAvailabilityPolicy : 0;
            copy.CandidateAvailabilityBinding=null;
            copy.CandidateCheckIncomplete=false;
            copy.IncompleteFieldMask=exact.IncompleteMask;
            return copy;
        }

        // Content binding, not authorization. Bump the policy tag when resolver
        // criteria change. Missing fields are separately planned at write time.
        internal string IdentityBinding()
        {
            using (var bytes = new MemoryStream())
            using (var writer = new BinaryWriter(bytes))
            using (var hash = SHA256.Create())
            {
                foreach (var value in new[] {"strict-rivals-v8",GameId.ToString("D"),Name,Platform,
                    LocalReleaseYear.GetValueOrDefault().ToString(CultureInfo.InvariantCulture),
                    SteamAppId.ToString(CultureInfo.InvariantCulture),CatalogId,Candidate,ScannedUtc,ProviderFacts}) writer.Write(value ?? "");
                if (CollectionId>0) writer.Write(CollectionId);
                if (BaseReleaseId>0) { writer.Write("Platform edition"); writer.Write(BaseReleaseId); }
                writer.Flush();
                return Convert.ToBase64String(hash.ComputeHash(bytes.ToArray()));
            }
        }

        // Negative availability has its own lifetime, but an old policy's
        // machine choice must not suppress discovery under a new policy.
        internal bool HasCurrentPolicyBinding()
        {
            return IdentityConflict == null && !String.IsNullOrEmpty(ProviderFacts) &&
                StrictBinding != null && StrictBinding == IdentityBinding();
        }

        internal bool HasFreshProof(DateTime now)
        {
            DateTime verified;
            return HasCurrentPolicyBinding() &&
                DateTime.TryParseExact(ScannedUtc,"o",CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,out verified) && verified.Kind == DateTimeKind.Utc &&
                verified <= now && now - verified <= TimeSpan.FromHours(24);
        }

        internal bool MatchesProviderFacts(CatalogInput input,CatalogGame exact)
        {
            return !String.IsNullOrEmpty(ProviderFacts) && ProviderFacts==CatalogSmartResolver.DecisionFacts(input,exact,CollectionId,BaseReleaseId);
        }

        internal FreshStrictEvidence RestoreProof(CatalogInput input,long id)
        {
            if (!HasFreshProof(DateTime.UtcNow) || input.Id!=GameId || input.Name!=Name ||
                input.Platform!=Platform || input.LocalReleaseYear!=LocalReleaseYear || input.SteamAppId!=SteamAppId ||
                id.ToString(CultureInfo.InvariantCulture)!=CatalogId) return null;
            return new FreshStrictEvidence {Snapshot=input,IgdbId=id,CatalogTitle=Candidate,
                CacheTimestamp=ScannedUtc,ProviderFacts=ProviderFacts,CollectionId=CollectionId,BaseReleaseId=BaseReleaseId,VerifiedUtc=DateTime.Parse(ScannedUtc,CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind)};
        }

        // All fields are immutable strings or value types. Keep private memo records
        // detached from the mutable records exposed by the public cache methods.
        internal CatalogScanRecord DetachedCopy() { return (CatalogScanRecord)MemberwiseClone(); }

        internal CatalogScanRecord ForFields(CatalogInput current)
        {
            var copy = (CatalogScanRecord)MemberwiseClone();
            copy.MissingCount = current.MissingCount;
            copy.MissingMask = current.MissingMask;
            return copy;
        }
        [DataMember] public string Candidate;
        [DataMember] public string Status;
        [DataMember] public string Evidence;
        [DataMember] public string CatalogId;
        [DataMember] public string Score;
        [DataMember] public string AvailableMetadata;
        [DataMember] public string Summary;
        [DataMember] public string CoverId;
        [DataMember] public string ScreenshotId;
        [DataMember] public string Queries;
        [DataMember] public string Alternatives;
        [DataMember] public string ReleaseYear;
        [DataMember] public string FoundCount;
    }

    [DataContract]
    internal sealed class CatalogScanDocument
    {
        [DataMember] public int Version = 1;
        [DataMember(EmitDefaultValue=false)] public string Generation;
        [DataMember] public List<CatalogScanRecord> Records = new List<CatalogScanRecord>();
    }

    // Persist only fully completed read-only lookup records in bounded chunks.
    // The existing cache's atomic write/revalidation contract remains authoritative:
    // these snapshots NEVER confer authorization to write Playnite metadata.
    internal sealed class CatalogScanCheckpoint
    {
        internal const int DefaultInterval = 10;
        private readonly CatalogScanCache cache;
        private readonly int interval;
        private readonly List<CatalogScanRecord> pending = new List<CatalogScanRecord>();
        internal int SavedCount { get; private set; }
        internal int PendingCount { get { return pending.Count; } }

        internal CatalogScanCheckpoint(CatalogScanCache cache,int interval=DefaultInterval)
        {
            if(cache==null)throw new ArgumentNullException("cache");
            if(interval<1 || interval>1000)throw new ArgumentOutOfRangeException("interval");
            this.cache=cache;this.interval=interval;
        }
        internal void Add(CatalogScanRecord completeResult,DateTime utcNow)
        {
            if(completeResult==null)throw new ArgumentNullException("completeResult");
            pending.Add(completeResult);
            if(pending.Count>=interval)
            {
                cache.AppendCheckpoint(pending, utcNow);
                ClearSaved();
            }
        }
        internal void Flush(DateTime utcNow,bool compact=true)
        {
            if (pending.Count == 0)
            {
                if (compact) cache.CompactPending(utcNow);
                return;
            }
            // Finish with one v1 snapshot, including any recovered chunks.
            if (compact) cache.SaveBatch(pending,utcNow);
            else cache.AppendCheckpoint(pending,utcNow);
            ClearSaved();
        }

        private void ClearSaved()
        {
            SavedCount += pending.Count;
            pending.Clear();
        }
    }

    internal sealed class CatalogScanCache
    {
        private const int MaxBytes = 8 * 1024 * 1024;
        internal const int MaxRecords = 10000;
        private static readonly object Gate = new object();
        private static long persistenceRevision;
        private long seenRevision = -1;
        private string lineage;
        private long storedBytes;
        private List<string> segments = new List<string>();
        // Unchanged scan evidence is retained across restarts. Revalidate any
        // saved candidate against live IGDB before metadata writes.
        // Manual Tools > Rescan all still archives and clears this cache.
        private readonly string path, checkpointDirectory;
        private readonly Dictionary<Guid,CatalogScanRecord> known = new Dictionary<Guid,CatalogScanRecord>();
        private readonly bool reuseBase;
        private byte[] memoBase;
        private List<CatalogScanRecord> memoRecords;
        private string memoLineage;

        private sealed class CheckpointMemo
        {
            internal byte[] Content;
            internal List<CatalogScanRecord> Records;
        }

        private Dictionary<string,CheckpointMemo> memoCheckpoints=new Dictionary<string,CheckpointMemo>();
        internal bool BelongsTo(string dataDirectory)
        {
            return String.Equals(Path.GetFullPath(path),Path.GetFullPath(Path.Combine(dataDirectory,Path.GetFileName(path))),
                StringComparison.Ordinal);
        }

        internal CatalogScanCache(string pluginDataDir,bool reuseBase=false)
        {
            if(String.IsNullOrWhiteSpace(pluginDataDir))
                throw new ArgumentException("Plugin data directory is required.");
            this.reuseBase=reuseBase;
            path=Path.Combine(pluginDataDir,"catalog-scans-v1.json");
            checkpointDirectory = Path.Combine(pluginDataDir, "scan-chunks");
        }

        private static bool HasValidUtcTime(string value)
        {
            DateTime parsed;
            return DateTime.TryParseExact(value,"o",CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,out parsed) && parsed.Kind==DateTimeKind.Utc &&
                parsed.Year>=2020;
        }
        private static DateTime ParseUtc(string value)
        {
            return DateTime.ParseExact(value,"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind);
        }
        private static void Validate(CatalogScanRecord entry)
        {
            if(entry==null || entry.GameId==Guid.Empty || String.IsNullOrWhiteSpace(entry.Name) ||
                entry.Platform==null || entry.Name.Length>1024 ||
                entry.Platform.Length>256 || entry.MissingCount<0 || entry.MissingCount>100 ||
                (entry.LocalReleaseYear.HasValue &&
                    (entry.LocalReleaseYear.Value<0 || entry.LocalReleaseYear.Value>9999)) ||
                (entry.MissingMask.HasValue && (entry.MissingMask.Value<0 ||
                    (entry.MissingMask.Value & ~CatalogEnrichmentNeeds.AllMask)!=0 ||
                    CatalogEnrichmentNeeds.Count(entry.MissingMask.Value)!=entry.MissingCount)) ||
                (entry.Status!="Strong candidate" && entry.Status!="Review" && entry.Status!="Unmatched") ||
                !HasValidUtcTime(entry.ScannedUtc) ||
                (entry.NoAdditionsMask.HasValue != (entry.NoAdditionsUtc != null)) ||
                (entry.NoAdditionsMask.HasValue && (entry.NoAdditionsMask.Value <= 0 ||
                    (entry.NoAdditionsMask.Value & ~CatalogEnrichmentNeeds.AllMask) != 0 ||
                    !HasValidUtcTime(entry.NoAdditionsUtc))) ||
                (entry.CandidateCheckIncomplete && (entry.CandidateAvailabilityBinding!=null ||
                    entry.NoAdditionsMask.HasValue || entry.StrictBinding!=null)) ||
                ((entry.IncompleteFieldMask & ~CatalogEnrichmentNeeds.AllMask)!=0 ||
                    (entry.IncompleteFieldMask!=0 && (entry.NoAdditionsMask.HasValue ||
                        entry.CandidateAvailabilityBinding!=null || entry.IdentityConflict!=null))) ||
                (entry.NoCompatibleChoice!=null && (!entry.NoCompatibleMatch ||
                    entry.IdentityConflict==null || !HasValidUtcTime(entry.NoCompatibleChoice))) ||
                (entry.NoCompatibleMatch && (entry.MissingMask.GetValueOrDefault()<=0 ||
                    entry.AssessmentPolicy==0 || entry.StrictBinding!=null || entry.NoAdditionsMask.HasValue ||
                    entry.CandidateAvailabilityBinding!=null || entry.CandidateCheckIncomplete || entry.IncompleteFieldMask!=0 ||
                    (entry.NoCompatibleChoice==null && (entry.Status!="Unmatched" || !String.IsNullOrEmpty(entry.CatalogId))))) ||
                (entry.CandidateAvailabilityBinding != null && (entry.CandidateAvailabilityBinding.Length>100 ||
                    entry.Status!="Review" || entry.StrictBinding!=null || entry.NoAdditionsMask.HasValue || entry.IdentityConflict!=null)) ||
                (entry.IdentityConflict != null && (String.IsNullOrWhiteSpace(entry.IdentityConflict) ||
                    entry.IdentityConflict.Length>4096 || entry.StrictBinding!=null || entry.NoAdditionsMask.HasValue ||
                    entry.Status!="Review")) ||
                (entry.Candidate??"").Length>1024 || (entry.Evidence??"").Length>16000 ||
                (entry.Summary??"").Length>32000 || (entry.Alternatives??"").Length>16000)
                throw new InvalidDataException("Malformed saved scan result. Existing cache was not modified.");
        }

        internal void Load()
        {
            lock (Gate) LoadCurrent();
        }

        private void LoadCurrent()
        {
            var loaded = new Dictionary<Guid, CatalogScanRecord>();
            string baseId = "empty";
            long bytes = 0;
            if (File.Exists(path))
            {
                using (var stream = File.OpenRead(path))
                {
                    bytes = stream.Length;
                    if (bytes > MaxBytes) throw new InvalidDataException("Saved scan cache exceeds size limit.");
                    if (reuseBase)
                    {
                        // Read the entire bounded snapshot under the original file handle.
                        // Compare bytes, not timestamps, lengths or truncated digests.
                        var content=ReadPayload(stream,(int)bytes);
                        if(!SamePayload(memoBase,content))
                        {
                            memoBase=null;memoRecords=null;memoLineage=null;
                            using(var snapshot=new MemoryStream(content,false))
                            {
                                baseId=Digest(snapshot);
                                snapshot.Position=0;
                                memoRecords=ReadDocument(snapshot);
                            }
                            memoBase=content;memoLineage=baseId;
                        }
                        baseId=memoLineage;
                        foreach(var record in memoRecords) loaded.Add(record.GameId,record.DetachedCopy());
                    }
                    else
                    {
                        baseId = Digest(stream);
                        stream.Position = 0;
                        foreach (var record in ReadDocument(stream)) loaded.Add(record.GameId, record);
                    }
                }
            }

            else
            {
                memoBase=null;memoRecords=null;memoLineage=null;
            }

            // A cache replaced by an older build has a different lineage.
            // Its new snapshot takes precedence over leftover checkpoints.
            var checkpoints = Directory.Exists(checkpointDirectory)
                ? Directory.GetFiles(checkpointDirectory, baseId + "-*.json").OrderBy(x => x, StringComparer.Ordinal).ToList()
                : new List<string>();
            var checkedMemos=new Dictionary<string,CheckpointMemo>();
            for (int i = 0; i < checkpoints.Count; i++)
            {
                var segment = checkpoints[i];
                if (!String.Equals(segment, SegmentPath(baseId, i), StringComparison.Ordinal))
                    throw new InvalidDataException("Saved scan checkpoint sequence is incomplete.");
                using (var stream = File.OpenRead(segment))
                {
                    long length=stream.Length;
                    bytes+=length;
                    if (bytes > MaxBytes) throw new InvalidDataException("Saved scan checkpoints exceed size limit.");
                    if (reuseBase)
                    {
                        var content=ReadPayload(stream,(int)length);
                        CheckpointMemo memo;
                        if (!memoCheckpoints.TryGetValue(segment,out memo) || !SamePayload(memo.Content,content))
                        {
                            using(var body=new MemoryStream(content,false))
                                memo=new CheckpointMemo {Content=content,Records=ReadDocument(body)};
                        }
                        checkedMemos.Add(segment,memo);
                        foreach (var record in memo.Records) loaded[record.GameId]=record.DetachedCopy();
                    }
                    else foreach (var record in ReadDocument(stream)) loaded[record.GameId]=record;
                }
                if (loaded.Count > MaxRecords) throw new InvalidDataException("Saved scan checkpoint exceeds record limit.");
            }
            Publish(loaded.Values);
            lineage = baseId;
            storedBytes = bytes;
            segments = checkpoints;
            memoCheckpoints=checkedMemos;
            seenRevision = persistenceRevision;
        }

        private static byte[] ReadPayload(FileStream stream,int length)
        {
            var content=new byte[length];
            int offset=0;
            while (offset<content.Length)
            {
                int count=stream.Read(content,offset,content.Length-offset);
                if (count==0) throw new InvalidDataException("Saved scan cache changed during read.");
                offset+=count;
            }
            if (stream.ReadByte()!=-1) throw new InvalidDataException("Saved scan cache changed during read.");
            return content;
        }

        private static bool SamePayload(byte[] previous,byte[] content)
        {
            if (previous==null || previous.Length!=content.Length) return false;
            for (int i=0;i<content.Length;i++) if (previous[i]!=content[i]) return false;
            return true;
        }

        private string SegmentPath(string baseId, int index)
        {
            return Path.Combine(checkpointDirectory, baseId + "-" +
                index.ToString("D8", CultureInfo.InvariantCulture) + ".json");
        }

        private static string Digest(Stream stream)
        {
            using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(stream), 0, 16).Replace("-", "");
        }

        private static List<CatalogScanRecord> ReadDocument(Stream stream)
        {
            CatalogScanDocument document;
            try
            {
                document = (CatalogScanDocument)new DataContractJsonSerializer(typeof(CatalogScanDocument)).ReadObject(stream);
            }
            catch (SerializationException ex)
            {
                throw new InvalidDataException("Saved scan cache is not valid JSON.", ex);
            }
            if (document == null || document.Version != 1 || document.Records == null ||
                document.Records.Count > MaxRecords)
                throw new InvalidDataException("Saved scan cache has an unsupported format.");
            var ids = new HashSet<Guid>();
            foreach (var record in document.Records)
            {
                Validate(record);
                if (!ids.Add(record.GameId))
                    throw new InvalidDataException("Duplicate saved game identifier in cache.");
            }
            return document.Records;
        }

        private void Publish(IEnumerable<CatalogScanRecord> values)
        {
            known.Clear();
            foreach (var record in values) known.Add(record.GameId, record);
        }

        private void EnsureCurrent()
        {
            if (seenRevision != persistenceRevision) LoadCurrent();
        }

        // Historical record only: never use this method as live proof or approval.
        internal bool TryGetStored(Guid gameId,out CatalogScanRecord record)
        {
            return known.TryGetValue(gameId,out record);
        }

        internal bool TryGet(CatalogInput input,DateTime nowUtc,out CatalogScanRecord record)
        {
            record=null;
            if(input==null || input.Id==Guid.Empty || nowUtc.Kind!=DateTimeKind.Utc)return false;
            CatalogScanRecord candidate;
            if(!known.TryGetValue(input.Id,out candidate))return false;
            if (candidate.SteamAppId!=input.SteamAppId && (candidate.SteamAppId>0 || candidate.StrictBinding!=null))
                return false;
            if (candidate.HasFreshProof(nowUtc) && candidate.Name == input.Name && candidate.Platform == input.Platform &&
                candidate.LocalReleaseYear == input.LocalReleaseYear)
            {
                record = candidate.ForFields(input);
                return true;
            }
            if(!String.Equals(candidate.Name,input.Name,StringComparison.Ordinal) ||
                !String.Equals(candidate.Platform,input.Platform,StringComparison.Ordinal) ||
                // Current records invalidate on ANY supported missing-field change.
                // Historic v1 records tracked only description, cover, background.
                // Preserve their read-only lookup candidates if those three still agree;
                // no restored result grants strict write eligibility.
                (candidate.MissingMask.HasValue ?
                    candidate.MissingMask.Value!=input.MissingMask ||
                    candidate.MissingCount!=input.MissingCount :
                    candidate.MissingCount!=(input.MissingMask==0 ? input.MissingCount :
                        CatalogEnrichmentNeeds.PrimaryCount(input.MissingMask))) ||
                (candidate.LocalReleaseYear.HasValue ?
                    candidate.LocalReleaseYear.Value!=input.LocalReleaseYear :
                    input.LocalReleaseYear!=0) ||
                (ParseUtc(candidate.ScannedUtc)==DateTime.MinValue ||
                 ParseUtc(candidate.ScannedUtc)>nowUtc.AddMinutes(5)))return false;
            record=candidate;return true;
        }

        // Replace only the observed identity. Use the existing bounded journal
        // rather than introduce another cache or rewrite it per game.
        internal void ReplaceCheckedIdentity(CatalogInput input, CatalogScanRecord expected,
            CatalogScanRecord updated, DateTime nowUtc, System.Threading.CancellationToken token)
        {
            lock (Gate)
            {
                token.ThrowIfCancellationRequested();
                EnsureCurrent();
                CatalogScanRecord saved;
                if (!TryGet(input,nowUtc,out saved)) TryGetStored(input.Id,out saved);
                if (expected == null || saved == null || updated == null ||
                    saved.IdentityBinding()!=expected.IdentityBinding() || saved.StrictBinding!=expected.StrictBinding ||
                    expected.GameId!=input.Id || expected.Name!=input.Name || expected.Platform!=input.Platform ||
                    expected.LocalReleaseYear.GetValueOrDefault()!=input.LocalReleaseYear ||
                    saved.IdentityConflict!=expected.IdentityConflict || saved.Status!=expected.Status ||
                    saved.NoCompatibleMatch!=expected.NoCompatibleMatch ||
                    saved.CandidateCheckIncomplete!=expected.CandidateCheckIncomplete ||
                    updated.GameId!=input.Id || updated.Name!=input.Name || updated.Platform!=input.Platform ||
                    updated.LocalReleaseYear!=input.LocalReleaseYear || updated.MissingMask!=input.MissingMask ||
                    updated.CatalogId!=expected.CatalogId || updated.Candidate!=expected.Candidate)
                    throw new InvalidOperationException("Saved match changed during verification.");
                AppendCheckpoint(new[]{updated},nowUtc);
            }
        }

        // Reconstruct only the still-current explicit decision after a comparable
        // exact provider response. A missing cache is a valid expected state.
        internal CatalogScanRecord RecoverConfirmedIdentity(CatalogInput input,CatalogScanRecord expected,
            ConfirmedIdentity choice,CatalogGame exact,DateTime nowUtc,System.Threading.CancellationToken token,
            EnrichmentJournal journal=null)
        {
            lock (Gate)
            {
                token.ThrowIfCancellationRequested();
                EnsureCurrent();
                CatalogScanRecord saved;
                TryGetStored(input.Id,out saved);
                var decisions=new CatalogConfirmedIdentities(Path.GetDirectoryName(path));
                decisions.Load();
                var current=decisions.Get(input.Id);
                var history=NeedsDecisionHistory(input,current,saved) ?
                    (journal ?? new EnrichmentJournal(Path.GetDirectoryName(path),true)).AllEntries() : null;
                if (!CatalogConfirmedIdentities.SameDecision(choice,current) ||
                    !WorkspaceRefreshPolicy.CanRecoverConfirmation(input,current,saved,false,nowUtc,history) ||
                    !String.Equals(WorkspaceRefreshPolicy.StoredChoiceKey(saved),
                        WorkspaceRefreshPolicy.StoredChoiceKey(expected),StringComparison.Ordinal) ||
                    (saved!=null && (saved.StrictBinding!=expected.StrictBinding || saved.IdentityConflict!=expected.IdentityConflict ||
                        saved.Status!=expected.Status || saved.Queries!=expected.Queries)))
                    throw new InvalidOperationException("Saved identity decision changed during verification.");
                if (!WorkspaceIdentityRules.HasComparableIdentity(exact,current.IgdbId)) return null;
                var target=WorkspaceRefreshPolicy.ConfirmationTarget(input,current);
                if (CatalogConfirmedIdentities.SameDisplayText(current.CatalogTitle,exact.Name))
                    target.Candidate=exact.Name;
                var conflict=WorkspaceIdentityRules.ExactConflict(input,current.IgdbId,target.Candidate,exact);
                if (conflict==null && saved!=null && saved.IdentityConflict==null &&
                    saved.LocalReleaseYear.GetValueOrDefault()==input.LocalReleaseYear &&
                    WorkspaceIdentityRules.SameSaved(saved,target.CatalogId,target.Candidate,input))
                    return saved;
                var updated=conflict==null ? WorkspaceRefreshPolicy.RefreshProtected(input,target,exact,nowUtc) :
                    WorkspaceRefreshPolicy.RejectIdentity(input,target,conflict);
                if (updated==null) throw new InvalidOperationException("Could not renew the confirmed identity.");
                updated.ScannedUtc=nowUtc.ToString("o",CultureInfo.InvariantCulture);
                token.ThrowIfCancellationRequested();
                AppendCheckpoint(new[]{updated},nowUtc);
                return updated;
            }
        }

        internal static bool NeedsDecisionHistory(CatalogInput input,ConfirmedIdentity choice,CatalogScanRecord prior)
        {
            return choice!=null && (!CatalogConfirmedIdentities.SameDisplayText(choice.GameName,input.Name) ||
                prior!=null && prior.LocalReleaseYear.GetValueOrDefault()!=input.LocalReleaseYear &&
                prior.CatalogId==choice.IgdbId.ToString(CultureInfo.InvariantCulture));
        }

        // All exact-field entry points publish availability through this boundary.
        // Recheck the current saved lookup under the cache gate; a comparison
        // cannot overwrite a changed identity, proof, or newer availability.
        internal bool SaveExactAvailability(CatalogInput input, CatalogScanRecord expected,
            WorkspaceLiveComparisonResult comparison, DateTime nowUtc,
            System.Threading.CancellationToken token)
        {
            lock (Gate)
            {
                token.ThrowIfCancellationRequested();
                EnsureCurrent();
                CatalogScanRecord saved;
                if (expected == null || !TryGet(input,nowUtc,out saved) ||
                    !WorkspaceIdentityRules.SameSaved(expected,expected.CatalogId,expected.Candidate,input) ||
                    expected.LocalReleaseYear.GetValueOrDefault() != input.LocalReleaseYear ||
                    !WorkspaceIdentityRules.SameSaved(saved,expected.CatalogId,expected.Candidate,input) ||
                    saved.IdentityBinding() != expected.IdentityBinding() ||
                    saved.IdentityConflict != null || expected.IdentityConflict != null ||
                    saved.StrictBinding != expected.StrictBinding || saved.Status != expected.Status ||
                    saved.Queries != expected.Queries || saved.NoAdditionsMask != expected.NoAdditionsMask ||
                    saved.NoAdditionsUtc != expected.NoAdditionsUtc || saved.AvailabilityPolicy!=expected.AvailabilityPolicy ||
                    saved.CandidateAvailabilityBinding!=expected.CandidateAvailabilityBinding ||
                    saved.CandidateCheckIncomplete!=expected.CandidateCheckIncomplete ||
                    saved.IncompleteFieldMask!=expected.IncompleteFieldMask)
                    throw new InvalidOperationException("Saved IGDB result changed during field comparison.");
                var updated = saved.WithAvailability(input,comparison,nowUtc);
                // Ordinary positive checks need no disk write. Keep changed
                // incomplete fields available to retry after reopening.
                if (updated.NoAdditionsMask == null && saved.NoAdditionsMask == null &&
                    saved.CandidateAvailabilityBinding==null && !saved.CandidateCheckIncomplete &&
                    updated.IncompleteFieldMask==saved.IncompleteFieldMask) return false;
                token.ThrowIfCancellationRequested();
                AppendCheckpoint(new[]{updated},nowUtc);
                return true;
            }
        }

        internal void AppendCheckpoint(IEnumerable<CatalogScanRecord> batch, DateTime nowUtc)
        {
            var entries = AcceptBatch(batch, nowUtc);
            if (entries.Count == 0) return;
            lock (Gate)
            {
                EnsureCurrent();
                var content = Encode(entries);
                // A replacement-heavy scan can exceed the serialized budget
                // before it exceeds the live-record limit. Fold only then.
                if (storedBytes + content.Length > MaxBytes ||
                    known.Count + entries.Count(x => !known.ContainsKey(x.GameId)) > MaxRecords)
                {
                    SaveSnapshot(entries, nowUtc);
                    return;
                }

                var segment = SegmentPath(lineage, segments.Count);
                AtomicWrite(segment, content, false);
                segments.Add(segment);
                storedBytes += content.Length;
                foreach (var record in entries) known[record.GameId] = record;
                seenRevision = ++persistenceRevision;
            }
        }

        internal void CompactPending(DateTime nowUtc)
        {
            RequireUtc(nowUtc);
            lock (Gate)
            {
                EnsureCurrent();
                if (segments.Count > 0) SaveSnapshot(new List<CatalogScanRecord>(), nowUtc);
            }
        }

        // Publish only completed proofs whose live game and saved suggestion
        // still match the worker's input. Completed rows survive a later stop.
        internal int SaveVerified(IEnumerable<FreshStrictEvidence> proofs,Func<Guid,CatalogInput> live)
        {
            var updated=new List<CatalogScanRecord>();
            var now=DateTime.UtcNow;
            foreach (var proof in proofs)
            {
                var current=live(proof.Snapshot.Id);
                CatalogScanRecord saved;
                if (!TryGet(current,now,out saved) || saved.IdentityConflict!=null ||
                    !proof.Matches(current,saved.CatalogId,saved.Candidate,saved.ScannedUtc)) continue;
                var record=saved.ForFields(current);
                record.ScannedUtc=proof.VerifiedUtc.ToString("o",CultureInfo.InvariantCulture);
                record.LocalReleaseYear=current.LocalReleaseYear;
                record.SteamAppId=current.SteamAppId;
                if (record.ProviderFacts!=proof.ProviderFacts || !saved.HasCurrentPolicyBinding())
                {
                    record.NoAdditionsMask=null;
                    record.NoAdditionsUtc=null;
                    record.CandidateAvailabilityBinding=null;
                }
                record.CandidateCheckIncomplete=false;
                record.IncompleteFieldMask=0;
                record.ProviderFacts=proof.ProviderFacts;
                record.CollectionId=proof.CollectionId;
                record.BaseReleaseId=proof.BaseReleaseId;
                record.StrictBinding=record.IdentityBinding();
                updated.Add(record);
            }
            if (updated.Count>0) SaveBatch(updated,now);
            return updated.Count;
        }

        internal void SaveBatch(IEnumerable<CatalogScanRecord> batch,DateTime nowUtc)
        {
            var entries = AcceptBatch(batch, nowUtc);
            lock (Gate)
            {
                EnsureCurrent();
                if (entries.Count > 0 || segments.Count > 0) SaveSnapshot(entries, nowUtc);
            }
        }

        private static List<CatalogScanRecord> AcceptBatch(IEnumerable<CatalogScanRecord> batch, DateTime nowUtc)
        {
            if (batch == null) throw new ArgumentNullException("batch");
            RequireUtc(nowUtc);
            var entries = new Dictionary<Guid, CatalogScanRecord>();
            var latest = nowUtc.AddMinutes(5);
            foreach (var record in batch)
            {
                Validate(record);
                if (ParseUtc(record.ScannedUtc) <= latest) entries[record.GameId] = record;
            }
            return entries.Values.ToList();
        }

        private static void RequireUtc(DateTime nowUtc)
        {
            if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC time required.");
        }

        private static byte[] Encode(List<CatalogScanRecord> records, string generation = null)
        {
            if (records.Count > MaxRecords)
                throw new InvalidDataException("Saved scan cache reached record limit.");
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(CatalogScanDocument)).WriteObject(stream,
                    new CatalogScanDocument {Version = 1, Generation = generation, Records = records});
                if (stream.Length > MaxBytes) throw new InvalidDataException("Saved scan cache reached size limit.");
                return stream.ToArray();
            }
        }

        private void SaveSnapshot(List<CatalogScanRecord> entries, DateTime nowUtc)
        {
            var snapshot = new Dictionary<Guid, CatalogScanRecord>(known);
            foreach (var record in entries) snapshot[record.GameId] = record;
            var latest = nowUtc.AddMinutes(5);
            var retained = snapshot.Values.Where(x => ParseUtc(x.ScannedUtc) <= latest)
                .OrderBy(x => x.GameId).ToList();
            // Every published snapshot has a new lineage, even when the
            // final record values happen to equal the previous snapshot.
            var content = Encode(retained, Guid.NewGuid().ToString("N"));
            string newLineage;
            using (var stream = new MemoryStream(content)) newLineage = Digest(stream);
            // Replace the v1 file before retiring its chunks. Either the old
            // snapshot plus chunks or the new snapshot is sufficient to replay.
            AtomicWrite(path, content, true);
            Publish(retained);
            lineage = newLineage;
            storedBytes = content.Length;
            seenRevision = ++persistenceRevision;
            RetireSegments();
            memoCheckpoints.Clear();
        }

        private void RetireSegments()
        {
            // The new snapshot's lineage detaches the old chunks before cleanup.
            while (segments.Count > 0)
            {
                int last = segments.Count - 1;
                var segment = segments[last];
                try { File.Delete(segment); }
                catch (IOException) { break; }
                catch (UnauthorizedAccessException) { break; }
                segments.RemoveAt(last);
            }
            segments.Clear();
            try
            {
                if (Directory.Exists(checkpointDirectory) && !Directory.EnumerateFileSystemEntries(checkpointDirectory).Any())
                    Directory.Delete(checkpointDirectory);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void AtomicWrite(string destination, byte[] content, bool replace)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var temporary = Path.Combine(Path.GetDirectoryName(destination), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(content, 0, content.Length);
                    stream.Flush(true);
                }
                if (replace && File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        // Explicit fresh scan: archive the complete v1 snapshot.
        internal string ArchiveAndClear(DateTime nowUtc)
        {
            RequireUtc(nowUtc);
            lock (Gate)
            {
                EnsureCurrent();
                if (segments.Count > 0) SaveSnapshot(new List<CatalogScanRecord>(), nowUtc);
                var suffix = "." + nowUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N") + ".bak";
                // Preserve detached chunks if earlier cleanup was interrupted.
                if (Directory.Exists(checkpointDirectory))
                    Directory.Move(checkpointDirectory, Path.Combine(Path.GetDirectoryName(path),
                        "scan-" + Guid.NewGuid().ToString("N").Substring(0, 12)));
                var archived = "";
                if (File.Exists(path))
                {
                    archived = path + suffix;
                    File.Move(path, archived);
                }
                ++persistenceRevision;
                LoadCurrent();
                return archived;
            }
        }
    }
}
