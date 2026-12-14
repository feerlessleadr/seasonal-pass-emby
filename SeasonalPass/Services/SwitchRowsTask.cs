using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;
using SeasonalPass.Host;

namespace SeasonalPass.Services
{
    /// <summary>Scheduled task (every 15 minutes) that turns seasonal rows on and off.</summary>
    public class SwitchRowsTask : IScheduledTask
    {
        public string Name => "Switch seasonal home rows";

        public string Key => "SeasonalPassSwitchRows";

        public string Description => "Adds holiday rows for the chosen users when a season starts and removes them when it ends. Logs only, until dry run is turned off in the plugin settings.";

        public string Category => "Seasonal Pass";

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        {
            return new[] { new TaskTriggerInfo { Type = "IntervalTrigger", IntervalTicks = TimeSpan.FromMinutes(15).Ticks } };
        }

        public Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var host = SeasonalPassHost.Instance ?? throw new InvalidOperationException("Seasonal Pass is not running yet");
            var cfg = Plugin.Instance?.Configuration ?? throw new InvalidOperationException("Seasonal Pass settings are not loaded");
            host.Switcher.Run(cfg, DateTime.Now, cancellationToken);
            progress.Report(100);
            return Task.CompletedTask;
        }
    }
}
