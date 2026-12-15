# Seasonal Pass

[![CI](https://github.com/feerlessleadr/seasonal-pass-emby/actions/workflows/ci.yml/badge.svg)](https://github.com/feerlessleadr/seasonal-pass-emby/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/feerlessleadr/seasonal-pass-emby)](https://github.com/feerlessleadr/seasonal-pass-emby/releases/latest)

An [Emby Server](https://emby.media) plugin that finds holiday-themed movies and TV episodes, tags them, and shows each
holiday as a row on the home screen **only while that holiday is in season**. Christmas rows appear in December and are
gone in January, with nothing for you to do in between.

Out of the box it knows **Christmas, Halloween and Thanksgiving**.

> **Early release.** Seasonal Pass was tested on a small test library, not yet on a large real one. It starts in **dry-run
> mode**, which plans every change and writes nothing, so you can read the results before it touches your library.
> See [Not verified yet](#not-verified-yet).

## Contents

- [What it does](#what-it-does)
- [Requirements](#requirements)
- [Install](#install)
- [First run](#first-run)
- [The settings page](#the-settings-page)
- [How titles are chosen](#how-titles-are-chosen)
- [Tags the plugin writes](#tags-the-plugin-writes)
- [Home screen rows](#home-screen-rows)
- [Scheduled tasks](#scheduled-tasks)
- [Privacy and security](#privacy-and-security)
- [Undoing it](#undoing-it)
- [Not verified yet](#not-verified-yet)
- [Build from source](#build-from-source)
- [Project layout](#project-layout)
- [Releases](#releases)
- [Reporting problems](#reporting-problems)
- [License](#license)

## What it does

Emby has no built-in way to say "show me Christmas movies in December". Seasonal Pass does it in three parts:

1. **Classifier.** It reads each movie and episode (title, series name, overview, genres, air date and, optionally,
   TMDb keywords), scores how likely it is to belong to each holiday, and sorts the result into *sure*, *maybe* or *no*.
2. **Tagger.** Sure matches get a permanent tag such as `holiday-christmas`. Maybes go to a **review queue** on the
   settings page so you can approve or reject them. The plugin keeps a record of the tags it added and never removes a tag
   you added yourself.
3. **Row switcher.** A scheduled task adds or removes a home screen row for each person you choose, based on today's date.
   The rows are ordinary Emby home sections that filter by the tag, so they only ever show titles that person's own
   account can open.

Other things it does:

- **Family friendly mode per person.** For children and shared screens, rows can be limited to titles rated at or under a
  limit you choose, with options for unrated titles and Horror.
- **Per-person library choice.** Leave a library (for example a 4K library) out of one person's rows.
- **Episode-aware.** Holiday episodes of ordinary shows (the Christmas episode of a sitcom) are found and shown next to
  holiday movies, in their own row or the same one.
- **A review queue built for bulk work.** Per-row approve and reject, series groups, pick by confidence, an expandable
  details panel with the overview and picture, undo, and put-back.

## Requirements

- Emby Server **4.10.0.4 or newer**. Per-user server-side home sections, which the plugin relies on, first appeared in
  that version. Tested on 4.10.1.0.
- Permission to add a plugin to the server's `plugins` folder.

## Install

1. Download `SeasonalPass.dll` and `SeasonalPass.dll.sha256` from the
   [latest release](https://github.com/feerlessleadr/seasonal-pass-emby/releases/latest).
2. *(Recommended)* Check the download. Compare the SHA-256 of `SeasonalPass.dll` with the value in the `.sha256` file, or
   verify where it was built:

   ```
   gh attestation verify SeasonalPass.dll --repo feerlessleadr/seasonal-pass-emby
   ```

3. Copy `SeasonalPass.dll` into your Emby Server `plugins` folder and **restart Emby Server**. You can also install it with
   the GitHub Repo Plugin Install plugin.
4. Open the Emby dashboard. **Seasonal Pass** is in the dashboard menu.

**Keep only one copy of the DLL.** Two copies stop the plugin loading.

**Upgrading:** replace the DLL and restart. Settings, tags and the review queue carry over. Run a scan afterwards so new
rules apply to titles already in the queue, and refresh the browser if the dashboard still shows the old page.

## First run

[docs/FIRST-RUN.md](docs/FIRST-RUN.md) walks through it step by step. In short:

1. Open the settings page and leave **Dry run** on.
2. On **Libraries and filters**, choose the movie and TV libraries to scan (none checked means all of them).
3. Choose **Save and scan now** and read **Last scan details**. Each line is a tag the plugin *would* add, with its score and
   reasons.
4. Look through the **Review** tab for titles you want to approve or reject.
5. When the samples look right, turn Dry run off, save, and scan again.
6. On **People**, switch on each person who should get rows.

> **About `.nfo` files.** If a library is set to save metadata next to the media files (the NFO saver), adding a tag makes
> Emby write or update a `.nfo` file for that title. The settings page marks such libraries. Leave them unchecked, or turn
> that Emby option off for the library, if you do not want that.

## The settings page

A banner at the top shows whether **Dry run** is on. Four tiles show what is in season now, how many titles are tagged,
how many are waiting for review, and when the last scan ran. A sticky bar at the bottom has **Save** and
**Save and scan now**.

### Holidays

One card per holiday with an on/off switch, its dates, how many titles are tagged, and the **home screen layout**:
*Two rows* (Movies and Episodes each get their own row) or *One row* (movies and episodes mixed).

Below the cards, **Where the rows go** sets the position of the seasonal rows on each person's home screen: *At the end* (Emby's default), *Near the top, right after My Media*, or *After the first N rows* (never above My Media). The plugin keeps them there, so a row dragged elsewhere in an app is moved back at the next check (about every 15 minutes). Saving the settings applies the change at once, and a scan also updates the rows when it finishes. The **Check the rows now** button shows what the last check did for each person. Not applied in a dry run.

The **What is in the rows** card sets the order of the titles inside the seasonal rows (Random by default, so a long list does not always show the same first titles; or name, recently added, newest or oldest by release or air date, rating, runtime, by show and episode, unwatched first, or watched first) and whether watched titles show: all, only unwatched, or only watched. On the People tab each person can have their own order and watched choice ("Same as everyone" is the default). A change replaces the rows at the next check. Emby has no way to cap how many titles a row holds, so there is no size limit setting.

Default dates:

| Holiday | Row is shown |
| --- | --- |
| Christmas | December 1 to December 31 |
| Halloween | October 1 to October 31 |
| Thanksgiving | 14 days before to 3 days after the fourth Thursday of November |

The dates are shown on the page. They are stored in the plugin's settings file and the page does not yet have controls to
change them.

### People

Switch on each person who should get seasonal rows, then choose:

- **What they see:** *Everything*, or *Family friendly only* (only titles at or under the family rating limit).
- **Libraries in their rows:** the libraries that are both being scanned and openable by that person. Uncheck one to leave
  it out of that person's rows. The titles stay tagged and everyone else still sees them.

Each person's rows only ever contain titles their own Emby account can open.

### Libraries and filters

- **Where to look:** which libraries are scanned. Collections and playlists are not offered.
- **Family friendly:** the highest rating that counts (for example PG), whether unrated titles count, and whether
  Horror-genre titles are kept out.
- **TMDb keywords (optional):** extra evidence for movies. See [TMDb](#tmdb-keywords-optional).
- **Advanced:** the tag prefix (default `holiday-`).

### Review

Titles the plugin is not sure about. Open **Waiting for review**, **Approved** or **Rejected**, and filter by holiday.

- **Per row:** a tick approves, a cross rejects. The row leaves the list and an **Undo** bar appears for a few seconds.
- **Several at once:** tick rows (or a whole page, or all of them) and use the bar pinned to the top of the list. It also has
  **pick the ones that are at least N% sure**.
- **Series groups:** episodes of one series and holiday are grouped, with **Approve all** and **Reject all** for the
  group.
- **Details:** each row opens to show the episode picture, season and episode, air date and the full overview with the
  triggering words marked, plus an **Open in Emby** link. **Expand all details** opens every row.
- **Holiday tags on this title:** the details list every enabled holiday for the title, with its state (sure match and tagged, waiting, approved, rejected, no match, or a tag added by hand that is left alone) and a button for each: **Don't tag**, **Tag it**, **Put back in review**. A title that is a sure match for two holidays shows both, and each can be rejected on its own.
- **Move to another holiday:** for a title listed under the wrong holiday, **Move** takes it off that holiday and puts it under another (only holidays that are turned on). It is in the details panel for one title and in the top bar for the selection. Moving also re-scans the title so the tags change at once.
- **Auto-tagged:** the fourth list shows titles the plugin tagged on its own, so you can spot-check them. The cross takes the tag off at once; the tick keeps it for good (it moves to Approved). Details, the holiday block and Move work as in the other lists. A dry run tags nothing, so the list is empty until the dry run is off.
- **Type filter:** show Movies and TV together, movies only, or TV episodes only.
- **Hide evidence / Show evidence:** the "Why" line (reasons and confidence) is on by default and can be hidden.
- **Put back in review:** in the Approved and Rejected lists, clears a decision and looks at the title again straight
  away. A title the rules now settle (a clear match, or no longer a match) does not return to the waiting list.
- **Re-scan selected / Re-scan this title:** looks at chosen titles again with the current rules, without a full scan.
- The list keeps its order while you work: a title or series stays where it was until it is finished.

An approve or reject is recorded at once; the tag itself changes on the next scan, or immediately if you use re-scan.

## How titles are chosen

Each item is scored separately for each holiday. The scan adds up several kinds of evidence. Evidence combines so that
several weak hints can reach *maybe* but only strong evidence reaches *sure*.

| Evidence | Strong term | Related term | Weak hint |
| --- | --- | --- | --- |
| Title | 1.0 | 0.6 | |
| Series name (episodes) | 0.5 | 0.25 | |
| Overview | 0.7 | 0.35 | 0.1 |

- Matching is by **whole words**, case-insensitive, with a few guards (for example "Santa Barbara" is not Christmas).
- **Genre:** a Horror movie counts for Halloween by itself; Thriller only nudges.
- **Air date:** an *episode* that first aired inside the holiday's dates, in the year it aired, gets a small extra boost,
  but only when it already has some other evidence. An air date alone never creates a match.
- **TMDb keywords** (movies only, optional): an exact keyword such as `christmas` adds strong evidence.
- **Decision:** a score of **0.70 or more** is *sure* (tagged); **0.35 to 0.70** is *maybe* (review queue); below that is
  ignored. These cut-offs are built in.
- **Best fit:** if an item is a *sure* match for one holiday, a mere *maybe* for another holiday is dropped, so an episode
  titled "Halloween" is not also queued for Christmas because of a stray word in its overview. Sure matches for several
  holidays all stay.
- The review queue shows the **word that matched**, for example `overview: related term ("ghost")`, so you can see why a
  title was suggested.

Words such as "ghost" or "haunted" can make ordinary episodes look like Halloween candidates. That is what the review
queue and its details panel are for.

### TMDb keywords (optional)

**Getting a token (free):** sign in to or create an account at themoviedb.org, open Settings, then API (https://www.themoviedb.org/settings/api), request an API key if you have none (accept the terms, fill in the short form), and copy the **API Read Access Token** (the long one starting with `eyJ`, not the short API Key). The same steps are on the page, under the TMDb card.

Off by default. If you turn it on and paste a TMDb read access token, the scan asks TMDb for each movie's keywords. Results
are cached for 30 days. TMDb has no keywords for episodes, so episodes never use it. The token is stored only in the
plugin's settings on your server and is never sent back to the page; leaving the field blank keeps the saved token, and a
checkbox removes it.

## Tags the plugin writes

- `holiday-christmas`, `holiday-halloween`, `holiday-thanksgiving` (the prefix is configurable).
- `holiday-christmas-family` and so on, on titles that also meet the family friendly rule.

Tags are permanent and stay year-round; only the *rows* are seasonal. The plugin keeps its own record of every tag it
added and **only ever removes tags it added**. Tags you add by hand are never touched. If you reject a title, the plugin
takes its own tag off and never suggests it again.

## Home screen rows

For each person you switch on, the plugin adds Emby home sections whose filter is the holiday tag. In *Two rows* layout
that is, for example, "Christmas Movies" and "Christmas Episodes"; in *One row* layout it is "Christmas". A row is only
added when the tag exists on at least one title, so you never get an empty row. Changing a person's family setting or
library choices replaces their rows.

Rows are removed again when the holiday's dates end. Only rows the plugin created are ever removed.

## Scheduled tasks

Both appear under **Seasonal Pass** in the dashboard's Scheduled Tasks and can be run by hand.

| Task | Default schedule |
| --- | --- |
| Find holiday movies and episodes | Daily at 3:00 |
| Switch seasonal home rows | Every 15 minutes |

## Privacy and security

- The plugin makes **no network requests** except to the TMDb API, and only if you turn TMDb on.
- The TMDb token is kept only in the plugin settings file on your server. It is never shown on the page, logged, or put in
  a URL.
- The plugin's API routes are admin-only.
- Releases are built by a GitHub Actions workflow from a tag, with a SHA-256 file and a build attestation you can verify.
- Dependabot, secret scanning with push protection, and CodeQL are enabled on the repository.

## Undoing it

- Switch off every person under **People** and their rows disappear within 15 minutes.
- To remove the tags the plugin added, turn a holiday off or limit the scan to a library that has none. The next scan
  removes only tags the plugin added.
- Remove `SeasonalPass.dll` and restart Emby to remove the plugin. Its data files are `SeasonalPass.tags.json`,
  `SeasonalPass.review.json`, `SeasonalPass.journal.json` and the TMDb cache in the server's data folder, and
  `SeasonalPass.xml` in the plugin configurations folder.

## Not verified yet

Be aware of these before relying on it:

- It has not been run against a **large real library**, nor has the 15-minute row switch been watched firing on its own
  over several days.
- Home rows were checked in the **Emby web client**, and in Android phone and Android TV emulators. **Roku and iOS** apps
  have not been checked.
- The settings page has been checked on desktop widths; **phone and TV browser widths** have not been checked.
- **TMDb** with a real token, and whether TMDb's keyword names match the strict ones used (`christmas`, `halloween`,
  `thanksgiving`), have not been checked.
- Holiday **dates cannot yet be edited** on the settings page, and only the three holidays above have word lists.
- Tag changes from **Tag it**, **Don't tag**, **Move** and **Put back in review** outside a dry run were watched on a throw-away test library (one title); a large real library has not been tried.

## Build from source

You need the .NET 8 SDK and the `system` folder of an Emby Server 4.10.x install (the plugin builds against the server's
own DLLs, which are not in this repository).

```
dotnet build SeasonalPass -c Release -p:EmbySystemDir=<path to the Emby "system" folder>
dotnet test SeasonalPass.Tests
```

The tests cover the logic that does not need Emby (classifier, windows, planners, stores, TMDb client). The settings page
has its own headless check, `tools/Test-PageRender.ps1` (Windows PowerShell and Chrome or Edge), which renders the page
against a mock Emby API and runs over a hundred checks; run it after any change to the page, and bump the version when the
page changes, because Emby caches plugin pages by version.

## Project layout

```
SeasonalPass/            the plugin
  Core/                  classifier, holiday windows, planners, stores (no Emby dependency)
  Services/              scan, row switcher, API routes, scheduled tasks (Emby-facing)
  Configuration/         the settings page (SeasonalPass.html and SeasonalPass.js, embedded in the DLL)
SeasonalPass.Tests/      unit tests
tools/                   the page render check
docs/                    first-run guide and release notes
DECISIONS.md             why things are the way they are
STATUS.md                where the project stands
```

API routes (admin only): `GET /SeasonalPass/Status`, `POST /SeasonalPass/Scan`, `GET /SeasonalPass/Review`,
`GET /SeasonalPass/Review/Holidays`, `POST /SeasonalPass/Review/Decide`, `POST /SeasonalPass/Review/Rescan`.

## Releases

Tagging `v<version>.0` (for example `v0.5.4.0`) runs the release workflow, which runs the tests, builds the plugin against
the pinned Emby Server release, writes a SHA-256 file, attests the build, and publishes the release. Release notes live in
[docs/releases](docs/releases).

## Reporting problems

Please open an [issue](https://github.com/feerlessleadr/seasonal-pass-emby/issues). Include your Emby Server version, what
you expected and what happened; the **Last scan details** text and the plugin's lines in the Emby log help a lot. For
security problems use the repository's private vulnerability reporting (Security tab) instead of a public issue. Never
paste a TMDb token or any other secret.

## License

[MIT](LICENSE). Copyright (c) 2026 feerlessleadr.
