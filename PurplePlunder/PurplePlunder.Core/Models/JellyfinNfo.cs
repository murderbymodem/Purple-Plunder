using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace PurplePlunder.Core.Models
{
    /// <summary>
    /// Kodi/Jellyfin .nfo files. A channel is a TV show, a year is a season and a stream is an episode whose
    /// number is month + day (e.g. 1202 for December 2nd), matching the file names.
    /// </summary>
    public static class JellyfinNfo
    {
        public static string CreateEpisode(Vod video, VideoDetails details, double lengthSeconds)
        {
            if (video == null)
            {
                throw new ArgumentNullException(nameof(video));
            }

            DateTime date = video.RecordedDate;
            string aired = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            List<string> categories = (details?.Chapters ?? new List<VideoChapter>())
                .Select(c => c.Title?.Trim())
                .Where(t => !string.IsNullOrEmpty(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<string> plot = new List<string> { video.Title };

            if (categories.Count > 0)
            {
                plot.Add("Categories: " + string.Join(", ", categories));
            }

            if (video.Url != null)
            {
                plot.Add(video.Url.ToString());
            }

            XElement episode = new XElement("episodedetails",
                new XElement("title", video.Title),
                new XElement("showtitle", video.Channel),
                new XElement("season", date.ToString("yyyy", CultureInfo.InvariantCulture)),
                new XElement("episode", date.ToString("MMdd", CultureInfo.InvariantCulture).TrimStart('0')),
                new XElement("aired", aired),
                new XElement("premiered", aired),
                new XElement("dateadded", date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                new XElement("plot", string.Join("\n\n", plot)),
                new XElement("studio", "Twitch"),
                new XElement("uniqueid", new XAttribute("type", "twitch"), new XAttribute("default", "true"),
                    video.Id));

            if (lengthSeconds > 0)
            {
                episode.Add(new XElement("runtime",
                    Math.Max(1, (int)Math.Round(lengthSeconds / 60)).ToString(CultureInfo.InvariantCulture)));
            }

            foreach (string category in categories)
            {
                episode.Add(new XElement("genre", category));
            }

            return ToString(episode);
        }

        public static string CreateShow(Vod video)
        {
            if (video == null)
            {
                throw new ArgumentNullException(nameof(video));
            }

            XElement show = new XElement("tvshow",
                new XElement("title", video.Channel),
                new XElement("plot", "Twitch broadcasts of " + video.Channel),
                new XElement("studio", "Twitch"),
                new XElement("genre", "Twitch"));

            return ToString(show);
        }

        private static string ToString(XElement root)
        {
            return new XDeclaration("1.0", "utf-8", "yes") + Environment.NewLine + root;
        }
    }
}
