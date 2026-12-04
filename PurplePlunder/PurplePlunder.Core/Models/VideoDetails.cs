using System.Collections.Generic;

namespace PurplePlunder.Core.Models
{
    /// <summary>
    /// Extra information about a VOD that is used for chapters and media server metadata
    /// </summary>
    public class VideoDetails
    {
        public VideoDetails(List<VideoChapter> chapters, string category, string thumbnailUrl, string channelImageUrl)
        {
            Chapters = chapters ?? new List<VideoChapter>();
            Category = category;
            ThumbnailUrl = thumbnailUrl;
            ChannelImageUrl = channelImageUrl;
        }

        /// <summary>
        /// One chapter per category. A stream that stayed in one category gets a single chapter.
        /// </summary>
        public List<VideoChapter> Chapters { get; }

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
