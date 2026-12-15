> **Persistent docs (workspace):** read `C:\dev\_docs\WORKSPACE.md` (environment, how projects connect) and `STATUS.md` here before starting. Search `DECISIONS.md` only when a past decision matters. The keep-docs-updated rules live in `C:\dev\CLAUDE.md`. This project will be a PUBLIC repo: no LAN addresses, internal host names, Windows user names, work email, TMDb tokens or other secrets in any file here.

# Seasonal Pass (Emby plugin): notes for Claude

Emby Server plugin that finds holiday-themed movies, series and TV episodes (Christmas, Halloween, Thanksgiving, Easter, ...), tags them permanently, and shows each holiday as a home-screen row only inside its date window. Research and the reasoning behind the design: `C:\dev\_docs\RESEARCH-seasonal-home-row.md` (read its addendum first), and `DECISIONS.md` here.

## Status
Registered 2026-12-14. Phase 0 spike done (GO). Phase 1 (rows, tagger, library and family filters) built 2026-12-14, version 0.5.9 released, 0.6.0 built (not released) (holiday tags and Move in the Review tab; settings page redesign; TMDb keyword phase added, dashboard-tested), no git repo yet; next step is in `STATUS.md`. Build: `dotnet build SeasonalPass -c Release -p:EmbySystemDir=<Emby system folder>`; tests: `dotnet test SeasonalPass.Tests` (Emby-free logic only); page: `powershell -ExecutionPolicy Bypass -File tools\Test-PageRender.ps1` (run after any change to the page script or markup, and bump the version).

## Fixed names (never change once the DLL ships)
Product Seasonal Pass (name locked 2026-12-14), short name `SeasonalPass`: DLL `SeasonalPass.dll`, namespace `SeasonalPass`, routes `/emby/SeasonalPass/...`, key header `X-SeasonalPass-Api-Key` (if a key is ever needed), settings file `SeasonalPass.xml`, data files `SeasonalPass.*.json`, planned repo `feerlessleadr/seasonal-pass-emby`. Plugin GUID `c23ebe2c-4898-4d05-812e-63ab06f11886` (generated 2026-12-14, never changes).

## Design in one paragraph
Three parts. (1) Classifier: scored evidence per item (TMDb keyword allowlist for movies and series; whole-word title and overview regex, curated lists and air date for episodes), borderline items go to a review queue. (2) Tagger: writes permanent tags with a managed prefix (for example `holiday-christmas`), tracked in the plugin's own journal so manual tags are never touched; tags stay year-round. (3) Row switcher: a scheduled task (about every 15 minutes) adds or removes per-user home sections (`items` type, tag filter) via `IUserManager.AddHomeSection` / `DeleteHomeSections` when a holiday window starts or ends. Windows: fixed dates, Nth weekday of a month, Easter.

## Emby facts verified for this design (decompiled 4.10.1.0; see the research note)
- Server-side home sections exist from 4.10.0.4: `GET/POST /Users/{id}/HomeSections`, `.../Delete`, `.../Move`; `IUserManager` has `GetHomeSections`, `AddHomeSection`, `UpdateHomeSection`, `DeleteHomeSections`, `MoveHomeSections`.
- A `ContentSection` has no date field. `boxset`/`playlist`/`tag` sections with a missing ParentId return an empty row (no error). An `items` section with empty `ItemTypes` returns all non-folder items (movies and episodes) filtered by `Query.TagIds`.
- A tag item exists only while some item carries the tag; skip the row when it does not exist.
- Phase 0 spike (2026-12-14) verified on the test server: tag rows with ItemTypes Movie+Episode return and render episodes in the web client; plugin code can add and delete sections; an unused or nonexistent tag id returns 0 items. NOT verified: other apps (Android TV, Roku, iOS, ...).

## Conventions
- Template for structure: `C:\dev\hall-pass-emby` (config page, journal, review queue, events). Do NOT copy its package reference: build net8.0 against the server `system` DLLs like SmartLists (`-p:EmbySystemDir=...`), because the NuGet 4.9.1.90 package lacks the home-section methods (spike 2026-12-14). Plugin facts: embedded config page needs `EnableInMainMenu = true`; bump the version for any page change (Emby caches pages by version); two DLL copies stop the plugin loading.
- Dry run is the default. Never print or store the TMDb token. Say what was NOT verified.
- Commits (once the repo exists) are authored as `feerlessleadr <github@thecgkg.com>` with `git commit -F <file>`. Releases only when the owner says "publish it".
- The shared test Emby server (port 8096) is used by other sessions: check `/Sessions` first, use throw-away users, restore plugin files afterwards, never touch real users.
- Do not edit another project's code from this session. If the Embidextrous contract needs a tab or event, write the contract here and tell the owner.




