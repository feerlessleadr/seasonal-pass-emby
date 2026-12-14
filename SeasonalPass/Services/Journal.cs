using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SeasonalPass.Core;

namespace SeasonalPass.Services
{
    /// <summary>
    /// Remembers which home sections Seasonal Pass created, per user, so it never touches a section it did not make.
    /// Stored as SeasonalPass.journal.json next to Emby's plugin data.
    /// </summary>
    public sealed class Journal
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
        private readonly object _lock = new();
        private readonly string _path;
        private Dictionary<string, List<OwnedRow>> _byUser = new();

        public Journal(string folder)
        {
            Directory.CreateDirectory(folder);
            _path = Path.Combine(folder, "SeasonalPass.journal.json");
            if (File.Exists(_path))
            {
                try
                {
                    _byUser = JsonSerializer.Deserialize<Dictionary<string, List<OwnedRow>>>(File.ReadAllText(_path)) ?? new();
                }
                catch (JsonException)
                {
                    _byUser = new();
                }
            }
        }

        public List<OwnedRow> For(string userId)
        {
            lock (_lock)
            {
                return _byUser.TryGetValue(userId, out var rows) ? rows.ToList() : new List<OwnedRow>();
            }
        }

        public void Set(string userId, IEnumerable<OwnedRow> rows)
        {
            lock (_lock)
            {
                _byUser[userId] = rows.ToList();
                File.WriteAllText(_path, JsonSerializer.Serialize(_byUser, Options));
            }
        }

        public IReadOnlyCollection<string> Users()
        {
            lock (_lock)
            {
                return _byUser.Keys.ToList();
            }
        }
    }
}
