using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;
using SeasonalPass.Core;
using SeasonalPass.Host;

namespace SeasonalPass.Services
{
    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/Status", "GET", Summary = "Last scan, review counts and active settings.")]
    public class StatusRequest : IReturn<object>
    {
    }

    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/Scan", "POST", Summary = "Starts a scan in the background (a dry run unless dry run is off in the settings).")]
    public class StartScanRequest : IReturn<object>
    {
    }

    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/CheckRows", "POST", Summary = "Runs the seasonal row check now and returns what it did (nothing is changed in a dry run).")]
    public class CheckRowsRequest : IReturn<object>
    {
    }

    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/Review", "GET", Summary = "The review queue. Status: Pending (default), Approved, Rejected.")]
    public class ReviewRequest : IReturn<object>
    {
        public string? Status { get; set; }

        public string? Holiday { get; set; }

        public int Skip { get; set; }

        public int Take { get; set; } = 50;
    }

    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/Review/Decide", "POST", Summary = "Approves or rejects queue entries. Items are written as 'itemId:holiday'. Tags follow on the next scan.")]
    public class DecideRequest : IReturn<object>
    {
        public string[] Items { get; set; } = Array.Empty<string>();

        public bool Approve { get; set; }

        /// <summary>True takes the decisions back (entries return to Pending); Approve is then ignored.</summary>
        public bool Reset { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/Review/Rescan", "POST", Summary = "Looks at chosen titles again with the current rules. Items are written as 'itemId:holiday'. Reset first puts decided entries back to Pending.")]
    public class RescanRequest : IReturn<object>
    {
        public string[] Items { get; set; } = Array.Empty<string>();

        public bool Reset { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/SeasonalPass/Review/Holidays", "GET", Summary = "Every holiday tag for the given titles (Ids: comma separated, at most 100): what the rules say and what was decided.")]
    public class HolidayTagsRequest : IReturn<object>
    {
        public string? Ids { get; set; }
    }

    public class SeasonalPassApiService : IService
    {
        private static SeasonalPassHost Host => SeasonalPassHost.Instance ?? throw new InvalidOperationException("Seasonal Pass is not running yet");

        public object Get(StatusRequest request)
        {
            var cfg = Plugin.Instance!.Configuration;
            var counts = Host.Tagger.Queue.Counts();
            var today = DateTime.Now.Date;
            var holidays = (cfg.Holidays ?? new List<Holiday>()).Select(h =>
            {
                var (start, end) = h.Window.NextRange(today);
                return new Dictionary<string, object?>
                {
                    ["Key"] = h.Key,
                    ["Active"] = h.Window.IsActive(today),
                    ["Start"] = start.ToString("yyyy-MM-dd"),
                    ["End"] = end.ToString("yyyy-MM-dd"),
                    ["Tagged"] = Host.Tagger.TaggedCount(TagNames.Holiday(cfg.TagPrefix, h.Key)),
                };
            }).ToList();
            return new Dictionary<string, object?>
            {
                ["Today"] = today.ToString("yyyy-MM-dd"),
                ["Holidays"] = holidays,
                ["DryRun"] = cfg.DryRun,
                ["LastScan"] = Host.Tagger.Last,
                ["LastRowCheck"] = Host.Switcher.Last,
                ["Pending"] = counts.GetValueOrDefault(ReviewStatus.Pending),
                ["Approved"] = counts.GetValueOrDefault(ReviewStatus.Approved),
                ["Rejected"] = counts.GetValueOrDefault(ReviewStatus.Rejected),
                ["Auto"] = Host.Tagger.AutoTaggedCount(cfg),
            };
        }

        public object Post(CheckRowsRequest request)
        {
            var cfg = Plugin.Instance!.Configuration;
            Host.Switcher.Run(cfg, DateTime.Now, CancellationToken.None);
            return Host.Switcher.Last;
        }

        public object Post(StartScanRequest request)
        {
            var cfg = Plugin.Instance!.Configuration;
            if (Host.Tagger.Last.Running)
            {
                return new Dictionary<string, object> { ["Started"] = false, ["Reason"] = "A scan is already running" };
            }

            Task.Run(() => { Host.Tagger.Run(cfg, CancellationToken.None); Host.Switcher.Run(cfg, DateTime.Now, CancellationToken.None); });
            return new Dictionary<string, object> { ["Started"] = true, ["DryRun"] = cfg.DryRun };
        }

        private static List<Tagger.AutoTagged> _autoSnapshot = new();
        private static readonly object AutoLock = new();

        public object Get(ReviewRequest request)
        {
            if (string.Equals(request.Status, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                // Built once when the first page is asked for, then paged from that snapshot (reading every title is the slow part).
                List<Tagger.AutoTagged> snap;
                lock (AutoLock)
                {
                    if (request.Skip <= 0)
                    {
                        _autoSnapshot = Host.Tagger.AutoTaggedList(Plugin.Instance!.Configuration);
                    }

                    snap = _autoSnapshot;
                }

                var rows = string.IsNullOrWhiteSpace(request.Holiday) ? snap : snap.Where(a => a.Holiday == request.Holiday).ToList();
                var take = Math.Clamp(request.Take <= 0 ? 50 : request.Take, 1, 500);
                return new Dictionary<string, object> { ["Total"] = rows.Count, ["Items"] = rows.Skip(Math.Max(0, request.Skip)).Take(take).ToList() };
            }

            ReviewStatus? status = ReviewStatus.Pending;
            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                status = Enum.TryParse<ReviewStatus>(request.Status, true, out var s) ? s : ReviewStatus.Pending;
            }

            var (items, total) = Host.Tagger.Queue.Page(status, string.IsNullOrWhiteSpace(request.Holiday) ? null : request.Holiday, request.Skip, request.Take <= 0 ? 50 : request.Take);
            return new Dictionary<string, object> { ["Total"] = total, ["Items"] = items };
        }

        public object Get(HolidayTagsRequest request)
        {
            var cfg = Plugin.Instance!.Configuration;
            var result = new Dictionary<string, object?>();
            var ids = (request.Ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => long.TryParse(s, out var id) ? id : 0).Where(id => id != 0).Distinct().Take(100);
            foreach (var id in ids)
            {
                result[id.ToString()] = Host.Tagger.HolidayViews(cfg, id);
            }

            return result;
        }

        private static List<(long, string)> ParseItems(string[]? items)
        {
            var parsed = new List<(long, string)>();
            foreach (var raw in items ?? Array.Empty<string>())
            {
                var parts = raw.Split(':', 2);
                if (parts.Length == 2 && long.TryParse(parts[0], out var id))
                {
                    parsed.Add((id, parts[1]));
                }
            }

            return parsed;
        }

        public object Post(RescanRequest request)
        {
            var parsed = ParseItems(request.Items);
            if (request.Reset)
            {
                Host.Tagger.Undecide(parsed);
            }

            var report = Host.Tagger.Rescan(Plugin.Instance!.Configuration, parsed.Select(p => p.Item1));
            if (report == null)
            {
                return new Dictionary<string, object> { ["Busy"] = true };
            }

            // Where each requested title ended up: waiting for review, or settled by the rules (tagged or ruled out).
            var waiting = parsed.Count(p => Host.Tagger.Queue.Find(p.Item1, p.Item2)?.Status == ReviewStatus.Pending);
            return new Dictionary<string, object>
            {
                ["Busy"] = false,
                ["Requested"] = parsed.Count,
                ["Waiting"] = waiting,
                ["Scanned"] = report.Scanned,
                ["TagsAdded"] = report.TagsAdded,
                ["TagsRemoved"] = report.TagsRemoved,
                ["DryRun"] = report.DryRun,
                ["Samples"] = report.Samples,
            };
        }

        public object Post(DecideRequest request)
        {
            var parsed = ParseItems(request.Items);

            var updated = request.Reset ? Host.Tagger.Undecide(parsed) : Host.Tagger.Decide(Plugin.Instance!.Configuration, parsed, request.Approve);
            return new Dictionary<string, object> { ["Updated"] = updated };
        }
    }
}
