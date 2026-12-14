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
  { ItemId: 101, Holiday: 'christmas', Type: 'Episode', Name: 'The Party', SeriesName: 'Some <b>Show</b>', Score: 0.35, Reasons: ['overview: related term'] },
  { ItemId: 102, Holiday: 'halloween', Type: 'Movie', Name: 'Ghost', Score: 0.6, Reasons: ['title: related term'] },
  { ItemId: 103, Holiday: 'christmas', Type: 'Movie', Name: 'Santa Buddies', Score: 0.6, Reasons: ['title: related term'] }];
var saved = null, posts = [], urls = [], toasts = [];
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
    if (url.indexOf('SeasonalPass/Status') === 0) { return Promise.resolve({ DryRun: true, Today: '2026-12-14', Pending: 3, Approved: 1, Rejected: 0,
      Holidays: [
        { Key: 'christmas', Active: true, Start: '2026-12-01', End: '2026-12-31', Tagged: 12 },
        { Key: 'halloween', Active: false, Start: '2027-10-01', End: '2027-10-31', Tagged: 7 },
        { Key: 'thanksgiving', Active: false, Start: '2027-11-11', End: '2027-11-28', Tagged: 4 }],
      LastScan: { AtUtc: '2026-12-14T10:00:00Z', DryRun: true, Scanned: 167, TagsAdded: 3, TagsRemoved: 0, Queued: 1, Samples: ['+ holiday-christmas: A (1.00; title)'], Warning: 'W' } }); }
    if (url.indexOf('SeasonalPass/Review') === 0) {
      var skip = parseInt((/Skip=(\d+)/.exec(url) || [0, 0])[1], 10);
      var hol = (/Holiday=(\w+)/.exec(url) || [0, ''])[1];
      var list = QUEUE.filter(function (e) { return !hol || e.Holiday === hol; });
      return Promise.resolve({ Total: list.length, Items: list.slice(skip, skip + 50) });
    }
    return Promise.resolve({});
  },
  ajax: function (o) { posts.push({ url: o.url, body: o.data ? JSON.parse(o.data) : null }); return Promise.resolve({ Updated: o.data ? JSON.parse(o.data).Items.length : 0 }); }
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
    check('review entries listed', qa('.spReviewPick').length === 3, qa('.spReviewPick').length);
    check('review entry text escaped and informative', /The Party/.test(text('#spReviewList')) && /episode/.test(text('#spReviewList')) && /Some <b>Show<\/b>/.test(text('#spReviewList')) && /35% sure/.test(text('#spReviewList')) && /overview: related term/.test(text('#spReviewList')) && !q('#spReviewList b'), text('#spReviewList'));
    check('review info line', text('#spReviewInfo') === 'Showing 1 to 3 of 3.', text('#spReviewInfo'));
    check('previous disabled on first page', q('#spReviewPrev').disabled === true, '');
    check('holiday filter has all holidays', qa('#spReviewHoliday option').length === 4, qa('#spReviewHoliday option').length);

    // approve one
    qa('.spReviewPick')[0].checked = true; click('#spReviewApprove');
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('approve posts the picked title', p && /Review\/Decide/.test(p.url) && p.body.Approve === true && p.body.Items.join() === '101:christmas', JSON.stringify(p));
    check('approve tells the owner tags follow the next scan', /next scan/.test(toasts[toasts.length - 1] || ''), toasts.join('|'));
    q('#spReviewAll').checked = true; q('#spReviewAll').dispatchEvent(new Event('change'));
    check('select all ticks every title', qa('.spReviewPick:checked').length === 3, qa('.spReviewPick:checked').length);
    click('#spReviewReject');
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('reject posts all picked', p.body.Approve === false && p.body.Items.length === 3, JSON.stringify(p));
    var before = posts.length; click('#spReviewApprove');
    check('approve with nothing picked sends nothing', posts.length === before && /at least one/.test(toasts[toasts.length - 1]), toasts.join('|'));
    q('#spReviewHoliday').value = 'halloween'; q('#spReviewHoliday').dispatchEvent(new Event('change'));
    return wait(50);
  }).then(function () {
    check('holiday filter asks the server and shows one title', /Holiday=halloween/.test(urls[urls.length - 1]) && qa('.spReviewPick').length === 1, urls[urls.length - 1]);
    q('#spReviewStatus button[data-value="Rejected"]').click();
    return wait(50);
  }).then(function () {
    check('status filter asks the server', /Status=Rejected/.test(urls[urls.length - 1]) && q('#spReviewStatus').getAttribute('data-value') === 'Rejected', urls[urls.length - 1]);

    // ---- settings round trip ----
    q('#spDryRun').click();
    check('turning dry run off turns the banner to live', q('#spBanner').getAttribute('data-mode') === 'live' && /Live/.test(text('#spBannerTitle')), text('#spBannerTitle'));
    qa('.spLib')[0].click();                                  // scan Movies only
    qa('.spUserOn')[1].click();                               // parent on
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
