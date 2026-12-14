using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using SeasonalPass.Configuration;

// Emby reads the plugin id from the assembly GUID attribute. Generated 2026-12-14; never change it.
[assembly: Guid("c23ebe2c-4898-4d05-812e-63ab06f11886")]

namespace SeasonalPass
{
    /// <summary>Seasonal Pass: tags holiday titles and shows them as home rows only inside their date window.</summary>
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
            Instance = this;
            DataFolder = applicationPaths.DataPath;
        }

        public static Plugin? Instance { get; private set; }

        public string DataFolder { get; }

        public override string Name => "Seasonal Pass";

        public override string Description => "Shows Christmas, Halloween, Thanksgiving and other holiday movies and episodes as home-screen rows, only during their season.";

        public override Guid Id => new Guid("c23ebe2c-4898-4d05-812e-63ab06f11886");

        public IEnumerable<PluginPageInfo> GetPages()
        {
            var ns = GetType().Namespace;
            return new[]
            {
                new PluginPageInfo { Name = "SeasonalPass", EmbeddedResourcePath = ns + ".Configuration.SeasonalPass.html", EnableInMainMenu = true },
                new PluginPageInfo { Name = "SeasonalPassjs", EmbeddedResourcePath = ns + ".Configuration.SeasonalPass.js" },
            };
        }
    }
}
