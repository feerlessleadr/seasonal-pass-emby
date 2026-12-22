using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Users;
using SeasonalPass.Configuration;
using SeasonalPass.Core;

namespace SeasonalPass.Services
{
    /// <summary>The result of one row check: when, whether it was a dry run, and what it did or would do.</summary>
    public sealed record RowCheck(DateTime AtUtc, bool DryRun, string[] Lines);

    /// <summary>Adds and removes the seasonal home sections for the chosen users.</summary>
    public sealed class RowSwitcher
    {
        private readonly IUserManager _users;
        private readonly ILibraryManager _library;
        private readonly ILogger _log;
        private readonly Journal _journal;
        private readonly object _runLock = new object();
        private readonly object _lastLock = new object();
        private RowCheck _last = new RowCheck(DateTime.MinValue, false, Array.Empty<string>());

        /// <summary>What the most recent row check did (kept in memory, so it is empty after a restart until the next check).</summary>
        public RowCheck Last { get { lock (_lastLock) { return _last; } } }

        public RowSwitcher(IUserManager users, ILibraryManager library, ILogger log, Journal journal)
        {
            _users = users;
            _library = library;
            _log = log;
            _journal = journal;
        }

        /// <summary>Runs one pass for <paramref name="today"/>. Returns human-readable lines describing what happened (or would).</summary>
        public List<string> Run(PluginConfiguration cfg, DateTime today, CancellationToken ct)
        {
            // One check at a time: a save, a scan and the schedule can all ask for one.
            lock (_runLock)
            {
                return RunOnce(cfg, today, ct);
            }
        }

        private List<string> RunOnce(PluginConfiguration cfg, DateTime today, CancellationToken ct)
        {
            var report = new List<string>();
            var tagIds = FindTagIds(cfg.TagPrefix);
            report.Add($"{today:yyyy-MM-dd}: tags found: {(tagIds.Count == 0 ? "none" : string.Join(", ", tagIds.Keys))}.");

            var settings = cfg.Users.ToDictionary(u => u.UserId.ToLowerInvariant(), u => u);
            var allUsers = _users.GetUserList(new UserQuery());

            // Users that were selected before but are not now still get their rows taken away.
            var targets = allUsers.Where(u => settings.ContainsKey(u.Id.ToString("N")) || _journal.For(u.Id.ToString("N")).Count > 0).ToList();
            foreach (var user in targets)
            {
                ct.ThrowIfCancellationRequested();
                var uid = user.Id.ToString("N");
                var want = new List<DesiredRow>();
                if (settings.TryGetValue(uid, out var s))
                {
                    var family = s.Content == ContentLevel.FamilyOnly;
                    var candidate = RowPlanner.Desired(cfg.Holidays, today, key => tagIds.ContainsKey(key), family, s.HiddenLibraryIds, s.RowSortOrder ?? cfg.RowSortOrder, s.RowPlayed ?? cfg.RowPlayed);
                    foreach (var row in candidate)
                    {
                        // Emby already limits a row to what this user may see, so a row can end up empty for them
                        // (their libraries, parental limit, blocked tags). An empty row is worse than no row.
                        if (HasVisibleItems(user, row, tagIds[row.TagKey]))
                        {
                            want.Add(row);
                        }
                        else
                        {
                            report.Add($"{user.Name}: skip '{row.Title}' (nothing in it that this user can see)");
                        }
                    }
                }

                // A user who never edited their home screen has NO stored sections: Emby shows its default rows (My Media,
                // Continue Watching, Latest ...) on the fly. The moment we store one row, the stored list is the whole home
                // screen, so the defaults vanish. Store the defaults first (what Emby's own editor does before a first save).
                // This also repairs a user an older version already left with only our rows.
                var stored = _users.GetHomeSections(user.InternalId, ct).Sections;
                var ours0 = _journal.For(uid).Select(o => o.SectionId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (want.Count > 0 && stored.All(x => ours0.Contains(x.Id)))
                {
                    report.Add($"{user.Name}: saving the default home screen rows so they stay next to the seasonal rows{(cfg.DryRun ? " (dry run)" : string.Empty)}");
                    if (!cfg.DryRun)
                    {
                        if (stored.Length > 0)
                        {
                            _users.DeleteHomeSections(user.InternalId, stored.Select(x => x.Id).ToArray(), ct);
                        }

                        _journal.Set(uid, new List<OwnedRow>());
                        foreach (var d in LegacyDefaults(user, ct))
                        {
                            _users.AddHomeSection(user.InternalId, d, ct);
                        }
                    }
                }

                var live = _users.GetHomeSections(user.InternalId, ct).Sections.Select(x => x.Id).ToHashSet();
                // Rows the journal remembers but the user already deleted by hand are simply forgotten.
                var owned = _journal.For(uid).Where(o => live.Contains(o.SectionId)).ToList();
                var plan = RowPlanner.Diff(want, owned);

                foreach (var r in plan.ToRemove)
                {
                    report.Add($"{user.Name}: remove '{r.HolidayKey}/{r.Variant}'{(cfg.DryRun ? " (dry run)" : string.Empty)}");
                }

                foreach (var r in plan.ToAdd)
                {
                    report.Add($"{user.Name}: add '{r.Title}' [{r.TagKey}]{(cfg.DryRun ? " (dry run)" : string.Empty)}");
                }

                if (cfg.DryRun)
                {
                    if (cfg.RowPlacement != RowPlace.End)
                    {
                        report.Add($"{user.Name}: dry run is on, so the seasonal rows are not added or moved");
                    }

                    continue;
                }

                if (plan.ToRemove.Count > 0)
                {
                    _users.DeleteHomeSections(user.InternalId, plan.ToRemove.Select(r => r.SectionId).ToArray(), ct);
                    owned = owned.Where(o => !plan.ToRemove.Contains(o)).ToList();
                }

                foreach (var r in plan.ToAdd)
                {
                    var section = new ContentSection
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        SectionType = "items",
                        CustomName = r.Title,
                        ItemTypes = r.ItemTypes,
                        ExcludedFolders = r.HiddenLibraryIds ?? Array.Empty<string>(),
                    };
                    section.Query.TagIds = new[] { tagIds[r.TagKey].ToString() };
                    var (sortBy, sortOrder) = RowOrder.Fields(r.Sort);
                    section.SortBy = string.Join(",", sortBy);
                    section.SortOrder = sortOrder;
                    section.Query.IsPlayed = RowOrder.IsPlayed(r.Played);
                    _users.AddHomeSection(user.InternalId, section, ct);
                    owned.Add(new OwnedRow(section.Id, r.HolidayKey, r.Variant));
                }

                if (cfg.RowPlacement != RowPlace.End)
                {
                    var where = cfg.RowPlacement == RowPlace.Top ? "the top, right after My Media" : "after the first " + Math.Max(0, cfg.RowsBefore) + " rows";
                    if (owned.Count == 0)
                    {
                        report.Add($"{user.Name}: no seasonal rows to place right now");
                    }
                    else
                    {
                        var sections = _users.GetHomeSections(user.InternalId, ct).Sections;
                        var order = sections.Select(x => x.Id).ToList();
                        var ours = owned.Select(o => o.SectionId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var media = sections.Where(x => string.Equals(x.SectionType, "userviews", StringComparison.OrdinalIgnoreCase)).Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var to = RowPlacer.NewIndex(order, ours, cfg.RowPlacement, Math.Max(0, cfg.RowsBefore), media);
                        if (to != null)
                        {
                            _users.MoveHomeSections(user.InternalId, ours.ToArray(), to.Value, ct);
                            report.Add($"{user.Name}: moved the seasonal rows to {where}");
                        }
                        else
                        {
                            report.Add($"{user.Name}: seasonal rows already at {where} ({order.Count} rows on the home screen: {string.Join(", ", sections.Select(x => string.IsNullOrEmpty(x.CustomName) ? x.Name : x.CustomName))})");
                        }
                    }
                }

                _journal.Set(uid, owned);
            }

            lock (_lastLock) { _last = new RowCheck(DateTime.UtcNow, cfg.DryRun, report.ToArray()); }
            _log.Info("SeasonalPass: " + string.Join(" | ", report));
            return report;
        }

        /// <summary>
        /// The rows Emby shows a user who has no stored home screen, built the way Emby's own API builds them (decompiled 4.10.1.0,
        /// GetLegacyHomeSections): the user's old "homesectionN" preferences, else My Media, Continue Watching, Continue Listening,
        /// Live TV (if allowed) and Latest media. Stored as Emby stores them (one "Latest" section for all libraries).
        /// </summary>
        private IEnumerable<ContentSection> LegacyDefaults(User user, CancellationToken ct)
        {
            var settings = _users.GetUserSettings(user.InternalId, ct);
            var types = new List<string>();
            for (var i = 0; i <= 7; i++)
            {
                if (!settings.TryGetValue("homesection" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), out var v))
                {
                    v = i switch { 0 => "smalllibrarytiles", 1 => "resume", 2 => "resumeaudio", 3 => "livetv", 5 => "latestmediablock", _ => "none" };
                }

                if (v == "latestmedia") { v = "latestmediablock"; }
                else if (v == "livetv") { v = "onnow"; }
                types.Add(v);
            }

            foreach (var type in types)
            {
                var t = type;
                var section = new ContentSection { Id = t, ExcludedFolders = Array.Empty<string>(), IncludeNextUpInResume = true, ItemTypes = Array.Empty<string>() };
                switch (t)
                {
                    case "latestmediablock":
                        section.ExcludedFolders = user.Configuration.LatestItemsExcludes;
                        if (user.Configuration.HidePlayedInLatest) { section.Query.IsPlayed = false; }
                        break;
                    case "smalllibrarytiles":
                        t = "userviews";
                        section.CardSizeOffset = -1;
                        section.ExcludedFolders = user.Configuration.MyMediaExcludes;
                        break;
                    case "librarybuttons":
                        t = "userviews";
                        section.ViewType = "buttons";
                        section.ExcludedFolders = user.Configuration.MyMediaExcludes;
                        break;
                    case "resume":
                        section.ExcludedFolders = user.Configuration.LatestItemsExcludes;
                        section.IncludeNextUpInResume = !types.Contains("nextup", StringComparer.OrdinalIgnoreCase);
                        break;
                    case "resumeaudio":
                    case "latestmoviereleases":
                    case "latestepisodereleases":
                        section.ExcludedFolders = user.Configuration.LatestItemsExcludes;
                        break;
                    case "onnow":
                        if (!user.Policy.EnableLiveTvAccess) { continue; }
                        break;
                    case "nextup":
                        t = "resume";
                        section.ItemTypes = new[] { "Episode" };
                        break;
                    case "activerecordings": case "studio": case "boxset": case "collections": case "container":
                    case "playlists": case "genre": case "items": case "playlist": case "tag":
                        break;
                    default:
                        continue;
                }

                section.SectionType = t;
                yield return section;
            }
        }

        /// <summary>Asks Emby the same question the row will ask, as this user: does the row have at least one item?</summary>
        private bool HasVisibleItems(User user, DesiredRow row, long tagId)
        {
            var query = new InternalItemsQuery(user)
            {
                IncludeItemTypes = row.ItemTypes,
                Recursive = true,
                TagIds = new[] { tagId },
                ExcludeUserViewIdStrings = row.HiddenLibraryIds ?? Array.Empty<string>(),
                IsPlayed = RowOrder.IsPlayed(row.Played),
                Limit = 1,
            };
            return _library.GetItemList(query).Length > 0;
        }

        /// <summary>Maps the tag name without the prefix ("christmas", "christmas-family") to the tag's internal id. A tag exists only while an item carries it.</summary>
        private Dictionary<string, long> FindTagIds(string prefix)
        {
            var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var tags = _library.GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { "Tag" } });
            foreach (var t in tags)
            {
                if (t.Name != null && t.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    result[t.Name.Substring(prefix.Length)] = t.InternalId;
                }
            }

            return result;
        }
    }
}
