# First run on a real server

Do these steps in order. Nothing changes your library or any home screen until step 6. The settings page shows the same checklist at the top ("What to do, in order").

1. **Build or download the plugin.** Build with
   `dotnet build SeasonalPass -c Release -p:EmbySystemDir=<the "system" folder of your Emby Server install>`.
   The Emby Server must be 4.10.0.4 or newer. Copy `SeasonalPass.dll` into Emby's `plugins` folder and restart Emby.
   If you ever have two copies of the plugin, remove one; two copies stop it from loading.
2. **Open the settings page** (Dashboard, then Seasonal Pass in the menu). Dry run is on by default. Leave it on.
3. **Choose who gets rows** (People tab). Nobody gets a seasonal row until you tick them. Use "Family friendly only" for
   shared screens and children, and "Everything" for yourself. Under "Libraries in their rows", uncheck a library to leave it
   out of one person's rows. Emby already hides titles a user's account cannot access, and the plugin adds no row that would
   be empty for that user.
4. **Optional: choose the libraries to scan** (Libraries and filters tab). Check only the movie and TV libraries that should
   have holiday rows. A library marked "saves .nfo files" will get a `.nfo` file written or updated next to the media for
   every title that is tagged (this is how Emby treats any tag change). If your media folders are read-only, or you do not
   want `.nfo` files, either leave that library unchecked or turn off "Save metadata in media folders" for it first.
5. **Run a dry run.** Choose "Save and scan now". Read the sample list under "Last scan details": each line is a tag the
   plugin would add, with its score and the reasons. Look for titles that should not be there (false positives) and for
   obvious holiday titles that are missing. Then open the Review tab: those are the unsure ones. Tick or cross a row to
   decide it, open Details to read the overview and see the air date and picture, and use Put back in review if you change
   your mind.
6. **Only when the samples look right, go live.** Turn Dry run off, then choose "Save and scan now". Turning the switch off
   writes nothing by itself: the tags are written by the scan that follows. Your Review decisions also apply at a scan.
7. **Wait for the season.** A scheduled task ("Switch seasonal home rows") runs every 15 minutes and adds or removes the
   rows. Another ("Find holiday movies and episodes") scans the library daily at 3:00 and keeps the tags up to date.

## What Dry run does and does not do

| | Dry run on | Dry run off (live) |
|---|---|---|
| Scan | Looks at titles and reports | Looks at titles and applies the result |
| Holiday tags on titles | Not written; listed as "would add" | Written (and `.nfo` files if the library saves them) |
| Review queue | Filled, so you can decide early | Filled; decisions apply at the next scan |
| Home screen rows | Never added, removed or moved | Switched on and off by the calendar |

A row appears only for a ticked person, when a holiday is in season, and when at least one tagged title is something that
person can open. "Check the rows now" (Holidays tab) says, per person, what it did and why.

## Undoing it
- Uncheck all users and the rows disappear within 15 minutes. The person's normal home screen rows stay.
- To remove the tags the plugin added, limit the scan to a library that holds none of them (or turn a holiday off): the
  next scan removes only tags the plugin added. Tags you added by hand are never touched.
- Delete the plugin DLL and restart Emby to remove the plugin itself. Its data files are `SeasonalPass.tags.json`,
  `SeasonalPass.review.json` and `SeasonalPass.journal.json` in the server's data folder, and `SeasonalPass.xml` in the
  plugin configurations folder.
