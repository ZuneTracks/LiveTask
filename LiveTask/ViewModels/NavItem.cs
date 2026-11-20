namespace LiveTask.ViewModels
{
    public sealed class NavItem : ListEntry
    {
        private readonly string _key;
        private string _title;
        private string _glyph;
        private int _count;

        public NavItem(string key, string title, string glyph, int count)
        {
            _key = key;
            _title = title;
            _glyph = glyph;
            _count = count;
        }

        public override string Key
        {
            get { return _key; }
        }

        public string Title
        {
            get { return _title; }
            private set { Set(ref _title, value); }
        }

        public string Glyph
        {
            get { return _glyph; }
            private set { Set(ref _glyph, value); }
        }

        public int Count
        {
            get { return _count; }
            private set
            {
                if (Set(ref _count, value))
                {
                    OnPropertyChanged(nameof(CountText));
                }
            }
        }

        public string CountText
        {
            get { return _count > 0 ? _count.ToString() : string.Empty; }
        }

        public override void UpdateFrom(ListEntry other)
        {
            var item = (NavItem)other;
            Title = item.Title;
            Glyph = item.Glyph;
            Count = item.Count;
        }
    }
}
