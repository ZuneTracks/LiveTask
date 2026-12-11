using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using LiveTask.Core;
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
    public sealed partial class TasksPage : Page
    {
        private string _key;
        private ViewKey _view;
        private TodoList _list;
        private bool _refreshQueued;

        public TasksPage()
        {
            InitializeComponent();
        }

        public ObservableCollection<ListEntry> Entries { get; } = new ObservableCollection<ListEntry>();

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var key = e.Parameter as string;
            if (key != _key)
            {
                // The page instance is cached and reused across lists.
                Entries.Clear();
                AddBox.Text = string.Empty;
                _key = key;
            }

            _view = ViewKey.Parse(key);
            AppServices.Store.Changed += OnStoreChanged;
            Refresh();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            AppServices.Store.Changed -= OnStoreChanged;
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

        private void Refresh()
        {
            var store = AppServices.Store;
            var today = DateTime.Today;
            var allTasks = store.GetTasks();
            var listNames = store.GetLists().ToDictionary(l => l.LocalId, l => l.DisplayName);

            string title;
            IEnumerable<TodoTask> tasks;
            var showListName = true;
            var order = AppSettings.SortOrder;
            _list = null;

            switch (_view.Kind)
            {
                case ViewKind.Important:
                    title = "Important";
                    tasks = allTasks.Where(t => t.IsImportant);
                    break;
                case ViewKind.Planned:
                    title = "Planned";
                    tasks = allTasks.Where(t => t.DueDate.HasValue);
                    order = TaskSortOrder.DueDate;
                    break;
                default:
                    _list = _view.ListId == null ? null : store.GetList(_view.ListId);
                    title = _list == null ? "LiveTask" : _list.DisplayName;
                    tasks = _list == null ? Enumerable.Empty<TodoTask>() : allTasks.Where(t => t.ListLocalId == _list.LocalId);
                    showListName = false;
                    break;
            }

            var taskList = tasks.ToList();
            var active = TaskQueries.SortActive(taskList, order);
            var completed = TaskQueries.SortCompleted(taskList);
            var showCompleted = AppSettings.ShowCompleted;

            var desired = new List<ListEntry>();
            foreach (var task in active)
            {
                desired.Add(Build(task, showListName, listNames, today));
            }

            if (completed.Count > 0)
            {
                desired.Add(new CompletedHeaderViewModel(completed.Count, showCompleted));
                if (showCompleted)
                {
                    foreach (var task in completed)
                    {
                        desired.Add(Build(task, showListName, listNames, today));
                    }
                }
            }

            ListEntry.Reconcile(Entries, desired);

            if (Frame != null && Frame.Content == this && ShellPage.Current != null)
            {
                ShellPage.Current.SetTitle(title);
            }

            EmptyText.Visibility = desired.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = EmptyMessage();

            var canEditList = _list != null && _list.CanRenameOrDelete;
            RenameListButton.Visibility = canEditList ? Visibility.Visible : Visibility.Collapsed;
            DeleteListButton.Visibility = canEditList ? Visibility.Visible : Visibility.Collapsed;
            ToggleCompletedButton.Label = showCompleted ? "Hide completed tasks" : "Show completed tasks";
            SortButton.Visibility = _view.Kind == ViewKind.Planned ? Visibility.Collapsed : Visibility.Visible;
            AddBox.IsEnabled = _list != null || _view.Kind != ViewKind.List;

            SortNewest.IsChecked = order == TaskSortOrder.Newest;
            SortDue.IsChecked = order == TaskSortOrder.DueDate;
            SortImportance.IsChecked = order == TaskSortOrder.Importance;
            SortAlphabetical.IsChecked = order == TaskSortOrder.Alphabetical;
        }

        private string EmptyMessage()
        {
            switch (_view.Kind)
            {
                case ViewKind.Important:
                    return "Tap the star on a task to mark it as important.";
                case ViewKind.Planned:
                    return "Tasks with due dates show up here.";
                default:
                    if (_list == null)
                    {
                        return AppServices.Auth.IsSignedIn ? "Getting your lists from Microsoft To Do\u2026" : "No lists yet.";
                    }

                    return "No tasks yet. Add one above.";
            }
        }

        private static TaskItemViewModel Build(TodoTask task, bool showListName, Dictionary<string, string> listNames, DateTime today)
        {
            string listName = null;
            if (showListName)
            {
                listNames.TryGetValue(task.ListLocalId ?? string.Empty, out listName);
            }

            return new TaskItemViewModel(task, listName, today);
        }

        private async void AddTask()
        {
            var title = AddBox.Text.Trim();
            if (title.Length == 0)
            {
                return;
            }

            string listId;
            if (_view.Kind == ViewKind.List)
            {
                listId = _list == null ? null : _list.LocalId;
            }
            else
            {
                var fallback = AppServices.Store.GetDefaultList();
                listId = fallback == null ? null : fallback.LocalId;
            }

            if (listId == null)
            {
                await Dialogs.ShowErrorAsync("There's no list to add the task to yet. Sync with Microsoft To Do first.");
                return;
            }

            AddBox.Text = string.Empty;
            await AppServices.Store.CreateTaskAsync(
                listId,
                title,
                _view.Kind == ViewKind.Important,
                _view.Kind == ViewKind.Planned ? DateTime.Today : (DateTime?)null);
        }

        private void OnAddBoxKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                AddTask();
            }
        }

        private void OnAddClick(object sender, RoutedEventArgs e)
        {
            AddTask();
        }

        private async void OnTaskCheckClick(object sender, RoutedEventArgs e)
        {
            var box = (CheckBox)sender;
            await AppServices.Store.SetTaskCompletedAsync((string)box.Tag, box.IsChecked == true);
        }

        private async void OnStarClick(object sender, RoutedEventArgs e)
        {
            var task = AppServices.Store.GetTask((string)((FrameworkElement)sender).Tag);
            if (task != null)
            {
                await AppServices.Store.SetTaskImportantAsync(task.LocalId, !task.IsImportant);
            }
        }

        private async void OnToggleCompletedMenuClick(object sender, RoutedEventArgs e)
        {
            var task = AppServices.Store.GetTask((string)((FrameworkElement)sender).Tag);
            if (task != null)
            {
                await AppServices.Store.SetTaskCompletedAsync(task.LocalId, !task.IsCompleted);
            }
        }

        private async void OnToggleImportantMenuClick(object sender, RoutedEventArgs e)
        {
            var task = AppServices.Store.GetTask((string)((FrameworkElement)sender).Tag);
            if (task != null)
            {
                await AppServices.Store.SetTaskImportantAsync(task.LocalId, !task.IsImportant);
            }
        }

        private async void OnDeleteTaskMenuClick(object sender, RoutedEventArgs e)
        {
            var task = AppServices.Store.GetTask((string)((FrameworkElement)sender).Tag);
            if (task != null && await Dialogs.ConfirmAsync("Delete task?", "\u201C" + task.Title + "\u201D will be permanently deleted.", "Delete"))
            {
                await AppServices.Store.DeleteTaskAsync(task.LocalId);
            }
        }

        private void OnItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is CompletedHeaderViewModel)
            {
                AppSettings.ShowCompleted = !AppSettings.ShowCompleted;
                Refresh();
                return;
            }

            var task = e.ClickedItem as TaskItemViewModel;
            if (task != null && ShellPage.Current != null)
            {
                ShellPage.Current.OpenTask(task.TaskId);
            }
        }

        private void OnSyncClick(object sender, RoutedEventArgs e)
        {
            var ignored = AppServices.Sync.SyncAsync();
        }

        private void OnSortClick(object sender, RoutedEventArgs e)
        {
            TaskSortOrder order;
            if (Enum.TryParse((string)((FrameworkElement)sender).Tag, out order))
            {
                AppSettings.SortOrder = order;
            }

            Refresh();
        }

        private void OnToggleCompletedClick(object sender, RoutedEventArgs e)
        {
            AppSettings.ShowCompleted = !AppSettings.ShowCompleted;
            Refresh();
        }

        private async void OnRenameListClick(object sender, RoutedEventArgs e)
        {
            if (_list == null)
            {
                return;
            }

            var name = await Dialogs.PromptAsync("Rename list", _list.DisplayName, "Save");
            if (name != null && name != _list.DisplayName)
            {
                await AppServices.Store.RenameListAsync(_list.LocalId, name);
            }
        }

        private async void OnDeleteListClick(object sender, RoutedEventArgs e)
        {
            if (_list == null)
            {
                return;
            }

            var list = _list;
            if (await Dialogs.ConfirmAsync("Delete list?", "\u201C" + list.DisplayName + "\u201D and all of its tasks will be permanently deleted.", "Delete"))
            {
                await AppServices.Store.DeleteListAsync(list.LocalId);
                if (ShellPage.Current != null)
                {
                    ShellPage.Current.ShowDefaultView();
                }
            }
        }
    }
}
