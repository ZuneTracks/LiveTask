namespace LiveTask.ViewModels
{
    public enum ViewKind
    {
        List,
        Important,
        Planned
    }

    /// <summary>Identifies what a tasks page shows; round-trips through a string navigation parameter.</summary>
    public sealed class ViewKey
    {
        public const string ImportantKey = "smart:important";
        public const string PlannedKey = "smart:planned";

        private ViewKey(ViewKind kind, string listId)
        {
            Kind = kind;
            ListId = listId;
        }

        public ViewKind Kind { get; }

        /// <summary>Local id of the list for <see cref="ViewKind.List"/>.</summary>
        public string ListId { get; }

        public static ViewKey Parse(string key)
        {
            if (key == ImportantKey)
            {
                return new ViewKey(ViewKind.Important, null);
            }

            if (key == PlannedKey)
            {
                return new ViewKey(ViewKind.Planned, null);
            }

            return new ViewKey(ViewKind.List, key);
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case ViewKind.Important:
                    return ImportantKey;
                case ViewKind.Planned:
                    return PlannedKey;
                default:
                    return ListId;
            }
        }
    }
}
