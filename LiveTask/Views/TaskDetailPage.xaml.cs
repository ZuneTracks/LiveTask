using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using LiveTask.Core.Models;
using LiveTask.Services;
using LiveTask.ViewModels;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace LiveTask.Views
{
    public sealed partial class TaskDetailPage : Page
    {
        private string _taskId;
        private bool _updating;
        private bool _refreshQueued;

        public TaskDetailPage()
        {
            InitializeComponent();
        }

        public ObservableCollection<StepViewModel> Steps { get; } = new ObservableCollection<StepViewModel>();

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _taskId = e.Parameter as string;
            AppServices.Store.Changed += OnStoreChanged;
            Refresh();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            AppServices.Store.Changed -= OnStoreChanged;
            CommitTitle();
            CommitNotes();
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
                Refresh();
            });
        }

        private TodoTask GetTask()
        {
            return _taskId == null ? null : AppServices.Store.GetTask(_taskId);
        }

        private void Refresh()
        {
            if (Frame == null || Frame.Content != this)
            {
                return;
            }

            var task = GetTask();
            if (task == null)
            {
                // Deleted here or on another device.
                if (Frame.CanGoBack)
                {
                    Frame.GoBack();
                }

                return;
            }

            _updating = true;
            try
            {
                var focused = FocusManager.GetFocusedElement();
                var list = AppServices.Store.GetList(task.ListLocalId);
                var listName = list == null ? string.Empty : list.DisplayName;
                if (ShellPage.Current != null)
                {
                    ShellPage.Current.SetTitle(listName);
                }

                CompleteBox.IsChecked = task.IsCompleted;
                if (focused != TitleBox)
                {
                    TitleBox.Text = task.Title;
                }

                StarButton.Content = Formatting.StarGlyph(task.IsImportant);
                StarButton.Foreground = Formatting.StarBrush(task.IsImportant);
                ListNameText.Text = listName;

                if (!(focused is TextBox && Steps.Any(s => (string)((TextBox)focused).Tag == s.ItemId)))
                {
                    ListEntry.Reconcile(Steps, task.ChecklistItems.Select(i => new StepViewModel(i)).ToList());
                }

                DuePicker.Date = task.DueDate.HasValue ? new DateTimeOffset(task.DueDate.Value) : (DateTimeOffset?)null;
                DuePicker.PlaceholderText = "Add due date";
                ClearDueButton.Visibility = task.DueDate.HasValue ? Visibility.Visible : Visibility.Collapsed;

                var reminderOn = task.IsReminderOn && task.ReminderDateTime.HasValue;
                ReminderSwitch.IsOn = reminderOn;
                ReminderPanel.Visibility = reminderOn ? Visibility.Visible : Visibility.Collapsed;
                if (reminderOn)
                {
                    var reminder = task.ReminderDateTime.Value;
                    ReminderDatePicker.Date = new DateTimeOffset(reminder.Date);
                    ReminderTimePicker.Time = reminder.TimeOfDay;
                }

                RepeatText.Visibility = task.IsRecurring ? Visibility.Visible : Visibility.Collapsed;

                if (focused != NotesBox)
                {
                    NotesBox.Text = task.Notes ?? string.Empty;
                }

                CreatedText.Text = task.CreatedDateTime.HasValue
                    ? "Created " + task.CreatedDateTime.Value.ToString("D", CultureInfo.CurrentCulture)
                    : string.Empty;
                if (task.IsCompleted && task.CompletedDateTime.HasValue)
                {
                    CreatedText.Text = "Completed " + task.CompletedDateTime.Value.ToString("D", CultureInfo.CurrentCulture);
                }
            }
            finally
            {
                _updating = false;
            }
        }

        private async void CommitTitle()
        {
            var task = GetTask();
            if (task == null)
            {
                return;
            }

            var title = TitleBox.Text.Trim();
            if (title.Length == 0)
            {
                TitleBox.Text = task.Title;
                return;
            }

            if (title != task.Title)
            {
                await AppServices.Store.SetTaskTitleAsync(task.LocalId, title);
            }
        }

        private async void CommitNotes()
        {
            var task = GetTask();
            if (task == null)
            {
                return;
            }

            // TextBox reports line breaks as "\r".
            var notes = NotesBox.Text.Replace("\r\n", "\n").Replace('\r', '\n');
            var current = (task.Notes ?? string.Empty).Replace("\r\n", "\n");
            if (notes.TrimEnd() != current.TrimEnd())
            {
                await AppServices.Store.SetTaskNotesAsync(task.LocalId, notes);
            }
        }

        private void OnTitleLostFocus(object sender, RoutedEventArgs e)
        {
            CommitTitle();
        }

        private void OnTitleKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                CommitTitle();
                CompleteBox.Focus(FocusState.Programmatic);
            }
        }

        private void OnNotesLostFocus(object sender, RoutedEventArgs e)
        {
            CommitNotes();
        }

        private async void OnCompleteClick(object sender, RoutedEventArgs e)
        {
            await AppServices.Store.SetTaskCompletedAsync(_taskId, CompleteBox.IsChecked == true);
        }

        private async void OnStarClick(object sender, RoutedEventArgs e)
        {
            var task = GetTask();
            if (task != null)
            {
                await AppServices.Store.SetTaskImportantAsync(task.LocalId, !task.IsImportant);
            }
        }

        private async void OnAddStepKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.Enter)
            {
                return;
            }

            e.Handled = true;
            var name = AddStepBox.Text.Trim();
            if (name.Length > 0)
            {
                AddStepBox.Text = string.Empty;
                await AppServices.Store.AddChecklistItemAsync(_taskId, name);
            }
        }

        private async void OnStepCheckClick(object sender, RoutedEventArgs e)
        {
            var box = (CheckBox)sender;
            await AppServices.Store.SetChecklistItemCheckedAsync(_taskId, (string)box.Tag, box.IsChecked == true);
        }

        private async void OnStepLostFocus(object sender, RoutedEventArgs e)
        {
            var box = (TextBox)sender;
            var itemId = (string)box.Tag;
            var task = GetTask();
            var item = task == null ? null : task.ChecklistItems.FirstOrDefault(i => i.LocalId == itemId);
            if (item == null)
            {
                return;
            }

            var name = box.Text.Trim();
            if (name.Length == 0)
            {
                box.Text = item.DisplayName;
            }
            else if (name != item.DisplayName)
            {
                await AppServices.Store.RenameChecklistItemAsync(_taskId, itemId, name);
            }

            Refresh();
        }

        private void OnStepKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                AddStepBox.Focus(FocusState.Programmatic);
            }
        }

        private async void OnDeleteStepClick(object sender, RoutedEventArgs e)
        {
            await AppServices.Store.DeleteChecklistItemAsync(_taskId, (string)((FrameworkElement)sender).Tag);
        }

        private async void OnDueDateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
        {
            if (_updating)
            {
                return;
            }

            var date = args.NewDate.HasValue ? args.NewDate.Value.Date : (DateTime?)null;
            var task = GetTask();
            if (task != null && task.DueDate != date)
            {
                await AppServices.Store.SetTaskDueDateAsync(_taskId, date);
            }
        }

        private async void OnClearDueClick(object sender, RoutedEventArgs e)
        {
            await AppServices.Store.SetTaskDueDateAsync(_taskId, null);
        }

        private async void OnReminderToggled(object sender, RoutedEventArgs e)
        {
            if (_updating)
            {
                return;
            }

            if (!ReminderSwitch.IsOn)
            {
                ReminderPanel.Visibility = Visibility.Collapsed;
                await AppServices.Store.SetTaskReminderAsync(_taskId, null);
                return;
            }

            // Default to the top of the next hour, on the due date if there is one in the future.
            var now = DateTime.Now;
            var reminder = now.Date.AddHours(now.Hour + 1);
            var task = GetTask();
            if (task != null && task.DueDate.HasValue && task.DueDate.Value.Date > now.Date)
            {
                reminder = task.DueDate.Value.Date.AddHours(9);
            }

            await AppServices.Store.SetTaskReminderAsync(_taskId, reminder);
        }

        private void OnReminderDateChanged(object sender, DatePickerValueChangedEventArgs e)
        {
            CommitReminder();
        }

        private void OnReminderTimeChanged(object sender, TimePickerValueChangedEventArgs e)
        {
            CommitReminder();
        }

        private async void CommitReminder()
        {
            if (_updating || !ReminderSwitch.IsOn)
            {
                return;
            }

            var reminder = ReminderDatePicker.Date.Date + ReminderTimePicker.Time;
            var task = GetTask();
            if (task != null && task.ReminderDateTime != reminder)
            {
                await AppServices.Store.SetTaskReminderAsync(_taskId, reminder);
            }
        }

        private async void OnDeleteClick(object sender, RoutedEventArgs e)
        {
            var task = GetTask();
            if (task != null && await Dialogs.ConfirmAsync("Delete task?", "\u201C" + task.Title + "\u201D will be permanently deleted.", "Delete"))
            {
                await AppServices.Store.DeleteTaskAsync(task.LocalId);
                if (Frame.CanGoBack)
                {
                    Frame.GoBack();
                }
            }
        }
    }
}
