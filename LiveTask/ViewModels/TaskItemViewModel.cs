using System;
using LiveTask.Core.Models;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace LiveTask.ViewModels
{
    public sealed class TaskItemViewModel : ListEntry
    {
        private readonly string _taskId;
        private string _title;
        private bool _isCompleted;
        private bool _isImportant;
        private string _dueText;
        private bool _isOverdue;
        private string _details;

        public TaskItemViewModel(TodoTask task, string listName, DateTime today)
        {
            _taskId = task.LocalId;
            _title = task.Title;
            _isCompleted = task.IsCompleted;
            _isImportant = task.IsImportant;
            _dueText = task.DueDate.HasValue ? Formatting.DueText(task.DueDate.Value, today) : string.Empty;
            _isOverdue = Formatting.IsOverdue(task, today);
            _details = Formatting.Details(task, listName, today);
        }

        public override string Key
        {
            get { return _taskId; }
        }

        public string TaskId
        {
            get { return _taskId; }
        }

        public string Title
        {
            get { return _title; }
            private set { Set(ref _title, value); }
        }

        public bool IsCompleted
        {
            get { return _isCompleted; }
            set
            {
                if (Set(ref _isCompleted, value))
                {
                    OnPropertyChanged(nameof(TitleDecorations));
                    OnPropertyChanged(nameof(TitleOpacity));
                }
            }
        }

        public bool IsImportant
        {
            get { return _isImportant; }
            set
            {
                if (Set(ref _isImportant, value))
                {
                    OnPropertyChanged(nameof(StarGlyph));
                    OnPropertyChanged(nameof(StarBrush));
                }
            }
        }

        public string DueText
        {
            get { return _dueText; }
            private set
            {
                if (Set(ref _dueText, value))
                {
                    OnPropertyChanged(nameof(DueVisibility));
                    OnPropertyChanged(nameof(MetaVisibility));
                }
            }
        }

        public bool IsOverdue
        {
            get { return _isOverdue; }
            private set
            {
                if (Set(ref _isOverdue, value))
                {
                    OnPropertyChanged(nameof(DueBrush));
                }
            }
        }

        public string Details
        {
            get { return _details; }
            private set
            {
                if (Set(ref _details, value))
                {
                    OnPropertyChanged(nameof(DetailsVisibility));
                    OnPropertyChanged(nameof(MetaVisibility));
                    OnPropertyChanged(nameof(SeparatorVisibility));
                }
            }
        }

        public TextDecorations TitleDecorations
        {
            get { return _isCompleted ? TextDecorations.Strikethrough : TextDecorations.None; }
        }

        public double TitleOpacity
        {
            get { return _isCompleted ? 0.6 : 1.0; }
        }

        public string StarGlyph
        {
            get { return Formatting.StarGlyph(_isImportant); }
        }

        public Brush StarBrush
        {
            get { return Formatting.StarBrush(_isImportant); }
        }

        public Brush DueBrush
        {
            get { return Formatting.DueBrush(_isOverdue); }
        }

        public Visibility DueVisibility
        {
            get { return string.IsNullOrEmpty(_dueText) ? Visibility.Collapsed : Visibility.Visible; }
        }

        public Visibility DetailsVisibility
        {
            get { return string.IsNullOrEmpty(_details) ? Visibility.Collapsed : Visibility.Visible; }
        }

        public Visibility SeparatorVisibility
        {
            get { return string.IsNullOrEmpty(_details) || string.IsNullOrEmpty(_dueText) ? Visibility.Collapsed : Visibility.Visible; }
        }

        public Visibility MetaVisibility
        {
            get { return string.IsNullOrEmpty(_details) && string.IsNullOrEmpty(_dueText) ? Visibility.Collapsed : Visibility.Visible; }
        }

        public override void UpdateFrom(ListEntry other)
        {
            var item = (TaskItemViewModel)other;
            Title = item.Title;
            IsCompleted = item.IsCompleted;
            IsImportant = item.IsImportant;
            DueText = item.DueText;
            IsOverdue = item.IsOverdue;
            Details = item.Details;
            OnPropertyChanged(nameof(SeparatorVisibility));
        }
    }

    /// <summary>The "Completed (n)" row that expands or collapses completed tasks.</summary>
    public sealed class CompletedHeaderViewModel : ListEntry
    {
        private int _count;
        private bool _isExpanded;

        public CompletedHeaderViewModel(int count, bool isExpanded)
        {
            _count = count;
            _isExpanded = isExpanded;
        }

        public override string Key
        {
            get { return "header:completed"; }
        }

        public string Text
        {
            get { return "Completed (" + _count + ")"; }
        }

        public string ChevronGlyph
        {
            get { return _isExpanded ? "\uE70D" : "\uE76C"; }
        }

        public override void UpdateFrom(ListEntry other)
        {
            var header = (CompletedHeaderViewModel)other;
            Set(ref _count, header._count, nameof(Text));
            Set(ref _isExpanded, header._isExpanded, nameof(ChevronGlyph));
        }
    }
}
