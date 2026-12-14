# STATUS: Seasonal Pass (seasonal-pass-emby)

Last updated: 2026-12-14. Version 0.5.4 released (v0.5.4.0). Review tab: details per row, put back in review, re-scan chosen titles, stable order; scan: best-fit rule across holidays and air-date boost following the configured dates.

## What this is
An Emby plugin: classifies holiday movies/series/episodes, tags them, and shows a home-screen row per holiday only during its date window.

## Done
- 2026-12-14: research (see `C:\dev\_docs\RESEARCH-seasonal-home-row.md`), project registered, name locked.
- 2026-12-14: Phase 0 spike run on the shared test server (details and results in `DECISIONS.md`, entry "Phase 0 spike results"). Outcome: GO for building our own row switcher.

## Phase 0 results (verified live on the test server, web client only)
- A tag-filtered `items` section created with `POST /Users/{id}/HomeSections` (ItemTypes Movie+Episode, or ItemTypes empty) returns movies AND episodes, and the web client shows it on the home page with both kinds of card.
- A row whose tag id is unused or does not exist returns 0 items (it does not fall back to everything).
- Plugin code can call `IUserManager.GetHomeSections / AddHomeSection / DeleteHomeSections` (tested with a throw-away plugin; add, read back, delete all worked).
- The NuGet package `MediaBrowser.Server.Core` 4.9.1.90 (Hall Pass template) does NOT contain these methods (nor `ContentSection`). Only 4.11 betas exist on NuGet. So build against the server's own `system` DLLs (`EmbySystemDir`, net8.0), like SmartLists. Minimum server 4.10.0.4.

## Phase 1 scaffold (2026-12-14, version 0.1.0, not committed, no repo yet)
- Built: plugin shell and GUID, settings (dry run default ON, tag prefix, user list, holidays), date-window logic (fixed dates incl. year wrap, Nth weekday, Easter), row planner, journal of rows we created, row switcher (IUserManager home sections), scheduled task every 15 minutes, basic settings page.
- Verified: builds with 0 warnings against the 4.10.1.0 server DLLs; 16 unit tests pass (windows, Easter, Thanksgiving, planner); live on the test server with a throw-away user: plugin and task load, dry run changes nothing, live run adds "Christmas Movies" (2 movies) and "Christmas Episodes" (3 episodes), a second run adds no duplicates, disabling a holiday removes its rows, re-enabling re-adds them, deselecting the user removes their rows. Test data, plugin files and settings were removed afterwards.
- NOT verified: the settings page in a browser (script untested), the 15-minute trigger firing on its own, behavior when the server restarts mid-season, other users' hand-made sections (the planner only deletes ids in its own journal), Roku and iOS.
- Not built yet: TMDb keywords, review queue UI on the settings page, Embidextrous tab.

## Phase 1b: classifier and tag writer (2026-12-14, built and live-tested, not committed)
- Built: text classifier (`Core/Classifier.cs`) with rules for Christmas, Halloween, Thanksgiving; scores combine like independent evidence (one strong title term tags; weak hints only queue). Horror genre tags a movie for Halloween (owner asked for scary movies). Episodes also use series name and a small air-date nudge. Tag decision table (`Core/TagPlanner.cs`), a ledger of tags we added (`SeasonalPass.tags.json`), a review queue with owner approve/reject (`SeasonalPass.review.json`), the scanner (`Services/Tagger.cs`), a daily scan task at 3:00, and admin-only API: `GET /SeasonalPass/Status`, `POST /SeasonalPass/Scan`, `GET /SeasonalPass/Review`, `POST /SeasonalPass/Review/Decide` (items as `itemId:holiday`).
- Rules: tags are `<prefix><holiday key>` (default `holiday-christmas`); a tag you added by hand is never removed; a tag we added comes off when the evidence goes away, unless you approved it; a rejected item is never tagged or queued again; dry run (the default) plans and fills the queue but writes no tags.
- Verified: 48 unit tests pass; on the test server (167 movies and episodes) a dry run planned 3 tags and 1 review entry and wrote nothing; the live run wrote those 3 tags; a second run changed nothing; approving the queued item tagged it on the next scan; reverting the text removed only our tag. The 163 untouched items got no tags. Test edits were reverted and plugin files removed.
- NOT verified: speed and memory on a large real library (scan pages 500 items at a time); whether saving a tag also writes NFO or sidecar files in the media folders when a library has "save metadata in media folders" on (Emby's normal tag edit does this, so check one real item before the first live scan); the false-positive rate on real titles (run a dry run on the real library and read the samples first); the review queue has no UI yet (use the API).
- Known limits: English text only; movies and episodes only (a series itself is not tagged); the classifier covers only Christmas, Halloween and Thanksgiving, and a holiday added in settings does nothing until it has rules.

## Not verified (owner or later phase)
- Android TV, Roku, iOS, Apple TV, Samsung, LG, Fire TV, Kodi: whether each shows an `items` home row at all, and with episodes. Needs a real device check.
- Real artwork, Spotlight view, large libraries, how long Emby keeps an unused tag item.
- Classifier accuracy (nothing built).

## Phase 1c: library and family-friendly filters (2026-12-14, version 0.2.0, built and live-tested, not committed)
Added at the owner's request: admin control over which libraries are used and over mature content on shared screens. Nothing is excluded outright; it is all settings.
- **Libraries to scan** (`IncludedLibraryIds`, empty = all): only titles in the checked libraries are tagged. Tags we added earlier to titles outside the scope are taken off on the next scan (only tags in our ledger).
- **Family friendly** (`FamilyMaxRating`, default PG; `UnratedIsFamily`, default off; `ExcludeHorrorFromFamily`, default on): each holiday gets a second tag `<prefix><key>-family` on titles at or under that rating. Ratings are compared with Emby's own numeric levels (so TV-PG, PG and other countries' systems work), episodes inherit their series' rating, and an unknown rating means nothing counts as family.
- **Per user** (`Users`: user id, `Content` = Everything or Family friendly only, `HiddenLibraryIds`): a family-only user's rows filter by the `-family` tag; hidden libraries are passed to the row as excluded folders. Changing either replaces that user's rows. A user's row is skipped when they can see nothing in it (Emby's own library access and parental limits apply to rows automatically, and the plugin checks as that user before adding a row).
- **Settings page** rewritten: libraries, family rating and the two checkboxes, per-user content level and hidden libraries, per-holiday layout, "Save and scan now" and a last-scan summary. The page script parses and builds over its markup in headless Chrome (Hall Pass's checker); it has NOT been clicked through with a real login.
- Verified live (test server, three throw-away users, restored afterwards): a PG and a TV-PG title got the family tag, an R title only the plain tag, an unrated episode neither until the unrated option was on; the Everything user saw all, the TV-only child saw only the family Episodes row (no Movies row, since they cannot access movies), the user with the TV library hidden saw only Movies; switching a user to family-only replaced their rows and dropped the R title; limiting the scan to the Movies library removed our tags from episodes and a full scan restored them; an unknown rating produced a warning and removed our family tags. 60 unit tests pass.
- NOT verified: the page with a real login; a very large library; titles whose rating Emby cannot map; a library permission that Emby grants some other way (for example parental limit by tag) beyond what the access check covers; Roku and iOS.
- Limits: the family tag is decided at scan time (a rating change shows after the next scan); episodes with no rating on themselves or their series count as unrated; the kid's own Emby limits still decide what they can see, so "Family friendly only" is an extra filter, not a replacement for Emby's parental controls. Gory or mature content rated low (a PG-13 horror film) is kept out only if its genre is Horror.
## Phase 1d: review queue on the settings page (2026-12-14, version 0.3.0, built and tested, not committed)
- The settings page now has a Review queue section: filter by Waiting / Approved / Rejected and by holiday, 50 per page with Previous/Next, each title shown with its series, type, holiday, how sure the plugin is and why; tick titles (or "select everything on this page") and Approve or Reject. The page says tags change on the next scan. The API list is now paged: `GET /SeasonalPass/Review?Status=&Holiday=&Skip=&Take=` returns `{Total, Items}`.
- New test: `powershell -ExecutionPolicy Bypass -File tools\Test-PageRender.ps1` loads the real page in headless Chrome or Edge against a mock Emby client and mock data, clicks through it and checks what it shows and what it would send (26 checks: libraries, family rating, users, holidays, scan summary, queue listing, escaping of names, approve/reject payloads, filters, save payloads). I proved it can fail by sabotaging the script on purpose. 62 unit tests also pass.
- Verified live (test server, dry run): the new page files are served at 0.3.0; 3 borderline items queued; paging split them 2 and 1; the holiday and status filters worked; approving one moved it to Approved; no tags were written. Test edits reverted, plugin files removed.
- NOT verified: the page inside a real Emby dashboard with a real login (the mock does not run Emby's own page framework or its custom elements, which `is="emby-select"` and `is="emby-checkbox"` rely on); the layout and look on a phone or TV browser.
- Note: the Approved and Rejected lists have no "undo to waiting" button; approving a rejected title (or the reverse) is the way to change a decision.
## Phase 1e: TMDb keywords, NFO finding, first-run runbook (2026-12-14, version 0.4.3, built, tested and released as v0.4.3.0)
- TMDb phase built: for Movie items only, the scan asks TMDb for the movie's keywords (GET /movie/{id}/keywords, Bearer token in the header only) and an exact keyword match (christmas, halloween, thanksgiving) adds 0.8 evidence. Results are cached 30 days in SeasonalPass.tmdb.json; 404 gives an empty list, 401/403 stops TMDb for that scan with a warning, 429 waits once. Off by default (UseTmdb); the token is typed on the settings page, stored in the plugin settings only, never sent back to the page, kept when the field is left blank, and removable with a checkbox. A dry run also queries TMDb (read-only). Episodes never use TMDb (it has no episode keywords).
- 80 unit tests and 34 page render checks pass (the render checks cover the token never appearing in the page, kept/replaced/cleared on save, and no token in URLs or messages).
- NFO finding (verified on the test server): when a library saves local metadata with the NFO saver, adding a tag makes Emby write or update a .nfo file next to the media file. The settings page labels such libraries and docs/FIRST-RUN.md (new) walks through the first run on the real server, including undoing it.
- Dashboard visit (2026-12-14, real Emby 4.10 dashboard, admin login by the owner, test server): the page renders and works end to end (libraries, family rating, users, holidays, TMDb section, save, dry-run scan of 167 items, last-scan summary, empty review queue). It found two bugs the mock hid, both fixed: Emby 4.10 returns the library list as {Items} (page showed no libraries, users or holidays), and collections and playlists were listed as scannable libraries. The mock now returns the real shapes. A tab I had polluted with debug hooks looked broken; a fresh tab was fine. NOT verified in the dashboard: approving a queue item, a typed TMDb token round trip, a phone or TV browser layout, and whether a browser that already loaded an older plugin version shows a stale page after an upgrade.
- NOT verified: a live call to TMDb (no token available here); whether TMDb's keyword names are exactly the strict ones used (christmas, halloween, thanksgiving); behavior on a large real library.
## Next action
1. Owner checks 0.5.4 on the real server. NOT verified: phone/TV widths; tag changes outside a dry run from re-scan and put-back; the 60% default of pick-by-confidence against real scores; real overview text with marked words. After upgrading, run a scan and refresh the browser (Emby caches plugin pages).
2. Owner tests the released plugin on the real server using docs/FIRST-RUN.md: dry run, read samples and queue, decide about NFO writes, then turn the dry run off. README.md (added after 0.5.4) describes the plugin for GitHub visitors; keep it in step with the page. No LICENSE file yet (owner to choose). Holiday dates are shown but NOT editable on the page (only via SeasonalPass.xml).
3. After the owner pastes a TMDb token and runs a dry run, check the TMDb counts in the scan summary and tune keyword names if needed.
4. Releases (all 2026-12-14, each: workflow succeeded, SHA-256 matches the downloaded DLL, attestation verified; the released DLLs themselves have not been run on a server, the same code was live-tested): v0.4.3.0 (first release); v0.5.0.0 (page redesign, SHA-256 e9c87794...27e5d6); v0.5.1.0 (fix: Emby's XML loader added saved holidays onto the default list, so they doubled on every load, also reaching the scanner and row switcher; the list now removes repeats, SHA-256 47fcb356...ead4c); v0.5.2.0 (Review tab rebuilt, Decide API gained Reset for Undo, SHA-256 cd75397b...cb0677; commit a17e2fa). Next release tag is v + version + ".0"; release notes docs/releases/v<tag>.md must be committed first; only on "publish it". v0.5.4.0 (commit 7d39455; includes the never-published 0.5.3; workflow succeeded, SHA-256 6b9e0193...7fc73 matches the downloaded DLL, attestation verified; notes in docs/releases/v0.5.4.0.md).
5. Repo security (feerlessleadr/seasonal-pass-emby, public): secret scanning with push protection, Dependabot alerts, security updates and weekly version PRs, private vulnerability reporting, CodeQL default setup, immutable releases (a published release cannot be changed), branch protection against force-push and deletion. CI runs the unit tests only (the plugin build needs Emby DLLs, which the release workflow downloads with a pinned SHA-256). Stayed disabled: secret-scanning non-provider patterns and validity checks. The token used here cannot start workflows by hand.
## Owner decisions (2026-12-14)
- Devices: Android phone, Android TV, iOS (Android and Android TV verified in emulators; iOS unverified, owner cannot test it).
- Users: a chosen list, picked in the plugin settings page (not all users).
- Row layout: configurable per holiday; default two rows (Movies, Episodes).
- First holidays: Christmas, Halloween/scary, Thanksgiving. Others (Easter, Valentine's) later.
- TMDb: owner has a read access token and will paste it into the settings page himself; never stored in files or shown in chat. Phase 2.
## Notes
- The portable test server updated itself from 4.10.1.0 to 4.10.3.0 during this session (it self-updates). Plugins built against the `system` DLLs should be rebuilt or rechecked after such updates.

## App support evidence (changelogs read 2026-12-14; first supporting versions, none names Single Collection or Dynamic Media)
- Android phone/tablet: 3.5.30 (2026-02-26) "Support new home screen options in 4.10 server"; later entries add Spotlight.
- Android TV / Fire TV: 2.1.48 "Support new home screen settings in 4.10.x" and "Add Collections to home screen sections" (year not printed); the newest entries (2.5.03, 2.5.05) say nothing about sections.
- iOS: only "Add new spotlight home screen section option (requires Emby Server 4.10+)" in 2.2.57 (year not printed); no entry says "new home screen options".
- Verdict: Android is likely, Android TV probable, iOS unconfirmed. Owner can test Android and Android TV only. The owner has no iOS device; iOS needs another tester or a forum question.

## Device test (2026-12-14): physical devices cannot reach the test server
The owner's phone could not reach the test server on this work PC (work restrictions on inbound access; the Windows firewall already had allow rules for port 8096, so the block is outside Windows Firewall). Not worked around. All test data (rows, playlist, throw-away user, tags) was removed and the server was stopped by its own process ids. Options still open: (a) Android emulator on this PC (a phone AVD with a Play Store image exists; no Android TV image; the Emby app must be installed from Play Store with the owner's own Google sign-in, or from an APK the owner approves downloading), (b) the owner adds the same rows to their own account on the production server through Emby's Settings > Home Screen editor and removes them afterwards. iOS cannot be tested by the owner.


## Android emulator result (2026-12-14)
- Official Emby Android app 3.5.82 (x86_64 build from the MediaBrowser/Emby.Releases repo) ran in the Android 17 emulator against the test server 4.10.3.0, reached at the emulator's host alias (not the PC LAN address, which the app could not connect to).
- All three rows appeared on the home screen for the throw-away user and showed correct content: TEST 1 tag row (movies + episodes, Bulk Movie card seen), TEST 2 Spotlight episodes (large card, "S1:E1 - Test Show Alpha S01E01"), TEST 3 single playlist (episode cards with series name). Black art is only missing test artwork.
- Still NOT verified: Android TV app, iOS app, tapping through to playback, and real (non-test) library behavior.
- An SSL prompt for Emby's cloud service appeared (work proxy re-signs it); it was cancelled and was not needed for local access.
- Torn down afterwards: rows, playlist, user, tag, app uninstalled, emulator and test server stopped.


## Android TV emulator result (2026-12-14)
- Emby for Android TV (package tv.emby.embyatv, APK from MediaBrowser/Emby.Releases) in an Android 16 TV emulator against server 4.10.3.0, as the throw-away user. All three rows appeared with correct content: TEST 1 tag row (movies and episode cards), TEST 2 Spotlight (episodes, carousel with "DETAILS..." button), TEST 3 single playlist (episode cards with series name and S/E).
- The TV app also offers to switch to the standard Android app on TVs (so some TV users run the phone app, which was verified separately).
- Still NOT verified: iOS, playback, real hardware, non-test data.
- Left on this PC: TV system image (about 1 GB, in the Android SDK) and AVD SeasonalPass_TV. Remove if the space is wanted.
- Torn down: rows, playlist, user, tag, TV app uninstalled, emulator and test server stopped.





