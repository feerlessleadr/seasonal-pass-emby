<#
Renders the Seasonal Pass settings page in headless Chrome (or Edge) against a mock Emby client and mock data, clicks through it, and
checks both what the page shows and what it would send to the server. Not a replacement for opening the page once in a real Emby
dashboard, but it catches script errors, missing markup and wrong payloads.

  powershell -ExecutionPolicy Bypass -File tools\Test-PageRender.ps1
Exit code 0 only when every check passes.
#>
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
<!doctype html><html><body><pre id="r">pending</pre><div id="host">@@PAGE@@</div>
<script>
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
  getUsers: function () { return Promise.resolve([{ Id: 'aaaa1111', Name: 'Kid <script>' }, { Id: 'bbbb2222', Name: 'Parent' }]); },
  getVirtualFolders: function () { return Promise.resolve({ Items: [{ ItemId: '5', Name: 'Movies', LibraryOptions: { SaveLocalMetadata: true } }, { ItemId: '7', Name: 'TV shows', LibraryOptions: { SaveLocalMetadata: false } }, { ItemId: '3', Name: 'Music' }, { ItemId: '222', Name: 'Collections', CollectionType: 'boxsets' }, { ItemId: '213', Name: 'Playlists', CollectionType: 'playlists' }], TotalRecordCount: 5 }); },
  getJSON: function (url) {
    urls.push(url);
    if (url.indexOf('Localization/ParentalRatings') === 0) { return Promise.resolve([{ Name: 'R', Value: 9 }, { Name: 'PG', Value: 5 }, { Name: 'TV-PG', Value: 5 }, { Name: 'G', Value: 1 }, { Name: 'PG', Value: 5 }]); }
    if (url.indexOf('SeasonalPass/Status') === 0) { return Promise.resolve({ DryRun: true, Pending: 3, LastScan: { AtUtc: '2026-12-14T10:00:00Z', DryRun: true, Scanned: 167, TagsAdded: 3, TagsRemoved: 0, Queued: 1, Samples: ['+ holiday-christmas: A (1.00; title)'], Warning: 'W' } }); }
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
  page.onResume({});
  wait(50).then(function () {
    check('libraries listed', qa('.spLib').length === 3, qa('.spLib').length);
    check('library that saves nfo files is flagged, others not', /Movies \(saves .nfo files/.test(q('#spLibraries').textContent) && !/TV shows \(saves/.test(q('#spLibraries').textContent) && !/Music \(saves/.test(q('#spLibraries').textContent), q('#spLibraries').textContent);
    var bodyCopy = document.body.cloneNode(true);
    Array.prototype.forEach.call(bodyCopy.querySelectorAll('script'), function (s) { s.parentNode.removeChild(s); });
    check('saved token is never shown anywhere on the page', bodyCopy.innerHTML.indexOf('saved-token-abc') < 0 && q('#spTmdbToken').value === '' && q('#spTmdbToken').type === 'password', 'value=[' + q('#spTmdbToken').value + '] type=' + q('#spTmdbToken').type);
    check('page says a token is saved', /A token is saved/.test(q('#spTmdbSaved').textContent), q('#spTmdbSaved').textContent);
    check('tmdb off by default in the form', q('#spUseTmdb').checked === false, '');
    check('family rating options deduplicated and sorted', Array.prototype.map.call(qa('#spFamilyRating option'), function (o) { return o.value; }).join(',') === 'G,PG,TV-PG,R', Array.prototype.map.call(qa('#spFamilyRating option'), function (o) { return o.value; }).join(','));
    check('family rating selected from settings', q('#spFamilyRating').value === 'PG', q('#spFamilyRating').value);
    check('dry run shown on', q('#spDryRun').checked === true, '');
    check('two users listed', qa('.spUserRow').length === 2, qa('.spUserRow').length);
    check('configured user checked, other not', qa('.spUserOn')[0].checked === true && qa('.spUserOn')[1].checked === false, '');
    check('configured user hides TV library', qa('.spUserRow')[0].querySelector('.spUserHide[data-id="7"]').checked === true, '');
    check('user names are text, not markup', q('#spUsers').textContent.indexOf('Kid <script>') >= 0 && !q('#spUsers script'), q('#spUsers').innerHTML);
    check('holidays listed with layout', qa('.spHoliday').length === 3 && qa('.spLayout')[2].value === 'OneRow', '');
    check('scan summary shows counts and warning', /167/.test(q('#spScanStatus').textContent) && /W/.test(q('#spScanStatus').textContent) && /dry run/.test(q('#spScanStatus').textContent), q('#spScanStatus').textContent);
    check('review entries listed', qa('.spReviewPick').length === 3, qa('.spReviewPick').length);
    check('review entry text escaped and informative', /Some <b>Show<\/b> - The Party \(episode\)/.test(q('#spReviewList').textContent) && /35% sure: overview: related term/.test(q('#spReviewList').textContent) && !q('#spReviewList b'), q('#spReviewList').textContent);
    check('review info line', q('#spReviewInfo').textContent === 'Showing 1 to 3 of 3.', q('#spReviewInfo').textContent);
    check('previous disabled on first page', q('#spReviewPrev').disabled === true, '');
    check('holiday filter has all holidays', qa('#spReviewHoliday option').length === 4, qa('#spReviewHoliday option').length);

    // approve one
    qa('.spReviewPick')[0].checked = true; click('#spReviewApprove');
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('approve posts the picked title', p && /Review\/Decide/.test(p.url) && p.body.Approve === true && p.body.Items.join() === '101:christmas', JSON.stringify(p));
    check('approve tells the owner tags follow the next scan', /next scan/.test(toasts[toasts.length - 1] || ''), toasts.join('|'));
    // select all then reject
    q('#spReviewAll').checked = true; q('#spReviewAll').dispatchEvent(new Event('change'));
    check('select all ticks every title', qa('.spReviewPick:checked').length === 3, qa('.spReviewPick:checked').length);
    click('#spReviewReject');
    return wait(50);
  }).then(function () {
    var p = posts[posts.length - 1];
    check('reject posts all picked', p.body.Approve === false && p.body.Items.length === 3, JSON.stringify(p));
    // nothing picked
    var before = posts.length; click('#spReviewApprove');
    check('approve with nothing picked sends nothing', posts.length === before && /at least one/.test(toasts[toasts.length - 1]), toasts.join('|'));
    // filter by holiday
    q('#spReviewHoliday').value = 'halloween'; q('#spReviewHoliday').dispatchEvent(new Event('change'));
    return wait(50);
  }).then(function () {
    check('holiday filter asks the server and shows one title', /Holiday=halloween/.test(urls[urls.length - 1]) && qa('.spReviewPick').length === 1, urls[urls.length - 1]);
    q('#spReviewStatus').value = 'Rejected'; q('#spReviewStatus').dispatchEvent(new Event('change'));
    return wait(50);
  }).then(function () {
    check('status filter asks the server', /Status=Rejected/.test(urls[urls.length - 1]), urls[urls.length - 1]);

    // settings round trip
    q('#spDryRun').checked = false;
    qa('.spLib')[0].checked = true;
    qa('.spUserOn')[1].checked = true;
    var parentRow = qa('.spUserRow')[1]; parentRow.querySelector('.spUserLevel').value = 'Everything';
    qa('.spUserHide')[3].checked = false;
    qa('.spHoliday')[2].checked = true;
    qa('.spLayout')[0].value = 'OneRow';
    q('#spUseTmdb').checked = true;
    q('#spUnrated').checked = true; q('#spHorror').checked = false; q('#spFamilyRating').value = 'TV-PG'; q('#spTagPrefix').value = 'xmas-';
    click('#spSave');
    return wait(50);
  }).then(function () {
    check('save sends the edited settings', saved && saved.DryRun === false && saved.IncludedLibraryIds.join() === '5' && saved.UnratedIsFamily === true && saved.ExcludeHorrorFromFamily === false && saved.FamilyMaxRating === 'TV-PG' && saved.TagPrefix === 'xmas-', JSON.stringify(saved));
    check('save sends both users with their level and hidden libraries', saved && saved.Users.length === 2 && saved.Users[0].Content === 'FamilyOnly' && saved.Users[0].HiddenLibraryIds.join() === '7' && saved.Users[1].Content === 'Everything' && saved.Users[1].UserId === 'bbbb2222', JSON.stringify(saved && saved.Users));
    check('blank token field keeps the saved token and tmdb switch is sent', saved && saved.UseTmdb === true && saved.TmdbToken === 'saved-token-abc', JSON.stringify(saved && [saved.UseTmdb, saved.TmdbToken]));
    check('save sends holiday switches and layout', saved && saved.Holidays[2].Enabled === true && saved.Holidays[0].Layout === 'OneRow', JSON.stringify(saved && saved.Holidays));
    saved = null; q('#spScan').click();
    return wait(50);
  }).then(function () {
    check('save and scan saves, then starts a scan', saved !== null && posts.some(function (p) { return /SeasonalPass\/Scan$/.test(p.url); }), JSON.stringify(posts.map(function (p) { return p.url; })));
    q('#spTmdbToken').value = '  new-token-xyz  '; saved = null; click('#spSave');
    return wait(50);
  }).then(function () {
    check('typed token replaces the saved one (trimmed)', saved && saved.TmdbToken === 'new-token-xyz', JSON.stringify(saved && saved.TmdbToken));
    q('#spTmdbClear').checked = true; q('#spTmdbToken').value = 'ignored'; saved = null; click('#spSave');
    return wait(50);
  }).then(function () {
    check('remove-saved-token box clears it', saved && saved.TmdbToken === '', JSON.stringify(saved && saved.TmdbToken));
    check('no request URL or toast contained a token', urls.concat(toasts).concat(posts.map(function (p) { return p.url; })).every(function (s) { return !/token-/.test(s); }), '');
  }).catch(function (e) { results.push('FAIL test crashed: ' + e.message); }).then(function () {
    document.getElementById('r').textContent = results.join('\n') + '\nDONE';
  });
};
</script>
<script src="page.js"></script>
</body></html>
'@
  $html = $html.Replace('@@PAGE@@', [IO.File]::ReadAllText($markup))
  [IO.File]::WriteAllText((Join-Path $work 'render.html'), $html)
  $url = ([Uri](Join-Path $work 'render.html')).AbsoluteUri
  $out = Join-Path $work 'out.txt'; $err = Join-Path $work 'err.txt'
  $argList = @('--headless=new','--disable-gpu','--no-first-run',"--user-data-dir=`"$(Join-Path $work 'profile')`"",'--allow-file-access-from-files','--virtual-time-budget=8000','--dump-dom',$url)
  $null = Start-Process -FilePath $browser -ArgumentList $argList -RedirectStandardOutput $out -RedirectStandardError $err -Wait -PassThru -WindowStyle Hidden
  $dom = if (Test-Path $out) { Get-Content $out -Raw } else { '' }
  if ($dom -notmatch '(?s)<pre id="r">(.*?)</pre>') { Write-Host 'The browser gave no answer.' -ForegroundColor Red; exit 1 }
  $text = [Net.WebUtility]::HtmlDecode($Matches[1]).Trim()
  $text -split "`n" | ForEach-Object { if ($_ -like 'FAIL*') { Write-Host $_ -ForegroundColor Red } else { Write-Host $_ } }
  if ($text -notmatch 'DONE' -or $text -match 'FAIL') { exit 1 }
  exit 0
}
finally { try { [IO.Directory]::Delete($work, $true) } catch {} }
