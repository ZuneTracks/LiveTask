using System;
using System.Threading.Tasks;

namespace LiveTask.Core.Graph
{
    public interface ITokenProvider
    {
        /// <summary>Returns a Graph access token. Throws <see cref="AuthenticationRequiredException"/> when the user must sign in.</summary>
        Task<string> GetAccessTokenAsync(bool forceRefresh);
    }

    public sealed class AuthenticationRequiredException : Exception
    {
        public AuthenticationRequiredException()
            : base("Sign in to Microsoft to sync your tasks.")
        {
        }

        public AuthenticationRequiredException(string message)
            : base(message)
        {
        }
    }
}
