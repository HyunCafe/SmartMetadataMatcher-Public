using System;
using System.Linq;

namespace SmartMetadataMatcher
{
    internal static class WorkspaceScanSelectionTests
    {
        internal static void Run()
        {
            var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
            var pending = new[] {a,b,c,a,Guid.Empty};
            var many = Enumerable.Range(0,29).Select(x=>Guid.NewGuid()).ToArray();
            Assert(WorkspaceScanSelection.ForScope(many,WorkspaceScanScope.EntireLibrary,new Guid[0],new Guid[0]).SequenceEqual(many),
                "explicit full scope is not silently capped at 25");
            Assert(WorkspaceScanSelection.ForScope(many,WorkspaceScanScope.MarkedGames,new Guid[0],new[]{many[28],many[2],many[28]}).SequenceEqual(new[]{many[2],many[28]}),
                "marked scope deduplicates in stable eligible order");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.MarkedGames,new[]{a},new[]{Guid.NewGuid()}).Count==0,
                "unknown marks never scan other games");
            Assert(WorkspaceScanSelection.ForScope(new Guid[0],WorkspaceScanScope.EntireLibrary,new[]{a},new[]{c}).Count==0,
                "empty eligible queue stays empty");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.SelectedGames,new[]{a,b},new[]{c},new[]{b,c,b,Guid.Empty}).SequenceEqual(new[]{b}),"selected only includes highlighted visible eligible rows");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.SelectedGames,new[]{a,b},new[]{c},new Guid[0]).Count==0,"empty highlights never widen");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.SelectedGames,new[]{a,b},new[]{c},new[]{Guid.NewGuid()}).Count==0,"ineligible highlights never widen");
            bool rejected=false;
            try { WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.SelectedGames,new[]{a},new[]{c}); } catch(ArgumentNullException){rejected=true;}
            Assert(rejected,"selected scope requires explicit highlights");
            rejected=false;
            try {WorkspaceScanSelection.ForScope(null,WorkspaceScanScope.EntireLibrary,new Guid[0],new Guid[0]);} catch(ArgumentNullException){rejected=true;}
            Assert(rejected,"fail closed on invalid queue");
            rejected=false;
            try {WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.MarkedGames,new Guid[0],null);} catch(ArgumentNullException){rejected=true;}
            Assert(rejected,"null marks fail closed");
            rejected=false;
            try {WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.CurrentView,null,new Guid[0]);} catch(ArgumentNullException){rejected=true;}
            Assert(rejected,"null view fails closed");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.EntireLibrary,new[]{b},new[]{c}).SequenceEqual(new[]{a,b,c}),"explicit entire library");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.CurrentView,new[]{b},new[]{c}).SequenceEqual(new[]{b}),"filtered view wins over hidden marks");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.MarkedGames,new[]{b},new[]{c}).SequenceEqual(new[]{c}),"marked scope includes hidden marks only");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.MarkedGames,new[]{b},new Guid[0]).Count==0,"empty marks never widen");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.CurrentView,new Guid[0],new[]{c}).Count==0,"empty view never widens");
            Assert(WorkspaceScanSelection.ForScope(pending,WorkspaceScanScope.CurrentView,new[]{Guid.NewGuid(),a},new Guid[0]).SequenceEqual(new[]{a}),"scope cannot include ineligible rows");
            rejected=false;
            try {WorkspaceScanSelection.ForScope(pending,(WorkspaceScanScope)99,new[]{b},new[]{c});} catch(ArgumentOutOfRangeException){rejected=true;}
            Assert(rejected,"unknown scope fails closed");
            Console.WriteLine("PASS: 18 Design C native scan-selection policy checks.");
        }
        private static void Assert(bool yes,string detail)
        {
            if(!yes)throw new Exception("Design C scan selection failed: "+detail);
        }
    }
}
