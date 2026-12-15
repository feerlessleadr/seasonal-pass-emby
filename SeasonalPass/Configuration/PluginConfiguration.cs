using System.Collections.Generic;
using MediaBrowser.Model.Plugins;
using SeasonalPass.Core;

namespace SeasonalPass.Configuration
{
    /// <summary>What a user's seasonal rows may contain.</summary>
    public enum ContentLevel
    {
        /// <summary>Every tagged holiday title the user can see.</summary>
        Everything = 0,

        /// <summary>Only titles at or under the family rating limit (the "-family" tag).</summary>
        FamilyOnly = 1,
    }

    /// <summary>Per-user settings: who gets rows, how strict, and which libraries to leave out of their rows.</summary>
    public class UserSetting
    {
        /// <summary>Emby user id, 32 hex characters without dashes.</summary>
        public string UserId { get; set; } = string.Empty;

        public ContentLevel Content { get; set; } = ContentLevel.FamilyOnly;

        /// <summary>Library ids hidden from this user's seasonal rows (on top of what Emby already hides from them).</summary>
        public string[] HiddenLibraryIds { get; set; } = System.Array.Empty<string>();

        /// <summary>This person's own order for the titles in their rows. Empty means the same as everyone (the plugin-wide order).</summary>
        public RowSort? RowSortOrder { get; set; }

        /// <summary>This person's own watched filter. Empty means the same as everyone.</summary>
        public PlayedFilter? RowPlayed { get; set; }
    }

    /// <summary>Plugin settings, stored by Emby in SeasonalPass.xml. Never put secrets in the repo.</summary>
    public class PluginConfiguration : BasePluginConfiguration
    {
        /// <summary>When true (the default) the plugin only logs what it would change.</summary>
        public bool DryRun { get; set; } = true;

        /// <summary>Prefix of the tags Seasonal Pass reads, e.g. "holiday-" gives "holiday-christmas".</summary>
        public string TagPrefix { get; set; } = "holiday-";

        /// <summary>Libraries to scan for holiday titles (Emby library ids). Empty means every library.</summary>
        public string[] IncludedLibraryIds { get; set; } = System.Array.Empty<string>();

        /// <summary>Highest rating that still counts as family friendly, as Emby spells it (for example PG or TV-PG).</summary>
        public string FamilyMaxRating { get; set; } = "PG";

        /// <summary>Whether titles with no rating count as family friendly. Off by default (safer).</summary>
        public bool UnratedIsFamily { get; set; }

        /// <summary>Keep Horror-genre titles out of the family tag even when their rating is low enough.</summary>
        public bool ExcludeHorrorFromFamily { get; set; } = true;

        /// <summary>Where the seasonal rows go among the person's other home-screen rows.</summary>
        public RowPlace RowPlacement { get; set; } = RowPlace.End;

        /// <summary>With RowPlacement After: how many other rows come first.</summary>
        public int RowsBefore { get; set; } = 3;

        /// <summary>How the titles inside each seasonal row are ordered.</summary>
        public RowSort RowSortOrder { get; set; } = RowSort.Random;

        /// <summary>Whether the rows show watched titles, only unwatched, or only watched.</summary>
        public PlayedFilter RowPlayed { get; set; } = PlayedFilter.All;

        /// <summary>Use TMDb keywords as extra evidence for movies. Off until you turn it on and add a token.</summary>
        public bool UseTmdb { get; set; }

        /// <summary>TMDb API read access token. Stored only in this server settings file, never in the repo, never logged.</summary>
        public string TmdbToken { get; set; } = string.Empty;

        /// <summary>Users who get seasonal rows. Empty means nobody.</summary>
        public List<UserSetting> Users { get; set; } = new();

        private List<Holiday> _holidays = Holiday.Defaults();

        /// <summary>
        /// The holidays. The list starts with the defaults, and Emby's XML loader then adds the saved ones to it,
        /// so it is cleaned of repeats every time it is read (this also repairs a settings file that was saved doubled).
        /// </summary>
        public List<Holiday> Holidays
        {
            get { Holiday.RemoveDuplicates(_holidays); return _holidays; }
            set { _holidays = value ?? Holiday.Defaults(); }
        }
    }
}
