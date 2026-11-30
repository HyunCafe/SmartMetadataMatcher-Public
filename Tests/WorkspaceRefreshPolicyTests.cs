using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartMetadataMatcher
{
    internal static class WorkspaceRefreshPolicyTests
    {
        internal static void Run()
        {
            Check(WorkspaceRefreshPolicy.SameIdentity("123", "Some Game", "123", "Some Game"),
                "same exact ID and title");
            Check(!WorkspaceRefreshPolicy.SameIdentity("123", "Some Game", "124", "Some Game"),
                "changed ID unmarks");
            Check(!WorkspaceRefreshPolicy.SameIdentity("123", "Some Game", "123", "Some Game: Remastered"),
                "changed edition/title unmarks");
            Check(!WorkspaceRefreshPolicy.SameIdentity("", "Some Game", "123", "Some Game"),
                "unmatched old evidence never keeps mark");
            Check(!WorkspaceRefreshPolicy.SameIdentity("123", "Some Game", "", "Some Game"),
                "unmatched refreshed result unmarks");
            Check(!WorkspaceRefreshPolicy.SameIdentity("123", "Some Game", "123", "some game"),
                "case change requires renewed selection");
            Check(!WorkspaceRefreshPolicy.SameIdentity("-12", "Some Game", "-12", "Some Game"),
                "invalid negative IGDB ID");
            RunStage2Replacement();
            Console.WriteLine("PASS: 7 native workspace identity-change policy checks plus Stage 2 replacement checks.");
        }
        internal static void RunStage2Replacement()
        {
            var now = DateTime.UtcNow;
            var input = new CatalogInput { Id=Guid.NewGuid(), Name="Sample Game", Platform="Nintendo SNES",
                MissingMask=1, MissingCount=1 };
            var exact = new CatalogGame { Id=123, Name="Sample Game", PlatformIds=new List<long>{19} };
            var manual = WorkspaceIdentityRules.ManualRecord(input,exact,now);
            var prior = manual.ForFields(input);
            prior.Queries = "Machine search";
            prior.Status = "Strong candidate";
            prior.ProviderFacts=CatalogSmartResolver.DecisionFacts(input,exact);
            prior.StrictBinding = prior.IdentityBinding();
            prior.NoAdditionsMask = input.MissingMask;
            prior.NoAdditionsUtc = prior.ScannedUtc;
            var other = manual.ForFields(input);
            other.CatalogId = "124";
            other.Candidate = "Other Game";
            other.Queries = "Machine search";
            other.ScannedUtc = now.AddSeconds(1).ToString("o");
            Check(WorkspaceRefreshPolicy.PreserveChoice(manual,false,false), "manual choice protected");
            Check(WorkspaceRefreshPolicy.PreserveChoice(prior,true,false), "confirmation protected");
            Check(WorkspaceRefreshPolicy.PreserveChoice(prior,false,true), "draft protected");
            Check(!WorkspaceRefreshPolicy.PreserveChoice(prior,false,false), "machine suggestion refreshable");
            var rejected = WorkspaceRefreshPolicy.RejectIdentity(input,prior,"Wrong platform");
            Check(!WorkspaceRefreshPolicy.PreserveChoice(rejected,false,false), "rejected machine suggestion can be rediscovered");
            Check(WorkspaceRefreshPolicy.PreserveChoice(rejected,true,false) &&
                WorkspaceRefreshPolicy.PreserveChoice(rejected,false,true), "confirmed and drafted conflicts remain protected");
            var legacyConfirmed = rejected.ForFields(input);
            legacyConfirmed.Queries = "Confirmed exact IGDB ID";
            Check(WorkspaceRefreshPolicy.PreserveChoice(legacyConfirmed,false,false), "confirmed provenance remains protected");
            Check(!rejected.HasFreshProof(now) && rejected.IdentityConflict!=null, "rediscovery is not write authorization");
            var recovered = WorkspaceRefreshPolicy.ResolveDiscovery(rejected,other,input,true);
            Check(recovered.CatalogId == "124" && recovered.IdentityConflict==null, "strict alternative replaces rejected machine suggestion");
            Check(WorkspaceRefreshPolicy.ResolveDiscovery(rejected,other,input,false).IdentityConflict!=null,
                "weak alternative retains the contradiction");
            Check(!WorkspaceIdentityRules.HasComparableIdentity(null,123) &&
                !WorkspaceIdentityRules.HasComparableIdentity(new CatalogGame {Id=123,Name="Sample Game"},123),
                "missing provider evidence is not a contradiction");
            Check(WorkspaceIdentityRules.HasComparableIdentity(exact,123) &&
                !WorkspaceIdentityRules.HasComparableIdentity(exact,124), "exact provider shape checks identity");
            var weak = WorkspaceRefreshPolicy.ResolveDiscovery(prior,other,input,false);
            Check(weak.CatalogId == "123" && weak.Status == "Review", "weak rival cannot replace machine identity");
            Check(weak.StrictBinding == null && weak.NoAdditionsMask == null && weak.NoAdditionsUtc == null,
                "weak recheck revokes proof and availability");
            Check(prior.StrictBinding != null && prior.Status == "Strong candidate", "prior object unchanged");
            var strong = WorkspaceRefreshPolicy.ResolveDiscovery(prior,other,input,true);
            Check(strong.CatalogId == "124", "strict replacement saved");
            Check(WorkspaceRefreshPolicy.ReplacedIdentity(prior,strong), "changed candidate is detected separately from strict proof and protection");
            Check(!WorkspaceRefreshPolicy.ReplacedIdentity(prior,weak), "retained identity not a replacement");
            Check(WorkspaceRefreshPolicy.ResolveDiscovery(null,other,input,false) == other, "initial lookup unchanged");
            var refreshed = WorkspaceRefreshPolicy.RefreshProtected(input,manual,exact,now);
            Check(refreshed != null && WorkspaceRefreshPolicy.IsManualChoice(refreshed) && refreshed.StrictBinding == null,
                "exact manual refresh keeps manual status without strict proof");
            var confirmed = WorkspaceRefreshPolicy.RefreshProtected(input,prior,exact,now);
            Check(confirmed != null && confirmed.CatalogId == prior.CatalogId && confirmed.StrictBinding == null &&
                confirmed.NoAdditionsMask == null, "exact confirmed refresh invalidates availability without renewing proof");
            exact.PlatformIds.Clear();
            Check(WorkspaceRefreshPolicy.RefreshProtected(input,manual,exact,now) == null,
                "wrong platform cannot refresh protected choice");
            exact.PlatformIds.Add(19); exact.Name = "Different edition";
            Check(WorkspaceRefreshPolicy.RefreshProtected(input,manual,exact,now) == null,
                "changed title cannot refresh protected choice");
            Console.WriteLine("PASS: 15 Stage 2 saved identity replacement and protected refresh checks.");
        }

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Workspace refresh policy: " + label);
        }
    }
}
