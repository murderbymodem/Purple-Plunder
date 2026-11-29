using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PurplePlunder.Core.Models;
using PurplePlunder.Gui.Interfaces;
using PurplePlunder.Gui.Types;
using PurplePlunder.Gui.ViewModels;
using PurplePlunder.Services.Interfaces;
using PurplePlunder.Shared.Communication;

namespace PurplePlunder.Gui.Views
{
    public partial class MainWindow : Window
    {
        #region Fields

        private readonly IDialogService _dialogService;
        private readonly IRuntimeDataService _runtimeDataService;
        private readonly IPreferencesService _preferencesService;
        private readonly IDownloadService _downloadService;
        private readonly NamedPipeManager _namedPipeManager;

        private bool _shown;
        private bool _quitRequested;
        private bool _quitConfirmed;

        #endregion Fields

        #region Constructors

        /// <summary>
        /// Set when Purple Plunder was started at sign-in with "start minimized" enabled
        /// </summary>
        public static bool StartMinimized { get; set; }

        /// <summary>
        /// Set on Windows, where a system tray icon brings the window back after it was closed to the tray
        /// </summary>
        public static bool TrayIconAvailable { get; set; }

        public MainWindow(
            MainWindowVM viewModel,
            IDialogService dialogService,
            IRuntimeDataService runtimeDataService,
            IPreferencesService preferencesService,
            IDownloadService downloadService)
        {
            _dialogService = dialogService;
            _runtimeDataService = runtimeDataService;
            _preferencesService = preferencesService;
            _downloadService = downloadService;

            _namedPipeManager = new NamedPipeManager("PurplePlunder");
            _namedPipeManager.OnMessage += OnPipeMessage;
            _namedPipeManager.StartServer();

            InitializeComponent();

            SizeChanged += (s, e) =>
            {
                if (WindowState == WindowState.Normal)
                {
                    WidthNormal = Width;
                    HeightNormal = Height;
                }
            };

            Loaded += (s, e) =>
            {
                DataContext = viewModel;

                if (viewModel != null)
                {
                    viewModel.Loaded();
                }

                LoadWindowState();

                if (StartMinimized)
                {
                    if (TrayIconAvailable)
                    {
                        // Started at sign-in: only the tray icon, no taskbar button
                        Dispatcher.UIThread.Post(Hide);
                    }
                    else
                    {
                        WindowState = WindowState.Minimized;
                    }
                }
            };

            Closing += OnWindowClosing;

            Activated += (s, e) =>
            {
                if (viewModel != null && !_shown)
                {
                    _shown = true;
                    viewModel.Shown();
                }
            };

            Closed += (s, e) =>
            {
                SaveWindowState();

                _namedPipeManager.StopServer();
            };
        }

        #endregion Constructors

        #region Properties

        public double WidthNormal { get; set; }

        public double HeightNormal { get; set; }

        public double TopNormal { get; set; }

        public double LeftNormal { get; set; }

        #endregion Properties

        #region Methods

        /// <summary>
        /// Brings the window back from the tray or the taskbar
        /// </summary>
        public void ShowFromTray()
        {
            Show();

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            Activate();
        }

        /// <summary>
        /// Quits Purple Plunder (tray menu), asking first if downloads or recordings are running
        /// </summary>
        public void RequestQuit()
        {
            _quitRequested = true;
            ShowFromTray();
            Close();
        }

        private async void OnWindowClosing(object sender, WindowClosingEventArgs e)
        {
            // Windows shutting down or signing out: never block it
            if (e.CloseReason != WindowCloseReason.WindowClosing || _quitConfirmed)
            {
                return;
            }

            if (!_quitRequested && TrayIconAvailable && _preferencesService.CurrentPreferences.AppCloseToTray)
            {
                // Keep running in the tray, so the channel monitor keeps recording
                e.Cancel = true;
                Hide();
                return;
            }

            _quitRequested = false;

            if (_downloadService.CanShutdown())
            {
                return;
            }

            e.Cancel = true;

            try
            {
                MessageBoxResult result = await _dialogService.ShowMessageBox(
                    "Downloads or recordings are still running. They stop when Purple Plunder quits " +
                    "(interrupted recordings are recovered on the next start).\n\nQuit anyway?",
                    "Quit Purple Plunder", MessageBoxButton.YesNo, MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    _quitConfirmed = true;
                    Close();
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private void OnPipeMessage(string message)
        {
            if (message == "Activate")
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    // Started again while hidden in the tray: bring the window back
                    Show();

                    if (WindowState == WindowState.Minimized)
                    {
                        WindowState = WindowState.Normal;
                    }

                    this.Topmost = true;

                    this.Activate();

                    Dispatcher.UIThread.InvokeAsync(() => { this.Topmost = false; });
                });
            }
        }

        public void LoadWindowState()
        {
            try
            {
                MainWindowInfo mainWindowInfo = _runtimeDataService.RuntimeData.MainWindowInfo;

                if (mainWindowInfo != null)
                {
                    Width = Math.Max(MinWidth, mainWindowInfo.Width);
                    Height = Math.Max(MinHeight, mainWindowInfo.Height);
                    Margin = new Thickness(mainWindowInfo.Left, mainWindowInfo.Top, 0, 0);
                    WindowState = mainWindowInfo.IsMaximized ? WindowState.Maximized : WindowState.Normal;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        public void SaveWindowState()
        {
            try
            {
                MainWindowInfo mainWindowInfo = new MainWindowInfo()
                {
                    Width = WidthNormal,
                    Height = HeightNormal,
                    Top = TopNormal,
                    Left = LeftNormal,
                    IsMaximized = WindowState == WindowState.Maximized
                };

                _runtimeDataService.RuntimeData.MainWindowInfo = mainWindowInfo;
                _runtimeDataService.Save();
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        #endregion Methods

    }
}