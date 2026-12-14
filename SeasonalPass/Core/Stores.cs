using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SeasonalPass.Core
{
    public enum ReviewStatus
    {
        Pending = 0,
        Approved = 1,
        Rejected = 2,
    }

    /// <summary>One borderline (or owner-decided) item for one holiday.</summary>
    public sealed class ReviewEntry
    {
        public long ItemId { get; set; }
        public string Holiday { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? SeriesName { get; set; }
        public double Score { get; set; }
        public List<string> Reasons { get; set; } = new();
        public ReviewStatus Status { get; set; }
    }

    /// <summary>Small JSON-file store shared by the ledger and the review queue.</summary>
    internal static class JsonFile
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        public static T Load<T>(string path, Func<T> fallback)
        {
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? fallback() : fallback();
            }
            catch (JsonException)
            {
                return fallback();
            }
        }

        public static void Save<T>(string path, T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
            File.Move(tmp, path, true);
        }
    }

    /// <summary>
    /// Remembers which tags Seasonal Pass itself added to which items, so a tag you added by hand is never removed.
    /// </summary>
    public sealed class TagLedger
    {
        private readonly object _lock = new();
        private readonly string _path;
        private readonly Dictionary<string, List<string>> _owned;

        public TagLedger(string folder)
        {
            _path = Path.Combine(folder, "SeasonalPass.tags.json");
            _owned = JsonFile.Load(_path, () => new Dictionary<string, List<string>>());
        }

        public bool Owns(long itemId, string tag)
        {
            lock (_lock)
            {
                return _owned.TryGetValue(itemId.ToString(), out var tags) && tags.Contains(tag, StringComparer.OrdinalIgnoreCase);
            }
        }

        public void Add(long itemId, string tag)
        {
            lock (_lock)
            {
                var key = itemId.ToString();
                if (!_owned.TryGetValue(key, out var tags))
                {
                    _owned[key] = tags = new List<string>();
                }

                if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
                {
                    tags.Add(tag);
                }
            }
        }

        public void Remove(long itemId, string tag)
        {
            lock (_lock)
            {
                var key = itemId.ToString();
                if (_owned.TryGetValue(key, out var tags))
                {
                    tags.RemoveAll(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
                    if (tags.Count == 0)
                    {
                        _owned.Remove(key);
                    }
                }
            }
        }

        /// <summary>How many items carry this tag from us.</summary>
        public int CountWithTag(string tag)
        {
            lock (_lock)
            {
                return _owned.Values.Count(tags => tags.Contains(tag, StringComparer.OrdinalIgnoreCase));
            }
        }

        /// <summary>Every item id and the tags we added to it (a copy).</summary>
        public List<(long ItemId, string[] Tags)> Items()
        {
            lock (_lock)
            {
                return _owned.Select(kv => (long.Parse(kv.Key), kv.Value.ToArray())).ToList();
            }
        }

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _owned.Values.Sum(v => v.Count);
                }
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                JsonFile.Save(_path, _owned);
            }
        }
    }

    /// <summary>Borderline items waiting for the owner, plus the owner's past approvals and rejections (so they are not asked twice).</summary>
    public sealed class ReviewQueue
    {
        private readonly object _lock = new();
        private readonly string _path;
        private readonly List<ReviewEntry> _entries;

        public ReviewQueue(string folder)
        {
            _path = Path.Combine(folder, "SeasonalPass.review.json");
            _entries = JsonFile.Load(_path, () => new List<ReviewEntry>());
        }

        public ReviewEntry? Find(long itemId, string holiday)
        {
            lock (_lock)
            {
                return _entries.FirstOrDefault(e => e.ItemId == itemId && e.Holiday == holiday);
            }
        }

        /// <summary>Adds or refreshes a Pending entry. Approved and Rejected entries are left exactly as the owner decided.</summary>
        public void Upsert(ReviewEntry entry)
        {
            lock (_lock)
            {
                var existing = _entries.FirstOrDefault(e => e.ItemId == entry.ItemId && e.Holiday == entry.Holiday);
                if (existing == null)
                {
                    _entries.Add(entry);
                }
                else if (existing.Status == ReviewStatus.Pending)
                {
                    existing.Score = entry.Score;
                    existing.Reasons = entry.Reasons;
                    existing.Name = entry.Name;
                    existing.SeriesName = entry.SeriesName;
                }
            }
        }

        /// <summary>Drops a Pending entry that no longer qualifies. Decided entries stay.</summary>
        public void DropPending(long itemId, string holiday)
        {
            lock (_lock)
            {
                _entries.RemoveAll(e => e.ItemId == itemId && e.Holiday == holiday && e.Status == ReviewStatus.Pending);
            }
        }

        public bool Decide(long itemId, string holiday, bool approve)
        {
            lock (_lock)
            {
                var e = _entries.FirstOrDefault(x => x.ItemId == itemId && x.Holiday == holiday);
                if (e == null)
                {
                    return false;
                }

                e.Status = approve ? ReviewStatus.Approved : ReviewStatus.Rejected;
                return true;
            }
        }

        /// <summary>Puts an entry back to Pending (the Undo for a decision).</summary>
        public bool Reset(long itemId, string holiday)
        {
            lock (_lock)
            {
                var e = _entries.FirstOrDefault(x => x.ItemId == itemId && x.Holiday == holiday);
                if (e == null)
                {
                    return false;
                }

                e.Status = ReviewStatus.Pending;
                return true;
            }
        }

        public List<ReviewEntry> List(ReviewStatus? status, string? holiday = null)
        {
            lock (_lock)
            {
                return _entries.Where(e => (status == null || e.Status == status) && (holiday == null || e.Holiday == holiday))
                    .OrderByDescending(e => e.Score).ThenBy(e => e.Name).ToList();
            }
        }

        /// <summary>One page of entries (best score first) and the total that match.</summary>
        public (List<ReviewEntry> Items, int Total) Page(ReviewStatus? status, string? holiday, int skip, int take)
        {
            var all = List(status, holiday);
            return (all.Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, 500)).ToList(), all.Count);
        }

        public Dictionary<ReviewStatus, int> Counts()
        {
            lock (_lock)
            {
                return _entries.GroupBy(e => e.Status).ToDictionary(g => g.Key, g => g.Count());
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                JsonFile.Save(_path, _entries);
            }
        }
    }
}
