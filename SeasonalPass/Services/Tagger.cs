using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using SeasonalPass.Configuration;
using SeasonalPass.Core;

namespace SeasonalPass.Services
{
    /// <summary>What one scan did (or, in a dry run, would do). Kept in memory and returned by the API.</summary>
    public sealed class ScanReport
    {
        public DateTime AtUtc { get; set; }
        public bool DryRun { get; set; }
        public bool Running { get; set; }
        public int Scanned { get; set; }
        public int TagsAdded { get; set; }
        public int TagsRemoved { get; set; }
        public int Queued { get; set; }
        public List<string> Samples { get; set; } = new();
        public int TmdbLookups { get; set; }
        public int TmdbFromCache { get; set; }
        public int TmdbFailed { get; set; }
        public string? Warning { get; set; }
        public string? Error { get; set; }
    }

    /// <summary>Scans movies and episodes, classifies them and writes (or, in a dry run, only plans) holiday tags.</summary>
    public sealed class Tagger
    {
        private const int PageSize = 500;
        private const int MaxSamples = 60;
        private readonly ILibraryManager _library;
        private readonly ILogger _log;
        private readonly TagLedger _ledger;
        private readonly ReviewQueue _queue;
        private readonly KeywordCache _keywords;
        private TmdbClient? _tmdb;
        private bool _tmdbRejected;
        private readonly object _gate = new();

        public Tagger(ILibraryManager library, ILogger log, TagLedger ledger, ReviewQueue queue, KeywordCache keywords)
        {
            _library = library;
            _log = log;
            _ledger = ledger;
            _queue = queue;
            _keywords = keywords;
        }

        public ReviewQueue Queue => _queue;

        public ScanReport Last { get; private set; } = new();

        /// <summary>How many titles carry this tag because of us (shown on the settings page).</summary>
        public int TaggedCount(string tag) => _ledger.CountWithTag(tag);

        /// <summary>Runs one scan. Only one runs at a time; a second call while one is running returns the running report.</summary>
        public ScanReport Run(PluginConfiguration cfg, CancellationToken ct)
        {
            lock (_gate)
            {
                if (Last.Running)
                {
                    return Last;
                }

                Last = new ScanReport { AtUtc = DateTime.UtcNow, DryRun = cfg.DryRun, Running = true };
            }

            var report = Last;
            try
            {
                var (holidays, maxLevel) = Prepare(cfg, report);
                var scope = cfg.IncludedLibraryIds.Select(s => long.TryParse(s, out var id) ? id : 0).Where(id => id != 0).ToArray();

                var seen = new HashSet<long>();
                var start = 0;
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var page = _library.GetItemList(new InternalItemsQuery
                    {
                        IncludeItemTypes = new[] { "Movie", "Episode" },
                        Recursive = true,
                        ParentIds = scope,
                        StartIndex = start,
                        Limit = PageSize,
                        OrderBy = new[] { ("SortName", SortOrder.Ascending) },
                    });
                    if (page.Length == 0)
                    {
                        break;
                    }

                    foreach (var item in page)
                    {
                        report.Scanned++;
                        seen.Add(item.InternalId);
                        HandleItem(item, holidays, cfg, maxLevel, report);
                    }

                    start += page.Length;
                    if (page.Length < PageSize)
                    {
                        break;
                    }
                }

                if (scope.Length > 0)
                {
                    SweepOutOfScope(seen, cfg, report);
                }

                if (!cfg.DryRun)
                {
                    _ledger.Save();
                }

                _keywords.Save();
                _queue.Save();
                _log.Info($"SeasonalPass scan{(cfg.DryRun ? " (dry run)" : string.Empty)}: scanned {report.Scanned}, tags added {report.TagsAdded}, removed {report.TagsRemoved}, queued {report.Queued}, TMDb lookups {report.TmdbLookups} (cached {report.TmdbFromCache}, failed {report.TmdbFailed})");
            }
            catch (OperationCanceledException)
            {
                report.Error = "Cancelled";
            }
            catch (Exception ex)
            {
                report.Error = ex.Message;
                _log.ErrorException("SeasonalPass scan failed", ex);
            }
            finally
            {
                report.Running = false;
            }

            return report;
        }

        // Shared set-up for a full scan and for re-scanning chosen titles.
        private (List<Holiday> Holidays, int? MaxLevel) Prepare(PluginConfiguration cfg, ScanReport report)
        {
            var holidays = cfg.Holidays.Where(h => h.Enabled && Classifier.KnownHolidays.Contains(h.Key)).ToList();
            var maxLevel = BaseItem.LocalizationManager.GetRatingLevel(cfg.FamilyMaxRating ?? string.Empty);
            if (maxLevel is null)
            {
                report.Warning = $"Emby does not know the rating '{cfg.FamilyMaxRating}', so no title counts as family friendly. Pick a rating in the settings.";
            }

            _tmdbRejected = false;
            _tmdb = cfg.UseTmdb && !string.IsNullOrWhiteSpace(cfg.TmdbToken) ? new TmdbClient(cfg.TmdbToken.Trim()) : null;
            if (cfg.UseTmdb && _tmdb == null)
            {
                report.Warning = (report.Warning == null ? string.Empty : report.Warning + " ") + "TMDb is turned on but no token is saved, so keywords are not used.";
            }

            return (holidays, maxLevel);
        }

        private readonly object _rescanGate = new();

        /// <summary>
        /// Looks at just these titles again with the current rules and settings, and applies the result (or, in a dry run, only plans it).
        /// Returns null when a full scan is running. The report is separate from <see cref="Last"/>, which keeps describing the last full scan.
        /// </summary>
        public ScanReport? Rescan(PluginConfiguration cfg, IEnumerable<long> itemIds)
        {
            lock (_rescanGate)
            {
                if (Last.Running)
                {
                    return null;
                }

                var report = new ScanReport { AtUtc = DateTime.UtcNow, DryRun = cfg.DryRun };
                var (holidays, maxLevel) = Prepare(cfg, report);
                foreach (var id in itemIds.Distinct())
                {
                    var item = _library.GetItemById(id);
                    if (item is not (MediaBrowser.Controller.Entities.Movies.Movie or Episode))
                    {
                        continue;
                    }

                    report.Scanned++;
                    HandleItem(item, holidays, cfg, maxLevel, report);
                }

                if (!cfg.DryRun)
                {
                    _ledger.Save();
                }

                _keywords.Save();
                _queue.Save();
                return report;
            }
        }

        /// <summary>A holiday tag the plugin added on its own (no decision from the owner), shaped like a review entry.</summary>
        public sealed record AutoTagged(long ItemId, string Holiday, string Type, string Name, string? SeriesName, double Score, List<string> Reasons, string Status);

        private IEnumerable<(long ItemId, string Holiday)> AutoTaggedKeys(PluginConfiguration cfg)
        {
            var keys = cfg.Holidays.Where(h => Classifier.KnownHolidays.Contains(h.Key)).Select(h => (h.Key, Tag: TagNames.Holiday(cfg.TagPrefix, h.Key))).ToList();
            foreach (var (itemId, owned) in _ledger.Items())
            {
                foreach (var (key, tag) in keys)
                {
                    if (!owned.Contains(tag, StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var status = _queue.Find(itemId, key)?.Status;
                    if (status != ReviewStatus.Approved && status != ReviewStatus.Rejected)
                    {
                        yield return (itemId, key);
                    }
                }
            }
        }

        /// <summary>How many holiday tags the plugin added without a decision from the owner (cheap: no library lookups).</summary>
        public int AutoTaggedCount(PluginConfiguration cfg) => AutoTaggedKeys(cfg).Count();

        /// <summary>The holiday tags the plugin added without a decision from the owner, best score first. Reads each title from the library.</summary>
        public List<AutoTagged> AutoTaggedList(PluginConfiguration cfg)
        {
            var holidays = cfg.Holidays.Where(h => Classifier.KnownHolidays.Contains(h.Key)).ToList();
            var result = new List<AutoTagged>();
            foreach (var group in AutoTaggedKeys(cfg).GroupBy(k => k.ItemId))
            {
                var item = _library.GetItemById(group.Key);
                if (item is not (MediaBrowser.Controller.Entities.Movies.Movie or Episode))
                {
                    continue;
                }

                var facts = BuildFacts(item, null, true);
                var all = new Dictionary<string, Classification>();
                foreach (var h in holidays)
                {
                    all[h.Key] = Classifier.Classify(facts, h.Key, airWindow: h.Window);
                }

                var scored = Classifier.BestFit(all);
                foreach (var (_, holiday) in group)
                {
                    var c = scored[holiday];
                    result.Add(new AutoTagged(group.Key, holiday, facts.Type, facts.Name, facts.SeriesName, c.Score, c.Reasons.ToList(), "Auto"));
                }
            }

            return result.OrderByDescending(r => r.Score).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private ItemFacts BuildFacts(BaseItem item, ScanReport? report, bool cacheOnly)
        {
            return new ItemFacts(
                item.GetType().Name,
                item.Name ?? string.Empty,
                (item as IHasSeriesName)?.SeriesName,
                item.Overview,
                item.Genres ?? Array.Empty<string>(),
                item.PremiereDate?.DateTime,
                item is MediaBrowser.Controller.Entities.Movies.Movie ? Keywords(item, report, cacheOnly) : null);
        }

        /// <summary>One holiday's tag on one title, as the Review tab shows it.</summary>
        public sealed record HolidayView(string Key, string State, double Score, List<string> Reasons, bool HasTag, bool Ours);

        /// <summary>
        /// Every enabled holiday for one title: what the rules say, what you decided, and whether the tag is on.
        /// Null when Emby no longer has the title. Uses only cached TMDb keywords (no network).
        /// </summary>
        public List<HolidayView>? HolidayViews(PluginConfiguration cfg, long itemId)
        {
            var item = _library.GetItemById(itemId);
            if (item is not (MediaBrowser.Controller.Entities.Movies.Movie or Episode))
            {
                return null;
            }

            var holidays = cfg.Holidays.Where(h => h.Enabled && Classifier.KnownHolidays.Contains(h.Key)).ToList();
            var facts = BuildFacts(item, null, true);
            var all = new Dictionary<string, Classification>();
            foreach (var h in holidays)
            {
                all[h.Key] = Classifier.Classify(facts, h.Key, airWindow: h.Window);
            }

            var scored = Classifier.BestFit(all);
            var tags = item.Tags ?? Array.Empty<string>();
            var result = new List<HolidayView>();
            foreach (var h in holidays)
            {
                var tag = TagNames.Holiday(cfg.TagPrefix, h.Key);
                var has = tags.Contains(tag, StringComparer.OrdinalIgnoreCase);
                var ours = _ledger.Owns(itemId, tag);
                var entry = _queue.Find(itemId, h.Key);
                var c = scored[h.Key];
                // a decided entry keeps the evidence it was made with; otherwise show what the rules see now
                var decided = entry != null && entry.Status != ReviewStatus.Pending;
                var reasons = decided && entry!.Reasons.Count > 0 ? entry.Reasons : c.Reasons.ToList();
                var score = decided ? entry!.Score : c.Score;
                result.Add(new HolidayView(h.Key, HolidayStates.StateOf(entry?.Status, has, ours, c.Decision), score, reasons, has, ours));
            }

            return result;
        }

        private void HandleItem(BaseItem item, List<Holiday> holidays, PluginConfiguration cfg, int? maxLevel, ScanReport report)
        {
            var facts = BuildFacts(item, report, false);
            var genres = facts.Genres;

            var familyOk = FamilyRule.IsFamilyFriendly(item.GetInheritedParentalRatingValue(), maxLevel, cfg.UnratedIsFamily, genres, cfg.ExcludeHorrorFromFamily);
            var tags = item.Tags ?? Array.Empty<string>();
            var changed = false;
            var newTags = tags.ToList();

            // Score every holiday first, then let a sure match for one holiday rule out a mere maybe for another.
            var all = new Dictionary<string, Classification>();
            foreach (var x in holidays)
            {
                all[x.Key] = Classifier.Classify(facts, x.Key, airWindow: x.Window);
            }

            var scored = Classifier.BestFit(all);

            foreach (var h in holidays)
            {
                var tag = TagNames.Holiday(cfg.TagPrefix, h.Key);
                var familyTag = TagNames.Family(cfg.TagPrefix, h.Key);
                var c = scored[h.Key];
                var has = tags.Contains(tag, StringComparer.OrdinalIgnoreCase);
                var hasFamily = tags.Contains(familyTag, StringComparer.OrdinalIgnoreCase);
                var entry = _queue.Find(item.InternalId, h.Key);
                var outcome = TagPlanner.Plan(c.Decision, has, _ledger.Owns(item.InternalId, tag), entry?.Status);
                var familyAction = FamilyRule.PlanFamilyTag(FamilyRule.HolidayTagWillBePresent(has, outcome.Action), familyOk, hasFamily, _ledger.Owns(item.InternalId, familyTag));

                if (outcome.Queue)
                {
                    _queue.Upsert(new ReviewEntry
                    {
                        ItemId = item.InternalId,
                        Holiday = h.Key,
                        Type = facts.Type,
                        Name = facts.Name,
                        SeriesName = facts.SeriesName,
                        Score = c.Score,
                        Reasons = c.Reasons.ToList(),
                    });
                    report.Queued++;
                }
                else if (outcome.DropPending)
                {
                    _queue.DropPending(item.InternalId, h.Key);
                }

                changed |= Apply(outcome.Action, tag, item.InternalId, newTags, cfg, report, facts, c);
                changed |= Apply(familyAction, familyTag, item.InternalId, newTags, cfg, report, facts, c);
            }

            if (changed)
            {
                item.Tags = newTags.ToArray();
                _library.UpdateItem(item, item.GetParent(), ItemUpdateType.MetadataEdit);
            }
        }

        /// <summary>TMDb keywords for a movie, from the cache or from TMDb. Null when unavailable; never throws for a bad lookup.</summary>
        private IReadOnlyList<string>? Keywords(BaseItem item, ScanReport? report, bool cacheOnly = false)
        {
            if (!cacheOnly && (_tmdb == null || _tmdbRejected))
            {
                return null;
            }

            var id = item.GetProviderId(MetadataProviders.Tmdb);
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            var cached = _keywords.Get(id, DateTime.UtcNow);
            if (cached != null)
            {
                if (report != null)
                {
                    report.TmdbFromCache++;
                }

                return cached;
            }

            if (cacheOnly || report == null || _tmdb == null)
            {
                return null;
            }

            try
            {
                report.TmdbLookups++;
                var names = _tmdb.GetMovieKeywordsAsync(id, CancellationToken.None).GetAwaiter().GetResult();
                if (names == null)
                {
                    report.TmdbFailed++;
                    return null;
                }

                _keywords.Put(id, names, DateTime.UtcNow);
                return names;
            }
            catch (TmdbAuthException)
            {
                _tmdbRejected = true;
                report.Warning = (report.Warning == null ? string.Empty : report.Warning + " ") + "TMDb rejected the access token, so keywords were not used. Check the token in the settings.";
                return null;
            }
        }

        private bool Apply(TagAction action, string tag, long itemId, List<string> newTags, PluginConfiguration cfg, ScanReport report, ItemFacts f, Classification c)
        {
            if (action == TagAction.None)
            {
                return false;
            }

            var add = action == TagAction.Add;
            if (add)
            {
                report.TagsAdded++;
            }
            else
            {
                report.TagsRemoved++;
            }

            Sample(report, add ? "+" : "-", tag, f, c);
            if (cfg.DryRun)
            {
                return false;
            }

            if (add)
            {
                newTags.Add(tag);
                _ledger.Add(itemId, tag);
            }
            else
            {
                newTags.RemoveAll(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
                _ledger.Remove(itemId, tag);
            }

            return true;
        }

        /// <summary>
        /// When the scan is limited to some libraries, tags we added earlier to titles outside them are taken off
        /// (only tags in our own ledger), and ledger entries for deleted items are forgotten.
        /// </summary>
        private void SweepOutOfScope(HashSet<long> seen, PluginConfiguration cfg, ScanReport report)
        {
            foreach (var (itemId, owned) in _ledger.Items().Where(x => !seen.Contains(x.ItemId)))
            {
                var item = _library.GetItemById(itemId);
                if (item == null)
                {
                    if (!cfg.DryRun)
                    {
                        foreach (var t in owned)
                        {
                            _ledger.Remove(itemId, t);
                        }
                    }

                    continue;
                }

                var current = (item.Tags ?? Array.Empty<string>()).ToList();
                var drop = owned.Where(t => current.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
                foreach (var t in drop)
                {
                    report.TagsRemoved++;
                    if (report.Samples.Count < MaxSamples)
                    {
                        report.Samples.Add($"- {t}: {item.Name} (outside the scanned libraries)");
                    }
                }

                if (!cfg.DryRun)
                {
                    foreach (var t in owned)
                    {
                        _ledger.Remove(itemId, t);
                    }

                    if (drop.Count > 0)
                    {
                        current.RemoveAll(t => drop.Contains(t, StringComparer.OrdinalIgnoreCase));
                        item.Tags = current.ToArray();
                        _library.UpdateItem(item, item.GetParent(), ItemUpdateType.MetadataEdit);
                    }
                }
            }
        }

        private static void Sample(ScanReport report, string sign, string tag, ItemFacts f, Classification c)
        {
            if (report.Samples.Count < MaxSamples)
            {
                var who = f.SeriesName != null ? f.SeriesName + " - " + f.Name : f.Name;
                report.Samples.Add($"{sign} {tag}: {who} ({c.Score:0.00}; {string.Join(", ", c.Reasons)})");
            }
        }

        /// <summary>
        /// Applies the owner's approve/reject choice to the queue; tags follow when the title is looked at again.
        /// A title with no entry yet (a sure match tagged without review, or a holiday nothing matched) gets one, so it can be
        /// rejected or added by hand. Only movies and episodes, and only holidays the classifier knows.
        /// </summary>
        public int Decide(PluginConfiguration cfg, IEnumerable<(long ItemId, string Holiday)> items, bool approve)
        {
            var n = 0;
            foreach (var (itemId, holiday) in items)
            {
                if (_queue.Find(itemId, holiday) == null && !CreateEntry(cfg, itemId, holiday, approve))
                {
                    continue;
                }

                if (_queue.Decide(itemId, holiday, approve))
                {
                    n++;
                    // an entry you made yourself keeps saying what you last did to it
                    var e = _queue.Find(itemId, holiday);
                    if (e != null && e.Reasons.RemoveAll(r => r == AddedByYou || r == RejectedByYou) > 0)
                    {
                        e.Reasons.Add(approve ? AddedByYou : RejectedByYou);
                    }
                }
            }

            _queue.Save();
            return n;
        }

        private const string AddedByYou = "added by you";
        private const string RejectedByYou = "rejected by you";

        private bool CreateEntry(PluginConfiguration cfg, long itemId, string holiday, bool approve)
        {
            if (!Classifier.KnownHolidays.Contains(holiday))
            {
                return false;
            }

            var item = _library.GetItemById(itemId);
            if (item is not (MediaBrowser.Controller.Entities.Movies.Movie or Episode))
            {
                return false;
            }

            var facts = BuildFacts(item, null, true);
            var window = cfg.Holidays.FirstOrDefault(h => h.Key == holiday)?.Window;
            var c = Classifier.Classify(facts, holiday, airWindow: window);
            var reasons = c.Reasons.ToList();
            reasons.Add(approve ? AddedByYou : RejectedByYou);
            _queue.Upsert(new ReviewEntry
            {
                ItemId = itemId,
                Holiday = holiday,
                Type = facts.Type,
                Name = facts.Name,
                SeriesName = facts.SeriesName,
                Score = c.Score,
                Reasons = reasons,
            });
            return true;
        }

        /// <summary>Takes decisions back: the entries return to the waiting list (until the rules are applied to them again).</summary>
        public int Undecide(IEnumerable<(long ItemId, string Holiday)> items)
        {
            var n = items.Count(i => _queue.Reset(i.ItemId, i.Holiday));
            _queue.Save();
            return n;
        }
    }
}
