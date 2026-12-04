using System.Collections.Generic;

namespace PurplePlunder.Core.Models
{
    /// <summary>
    /// Extra information about a VOD that is used for chapters and media server metadata
    /// </summary>
    public class VideoDetails
    {
        public VideoDetails(List<VideoChapter> chapters, bool fromChapterMarkers, string category, string thumbnailUrl,
            string channelImageUrl)
        {
            Chapters = chapters ?? new List<VideoChapter>();
            FromChapterMarkers = fromChapterMarkers;
            Category = category;
            ThumbnailUrl = thumbnailUrl;
            ChannelImageUrl = channelImageUrl;
        }

        /// <summary>
        /// One chapter per category. A stream that stayed in one category gets a single chapter.
        /// </summary>
        public List<VideoChapter> Chapters { get; }

        /// <summary>
        /// True if the chapters are Twitch's chapter markers, false if they are the single-category fallback
        /// (Twitch had no markers, which also happens for a short time after a stream has ended)
        /// </summary>
        public bool FromChapterMarkers { get; }

        /// <summary>
        /// Uses the chapter markers retrieved during a recording if these details have none
        /// </summary>
        public VideoDetails WithChaptersFrom(VideoDetails recorded)
        {
            if (FromChapterMarkers || recorded == null || !recorded.FromChapterMarkers)
            {
                return this;
            }

            return new VideoDetails(recorded.Chapters, true, Category ?? recorded.Category,
                ThumbnailUrl ?? recorded.ThumbnailUrl, ChannelImageUrl ?? recorded.ChannelImageUrl);
        }

        /// <summary>
        /// The category the stream started with
        /// </summary>
        public string Category { get; }

        /// <summary>
        /// 1280x720 thumbnail, null while Twitch has none yet (e.g. while the stream is live)
        /// </summary>
        public string ThumbnailUrl { get; }

        public string ChannelImageUrl { get; }
    }
}
