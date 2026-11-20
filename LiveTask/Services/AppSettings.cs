using LiveTask.Core;
using Windows.Storage;

namespace LiveTask.Services
{
    internal static class AppSettings
    {
        private static ApplicationDataContainer Values
        {
            get { return ApplicationData.Current.LocalSettings; }
        }

        public static TaskSortOrder SortOrder
        {
            get
            {
                object value;
                return Values.Values.TryGetValue("SortOrder", out value) && value is int ? (TaskSortOrder)(int)value : TaskSortOrder.Newest;
            }

            set { Values.Values["SortOrder"] = (int)value; }
        }

        public static bool ShowCompleted
        {
            get
            {
                object value;
                return !Values.Values.TryGetValue("ShowCompleted", out value) || !(value is bool) || (bool)value;
            }

            set { Values.Values["ShowCompleted"] = value; }
        }

        /// <summary>The last list or smart view the user opened.</summary>
        public static string LastView
        {
            get
            {
                object value;
                return Values.Values.TryGetValue("LastView", out value) ? value as string : null;
            }

            set { Values.Values["LastView"] = value; }
        }
    }
}
