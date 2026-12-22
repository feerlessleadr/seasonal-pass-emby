# DECISIONS: Seasonal Pass (formerly "Holiday Rows" working name)

Append-only, newest at the bottom. Format: Context, Options considered, Decision, Rationale, Impact.

### 2026-12-14, Build a new standalone plugin (registered; not yet started)
- **Context:** The owner wants a home row that switches on and off by time of year for holiday movies and TV episodes. Research found no existing plugin that gets holiday episodes from a trustworthy source. Home Screen Companion tags episodes only through substring text rules; Ultimate Collections, EmbyCollections and the MDBList script handle movies and series only; SmartLists has no home-row or tag-writing feature. Details: `C:\dev\_docs\RESEARCH-seasonal-home-row.md`.
- **Options considered:** Home Screen Companion alone; stock 4.10 rows plus manual tagging; SmartLists playlists plus a stock row; extend SmartLists with "show on home screen"; a new plugin; an external script; a tagger-only plugin feeding Home Screen Companion's schedule.
- **Decision:** New plugin `HolidayRows` (working name), separate from SmartLists and Tag Team, with a classifier, a tagger and a row switcher. Tags are permanent and only the home row is switched by date. Rows are `items` sections filtered by tag, added and removed through `IUserManager`'s home-section methods. Two rows per holiday by default (movies, episodes).
- **Rationale:** One job per plugin (workspace principle). Permanent tags avoid rewriting thousands of items twice a year and are useful on their own. The row switcher is small, so a third-party dependency is not needed unless the Phase 0 spike says otherwise.
- **Impact:** New project folder `C:\dev\holiday-rows-emby`; WORKSPACE.md table, diagram and connections 20 to 22. Tag Team (planned) overlaps on tagging: keep tag prefixes distinct. Embidextrous gets a tab only in Phase 3.

### 2026-12-14, Phase 0 spike comes before any plugin code
- **Context:** The design depends on two things that are not verified: that episodes render as cards in the owner's apps from an `items` row, and that plugin code can call the home-section methods.
- **Decision:** Run a spike on a throw-away user on the test server first (see `STATUS.md`). Go or no-go is recorded here afterwards.
- **Impact:** If episode rows do not render in a needed app, no plugin can fix that and the plan changes (for example playlists per user).

### 2026-12-14, Name locked: Seasonal Pass (replaces the working name Holiday Rows)
- **Context:** The owner did not like "Holiday Rows". Candidates were Season Pass, Red Letter Day, Marquee and others; the owner proposed "Seasonal Pass".
- **Options considered:** Season Pass (can read as a TV subscription), Red Letter Day (long DLL name), Marquee, Date Night, Seasonal Shelf, Calendar Club, Holiday Hall.
- **Decision:** Product Seasonal Pass, short name `SeasonalPass`: DLL `SeasonalPass.dll`, namespace `SeasonalPass`, routes `/emby/SeasonalPass/...`, key header `X-SeasonalPass-Api-Key` (if ever needed), settings file `SeasonalPass.xml`, data files `SeasonalPass.*.json`, repo `feerlessleadr/seasonal-pass-emby`, folder `C:\dev\seasonal-pass-emby`. GUID generated at scaffold time.
- **Rationale:** Sibling of Hall Pass; "seasonal" covers Halloween and Thanksgiving, not just Christmas. A GitHub search on 2026-12-14 found no clash in the Emby, Jellyfin or Plex space (the Emby forum and plugin catalog were not searched directly).
- **Impact:** Entries above that say Holiday Rows / `HolidayRows` / `holiday-rows-emby` refer to this project under its old name; history is not rewritten. WORKSPACE.md and the project CLAUDE.md and STATUS.md use the new name. Nothing was committed or published under the old name.

### 2026-12-14, Phase 0 spike results: GO, and build against the server DLLs (not the NuGet package)
- **Context:** The design depended on episodes rendering in a tag row and on plugin code being able to manage home sections.
- **What was tested (shared test server, port 8096, throw-away user `spike_tester`, throw-away tag `spike-xmas` on 2 movies and 3 episodes; all removed afterwards):** (1) `POST /Users/{id}/HomeSections` with `SectionType: items`, `ItemTypes: [Movie, Episode]` (and a second row with empty `ItemTypes`), `Query.TagIds: [<tag item id>]`; `GET /Users/{id}/Sections/{sectionId}/Items` returned all 5 items, the 3 episodes as `Episode` items. (2) The Emby web client showed both rows on the home page with movie and episode cards. (3) A row with an unused tag, and a row with a nonexistent tag id, returned 0 items. (4) A throw-away plugin built against the server `system` DLLs called `GetHomeSections`, `AddHomeSection` and `DeleteHomeSections` through an injected `IUserManager`: add, read back and delete all worked.
- **Finding that changes the plan:** the NuGet package `MediaBrowser.Server.Core` 4.9.1.90 used by the Hall Pass template does not contain those methods or `ContentSection`; NuGet only has 4.11 betas. 
- **Decision:** GO. Build our own row switcher (no dependency on Home Screen Companion). Compile against the server `system` folder (`EmbySystemDir`, net8.0), as SmartLists does, minimum server 4.10.0.4. Hall Pass remains the template for structure, not for the target framework or package reference.
- **Rationale:** The server and plugin API both do what the design needs; the risk left is per-app rendering, which no plugin can change.
- **Impact:** CLAUDE.md and the WORKSPACE.md row now say net8.0 against server DLLs. Test server note: it updated itself to 4.10.3.0 during the session. Quirks found: the first save migrates a user's legacy sections into saved ones; item JSON drops empty `Tags` so use Add-Member when scripting in PowerShell 5.1; item tags need `Fields=Tags` to be returned; `POST /Items/{id}` with `Tags` and `TagItems` writes tags.
- **Not verified:** any app other than the web client; artwork; Spotlight; tag item lifetime.


### 2026-12-14, Android phone app renders all three home-section types
- **Context**: physical devices could not reach the work PC, so the Android phone app was run in an emulator.
- **Options considered**: physical devices (blocked by work network policy), emulator, skip device test.
- **Decision**: treat Android phone support for tag-filtered items rows (movies + episodes), Spotlight rows and single-playlist rows as verified; Android TV and iOS stay unverified and the design keeps a row-type fallback.
- **Rationale**: all three rows rendered with correct items in Emby Android 3.5.82 against server 4.10.3.0.
- **Impact**: no change to the design. Android TV test needs a TV system image plus the TV APK (owner approval); iOS needs another tester or a forum question.


### 2026-12-14, Android TV app renders all three home-section types
- **Context**: follow-up to the phone result, owner asked for the TV test.
- **Options considered**: physical TV (unreachable from work PC), TV emulator.
- **Decision**: Android TV support for tag-filtered items rows, Spotlight and single-playlist rows is verified in the emulator. Only iOS remains unverified.
- **Rationale**: all three rendered correctly in Emby for Android TV against server 4.10.3.0.
- **Impact**: none on the design. Owner should still confirm on a real Android TV when convenient.


### 2026-12-14, Phase 1 scope set by owner answers
- **Context**: open questions from the spike were answered.
- **Options considered**: all users vs a list; one vs two rows; more holidays at launch.
- **Decision**: per-user opt-in list in settings; row layout configurable per holiday (default Movies + Episodes rows); launch holidays Christmas, Halloween/scary, Thanksgiving; TMDb token entered by the owner in settings (Phase 2).
- **Rationale**: owner preference; a list limits blast radius while testing, configurable layout covers iOS uncertainty.
- **Impact**: Phase 1 needs a user picker and a per-holiday layout option in the config page; token is stored only in the plugin's server-side config, never in the repo.


### 2026-12-14, Phase 1 scaffold design choices
- **Context**: first code for Seasonal Pass.
- **Options considered**: track our sections by a name marker vs. a journal of section ids; store state in the plugin XML vs. a separate JSON file; unit-test through the server DLLs vs. compile only the Emby-free logic into the test project.
- **Decision**: journal of section ids per user (`SeasonalPass.journal.json` under the server data folder) so hand-made sections are never touched; a deselected user's rows are removed on the next run; the planner and date logic live in `Core` with no Emby references and the test project compiles only those files; the scheduled task reads services from a static host created by an `IServerEntryPoint` (Emby cannot inject services into tasks); tag lookup lists `Tag` items and matches `<prefix><holiday key>`; a holiday with no tagged item gets no row.
- **Rationale**: safety (never delete what we did not create), testability, and it matches how SmartLists works.
- **Impact**: the journal file location and the `holiday-<key>` tag naming are now part of the contract; the Classifier phase must write exactly those tags.


### 2026-12-14, Classifier and tag writer design
- **Context**: episodes have no keyword source anywhere, so text is the only signal for them (see the research note).
- **Options considered**: a fixed keyword list with a yes/no; weighted evidence with thresholds and a review queue; tagging whole series.
- **Decision**: weighted evidence combined as independent probabilities, tag at 0.70 and above, review from 0.35; items only, not series; a ledger of our own tags and a persisted review queue so owner decisions survive rescans; Horror genre alone tags a movie as Halloween; dry run plans and queues but writes no tags.
- **Rationale**: one strong title term should tag, several vague hints should ask, and a manual tag or an owner decision must never be overridden by a rescan. Whole series tagging would put every episode of a Christmas-named show in the row.
- **Impact**: the tag names `<prefix><key>`, `SeasonalPass.tags.json`, `SeasonalPass.review.json` and the `/SeasonalPass/...` routes are now part of the contract. Thresholds are constants for now; TMDb keywords (Phase 2) will add evidence for movies and series and must go through the same classifier.


### 2026-12-14, Library scope and family-friendly filtering
- **Context**: owner does not want kids to be suggested titles outside their libraries, nor gory R-rated movies on the shared main TV, but wants it as a setting, not a hard exclusion.
- **Options considered**: (1) filter by rating inside the home row (Emby sections have no rating field, so impossible); (2) one tag plus per-user hiding only; (3) a second "-family" tag decided at scan time; (4) rely only on Emby's parental limits.
- **Decision**: option 3 plus Emby's own access rules. The scan writes `<prefix><key>-family` for titles at or under a configurable rating (Emby's rating levels, series rating inherited by episodes, unrated off by default, Horror excluded by default); each user is Everything or Family friendly only, and can have libraries hidden from their rows; the scan itself can be limited to chosen libraries. A user's row is only added when it has something that user can see.
- **Rationale**: rows are evaluated as the user, so Emby already hides what their account cannot access; the missing piece was a content-level choice per screen, which a second tag gives without any server change. Scan-time tags keep rows cheap.
- **Impact**: config `UserIds` replaced by `Users` (unreleased, no migration); rows now carry the family flag and a hash of hidden libraries in their journal variant so a settings change replaces them; tag contract adds `<prefix><key>-family`; plugin version 0.2.0 (page changed).


### 2026-12-14, Review queue UI and a mock-data page test
- **Context**: owner chose to build the review queue page next; the settings page had never been exercised beyond "parses".
- **Options considered**: parse-only check (what Hall Pass has); a full browser test against a live Emby login (needs the owner's password, which must not be typed by a tool); a headless render against a mock Emby client.
- **Decision**: add the queue to the settings page with server-side paging (50 per page, `{Total, Items}`), and add `tools/Test-PageRender.ps1`, a headless render test with mock data that also checks the payloads the page would send.
- **Rationale**: catches script errors, missing markup, unescaped names and wrong payloads without credentials. It cannot replace one real dashboard visit.
- **Impact**: `GET /SeasonalPass/Review` response shape changed (unreleased); version 0.3.0 because the page changed.

### 2026-12-14, NFO writes and the first-run runbook
- **Context**: tagging an item makes Emby save its metadata; if the library has local metadata saving on, that writes a .nfo next to the media file (verified on the test server, then cleaned up exactly).
- **Options considered**: ignore it; block tagging in such libraries; warn and document.
- **Decision**: warn on the settings page next to each affected library and add docs/FIRST-RUN.md (dry run first, read samples, decide, then go live, with an undo section). The plugin does not block anything.
- **Rationale**: whether sidecar files are acceptable is the owner's call per library; the plugin cannot know. Dry run is already the default.
- **Impact**: page text, docs only.

### 2026-12-14, TMDb keyword phase design
- **Context**: Emby does not import TMDb keywords as tags, and TMDb has no episode keywords.
- **Options considered**: broad keyword families (christmas eve, santa claus, ...); strict exact names only; skip TMDb.
- **Decision**: strict exact names only (christmas, halloween, thanksgiving), movies only, +0.8 evidence combined with the other evidence, 30-day cache file, off by default, token in plugin settings only (blank field keeps it, never echoed to the page), dry run also queries TMDb, auth failure stops TMDb for the scan with a warning.
- **Rationale**: broad keywords tag too much (a Santa cameo is not a Christmas movie); strict is safe and the review queue catches the middle. Names are not yet checked against the live API.
- **Impact**: config fields UseTmdb, TmdbToken; new cache file SeasonalPass.tmdb.json; version 0.4.0.
### 2026-12-14, Real dashboard visit: two page bugs and a mock fix
- **Context**: first look at the settings page in a real Emby 4.10 dashboard (owner signed in; the assistant never types passwords).
- **Options considered**: trust the mock; test in the real dashboard.
- **Decision**: fix what the visit found and make the mock return Emby's real shapes. The page accepts the library list either as a plain array or as {Items}, and drops collections and playlists from the library lists. Versions 0.4.1 to 0.4.3.
- **Rationale**: the mock returned plain arrays, so every check passed while the real page showed empty libraries, users and holidays with only a toast. The mock now includes the object shape and the extra virtual folders so those checks can fail.
- **Impact**: SeasonalPass.js, 	ools/Test-PageRender.ps1. Lesson: when debugging in the browser pane, do not monkeypatch the page's globals in the tab being tested; open a fresh tab.
### 2026-12-14, Settings page redesign (0.5.0) and per-person library model
- **Context**: owner found the page utilitarian. They also said the per-person library choice ignored the scan selection and what each person can open, and that "hide libraries" was unclear.
- **Options considered**: keep the negative "hide" list; show every library to everyone; a positive list limited to libraries that are scanned and openable.
- **Decision**: page rebuilt as hero, dry-run banner, four stat tiles and four tabs (Holidays, People, Libraries and filters, Review) with a sticky save bar. The per-person control is now "Libraries in their rows": checked means shown, unchecked is left out. It lists only libraries that are in the scan selection (empty means all) and that the person can open (Policy.EnableAllFolders, or the library Guid is in Policy.EnabledFolders; access is stored as Guid, the plugin stores ItemId). Hidden ids are saved only for such libraries. Status API gained Today and Holidays (Key, Active, Start, End, Tagged); HolidayWindow gained NextRange.
- **Rationale**: a list that offers libraries a person cannot see, or that are not scanned, is inconsistent and confusing. Positive wording removes the double negative.
- **Impact**: SeasonalPass.html, SeasonalPass.js, SeasonalPassApiService.cs, HolidayWindow.cs, Stores.cs, Tagger.cs, tests, tools/Test-PageRender.ps1; version 0.5.0. Checked in a real dashboard with a throw-away restricted user (listed only the two allowed libraries; user then deleted). Not checked: phone or TV widths, sticky bar inside Emby scroller.

### 2026-12-14, Doubled holidays after load (0.5.1)
- **Context**: the owner saw every holiday card twice and "Christmas, Christmas" under In season now, on their real server. My first explanation (cached views) was wrong for this case.
- **Options considered**: dedupe in the page only; stop initialising the list with defaults; clean the list inside the settings class.
- **Decision**: PluginConfiguration.Holidays keeps its default list but removes repeats (by key, keeping the last copy) every time it is read, via Holiday.RemoveDuplicates. A settings file saved doubled repairs itself on the next read and save.
- **Rationale**: Emby loads SeasonalPass.xml with XmlSerializer, which adds the saved items to a list that already holds the defaults, so each load-and-save doubled the list. It also fed duplicates to the scanner and row switcher, so a page-only fix would not do. Found by a doubled seed file on the test server: the real loader now returns 3 holidays and the saved choice wins.
- **Impact**: PluginConfiguration.cs, Holiday.cs, a new unit test; version 0.5.1. Any list property initialised with defaults has the same trap (Users and the arrays start empty, so they are safe).

### 2026-12-14, Review tab rebuilt for bulk work (0.5.2)
- **Context**: with hundreds of titles waiting, the action buttons sat below a 50-row page and every choice meant scrolling. The owner asked for per-row buttons and a bar of bulk actions at the top, and wanted the confidence and reasons visible without extra clicks.
- **Options considered**: only move the buttons up; per-row buttons plus a top bar; also group by series, pick by confidence and undo.
- **Decision**: the page loads the whole list (500 per request) and works on it in the browser. Each row has an approve tick and a reject cross. A bar stays pinned at the top with the select-this-page box and a pick-by-confidence choice, and turns into Select all / Clear / Reject selected / Approve selected once something is ticked. Episodes of one series and holiday form a group with Approve all and Reject all (closed when more than 4 episodes). Reasons stay shown, with one Hide evidence / Show evidence button for all rows. After a decision the rows leave the list at once and an Undo bar appears for 12 seconds. The Decide API gained Reset (put entries back to Pending); undo from the Approved or Rejected views restores the earlier choice instead.
- **Rationale**: ticking a row and finding the buttons off screen was the main pain. Grouping and a confidence pick cut a long queue to a few clicks. Undo makes one-click decisions safe.
- **Impact**: SeasonalPass.html, SeasonalPass.js, SeasonalPassApiService.cs (Reset), Stores.cs (ReviewQueue.Reset), Tagger.cs (Undecide), tests, tools/Test-PageRender.ps1; version 0.5.2. Checked in the real dashboard with 260 seeded entries (pinned bar while scrolled, approve and reject with undo against the server). Not checked: phone and TV widths.

### 2026-12-14, Air-date boost follows the owner's holiday dates
- **Context**: the +0.25 "aired during the holiday weeks" boost for episodes used fixed month-day ranges inside the classifier, separate from the dates the owner sets on the Holidays tab.
- **Options considered**: keep the built-in ranges; use the configured window; add a separate setting.
- **Decision**: the scan passes each holiday's configured window to the classifier, and an episode gets the boost when its first air date falls inside that window in the year it aired (HolidayWindow.IsActive on the air date, so wrapping, Nth-weekday and Easter windows work). The built-in ranges remain only as the fallback when no window is passed (unit tests). The boost still needs other evidence first and never creates a match by itself.
- **Rationale**: one set of dates is easier to understand than two. A wider window (for example Nov 15 to Jan 6) now also widens which episodes get the nudge; a narrower one narrows it.
- **Impact**: Classifier.cs, Tagger.cs, three new tests. Titles already tagged or queued keep their old scores until the next scan. No page change, so no version bump yet.

### 2026-12-14, Review rows expand to show the episode itself (0.5.3)
- **Context**: words like ghost and haunted make many episodes look like Halloween candidates. To decide, the owner had a second Emby window open to read each episode's overview, air date and picture.
- **Options considered**: store the overview and date in the review queue at scan time; ask Emby for them when a row is opened.
- **Decision**: each row has a Details button that opens a panel with the picture, series, season and episode, air date, the full overview with the matched words marked, and an Open in Emby link. A toolbar button expands or collapses every row. The page asks Emby (Users/{id}/Items?Ids=...&Fields=Overview,PremiereDate, 40 ids per request) only for rows that are open and on screen, and remembers the answers. Rows in a closed series wait until it is opened. The classifier now puts the matched word in each reason, for example overview: related term ("ghost"), and the page marks those words in the overview.
- **Rationale**: asking Emby when needed means entries already in the queue work at once, the text is always current, and nothing more is stored. Marking the matched word shows at a glance why a title was flagged.
- **Impact**: Classifier.cs (reason text), SeasonalPass.js, SeasonalPass.html, tests, tools/Test-PageRender.ps1; version 0.5.3. Reasons already in the queue keep their old wording (no marked word) until the next scan updates them. Checked in the test dashboard against real items: request shape, season and episode, picture, the no-overview case and a deleted title. Not checked: a real overview with marked words (the test library has none), phone and TV widths.

### 2026-12-14, Review list keeps its order while a series is worked through (0.5.3)
- **Context**: the list was re-sorted by score after every decision. A series is ranked by its best episode, so deciding that episode dropped the whole series down the list, out of view.
- **Options considered**: keep re-sorting; sort once when the list is loaded and keep each title or series in place until it is finished.
- **Decision**: the order is fixed when the list loads (best score first) and each title or series keeps its place until nothing is left of it. A series keeps its place even when it is down to one episode and shows as a plain row. Whether a series starts open (4 episodes or fewer) is also fixed at load, so it does not flip as episodes are decided. Undo reloads without changing places or the page; a filter or status change, or reopening the tab, sorts afresh.
- **Rationale**: the owner works through a series one episode at a time; the list should not move under them.
- **Impact**: SeasonalPass.js (freezeOrder, reviewUnits, loadReview), tools/Test-PageRender.ps1 (new ordering checks; switching the fix off makes them fail with the owner's exact symptom). Tested in the page render test only, not re-checked in the dashboard.

### 2026-12-14, Holiday named on every review row (0.5.3)
- **Context**: inside a series group the rows showed no holiday, and the reason did not say which holiday it was for. A Halloween-titled episode in a Christmas group looked wrongly classified; it was a Christmas candidate because of its overview.
- **Decision**: groups were already split per series and holiday (an episode can be a candidate for more than one holiday, in separate groups). Every row now shows its holiday pill, even inside a group, and the reason line reads "Why Christmas: ...".
- **Impact**: SeasonalPass.js, render test. Reasons already in the queue lack the matched word until the next scan; a rescan fills it in.

### 2026-12-14, A sure match for one holiday rules out a maybe for another (0.5.3)
- **Context**: an episode titled "Halloween" appeared in a Christmas group because a stray word in its overview scored 35% for Christmas. The grouping was correct (per series and holiday); the classification was the problem.
- **Options considered**: leave it to the owner to reject; make the weak overview terms stricter; rule out maybes for other holidays when the item is a sure match for one.
- **Decision**: after scoring an item for every holiday, if it is a sure match (Tag) for at least one, its maybes (Review) for the other holidays are dropped, with the reason "not queued: a sure match for halloween". Sure matches for several holidays all stay (a Halloween and Christmas special is both). With no sure match, maybes stay as before. A pending entry that this rules out is removed on the next scan; decided entries stay.
- **Rationale**: a title that names a holiday settles the question; the weaker words only matter when nothing else does. This removes a whole class of false positives without touching the word lists.
- **Impact**: Classifier.BestFit, Tagger.HandleItem, three unit tests (93 pass). Only takes effect on the next scan. Not run on a real library.

### 2026-12-14, Put back in review and re-scan chosen titles (0.5.4)
- **Context**: the owner approved an episode for Christmas thinking it was for Halloween and had no way to undo it once the Undo bar had gone. The scan also only ran over the whole library.
- **Options considered**: only clear the decision; only re-scan; clear and re-scan together.
- **Decision**: a new endpoint POST SeasonalPass/Review/Rescan takes titles as itemId:holiday and an optional Reset. It looks at just those titles again with the current rules and settings (Tagger.Rescan, same classification as a full scan, including the best-fit rule), and applies or, in a dry run, only plans the result. It refuses while a full scan runs and does not replace the last-scan report. With Reset the decision is cleared first. The page shows Put back in review in the Approved and Rejected lists (row, series group and top bar) and Re-scan selected plus Re-scan this title (in a row's details) everywhere. The reply says how many titles are waiting again and how many were settled by the rules.
- **Rationale**: clearing a decision alone only changes a queue entry, and the tag would still wait for the next full scan. Re-scanning straight away makes it take effect now. A title the rules now settle (a clear match, or no longer a match) does not return to the waiting list: that is the point of re-checking, and the message says so.
- **Impact**: Tagger.cs (Prepare, Rescan), SeasonalPassApiService.cs (RescanRequest), SeasonalPass.js, SeasonalPass.html, tools/Test-PageRender.ps1; version 0.5.4 (0.5.3 never shipped, the bump was needed because the browser cached the 0.5.3 page). Checked on the test server with real items: the endpoint, the buttons, put back from a row and from the bar. Not checked: a title that goes back to waiting (the test library has no title with review-level evidence), tag changes outside dry run.

### 2026-12-14, README added; holiday dates are not editable on the page
- **Context**: the repository had no README. While writing it I checked how holiday dates are set: the Holidays tab shows them but has no controls to change them; they live in the plugin settings file (defaults Christmas Dec 1-31, Halloween Oct 1-31, Thanksgiving 14 days before to 3 days after the fourth Thursday of November).
- **Decision**: README.md written for visitors (what it does, requirements, install and verification, first run, a tour of the settings page, how titles are scored, tags, rows, scheduled tasks, privacy, undoing it, what is not verified, building from source, layout, releases, reporting problems). It states plainly that the dates cannot be edited on the page and lists what is unverified. No license is stated because none has been chosen. docs/FIRST-RUN.md was brought up to date with the current page wording.
- **Impact**: README.md, docs/FIRST-RUN.md. Earlier chat wording that said the dates are set on the Holidays tab was loose: the air-date change (0.5.4) follows the dates shown there, which come from the settings file. A date editor on the page is a possible next step. The README must be kept in step with the page.

### 2026-12-14, MIT license
- **Context**: the repository had no license, so by default nobody could legally reuse it. The owner asked for MIT.
- **Decision**: LICENSE added (standard MIT text, "Copyright (c) 2026 feerlessleadr", the GitHub handle, not a personal name). README License section links to it.
- **Impact**: LICENSE, README.md. Released DLLs up to 0.5.4.0 were published before the file existed; the license applies to the repository from the commit that adds it.

### 2026-12-14, Every holiday tag on a title can be seen, rejected, added or moved (0.5.5)
- **Context**: the owner found titles related to a holiday but tagged with the wrong one, and asked whether one episode can be a sure match for one holiday and a maybe for another. Scores are per holiday and independent. Before 0.5.4 that could happen; since 0.5.4 a sure match drops the maybes for other holidays (BestFit), but sure matches for two holidays are both tagged with no review, and an auto-tagged title is not in the queue, so there was no way to see or reject it.
- **Options considered**: show only the queue entry (does not cover auto-tagged titles); add every auto-tag to the queue (floods it); compute the state of every holiday on demand for the titles on screen.
- **Decision**: new admin endpoint GET SeasonalPass/Review/Holidays?Ids= returns, per title and enabled known holiday, a state (Rejected, Approved, Manual, Tagged, WillBeTagged, Waiting, NoMatch; pure helper HolidayStates, unit tested), score, reasons and whether the tag is on and ours. The details panel shows them with Don't tag, Tag it and Put back in review per holiday. Tagger.Decide now creates a missing queue entry (movies and episodes, known holidays only) so an auto-tagged title can be rejected and an unmatched holiday can be added by hand; entries made this way say "added by you" or "rejected by you". Move = reject the old holiday, approve the new one, then re-scan, offered per title in the details and for the selection in the top bar; only enabled holidays the rules know are offered. A tag added by hand (not in our journal) shows "left alone" with no buttons. The states use cached TMDb keywords only, so opening details never calls TMDb.
- **Rationale**: reuses the existing decision machinery (TagPlanner already honors Approved and Rejected and never touches a hand-added tag), so no new tag logic; the states are computed only for titles whose details are open.
- **Impact**: Core/HolidayStates.cs, Tagger.cs (BuildFacts, HolidayViews, Decide(cfg, ...)), SeasonalPassApiService.cs, SeasonalPass.js/.html, render test (132 checks), HolidayStatesTests (104 unit tests). Version 0.5.5. Decide's signature gained the configuration. Verified on the test server (below in STATUS.md).

### 2026-12-14, Leftover waiting entries and a clearer holiday block (0.5.6)
- **Context**: the owner opened a Friends episode listed for Christmas at 42% whose block said Christmas "No match" and Thanksgiving "a sure match, tag added at the next scan", and could not tell what rejecting Christmas would do. Cause: the Christmas entry was left over from a scan before the best-fit rule (0.5.4); an entry in the waiting list is only dropped when the title is scanned again, while the block shows what the current rules say.
- **Decision**: new state Outdated (a Pending entry the current rules no longer call a maybe), shown as "still in the waiting list from an older scan ... Re-scan clears it" with a Re-scan this title button. The block now says that each holiday is decided on its own. Move preselects the holiday the title already fits (tagged, to be tagged or approved). Rejecting one holiday never touches another; that is how TagPlanner already worked.
- **Impact**: HolidayStates.cs (+2 unit tests, 106 pass), SeasonalPass.js, render test (136 checks), version 0.5.6. Not released, not run on a live server.

### 2026-12-14, Auto-tagged list in the Review tab (0.5.7)
- **Context**: the owner asked where to see what was tagged automatically. There was only a count per holiday and 60 sample lines from the last scan; auto-tagged titles are not in the queue.
- **Decision**: a fourth status, Auto-tagged, in the Review tab. A title is listed for a holiday when our journal says we added that holiday tag and there is no Approved or Rejected entry for it (family tags are not listed). GET SeasonalPass/Review?Status=Auto builds the list once when the first page is asked for (it reads every title) and pages from that snapshot; the status counts gain Auto (cheap, no library reads). Same rows, details, holiday block, series groups and Move as the other lists. The cross takes the tag off straight away (records a reject, then re-scans that title); the tick keeps it for good (records an approve, it moves to Approved, where Put back in review undoes it). No undo bar and no Put back in this list.
- **Rationale**: spot-checking needs the same tools as review without adding every auto-tag to the queue (which would flood it and change what the waiting count means).
- **Impact**: Tagger.AutoTaggedKeys/AutoTaggedCount/AutoTaggedList, SeasonalPassApiService, SeasonalPass.js/.html, render test (142 checks), version 0.5.7. Verified on the test server with a seeded journal (list, holiday filter, count, a decided title drops out); not with real auto-tags (the test library has no matches). Not released.

### 2026-12-15, Where the seasonal rows go, and a Movies/TV filter in Review (0.5.8)
- **Context**: the owner has many home rows and the seasonal rows, added by Emby at the very end, get lost. Separately they asked to look at Movies and TV episodes apart in the Review tab.
- **Options considered**: only position rows when they are first added (a changed setting would not move existing rows); keep them in place on every check.
- **Decision**: settings RowPlacement (End = default and the old behaviour, Top, After) and RowsBefore (default 3), on the Holidays tab. After adding and removing rows, RowSwitcher asks Emby's IUserManager.MoveHomeSections to put our rows together at the chosen place, only when they are not already there (RowPlacer.NewIndex, pure; Emby's move treats the index as the final position when moving up and as the last row's position when moving down, so a downward move gets start + count - 1; the unit tests run the rule against a copy of Emby's decompiled move). Enforced on every check (about every 15 minutes), so a changed setting applies by itself, and a row the person drags elsewhere is moved back; the page says so. Review gets a Type filter (Movies and TV / Movies only / TV episodes only), applied on the page to the loaded list. Not applied in a dry run.
- **Impact**: Core/RowPlacer.cs, PluginConfiguration, RowSwitcher, SeasonalPass.js/.html, RowPlacerTests (12 cases, 118 unit tests), render test (150 checks), version 0.5.8. Verified on the test server with a throw-away user (deleted): Top, After 3, After 1 and End on a real home screen. Not released. Not verified: more than one seasonal row at once on a live server (unit-tested only), the Type filter live, phone/TV widths.

### 2026-12-15, Order and watched filter for the seasonal rows (0.6.0)
- **Context**: the owner asked how the titles inside a row are ordered. The plugin set no sort, so Emby's default for a tag row applied (not checked). The owner wanted a sort setting, random by default, SmartLists-style choices, and a hide/show/only watched option.
- **Options considered**: per-holiday or per-person settings (more UI, rare need) versus one shared setting; keeping the old no-sort rows until the holiday ends versus replacing them.
- **Decision**: two shared settings in a new "What is in the rows" card: Order (RowSort: Random default, Name A-Z/Z-A, recently/oldest added, newest/oldest release, highest rated, shortest/longest, by show then season and episode, not watched for longest) and Watched titles (PlayedFilter: All default, unwatched only, watched only). Written to the home section as SortBy (comma-joined fields, name as the tie-break) and SortOrder, and Query.IsPlayed. The choice is part of the row variant suffix (`-o<sort>[p<played>]`), so a change replaces the rows at the next check, and existing rows made before 0.6.0 are replaced by random ones too. The empty-row check also applies the watched filter, so a row with nothing left to show is skipped.
- **Rationale**: Emby does the sorting and filtering itself per user, so nothing is stored per title; the variant suffix reuses the existing replace mechanism (as for family and hidden libraries).
- **Impact**: Core/RowOrder.cs, RowPlanner, RowSwitcher, PluginConfiguration (RowSortOrder, RowPlayed), page card, 12 new unit tests (130), render test, version 0.6.0. Verified on the test server with a throw-away user: Name Z-A, Random (different order on each load), unwatched only, watched only, recently added, via the section items endpoint. Not verified: the dashboard card live, other sorts live (Name A-Z, release date, rating, runtime, show/episode order, not watched for longest), apps other than the dashboard, Random on a TV/phone app (some apps may cache a row). Not released.

### 2026-12-15, Per-person order, watched-first sorts, no row size limit (0.6.0, before release)
- **Context**: after the first 0.6.0 build the owner asked for unwatched-first AND watched-first sorts, a configurable limit on how many titles a row holds, per-person settings, and newest-episodes-first.
- **Findings** (decompiled 4.10.1.0 plus live tests): a home section (ContentSection) has no limit field and its query (ItemsQuery) has no Limit, so a row size cap cannot be set. Sorting on IsPlayed or IsUnplayed puts played titles first in BOTH directions (direction is ignored for it); DatePlayed puts never-played last. PlayCount works: ascending puts unplayed first, descending puts played first, with Random as the tie-break so each group is shuffled. "Newest first" by PremiereDate is already the air date for episodes, so a separate newest-episodes sort would be a duplicate; the label now says so.
- **Decision**: added UnwatchedFirst and WatchedFirst (SortBy PlayCount,Random). Removed the draft "not watched for longest first" (DatePlayed ascending listed played titles first, the opposite of its name). Per-person order and watched filter are optional fields on UserSetting (null means the plugin-wide value); the page shows them on each person's card with "Same as everyone". No limit setting. Offered instead: a per-person playlist the plugin keeps filled with N picks (a different, bigger design; not built, not decided).
- **Rationale**: only build what Emby can do honestly; a cap done with a hidden playlist changes how rows are made and how random works (picked when the plugin runs, not on every load), so it needs the owner's decision first.
- **Impact**: RowOrder.cs, UserSetting, RowSwitcher, page (card, People tab), tests (132 unit, render test), version 0.6.0 still unreleased. Verified live with two throw-away users: global Random, UnwatchedFirst, one person on WatchedFirst, one person on Name Z-A while the other follows the global order; saved settings round-trip with null overrides. Not verified: the new card and per-person selects in a real dashboard, other sorts live, apps other than the dashboard.

### 2026-12-15, Row size limit dropped
- **Context**: Emby home sections cannot cap their size (see the entry above); the only way was a per-person playlist the plugin fills with N picks.
- **Decision**: the owner chose to skip the limit. No playlist, no limit setting.
- **Impact**: none in code; README and STATUS already say Emby cannot cap a row. Reverses nothing.

### 2026-12-15, Returning to the tab no longer reloads the page (0.6.1)
- **Context**: the owner saw the Review list jump back to page one after switching to another browser tab and back, with no input.
- **Cause**: Emby calls the page's onResume every time the browser tab becomes visible again, and onResume reloaded everything (settings, users, libraries, the review list), which reset the review page and also replaced any settings changed but not yet saved.
- **Decision**: once loaded, onResume only refreshes the status counts and keeps the screen as it is (`this.loaded`). A fresh page instance still loads in full.
- **Impact**: SeasonalPass.js, render test (a check that fails without the guard: shows page 0 and drops the unsaved flag), version 0.6.1. Verified by the render test only, not in a real browser tab switch. Not released.

### 2026-12-15, How to get a TMDb token, shown on the page (0.6.2)
- **Context**: the owner asked for a link or instructions for admins who have no TMDb read access token.
- **Decision**: a collapsed "Don't have a token? How to get one (free)" section in the TMDb card with four steps and two links (signup and API settings, both on www.themoviedb.org, opened in a new tab with noopener noreferrer); the same steps in the README. The steps are written from memory of TMDb's site.
- **Impact**: SeasonalPass.html, README, render test (links checked), version 0.6.2. Not verified: that TMDb's current wording and form still match the steps; the page in a real dashboard. Not released.

### 2026-12-15, Row check report and "Check the rows now" (0.6.3)
- **Context**: the owner set the rows to the very top, saved, scanned and waited over 30 minutes, and the rows stayed at the bottom. The placement worked on the test server (throw-away users), so the cause on the owner's server is unknown. The plugin only showed the scan result, not what the row check did or why it skipped something.
- **Findings while reproducing** (test server, 4.10.1.0): (1) the row check only runs the placement when dry run is off; (2) for a user with no saved home sections, Emby's internal list is empty, so the first row we add becomes the only saved section (the default rows are not kept), while the REST list shows defaults; (3) the stored list has one "Latest Media" section where the REST list shows one per library, so row counts differ; (4) with saved sections, Top and After placement work and are idempotent.
- **Decision**: RowSwitcher keeps the last check (time, dry run, lines) and every check now says what happened per person: dry run on (nothing moved), no rows to place, moved, or already in place with the stored row list. New route POST SeasonalPass/CheckRows runs a check now; the Status route returns LastRowCheck; a "Check the rows now" button and the last check are shown in the "Where the rows go" card.
- **Rationale**: without the report there is no way to tell dry run, a missing row, a failed move or a client that ignores the order apart. The fix for the owner's case waits for what the report shows.
- **Impact**: RowSwitcher, SeasonalPassApiService, page card, render test, version 0.6.3. NOT verified: the owner's problem is not reproduced or fixed; whether the web client or apps show the stored order. Not released. Open risk (2) above (users with no saved home sections lose their default rows when we add one) is not handled.

### 2026-12-15, Nothing above My Media, and changes apply on save (0.6.4)
- **Context**: with "At the very top" the rows landed above My Media (the owner called that dumb) and a changed setting only took effect at the next 15-minute check. Placement itself worked once the page was reloaded.
- **Decision**: "Top" now means right after the My Media section (the home section of type userviews, found by type, wherever it sits); "After the first N rows" is the later of N and just after My Media; nothing is ever placed above My Media. Saving on the page runs the row check at once (POST SeasonalPass/CheckRows), and a scan runs it when it finishes (so rows for newly tagged titles appear without waiting). Row checks are serialised by a lock. The enum value Top and saved settings keep their names, so existing settings carry over with the new meaning.
- **Impact**: RowPlacer (optional mediaIds), RowSwitcher, ScanLibraryTask, API scan, page labels and save, 6 new unit tests (138), render test, version 0.6.4. Verified live on the test server with a throw-away user whose Continue Watching sat above My Media: Top and After 1 put the row right after My Media, After 5 later. Caveat: N counts stored home sections, where Emby stores all "Latest ..." rows as one section. Not verified: the owner's server, apps other than the dashboard. Not released.

### 2026-12-21, Kids lost their default home rows (0.6.5)
- **Context**: the owner logged into the kids' accounts and saw only the two seasonal rows; My Media, Latest etc. were gone. This is the open risk (2) logged under 0.6.3.
- **Root cause** (decompiled 4.10.1.0): a user who never edited their home screen has no stored sections, and Emby builds the default rows on the fly (`GetLegacyHomeSections`, from the old `homesectionN` preferences). Emby's own REST save and delete first copy those defaults into storage (`EnsureSavedSections`). Our `IUserManager.AddHomeSection` call did not, so the first row we stored became the entire stored home screen and the defaults disappeared.
- **Decision**: before adding rows, if the user's stored sections are empty or all ours (journal), delete ours, store the defaults (`RowSwitcher.LegacyDefaults`, a port of Emby's builder), then add our rows. Because of the "all ours" test it also repairs users already broken by 0.5.x to 0.6.4. Dry run only reports it.
- **Rationale**: only the storing side is reachable from a plugin (the builder is private to Emby.Api), so the port is the way. Alternative of skipping such users was rejected: it would mean no seasonal rows for anyone who never customised.
- **Impact**: RowSwitcher, version 0.6.5. NOT verified live yet. Side effect: a user who deliberately deleted every default row and kept only ours gets the defaults back. Defaults are stored as a snapshot, so later Emby changes to defaults will not reach those users.
- **Live test 2026-12-21 (0.6.5, private fresh Emby 4.10.1.0 on its own port and data folder, two throw-away users, 3 empty-ish movie files; all removed afterwards)**: a user with no saved home screen kept My Media, Continue Watching, Continue Listening, On Now and Latest next to the new Christmas Movies row. A user reduced to only the seasonal row (the owner's symptom, made by deleting the defaults through the REST API) got all the defaults back at the next row check, with the seasonal row still last; a second check changed nothing. NOT verified: a user with customised old `homesectionN` preferences, Live TV access off, the owner's server, other clients, the Episodes row (no episodes in the test library), the row removal at the end of a season.

### 2026-12-21, Guided first run on the settings page (0.6.6)
- **Context**: a person on another Emby server tried the plugin and found it confusing: unclear what to do and in which order, and how Dry run relates to tags being written.
- **Findings**: the order in FIRST-RUN.md put "pick users" last, but with no one ticked no row ever appears; Dry run also blocks all row changes, not only tags, which the page never said; turning it off alone writes nothing until a scan runs.
- **Decision**: a "What to do, in order" card above the stat tiles (five steps, each ticked from real state: people ticked, a scan done, live and scanned; buttons jump to the tab; folds itself once the three required steps are done), a Dry run on/off table, and a clearer banner text. FIRST-RUN.md reordered the same way. No behaviour change.
- **Impact**: SeasonalPass.html, SeasonalPass.js, render test (5 new checks, 165 total), FIRST-RUN.md, version 0.6.6. Released as v0.6.6.0 (commit b175b21). Also: 0.6.5 was released today (v0.6.5.0, commit 0490691): the default home rows fix.
- **Owner confirmation 2026-12-22**: after installing the release on the real server (0.6.5 fix, shipped in 0.6.6) the kids' home screens were back to normal. This closes the open risk logged under 0.6.3.
