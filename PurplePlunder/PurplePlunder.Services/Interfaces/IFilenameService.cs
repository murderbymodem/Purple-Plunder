using System;
using PurplePlunder.Core.Models;

namespace PurplePlunder.Services.Interfaces
{
    public interface IFilenameService
    {
        string SubstituteWildcards(string filename, Vod video, VodQuality quality, TimeSpan? cropStart = null, TimeSpan? cropEnd = null);

        string SubstituteInvalidChars(string filename, string replaceStr);

        string EnsureExtension(string filename, bool disableConversion);

        /// <summary>
        /// Jellyfin TV show layout: "&lt;download folder&gt;\&lt;channel&gt;\Season &lt;year&gt;"
        /// </summary>
        string GetJellyfinFolder(string downloadFolder, Vod video);

        /// <summary>
        /// Jellyfin episode name without extension, season = year and episode = month + day, e.g.
        /// "s2026.e1202 - Emiru - [December 2nd 2026] Stream title"
        /// </summary>
        string GetJellyfinFilename(Vod video);
    }
}