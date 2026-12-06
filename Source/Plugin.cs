using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Playnite.SDK;
using Playnite.SDK.Plugins;

[assembly: AssemblyTitle("Smart Metadata Matcher")]
[assembly: AssemblyCompany("HyunCafe")]
[assembly: AssemblyProduct("Smart Metadata Matcher")]
[assembly: AssemblyDescription("Review IGDB candidates and enrich missing Playnite metadata with user approval") ]
[assembly: AssemblyVersion("0.5.119.0")]
[assembly: AssemblyFileVersion("0.5.119.0")]

namespace SmartMetadataMatcher
{
    public sealed class SmartMetadataMatcherPlugin : GenericPlugin
    {
        private static readonly Guid PluginId = new Guid("11D77564-F56F-5BF3-9CBB-7BB0CB427537");
        public override Guid Id { get { return PluginId; } }

        public SmartMetadataMatcherPlugin(IPlayniteAPI api) : base(api) { }

        public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args)
        {
            yield return new MainMenuItem
            {
                Description = "Open Library Workspace...",
                MenuSection = "@Smart Metadata Matcher",
                Action = a => OpenWorkspace(() =>
                    new LibraryWorkspacePreview(PlayniteApi, GetPluginUserDataPath()).Show())
            };
        }
        public override IEnumerable<GameMenuItem> GetGameMenuItems(GetGameMenuItemsArgs args)
        {
            if (args.Games == null || !args.Games.Any()) yield break;
            yield return new GameMenuItem {
                Description = "Open in Smart Metadata Matcher",
                Action = a => {
                    if (a.Games == null || !a.Games.Any()) return;
                    var ids = new HashSet<Guid>(a.Games.Select(game => game.Id));
                    OpenWorkspace(() => new LibraryWorkspacePreview(PlayniteApi, GetPluginUserDataPath()).Show(ids));
                }
            };
        }

        private void OpenWorkspace(Action open)
        {
            try { open(); }
            catch (Exception ex)
            {
                PlayniteApi.Dialogs.ShowErrorMessage("Library Workspace could not open: " + ex.Message,
                    "Smart Metadata Matcher");
            }
        }
    }
}
