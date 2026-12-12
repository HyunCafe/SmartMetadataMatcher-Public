using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SmartMetadataMatcher
{
    // Evidence-based resolver for freshly searched titles only. Scores below are
    // relative ordering points, NEVER calibrated correctness percentages.
    // Neither this class nor the scan writes Playnite metadata.
    internal static class CatalogSmartResolver
    {
        internal static CatalogMatch ResolveWithExactFallback(CatalogInput input,
            List<CatalogGame> found,IgdbReadOnly client,CancellationToken token,
            List<CatalogGame> reviewPool=null)
        {
            var all=reviewPool??new List<CatalogGame>();
            all.AddRange(found??new List<CatalogGame>());
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            var platforms=CatalogCore.TargetPlatforms(input);
            if (platforms.Length==0)
                return Limited(CatalogCore.Choose(input,found),"Playnite platform mapping could not be established.");
            try
            {
                List<CatalogGame> exactTitle;
                var result=ResolveByTitle(input,found,all,client,token,title,platforms,out exactTitle);
                if (CatalogCore.CanAutoPlan(result) && NeedsPlatformEditionCheck(title,result.Game,platforms))
                {
                    // A later port on the requested platform may coexist with a native edition.
                    // Search the catalog spelling as well (e.g. Roman versus Arabic installment).
                    var releases=client.SearchTitlePrefix(result.Game.Name,platforms,token);
                    if (!CompletePrefix(releases,platforms))
                        return Limited(result,"The platform release family could not be checked completely.");
                    // A prefix query can return only longer names. Corroborate the base ID
                    // in the exact-name endpoint when it was absent from the prefix page.
                    if (!releases.Any(g=>g.Id==result.Game.Id))
                    {
                        bool exactComplete;
                        var canonical=client.SearchExactTitle(result.Game.Name,token,out exactComplete);
                        if (!exactComplete || !canonical.Any(g=>g.Id==result.Game.Id))
                            return Limited(result,"The base release could not be corroborated by its catalog title.");
                        releases.AddRange(canonical.Where(g=>!KnownPlatforms(g) || CatalogCore.CoversPlatforms(g.PlatformIds,platforms)));
                    }
                    all.AddRange(releases);
                    if (HasConflictingRepresentations(input,all))
                        return Limited(result,"Provider records disagree on the platform release family.");
                    var peers=MergeCandidates(releases.Concat(new[]{result.Game})).Where(g=>g.Id!=result.Game.Id &&
                        PlatformEditionRival(result.Game,g,platforms)).ToList();
                    if (peers.Count>0)
                    {
                        result.PlausibleCandidates=new[]{result.Game}.Concat(peers).ToList();
                        result.ReviewLeads=result.PlausibleCandidates.Take(8).ToList();
                        result.CandidateScopeChecked=true;
                        result.SmartAutoEvidence=false;
                        result.MatchStatus="Review";
                        result.Reason="Multiple releases share this title on the requested platform. Check the edition you own.";
                    }
                }
                // A unique title can still refer to a different Steam product.
                // Check official Windows library IDs before accepting the title path.
                bool checkProduct=SteamProductScope(input,platforms);
                if (!checkProduct && CatalogCore.CanAutoPlan(result)) return result;
                bool baseTitle=!CatalogCore.HasNonBaseEditionQualifier(title) && !CatalogCore.IsTestingOnly(title);

                long steamReleaseId=0;
                if (baseTitle && checkProduct)
                {
                    bool complete;
                    var ids=client.FindSteamIdentities(input.SteamAppId,token,out complete);
                    if (!complete) return Limited(result,"Steam product links could not be checked.");
                    if (ids.Count>1)
                    {
                        result.CandidateScopeChecked=false;
                        result.LookupLimited=false;
                        result.MatchStatus="Review";
                        return NeedsReview(result,"This Steam product is linked to multiple IGDB identities.");
                    }
                    if (all.Any(g=>g!=null && HasSteamLink(input,g) && !ids.Contains(g.Id)))
                        return Limited(result,"The catalog and Steam product links disagree.");
                    // A complete exact-title hit can already corroborate this link.
                    // The write path still requires its separate live exact-ID read.
                    if (ids.Count==1 && CatalogCore.CanAutoPlan(result) && result.Game.Id==ids[0] &&
                        HasSteamLink(input,result.Game) && exactTitle.Any(g=>g.Id==ids[0] && HasSteamLink(input,g)))
                        return result;
                    if (ids.Count==1)
                    {
                        var linked=client.InspectCandidateIds(ids,token,true).SingleOrDefault();
                        if (linked==null || !HasSteamLink(input,linked))
                            return Limited(result,"The IGDB game did not corroborate the Steam product link.");
                        all.Add(linked);
                        if (HasConflictingRepresentations(input,all.Where(g=>g.Id==linked.Id)))
                            return Limited(result,"The linked Steam game has conflicting catalog evidence.");
                        if (SteamLinkedTitleCompatible(input,linked,title))
                            return new CatalogMatch {Input=input,Game=linked,MatchStatus="Strong candidate",
                                PlatformMatches=true,StructuredPlatformEvidence=true,SmartAutoEvidence=true,
                                CandidatesFound=result.CandidatesFound,Reason="Unique Steam product link and exact title or catalog alias; live ID preflight required"};
                        // A store can use the original title for a separate platform edition.
                        // Keep the linked ID binding while checking its catalog lineage.
                        steamReleaseId=linked.Id;
                    }
                }

                if (checkProduct && steamReleaseId==0 && CatalogCore.CanAutoPlan(result)) return result;
                var component=CollectionTitle.Match(title);
                if (baseTitle && steamReleaseId==0 && component.Success)
                {
                    var collection=ResolveCollectionMember(input,result,all,client,token,component);
                    if (collection!=null) return collection;
                }

                // Search the provider's recorded alternate titles only when the
                // ordinary resolver could find no plausible identity. The linked
                // game must return that same alias in its own identity projection.
                if (result.CandidateScopeChecked && result.PlausibleCandidates!=null && result.PlausibleCandidates.Count==0 &&
                    CatalogCore.SafeTitleFilter(title).Length>0)
                {
                    bool complete;
                    var ids=client.FindExactAliasIdentities(title,token,out complete);
                    if (!complete) return Limited(result,"The exact alternate-title search was incomplete.");
                    if (ids.Count>0)
                    {
                        var linked=client.InspectCandidateIds(ids,token,true);
                        if (linked.Count!=ids.Count || linked.Any(g=>!HasExactAlias(title,g)))
                            return Limited(result,"The linked catalog games did not corroborate every alias.");
                        all.AddRange(linked);
                        var preliminary=CatalogCore.Choose(input,MergeCandidates(all));
                        var withAliases=Resolve(input,all,preliminary,true);
                        if (!CatalogCore.CanAutoPlan(withAliases) && linked.Any(g=>
                            CatalogCore.CoversPlatforms(g.PlatformIds,platforms) && IsPlausible(input,g,platforms)))
                            withAliases.MatchStatus="Review";
                        if (steamReleaseId==0 || withAliases.Game==null || withAliases.Game.Id==steamReleaseId)
                            result=withAliases;
                    }
                }
                if (baseTitle && !CatalogCore.CanAutoPlan(result))
                {
                    var platformRelease=ResolvePlatformRelease(input,result,all,exactTitle,title,platforms,steamReleaseId);
                    if (platformRelease!=null) return platformRelease;
                }
                if (steamReleaseId>0)
                {
                    if (CatalogCore.CanAutoPlan(result) && result.Game.Id==steamReleaseId) return result;
                    result.CandidateScopeChecked=false;
                    result.MatchStatus="Review";
                    return NeedsReview(result,"The linked Steam product conflicts with title, platform or edition evidence.");
                }
                if (result.CandidateScopeChecked && !CatalogCore.CanAutoPlan(result) &&
                    result.PlausibleCandidates.Count==0 && NoCompatibleLead(input,all))
                {
                    var lead=CatalogCore.DiscoveryTitle(input.Name,input.Platform);
                    if (!String.Equals(lead,title,StringComparison.OrdinalIgnoreCase))
                    {
                        if (BuildPrefixQuery(lead,platforms).Length==0)
                            return Limited(result,"The derived search title could not be checked.");
                        bool complete;
                        var ids=client.FindExactAliasIdentities(lead,token,out complete);
                        if (!complete) return Limited(result,"The derived alternate-title check was incomplete.");
                        if (ids.Count>0)
                        {
                            var linked=client.InspectCandidateIds(ids,token,true);
                            if (linked.Count!=ids.Count || linked.Any(g=>!HasExactAlias(lead,g)))
                                return Limited(result,"The linked games did not corroborate the derived alternate title.");
                            all.AddRange(linked);
                        }
                        var derived=new CatalogInput {Name=lead,Platform=input.Platform,TargetPlatformIds=platforms};
                        result.ReviewLeads=ReviewLeads(input,all);
                        if (!NoCompatibleLead(derived,all)) return result;
                    }
                    result.NoCompatibleMatch=true;
                    result.MatchStatus="Unmatched";
                    result.Game=null;
                    result.SmartAutoEvidence=false;
                    result.Reason+="; No compatible catalog record in the completed title, platform and alternate-title checks.";
                }
                return result;
            }
            catch (Exception ex)
            {
                if (!IgdbReadOnly.IsProviderReadFailure(ex)) throw;
                var incomplete=Limited(CatalogCore.Choose(input,MergeCandidates(all)),
                    "Candidate discovery incomplete. "+IgdbReadOnly.ReadFailureDescription(ex));
                incomplete.ProviderCheckIncomplete=true;
                return incomplete;
            }
        }

        private static CatalogMatch ResolvePlatformRelease(CatalogInput input,CatalogMatch current,
            List<CatalogGame> all,List<CatalogGame> exactTitle,string title,long[] platforms,long steamReleaseId)
        {
            if (!current.CandidateScopeChecked || current.LookupLimited || current.ProviderCheckIncomplete ||
                current.PlausibleCandidates==null || current.PlausibleCandidates.Count!=0 || exactTitle.Count!=1)
                return null;
            var original=exactTitle[0];
            if (original.GameTypeId!=0 || original.ParentGameId.GetValueOrDefault()>0 ||
                original.VersionParentId.GetValueOrDefault()>0 || !KnownPlatforms(original) ||
                original.PlatformIds.Intersect(platforms).Any() ||
                all.Any(g=>g.Id==original.Id && (!KnownPlatforms(g) || g.PlatformIds.Intersect(platforms).Any() ||
                    g.GameTypeId!=original.GameTypeId || !String.Equals(g.Name,original.Name,StringComparison.OrdinalIgnoreCase))))
                return null;

            var ids=all.Where(g=>g.Id!=original.Id && PlatformEditionRival(original,g,platforms))
                .Select(g=>g.Id).Distinct().ToList();
            if (ids.Count!=1 || (steamReleaseId>0 && ids[0]!=steamReleaseId)) return null;
            var family=all.Where(g=>g.Id==ids[0]).ToList();
            // Every observation of the release must confirm the same relationship.
            if (family.Any(g=>!CatalogCore.CoversPlatforms(g.PlatformIds,platforms) ||
                !MatchesLinkedPlatformRelease(title,g,original.Id))) return null;
            var exactFamilyInput=new CatalogInput {Name=family[0].Name,Platform=input.Platform,TargetPlatformIds=platforms};
            if (HasConflictingRepresentations(exactFamilyInput,family)) return null;
            var release=MergeCandidates(family).Single();
            var year=input.LocalReleaseYear;
            if (year>=1970 && !input.LocalReleaseFromMatcher && steamReleaseId==0 &&
                year!=original.FirstReleaseYear &&
                !(original.ReleaseDates??new List<CatalogRelease>()).Any(r=>r!=null && r.PlatformId>0 && r.Year==year) &&
                !platforms.Any(p=>PlatformYears(release,p).Contains(year)))
                return null;

            return new CatalogMatch {Input=input,Game=release,BaseReleaseId=original.Id,MatchStatus="Strong candidate",
                StructuredPlatformEvidence=true,PlatformMatches=true,SmartAutoEvidence=true,
                CandidateScopeChecked=true,PlausibleCandidates=new List<CatalogGame>{release},
                CandidatesFound=current.CandidatesFound,
                Reason="One catalog-linked edition for the requested platform; the original is listed on other platforms."};
        }

        private static bool MatchesLinkedPlatformRelease(string title,CatalogGame release,long baseReleaseId)
        {
            if (baseReleaseId<=0 || release.Id==baseReleaseId || release.ParentGameId!=baseReleaseId ||
                (release.GameTypeId!=9 && release.GameTypeId!=10 && release.GameTypeId!=11) ||
                (release.VersionParentId.GetValueOrDefault()>0 && release.VersionParentId!=baseReleaseId) ||
                !IsPlayable(release,3,release.Name))
                return false;
            // A parent link cannot explain away an added installment number.
            return RelatedEditionName(title,release.Name) && NumericIdentityCompatible(Tokens(title),Tokens(release.Name));
        }

        private static readonly Regex CollectionTitle = new Regex(@"^(?<bundle>.+?)\s+[-–—]\s+(?<member>.+)$",
            RegexOptions.CultureInvariant);

        private static CatalogMatch ResolveCollectionMember(CatalogInput input,CatalogMatch original,
            List<CatalogGame> discovered,IgdbReadOnly client,CancellationToken token,Match component)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            var bundleName=component.Groups["bundle"].Value;
            var memberName=component.Groups["member"].Value;
            var observed=discovered.Where(g=>g!=null && g.GameTypeId==3 && CatalogCore.CoversPlatforms(g.PlatformIds,platforms) &&
                String.Equals(g.Name,bundleName,StringComparison.OrdinalIgnoreCase)).ToList();
            if (observed.Count==0) return null;

            bool complete;
            var members=client.SearchExactTitle(memberName,token,out complete);
            if (!complete) return Limited(original,"The collection member search was incomplete.");
            var linked=members.Where(g=>CatalogCore.CoversPlatforms(g.PlatformIds,platforms) &&
                IsPlayable(g,3,memberName) && observed.Any(pack=>g.Id!=pack.Id && g.BundleIds!=null &&
                    g.BundleIds.Contains(pack.Id))).ToList();
            if (linked.Count==0) return null;
            var review=new CatalogMatch {Input=input,MatchStatus="Review",
                Game=linked.Count==1 ? linked[0] : null,ReviewLeads=linked.Take(8).ToList(),
                CandidatesFound=original.CandidatesFound,
                Reason="Exact catalog member linked to this collection. Confirm the intended release."};
            discovered.AddRange(linked);
            if (original.LookupLimited || original.ProviderCheckIncomplete)
                return Limited(review,"The full-name rival search was incomplete.");
            if (!original.CandidateScopeChecked || linked.Count!=1 ||
                original.PlausibleCandidates.Any(g=>!observed.Any(pack=>pack.Id==g.Id)))
                return review;

            var member=linked[0];
            var bundles=client.SearchExactTitle(bundleName,token,out complete);
            if (!complete) return Limited(review,"The named collection search was incomplete.");
            var compatibleBundles=bundles.Where(g=>(!KnownType(g) || g.GameTypeId==3) &&
                (!KnownPlatforms(g) || CatalogCore.CoversPlatforms(g.PlatformIds,platforms))).ToList();
            if (compatibleBundles.Count!=1) return review;
            var bundle=compatibleBundles[0];
            if (bundle.GameTypeId!=3 || !CatalogCore.CoversPlatforms(bundle.PlatformIds,platforms) ||
                !observed.Any(g=>g.Id==bundle.Id) || !LiveIdentityCompatible(input,member,collectionId:bundle.Id))
                return review;
            var bundleContext=new CatalogInput {Name=bundleName,Platform=input.Platform,TargetPlatformIds=platforms};
            if (HasConflictingRepresentations(bundleContext,discovered.Concat(bundles)))
                return Limited(review,"The catalog disagrees about the named collection.");

            if (BuildPrefixQuery(memberName,platforms).Length==0) return review;
            var prefix=client.SearchTitlePrefix(memberName,platforms,token);
            if (!CompletePrefix(prefix,platforms))
                return Limited(review,"The collection member's platform editions could not be checked completely.");
            var memberContext=new CatalogInput {Name=memberName,Platform=input.Platform,TargetPlatformIds=platforms};
            var family=members.Concat(prefix).Concat(discovered).Where(g=>g!=null).ToList();
            var aliasIds=client.FindExactAliasIdentities(memberName,token,out complete);
            if (!complete) return Limited(review,"The collection member's alternate titles could not be checked completely.");
            if (aliasIds.Count>0)
            {
                var aliases=client.InspectCandidateIds(aliasIds,token,true);
                if (aliases.Count!=aliasIds.Count || aliases.Any(g=>!HasExactAlias(memberName,g)))
                    return Limited(review,"The catalog did not corroborate every collection member alias.");
                family.AddRange(aliases);
            }
            if (HasConflictingRepresentations(memberContext,family) ||
                family.Any(g=>g.Id==member.Id && g.BundleIds!=null && !g.BundleIds.Contains(bundle.Id)))
                return Limited(review,"The catalog disagrees about the collection member.");
            var rivals=MergeCandidates(family.Where(g=>g.Id!=member.Id && g.Id!=bundle.Id &&
                (PlatformEditionRival(member,g,platforms) || HasExactAlias(memberName,g) &&
                    (!KnownPlatforms(g) || CatalogCore.CoversPlatforms(g.PlatformIds,platforms)) &&
                    (!KnownType(g) || IsPlayable(g,3,memberName))))).ToList();
            if (rivals.Count>0)
            {
                review.ReviewLeads=new[]{member}.Concat(rivals).Take(8).ToList();
                review.Reason="More than one plausible release fits the collection member. Confirm the intended release.";
                return review;
            }
            return new CatalogMatch {Input=input,Game=member,CollectionId=bundle.Id,
                MatchStatus="Strong candidate",StructuredPlatformEvidence=true,PlatformMatches=true,
                SmartAutoEvidence=true,CandidateScopeChecked=true,PlausibleCandidates=new List<CatalogGame>{member},
                CandidatesFound=family.Select(g=>g.Id).Distinct().Count(),
                Reason="One exact playable member of the named collection on the selected platform after rival checks."};
        }

        private static CatalogMatch ResolveByTitle(CatalogInput input,List<CatalogGame> found,List<CatalogGame> all,
            IgdbReadOnly client,CancellationToken token,string title,long[] platforms,out List<CatalogGame> exactTitle)
        {
            exactTitle=new List<CatalogGame>();
            var original=CatalogCore.Choose(input,found);
            bool saturated=client.DiscoveryTruncated;
            bool scopedComplete=!saturated || client.RecoverTruncatedDiscovery(platforms,all,token);
            var lead=CatalogCore.DiscoveryTitle(input.Name,input.Platform);
            if (!String.Equals(title,lead,StringComparison.OrdinalIgnoreCase) && !CatalogCore.CanAutoPlan(original) &&
                BuildPrefixQuery(lead,platforms).Length>0)
            {
                var leads=client.SearchTitlePrefix(lead,platforms,token);
                all.AddRange(leads);
                scopedComplete &= CompletePrefix(leads,platforms);
            }
            // A title before a subtitle separator can recover catalog
            // entries whose canonical name omits the subtitle.
            if (all.Count==0)
            {
                var subtitle=Regex.Match(lead,@"^(?<head>.+?)\s+[-–—]\s+\S");
                if (subtitle.Success && BuildPrefixQuery(subtitle.Groups["head"].Value,platforms).Length>0)
                {
                    var leads=client.SearchTitlePrefix(subtitle.Groups["head"].Value,platforms,token);
                    all.AddRange(leads);
                    scopedComplete &= CompletePrefix(leads,platforms);
                }
            }
            string regional=CatalogCore.RegionBaseTitle(input.Name,input.Platform);
            if (regional!=title && input.LocalReleaseYear>=1970 && !input.LocalReleaseFromMatcher)
            {
                bool regionalComplete;
                all.AddRange(client.SearchExactTitle(regional,token,out regionalComplete));
                var regionalRivals=client.SearchTitlePrefix(regional,platforms,token);
                all.AddRange(regionalRivals);
                if (!regionalComplete || BuildPrefixQuery(regional,platforms).Length==0 || !CompletePrefix(regionalRivals,platforms))
                    return Limited(original,"The region-tagged title's rival search was incomplete.");
                bool aliasComplete;
                var aliasIds=client.FindExactAliasIdentities(regional,token,out aliasComplete);
                if (!aliasComplete) return Limited(original,"The regional alternate-title check was incomplete.");
                if (aliasIds.Count>0)
                {
                    var linked=client.InspectCandidateIds(aliasIds,token,true);
                    if (linked.Count!=aliasIds.Count || linked.Any(g=>!HasExactAlias(regional,g)))
                        return Limited(original,"The regional alternate-title links could not be verified.");
                    all.AddRange(linked);
                }
            }
            bool exactComplete;
            var exact=client.SearchExactTitle(title,token,out exactComplete);
            exactTitle=exact;
            all.AddRange(exact);
            if (!exactComplete)
                return Limited(CatalogCore.Choose(input,MergeCandidates(all)),"Exact rival search was unavailable or truncated.");
            if (original.Game!=null && String.Equals(original.Game.Name,title,StringComparison.OrdinalIgnoreCase) &&
                !exact.Any(g=>g.Id==original.Game.Id))
                return Limited(original,"Exact search did not corroborate the discovery record.");

            // Preserve the two-request path for ordinary exact titles.
            // The same all-rival assessment runs here and after evidence acquisition.
            if (!saturated && scopedComplete && exact.Any(g=>String.Equals(g.Name,title,StringComparison.OrdinalIgnoreCase)))
            {
                var fast=Resolve(input,all,CatalogCore.Choose(input,MergeCandidates(all)),true);
                if (CatalogCore.CanAutoPlan(fast) && String.Equals(fast.Game.Name,title,StringComparison.OrdinalIgnoreCase) &&
                    exact.Any(g=>g.Id==fast.Game.Id))
                    return fast;
            }

            var prefix=client.SearchTitlePrefix(title,platforms,token);
            all.AddRange(prefix);
            if (prefix.Any(g=>String.Equals(g.Name,title,StringComparison.OrdinalIgnoreCase) &&
                !exact.Any(e=>e.Id==g.Id)))
                return Limited(CatalogCore.Choose(input,MergeCandidates(all)),"Canonical and prefix results disagree.");
            bool complete=scopedComplete && BuildPrefixQuery(title,platforms).Length>0 &&
                CompletePrefix(prefix,platforms);
            var preliminary=CatalogCore.Choose(input,MergeCandidates(all));
            if (!complete) return Limited(preliminary,"Rival results were incomplete.");

            var plausible=MergeCandidates(all).Where(g=>IsPlausible(input,g,platforms)).ToList();
            var missing=plausible.Where(g=>NeedsFacts(g,platforms,plausible.Count>1)).Select(g=>g.Id)
                .OrderBy(id=>id).ToList();
            List<CatalogGame> details=null;
            if (missing.Count>0 && missing.Count<=CatalogCandidateEvidence.MaxIds)
            {
                // An exact response may fill a gap. Keep the original rows
                // so contradictory known facts cannot disappear in the merge.
                details=client.InspectCandidateIds(missing,token,true);
                all.AddRange(details);
                preliminary=CatalogCore.Choose(input,MergeCandidates(all));
            }
            var result=Resolve(input,all,preliminary,true);
            if (result.MatchStatus=="Review" && plausible.Count>0)
            {
                if (details!=null)
                    result.Reason+="; "+CatalogCandidateEvidence.Describe(input,plausible,missing,details);
                else if (missing.Count==0)
                {
                    client.ReusedRivalDetails++;
                    var ids=CatalogCandidateEvidence.SelectIds(input,plausible,result.Game==null?0:result.Game.Id);
                    result.Reason+="; "+CatalogCandidateEvidence.Describe(input,plausible,ids,
                        plausible.Where(g=>ids.Contains(g.Id)),true);
                }
            }
            return result;
        }

        private static bool NeedsPlatformEditionCheck(string title,CatalogGame winner,long[] platforms)
        {
            return winner!=null && (winner.GameTypeId==9 || winner.GameTypeId==11) &&
                winner.FirstReleaseYear>0 && winner.PlatformIds!=null && winner.PlatformIds.Except(platforms).Any() &&
                EqualTokens(Tokens(title),Tokens(winner.Name)) && platforms.All(p=>{
                    var years=PlatformYears(winner,p);
                    return years.Count>0 && years.Min()>winner.FirstReleaseYear;
                });
        }

        internal static bool PlatformEditionRival(CatalogGame winner,CatalogGame candidate,long[] platforms)
        {
            if (KnownPlatforms(candidate) && !CatalogCore.CoversPlatforms(candidate.PlatformIds,platforms)) return false;
            if (KnownType(candidate) && !IsPlayable(candidate,3,candidate.Name)) return false;
            return RelatedEditionName(winner.Name,candidate.Name);
        }

        private static bool RelatedEditionName(string title,string candidateTitle)
        {
            var canonical=Tokens(title);
            if (EqualTokens(canonical,Tokens(candidateTitle))) return true;
            var edition=Regex.Match(candidateTitle??"", @"^(?<base>.+?)(?:\s*[:–—]\s*|\s+-\s+)(?<edition>.+)$");
            return edition.Success && EqualTokens(canonical,Tokens(edition.Groups["base"].Value)) &&
                Regex.IsMatch(edition.Groups["edition"].Value,@"\b(edition|remaster(?:ed)?|remake)\b",RegexOptions.IgnoreCase);
        }

        private static bool CompletePrefix(List<CatalogGame> games,long[] platforms)
        {
            // Sparse rows may be investigated; a known incompatible row means
            // the scoped filter did not honor the requested platform predicate.
            return games.Count<MaxLookupResults &&
                games.All(g=>!KnownPlatforms(g) || CatalogCore.CoversPlatforms(g.PlatformIds,platforms));
        }

        private static CatalogMatch NeedsReview(CatalogMatch match, string reason)
        {
            if (match.Game != null) match.MatchStatus = "Review";
            match.SmartAutoEvidence = false;
            match.Reason += "; " + reason;
            return match;
        }

        private static CatalogMatch Limited(CatalogMatch match,string reason)
        {
            match.LookupLimited=true;
            match.CandidateScopeChecked=false;
            return NeedsReview(match,reason);
        }

        internal const int MaxLookupResults = 101; // 100 plus sentinel for truncation.
        private sealed class Ranked
        {
            internal CatalogGame Game;
            internal int Kind; // 3 canonical, 2 related alias, 1 unique incomplete subtitle.

        }
        private static readonly Regex Words = new Regex(@"[\p{L}\p{N}]+",RegexOptions.Compiled);
        // Only normalize numerals as *game ordinals*. An English pronoun I,
        // Mega Man X (a separate franchise), and generic words such as One
        // must not become numeric evidence for a different title.
        private static readonly Dictionary<string,string> Roman = new Dictionary<string,string> {
            {"i","1"},{"ii","2"},{"iii","3"},{"iv","4"},{"v","5"},
            {"vi","6"},{"vii","7"},{"viii","8"},{"ix","9"},{"x","10"},
            {"xi","11"},{"xii","12"},{"xiii","13"},{"xiv","14"},{"xv","15"},
            {"xvi","16"},{"xvii","17"},{"xviii","18"},{"xix","19"},{"xx","20"}
        };
        private static readonly Dictionary<string,string> NumberWords = new Dictionary<string,string> {
            {"one","1"},{"two","2"},{"three","3"},{"four","4"},
            {"five","5"},{"six","6"},{"seven","7"},{"eight","8"},
            {"nine","9"},{"ten","10"}
        };
        private static readonly HashSet<string> OrdinalLabels = new HashSet<string>(StringComparer.Ordinal) {
            "chapter", "episode", "part", "book", "volume", "vol", "season", "act"
        };
        private static bool OrdinalContext(List<string> tokens,int index)
        {
            return index>0 && OrdinalLabels.Contains(tokens[index-1]);
        }
        private static bool IsSingleRomanOrdinal(List<string> tokens,int index)
        {
            if(OrdinalContext(tokens,index))return true;
            // Standalone trailing I in e.g. 'Game I' can denote an installment;
            // connector words guard commonplace pronoun uses ('You and I').
            if(tokens[index]=="i" && index==tokens.Count-1 && index>0 &&
               !new[]{"and","or","with","that","if","when","but","as"}
                    .Contains(tokens[index-1]))return true;
            return false;
        }
        private static bool IsNumberToken(string token)
        {return token.Length>0 && token.All(Char.IsDigit);}
        internal static List<string> Tokens(string title)
        {
            var b=new StringBuilder();
            // Japanese voicing marks distinguish words. Recompose them before tokenization.
            var folded=new string((title??"").Normalize(NormalizationForm.FormD).Where(c=>
                c=='\u3099' || c=='\u309a' || CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)
                .ToArray()).Normalize(NormalizationForm.FormC);
            foreach(var c in folded)
            {
                // Plus is part of some official edition identities (Ys I & II
                // Chronicles+, N++), not interchangeable punctuation.
                if(c=='+'){b.Append(" plus ");continue;}
                if(c=='&'){b.Append(" and ");continue;}
                b.Append(Char.IsLetterOrDigit(c)?Char.ToLowerInvariant(c):' ');
            }
            var values=Words.Matches(b.ToString()).Cast<Match>()
                .Select(x=>x.Value).ToList();
            // Detect ordinal *positions* using original tokens. Never convert
            // the English pronoun I in a running sentence or an isolated X.
            var original=values.ToList();
            for(int i=1;i<values.Count;i++)
            {
                string converted;
                if(Roman.TryGetValue(original[i],out converted))
                {
                    // I / V / X are ordinary letters and franchise labels too.
                    if(original[i].Length==1 && !IsSingleRomanOrdinal(original,i))continue;
                    values[i]=converted;
                }
                else if(NumberWords.TryGetValue(original[i],out converted) &&
                    (OrdinalContext(original,i) ||
                     (i>=3 && original[i-1]=="and" &&
                      NumberWords.ContainsKey(original[i-2]) &&
                      OrdinalContext(original,i-2))))values[i]=converted;
            }
            // Explicit numbered pairs may use either 'and' or '&'.
            // Keep 'and' elsewhere; it can be part of a game's official title.
            for(int i=values.Count-2;i>=1;i--)
                if(values[i]=="and" && IsNumberToken(values[i-1]) &&
                    IsNumberToken(values[i+1]))values.RemoveAt(i);
            return values;
        }
        private static bool EqualTokens(List<string> a,List<string> b)
        {return a.Count>0 && a.SequenceEqual(b,StringComparer.Ordinal);}
        private static bool StartsWith(List<string> full,List<string> part)
        {return part.Count>0 && full.Count>part.Count && full.Take(part.Count).SequenceEqual(part,StringComparer.Ordinal);}
        // Only repair very small text transcription differences. Numeric release
        // tokens must match exactly; sequel, DLC and edition words are never stripped.
        private static bool NearSameFullTitle(List<string> a,List<string> b)
        {
            if(a.Count<3 || b.Count<3)return false;
            var numsA=a.Where(x=>x.All(Char.IsDigit)).ToList();
            var numsB=b.Where(x=>x.All(Char.IsDigit)).ToList();
            if(!numsA.SequenceEqual(numsB,StringComparer.Ordinal))return false;
            if(a.Intersect(b,StringComparer.Ordinal).Count()<3)return false;
            var left=String.Concat(a);var right=String.Concat(b);
            if(left.Length<14 || right.Length<14 || left.Length>100 || right.Length>100)return false;
            if(Math.Abs(left.Length-right.Length)>Math.Max(left.Length,right.Length)*0.12)return false;
            return CatalogCore.EditDistance(left, right)*1.0/Math.Max(left.Length,right.Length)<=0.12;
        }
        private static bool NumericIdentityCompatible(List<string> a,List<string> b)
        {
            // Treat EX2, IV, 3 and other numbered identity tokens as binding.
            Func<List<string>,List<string>> nums=words=>words.Where(x=>x.Any(Char.IsDigit))
                .ToList();
            return nums(a).SequenceEqual(nums(b),StringComparer.Ordinal);
        }
        private static bool FlexibleNumberedPrefix(List<string> full,List<string> partial)
        {
            if(partial.Count<4 || !partial.Any(x=>x.Any(Char.IsDigit)))return false;
            Func<List<string>,List<string>> comparable=words=>words
                .Where((x,i)=>i==0 || (x!="the" && x!="a" && x!="an"))
                .Select(x=>x.Length>=6 && x.EndsWith("s",StringComparison.Ordinal)
                    ?x.Substring(0,x.Length-1):x).ToList();
            var a=comparable(full);var b=comparable(partial);
            return NumericIdentityCompatible(b,a.Take(b.Count).ToList()) &&
                StartsWith(a,b);
        }
        // Distinctive trailing subtitles often omit a publisher/franchise prefix
        // in imported ROM names. Require at least three meaningful title words,
        // not a generic one-word match; exact platform and rival checks follow.
        private static bool DistinctiveSuffix(List<string> official,List<string> local)
        {
            if(local.Count<3 || official.Count<=local.Count)return false;
            if(local.Count(x=>x.Length>=5)<2)return false;
            var suffix=official.Skip(official.Count-local.Count).ToList();
            // A source-specified number must be present in the candidate;
            // an omitted catalog ordinal is acceptable only if the subtitle
            // is distinctive and one platform-compatible game wins ranking.
            var localNums=local.Where(x=>x.Any(Char.IsDigit)).ToList();
            var officialNums=official.Where(x=>x.Any(Char.IsDigit)).ToList();
            return EqualTokens(suffix,local) &&
                (localNums.Count==0 || localNums.SequenceEqual(officialNums,StringComparer.Ordinal));
        }
        private static bool DistinctiveSubtitle(List<string> words)
        {
            var stop=new HashSet<string>(new[]{"the","a","an","of","and","in","on","to","for"},
                StringComparer.Ordinal);
            var content=words.Where(x=>!stop.Contains(x) && x.Length>=3 && !IsNumberToken(x)).ToList();
            return words.Count>=3 && content.Count>=2 && content.Any(x=>x.Length>=5);
        }
        // Compare a shared series prefix and exact distinctive subtitle at any
        // boundary. The intervening official wrapper must explicitly identify
        // an episode/part; arbitrary missing title words are not a wrapper.
        private static bool WrappedSubtitle(List<string> official,List<string> local)
        {
            if(local.Count<4 || official.Count<=local.Count)return false;
            if(!NumericIdentityCompatible(local,official) && local.Any(x=>x.Any(Char.IsDigit)))return false;
            for(int prefix=1;prefix<=local.Count-3;prefix++)
            {
                if(!official.Take(prefix).SequenceEqual(local.Take(prefix),StringComparer.Ordinal))break;
                var suffix=local.Skip(prefix).ToList();
                if(!DistinctiveSubtitle(suffix))continue;
                var middle=official.Skip(prefix).Take(official.Count-local.Count).ToList();
                if(!middle.Any(x=>OrdinalLabels.Contains(x)) || !middle.Any(IsNumberToken))continue;
                if(EqualTokens(official.Skip(official.Count-suffix.Count).ToList(),suffix))return true;
            }
            return false;
        }
        // An omitted catalog ordinal can occur after a series of any length.
        // It never licenses discarding a number present in the local title.
        private static bool OmittedSeriesOrdinal(List<string> official,List<string> local)
        {
            if(local.Count<4 || official.Count!=local.Count+1 || local.Any(x=>x.Any(Char.IsDigit)))return false;
            for(int i=1;i<official.Count-2;i++)
            {
                if(!IsNumberToken(official[i]) || !DistinctiveSubtitle(official.Skip(i+1).ToList()))continue;
                if(EqualTokens(official.Where((x,n)=>n!=i).ToList(),local))return true;
            }
            return false;
        }
        private static bool IsKana(char c) {return c>='\u3041' && c<='\u30ff';}
        private static int TitleKind(string requested,string official,IEnumerable<string> aliases)
        {
            var local=Tokens(requested);var name=Tokens(official);
            if(EqualTokens(local,name))return 3;
            // A catalog +/++ suffix can denote a distinct port or version.
            // Never infer missing '+' from an approximate or prefix match.
            if(local.Count(x=>x=="plus")!=name.Count(x=>x=="plus"))return 0;
            // An unrelated canonical name with an exact alias may be bootleg,
            // translated, or incorrectly indexed. Require shared canonical words.
            if((aliases??Enumerable.Empty<string>()).Any(x=>EqualTokens(local,Tokens(x))))
            {
                int common=local.Intersect(name,StringComparer.Ordinal).Count();
                if(common>=2 && common*2>=Math.Min(local.Count,name.Count) &&
                    NumericIdentityCompatible(local,name))return 2;
            }
            // A spelling approximation must not change the Japanese reading.
            if (!local.SelectMany(s=>s.Where(IsKana)).SequenceEqual(name.SelectMany(s=>s.Where(IsKana)))) return 0;
            // Exact token-set but different word order: e.g. Dissidia Final Fantasy.
            // Do not drop a number or edition marker to force an identity.
            if(local.Count>=3 && local.Count==name.Count &&
                local.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(
                    name.OrderBy(x=>x,StringComparer.Ordinal),StringComparer.Ordinal) &&
                !CatalogCore.HasEditionMarker(requested) && !CatalogCore.HasEditionMarker(official))return 2;
            // Incomplete titles are common in ROM libraries. A proper multiword
            // title can identify a single platform-specific subtitle release.
            // A bare series name is not sufficient (Mario Kart / Final Fantasy).
            if(NumericIdentityCompatible(local,name) && StartsWith(name,local) && !CatalogCore.HasEditionMarker(requested) &&
                !CatalogCore.HasEditionMarker(official) &&
                (local.Count>=4 || (local.Count>=3 && local.Any(x=>x.All(Char.IsDigit)))))return 1;
            if(NumericIdentityCompatible(local,name) && FlexibleNumberedPrefix(name,local) &&
                !CatalogCore.HasEditionMarker(requested) && !CatalogCore.HasEditionMarker(official))return 1;
            if(DistinctiveSuffix(name,local) || WrappedSubtitle(name,local) ||
                OmittedSeriesOrdinal(name,local))return 2;
            // A typo cannot add/drop an installment or reinterpret an ambiguous
            // single Roman letter as a digit. Such records remain reviewable.
            if(NumericIdentityCompatible(local,name) &&
                local.Where(x=>x=="i"||x=="v"||x=="x").SequenceEqual(
                    name.Where(x=>x=="i"||x=="v"||x=="x"),StringComparer.Ordinal) &&
                NearSameFullTitle(local,name))return 2;
            return 0;
        }
        private static bool HasConflictingQualifier(string requested,string official,int kind)
        {
            if(kind==3)return false; // exact explicit editions match.
            return CatalogCore.HasEditionMarker(requested) || CatalogCore.HasEditionMarker(official);
        }
        private static List<int> PlatformYears(CatalogGame game,long platform)
        {
            return (game.ReleaseDates??new List<CatalogRelease>())
                .Where(r=>r!=null && r.PlatformId==platform && r.Year>=1970)
                .Select(r=>r.Year).Distinct().OrderBy(y=>y).ToList();
        }
        private static bool KnownPlatforms(CatalogGame game)
        {
            return game.PlatformIds!=null && game.PlatformIds.Count>0 && game.PlatformIds.All(p=>p>0);
        }

        private static bool DatedRegionalIdentity(CatalogInput input,CatalogGame game)
        {
            if (input.LocalReleaseYear<1970 || input.LocalReleaseFromMatcher || game.GameTypeId!=0 ||
                game.ParentGameId.GetValueOrDefault()>0 || game.VersionParentId.GetValueOrDefault()>0 ||
                !String.IsNullOrEmpty(game.VersionTitle)) return false;
            var regional=CatalogCore.RegionBaseTitle(input.Name,input.Platform);
            var targets=CatalogCore.TargetPlatforms(input);
            return regional!=CatalogCore.QueryTitle(input.Name,input.Platform) && !CatalogCore.HasEditionMarker(input.Name) &&
                String.Equals(regional,game.Name,StringComparison.OrdinalIgnoreCase) &&
                targets.Length>0 && !game.HasIncompleteReleaseData(targets) &&
                targets.All(p=>PlatformYears(game,p).Contains(input.LocalReleaseYear));
        }

        private static int MatchKind(CatalogInput input,CatalogGame game)
        {
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            if (DatedRegionalIdentity(input,game)) return 2;
            int kind=TitleKind(title,game.Name,game.Aliases);
            if (kind>0) return kind;
            var targets=CatalogCore.TargetPlatforms(input);
            var unwrapped=CatalogCore.WithoutPlatformWrapper(title,targets);
            if (unwrapped!=title && EqualTokens(Tokens(unwrapped),Tokens(game.Name))) return 2;
            // A bare platform suffix could be part of the actual name. Treat it
            // as a wrapper only with a separate comparable local release date.
            var datedTitle=DatedPlatformTitle(input,title,targets);
            return datedTitle!=title && !game.HasIncompleteReleaseData(targets) &&
                targets.All(p=>PlatformYears(game,p).Contains(input.LocalReleaseYear)) &&
                EqualTokens(Tokens(datedTitle),Tokens(game.Name)) ? 2 : 0;
        }

        private static string DatedPlatformTitle(CatalogInput input,string title,long[] targets)
        {
            return CatalogCore.WithoutPlatformWrapper(title,targets,
                input.LocalReleaseYear>=1970 && !input.LocalReleaseFromMatcher);
        }

        private static bool HasExactAlias(string requested,CatalogGame game)
        {
            var requestedTokens=Tokens(requested);
            return (game.Aliases??Enumerable.Empty<string>()).Any(alias=>EqualTokens(requestedTokens,Tokens(alias)));
        }

        private static bool KnownType(CatalogGame game)
        {
            return game.GameTypeId.HasValue && game.GameTypeId.Value>=0 && game.GameTypeId.Value<=14;
        }

        private static bool IsPlausible(CatalogInput input,CatalogGame game,long[] platforms)
        {
            if (KnownPlatforms(game) && !CatalogCore.CoversPlatforms(game.PlatformIds,platforms)) return false;
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            int kind=MatchKind(input,game);
            if (kind>0) return !HasConflictingQualifier(title,game.Name,kind) &&
                (!KnownType(game) || IsPlayable(game,kind,title));
            // An exact provider alias can be a real translation even when
            // there is too little corroboration to select it automatically.
            var regional=CatalogCore.RegionBaseTitle(input.Name,input.Platform);
            if (regional!=title && (String.Equals(regional,game.Name,StringComparison.OrdinalIgnoreCase) ||
                HasExactAlias(regional,game))) return !KnownType(game) || IsPlayable(game,3,regional);
            var unwrapped=DatedPlatformTitle(input,title,platforms);
            return (HasExactAlias(title,game) || (unwrapped!=title && HasExactAlias(unwrapped,game))) &&
                NumericIdentityCompatible(Tokens(unwrapped),Tokens(game.Name)) &&
                !HasConflictingQualifier(unwrapped,game.Name,kind) &&
                (!KnownType(game) || IsPlayable(game,kind,title));
        }

        private static bool NeedsFacts(CatalogGame game,long[] platforms,bool hasRivals)
        {
            return !KnownPlatforms(game) || !KnownType(game) ||
                (hasRivals && platforms.Any(p=>PlatformYears(game,p).Count==0));
        }

        // Exact explicit editions can be legitimate releases. Parent/version
        // relationships do not disqualify a full-name match; they disqualify
        // *inferred* equivalence between a base game and an unknown edition.
        private static bool IsPlayable(CatalogGame game,int titleKind,string localTitle)
        {
            // Unknown provider type is not evidence that this record is a
            // playable game. Editions and updates can otherwise slip through.
            if(game==null || !game.GameTypeId.HasValue)return false;
            var type=game.GameTypeId;
            if(type!=0 && type!=3 && type!=4 && type!=6 && type!=8 && type!=9 &&
               type!=10 && type!=11)return false;
            // Explicitly identifiable episodes can omit their series wrapper,
            // but a base title cannot silently become an episode or expansion.
            if(type==4 && titleKind!=3)return false;
            if(type==3 && titleKind==1)return false;
            if(type==6 && titleKind<2)return false;
            // A port's parent_game is lineage, NOT an edition/version parent.
            // Allow a same-platform, distinctive title on a port/episode/remake;
            // genuine alternate editions still require an exact title.
            bool editionVariant=game.VersionParentId.GetValueOrDefault()>0 ||
                !String.IsNullOrWhiteSpace(game.VersionTitle) || type==10;
            if(editionVariant && titleKind!=3)return false;
            bool isRelatedRelease=game.ParentGameId.GetValueOrDefault()>0;
            if(isRelatedRelease && type!=11 && type!=8 && type!=6 && titleKind!=3)return false;
            if(!String.IsNullOrWhiteSpace(game.VersionTitle))
            {
                var edition=Tokens(game.VersionTitle);
                var local=Tokens(localTitle);
                if(edition.Count==0 || !edition.All(local.Contains))return false;
            }
            return true;
        }
        // Do not silently choose the richer copy when the same provider ID
        // has conflicting known facts that could affect this local identity.
        private static bool HasConflictingRepresentations(CatalogInput input,IEnumerable<CatalogGame> candidates)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            var titleTokens=Tokens(title);
            var unwrapped=DatedPlatformTitle(input,title,platforms);
            foreach(var group in candidates.Where(g=>g!=null && g.Id>0).GroupBy(g=>g.Id))
            {
                var rows=group.ToList();
                if(rows.Count<2 || !rows.Any(g=>IsPlausible(input,g,platforms)))continue;
                if(rows.Select(g=>g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()>1 ||
                    (SteamProductScope(input,platforms) && rows.Where(g=>g.SteamAppIds!=null && g.SteamAppIds.Count>0)
                        .Select(g=>HasSteamLink(input,g)).Distinct().Count()>1) ||
                    rows.Where(g=>g.GameTypeId.HasValue).Select(g=>g.GameTypeId).Distinct().Count()>1 ||
                    rows.Where(g=>g.FirstReleaseYear>=1970).Select(g=>g.FirstReleaseYear).Distinct().Count()>1 ||
                    rows.Where(g=>g.VersionParentId.HasValue).Select(g=>g.VersionParentId).Distinct().Count()>1 ||
                    rows.Where(g=>g.ParentGameId.HasValue).Select(g=>g.ParentGameId).Distinct().Count()>1 ||
                    rows.Where(g=>!String.IsNullOrWhiteSpace(g.VersionTitle)).Select(g=>g.VersionTitle).Distinct(StringComparer.OrdinalIgnoreCase).Count()>1 ||
                    rows.Where(KnownPlatforms).Select(g=>CatalogCore.CoversPlatforms(g.PlatformIds,platforms)).Distinct().Count()>1 ||
                    platforms.Any(platform=>rows.Select(g=>PlatformYears(g,platform)).Where(years=>years.Count>0)
                        .Select(years=>String.Join(",",years)).Distinct(StringComparer.Ordinal).Count()>1))return true;
                // An alias can keep this ID in contention even when the canonical
                // name differs. A richer row must not erase that rival evidence.
                if (!EqualTokens(titleTokens,Tokens(rows[0].Name)) &&
                    rows.Select(g=>HasExactAlias(title,g) ||
                        (unwrapped!=title && HasExactAlias(unwrapped,g))).Distinct().Skip(1).Any())
                    return true;
            }
            return false;
        }
        // Review leads, never a replacement decision or import proof. Filter
        // using structured platform evidence and the existing title evaluator.
        // Preserve all raw representations until contradictory IDs are removed.
        internal static List<CatalogGame> ReviewAlternatives(CatalogInput input,IEnumerable<CatalogGame> candidates,
            CatalogGame rejectedExact=null)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            if(platforms.Length==0) return new List<CatalogGame>();
            var rows=(candidates??Enumerable.Empty<CatalogGame>()).Where(g=>g!=null && g.Id>0).ToList();
            if(rejectedExact!=null) rows.Add(rejectedExact);
            return rows.GroupBy(g=>g.Id).Where(group=>
                    !group.Any(g=>KnownPlatforms(g) && !CatalogCore.CoversPlatforms(g.PlatformIds,platforms)) &&
                    !HasConflictingRepresentations(input,group))
                .SelectMany(group=>MergeCandidates(group))
                .Where(g=>CatalogCore.CoversPlatforms(g.PlatformIds,platforms))
                .Where(g=>!IsIncompatibleReviewLead(input,g))
                .Select(g=>new {Game=g,Match=CatalogCore.Choose(input,new[]{g})})
                .Where(x=>x.Match.Game!=null || IsPlausible(input,x.Game,platforms))
                .OrderByDescending(x=>x.Match.Score).ThenByDescending(x=>x.Match.CanonicalTitleSimilarity)
                .ThenBy(x=>x.Game.Id).Take(8).Select(x=>x.Game).ToList();
        }

        internal static List<CatalogGame> ReviewLeads(CatalogInput input,List<CatalogGame> candidates,CatalogMatch discovery=null)
        {
            // A completed rival search can distinguish exact homonyms from search hits such as sequels.
            // Keep the broad list if even one plausible identity is an alias or lacks platform/type evidence.
            var peers=discovery==null ? null : discovery.PlausibleCandidates;
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            if (discovery!=null && discovery.CandidateScopeChecked && !discovery.LookupLimited &&
                !discovery.ProviderCheckIncomplete && peers!=null && peers.Count>1 && peers.Count<8 &&
                peers.All(g=>KnownType(g) && CatalogCore.CoversPlatforms(g.PlatformIds,CatalogCore.TargetPlatforms(input)) &&
                    String.Equals(g.Name,title,StringComparison.OrdinalIgnoreCase)))
                return peers.ToList();
            var direct=ReviewAlternatives(input,candidates);
            var discovered=CatalogCore.DiscoveryTitle(input.Name,input.Platform);
            if (String.Equals(discovered,CatalogCore.QueryTitle(input.Name,input.Platform),StringComparison.OrdinalIgnoreCase))
                return direct;
            // A useful result from a cleaned search can be reviewed even when
            // the local prefix or omitted subtitle cannot prove the identity.
            var context=new CatalogInput {Name=discovered,Platform=input.Platform,
                TargetPlatformIds=CatalogCore.TargetPlatforms(input)};
            // The shorter search can discover a record, but it cannot remove
            // a release qualifier from the original local entry.
            return ReviewAlternatives(context,ReviewReleaseLeads(input,candidates)).Concat(direct)
                .GroupBy(g=>g.Id).Select(g=>g.First()).Take(8).ToList();
        }

        internal static bool NoCompatibleLead(CatalogInput input,IEnumerable<CatalogGame> representations)
        {
            var targets=CatalogCore.TargetPlatforms(input);
            return targets.Length>0 && !representations.Any(g=>g!=null && g.Id>0 &&
                (!KnownPlatforms(g) || CatalogCore.CoversPlatforms(g.PlatformIds,targets)) &&
                !IsIncompatibleReviewLead(input,g) &&
                (IsPlausible(input,g,targets) || CatalogCore.Choose(input,new[]{g}).Game!=null));
        }

        internal static IEnumerable<CatalogGame> ReviewReleaseLeads(CatalogInput input,IEnumerable<CatalogGame> candidates)
        {
            return (candidates??Enumerable.Empty<CatalogGame>()).Where(g=>g!=null && !IsIncompatibleReviewLead(input,g));
        }

        private static bool IsIncompatibleReviewLead(CatalogInput input,CatalogGame game)
        {
            if (IsDifferentClient(input,game)) return true;
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            var local=Tokens(title);
            var offered=Tokens(game.Name);
            if (EqualTokens(local,offered) || HasExactAlias(title,game)) return false;
            // A genre or franchise match does not turn catalog add-on content into the game.
            if (game.GameTypeId==1 || game.GameTypeId==2 || game.GameTypeId==7 ||
                game.GameTypeId==13 || game.GameTypeId==14) return true;
            // An adjacent ordinal denotes a different installment. Do not treat an
            // appended year, unrelated subtitle, or an exact provider alias as a sequel.
            int installment;
            return StartsWith(offered,local) && IsNumberToken(offered[local.Count]) &&
                Int32.TryParse(offered[local.Count],NumberStyles.None,CultureInfo.InvariantCulture,out installment) &&
                installment>=2 && installment<=99;
        }

        private static bool IsDifferentClient(CatalogInput input,CatalogGame game)
        {
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            return CatalogCore.HasNonBaseEditionQualifier(title)!=CatalogCore.HasNonBaseEditionQualifier(game.Name) &&
                !HasExactAlias(title,game);
        }
        internal static string BuildPrefixQuery(string title,string platform)
        {
            return BuildPrefixQuery(title,CatalogCore.MapPlatforms((platform ?? "").Split(',')));
        }

        internal static string BuildPrefixQuery(string title,long[] platforms)
        {
            var filter=CatalogCore.PlatformFilter(platforms);
            title=CatalogCore.SafeTitleFilter(title);
            if (filter.Length==0 || title.Length<4) return "";
            return IgdbReadOnly.IdentityFields+"; where platforms = "+filter+" & name ~ \""+title+"\"*; limit "+MaxLookupResults+";";
        }

        internal static List<CatalogGame> MergeCandidates(IEnumerable<CatalogGame> candidates)
        {
            // Prefer the fullest representation of an ID when search and exact
            // lookups differ in field coverage. Do not merge contradictory types
            // or platform lists into a synthetic, potentially false identity.
            return (candidates??Enumerable.Empty<CatalogGame>())
                .Where(g=>g!=null && g.Id>0).GroupBy(g=>g.Id)
                .Select(group=>group.OrderByDescending(g=>KnownPlatforms(g))
                    .ThenByDescending(g=>
                    (g.GameTypeId.HasValue?8:0)+
                    (g.PlatformIds==null?0:g.PlatformIds.Count)+
                    (g.ReleaseDates==null?0:g.ReleaseDates.Count)+
                    (g.Aliases==null?0:g.Aliases.Count)+
                    (g.FirstReleaseYear>0?1:0)).First()).ToList();
        }
        internal static CatalogMatch Resolve(CatalogInput input,IEnumerable<CatalogGame> candidates,
            CatalogMatch preliminary,bool complete)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            if (!complete || platforms.Length==0 || preliminary==null) return preliminary;
            var representations=(candidates??Enumerable.Empty<CatalogGame>()).ToList();
            if (HasConflictingRepresentations(input,representations))
                return NeedsReview(preliminary,"Provider records disagree on identity evidence.");
            var all=MergeCandidates(representations);
            var plausible=all.Where(g=>IsPlausible(input,g,platforms)).ToList();
            preliminary.PlausibleCandidates=plausible;
            var contenders=plausible.Select(g=>new Ranked { Game=g,Kind=MatchKind(input,g) }).ToList();
            preliminary.CandidateScopeChecked=true;
            if (contenders.Count==0)
            {
                // Use the original rows. A richer representation cannot erase
                // a missing or conflicting platform observation.
                if (representations.Count>0 && representations.All(g=>g!=null && KnownPlatforms(g) &&
                    !CatalogCore.CoversPlatforms(g.PlatformIds,platforms)))
                    return new CatalogMatch {Input=input,MatchStatus="Unmatched",CandidateScopeChecked=true,
                        AllCandidatesIncompatible=true,PlausibleCandidates=plausible,
                        CandidatesFound=preliminary.CandidatesFound,Reason="All checked candidates are on incompatible platforms."};
                return NeedsReview(preliminary,"No compatible title and release in the checked results.");
            }
            // Full canonical titles rule out weaker spelling/prefix *leads*.
            // An exact provider alias is positive rival evidence and survives.
            var title=CatalogCore.QueryTitle(input.Name,input.Platform);
            var unwrapped=DatedPlatformTitle(input,title,platforms);
            if (contenders.Any(x=>x.Kind==3 && KnownPlatforms(x.Game) && KnownType(x.Game)))
                contenders.RemoveAll(x=>x.Kind>0 && x.Kind<3 && !DatedRegionalIdentity(input,x.Game) && !HasExactAlias(title,x.Game) &&
                    !(unwrapped!=title && (HasExactAlias(unwrapped,x.Game) ||
                        EqualTokens(Tokens(unwrapped),Tokens(x.Game.Name)))));
            if (contenders.Count>1 && input.LocalReleaseYear>=1970 && !input.LocalReleaseFromMatcher)
            {
                // Use comparable target-platform dates only. A global first
                // release date may explain local context but cannot eliminate rivals.
                var datedMatches=contenders.Where(x=>x.Kind==3 &&
                    KnownPlatforms(x.Game) && KnownType(x.Game) && !x.Game.HasIncompleteReleaseData(platforms) &&
                    platforms.All(p=>PlatformYears(x.Game,p).Contains(input.LocalReleaseYear))).ToList();
                if (datedMatches.Count==1)
                {
                    var datedWinner=datedMatches[0];
                    contenders.RemoveAll(x=>x!=datedWinner && x.Kind==3 &&
                        KnownPlatforms(x.Game) && !x.Game.HasIncompleteReleaseData(platforms) &&
                        x.Game.FirstReleaseYear!=input.LocalReleaseYear &&
                        platforms.All(p=>{
                            var years=PlatformYears(x.Game,p);
                            return years.Count>0 && years.All(y=>Math.Abs(y-input.LocalReleaseYear)>=3);
                        }));
                }
            }
            if (contenders.Any(x=>!KnownPlatforms(x.Game)))
                return Limited(preliminary,"A plausible record still lacks verifiable platform evidence.");
            if (contenders.Any(x=>!KnownType(x.Game)))
            {
                preliminary.CandidateScopeChecked=false;
                return NeedsReview(preliminary,"A plausible candidate lacks game-type evidence.");
            }
            if (contenders.Count!=1)
                return NeedsReview(preliminary,"More than one plausible game remains.");
            var winner=contenders[0];
            if (winner.Kind==0 || (winner.Kind==1 && platforms.Any(p=>PlatformYears(winner.Game,p).Count==0)) ||
                !LiveIdentityCompatible(input,winner.Game,false))
                return NeedsReview(preliminary,"The remaining title or release evidence is insufficient.");

            var resolved=CatalogCore.Choose(input,new[]{winner.Game});
            if (DatedRegionalIdentity(input,winner.Game))
            {
                resolved.EditionConflict=false;
                resolved.Reason+="; region-tagged canonical title and independent platform release year agree";
            }
            if (unwrapped!=title && EqualTokens(Tokens(unwrapped),Tokens(winner.Game.Name)))
                resolved.EditionConflict=false; // literal platform suffix was checked as a separate rival
            if (resolved.Game==null || resolved.Game.Id!=winner.Game.Id || resolved.GenericTitleAmbiguity ||
                resolved.AliasOnlyUnrelatedTitle || resolved.EditionConflict)
                return NeedsReview(preliminary,"The remaining candidate needs independent verification.");
            resolved.SmartAutoEvidence=true;
            resolved.MatchStatus="Strong candidate";
            resolved.CandidatesFound=all.Count;
            resolved.Alternatives=plausible.Where(g=>g.Id!=resolved.Game.Id).Take(3).ToList();
            resolved.Reason+="; only supported identity after bounded rival checks; live ID preflight required";
            return resolved;
        }

        // Bind the winner's decision-relevant facts, not its writable metadata.
        // A changed or lost fact invalidates reuse; only the full bounded resolver
        // can renew the proof. Rival coverage still expires with the proof clock.
        internal static string DecisionFacts(CatalogInput input, CatalogGame game,long collectionId=0,long baseReleaseId=0)
        {
            if (input==null || game==null) return null;
            var platforms=CatalogCore.TargetPlatforms(input);
            using (var bytes=new System.IO.MemoryStream())
            using (var writer=new System.IO.BinaryWriter(bytes))
            using (var hash=System.Security.Cryptography.SHA256.Create())
            {
                writer.Write(game.Id);
                writer.Write(game.Name ?? "");
                writer.Write(platforms.Length);
                foreach (var platform in platforms) writer.Write(platform);
                writer.Write(input.SteamAppId);
                writer.Write(HasSteamLink(input,game));
                writer.Write(game.HasIncompleteReleaseData(platforms));
                writer.Write(game.FirstReleaseYear);
                writer.Write(game.GameTypeId.HasValue);
                writer.Write(game.GameTypeId.GetValueOrDefault());
                writer.Write(game.VersionParentId.HasValue);
                writer.Write(game.VersionParentId.GetValueOrDefault());
                writer.Write(game.ParentGameId.HasValue);
                writer.Write(game.ParentGameId.GetValueOrDefault());
                writer.Write(game.VersionTitle ?? "");
                // The ordinary strict gate uses substantive description context
                // only for undated records. Do not hash mutable descriptive text.
                writer.Write(game.FirstReleaseYear<1970 && !String.IsNullOrWhiteSpace(game.Summary) && game.Summary.Trim().Length>=40);
                var ids=(game.PlatformIds??new List<long>()).Distinct().OrderBy(x=>x).ToList();
                writer.Write(ids.Count);
                foreach(var id in ids) writer.Write(id);
                var aliases=(game.Aliases??new List<string>()).Where(x=>!String.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToList();
                writer.Write(aliases.Count);
                foreach(var alias in aliases) writer.Write(alias);
                foreach (var platform in platforms)
                {
                    var years=PlatformYears(game,platform);
                    writer.Write(years.Count);
                    foreach(var year in years) writer.Write(year);
                }
                if (collectionId>0)
                {
                    writer.Write(collectionId);
                    writer.Write(game.BundleIds!=null && game.BundleIds.Contains(collectionId));
                }
                if (baseReleaseId>0)
                {
                    writer.Write("Platform edition");
                    writer.Write(baseReleaseId);
                }
                writer.Flush();
                return Convert.ToBase64String(hash.ComputeHash(bytes.ToArray()));
            }
        }

        internal static bool LiveIdentityCompatible(CatalogInput input,CatalogGame candidate,bool allowSteam=true,long collectionId=0,long baseReleaseId=0)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            if (candidate==null || candidate.Id<=0 || !CatalogCore.CoversPlatforms(candidate.PlatformIds,platforms))
                return false;
            var requested=CatalogCore.QueryTitle(input.Name,input.Platform);
            if (CatalogCore.HasNonBaseEditionQualifier(requested) || CatalogCore.IsTestingOnly(requested)) return false;
            if (SteamProductScope(input,platforms) && candidate.SteamAppIds!=null &&
                candidate.SteamAppIds.Count>0 && !HasSteamLink(input,candidate)) return false;
            if (baseReleaseId>0)
                return collectionId==0 && MatchesLinkedPlatformRelease(requested,candidate,baseReleaseId);
            int kind;
            if (collectionId>0)
            {
                // Discovery proved the identity of the named collection.
                // The fresh member record must still name that exact collection ID.
                var component=CollectionTitle.Match(requested);
                if (!component.Success || candidate.Id==collectionId || candidate.BundleIds==null ||
                    !candidate.BundleIds.Contains(collectionId)) return false;
                requested=component.Groups["member"].Value;
                if (!String.Equals(candidate.Name,requested,StringComparison.OrdinalIgnoreCase)) return false;
                kind=3;
            }
            else
            {
                if (allowSteam && SteamLinkedTitleCompatible(input,candidate,requested)) return true;
                kind=MatchKind(input,candidate);
            }
            if (kind==0 || !IsPlayable(candidate,kind,requested) ||
                HasConflictingQualifier(requested,candidate.Name,kind)) return false;
            if (input.LocalReleaseYear<1970) return true;
            var targetYears=platforms.SelectMany(p=>PlatformYears(candidate,p)).ToList();
            // Playnite may store the original game year for a subsequent port.
            // This exact global date is supporting context for a full canonical
            // title only. Release writes still require applicable platform dates.
            return (targetYears.Count==0 && !candidate.HasIncompleteReleaseData(platforms)) ||
                targetYears.Contains(input.LocalReleaseYear) ||
                (kind==3 && candidate.FirstReleaseYear==input.LocalReleaseYear);
        }

        private static bool SteamProductScope(CatalogInput input,long[] platforms)
        {
            return input.SteamAppId>0 && platforms.Length==1 && platforms[0]==6;
        }

        private static bool HasSteamLink(CatalogInput input,CatalogGame game)
        {
            return input.SteamAppId>0 && game.SteamAppIds!=null && game.SteamAppIds.Contains(input.SteamAppId);
        }

        private static bool SteamLinkedTitleCompatible(CatalogInput input,CatalogGame game,string title)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            if (!SteamProductScope(input,platforms) || !CatalogCore.CoversPlatforms(game.PlatformIds,platforms) ||
                !HasSteamLink(input,game)) return false;
            if (MatchKind(input,game)==3) return IsPlayable(game,3,title);
            // The uniquely linked Steam product corroborates a provider alias of
            // a base game. Versions, expansions and numbered conflicts still block.
            return game.GameTypeId==0 && game.ParentGameId.GetValueOrDefault()==0 &&
                game.VersionParentId.GetValueOrDefault()==0 && String.IsNullOrWhiteSpace(game.VersionTitle) &&
                !CatalogCore.HasEditionMarker(title) && !CatalogCore.HasEditionMarker(game.Name) &&
                HasExactAlias(title,game) && NumericIdentityCompatible(Tokens(title),Tokens(game.Name));
        }
    }
}
