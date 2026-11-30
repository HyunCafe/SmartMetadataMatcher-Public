using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartMetadataMatcher
{
    // Pure selection policy. This authorizes read-only IGDB lookups only;
    // marks are never carried into identity verification or import approval.
    internal enum WorkspaceScanScope { EntireLibrary, CurrentView, MarkedGames, SelectedGames }

    internal static class WorkspaceScanSelection
    {
        // Explicit scope never widens when a view or marked selection is empty.
        internal static List<Guid> ForScope(IEnumerable<Guid> eligible, WorkspaceScanScope scope,
            IEnumerable<Guid> shown, IEnumerable<Guid> marked, IEnumerable<Guid> highlighted=null)
        {
            if (eligible == null || shown == null || marked == null)
                throw new ArgumentNullException("scope inputs");
            IEnumerable<Guid> selected;
            switch (scope)
            {
                case WorkspaceScanScope.EntireLibrary: return eligible.Where(id=>id!=Guid.Empty).Distinct().ToList();
                case WorkspaceScanScope.CurrentView: selected=shown; break;
                case WorkspaceScanScope.MarkedGames: selected=marked; break;
                case WorkspaceScanScope.SelectedGames:
                    if (highlighted==null) throw new ArgumentNullException("highlighted");
                    selected=highlighted.Intersect(shown); break;
                default: throw new ArgumentOutOfRangeException("scope");
            }
            var allowed=new HashSet<Guid>(selected);
            return eligible.Where(id=>id!=Guid.Empty && allowed.Contains(id)).Distinct().ToList();
        }
    }
}
