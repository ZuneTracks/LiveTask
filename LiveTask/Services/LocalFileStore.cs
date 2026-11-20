using System;
using System.Threading.Tasks;
using LiveTask.Core.Storage;
using Windows.Storage;

namespace LiveTask.Services
{
    internal sealed class LocalFileStore : IFileStore
    {
        private readonly StorageFolder _folder = ApplicationData.Current.LocalFolder;

        public async Task<string> ReadTextAsync(string name)
        {
            var file = await _folder.TryGetItemAsync(name) as StorageFile;
            return file == null ? null : await FileIO.ReadTextAsync(file);
        }

        public async Task WriteTextAsync(string name, string content)
        {
            // Write then rename so a crash mid-write never leaves a truncated cache.
            var temp = await _folder.CreateFileAsync(name + ".tmp", CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteTextAsync(temp, content);
            await temp.RenameAsync(name, NameCollisionOption.ReplaceExisting);
        }

        public async Task DeleteAsync(string name)
        {
            var item = await _folder.TryGetItemAsync(name);
            if (item != null)
            {
                await item.DeleteAsync();
            }
        }
    }
}
