using System;
using System.Threading.Tasks;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace LiveTask.Services
{
    internal static class Dialogs
    {
        private static bool _open;

        /// <summary>Asks for a line of text. Returns null if cancelled or empty.</summary>
        public static async Task<string> PromptAsync(string title, string initialText, string primaryButtonText)
        {
            var box = new TextBox { Text = initialText ?? string.Empty, SelectionStart = 0, MaxLength = 255 };
            box.SelectAll();
            var dialog = new ContentDialog
            {
                Title = title,
                Content = box,
                PrimaryButtonText = primaryButtonText,
                SecondaryButtonText = "Cancel",
                IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(box.Text)
            };
            box.TextChanged += (s, e) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(box.Text);
            box.KeyDown += (s, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter && dialog.IsPrimaryButtonEnabled)
                {
                    e.Handled = true;
                    dialog.Tag = box.Text;
                    dialog.Hide();
                }
            };
            box.Loaded += (s, e) => box.Focus(FocusState.Programmatic);

            var result = await ShowAsync(dialog);
            var text = result == ContentDialogResult.Primary ? box.Text : dialog.Tag as string;
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        public static async Task<bool> ConfirmAsync(string title, string message, string primaryButtonText)
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = primaryButtonText,
                SecondaryButtonText = "Cancel"
            };
            return await ShowAsync(dialog) == ContentDialogResult.Primary;
        }

        public static Task ShowErrorAsync(string message)
        {
            var dialog = new ContentDialog
            {
                Title = "Something went wrong",
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = "OK"
            };
            return ShowAsync(dialog);
        }

        private static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
        {
            // Only one ContentDialog may be open at a time.
            if (_open)
            {
                return ContentDialogResult.None;
            }

            _open = true;
            try
            {
                return await dialog.ShowAsync();
            }
            finally
            {
                _open = false;
            }
        }
    }
}
