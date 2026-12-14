# First run on a real server

Do these steps in order. Nothing changes your library until step 5.

1. **Build or download the plugin.** Build with
   `dotnet build SeasonalPass -c Release -p:EmbySystemDir=<the "system" folder of your Emby Server install>`.
   The Emby Server must be 4.10.0.4 or newer. Copy `SeasonalPass.dll` into Emby's `plugins` folder and restart Emby.
   If you ever have two copies of the plugin, remove one; two copies stop it from loading.
2. **Open the settings page** (Dashboard, then Seasonal Pass in the menu). Dry run is on by default. Leave it on.
3. **Choose the libraries to scan.** Check only the movie and TV libraries that should have holiday rows. A library marked
   "saves .nfo files" will get a `.nfo` file written or updated next to the media for every title that is tagged (this is
   how Emby treats any tag change). If your media folders are read-only, or you do not want `.nfo` files, either leave
   that library unchecked or turn off "Save metadata in media folders" for it first.
4. **Run a dry run.** Choose "Save and scan now". Read the sample list under "Last scan": each line is a tag the plugin
   would add, with its score and the reasons. Look for titles that should not be there (false positives) and for obvious
   holiday titles that are missing. Then open the Review tab: those are the unsure ones. Tick or cross a row to decide it, open Details to read the overview and see the air date and picture, and use Put back in review if you change your mind.
5. **Only when the samples look right,** turn Dry run off, save, and scan again. Tags are written (and `.nfo` files, if the
   library saves them). The plugin only ever removes tags it added itself.
6. **Pick users.** Check each user who should get rows. Use "Family friendly only" for shared screens and children, and
   "Everything" for yourself. Under "Libraries in their rows", uncheck a library to leave it out of one person's rows. Emby already hides titles a
   user's account cannot access, and the plugin adds no row that would be empty for that user.
7. **Wait for the season.** A scheduled task ("Switch seasonal home rows") runs every 15 minutes and adds or removes the
   rows. Another ("Find holiday movies and episodes") scans the library daily at 3:00.

## Undoing it
- Uncheck all users and the rows disappear within 15 minutes.
- To remove the tags the plugin added, limit the scan to a library that holds none of them (or turn a holiday off): the
  next scan removes only tags the plugin added. Tags you added by hand are never touched.
- Delete the plugin DLL and restart Emby to remove the plugin itself. Its data files are `SeasonalPass.tags.json`,
  `SeasonalPass.review.json` and `SeasonalPass.journal.json` in the server's data folder, and `SeasonalPass.xml` in the
  plugin configurations folder.
