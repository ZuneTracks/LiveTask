using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using LiveTask.Core.Models;
using LiveTask.Core.Sync;
using LiveTask.Services;
using LiveTask.ViewModels;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace LiveTask.Views
{
    public sealed partial class ShellPage : Page
    {
        private const string BannerSignIn = "signin";
        private const string BannerRetry = "retry";
        private const string BannerDismiss = "dismiss";

        private string _currentKey;
        private bool _refreshQueued;
        private string _dismissedError;

        public ShellPage()
        {
            InitializeComponent();
        }

        public static ShellPage Current { get; private set; }

        public ObservableCollection<NavItem> SmartItems { get; } = new ObservableCollection<NavItem>();

        public ObservableCollection<NavItem> ListItems { get; } = new ObservableCollection<NavItem>();

        public void SetTitle(string title)
        {
            TitleText.Text = title ?? string.Empty;
        }

        /// <summary>Shows a list (local id) or smart view key, replacing the current navigation history.</summary>
        public void ShowView(string key)
        {
            _currentKey = key;
            if (key != null)
            {
                AppSettings.LastView = key;
            }

            ContentFrame.Navigate(typeof(TasksPage), key);
            ContentFrame.BackStack.Clear();
            UpdateBackButton();
            UpdateSelection();
            ClosePaneIfOverlay();
        }

        public void OpenTask(string taskId)
        {
            ContentFrame.Navigate(typeof(TaskDetailPage), taskId);
        }

        /// <summary>Handles a launch argument, e.g. from a reminder toast.</summary>
        public void HandleArgument(string argument)
        {
            if (argument == null || !argument.StartsWith(ReminderService.LaunchPrefix, StringComparison.Ordinal))
            {
                return;
            }

            var task = AppServices.Store.GetTask(argument.Substring(ReminderService.LaunchPrefix.Length));
            if (task != null)
            {
                ShowView(task.ListLocalId);
                OpenTask(task.LocalId);
            }
        }

        public void ShowDefaultView()
        {
            var list = AppServices.Store.GetDefaultList();
            ShowView(list == null ? null : list.LocalId);
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Current = this;
            AppServices.Store.Changed += OnStoreChanged;
            AppServices.Sync.StateChanged += OnSyncStateChanged;
            SystemNavigationManager.GetForCurrentView().BackRequested += OnBackRequested;

            RefreshNav();
            UpdateSyncStatus();

            var last = AppSettings.LastView;
            if (last != null && IsValidKey(last))
            {
                ShowView(last);
            }
            else
            {
                ShowDefaultView();
            }

            HandleArgument(e.Parameter as string);

            if (AppServices.Auth.IsSignedIn)
            {
                var ignored = AppServices.Sync.SyncAsync();
                await BackgroundSyncService.RegisterAsync();
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            AppServices.Store.Changed -= OnStoreChanged;
            AppServices.Sync.StateChanged -= OnSyncStateChanged;
            SystemNavigationManager.GetForCurrentView().BackRequested -= OnBackRequested;
            SystemNavigationManager.GetForCurrentView().AppViewBackButtonVisibility = AppViewBackButtonVisibility.Collapsed;
            if (Current == this)
            {
                Current = null;
            }
        }

        private void OnStoreChanged(object sender, EventArgs e)
        {
            if (_refreshQueued)
            {
                return;
            }

            _refreshQueued = true;
            var ignored = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                _refreshQueued = false;
                RefreshNav();
                UpdateSyncStatus();
            });
        }

        private void OnSyncStateChanged(object sender, EventArgs e)
        {
            var ignored = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, UpdateSyncStatus);
        }

        private void RefreshNav()
        {
            var store = AppServices.Store;
            var tasks = store.GetTasks();
            var lists = store.GetLists();
            var active = tasks.Where(t => !t.IsCompleted).ToList();

            var smart = new List<NavItem>
            {
                new NavItem(ViewKey.ImportantKey, "Important", "\uE734", active.Count(t => t.IsImportant)),
                new NavItem(ViewKey.PlannedKey, "Planned", "\uE787", active.Count(t => t.DueDate.HasValue))
            };

            var ordered = lists.Where(l => l.IsDefaultList)
                .Concat(lists.Where(l => !l.IsDefaultList && !l.IsFlaggedEmails))
                .Concat(lists.Where(l => l.IsFlaggedEmails));
            var listItems = ordered
                .Select(l => new NavItem(l.LocalId, l.DisplayName, GlyphFor(l), active.Count(t => t.ListLocalId == l.LocalId)))
                .ToList();

            ListEntry.Reconcile(SmartItems, smart);
            ListEntry.Reconcile(ListItems, listItems);

            AccountText.Text = AppServices.Auth.UserName ?? string.Empty;

            if (ContentFrame.Content is TasksPage && !IsValidKey(_currentKey))
            {
                var fallback = store.GetDefaultList();
                if (fallback != null)
                {
                    ShowView(fallback.LocalId);
                    return;
                }
            }

            UpdateSelection();
        }

        private static string GlyphFor(TodoList list)
        {
            if (list.IsDefaultList)
            {
                return "\uE80F";
            }

            return list.IsFlaggedEmails ? "\uE7C1" : "\uE8FD";
        }

        private bool IsValidKey(string key)
        {
            if (key == null)
            {
                return false;
            }

            return key == ViewKey.ImportantKey || key == ViewKey.PlannedKey || AppServices.Store.GetList(key) != null;
        }

        private void UpdateSelection()
        {
            var onTasks = ContentFrame.Content is TasksPage || ContentFrame.Content is TaskDetailPage;
            SmartList.SelectedItem = onTasks ? SmartItems.FirstOrDefault(i => i.Key == _currentKey) : null;
            ListsList.SelectedItem = onTasks ? ListItems.FirstOrDefault(i => i.Key == _currentKey) : null;
        }

        private void UpdateSyncStatus()
        {
            var sync = AppServices.Sync;
            SyncRing.IsActive = sync.State == SyncState.Syncing;

            string text = null;
            string glyph = null;
            string button = null;
            string buttonText = null;
            switch (sync.State)
            {
                case SyncState.SignInRequired:
                    text = "Sign in again to keep your tasks in sync. Your changes are saved on this device.";
                    glyph = "\uE77B";
                    button = BannerSignIn;
                    buttonText = "Sign in";
                    break;
                case SyncState.Offline:
                    var pending = AppServices.Store.PendingChangeCount;
                    text = pending > 0
                        ? "You're offline. " + pending + (pending == 1 ? " change" : " changes") + " will sync when you're back online."
                        : "You're offline. Showing tasks saved on this device.";
                    glyph = "\uE753";
                    break;
                case SyncState.Error:
                    text = "Couldn't sync: " + sync.LastError;
                    glyph = "\uE783";
                    button = BannerRetry;
                    buttonText = "Retry";
                    break;
                case SyncState.Idle:
                    if (sync.LastError != null && sync.LastError != _dismissedError)
                    {
                        text = sync.LastError;
                        glyph = "\uE7BA";
                        button = BannerDismiss;
                        buttonText = "Dismiss";
                    }

                    break;
            }

            if (sync.State != SyncState.SignInRequired && !AppServices.Auth.IsSignedIn)
            {
                text = "You're signed out. Sign in to sync your tasks.";
                glyph = "\uE77B";
                button = BannerSignIn;
                buttonText = "Sign in";
            }

            Banner.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
            BannerText.Text = text ?? string.Empty;
            BannerIcon.Glyph = glyph ?? string.Empty;
            BannerButton.Tag = button;
            BannerButton.Content = buttonText;
            BannerButton.Visibility = button == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void OnBannerButtonClick(object sender, RoutedEventArgs e)
        {
            var action = BannerButton.Tag as string;
            if (action == BannerRetry)
            {
                var ignored = AppServices.Sync.SyncAsync();
            }
            else if (action == BannerDismiss)
            {
                _dismissedError = AppServices.Sync.LastError;
                UpdateSyncStatus();
            }
            else if (action == BannerSignIn)
            {
                await SignInAgainAsync();
            }
        }

        public async System.Threading.Tasks.Task SignInAgainAsync()
        {
            try
            {
                if (await AppServices.Auth.SignInAsync())
                {
                    await AppServices.CompleteSignInAsync();
                    RefreshNav();
                    UpdateSyncStatus();
                    var ignored = AppServices.Sync.SyncAsync();
                    await BackgroundSyncService.RegisterAsync();
                }
            }
            catch (Exception ex)
            {
                await Dialogs.ShowErrorAsync(ex.Message);
            }
        }

        private void OnNavItemClick(object sender, ItemClickEventArgs e)
        {
            var item = (NavItem)e.ClickedItem;
            if (item.Key == _currentKey && ContentFrame.Content is TasksPage)
            {
                UpdateSelection();
                ClosePaneIfOverlay();
                return;
            }

            ShowView(item.Key);
        }

        private async void OnNewListClick(object sender, RoutedEventArgs e)
        {
            var name = await Dialogs.PromptAsync("New list", "Untitled list", "Create list");
            if (name != null)
            {
                var list = await AppServices.Store.CreateListAsync(name);
                RefreshNav();
                ShowView(list.LocalId);
            }
        }

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            if (!(ContentFrame.Content is SettingsPage))
            {
                ContentFrame.Navigate(typeof(SettingsPage));
            }

            ClosePaneIfOverlay();
        }

        private void OnHamburgerClick(object sender, RoutedEventArgs e)
        {
            Split.IsPaneOpen = !Split.IsPaneOpen;
        }

        private void OnContentNavigated(object sender, NavigationEventArgs e)
        {
            if (e.SourcePageType == typeof(TasksPage))
            {
                _currentKey = e.Parameter as string;
            }
            else if (e.SourcePageType == typeof(SettingsPage))
            {
                SetTitle("Settings");
            }

            UpdateBackButton();
            UpdateSelection();
        }

        private void OnBackRequested(object sender, BackRequestedEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }

            if (Split.IsPaneOpen && Split.DisplayMode == SplitViewDisplayMode.Overlay)
            {
                Split.IsPaneOpen = false;
                e.Handled = true;
            }
            else if (ContentFrame.CanGoBack)
            {
                ContentFrame.GoBack();
                e.Handled = true;
            }
        }

        private void UpdateBackButton()
        {
            SystemNavigationManager.GetForCurrentView().AppViewBackButtonVisibility =
                ContentFrame.CanGoBack ? AppViewBackButtonVisibility.Visible : AppViewBackButtonVisibility.Collapsed;
        }

        private void ClosePaneIfOverlay()
        {
            if (Split.DisplayMode == SplitViewDisplayMode.Overlay)
            {
                Split.IsPaneOpen = false;
            }
        }
    }
}
