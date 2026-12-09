using System;
using LiveTask.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace LiveTask.Views
{
    public sealed partial class SignInPage : Page
    {
        public SignInPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (!AppConfig.IsConfigured)
            {
                ShowError("This build has no Microsoft Graph client ID. Set AppConfig.ClientId (see README) and rebuild.");
            }
        }

        private async void OnSignInClick(object sender, RoutedEventArgs e)
        {
            SignInButton.IsEnabled = false;
            Progress.IsActive = true;
            ErrorText.Visibility = Visibility.Collapsed;
            try
            {
                if (await AppServices.Auth.SignInAsync())
                {
                    await AppServices.CompleteSignInAsync();
                    App.ShowMainUI(null);
                    return;
                }
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
            finally
            {
                SignInButton.IsEnabled = true;
                Progress.IsActive = false;
            }
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
