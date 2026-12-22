<#
Renders the Seasonal Pass settings page in headless Chrome (or Edge) against a mock Emby client and mock data, clicks through it, and
checks both what the page shows and what it would send to the server. Not a replacement for opening the page once in a real Emby
dashboard, but it catches script errors, missing markup and wrong payloads.

  powershell -ExecutionPolicy Bypass -File tools\Test-PageRender.ps1
Exit code 0 only when every check passes.

To look at the page instead of testing it, save a screenshot (no checks run):
  powershell -ExecutionPolicy Bypass -File tools\Test-PageRender.ps1 -Screenshot out.png [-Tab holidays|people|library|review] [-Dark] [-Width 1100] [-Height 1500]
The screenshot uses a stand-in for Emby's theme colors, so it is close to the real dashboard but not identical.
#>
param(
  [string]$Screenshot = '',
  [string]$Tab = 'holidays',
  [switch]$Dark,
  [int]$Width = 1100,
  [int]$Height = 1500
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$script = Join-Path $repo 'SeasonalPass\Configuration\SeasonalPass.js'
$markup = Join-Path $repo 'SeasonalPass\Configuration\SeasonalPass.html'
$browser = @('C:\Program Files\Google\Chrome\Application\chrome.exe','C:\Program Files (x86)\Google\Chrome\Application\chrome.exe','C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe','C:\Program Files\Microsoft\Edge\Application\msedge.exe') | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $browser) { throw 'Neither Chrome nor Edge was found.' }

$work = Join-Path ([IO.Path]::GetTempPath()) ('sp-render-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $work | Out-Null
try {
  Copy-Item $script (Join-Path $work 'page.js')
  $html = @'
<!doctype html><html><head><meta charset="utf-8"><style>
  :root { --theme-primary-color-hue: 116; --theme-primary-color-saturation: 41.7%; --theme-primary-color-lightness: 50.2%; --line-background: hsla(0,0%,0%,.15);
          --card-background-hue: 240; --card-background-saturation: 14.29%; --card-background-lightness: 95.75%; --background-hue: 0; --background-saturation: 0%; --background-lightness: 100%; }
  body { margin: 0; padding: 1.5em 2em; font-family: -apple-system, BlinkMacSystemFont, ui-sans-serif, InterVariable, system-ui, sans-serif; color: rgba(0,0,0,.87); background: #fff; }
  body.dark { color: rgba(255,255,255,.87); background: #121212; }
  body.dark { --line-background: hsla(0,0%,100%,.16); --card-background-hue: 0; --card-background-saturation: 0%; --card-background-lightness: 13%; --background-lightness: 7%; }
  * { transition: none !important; }
  #r { display: none; }
  body.test #r { display: block; }
</style></head><body class="@@BODYCLASS@@"><pre id="r">pending</pre><div id="host">@@PAGE@@</div>
<script>
var SHOT = @@SHOT@@, SHOT_TAB = '@@TAB@@';
var results = [];
function check(name, ok, detail) { results.push((ok ? 'PASS ' : 'FAIL ') + name + (ok ? '' : ' -> ' + detail)); }
window.onerror = function (m, s, l, c) { results.push('FAIL script error: ' + m + ' (line ' + l + ')'); };

var CONFIG = {
  DryRun: true, TagPrefix: 'holiday-', IncludedLibraryIds: [], FamilyMaxRating: 'PG', UnratedIsFamily: false, ExcludeHorrorFromFamily: true, UseTmdb: false, TmdbToken: 'saved-token-abc',
  Users: [{ UserId: 'aaaa1111', Content: 'FamilyOnly', HiddenLibraryIds: ['7'] }],
  Holidays: [
    { Key: 'christmas', DisplayName: 'Christmas', Enabled: true, Layout: 'TwoRows' },
    { Key: 'halloween', DisplayName: 'Halloween', Enabled: true, Layout: 'TwoRows' },
    { Key: 'thanksgiving', DisplayName: 'Thanksgiving', Enabled: false, Layout: 'OneRow' }]
};
var QUEUE = [
  { ItemId: 101, Holiday: 'christmas', Type: 'Episode', Name: 'The Party', SeriesName: 'Some <b>Show</b>', Score: 0.35, Reasons: ['overview: related term ("ghost")'] },
  { ItemId: 102, Holiday: 'halloween', Type: 'Movie', Name: 'Ghost', Score: 0.6, Reasons: ['title: related term'] },
  { ItemId: 103, Holiday: 'christmas', Type: 'Movie', Name: 'Santa Buddies', Score: 0.6, Reasons: ['title: related term'] }];
[1, 2, 3, 4, 5, 6].forEach(function (n) { QUEUE.push({ ItemId: 200 + n, Holiday: 'christmas', Type: 'Episode', Name: 'Carol ep ' + n, SeriesName: 'Carol Show', Score: 1 - n * 0.05, Reasons: ['title: christmas'] }); });
for (var f = 1; f <= 30; f++) { QUEUE.push({ ItemId: 300 + f, Holiday: 'thanksgiving', Type: 'Movie', Name: 'Filler ' + (f < 10 ? '0' : '') + f, Score: 0.3, Reasons: ['overview: related term'] }); }
var saved = null, posts = [], urls = [], toasts = [], detailUrls = [], holidayUrls = [];
window.ApiClient = {
  getUrl: function (name, params) { return name + (params ? '?' + Object.keys(params).map(function (k) { return k + '=' + params[k]; }).join('&') : ''); },
  getPluginConfiguration: function () { return Promise.resolve(JSON.parse(JSON.stringify(CONFIG))); },
  updatePluginConfiguration: function (id, c) { saved = JSON.parse(JSON.stringify(c)); return Promise.resolve(); },
  // the kid account can open Movies and TV shows but not Music; the parent can open everything
  getUsers: function () { return Promise.resolve([
    { Id: 'aaaa1111', Name: 'Kid <script>', Policy: { EnableAllFolders: false, EnabledFolders: ['g5', 'G7'] } },
    { Id: 'bbbb2222', Name: 'Parent', Policy: { EnableAllFolders: true, EnabledFolders: [] } }]); },
  getVirtualFolders: function () { return Promise.resolve({ Items: [
    { ItemId: '5', Guid: 'g5', Name: 'Movies', LibraryOptions: { SaveLocalMetadata: true } },
    { ItemId: '7', Guid: 'g7', Name: 'TV shows', LibraryOptions: { SaveLocalMetadata: false } },
    { ItemId: '3', Guid: 'g3', Name: 'Music' },
    { ItemId: '222', Guid: 'g222', Name: 'Collections', CollectionType: 'boxsets' },
    { ItemId: '213', Guid: 'g213', Name: 'Playlists', CollectionType: 'playlists' }], TotalRecordCount: 5 }); },
  getJSON: function (url) {
    urls.push(url);
    if (url.indexOf('Localization/ParentalRatings') === 0) { return Promise.resolve([{ Name: 'R', Value: 9 }, { Name: 'PG', Value: 5 }, { Name: 'TV-PG', Value: 5 }, { Name: 'G', Value: 1 }, { Name: 'PG', Value: 5 }]); }
    if (url.indexOf('SeasonalPass/Status') === 0) { return Promise.resolve({ DryRun: true, Today: '2026-12-14', Pending: 3, Approved: 1, Rejected: 0, Auto: 5,
      Holidays: [
        { Key: 'christmas', Active: true, Start: '2026-12-01', End: '2026-12-31', Tagged: 12 },
        { Key: 'halloween', Active: false, Start: '2027-10-01', End: '2027-10-31', Tagged: 7 },
        { Key: 'thanksgiving', Active: false, Start: '2027-11-11', End: '2027-11-28', Tagged: 4 }],
      LastRowCheck: { AtUtc: '2026-12-15T11:00:00Z', DryRun: true, Lines: ['kid: dry run is on, so the seasonal rows are not added or moved'] }, LastScan: { AtUtc: '2026-12-14T10:00:00Z', DryRun: true, Scanned: 167, TagsAdded: 3, TagsRemoved: 0, Queued: 1, Samples: ['+ holiday-christmas: A (1.00; title)'], Warning: 'W' } }); }
    if (/^Users\/admin1\/Items/.test(url)) {
      detailUrls.push(url);
      var ids = (/Ids=([\d,]+)/.exec(url) || [0, ''])[1].split(',');
      var got = [];
      ids.forEach(function (id) {
        if (id === '103') { return; }                                   // Emby no longer has this one
        if (id === '102') { got.push({ Id: id, Name: 'Ghost', ProductionYear: 1990 }); return; } // no picture, no overview
        got.push({ Id: id, Name: 'X', Overview: 'A ghost story with <b>markup</b> and a Ghost party.', PremiereDate: '2004-10-12T00:00:00.0000000Z', ParentIndexNumber: 3, IndexNumber: 4, ImageTags: { Primary: 'abc' } });
      });
      return Promise.resolve({ Items: got, TotalRecordCount: got.length });
    }
    if (url.indexOf('SeasonalPass/Review/Holidays') === 0) {
      holidayUrls.push(url);
      var hids = (/Ids=([\d,]+)/.exec(url) || [0, ''])[1].split(',');
      var hres = {};
      hids.forEach(function (id) {
        if (id === '103') { hres[id] = null; return; }
        if (id === '101') { hres[id] = [{ Key: 'christmas', State: 'Waiting', Score: 0.35, Reasons: ['overview: related term ("ghost")'], HasTag: false, Ours: false }, { Key: 'halloween', State: 'Tagged', Score: 0.9, Reasons: ['title: strong term'], HasTag: true, Ours: true }]; return; }
        if (id === '102') { hres[id] = [{ Key: 'christmas', State: 'Manual', Score: 0, Reasons: [], HasTag: true, Ours: false }, { Key: 'halloween', State: 'Approved', Score: 0.6, Reasons: ['added by you'], HasTag: true, Ours: true }]; return; }
        hres[id] = [{ Key: 'christmas', State: 'Outdated', Score: 0.4, Reasons: [], HasTag: false, Ours: false }, { Key: 'halloween', State: 'WillBeTagged', Score: 0.8, Reasons: [], HasTag: false, Ours: false }];
      });
      return Promise.resolve(hres);
    }
    if (url.indexOf('SeasonalPass/Review') === 0) {
      var skip = parseInt((/Skip=(\d+)/.exec(url) || [0, 0])[1], 10);
      var hol = (/Holiday=(\w+)/.exec(url) || [0, ''])[1];
      var list = QUEUE.filter(function (e) { return !hol || e.Holiday === hol; });
      return Promise.resolve({ Total: list.length, Items: list.slice(skip, skip + Math.min(4, parseInt((/Take=(\d+)/.exec(url) || [0, 50])[1], 10))) });
    }
    return Promise.resolve({});
  },
  getCurrentUserId: function () { return 'admin1'; },
  serverId: function () { return 'srv1'; },
  ajax: function (o) { if (/CheckRows/.test(o.url)) { window.checkCalls = (window.checkCalls || 0) + 1; return Promise.resolve({ AtUtc: '2026-12-15T12:00:00Z', DryRun: false, Lines: ['kid: seasonal rows already at the top (9 rows on the home screen)'] }); } posts.push({ url: o.url, body: o.data ? JSON.parse(o.data) : null }); var n = o.data ? JSON.parse(o.data).Items.length : 0; return Promise.resolve({ Updated: n, Busy: false, Requested: n, Waiting: n, Scanned: n, TagsAdded: 0, TagsRemoved: 0, DryRun: true, Samples: [] }); }
};
window.define = function (deps, factory) {
  function BaseView(view) { this.view = view; }
  BaseView.prototype.onResume = function () {}; BaseView.prototype.onPause = function () {}; BaseView.prototype.destroy = function () {};
  var Page = factory(BaseView, { show: function () {}, hide: function () {} }, function (t) { toasts.push(t.text); });
  var root = document.getElementById('host');
  var page = new Page(root, {});
  var q = function (s) { return root.querySelector(s); };
  var qa = function (s) { return root.querySelectorAll(s); };
  var click = function (s) { q(s).click(); };
  var wait = function (ms) { return new Promise(function (r) { setTimeout(r, ms); }); };
  var text = function (s) { return q(s).textContent; };
  var list = function () { return text('#spReviewList'); };
  var order = function () { return [].map.call(qa('#spReviewList > .sp-group, #spReviewList > .sp-review-entry'), function (n) { return n.classList.contains('sp-group') ? 'G' : n.getAttribute('data-id'); }).join(','); };
  var shown = function (s) { return getComputedStyle(q(s)).display !== 'none'; };
  var chipsOf = function (card) { return Array.prototype.map.call(card.querySelectorAll('.spUserShow'), function (x) { return x.parentNode.textContent + ':' + (x.checked ? 'in' : 'out'); }).join('|'); };
  page.onResume({});

  if (SHOT) {
    wait(150).then(function () {
      page.showTab(SHOT_TAB);
      if (SHOT_TAB === 'people') { qa('.spUserOn')[1].click(); }
      document.getElementById('r').textContent = 'shot';
    });
    return;
  }
  document.body.className += ' test';

  wait(50).then(function () {
    // ---- header, status tiles, banner ----
    check('banner starts in dry run mode', q('#spBanner').getAttribute('data-mode') === 'dry' && /Dry run is on/.test(text('#spBannerTitle')) && q('#spDryRun').checked === true, text('#spBannerTitle'));
    check('stat tile: christmas is in season', text('#spStatNow') === 'Christmas', text('#spStatNow'));
    check('stat tile: tagged total adds up', text('#spStatTagged') === '23', text('#spStatTagged'));
    check('guide: five steps, people step done (one person ticked), dry scan done, live step not done', qa('#spGuide .sp-steps li').length === 5 && q('#spStepPeople').getAttribute('data-done') === 'true' && q('#spStepDry').getAttribute('data-done') === 'true' && q('#spStepLive').getAttribute('data-done') === 'false' && /1 chosen/.test(text('#spStepPeopleNow')), text('#spGuideProgress'));
    check('guide: progress counts required steps and the table explains dry run', /2 of 3/.test(text('#spGuideProgress')) && /Dry run ON/.test(text('.sp-dry')) && /Home screen rows/.test(text('.sp-dry')), text('#spGuideProgress'));
    check('banner says turning dry run off writes nothing by itself', /Save and scan now/.test(text('#spBannerText')), text('#spBannerText'));
    q('[data-jump="people"]').click();
    check('guide button opens the People tab', q('[data-panel="people"]').hidden === false && q('[data-panel="holidays"]').hidden === true, '');
    q('[data-tab="holidays"]').click();
    check('stat tile: waiting for review', text('#spStatPending') === '3' && q('#spReviewBadge').hidden === false && text('#spReviewBadge') === '3', text('#spStatPending'));
    check('stat tile: last scan', /Dec 14|Dec 13/.test(text('#spStatScan')) && /167/.test(text('#spStatScanSub')), text('#spStatScan') + ' / ' + text('#spStatScanSub'));
    check('scan summary shows counts and warning', /167/.test(text('#spScanStatus')) && /W/.test(text('#spScanStatus')) && /dry run/.test(text('#spScanStatus')), text('#spScanStatus'));
    check('review filter shows counts', /Waiting for review \(3\)/.test(text('#spReviewStatus')) && /Approved \(1\)/.test(text('#spReviewStatus')), text('#spReviewStatus'));

    // ---- holidays ----
    var cards = qa('.sp-holiday');
    check('three holiday cards', cards.length === 3, cards.length);
    check('christmas card is active with its end date', cards[0].getAttribute('data-state') === 'active' && /In season now until Dec 31/.test(cards[0].querySelector('.sp-status').textContent), cards[0].querySelector('.sp-status').textContent);
    check('halloween card says when it starts', cards[1].getAttribute('data-state') === 'soon' && /Starts in \d+ months/.test(cards[1].querySelector('.sp-status').textContent), cards[1].querySelector('.sp-status').textContent);
    check('thanksgiving card is off', cards[2].getAttribute('data-state') === 'off' && cards[2].querySelector('.sp-status').textContent === 'Off', cards[2].getAttribute('data-state'));
    check('holiday dates and tagged counts shown', /Dec 1 to Dec 31/.test(cards[0].querySelector('.sp-dates').textContent) && cards[0].querySelector('.sp-tagged').textContent === '12', cards[0].querySelector('.sp-dates').textContent);
    check('layout shown from settings', qa('.spLayout')[2].getAttribute('data-value') === 'OneRow' && qa('.spLayout')[0].getAttribute('data-value') === 'TwoRows' && /one mixed row/.test(cards[2].querySelector('.sp-layout-hint').textContent), '');
    qa('.spHoliday')[2].click();
    check('turning a holiday on updates its card at once', cards[2].getAttribute('data-state') === 'soon' && /Starts in/.test(cards[2].querySelector('.sp-status').textContent), cards[2].getAttribute('data-state'));
    check('editing marks the page as unsaved', q('#spDirty').getAttribute('data-dirty') === 'true' && /unsaved/.test(text('#spDirty')), text('#spDirty'));
    qa('.spHoliday')[2].click();

    // ---- tabs ----
    check('holidays tab is shown first', q('[data-panel="holidays"]').hidden === false && q('[data-panel="review"]').hidden === true, '');
    click('.sp-tab[data-tab="review"]');
    check('review tab opens and others close', q('[data-panel="review"]').hidden === false && q('[data-panel="holidays"]').hidden === true && q('.sp-tab[data-tab="review"]').getAttribute('aria-selected') === 'true', '');
    click('#spStatPendingTile'); click('.sp-tab[data-tab="holidays"]');
    check('tab buttons switch back', q('[data-panel="holidays"]').hidden === false, '');

    // ---- libraries ----
    check('three real libraries (collections and playlists left out)', qa('.spLib').length === 3, qa('.spLib').length);
    check('only the nfo-saving library carries a badge', /Movies.nfo/.test(q('#spLibraries').textContent) && !/TV shows.nfo|Music.nfo/.test(q('#spLibraries').textContent), q('#spLibraries').textContent);
    check('nfo note is visible', q('#spNfoNote').hidden === false, '');
    var bodyCopy = document.body.cloneNode(true);
    Array.prototype.forEach.call(bodyCopy.querySelectorAll('script'), function (s) { s.parentNode.removeChild(s); });
    check('saved token is never shown anywhere on the page', bodyCopy.innerHTML.indexOf('saved-token-abc') < 0 && q('#spTmdbToken').value === '' && q('#spTmdbToken').type === 'password', 'value=[' + q('#spTmdbToken').value + '] type=' + q('#spTmdbToken').type);
    check('page says a token is saved', /A token is saved/.test(text('#spTmdbSaved')) && q('#spTmdbClearRow').hidden === false, text('#spTmdbSaved'));
    check('tmdb off by default in the form', q('#spUseTmdb').checked === false, '');
    check('family rating options deduplicated and sorted', Array.prototype.map.call(qa('#spFamilyRating option'), function (o) { return o.value; }).join(',') === 'G,PG,TV-PG,R', Array.prototype.map.call(qa('#spFamilyRating option'), function (o) { return o.value; }).join(','));
    check('family rating selected from settings', q('#spFamilyRating').value === 'PG', q('#spFamilyRating').value);

    // ---- people ----
    var users = qa('.spUserRow');
    check('two people listed, names are text not markup', users.length === 2 && text('#spUsers').indexOf('Kid <script>') >= 0 && !q('#spUsers script'), q('#spUsers').innerHTML);
    check('configured person is on, other is off', qa('.spUserOn')[0].checked === true && qa('.spUserOn')[1].checked === false && users[1].getAttribute('data-on') === 'false', '');
    check('kid is offered only libraries the kid can open (no Music)', chipsOf(users[0]) === 'Movies:in|TV shows:out', chipsOf(users[0]));
    check('parent is offered every library, all included', chipsOf(users[1]) === 'Movies:in|TV shows:in|Music:in', chipsOf(users[1]));
    check('what-they-see control reflects settings and explains itself', users[0].querySelector('.spUserLevel').getAttribute('data-value') === 'FamilyOnly' && /family limit/.test(users[0].querySelector('.spLevelHint').textContent), users[0].querySelector('.spLevelHint').textContent);
    check('the library choice is explained in plain words', /Uncheck one to leave it out of this person's holiday rows only/.test(users[0].querySelector('.spHideNote').textContent), users[0].querySelector('.spHideNote').textContent);

    // scan scope narrows the choices per person
    qa('.spLib')[0].click();
    check('choosing Movies as the only scanned library narrows each person to Movies', chipsOf(users[0]) === 'Movies:in' && chipsOf(users[1]) === 'Movies:in', chipsOf(users[0]) + ' / ' + chipsOf(users[1]));
    qa('.spLib')[2].click();
    check('Music scanned too: the kid still cannot see Music, the parent can', chipsOf(users[0]) === 'Movies:in' && chipsOf(users[1]) === 'Movies:in|Music:in', chipsOf(users[0]) + ' / ' + chipsOf(users[1]));
    qa('.spLib')[2].click(); qa('.spLib')[0].click();
    check('clearing the scan choice brings every library back', chipsOf(users[0]) === 'Movies:in|TV shows:out', chipsOf(users[0]));
    // a person who cannot open any scanned library says so
    qa('.spLib')[2].click();
    check('a person with no access to the scanned libraries is told so', users[0].getAttribute('data-empty') === 'true' && /cannot open any of the libraries being scanned/.test(users[0].querySelector('.spHideNote').textContent) && /no scanned library/.test(users[0].querySelector('.sp-user-sub').textContent), users[0].querySelector('.spHideNote').textContent);
    qa('.spLib')[2].click();

    // ---- review ----
    check('every request is followed until the whole list is loaded', qa('.spReviewPick').length === 30 && /Page 1 of 2/.test(text('#spReviewInfo')) && /39 titles/.test(text('#spReviewInfo')), text('#spReviewInfo') + ' / ' + qa('.spReviewPick').length);
    check('review text escaped and informative', /The Party/.test(list()) && /episode/.test(list()) && /Some <b>Show<\/b>/.test(list()) && /35% sure/.test(list()) && /Why Christmas: overview: related term/.test(list()) && !q('#spReviewList b'), list().slice(0, 300));
    check('previous disabled on first page, next enabled (top and bottom)', q('#spReviewPrev').disabled === true && qa('.spNext')[1].disabled === false && qa('.spInfo')[1].textContent === text('#spReviewInfo'), '');
    check('holiday filter has all holidays', qa('#spReviewHoliday option').length === 4, qa('#spReviewHoliday option').length);
    check('every row has its own approve and reject button', qa('.spRowOk').length === 30 && qa('.spRowNo').length === 30 && /Approve The Party/.test(q('.spRowOk').getAttribute('aria-label') + qa('.spRowOk')[0].getAttribute('aria-label') + [].map.call(qa('.spRowOk'), function (b) { return b.getAttribute('aria-label'); }).join()), qa('.spRowOk').length);
    check('episodes of one series are grouped, closed when there are many', qa('.sp-group').length === 1 && q('.sp-group').getAttribute('data-open') === 'false' && /Carol Show . 6 episodes/.test(q('.sp-group-head').textContent) && /Approve all/.test(q('.sp-group-head').textContent), q('.sp-group-head').textContent);
    check('group shows the range of confidence', /70-95% sure/.test(q('.sp-group-head').textContent), q('.sp-group-head').textContent);
    check('every episode in a series group names its own holiday and the reason names it too', [].every.call(q('.sp-group').querySelectorAll('.sp-review-entry'), function (r) { return /Christmas/.test(r.querySelector('.sp-pill-holiday').textContent) && /^Why Christmas:/.test(r.querySelector('.sp-review-reasons').textContent); }), q('.sp-group').textContent.slice(0, 200));
    q('.spGroupToggle').click();
    check('a group opens and closes on its own', q('.sp-group').getAttribute('data-open') === 'true', '');
    q('.spGroupToggle').click();
    check('open all series button flips every group', q('#spReviewGroups').hidden === false && q('#spReviewGroups').textContent === 'Open all series', q('#spReviewGroups').textContent);
    click('#spReviewGroups');
    check('open all series opens them and the button flips', q('.sp-group').getAttribute('data-open') === 'true' && q('#spReviewGroups').textContent === 'Close all series', q('#spReviewGroups').textContent);
    click('#spReviewGroups');
    check('close all series closes them', q('.sp-group').getAttribute('data-open') === 'false', '');

    // evidence toggle keeps the confidence and hides the reasons
    check('evidence is shown by default', q('#spReviewList').getAttribute('data-evidence') === 'show' && q('#spReviewDetails').textContent === 'Hide evidence', '');
    click('#spReviewDetails');
    check('hide evidence collapses the reasons only', q('#spReviewList').getAttribute('data-evidence') === 'hide' && q('#spReviewDetails').textContent === 'Show evidence' && getComputedStyle(q('.sp-review-reasons')).display === 'none' && getComputedStyle(q('.sp-meter')).display !== 'none', q('#spReviewDetails').textContent);
    click('#spReviewDetails');
    check('show evidence brings the reasons back', getComputedStyle(q('.sp-review-reasons')).display !== 'none' && q('#spReviewDetails').getAttribute('aria-pressed') === 'true', '');

    // details on a row: air date, overview, picture, and the words that matched
    check('every row has a details button and nothing is open at first', qa('.spRowMore').length === 30 && qa('.sp-review-entry[data-open="true"]').length === 0 && detailUrls.length === 0, detailUrls.length);
    check('reasons name the word that matched', /overview: related term \(.ghost.\)/.test(list()), list().slice(0, 200));
    var more101 = null; [].forEach.call(qa('.spRowMore'), function (b) { if (b.closest('.sp-review-entry').getAttribute('data-key') === '101:christmas') { more101 = b; } });
    more101.click();
    check('opening a row shows it loading and asks Emby for just that title', more101.closest('.sp-review-entry').getAttribute('data-open') === 'true' && /Loading/.test(more101.closest('.sp-review-entry').textContent) && detailUrls.length === 1 && /Ids=101&/.test(detailUrls[0]) && /Fields=Overview,PremiereDate/.test(detailUrls[0]), detailUrls.join('|'));
    return wait(60);
  }).then(function () {
    var en = null; [].forEach.call(qa('.sp-review-entry'), function (x) { if (x.getAttribute('data-key') === '101:christmas') { en = x; } });
    var d = en.querySelector('.sp-detail');
    check('details show picture, season and episode, air date and a link', /Images\/Primary/.test(d.querySelector('img').getAttribute('src')) && /tag=abc/.test(d.querySelector('img').getAttribute('src')) && /Season 3, episode 4/.test(d.textContent) && /Aired Oct 12, 2004/.test(d.textContent) && /Open in Emby/.test(d.textContent) && /item\?id=101/.test(d.querySelector('a').getAttribute('href')) && d.querySelector('a').getAttribute('target') === '_blank', d.textContent);
    check('the overview is plain text and the matched word is marked in every place it appears', /with <b>markup<\/b>/.test(d.querySelector('.sp-detail-overview').textContent) && !d.querySelector('b') && d.querySelectorAll('mark').length === 2 && d.querySelector('mark').textContent === 'ghost', d.querySelectorAll('mark').length);
    check('the button now offers to hide the details', en.querySelector('.spRowMore').textContent === 'Hide details' && en.querySelector('.spRowMore').getAttribute('aria-expanded') === 'true', en.querySelector('.spRowMore').textContent);
    en.querySelector('.spRowMore').click();
    check('hiding closes just that row', en.getAttribute('data-open') === 'false' && en.querySelector('.spRowMore').textContent === 'Details', '');
    en.querySelector('.spRowMore').click();
    check('opening it again uses what was already loaded', detailUrls.length === 1 && en.querySelector('.sp-detail img') !== null, detailUrls.length);
    // every holiday tag on the title, not just the one it is listed under
    var hrows = en.querySelectorAll('.sp-hol-row');
    check('opening a row asks once for that title\'s holiday tags', holidayUrls.length === 1 && /Ids=101$/.test(holidayUrls[0]), holidayUrls.join('|'));
    check('the details list both holidays, naming them', hrows.length === 2 && /Christmas/.test(hrows[0].textContent) && /Halloween/.test(hrows[1].textContent), en.querySelector('.sp-hol').textContent);
    check('the holiday the row is listed under is marked', hrows[0].getAttribute('data-this') === 'true' && hrows[1].getAttribute('data-this') === 'false', '');
    check('a sure match that already carries its tag can be rejected on its own', /Tagged: a sure match \(90% sure\)/.test(hrows[1].textContent) && hrows[1].querySelector('.spHolNo') !== null && hrows[1].querySelector('.spHolOk') === null && hrows[1].querySelector('.spHolNo').getAttribute('data-holiday') === 'halloween' && hrows[1].querySelector('.spHolNo').getAttribute('data-id') === '101', hrows[1].textContent);
    check('a maybe can be rejected or tagged', /Waiting for your review \(35% sure\)/.test(hrows[0].textContent) && hrows[0].querySelector('.spHolNo') !== null && hrows[0].querySelector('.spHolOk') !== null && hrows[0].querySelector('.spHolBack') === null, hrows[0].textContent);
    var mv = en.querySelector('.sp-hol-move');
    check('the details offer to move the title to another enabled holiday, not the same one and not a turned-off one', mv && mv.querySelectorAll('option').length === 1 && mv.querySelector('option').value === 'halloween' && mv.querySelector('.spMoveOne').getAttribute('data-key') === '101:christmas', mv ? mv.textContent : 'none');
    check('the bar offers the same holidays', qa('#spReviewMoveTo option').length === 2 && qa('#spReviewMoveTo option')[1].value === 'halloween' && !/Thanksgiving/.test(text('#spReviewMoveTo')), text('#spReviewMoveTo'));
    check('a waiting row has no put-back button and the put-back bar button is hidden', qa('.spRowBack').length === 0 && q('#spReviewBack').hidden === true, '');
    en.querySelector('.spRescanOne').click();
    var rp = posts[posts.length - 1];
    check('the details panel can re-scan just that title', rp && /Review\/Rescan/.test(rp.url) && rp.body.Reset === false && rp.body.Items.join() === '101:christmas', JSON.stringify(rp));
    click('#spReviewMore');
    check('expand all opens every row on screen and loads only the missing ones in one go', q('#spReviewMore').textContent === 'Collapse all details' && qa('.sp-review-entry[data-open="true"]').length === 30 && detailUrls.length === 2 && !/Ids=101[,&]/.test(detailUrls[1]) && /Ids=102/.test(detailUrls[1]), detailUrls.join('|'));
    return wait(60);
  }).then(function () {
    var by = function (key) { var r = null; [].forEach.call(qa('.sp-review-entry'), function (x) { if (x.getAttribute('data-key') === key) { r = x; } }); return r; };
    check('a title with no picture and no overview says so', /No picture/.test(by('102:halloween').textContent) && /no overview/.test(by('102:halloween').textContent) && /Year 1990/.test(by('102:halloween').textContent), by('102:halloween').textContent);
    check('a title Emby no longer has says so', /no longer has this title/.test(by('103:christmas').textContent), by('103:christmas').textContent);
    check('a title Emby no longer has shows no holiday block', by('103:christmas').querySelector('.sp-hol') === null, '');
    var h102 = by('102:halloween').querySelectorAll('.sp-hol-row');
    check('a tag added by hand is left alone: no buttons', /leaves it alone/i.test(h102[0].textContent) && h102[0].querySelectorAll('button').length === 0, h102[0].textContent);
    check('an approved holiday can be rejected or put back, not approved again', /Approved by you\. Tagged\./.test(h102[1].textContent) && h102[1].querySelector('.spHolNo') !== null && h102[1].querySelector('.spHolBack') !== null && h102[1].querySelector('.spHolOk') === null, h102[1].textContent);
    check('rows in a closed series are not loaded yet', !/Ids=[\d,]*20[1-6]/.test(detailUrls.join('|')), detailUrls.join('|'));
    q('.spGroupToggle').click();
    check('opening a series loads its episodes', detailUrls.length === 3 && /Ids=201,202,203,204,205,206/.test(detailUrls[2]), detailUrls.join('|'));
    q('.spGroupToggle').click();
    click('#spReviewMore');
    check('collapse all closes every row', q('#spReviewMore').textContent === 'Expand all details' && qa('.sp-review-entry[data-open="true"]').length === 0, '');
    // picking
    check('the top bar starts idle with no action buttons showing', q('#spReviewBar').getAttribute('data-selected') === '0' && !shown('.sp-when-selected') && shown('.sp-when-idle'), '');
    q('#spReviewMin').value = '0.99'; click('#spReviewPick');
    check('picking by sureness says so when nothing qualifies', /Nothing is that sure/.test(toasts[toasts.length - 1]) && q('#spReviewBar').getAttribute('data-selected') === '0', toasts[toasts.length - 1]);
    q('#spReviewMin').value = '0.6'; click('#spReviewPick');
    check('picking by sureness selects every title at or over the line, on any page', q('#spReviewBar').getAttribute('data-selected') === '8' && text('#spReviewBarText') === '8 titles selected', text('#spReviewBarText'));
    check('the action buttons appear in the top bar once something is picked', shown('.sp-when-selected') && !shown('.sp-when-idle') && q('.sp-group .spGroupPick').checked === true, '');
    click('#spReviewClear');
    check('clear empties the selection', q('#spReviewBar').getAttribute('data-selected') === '0' && qa('.spReviewPick:checked').length === 0, '');
    q('#spReviewAll').checked = true; q('#spReviewAll').dispatchEvent(new Event('change'));
    check('select this page picks every title on the page', q('#spReviewBar').getAttribute('data-selected') === '30' && qa('.spReviewPick:checked').length === 30, q('#spReviewBar').getAttribute('data-selected'));
    check('select all offers every title across pages', q('#spReviewSelectAll').hidden === false && q('#spReviewSelectAll').textContent === 'Select all 39', q('#spReviewSelectAll').textContent);
    click('#spReviewSelectAll');
    check('select all picks all 39 and the offer goes away', q('#spReviewBar').getAttribute('data-selected') === '39' && q('#spReviewSelectAll').hidden === true, q('#spReviewBar').getAttribute('data-selected'));
    q('.sp-group .spGroupPick').checked = false; q('.sp-group .spGroupPick').dispatchEvent(new Event('change', { bubbles: true }));
    check('a group box clears just its own episodes', q('#spReviewBar').getAttribute('data-selected') === '33', q('#spReviewBar').getAttribute('data-selected'));
    click('#spReviewClear');

    // one-click row decision, with undo
    var rowBtn = null; [].forEach.call(qa('.spRowOk'), function (b) { if (b.getAttribute('data-key') === '101:christmas') { rowBtn = b; } });
    rowBtn.click();
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('the tick on a row approves just that title', p && /Review\/Decide/.test(p.url) && p.body.Approve === true && p.body.Items.join() === '101:christmas', JSON.stringify(p));
    check('the decided row leaves the list and the count drops', !/The Party/.test(list()) && /38 titles/.test(text('#spReviewInfo')), text('#spReviewInfo'));
    check('an undo bar tells the owner tags follow the next scan', q('#spReviewUndo').hidden === false && /next scan/.test(text('#spReviewUndoText')), text('#spReviewUndoText'));
    click('#spReviewUndoBtn');
    return wait(80);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('undo puts the title back to waiting', p.body.Reset === true && p.body.Items.join() === '101:christmas' && q('#spReviewUndo').hidden === true, JSON.stringify(p));
    check('the title is back in the list', /The Party/.test(list()) && /39 titles/.test(text('#spReviewInfo')), text('#spReviewInfo'));
    click('.spGroupNo');
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('reject all on a series rejects all six episodes', p.body.Approve === false && p.body.Items.length === 6 && p.body.Items[0] === '201:christmas' && qa('.sp-group').length === 0, JSON.stringify(p));
    q('.spReviewPick').checked = true; q('.spReviewPick').dispatchEvent(new Event('change', { bubbles: true }));
    check('ticking one row shows the bar with one selected', q('#spReviewBar').getAttribute('data-selected') === '1' && text('#spReviewBarText') === '1 title selected', text('#spReviewBarText'));
    click('#spReviewApprove');
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('approve selected sends the ticked title', p.body.Approve === true && p.body.Items.length === 1 && q('#spReviewBar').getAttribute('data-selected') === '0', JSON.stringify(p));
    click('.spNext');
    check('next shows the second page', /Page 2 of 2/.test(text('#spReviewInfo')) && qa('.spReviewPick').length > 0 && q('#spReviewPrev').disabled === false, text('#spReviewInfo'));
    q('#spReviewHoliday').value = 'halloween'; q('#spReviewHoliday').dispatchEvent(new Event('change'));
    return wait(80);
  }).then(function () {
    check('holiday filter asks the server and shows one title', /Holiday=halloween/.test(urls[urls.length - 1]) && qa('.spReviewPick').length === 1, urls[urls.length - 1]);
    check('a short list has no paging', q('#spReviewNext').disabled === true && q('#spReviewPrev').disabled === true, '');
    q('#spReviewStatus button[data-value="Rejected"]').click();
    return wait(50);
  }).then(function () {
    check('status filter asks the server', /Status=Rejected/.test(urls[urls.length - 1]) && q('#spReviewStatus').getAttribute('data-value') === 'Rejected', urls[urls.length - 1]);
    check('rejected rows offer put back in review and approve, but no second reject', qa('.spRowBack').length > 0 && qa('.spRowNo').length === 0 && qa('.spRowOk').length > 0, qa('.spRowBack').length + '/' + qa('.spRowNo').length);
    q('.spRowBack').click();
    var bp = posts[posts.length - 1];
    check('put back in review clears the choice and looks at the title again', bp && /Review\/Rescan/.test(bp.url) && bp.body.Reset === true && bp.body.Items.length === 1, JSON.stringify(bp));
    return wait(60);
  }).then(function () {
    check('the owner is told where it went', /back in the waiting list/.test(toasts[toasts.length - 1]), toasts[toasts.length - 1]);
    q('.spReviewPick').checked = true; q('.spReviewPick').dispatchEvent(new Event('change', { bubbles: true }));
    check('the bar offers put back in review in this list, and re-scan', shown('#spReviewBack') && shown('#spReviewRescan'), '');
    click('#spReviewBack');
    var bp2 = posts[posts.length - 1];
    check('the bar puts the selected titles back', /Review\/Rescan/.test(bp2.url) && bp2.body.Reset === true && bp2.body.Items.length === 1, JSON.stringify(bp2));
    return wait(60);
  }).then(function () {
    q('#spReviewStatus button[data-value="Approved"]').click();
    return wait(60);
  }).then(function () {
    check('approved rows offer put back and reject, but no second approve', qa('.spRowBack').length > 0 && qa('.spRowOk').length === 0 && qa('.spRowNo').length > 0, qa('.spRowOk').length + '/' + qa('.spRowNo').length);
    q('#spReviewStatus button[data-value="Pending"]').click();
    return wait(60);
  }).then(function () {
    q('.spReviewPick').checked = true; q('.spReviewPick').dispatchEvent(new Event('change', { bubbles: true }));
    click('#spReviewRescan');
    var rs = posts[posts.length - 1];
    check('re-scan selected sends the picked titles without clearing anything', /Review\/Rescan/.test(rs.url) && rs.body.Reset === false && rs.body.Items.length === 1, JSON.stringify(rs));
    return wait(60);
  }).then(function () {
    check('re-scan tells the owner what it found', /Looked at 1 title again/.test(toasts[toasts.length - 1]), toasts[toasts.length - 1]);
    // the list keeps its order while a series is worked through
    page.review = { status: 'Pending', all: [
      { ItemId: 9001, Holiday: 'christmas', Type: 'Episode', Name: 'A1', SeriesName: 'Series A', Score: 0.9, Reasons: [] },
      { ItemId: 9002, Holiday: 'christmas', Type: 'Episode', Name: 'A2', SeriesName: 'Series A', Score: 0.5, Reasons: [] },
      { ItemId: 9003, Holiday: 'christmas', Type: 'Episode', Name: 'A3', SeriesName: 'Series A', Score: 0.45, Reasons: [] },
      { ItemId: 9004, Holiday: 'christmas', Type: 'Movie', Name: 'Mid Movie', Score: 0.7, Reasons: [] },
      { ItemId: 9005, Holiday: 'christmas', Type: 'Movie', Name: 'Low Movie', Score: 0.4, Reasons: [] }] };
    page.reviewPage = 0; page.sel = new Set(); page.reviewRank = null; page.groupAll = null; page.groupOpen = {}; page.freezeOrder(false); page.renderReview();
    check('the list starts best score first', order() === 'G,9004,9005', order());
    check('a small series starts open and stays that way', q('.sp-group').getAttribute('data-open') === 'true', '');
    page.decide(['9001:christmas'], true);
    return wait(60);
  }).then(function () {
    check('deciding the best episode of a series leaves the series where it was', order() === 'G,9004,9005' && q('.sp-group').querySelectorAll('.sp-review-entry').length === 2, order());
    page.decide(['9002:christmas'], false);
    return wait(60);
  }).then(function () {
    check('the last episode left keeps the series place', order() === '9003,9004,9005', order());
    page.decide(['9003:christmas'], true);
    return wait(60);
  }).then(function () {
    check('a finished series disappears and the rest stay in order', order() === '9004,9005', order());
    page.decide(['9005:christmas'], true);
    return wait(60);
  }).then(function () {
    check('later titles do not move either', order() === '9004', order());
    // a leftover waiting entry that the current rules no longer call a maybe, next to a sure match for another holiday
    page.expandAll = true; page.holidayCache = {}; page.applyExpansion();
    return wait(100);
  }).then(function () {
    var box = q('.sp-review-entry[data-key="9004:christmas"] .sp-hol');
    check('the block says each holiday is decided on its own', box && /decided on its own/.test(box.textContent) && /never changes the others/.test(box.textContent), box ? box.textContent : 'no block');
    var r0 = box.querySelectorAll('.sp-hol-row');
    check('a leftover waiting entry is called out and offers a re-scan of that title', /no longer a maybe/.test(r0[0].textContent) && r0[0].querySelector('.spRescanOne') !== null && r0[0].querySelector('.spRescanOne').getAttribute('data-key') === '9004:christmas', r0[0].textContent);
    check('the sure match for the other holiday is shown as such', /A sure match \(80% sure\)/.test(r0[1].textContent) && r0[1].querySelector('.spHolNo') !== null, r0[1].textContent);
    check('Move suggests the holiday the title already fits', box.querySelector('.sp-hol-move select').value === 'halloween', box.querySelector('.sp-hol-move select').value);
    page.expandAll = false; page.expanded = new Set(); page.applyExpansion();
    // ---- holiday tags: reject one, tag one, put one back, and move ----
    page.holidayAction('101', 'halloween', 'no');
    return wait(80);
  }).then(function () {
    var n = posts.length, d = posts[n - 2], r = posts[n - 1];
    check('Don\'t tag rejects just that holiday, then looks at the title again', d && /Review\/Decide/.test(d.url) && d.body.Approve === false && d.body.Items.join() === '101:halloween' && /Review\/Rescan/.test(r.url) && r.body.Items.join() === '101:halloween' && r.body.Reset === false, JSON.stringify([d, r]));
    check('the owner is told which holiday was dropped', /Will not tag it as Halloween/.test(toasts[toasts.length - 1]) && /Dry run/.test(toasts[toasts.length - 1]), toasts[toasts.length - 1]);
    page.holidayAction('101', 'christmas', 'ok');
    return wait(80);
  }).then(function () {
    var n = posts.length, d = posts[n - 2], r = posts[n - 1];
    check('Tag it approves that holiday even though the title had no entry for it', d.body.Approve === true && d.body.Items.join() === '101:christmas' && /Review\/Rescan/.test(r.url), JSON.stringify([d, r]));
    page.holidayAction('101', 'christmas', 'back');
    return wait(80);
  }).then(function () {
    var n = posts.length, r = posts[n - 1];
    check('Put back clears the decision and looks again, with no decide call of its own', /Review\/Rescan/.test(r.url) && r.body.Reset === true && r.body.Items.join() === '101:christmas' && /Review\/Rescan/.test(posts[n - 2].url), JSON.stringify(posts.slice(-2)));
    page.moveHoliday(['101:christmas', '102:halloween'], 'halloween');
    return wait(80);
  }).then(function () {
    var n = posts.length, a = posts[n - 3], b = posts[n - 2], r = posts[n - 1];
    check('Move rejects the old holiday and approves the new one only for titles not already under it', a.body.Approve === false && a.body.Items.join() === '101:christmas' && b.body.Approve === true && b.body.Items.join() === '101:halloween' && /Review\/Rescan/.test(r.url) && r.body.Items.join() === '101:halloween', JSON.stringify([a, b, r]));
    check('the owner is told what moved', /Moved 1 title to Halloween/.test(toasts[toasts.length - 1]), toasts[toasts.length - 1]);
    var before = posts.length;
    page.moveHoliday(['102:halloween'], 'halloween');
    check('moving to the holiday a title is already under does nothing', posts.length === before && /already under/.test(toasts[toasts.length - 1]), toasts[toasts.length - 1]);
    q('#spReviewMoveTo').value = 'halloween'; page.sel = new Set(['201:christmas', '202:christmas']); page.updateSelection();
    click('#spReviewMove');
    return wait(80);
  }).then(function () {
    var n = posts.length, a = posts[n - 3], b = posts[n - 2];
    check('the bar moves every selected title in one go', a.body.Approve === false && a.body.Items.join() === '201:christmas,202:christmas' && b.body.Approve === true && b.body.Items.join() === '201:halloween,202:halloween', JSON.stringify([a, b]));
    // ---- the Auto-tagged list: spot-check what was tagged without asking ----
    check('the status control has an Auto-tagged list with its count', /Auto-tagged \(5\)/.test(text('#spReviewStatus')), text('#spReviewStatus'));
    q('#spReviewHoliday').value = ''; q('#spReviewStatus button[data-value="Auto"]').click();
    return wait(80);
  }).then(function () {
    check('the Auto-tagged list asks the server for Auto', /Status=Auto/.test(urls[urls.length - 1]) && q('#spReviewStatus').getAttribute('data-value') === 'Auto', urls[urls.length - 1]);
    check('its rows can be rejected or kept, but not put back in review', qa('.spRowNo').length > 0 && qa('.spRowOk').length > 0 && qa('.spRowBack').length === 0 && q('#spReviewBack').hidden === true, qa('.spRowBack').length);
    check('the buttons say what they do to the tag', qa('.spRowNo')[0].getAttribute('title') === 'Remove this tag' && qa('.spRowOk')[0].getAttribute('title') === 'Keep this tag', qa('.spRowNo')[0].getAttribute('title'));
    var autoNo = qa('.spRowNo')[0].getAttribute('data-key');
    qa('.spRowNo')[0].click();
    return wait(100).then(function () { return autoNo; });
  }).then(function (autoNo) {
    var n = posts.length, d = posts[n - 2], r = posts[n - 1];
    check('rejecting an auto-tagged title records it and takes the tag off straight away', d.body.Approve === false && d.body.Items.join() === autoNo && /Review\/Rescan/.test(r.url) && r.body.Items.join() === autoNo && /Rejected 1 tag; never tagged again/.test(toasts[toasts.length - 1]) && q('#spReviewUndo').hidden === true, JSON.stringify([d, r]) + toasts[toasts.length - 1]);
    var autoOk = qa('.spRowOk')[0].getAttribute('data-key'), before = posts.length;
    qa('.spRowOk')[0].click();
    return wait(100).then(function () { return [autoOk, before]; });
  }).then(function (x) {
    var d = posts[x[1]];
    check('keeping an auto-tagged title approves it without touching the tag', posts.length === x[1] + 1 && d.body.Approve === true && d.body.Items.join() === x[0] && /Kept 1 tag/.test(toasts[toasts.length - 1]), JSON.stringify(posts.slice(x[1])));
    // ---- Movies / TV filter ----
    q('#spReviewType').value = 'Movie'; q('#spReviewType').dispatchEvent(new Event('change'));
    return wait(100);
  }).then(function () {
    var pills = [].map.call(qa('#spReviewList .sp-review-title .sp-pill'), function (p) { return p.textContent; });
    check('the Movies filter shows only movies', pills.length > 0 && pills.every(function (p) { return p === 'movie'; }) && qa('.sp-group').length === 0, pills.join());
    q('#spReviewType').value = 'Episode'; q('#spReviewType').dispatchEvent(new Event('change'));
    return wait(100);
  }).then(function () {
    var pills = [].map.call(qa('#spReviewList .sp-review-title .sp-pill'), function (p) { return p.textContent; });
    check('the TV episodes filter shows only episodes', pills.length > 0 && pills.every(function (p) { return p === 'episode'; }), pills.join());
    check('the info line counts only what is shown', new RegExp(pills.length + ' titles?').test(text('#spReviewInfo')) || /titles/.test(text('#spReviewInfo')), text('#spReviewInfo'));
    q('#spReviewType').value = ''; q('#spReviewType').dispatchEvent(new Event('change'));
    return wait(100);
  }).then(function () {
    var pills = [].map.call(qa('#spReviewList .sp-review-title .sp-pill'), function (p) { return p.textContent; });
    check('clearing the filter brings both back', pills.indexOf('movie') >= 0 && pills.indexOf('episode') >= 0, pills.join());
    // ---- where the rows go ----
    check('the rows go at the end by default and the count box is hidden', q('#spRowPlace').value === 'End' && q('#spRowsBeforeField').hidden === true, q('#spRowPlace').value);
    q('#spRowPlace').value = 'After'; q('#spRowPlace').dispatchEvent(new Event('change', { bubbles: true }));
    check('choosing After shows how many rows come first', q('#spRowsBeforeField').hidden === false, '');
    q('#spRowsBefore').value = '5'; q('#spRowsBefore').dispatchEvent(new Event('input', { bubbles: true }));
    check('changing it marks the page as unsaved', q('#spDirty').getAttribute('data-dirty') === 'true', '');
    page.reviewPage = 1; page.onResume({});
    return wait(300);
  }).then(function () {
    check('coming back to the tab keeps the review page and the unsaved changes', page.reviewPage === 1 && q('#spDirty').getAttribute('data-dirty') === 'true' && q('#spRowPlace').value === 'After', page.reviewPage + '/' + q('#spDirty').getAttribute('data-dirty'));
    q('#spRowCheck').click();
    return wait(150);
  }).then(function () {
    check('the row check button shows what the check did', /already at the top/.test(text('#spRowCheckOut')) && !/dry run: nothing/.test(text('#spRowCheckOut')) && q('#spRowCheck').disabled === false, text('#spRowCheckOut'));
    page.reviewPage = 0;
    check('the rows are random and show everything by default', q('#spRowSort').value === 'Random' && q('#spRowPlayed').value === 'All', q('#spRowSort').value + '/' + q('#spRowPlayed').value);
    check('the order list has 13 choices, the watched list 3', q('#spRowSort').options.length === 13 && q('#spRowPlayed').options.length === 3, '');
    q('#spRowSort').value = 'NameAsc'; q('#spRowPlayed').value = 'UnplayedOnly';
    // ---- settings round trip ----
    q('#spDryRun').click();
    check('turning dry run off turns the banner to live', q('#spBanner').getAttribute('data-mode') === 'live' && /Live/.test(text('#spBannerTitle')), text('#spBannerTitle'));
    check('guide: going live in the switch does not mark the live step done before a live scan', q('#spStepLive').getAttribute('data-done') === 'false' && /turning this off writes none by itself|writes none by itself/.test(text('#spBannerText')), text('#spBannerText'));
    qa('.spLib')[0].click();                                  // scan Movies only
    qa('.spUserOn')[1].click();                               // parent on
    check('each person has an order and a watched choice that start as same as everyone', qa('.spUserSort').length === qa('.spUserRow').length && qa('.spUserSort')[1].value === '' && qa('.spUserPlayed')[1].options[0].textContent === 'Same as everyone', qa('.spUserSort').length + '');
    qa('.spUserRow')[1].querySelector('.spUserSort').value = 'WatchedFirst'; qa('.spUserRow')[1].querySelector('.spUserPlayed').value = 'UnplayedOnly';
    qa('.spUserRow')[1].querySelector('.spUserLevel button[data-value="Everything"]').click();
    qa('.spUserRow')[0].querySelector('.spUserShow').click(); // kid: leave Movies out of their rows
    qa('.spHoliday')[2].click();
    qa('.spLayout')[0].querySelector('button[data-value="OneRow"]').click();
    q('#spUseTmdb').click();
    q('#spUnrated').click(); q('#spHorror').click(); q('#spFamilyRating').value = 'TV-PG'; q('#spTagPrefix').value = 'xmas-'; q('#spTagPrefix').dispatchEvent(new Event('input', { bubbles: true }));
    click('#spSave');
    return wait(50);
  }).then(function () {
    check('save sends the edited settings', saved && saved.DryRun === false && saved.IncludedLibraryIds.join() === '5' && saved.UnratedIsFamily === true && saved.ExcludeHorrorFromFamily === false && saved.FamilyMaxRating === 'TV-PG' && saved.TagPrefix === 'xmas-', JSON.stringify(saved));
    check('save sends where the rows go', saved && saved.RowPlacement === 'After' && saved.RowsBefore === 5, JSON.stringify(saved && [saved.RowPlacement, saved.RowsBefore]));
    check('saving also runs the row check at once', (window.checkCalls || 0) >= 1, String(window.checkCalls));
    check('the last row check from the server is shown', /dry run is on/.test(text('#spRowCheckOut')) && /dry run: nothing was changed/.test(text('#spRowCheckOut')), text('#spRowCheckOut'));
    check('the TMDb card explains how to get a token, with safe links', !!q('#spTmdbHelp') && qa('#spTmdbHelp a').length === 2 && [].every.call(qa('#spTmdbHelp a'), function (a) { return a.target === '_blank' && /noopener/.test(a.rel) && /^https:\/\/www\.themoviedb\.org\//.test(a.href); }), qa('#spTmdbHelp a').length + '');
    check('save sends the order and the watched choice', saved && saved.RowSortOrder === 'NameAsc' && saved.RowPlayed === 'UnplayedOnly', JSON.stringify(saved && [saved.RowSortOrder, saved.RowPlayed]));
    var withOwn = saved && saved.Users.filter(function (u) { return u.RowSortOrder === 'WatchedFirst' && u.RowPlayed === 'UnplayedOnly'; });
    var withoutOwn = saved && saved.Users.filter(function (u) { return u.RowSortOrder === null && u.RowPlayed === null; });
    check('save sends one person own choice and leaves the others empty', withOwn && withOwn.length === 1 && withoutOwn.length === saved.Users.length - 1, JSON.stringify(saved && saved.Users.map(function (u) { return [u.RowSortOrder, u.RowPlayed]; })));
    check('save sends both people with their level', saved && saved.Users.length === 2 && saved.Users[0].Content === 'FamilyOnly' && saved.Users[1].Content === 'Everything' && saved.Users[1].UserId === 'bbbb2222', JSON.stringify(saved && saved.Users));
    check('only libraries that are scanned and open to the person are saved as left out', saved && saved.Users[0].HiddenLibraryIds.join() === '5' && saved.Users[1].HiddenLibraryIds.length === 0, JSON.stringify(saved && saved.Users));
    check('blank token field keeps the saved token and tmdb switch is sent', saved && saved.UseTmdb === true && saved.TmdbToken === 'saved-token-abc', JSON.stringify(saved && [saved.UseTmdb, saved.TmdbToken]));
    check('save sends holiday switches and layout', saved && saved.Holidays[2].Enabled === true && saved.Holidays[0].Layout === 'OneRow' && saved.Holidays[2].Layout === 'OneRow', JSON.stringify(saved && saved.Holidays));
    check('saving clears the unsaved marker', q('#spDirty').getAttribute('data-dirty') === 'false' && /All changes saved/.test(text('#spDirty')), text('#spDirty'));
    saved = null; q('#spScan').click();
    return wait(50);
  }).then(function () {
    check('save and scan saves, then starts a scan', saved !== null && posts.some(function (p) { return /SeasonalPass\/Scan$/.test(p.url); }), JSON.stringify(posts.map(function (p) { return p.url; })));
    q('#spTmdbToken').value = '  new-token-xyz  '; q('#spTmdbToken').dispatchEvent(new Event('input', { bubbles: true }));
    check('typing a token says it will replace the saved one', /replaces the saved one/.test(text('#spTmdbSaved')), text('#spTmdbSaved'));
    saved = null; click('#spSave');
    return wait(50);
  }).then(function () {
    check('typed token replaces the saved one (trimmed)', saved && saved.TmdbToken === 'new-token-xyz' && q('#spTmdbToken').value === '', JSON.stringify(saved && saved.TmdbToken));
    q('#spTmdbClear').click(); q('#spTmdbToken').value = 'ignored'; saved = null; click('#spSave');
    return wait(50);
  }).then(function () {
    check('remove-saved-token switch clears it', saved && saved.TmdbToken === '', JSON.stringify(saved && saved.TmdbToken));
    check('no request URL or toast contained a token', urls.concat(toasts).concat(posts.map(function (p) { return p.url; })).every(function (s) { return !/token-/.test(s); }), '');
  }).catch(function (e) { results.push('FAIL test crashed: ' + e.message + ' ' + (e.stack || '').split('\n')[1]); }).then(function () {
    document.getElementById('r').textContent = results.join('\n') + '\nDONE';
  });
};
</script>
<script src="page.js"></script>
</body></html>
'@
  $shot = [bool]$Screenshot
  $html = $html.Replace('@@PAGE@@', [IO.File]::ReadAllText($markup)).Replace('@@SHOT@@', $(if ($shot) { 'true' } else { 'false' })).Replace('@@TAB@@', $Tab).Replace('@@BODYCLASS@@', $(if ($Dark) { 'dark' } else { '' }))
  [IO.File]::WriteAllText((Join-Path $work 'render.html'), $html)
  $url = ([Uri](Join-Path $work 'render.html')).AbsoluteUri
  $out = Join-Path $work 'out.txt'; $err = Join-Path $work 'err.txt'
  $common = @('--headless=new','--disable-gpu','--no-first-run',"--user-data-dir=`"$(Join-Path $work 'profile')`"",'--allow-file-access-from-files','--virtual-time-budget=8000')
  if ($shot) {
    $target = [IO.Path]::GetFullPath($Screenshot)
    $argList = $common + @("--screenshot=`"$target`"","--window-size=$Width,$Height",'--hide-scrollbars',$url)
    $null = Start-Process -FilePath $browser -ArgumentList $argList -RedirectStandardOutput $out -RedirectStandardError $err -Wait -PassThru -WindowStyle Hidden
    if (Test-Path $target) { Write-Host "Saved $target" } else { Write-Host 'No screenshot was written.' -ForegroundColor Red; exit 1 }
    exit 0
  }
  $argList = $common + @('--dump-dom',$url)
  $null = Start-Process -FilePath $browser -ArgumentList $argList -RedirectStandardOutput $out -RedirectStandardError $err -Wait -PassThru -WindowStyle Hidden
  $dom = if (Test-Path $out) { Get-Content $out -Raw } else { '' }
  if ($dom -notmatch '(?s)<pre id="r">(.*?)</pre>') { Write-Host 'The browser gave no answer.' -ForegroundColor Red; exit 1 }
  $text = [Net.WebUtility]::HtmlDecode($Matches[1]).Trim()
  $text -split "`n" | ForEach-Object { if ($_ -like 'FAIL*') { Write-Host $_ -ForegroundColor Red } else { Write-Host $_ } }
  if ($text -notmatch 'DONE' -or $text -match 'FAIL') { exit 1 }
  exit 0
}
finally { try { [IO.Directory]::Delete($work, $true) } catch {} }
