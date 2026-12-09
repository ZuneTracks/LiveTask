using System;
using System.Threading.Tasks;
using LiveTask.Services;
using LiveTask.Views;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace LiveTask
{
    public sealed partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            Resuming += OnResuming;
            UnhandledException += OnUnhandledException;
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs e)
        {
            await ActivateAsync(e.PrelaunchActivated ? null : e.Arguments, e.PrelaunchActivated);
        }

        protected override async void OnActivated(IActivatedEventArgs args)
        {
            var toast = args as ToastNotificationActivatedEventArgs;
            await ActivateAsync(toast != null ? toast.Argument : null, false);
        }

        protected override async void OnBackgroundActivated(BackgroundActivatedEventArgs args)
        {
            base.OnBackgroundActivated(args);
            await BackgroundSyncService.RunAsync(args.TaskInstance);
        }

        /// <summary>Shows the signed-in experience, or the sign-in page if there is no account or cached data.</summary>
        public static void ShowMainUI(string argument)
        {
            var frame = (Frame)Window.Current.Content;
            if (AppServices.Auth.IsSignedIn || AppServices.Store.HasData)
            {
                frame.Navigate(typeof(ShellPage), argument);
            }
            else
            {
                frame.Navigate(typeof(SignInPage));
            }

            frame.BackStack.Clear();
        }

        private async Task ActivateAsync(string argument, bool prelaunch)
        {
            var frame = Window.Current.Content as Frame;
            if (frame == null)
            {
                frame = new Frame();
                Window.Current.Content = frame;
                StyleTitleBar();
                await AppServices.EnsureInitializedAsync();
                ShowMainUI(argument);
            }
            else if (!string.IsNullOrEmpty(argument))
            {
                var shell = frame.Content as ShellPage;
                if (shell != null)
                {
                    shell.HandleArgument(argument);
                }
            }

            if (!prelaunch)
            {
                Window.Current.Activate();
            }
        }

        private static void StyleTitleBar()
        {
            try
            {
                var titleBar = ApplicationView.GetForCurrentView().TitleBar;
                titleBar.BackgroundColor = Color.FromArgb(0xFF, 0x25, 0x64, 0xCF);
                titleBar.ForegroundColor = Colors.White;
                titleBar.ButtonBackgroundColor = Color.FromArgb(0xFF, 0x25, 0x64, 0xCF);
                titleBar.ButtonForegroundColor = Colors.White;
                titleBar.InactiveBackgroundColor = Color.FromArgb(0xFF, 0x25, 0x64, 0xCF);
                titleBar.ButtonInactiveBackgroundColor = Color.FromArgb(0xFF, 0x25, 0x64, 0xCF);
            }
            catch (Exception)
            {
                // Not every device family has a title bar.
            }
        }

        private void OnResuming(object sender, object e)
        {
            if (AppServices.Auth != null && AppServices.Auth.IsSignedIn)
            {
                var ignored = AppServices.Sync.SyncAsync();
            }
        }

        private static void OnUnhandledException(object sender, Windows.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            // Every edit is persisted before it is queued, so a stray UI exception shouldn't take the app down.
            e.Handled = true;
        }
    }
}
