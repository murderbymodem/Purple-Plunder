using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PurplePlunder.Core.Models
{
    /// <summary>
    /// Builds an FFmpeg metadata file (FFMETADATA1) with the video info and chapters of a download.
    /// </summary>
    public static class VideoMetadataFile
    {
        /// <summary>
        /// Chapters shorter than this after cropping are left out
        /// </summary>
        private const long MIN_CHAPTER_MILLISECONDS = 1000;

        /// <summary>
        /// Moves the chapters from VOD time into the time of the downloaded file and cuts them to its length.
        /// </summary>
        /// <param name="chapters">Chapters in VOD time</param>
        /// <param name="offsetMilliseconds">VOD time at which the downloaded file starts (crop start)</param>
        /// <param name="lengthMilliseconds">Length of the downloaded file</param>
        public static List<(long Start, long End, string Title)> FitChapters(IEnumerable<VideoChapter> chapters,
            long offsetMilliseconds, long lengthMilliseconds)
        {
            List<(long Start, long End, string Title)> result = new List<(long Start, long End, string Title)>();

            if (chapters == null || lengthMilliseconds <= 0)
            {
                return result;
            }

            List<VideoChapter> sorted = chapters.Where(c => c != null && c.StartMilliseconds >= 0)
                .OrderBy(c => c.StartMilliseconds).ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                VideoChapter chapter = sorted[i];

                // Twitch reports a length of 0 for a chapter that is still running; it then lasts until the next
                // chapter or the end of the video. Chapters never overlap the next one.
                long end = long.MaxValue;

                if (chapter.DurationMilliseconds > 0)
                {
                    end = chapter.StartMilliseconds + chapter.DurationMilliseconds;
                }

                if (i + 1 < sorted.Count)
                {
                    end = Math.Min(end, sorted[i + 1].StartMilliseconds);
                }

                long start = Math.Max(chapter.StartMilliseconds - offsetMilliseconds, 0);
                end = end == long.MaxValue ? lengthMilliseconds : Math.Min(end - offsetMilliseconds, lengthMilliseconds);

                if (end - start < MIN_CHAPTER_MILLISECONDS)
                {
                    continue;
                }

                string title = string.IsNullOrWhiteSpace(chapter.Title)
                    ? "Chapter " + (result.Count + 1).ToString(CultureInfo.InvariantCulture)
                    : chapter.Title.Trim();

                result.Add((start, end, title));
            }

            return result;
        }

        /// <summary>
        /// Creates the content of the metadata file. Returns null if there is nothing to write.
        /// </summary>
        public static string Create(IDictionary<string, string> tags,
            IEnumerable<(long Start, long End, string Title)> chapters)
        {
            StringBuilder sb = new StringBuilder();
            bool hasContent = false;

            sb.Append(";FFMETADATA1\n");

            if (tags != null)
            {
                foreach (KeyValuePair<string, string> tag in tags)
                {
                    if (!string.IsNullOrWhiteSpace(tag.Value))
                    {
                        sb.Append(Escape(tag.Key)).Append('=').Append(Escape(tag.Value)).Append('\n');
                        hasContent = true;
                    }
                }
            }

            if (chapters != null)
            {
                foreach ((long start, long end, string title) in chapters)
                {
                    sb.Append("[CHAPTER]\n");
                    sb.Append("TIMEBASE=1/1000\n");
                    sb.Append("START=").Append(start.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("END=").Append(end.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("title=").Append(Escape(title)).Append('\n');
                    hasContent = true;
                }
            }

            return hasContent ? sb.ToString() : null;
        }

        /// <summary>
        /// Escapes the characters that have a meaning in FFmpeg metadata files ('=', ';', '#', '\' and line
        /// breaks) with a backslash.
        /// </summary>
        public static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(value.Length);

            foreach (char c in value)
            {
                switch (c)
                {
                    case '=':
                    case ';':
                    case '#':
                    case '\\':
                    case '\n':
                        sb.Append('\\').Append(c);
                        break;
                    case '\r':
                        break;
                    default:
                        sb.Append(c);
                        break;
                }
            }

            return sb.ToString();
        }
    }
}
