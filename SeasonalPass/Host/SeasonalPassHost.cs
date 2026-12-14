using System;
using System.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;
using SeasonalPass.Services;

namespace SeasonalPass.Host
{
    /// <summary>
    /// Server entry point. Emby creates scheduled tasks itself and cannot inject services into them, so the
    /// services live here and the task reads them from <see cref="Instance"/>.
    /// </summary>
    public sealed class SeasonalPassHost : IServerEntryPoint
    {
        public SeasonalPassHost(IUserManager users, ILibraryManager library, ILogManager logManager)
        {
            var log = logManager.GetLogger("SeasonalPass");
            var folder = Path.Combine(Plugin.Instance?.DataFolder ?? Path.GetTempPath(), "SeasonalPass");
            Switcher = new RowSwitcher(users, library, log, new Journal(folder));
            Tagger = new Tagger(library, log, new Core.TagLedger(folder), new Core.ReviewQueue(folder), new Core.KeywordCache(folder));
            Instance = this;
        }

        public static SeasonalPassHost? Instance { get; private set; }

        public RowSwitcher Switcher { get; }

        public Tagger Tagger { get; }

        public void Run()
        {
        }

        public void Dispose()
        {
            Instance = null;
        }
    }
}
