using System;
using System.Globalization;
using LiveTask.Core.Sync;
using LiveTask.Services;
using Windows.ApplicationModel;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace LiveTask.Views
{
    public sealed partial class SettingsPage : Page
    {
        public SettingsPage()
        {
            InitializeComponent();
            var v = Package.Current.Id.Version;
            VersionText.Text = string.Format(CultureInfo.InvariantCulture, "LiveTask {0}.{1}.{2}.{3}", v.Major, v.Minor, v.Build, v.Revision);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (ShellPage.Current != null)
            {
                ShellPage.Current.SetTitle("Settings");
            }

            AppServices.Store.Changed += OnStateChanged;
            AppServices.Sync.StateChanged += OnStateChanged;
            Refresh();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            AppServices.Store.Changed -= OnStateChanged;
            AppServices.Sync.StateChanged -= OnStateChanged;
        }

        private void OnStateChanged(object sender, EventArgs e)
        {
            var ignored = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, Refresh);
        }

        private void Refresh()
        {
            var auth = AppServices.Auth;
            var sync = AppServices.Sync;
            var store = AppServices.Store;

            if (auth.IsSignedIn)
            {
                AccountText.Text = "Signed in as " + (auth.UserName ?? "your Microsoft account");
            }
            else if (auth.UserName != null)
            {
                AccountText.Text = auth.UserName + " \u2014 sign in again to resume syncing.";
            }
            else
            {
                AccountText.Text = "Not signed in.";
            }

            SignInButton.Visibility = auth.IsSignedIn ? Visibility.Collapsed : Visibility.Visible;
            SignOutButton.Visibility = auth.IsSignedIn || store.HasData ? Visibility.Visible : Visibility.Collapsed;

            SyncStatusText.Text = StatusText(sync.State, sync.LastError);
            var pending = store.PendingChangeCount;
            PendingText.Text = pending == 0
                ? "All changes are uploaded."
                : pending == 1 ? "1 change waiting to upload." : pending + " changes waiting to upload.";
            LastSyncText.Text = store.LastSyncUtc.HasValue
                ? "Last synced " + store.LastSyncUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
                : "Never synced.";
            SyncButton.IsEnabled = auth.IsSignedIn && sync.State != SyncState.Syncing;
        }

        private static string StatusText(SyncState state, string error)
        {
            switch (state)
            {
                case SyncState.Syncing:
                    return "Syncing\u2026";
                case SyncState.Offline:
                    return "You're offline. Changes will sync when you reconnect.";
                case SyncState.SignInRequired:
                    return "Sign in again to keep syncing.";
                case SyncState.Error:
                    return "Sync failed: " + error;
                default:
                    return string.IsNullOrEmpty(error) ? "Up to date." : error;
            }
        }

        private async void OnSignInClick(object sender, RoutedEventArgs e)
        {
            if (ShellPage.Current != null)
            {
                await ShellPage.Current.SignInAgainAsync();
            }

            Refresh();
        }

        private async void OnSignOutClick(object sender, RoutedEventArgs e)
        {
            var pending = AppServices.Store.PendingChangeCount;
            var message = pending > 0
                ? "You have changes that haven't been uploaded yet. Signing out deletes them from this device."
                : "Your lists will be removed from this device. They stay in Microsoft To Do.";
            if (!await Dialogs.ConfirmAsync("Sign out?", message, "Sign out"))
            {
                return;
            }

            await AppServices.SignOutAsync();
            App.ShowMainUI(null);
        }

        private void OnSyncClick(object sender, RoutedEventArgs e)
        {
            var ignored = AppServices.Sync.SyncAsync();
        }
    }
}
