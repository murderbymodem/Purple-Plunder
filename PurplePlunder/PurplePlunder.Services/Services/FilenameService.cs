using System;
using System.Globalization;
using System.IO;
using PurplePlunder.Core.Models;
using PurplePlunder.Services.Interfaces;
using PurplePlunder.Shared.Extensions;

namespace PurplePlunder.Services.Services
{
    internal class FilenameService : IFilenameService
    {
        #region Fields

        private static readonly char[] AdditionalInvalidChars = { '"', '<', '>', '|', '*', '?', ':' };

        #endregion Fields

        #region Methods

        public string SubstituteWildcards(string filename, Vod video, VodQuality quality, TimeSpan? cropStart = null, TimeSpan? cropEnd = null)
        {
            if (video == null)
            {
                throw new ArgumentNullException(nameof(video));
            }

            if (string.IsNullOrWhiteSpace(filename))
            {
                return filename;
            }

            string result = filename;

            DateTime recorded = video.RecordedDate;

            TimeSpan selectedCropStart = cropStart ?? TimeSpan.Zero;
            TimeSpan selectedCropEnd = cropEnd ?? video.Length;

            result = result.Replace(FilenameWildcards.ID, video.Id);
            result = result.Replace(FilenameWildcards.CHANNEL, video.Channel);
            result = result.Replace(FilenameWildcards.TITLE, video.Title);
            result = result.Replace(FilenameWildcards.RES, quality.Resolution);
            result = result.Replace(FilenameWildcards.YEAR, recorded.ToString("yyyy", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.MONTH, recorded.ToString("MM", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.DAY, recorded.ToString("dd", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.HOUR24, recorded.ToString("HH", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.HOUR, recorded.ToString("hh", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.MINUTES, recorded.ToString("mm", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.SECONDS, recorded.ToString("ss", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.AMPM, recorded.ToString("tt", CultureInfo.InvariantCulture));
            result = result.Replace(FilenameWildcards.START, selectedCropStart.ToShortDaylessString());
            result = result.Replace(FilenameWildcards.END, selectedCropEnd.ToShortDaylessString());

            result = SubstituteInvalidChars(result, "_");

            return result;
        }

        public string SubstituteInvalidChars(string filename, string replaceStr)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                return filename;
            }

            if (string.IsNullOrEmpty(replaceStr))
            {
                throw new ArgumentNullException(nameof(replaceStr));
            }

            foreach (char c in Path.GetInvalidFileNameChars())
            {
                filename = filename.Replace(c.ToString(), replaceStr);
            }

            foreach (char c in AdditionalInvalidChars)
            {
                filename = filename.Replace(c.ToString(), replaceStr);
            }

            return filename;
        }

        public string GetChannelFolder(string downloadFolder, Vod video)
        {
            if (video == null)
            {
                throw new ArgumentNullException(nameof(video));
            }

            string channel = SubstituteInvalidChars(CollapseWhitespace(video.Channel), "_").TrimEnd('.', ' ');

            return string.IsNullOrEmpty(channel) ? downloadFolder : Path.Combine(downloadFolder, channel);
        }

        public string GetJellyfinFolder(string downloadFolder, Vod video)
        {
            return Path.Combine(GetChannelFolder(downloadFolder, video),
                "Season " + video.RecordedDate.ToString("yyyy", CultureInfo.InvariantCulture));
        }

        public string GetJellyfinFilename(Vod video)
        {
            if (video == null)
            {
                throw new ArgumentNullException(nameof(video));
            }

            DateTime date = video.RecordedDate;

            // The "s<season>.e<episode>" prefix keeps Jellyfin from reading season and episode numbers out of
            // dates in the title (e.g. "December 2nd 2026" would otherwise become season 20, episode 26)
            string name = "s" + date.ToString("yyyy", CultureInfo.InvariantCulture) +
                          ".e" + date.ToString("MMdd", CultureInfo.InvariantCulture) +
                          " - " + CollapseWhitespace(video.Channel) +
                          " - [" + date.ToString("MMMM", CultureInfo.InvariantCulture) + " " +
                          date.Day.ToString(CultureInfo.InvariantCulture) + GetOrdinalSuffix(date.Day) + " " +
                          date.ToString("yyyy", CultureInfo.InvariantCulture) + "]";

            string title = CollapseWhitespace(video.Title);

            if (!string.IsNullOrEmpty(title))
            {
                name += " " + title;
            }

            return SubstituteInvalidChars(name, "_").TrimEnd('.', ' ');
        }

        private static string GetOrdinalSuffix(int day)
        {
            if (day % 100 >= 11 && day % 100 <= 13)
            {
                return "th";
            }

            return (day % 10) switch
            {
                1 => "st",
                2 => "nd",
                3 => "rd",
                _ => "th"
            };
        }

        private static string CollapseWhitespace(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : string.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        public string EnsureExtension(string filename, bool disableConversion)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                return filename;
            }

            if (disableConversion && !filename.EndsWith(".ts"))
            {
                return filename + ".ts";
            }
            else if (disableConversion && (filename.EndsWith(".mp4") || filename.EndsWith(".mkv")))
            {
                return Path.ChangeExtension(filename, ".ts");
            }
            else if (!disableConversion && (!filename.EndsWith(".mp4") && !filename.EndsWith(".mkv")))
            {
                return filename + ".mp4";
            }
            else if (!disableConversion && filename.EndsWith(".ts"))
            {
                return Path.ChangeExtension(filename, ".mp4");
            }

            return filename;
        }

        #endregion Methods
    }
}