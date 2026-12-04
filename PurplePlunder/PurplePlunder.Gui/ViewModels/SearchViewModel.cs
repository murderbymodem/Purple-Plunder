using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using PurplePlunder.Core.Enums;
using PurplePlunder.Core.Models;
using PurplePlunder.Gui.Interfaces;
using PurplePlunder.Services.Interfaces;
using PurplePlunder.Shared.Commands;
using PurplePlunder.Shared.Events;
using PurplePlunder.Shared.Helpers;

namespace PurplePlunder.Gui.ViewModels
{
    public partial class SearchViewModel : ViewModelBase
    {
        #region Fields

        private SearchParameters _searchParams;

        private ICommand _clearUrlsCommand;
        private ICommand _clearIdsCommand;
        private ICommand _cancelCommand;

        private readonly IApiService _apiService;
        private readonly ISearchService _searchService;
        private readonly IDialogService _dialogService;
        private readonly INavigationService _navigationService;
        private readonly IPreferencesService _preferencesService;
        private readonly IEventAggregator _eventAggregator;
        private readonly INotificationService _notificationService;
        private readonly IChannelMonitorService _channelMonitorService;

        private readonly object _commandLockObject;
        private bool _isDropdownOpen;

        #endregion Fields

        #region Constructors

        public SearchViewModel(
            IApiService apiService,
            ISearchService searchService,
            IDialogService dialogService,
            INavigationService navigationService,
            IPreferencesService preferencesService,
            IEventAggregator eventAggregator,
            INotificationService notificationService,
            IChannelMonitorService channelMonitorService
        )
        {
            _channelMonitorService = channelMonitorService;
            _apiService = apiService;
            _searchService = searchService;
            _dialogService = dialogService;
            _navigationService = navigationService;
            _preferencesService = preferencesService;
            _eventAggregator = eventAggregator;
            _eventAggregator.GetEvent<LogEvent>().Subscribe(LogEvent);
            _notificationService = notificationService;

            _commandLockObject = new object();
        }

        #endregion Constructors

        #region Properties

        public void LogEvent(string message)
        {
            _notificationService.ShowNotification(message);
        }

        public SearchParameters SearchParams
        {
            get
            {
                if (_searchParams == null)
                {
                    _searchParams = _searchService.LastSearchParams.Clone();
                }

                return _searchParams;
            }
            set { SetProperty(ref _searchParams, value, nameof(SearchParams)); }
        }

        /// <summary>
        /// Suggestions for the channel box: the channels of the channel monitor
        /// </summary>
        public List<string> MonitoredChannels
        {
            get { return _channelMonitorService.Channels.Select(c => c.Login).OrderBy(l => l).ToList(); }
        }

        public ICommand ClearUrlsCommand
        {
            get
            {
                if (_clearUrlsCommand == null)
                {
                    _clearUrlsCommand = new DelegateCommand(ClearUrls);
                }

                return _clearUrlsCommand;
            }
        }

        public ICommand ClearIdsCommand
        {
            get
            {
                if (_clearIdsCommand == null)
                {
                    _clearIdsCommand = new DelegateCommand(ClearIds);
                }

                return _clearIdsCommand;
            }
        }

        public ICommand CancelCommand
        {
            get
            {
                if (_cancelCommand == null)
                {
                    _cancelCommand = new DelegateCommand(Cancel);
                }

                return _cancelCommand;
            }
        }

        public bool IsDropdownOpen
        {
            get => _isDropdownOpen;
            set => SetProperty(ref _isDropdownOpen, value);
        }

        #endregion Properties

        #region Methods

        private void ClearUrls()
        {
            try
            {
                lock (_commandLockObject)
                {
                    SearchParams.Urls = null;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private void ClearIds()
        {
            try
            {
                lock (_commandLockObject)
                {
                    SearchParams.Ids = null;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        [RelayCommand]
        private void Search()
        {
            try
            {
                lock (_commandLockObject)
                {
                    _dialogService.SetBusy();
                    Validate();

                    if (!HasErrors)
                    {
                        _searchService.PerformSearch(SearchParams);
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        private void Cancel()
        {
            try
            {
                lock (_commandLockObject)
                {
                    _navigationService.NavigateBack();
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowAndLogException(ex);
            }
        }

        public override void Validate(string propertyName = null)
        {
            base.Validate(propertyName);

            string currentProperty = nameof(SearchParams);

            if (string.IsNullOrWhiteSpace(propertyName) || propertyName == currentProperty)
            {
                SearchParams.Validate();

                if (
                    SearchParams.SearchType == SearchType.Channel
                    && !string.IsNullOrWhiteSpace(SearchParams.Channel)
                    && !_apiService.ChannelExists(SearchParams.Channel)
                )
                {
                    SearchParams.AddError(
                        nameof(SearchParams.Channel),
                        "The specified channel does not exist on Twitch!"
                    );
                }

                if (SearchParams.HasErrors)
                {
                    AddError(currentProperty, "Invalid Search Parameters!");
                }
            }
        }

        [RelayCommand]
        private void OpenSearchDropDown()
        {
            SearchParams.Channel = string.Empty;
            IsDropdownOpen = !IsDropdownOpen;
        }

        protected override List<MenuCommand> BuildMenu()
        {
            List<MenuCommand> menuCommands = base.BuildMenu();

            if (menuCommands == null)
            {
                menuCommands = new List<MenuCommand>();
            }

            menuCommands.Add(
                new MenuCommand(SearchCommand, "Search", "fa-solid fa-magnifying-glass")
            );
            menuCommands.Add(new MenuCommand(CancelCommand, "Cancel", "fa-solid fa-xmark"));

            return menuCommands;
        }

        #endregion Methods
    }
}
