using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using PurplePlunder.Core.Enums;
using PurplePlunder.Gui.ViewModels;
using PurplePlunder.Gui.Views;
using PurplePlunder.Services.Interfaces;

namespace PurplePlunder.Gui.Services
{
    /// <summary>
    /// Windows system tray icon: shows what Purple Plunder is doing and brings the window back.
    /// Closing the main window hides it here instead of quitting (see MainWindow).
    /// </summary>
    public sealed class TrayIconManager : IDisposable
    {
        private readonly MainWindow _window;
        private readonly MainWindowVM _viewModel;
        private readonly IDownloadService _downloadService;
        private readonly IChannelMonitorService _monitorService;
        private readonly TrayIcon _trayIcon;
        private readonly DispatcherTimer _statusTimer;

        public TrayIconManager(MainWindow window, MainWindowVM viewModel, IDownloadService downloadService,
            IChannelMonitorService monitorService)
        {
            _window = window;
            _viewModel = viewModel;
            _downloadService = downloadService;
            _monitorService = monitorService;

            NativeMenu menu = new NativeMenu();
            menu.Add(CreateItem("Open Purple Plunder", ShowWindow));
            menu.Add(CreateItem("Monitor", () => ShowWindow(() => _viewModel.ShowMonitorCommand.Execute(null))));
            menu.Add(CreateItem("Downloads", () => ShowWindow(() => _viewModel.ShowDownloadsCommand.Execute(null))));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(CreateItem("Quit", Quit));

            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://PurplePlunder.Gui/Assets/purple-plunder.ico"))),
                ToolTipText = "Purple Plunder",
                Menu = menu,
                IsVisible = true
            };

            _trayIcon.Clicked += (_, _) => ShowWindow();

            TrayIcon.SetIcons(Application.Current, new TrayIcons { _trayIcon });

            _statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background,
                (_, _) => UpdateToolTip());
            _statusTimer.Start();

            UpdateToolTip();
        }

        public void ShowWindow()
        {
            ShowWindow(null);
        }

        private void ShowWindow(Action afterShow)
        {
            _window.ShowFromTray();
            afterShow?.Invoke();
        }

        private void Quit()
        {
            _window.RequestQuit();
        }

        private static NativeMenuItem CreateItem(string header, Action action)
        {
            NativeMenuItem item = new NativeMenuItem(header);
            item.Click += (_, _) => action();
            return item;
        }

        /// <summary>
        /// "Purple Plunder - recording 1 stream, 2 downloads, watching 3 channels"
        /// </summary>
        private void UpdateToolTip()
        {
            try
            {
                int recording = _downloadService.Downloads.Count(d =>
                    d.DownloadParams.IsLiveCapture && d.DownloadState == DownloadState.Downloading);
                int downloading = _downloadService.Downloads.Count(d =>
                    !d.DownloadParams.IsLiveCapture &&
                    (d.DownloadState == DownloadState.Downloading || d.DownloadState == DownloadState.Queued));
                int watching = _monitorService.IsEnabled ? _monitorService.Channels.Count : 0;

                List<string> parts = new List<string>();

                if (recording > 0)
                {
                    parts.Add($"recording {recording} stream{(recording == 1 ? "" : "s")}");
                }

                if (downloading > 0)
                {
                    parts.Add($"{downloading} download{(downloading == 1 ? "" : "s")}");
                }

                if (watching > 0)
                {
                    parts.Add($"watching {watching} channel{(watching == 1 ? "" : "s")}");
                }

                string text = "Purple Plunder" + (parts.Count > 0 ? " - " + string.Join(", ", parts) : string.Empty);

                // Windows limits tray tooltips to 127 characters
                _trayIcon.ToolTipText = text.Length > 127 ? text.Substring(0, 127) : text;
            }
            catch
            {
                // Status is cosmetic
            }
        }

        public void Dispose()
        {
            _statusTimer.Stop();
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
        }
    }
}
