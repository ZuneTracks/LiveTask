using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace LiveTask.ViewModels
{
    /// <summary>A keyed row that can be updated in place, so refreshes don't rebuild (and flicker) whole lists.</summary>
    public abstract class ListEntry : ObservableObject
    {
        public abstract string Key { get; }

        /// <summary>Copies display state from a freshly built entry with the same key.</summary>
        public abstract void UpdateFrom(ListEntry other);

        /// <summary>Makes <paramref name="target"/> match <paramref name="desired"/>, reusing existing entries by key.</summary>
        public static void Reconcile<T>(ObservableCollection<T> target, IList<T> desired) where T : ListEntry
        {
            for (var i = 0; i < desired.Count; i++)
            {
                var wanted = desired[i];
                var found = -1;
                for (var j = i; j < target.Count; j++)
                {
                    if (target[j].Key == wanted.Key && target[j].GetType() == wanted.GetType())
                    {
                        found = j;
                        break;
                    }
                }

                if (found < 0)
                {
                    target.Insert(i, wanted);
                    continue;
                }

                if (found != i)
                {
                    target.Move(found, i);
                }

                target[i].UpdateFrom(wanted);
            }

            while (target.Count > desired.Count)
            {
                target.RemoveAt(target.Count - 1);
            }
        }
    }
}
