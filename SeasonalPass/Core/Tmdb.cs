using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SeasonalPass.Core
{
    /// <summary>The token was rejected (401 or 403). Scanning stops asking TMDb for the rest of the run.</summary>
    public sealed class TmdbAuthException : Exception
    {
        public TmdbAuthException()
            : base("TMDb rejected the access token")
        {
        }
    }

    /// <summary>
    /// Reads a movie's keywords from The Movie Database. The token goes only in the Authorization header; it is never
    /// put in a URL, a log line or an exception message.
    /// </summary>
    public sealed class TmdbClient
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;

        public TmdbClient(string token, HttpMessageHandler? handler = null, string baseUrl = "https://api.themoviedb.org/3", Func<TimeSpan, CancellationToken, Task>? delay = null)
        {
            _http = handler == null ? new HttpClient() : new HttpClient(handler, false);
            _http.Timeout = TimeSpan.FromSeconds(20);
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            _baseUrl = baseUrl.TrimEnd('/');
            _delay = delay ?? ((t, ct) => Task.Delay(t, ct));
        }

        /// <summary>
        /// Lower-case keyword names for a movie. An empty list means TMDb has no keywords (or no such movie).
        /// Null means the lookup failed for a reason worth retrying later (network, server error), so nothing should be cached.
        /// Throws <see cref="TmdbAuthException"/> when the token is rejected.
        /// </summary>
        public async Task<IReadOnlyList<string>?> GetMovieKeywordsAsync(string tmdbId, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(tmdbId) || !tmdbId.All(char.IsDigit))
            {
                return Array.Empty<string>();
            }

            for (var attempt = 0; attempt < 2; attempt++)
            {
                HttpResponseMessage resp;
                try
                {
                    resp = await _http.GetAsync($"{_baseUrl}/movie/{tmdbId}/keywords", ct).ConfigureAwait(false);
                }
                catch (HttpRequestException)
                {
                    return null;
                }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested)
                {
                    return null;
                }

                using (resp)
                {
                    if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                    {
                        throw new TmdbAuthException();
                    }

                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        return Array.Empty<string>();
                    }

                    if ((int)resp.StatusCode == 429)
                    {
                        if (attempt == 0)
                        {
                            var wait = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                            await _delay(wait > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : wait, ct).ConfigureAwait(false);
                            continue;
                        }

                        return null;
                    }

                    if (!resp.IsSuccessStatusCode)
                    {
                        return null;
                    }

                    try
                    {
                        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                        if (!doc.RootElement.TryGetProperty("keywords", out var arr) || arr.ValueKind != JsonValueKind.Array)
                        {
                            return Array.Empty<string>();
                        }

                        return arr.EnumerateArray()
                            .Select(k => k.TryGetProperty("name", out var n) ? n.GetString() : null)
                            .Where(n => !string.IsNullOrWhiteSpace(n))
                            .Select(n => n!.Trim().ToLowerInvariant())
                            .Distinct()
                            .ToList();
                    }
                    catch (JsonException)
                    {
                        return null;
                    }
                }
            }

            return null;
        }
    }

    /// <summary>Keyword names (lower case, exact) that count as evidence for a holiday. Kept strict on purpose.</summary>
    public static class HolidayKeywords
    {
        private static readonly Dictionary<string, string[]> Names = new()
        {
            ["christmas"] = new[] { "christmas" },
            ["halloween"] = new[] { "halloween" },
            ["thanksgiving"] = new[] { "thanksgiving" },
        };

        public static IReadOnlyList<string> For(string holidayKey)
            => Names.TryGetValue(holidayKey, out var n) ? n : Array.Empty<string>();
    }

    /// <summary>Keywords already fetched, so a rescan does not ask TMDb again. Failures are never cached.</summary>
    public sealed class KeywordCache
    {
        public static readonly TimeSpan Ttl = TimeSpan.FromDays(30);
        private readonly object _lock = new();
        private readonly string _path;
        private readonly Dictionary<string, CacheEntry> _entries;

        public KeywordCache(string folder)
        {
            _path = Path.Combine(folder, "SeasonalPass.tmdb.json");
            _entries = JsonFile.Load(_path, () => new Dictionary<string, CacheEntry>());
        }

        public IReadOnlyList<string>? Get(string tmdbId, DateTime nowUtc)
        {
            lock (_lock)
            {
                return _entries.TryGetValue(tmdbId, out var e) && nowUtc - e.FetchedUtc < Ttl ? e.Names : null;
            }
        }

        public void Put(string tmdbId, IReadOnlyList<string> names, DateTime nowUtc)
        {
            lock (_lock)
            {
                _entries[tmdbId] = new CacheEntry { Names = names.ToList(), FetchedUtc = nowUtc };
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                JsonFile.Save(_path, _entries);
            }
        }

        public sealed class CacheEntry
        {
            public List<string> Names { get; set; } = new();
            public DateTime FetchedUtc { get; set; }
        }
    }
}
