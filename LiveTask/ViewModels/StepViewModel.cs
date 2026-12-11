using LiveTask.Core.Models;
using Windows.UI.Text;

namespace LiveTask.ViewModels
{
    public sealed class StepViewModel : ListEntry
    {
        private readonly string _itemId;
        private string _displayName;
        private bool _isChecked;

        public StepViewModel(ChecklistItem item)
        {
            _itemId = item.LocalId;
            _displayName = item.DisplayName;
            _isChecked = item.IsChecked;
        }

        public override string Key
        {
            get { return _itemId; }
        }

        public string ItemId
        {
            get { return _itemId; }
        }

        public string DisplayName
        {
            get { return _displayName; }
            private set { Set(ref _displayName, value); }
        }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (Set(ref _isChecked, value))
                {
                    OnPropertyChanged(nameof(Decorations));
                }
            }
        }

        public TextDecorations Decorations
        {
            get { return _isChecked ? TextDecorations.Strikethrough : TextDecorations.None; }
        }

        public override void UpdateFrom(ListEntry other)
        {
            var step = (StepViewModel)other;
            DisplayName = step.DisplayName;
            IsChecked = step.IsChecked;
        }
    }
}
