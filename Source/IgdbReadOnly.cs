using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SmartMetadataMatcher
{
    [DataContract]
    internal sealed class IgdbAuth
    {
        [DataMember(Name="access_token")] public string Token { get; set; }
    }
    [DataContract]
    internal sealed class IgdbPlatform
    {
        [DataMember(Name="id")] public long Id { get; set; }
        [DataMember(Name="name")] public string Name { get; set; }
    }
    [DataContract]
    internal sealed class IgdbAlias
    {
        [DataMember(Name="name")] public string Name { get; set; }
        [DataMember(Name="game")] public long GameId { get; set; }
    }
    [DataContract]
    internal sealed class IgdbExternalGame
    {
        [DataMember(Name="game")] public long GameId { get; set; }
        [DataMember(Name="external_game_source")] public long SourceId { get; set; }
        [DataMember(Name="uid")] public string Uid { get; set; }
    }
    [DataContract]
    internal sealed class IgdbMedia
    {
        [DataMember(Name="image_id")] public string ImageId { get; set; }
    }
    [DataContract]
    internal sealed class IgdbNamed
    {
        [DataMember(Name="name")] public string Name { get; set; }
    }
    [DataContract]
    internal sealed class IgdbCompanyRelation
    {
        [DataMember(Name="developer")] public bool Developer { get; set; }
        [DataMember(Name="publisher")] public bool Publisher { get; set; }
        [DataMember(Name="company")] public IgdbNamed Company { get; set; }
    }
    [DataContract]
    internal sealed class IgdbRelease
    {
        [DataMember(Name="date")] public long? Date { get; set; }
        [DataMember(Name="y")] public int? Year { get; set; }
        [DataMember(Name="platform")] public IgdbPlatform Platform { get; set; }
    }
    [DataContract]
    internal sealed class IgdbRecord
    {
        [DataMember(Name="id")] public long Id { get; set; }
        [DataMember(Name="name")] public string Name { get; set; }
        [DataMember(Name="first_release_date")] public long? FirstReleaseDate { get; set; }
        [DataMember(Name="summary")] public string Summary { get; set; }
        [DataMember(Name="platforms")] public List<IgdbPlatform> Platforms { get; set; }
        [DataMember(Name="alternative_names")] public List<IgdbAlias> Aliases { get; set; }
        [DataMember(Name="bundles")] public List<long> BundleIds { get; set; }
        [DataMember(Name="external_games")] public List<IgdbExternalGame> ExternalGames { get; set; }
        [DataMember(Name="cover")] public IgdbMedia Cover { get; set; }
        [DataMember(Name="screenshots")] public List<IgdbMedia> Screenshots { get; set; }
        [DataMember(Name="genres")] public List<IgdbNamed> Genres { get; set; }
        [DataMember(Name="involved_companies")] public List<IgdbCompanyRelation> InvolvedCompanies { get; set; }
        [DataMember(Name="collections")] public List<IgdbNamed> Collections { get; set; }
        [DataMember(Name="release_dates")] public List<IgdbRelease> ReleaseDates { get; set; }
        [DataMember(Name="game_type")] public long? GameTypeId { get; set; }
        [DataMember(Name="version_parent")] public long? VersionParentId { get; set; }
        [DataMember(Name="parent_game")] public long? ParentGameId { get; set; }
        [DataMember(Name="version_title")] public string VersionTitle { get; set; }
        [DataMember(Name="total_rating_count")] public int? TotalRatingCount { get; set; }
    }
    [DataContract]
    internal sealed class CatalogCredentialData
    {
        [DataMember] public string ClientId { get; set; }
        [DataMember] public string ClientSecret { get; set; }
    }

    internal sealed class CatalogCredentialStore
    {
        private readonly string path;
        internal CatalogCredentialStore(string pluginDataDir)
        {
            path = Path.Combine(pluginDataDir, "igdb-oauth-user.dpapi");
        }
        internal bool HasSavedCredentials { get { return File.Exists(path); } }
        internal CatalogCredentialData Load()
        {
            try
            {
                if (!File.Exists(path)) return new CatalogCredentialData();
                var encrypted = File.ReadAllBytes(path);
                var plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                using (var stream = new MemoryStream(plain))
                    return (CatalogCredentialData)new DataContractJsonSerializer(typeof(CatalogCredentialData)).ReadObject(stream);
            }
            catch (CryptographicException)
            {
                throw new InvalidOperationException("Saved IGDB credentials are inaccessible for this Windows account. Re-enter and save them.");
            }
        }
        internal void Save(string clientId, string clientSecret)
        {
            if (String.IsNullOrWhiteSpace(clientId) || String.IsNullOrWhiteSpace(clientSecret))
                throw new InvalidOperationException("Client ID and client secret are both required.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var record = new CatalogCredentialData { ClientId=clientId.Trim(), ClientSecret=clientSecret.Trim() };
            byte[] bytes;
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(CatalogCredentialData)).WriteObject(stream, record);
                bytes = stream.ToArray();
            }
            var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, encrypted);
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }

    // Only sanitized outcomes are returned to the WPF dialog; never propagate an
    // arbitrary HttpClient exception or provider response body to the UI.
    internal sealed class IgdbConnectionResult
    {
        internal bool Connected { get; private set; }
        internal string Message { get; private set; }
        private IgdbConnectionResult(bool connected,string message)
        { Connected=connected;Message=message; }
        internal static IgdbConnectionResult Success()
        { return new IgdbConnectionResult(true,"Connected to IGDB. Twitch credentials and read-only game lookup are working."); }
        internal static IgdbConnectionResult BadResponse()
        { return new IgdbConnectionResult(false,"The service returned an unexpected response. Try again later."); }
        internal static IgdbConnectionResult Network()
        { return new IgdbConnectionResult(false,"Could not contact Twitch/IGDB. Check your internet connection and firewall, then retry."); }
        internal static IgdbConnectionResult Timeout()
        { return new IgdbConnectionResult(false,"The connection timed out. Check network access and try again."); }
        internal static IgdbConnectionResult FromHttp(int status,bool oauth)
        {
            if(oauth && (status==400 || status==401 || status==403))
                return new IgdbConnectionResult(false,"Twitch rejected the Client ID or Client Secret. Verify both in the Twitch Developer Console.");
            if(!oauth && (status==401 || status==403))
                return new IgdbConnectionResult(false,"Twitch accepted the credentials, but IGDB denied game lookup (HTTP "+status+"). Check the application's IGDB access.");
            if(status==429)
                return new IgdbConnectionResult(false,"Twitch/IGDB is rate-limiting requests. Try again later.");
            if(status>=500)
                return new IgdbConnectionResult(false,"Twitch/IGDB is temporarily unavailable (HTTP "+status+"). Try again later.");
            return new IgdbConnectionResult(false,"Twitch/IGDB returned HTTP "+status+" during "+(oauth?"authentication":"game lookup")+". Check settings or try again later.");
        }
    }

    internal sealed class IgdbAuthenticationException : InvalidOperationException
    {
        internal int HttpStatus { get; private set; }
        internal IgdbAuthenticationException(int status)
            : base("Twitch authentication failed (HTTP "+status+"). Verify local credentials and app configuration.")
        { HttpStatus=status; }
    }

    // Fixed official endpoints only. Tokens stay in memory; secrets are never logged or exported.
    internal sealed class IgdbReadOnly : IDisposable
    {
        private readonly HttpClient http;
        private readonly string clientId;
        private readonly string secret;
        internal int DiscoveryRequests, ExactRequests, OAuthRequests, MediaRequests;
        internal int DiscoveryCacheHits, ReusedRivalDetails;
        internal long MediaMilliseconds, CommitMilliseconds;
        private string token;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long nextGameRequest;
        private const int RequestSpacingMilliseconds = 310;
        private const int MaximumRetryDelayMilliseconds = 30000;
        private const int MaximumResponseBytes = 8 * 1024 * 1024;
        // In-memory cache for this scan batch only; never persists user library titles.
        private const int LookupCacheCapacity = 64;
        private readonly Queue<string> cacheOrder = new Queue<string>();
        private readonly Dictionary<string,List<CatalogGame>> cache =
            new Dictionary<string,List<CatalogGame>>(StringComparer.Ordinal);
        internal IgdbReadOnly(string id, string secretValue)
            : this(id,secretValue,CreateEndpointHandler()) { }
        internal static HttpClientHandler CreateEndpointHandler()
        {
            // Keep authenticated requests and artwork reads on the intended endpoints.
            return new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false };
        }
        // Injected only for offline HTTP tests; production uses HttpClientHandler.
        internal IgdbReadOnly(string id,string secretValue,HttpMessageHandler handler)
        {
            clientId = (id ?? "").Trim();
            secret = (secretValue ?? "").Trim();
            if (clientId.Length == 0 || secret.Length == 0)
                throw new InvalidOperationException("Configure IGDB credentials first.");
            if(handler==null)throw new ArgumentNullException("handler");
            http = new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(25);
            http.MaxResponseContentBufferSize = MaximumResponseBytes;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }
        private void Remember(string key, List<CatalogGame> result)
        {
            if (cache.Count == LookupCacheCapacity)
                cache.Remove(cacheOrder.Dequeue());
            cache.Add(key, result);
            cacheOrder.Enqueue(key);
        }

        private sealed class GamesRequestException : InvalidOperationException
        {
            internal readonly int Status;
            internal GamesRequestException(string endpoint,int status)
                : base("IGDB /" + endpoint + " returned HTTP " + status.ToString(CultureInfo.InvariantCulture) + ".")
            { Status = status; }
        }

        // Classify only known provider/read failures, never an arbitrary application fault.
        internal static bool IsProviderReadFailure(Exception error)
        {
            return error is GamesRequestException || error is IgdbAuthenticationException ||
                error is TimeoutException || error is HttpRequestException || error is WebException ||
                error is SerializationException || error is InvalidDataException || error is IOException;
        }

        internal static string ReadFailureDescription(Exception error)
        {
            if (error is GamesRequestException || error is IgdbAuthenticationException || error is TimeoutException)
                return error.Message;
            if (error is SerializationException || error is InvalidDataException)
                return "IGDB returned incomplete or invalid data.";
            return "The provider connection did not complete.";
        }

        private static T Parse<T>(HttpContent content)
        {
            using (var stream = content.ReadAsStreamAsync().GetAwaiter().GetResult())
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }

        private HttpResponseMessage Send(HttpRequestMessage request, CancellationToken token)
        {
            try { return http.SendAsync(request, token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("The Twitch/IGDB request timed out. Check network access and try again.");
            }
        }

        private static void Wait(long milliseconds, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (milliseconds > 0 && token.WaitHandle.WaitOne((int)milliseconds))
                token.ThrowIfCancellationRequested();
        }

        private static long RetryDelay(HttpResponseMessage response, int attempt)
        {
            var header = response.Headers.RetryAfter;
            if (header == null) return 800 * attempt;
            var delay = header.Delta ?? (header.Date.GetValueOrDefault() - DateTimeOffset.UtcNow);
            return (long)Math.Max(800 * attempt, Math.Ceiling(delay.TotalMilliseconds));
        }

        private List<IgdbRecord> QueryGames(string query, CancellationToken ct, int attempts = 3)
        {
            return QueryCatalog<IgdbRecord>("games",query,ct,attempts);
        }

        // Only fixed IGDB endpoints call this helper. They share authentication,
        // pacing, response bounds and cancellation with ordinary title queries.
        private List<T> QueryCatalog<T>(string endpoint,string query,CancellationToken ct,int attempts=3)
        {
            bool refreshed = false;
            for (int attempt = 1; ; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                Authenticate(ct);
                Wait(nextGameRequest - clock.ElapsedMilliseconds, ct);
                long delay;
                using (var message = new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/"+endpoint))
                {
                    message.Headers.Add("Client-ID", clientId);
                    message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    message.Content = new StringContent(query, Encoding.UTF8, "text/plain");
                    nextGameRequest = clock.ElapsedMilliseconds + RequestSpacingMilliseconds;
                    if (query.StartsWith(ExactFields+"; where id =",StringComparison.Ordinal)) ExactRequests++;
                    else DiscoveryRequests++;
                    using (var response = Send(message, ct))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (response.IsSuccessStatusCode)
                        {
                            var records = Parse<List<T>>(response.Content);
                            ct.ThrowIfCancellationRequested();
                            if (records == null) throw new InvalidDataException("IGDB returned no result list.");
                            return records;
                        }
                        int status = (int)response.StatusCode;
                        if (status == 401 && !refreshed && attempt < attempts)
                        {
                            refreshed = true;
                            token = null;
                            continue;
                        }
                        if (attempt >= attempts || (status != 429 && status != 502 && status != 503 && status != 504))
                            throw new GamesRequestException(endpoint,status);
                        delay = RetryDelay(response, attempt);
                        if (delay > MaximumRetryDelayMilliseconds) throw new GamesRequestException(endpoint,status);
                    }
                }
                Wait(delay, ct);
            }
        }

        private void Authenticate(CancellationToken ct)
        {
            if (!String.IsNullOrEmpty(token)) return;
            var fields = new[] {
                new KeyValuePair<string,string>("client_id",clientId),
                new KeyValuePair<string,string>("client_secret",secret),
                new KeyValuePair<string,string>("grant_type","client_credentials")
            };
            using (var request = new HttpRequestMessage(HttpMethod.Post, "https://id.twitch.tv/oauth2/token"))
            {
                request.Content = new FormUrlEncodedContent(fields);
                OAuthRequests++;
                using (var response = Send(request, ct))
                {
                    if (!response.IsSuccessStatusCode)
                        throw new IgdbAuthenticationException((int)response.StatusCode);
                    var auth = Parse<IgdbAuth>(response.Content);
                    if (auth == null || String.IsNullOrWhiteSpace(auth.Token))
                        throw new InvalidDataException("Twitch returned no usable access token.");
                    token = auth.Token;
                }
            }
        }
        // Test a credential pair in memory. Never save it, log it or touch Playnite.
        // Do not equate OAuth success with permission to query the IGDB API.
        internal IgdbConnectionResult TestConnection(CancellationToken ct)
        {
            try
            {
                QueryGames("fields id; limit 1;", ct, attempts: 1);
                return IgdbConnectionResult.Success();
            }
            catch(GamesRequestException ex)
            { return IgdbConnectionResult.FromHttp(ex.Status,false); }
            catch(IgdbAuthenticationException ex)
            { return IgdbConnectionResult.FromHttp(ex.HttpStatus,true); }
            catch(OperationCanceledException) { throw; }
            catch(TimeoutException) { return IgdbConnectionResult.Timeout(); }
            catch(HttpRequestException)
            { return IgdbConnectionResult.Network(); }
            catch(WebException)
            { return IgdbConnectionResult.Network(); }
            catch(SerializationException)
            { return IgdbConnectionResult.BadResponse(); }
            catch(InvalidOperationException)
            { return IgdbConnectionResult.BadResponse(); }
            catch(InvalidDataException)
            { return IgdbConnectionResult.BadResponse(); }
            catch(IOException)
            { return IgdbConnectionResult.Network(); }
            catch(Exception)
            { return IgdbConnectionResult.BadResponse(); } // Never display raw provider/client exceptions.
        }

        private static int ReleaseYear(long? seconds)
        {
            if (!seconds.HasValue || seconds.Value <= 0) return 0;
            try { return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds.Value).Year; }
            catch (ArgumentOutOfRangeException) { return 0; }
        }

        private static int PlatformReleaseYear(IgdbRelease release)
        {
            if (release==null) return 0;
            int datedYear=ReleaseYear(release.Date);
            int year=release.Year ?? datedYear;
            return year>=1970 && year<=DateTime.UtcNow.Year+5 &&
                (release.Date.GetValueOrDefault()==0 || datedYear==year) ? year : 0;
        }
        // Reuse individual discovery queries across overlapping variant sets.
        // Imported identities always take the separate fresh exact-ID path.
        private List<CatalogGame> Lookup(string query, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(query)) return new List<CatalogGame>();
            List<CatalogGame> cached;
            if (cache.TryGetValue(query, out cached)) { DiscoveryCacheHits++; return cached; }
            var raw = QueryGames(query, ct);
            if (raw.Any(x => x == null || x.Id <= 0 || String.IsNullOrWhiteSpace(x.Name)) ||
                raw.Select(x => x.Id).Distinct().Count() != raw.Count)
                throw new InvalidDataException("Incomplete or duplicate IGDB discovery record.");
            var results = raw.Select(MapGame).ToList();
            Remember(query, results);
            return results;
        }

        internal bool DiscoveryTruncated { get { return truncatedDiscovery.Count>0; } }
        private readonly List<string> truncatedDiscovery = new List<string>();

        // Retry only saturated search variants, on the known target platform.
        // This is discovery, not a new identity or permission to write.
        internal bool RecoverTruncatedDiscovery(long[] platforms,List<CatalogGame> found,CancellationToken ct)
        {
            var filter=CatalogCore.PlatformFilter(platforms);
            if(filter.Length==0)return false;
            bool complete=true;
            foreach(var query in truncatedDiscovery)
            {
                const string limit="; limit 40;";
                if(!query.EndsWith(limit,StringComparison.Ordinal))return false;
                var scoped=query.Substring(0,query.Length-limit.Length)+
                    "; where platforms = "+filter+limit;
                var records=Lookup(scoped,ct);
                found.AddRange(records);
                complete &= ConsistentScope(records,platforms);
                if (records.Count<40) continue;
                if (records.Count>40) {complete=false;continue;}
                // A broad relevance cap is common for short and shared names.
                // Check one more page of the narrower query before giving up.
                var next=Lookup(scoped+" offset 40;",ct);
                found.AddRange(next);
                var seen=new HashSet<long>(records.Select(g=>g.Id));
                complete &= next.Count<40 && ConsistentScope(next,platforms) && next.All(g=>seen.Add(g.Id));
            }
            return complete;
        }

        private static bool ConsistentScope(IEnumerable<CatalogGame> rows,long[] targets)
        {
            return rows.All(g=>g.PlatformIds==null || g.PlatformIds.Count==0 ||
                CatalogCore.CoversPlatforms(g.PlatformIds,targets));
        }

        internal List<CatalogGame> SearchVariants(IEnumerable<string> titleVariants, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var queries = (titleVariants ?? Enumerable.Empty<string>()).Select(CatalogCore.BuildSingleQueryBody)
                .Where(q => !String.IsNullOrWhiteSpace(q)).Distinct(StringComparer.Ordinal).Take(4);
            truncatedDiscovery.Clear();
            var found=new List<CatalogGame>();
            foreach(var query in queries)
            {
                var records=Lookup(query,ct);
                if(records.Count>=40) truncatedDiscovery.Add(query);
                found.AddRange(records);
            }
            return found; // Preserve representations for the resolver to check before merging.
        }

        internal List<CatalogGame> InspectCandidateIds(IEnumerable<long> ids, CancellationToken ct, bool forDecision=false)
        {
            var selected = (ids ?? Enumerable.Empty<long>()).Distinct().OrderBy(id => id).ToList();
            if (selected.Count == 0) return new List<CatalogGame>();
            if (selected.Count > CatalogCandidateEvidence.MaxIds || selected.Any(id => id <= 0))
                throw new ArgumentException("Out-of-bounds IGDB candidate investigation");
            var query = IdentityFields+"; where id = (" +
                String.Join(",", selected.Select(id => id.ToString(CultureInfo.InvariantCulture))) +
                "); limit " + CatalogCandidateEvidence.MaxIds + ";";
            var requested = new HashSet<long>(selected);
            var found=Lookup(query, ct);
            if (forDecision && found.Any(game=>!requested.Contains(game.Id)))
                throw new InvalidDataException("IGDB returned unexpected candidate details.");
            return found.Where(g=>requested.Contains(g.Id)).ToList();
        }

        internal List<CatalogGame> SearchExactTitle(string title, CancellationToken ct)
        {
            bool complete;
            return SearchExactTitle(title, ct, out complete);
        }

        internal List<CatalogGame> SearchExactTitle(string title, CancellationToken ct, out bool complete)
        {
            var query = CatalogCore.BuildExactNameQueryBody(title);
            var raw = Lookup(query, ct);
            complete = !String.IsNullOrEmpty(query) && raw.Count < CatalogSmartResolver.MaxLookupResults;
            return raw.Where(game =>
                String.Equals((game.Name ?? "").Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }

        internal List<CatalogGame> SearchTitlePrefix(string title, long[] platforms, CancellationToken ct)
        {
            return Lookup(CatalogSmartResolver.BuildPrefixQuery(title, platforms), ct);
        }

        private const long SteamSourceId=1;
        internal List<long> FindSteamIdentities(uint appId,CancellationToken ct,out bool complete)
        {
            if (appId==0) throw new ArgumentException("Expected a Steam app ID.");
            string uid=appId.ToString(CultureInfo.InvariantCulture);
            var rows=QueryCatalog<IgdbExternalGame>("external_games","fields game,uid,external_game_source; where "+
                "external_game_source = 1 & uid = \""+uid+"\"; limit 12;",ct);
            complete=rows.Count<12 && rows.All(x=>x!=null && x.GameId>0 && x.SourceId==SteamSourceId && x.Uid==uid);
            return complete ? rows.Select(x=>x.GameId).Distinct().ToList() : new List<long>();
        }

        internal List<long> FindExactAliasIdentities(string title,CancellationToken ct,out bool complete)
        {
            string literal=CatalogCore.SafeTitleFilter(title);
            complete=false;
            if (literal.Length==0) return new List<long>();
            int limit=CatalogCandidateEvidence.MaxIds+1;
            var rows=QueryCatalog<IgdbAlias>("alternative_names","fields game,name; where name ~ \""+literal+
                "\"; limit "+limit.ToString(CultureInfo.InvariantCulture)+";",ct);
            complete=rows.Count<limit && rows.All(x=>x!=null && x.GameId>0 &&
                String.Equals(x.Name,literal,StringComparison.OrdinalIgnoreCase));
            return complete ? rows.Select(x=>x.GameId).Distinct().ToList() : new List<long>();
        }

        internal const string IdentityFields = "fields id,name,summary,platforms.id,platforms.name,alternative_names.name,"+
                "cover.image_id,screenshots.image_id,first_release_date," +
                "game_type,version_parent,parent_game,version_title,total_rating_count," +
            "release_dates.date,release_dates.y,release_dates.platform.id,bundles,"+
            "external_games.uid,external_games.external_game_source,involved_companies.company.name,"+
            "involved_companies.developer,involved_companies.publisher";
        private const string ExactFields = IdentityFields + ",genres.name,collections.name";
        internal const int ExactPageSize = 50;

        internal Dictionary<long,CatalogGame> FetchIdentities(IEnumerable<long> ids, CancellationToken ct)
        {
            return FetchPages(ids, ct, false);
        }

        internal Dictionary<long,CatalogGame> FetchExactPage(List<long> ids, CancellationToken ct)
        {
            if (ids.Count > ExactPageSize) throw new ArgumentException("Too many exact records in one page.");
            return FetchPages(ids, ct, true);
        }

        private Dictionary<long,CatalogGame> FetchPages(IEnumerable<long> ids, CancellationToken ct, bool metadata)
        {
            const int pageSize = ExactPageSize;
            ct.ThrowIfCancellationRequested();
            var requested = ids.Distinct().ToList();
            if (requested.Count > 1000 || requested.Any(id => id <= 0))
                throw new ArgumentException("Invalid exact IGDB identity selection.");
            var found = new Dictionary<long,CatalogGame>();
            for (int start = 0; start < requested.Count; start += pageSize)
            {
                var page = requested.Skip(start).Take(pageSize).ToList();
                var pageIds = new HashSet<long>(page);
                var fields = metadata ? ExactFields : "fields id,name,platforms.id,first_release_date,version_title";
                var query = fields + "; where id = (" +
                    String.Join(",", page.Select(id => id.ToString(CultureInfo.InvariantCulture))) +
                    "); limit " + page.Count.ToString(CultureInfo.InvariantCulture) + ";";
                foreach (var record in QueryGames(query, ct))
                {
                    if (record == null || !pageIds.Contains(record.Id) || found.ContainsKey(record.Id))
                        throw new InvalidDataException("IGDB returned an unexpected or duplicate identity.");
                    found.Add(record.Id, metadata ? MapExactGame(record) : MapGame(record));
                }
            }
            return found;
        }

        private static CatalogGame MapGame(IgdbRecord record)
        {
            var platforms = record.Platforms ?? new List<IgdbPlatform>();
            var credits=record.InvolvedCompanies ?? new List<IgdbCompanyRelation>();
            return new CatalogGame {
                Developers=credits.Any(c=>c==null || (c.Developer && !ValidName(c.Company))) ? new List<string>() :
                    ReadNames(credits.Where(c=>c.Developer).Select(c=>c.Company)),
                Publishers=credits.Any(c=>c==null || (c.Publisher && !ValidName(c.Company))) ? new List<string>() :
                    ReadNames(credits.Where(c=>c.Publisher).Select(c=>c.Company)),
                Id = record.Id, Name = record.Name, Summary = record.Summary,
                GameTypeId = record.GameTypeId, VersionParentId = record.VersionParentId,
                ParentGameId = record.ParentGameId, VersionTitle = record.VersionTitle,
                RatingCount = record.TotalRatingCount.GetValueOrDefault(),
                FirstReleaseYear = ReleaseYear(record.FirstReleaseDate),
                PlatformIds = platforms.Select(p => p==null ? 0 : p.Id).ToList(),
                Platforms = platforms.Where(p=>p!=null).Select(p=>p.Name).ToList(),
                Aliases = (record.Aliases ?? new List<IgdbAlias>()).Where(a => a != null).Select(a => a.Name).ToList(),
                BundleIds=record.BundleIds,
                SteamAppIds=(record.ExternalGames??new List<IgdbExternalGame>())
                    .Where(e=>e!=null && e.SourceId==SteamSourceId)
                    .Select(e=>{
                        uint id;
                        return UInt32.TryParse(e.Uid,NumberStyles.None,CultureInfo.InvariantCulture,out id) &&
                            e.Uid==id.ToString(CultureInfo.InvariantCulture) ? id : 0;
                    }).Where(id=>id>0).Distinct().ToList(),
                ReleaseDates = (record.ReleaseDates ?? new List<IgdbRelease>())
                    .Select(r => new CatalogRelease {
                        PlatformId = r==null || r.Platform==null ? 0 : r.Platform.Id, Year = PlatformReleaseYear(r)
                    }).ToList(),
                CoverImageId = record.Cover == null ? "" : record.Cover.ImageId,
                ScreenshotImageId = (record.Screenshots ?? new List<IgdbMedia>()).Where(x=>x!=null)
                    .Select(x=>x.ImageId).FirstOrDefault(MetadataPlan.SafeImageId) ?? ""
            };
        }

        private static bool ValidName(IgdbNamed value)
        {
            return value!=null && !String.IsNullOrWhiteSpace(value.Name) && value.Name.Trim().Length<=100 &&
                !value.Name.Any(Char.IsControl);
        }

        private static List<string> ReadNames(IEnumerable<IgdbNamed> values)
        {
            return (values ?? Enumerable.Empty<IgdbNamed>()).Where(ValidName)
                .Select(v=>v.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(16).ToList();
        }
        // Fetch the exact IGDB identity selected by the user, not another fuzzy result.
        internal CatalogGame FetchById(long igdbId, CancellationToken ct)
        {
            if (igdbId <= 0) throw new ArgumentException("Invalid IGDB identity");
            var query = ExactFields + "; where id = " + igdbId.ToString(CultureInfo.InvariantCulture) + "; limit 1;";
            var records=QueryGames(query,ct);
            if (records.Count==0) throw new InvalidOperationException("The selected IGDB ID no longer exists.");
            if (records.Count!=1 || records[0]==null || records[0].Id!=igdbId)
                throw new InvalidDataException("IGDB returned an unexpected or duplicate identity.");
            return MapExactGame(records[0]);
        }

        private static CatalogGame MapExactGame(IgdbRecord x)
        {
            var game = MapGame(x);
            game.Genres = ReadNames(x.Genres);
            game.SeriesNames = ReadNames(x.Collections);
            // Omitted relations in this exact projection are treated as empty.
            // A returned relation that cannot be interpreted is incomplete.
            bool badCover=x.Cover!=null && !MetadataPlan.SafeImageId(game.CoverImageId);
            var credits=x.InvolvedCompanies ?? new List<IgdbCompanyRelation>();
            game.IncompleteMetadataMask=CatalogEnrichmentNeeds.Mask(
                false,badCover,x.Screenshots!=null && x.Screenshots.Count>0 &&
                    !MetadataPlan.SafeImageId(game.ScreenshotImageId),badCover,
                false, // Scope release-data gaps to the requested platforms in WorkspaceFieldPlan.
                x.Genres!=null && x.Genres.Any(v=>!ValidName(v)),
                credits.Any(c=>c==null || c.Developer && !ValidName(c.Company)),
                credits.Any(c=>c==null || c.Publisher && !ValidName(c.Company)),
                x.Collections!=null && x.Collections.Any(v=>!ValidName(v)));
            return game;
        }

        // Only approved IGDB image size presets; no untrusted hosts or arbitrary URLs.
        internal byte[] DownloadCover(string imageId, CancellationToken ct)
        {
            return DownloadImage(imageId,"t_cover_big_2x",ct);
        }
        internal byte[] DownloadIcon(string imageId, CancellationToken ct)
        {
            return DownloadImage(imageId,"t_thumb",ct);
        }
        internal byte[] DownloadBackground(string imageId, CancellationToken ct)
        {
            return DownloadImage(imageId,"t_screenshot_huge",ct);
        }
        private byte[] DownloadImage(string imageId,string size,CancellationToken ct)
        {
            if (size!="t_cover_big_2x" && size!="t_thumb" && size!="t_screenshot_huge")
                throw new InvalidOperationException("Unsupported IGDB image preset.");
            if (!MetadataPlan.SafeImageId(imageId))
                throw new InvalidOperationException("IGDB returned an invalid cover image ID.");
            var uri = "https://images.igdb.com/igdb/image/upload/" + size + "/" + imageId + ".jpg";
            MediaRequests++;
            using (var response = http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct)
                .GetAwaiter().GetResult())
            {
                if (!response.IsSuccessStatusCode)
                    throw new ArtworkUnavailableException("IGDB artwork download failed (HTTP " +
                        (int)response.StatusCode + ").");
                var mediaType=response.Content.Headers.ContentType;
                if (mediaType == null || !String.Equals(mediaType.MediaType,"image/jpeg",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("IGDB cover response is not JPEG.");
                if (response.Content.Headers.ContentLength.HasValue &&
                    response.Content.Headers.ContentLength.Value > 8*1024*1024)
                    throw new InvalidDataException("IGDB cover exceeds 8 MB safety limit.");
                using (var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var output = new MemoryStream())
                {
                    var buffer=new byte[8192];
                    int read;
                    while ((read=stream.ReadAsync(buffer,0,buffer.Length,ct).GetAwaiter().GetResult())>0)
                    {
                        if (output.Length+read > 8*1024*1024)
                            throw new InvalidDataException("IGDB cover exceeded the 8 MB limit.");
                        output.Write(buffer,0,read);
                    }
                    var bytes=output.ToArray();
                    if (!MetadataPlan.LooksLikeJpeg(bytes))
                        throw new InvalidDataException("Downloaded image failed JPEG signature validation.");
                    return bytes;
                }
            }
        }
        public void Dispose() { http.Dispose(); }
    }
}
