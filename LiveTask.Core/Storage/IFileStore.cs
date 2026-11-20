using System.Threading.Tasks;

namespace LiveTask.Core.Storage
{
    /// <summary>Minimal app-local file access, implemented per platform.</summary>
    public interface IFileStore
    {
        /// <summary>Returns null if the file does not exist.</summary>
        Task<string> ReadTextAsync(string name);

        /// <summary>Writes the file, replacing any existing content.</summary>
        Task WriteTextAsync(string name, string content);

        Task DeleteAsync(string name);
    }
}
