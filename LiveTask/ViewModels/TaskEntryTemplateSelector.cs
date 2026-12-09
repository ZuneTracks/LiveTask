using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace LiveTask.ViewModels
{
    public sealed class TaskEntryTemplateSelector : DataTemplateSelector
    {
        public DataTemplate TaskTemplate { get; set; }

        public DataTemplate HeaderTemplate { get; set; }

        protected override DataTemplate SelectTemplateCore(object item)
        {
            return item is CompletedHeaderViewModel ? HeaderTemplate : TaskTemplate;
        }

        protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
        {
            return SelectTemplateCore(item);
        }
    }
}
