using System;
using System.IO;
using System.Text;
using Microsoft.Win32;
using PurplePlunder.Services.Interfaces;

namespace PurplePlunder.Services.Services
{
    internal class AutostartService : IAutostartService
    {
        public const string MinimizedArgument = "--minimized";

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "Purple Plunder";
        private const string DesktopFileName = "purple-plunder.desktop";

        public bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

        public void Apply(bool enabled, bool minimized)
        {
            string executable = GetExecutablePath();

            if (OperatingSystem.IsWindows())
            {
                // Per-user startup entry, listed (and can be disabled) in Task Manager's Startup apps
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey, true);

                if (enabled && executable != null)
                {
                    key.SetValue(RunValueName, $"\"{executable}\"" + (minimized ? " " + MinimizedArgument : string.Empty));
                }
                else if (key.GetValue(RunValueName) != null)
                {
                    key.DeleteValue(RunValueName, false);
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                // XDG autostart, honored by KDE Plasma, GNOME and other desktops
                string file = Path.Combine(GetXdgConfigHome(), "autostart", DesktopFileName);

                if (enabled && executable != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));

                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("[Desktop Entry]");
                    sb.AppendLine("Type=Application");
                    sb.AppendLine("Name=Purple Plunder");
                    sb.AppendLine("Comment=Download Twitch VODs and record live streams");
                    sb.AppendLine("Exec=" + QuoteExecArgument(executable) + (minimized ? " " + MinimizedArgument : string.Empty));
                    sb.AppendLine("Icon=purple-plunder");
                    sb.AppendLine("Terminal=false");
                    sb.AppendLine("StartupWMClass=PurplePlunder");
                    sb.AppendLine("X-GNOME-Autostart-enabled=true");

                    File.WriteAllText(file, sb.ToString());
                }
                else if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
        }

        /// <summary>
        /// The file the user starts: the AppImage itself when running from one, otherwise the executable
        /// </summary>
        private static string GetExecutablePath()
        {
            string appImage = Environment.GetEnvironmentVariable("APPIMAGE");

            if (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(appImage) && File.Exists(appImage))
            {
                return appImage;
            }

            return Environment.ProcessPath;
        }

        private static string GetXdgConfigHome()
        {
            string configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");

            return string.IsNullOrWhiteSpace(configHome)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
                : configHome;
        }

        /// <summary>
        /// Quotes a path for the Exec key of a .desktop file (Desktop Entry Specification)
        /// </summary>
        private static string QuoteExecArgument(string value)
        {
            StringBuilder sb = new StringBuilder("\"");

            foreach (char c in value)
            {
                if (c is '"' or '`' or '$' or '\\')
                {
                    sb.Append('\\');
                }

                sb.Append(c == '%' ? "%%" : c.ToString());
            }

            sb.Append('"');

            // The whole value is unescaped once more as a string ("\\" -> "\") before the quoting rules apply,
            // so every backslash has to be doubled again
            return sb.ToString().Replace("\\", "\\\\");
        }
    }
}
