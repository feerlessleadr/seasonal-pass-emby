using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;
using SeasonalPass.Host;

namespace SeasonalPass.Services
{
    /// <summary>Scheduled task (daily) that finds holiday movies and episodes and tags them.</summary>
    public class ScanLibraryTask : IScheduledTask
    {
        public string Name => "Find holiday movies and episodes";

        public string Key => "SeasonalPassScan";

        public string Description => "Looks at every movie and episode, tags the holiday ones (for example holiday-christmas) and queues unsure ones for review. Only plans changes, until dry run is turned off in the plugin settings.";

        public string Category => "Seasonal Pass";

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            return new[] { new TaskTriggerInfo { Type = "DailyTrigger", TimeOfDayTicks = TimeSpan.FromHours(3).Ticks } };
        }

        public Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var host = SeasonalPassHost.Instance ?? throw new InvalidOperationException("Seasonal Pass is not running yet");
            var cfg = Plugin.Instance?.Configuration ?? throw new InvalidOperationException("Seasonal Pass settings are not loaded");
            host.Tagger.Run(cfg, cancellationToken);
            host.Switcher.Run(cfg, DateTime.Now, cancellationToken); // rows for newly tagged titles show up now, not at the next check
            progress.Report(100);
            return Task.CompletedTask;
        }
    }
}
