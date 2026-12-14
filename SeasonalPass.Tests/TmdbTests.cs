using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    internal sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();
        public List<HttpRequestMessage> Requests { get; } = new();

        public FakeHandler Then(HttpStatusCode code, string body = "{}", Action<HttpResponseMessage>? tweak = null)
        {
            _responses.Enqueue(_ =>
            {
                var r = new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                tweak?.Invoke(r);
                return r;
            });
            return this;
        }

        public FakeHandler ThenThrow()
        {
            _responses.Enqueue(_ => throw new HttpRequestException("network down"));
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue()(request));
        }
    }

    public class TmdbClientTests
    {
        private const string Token = "SECRET-TOKEN-123";
        private static TmdbClient Make(FakeHandler h, Func<TimeSpan, CancellationToken, Task>? delay = null)
            => new(Token, h, "https://tmdb.test/3", delay ?? ((_, _) => Task.CompletedTask));

        [Fact]
        public async Task ParsesKeywordNamesLowerCasedAndDistinct()
        {
            var h = new FakeHandler().Then(HttpStatusCode.OK, "{\"id\":5,\"keywords\":[{\"id\":1,\"name\":\"Christmas\"},{\"id\":2,\"name\":\" santa claus \"},{\"id\":3,\"name\":\"christmas\"}]}");
            var names = await Make(h).GetMovieKeywordsAsync("5", CancellationToken.None);
            Assert.Equal(new[] { "christmas", "santa claus" }, names);
        }

        [Fact]
        public async Task SendsTokenOnlyInTheAuthorizationHeader()
        {
            var h = new FakeHandler().Then(HttpStatusCode.OK, "{\"keywords\":[]}");
            await Make(h).GetMovieKeywordsAsync("5", CancellationToken.None);
            var req = h.Requests.Single();
            Assert.Equal("https://tmdb.test/3/movie/5/keywords", req.RequestUri!.ToString());
            Assert.DoesNotContain(Token, req.RequestUri.ToString());
            Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
            Assert.Equal(Token, req.Headers.Authorization.Parameter);
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized)]
        [InlineData(HttpStatusCode.Forbidden)]
        public async Task RejectedTokenThrowsWithoutLeakingIt(HttpStatusCode code)
        {
            var h = new FakeHandler().Then(code);
            var ex = await Assert.ThrowsAsync<TmdbAuthException>(() => Make(h).GetMovieKeywordsAsync("5", CancellationToken.None));
            Assert.DoesNotContain(Token, ex.ToString());
        }

        [Fact]
        public async Task UnknownMovieIsAnEmptyList()
            => Assert.Empty((await Make(new FakeHandler().Then(HttpStatusCode.NotFound)).GetMovieKeywordsAsync("5", CancellationToken.None))!);

        [Fact]
        public async Task RateLimitWaitsOnceThenRetries()
        {
            var waited = new List<TimeSpan>();
            var h = new FakeHandler()
                .Then((HttpStatusCode)429, "{}", r => r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(3)))
                .Then(HttpStatusCode.OK, "{\"keywords\":[{\"name\":\"halloween\"}]}");
            var names = await Make(h, (t, _) => { waited.Add(t); return Task.CompletedTask; }).GetMovieKeywordsAsync("5", CancellationToken.None);
            Assert.Equal(new[] { "halloween" }, names);
            Assert.Equal(new[] { TimeSpan.FromSeconds(3) }, waited);
        }

        [Fact]
        public async Task RateLimitTwiceGivesUpWithNull()
        {
            var h = new FakeHandler().Then((HttpStatusCode)429).Then((HttpStatusCode)429);
            Assert.Null(await Make(h).GetMovieKeywordsAsync("5", CancellationToken.None));
        }

        [Fact]
        public async Task LongRetryAfterIsCapped()
        {
            var waited = new List<TimeSpan>();
            var h = new FakeHandler()
                .Then((HttpStatusCode)429, "{}", r => r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(10)))
                .Then(HttpStatusCode.OK, "{\"keywords\":[]}");
            await Make(h, (t, _) => { waited.Add(t); return Task.CompletedTask; }).GetMovieKeywordsAsync("5", CancellationToken.None);
            Assert.Equal(TimeSpan.FromSeconds(30), waited.Single());
        }

        [Fact]
        public async Task ServerErrorNetworkErrorAndBadJsonAreNullNotCached()
        {
            Assert.Null(await Make(new FakeHandler().Then(HttpStatusCode.InternalServerError)).GetMovieKeywordsAsync("5", CancellationToken.None));
            Assert.Null(await Make(new FakeHandler().ThenThrow()).GetMovieKeywordsAsync("5", CancellationToken.None));
            Assert.Null(await Make(new FakeHandler().Then(HttpStatusCode.OK, "<html>")).GetMovieKeywordsAsync("5", CancellationToken.None));
        }

        [Fact]
        public async Task NonNumericIdNeverCallsTheNetwork()
        {
            var h = new FakeHandler();
            Assert.Empty((await Make(h).GetMovieKeywordsAsync("../../x", CancellationToken.None))!);
            Assert.Empty(h.Requests);
        }

        [Fact]
        public async Task MissingKeywordsPropertyIsEmpty()
            => Assert.Empty((await Make(new FakeHandler().Then(HttpStatusCode.OK, "{\"id\":1}")).GetMovieKeywordsAsync("5", CancellationToken.None))!);
    }

    public class KeywordRuleTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sp-tests-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private static ItemFacts Movie(string name, params string[] keywords)
            => new("Movie", name, null, null, Array.Empty<string>(), null, keywords);

        [Fact]
        public void ExactKeywordTagsAMovieWithNoTextEvidence()
        {
            var c = Classifier.Classify(Movie("Plain Title", "christmas"), "christmas");
            Assert.Equal(Decision.Tag, c.Decision);
            Assert.Contains("tmdb keyword: christmas", c.Reasons);
        }

        [Fact]
        public void UnrelatedKeywordsDoNothing()
            => Assert.Equal(Decision.None, Classifier.Classify(Movie("Plain Title", "winter", "family", "christmas tree"), "christmas").Decision);

        [Fact]
        public void KeywordsForAnotherHolidayDoNotCount()
            => Assert.Equal(Decision.None, Classifier.Classify(Movie("Plain Title", "halloween"), "christmas").Decision);

        [Fact]
        public void KeywordMatchIgnoresCase()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Movie("Plain Title", "Thanksgiving"), "thanksgiving").Decision);

        [Fact]
        public void NoKeywordsLeavesTextRulesUnchanged()
            => Assert.Equal(Decision.Tag, Classifier.Classify(new ItemFacts("Movie", "Christmas Vacation", null, null, Array.Empty<string>(), null), "christmas").Decision);

        [Fact]
        public void CacheHonorsTtlAndRoundTrips()
        {
            var now = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
            var c = new KeywordCache(_dir);
            c.Put("5", new[] { "christmas" }, now);
            c.Put("6", Array.Empty<string>(), now);
            c.Save();
            var again = new KeywordCache(_dir);
            Assert.Equal(new[] { "christmas" }, again.Get("5", now.AddDays(29)));
            Assert.NotNull(again.Get("6", now.AddDays(1)));
            Assert.Null(again.Get("5", now.AddDays(31)));
            Assert.Null(again.Get("7", now));
        }

        [Fact]
        public void CacheFileNeverContainsAToken()
        {
            var c = new KeywordCache(_dir);
            c.Put("5", new[] { "christmas" }, DateTime.UtcNow);
            c.Save();
            Assert.DoesNotContain("Bearer", File.ReadAllText(Path.Combine(_dir, "SeasonalPass.tmdb.json")));
        }
    }
}
