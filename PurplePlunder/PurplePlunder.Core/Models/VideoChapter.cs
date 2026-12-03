namespace PurplePlunder.Core.Models
{
    /// <summary>
    /// A chapter of a VOD, e.g. a category change ("Just Chatting" -> "Elden Ring"), with times in VOD time
    /// </summary>
    public class VideoChapter
    {
        public VideoChapter(long startMilliseconds, long durationMilliseconds, string title)
        {
            StartMilliseconds = startMilliseconds;
            DurationMilliseconds = durationMilliseconds;
            Title = title;
        }

        public long StartMilliseconds { get; }

        /// <summary>
        /// 0 if Twitch does not know the length yet (e.g. the last chapter of a stream that is still live)
        /// </summary>
        public long DurationMilliseconds { get; }

        public string Title { get; }
    }
}
