namespace PurplePlunder.Services.Interfaces
{
    /// <summary>
    /// Starts Purple Plunder when the user signs in (Windows startup apps, XDG autostart on Linux)
    /// </summary>
    public interface IAutostartService
    {
        bool IsSupported { get; }

        /// <summary>
        /// Creates, updates or removes the autostart entry
        /// </summary>
        void Apply(bool enabled, bool minimized);
    }
}
