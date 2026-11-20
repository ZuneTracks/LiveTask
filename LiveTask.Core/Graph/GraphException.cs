using System;
using Newtonsoft.Json.Linq;

namespace LiveTask.Core.Graph
{
    public sealed class GraphException : Exception
    {
        public GraphException(int statusCode, string code, string message)
            : base(string.IsNullOrEmpty(message) ? "Microsoft Graph returned HTTP " + statusCode + "." : message)
        {
            StatusCode = statusCode;
            Code = code;
        }

        public int StatusCode { get; }

        public string Code { get; }

        /// <summary>True when retrying the same request later cannot succeed.</summary>
        public bool IsPermanent => StatusCode >= 400 && StatusCode < 500 && StatusCode != 401 && StatusCode != 408 && StatusCode != 429;

        public static GraphException FromResponse(int statusCode, string body)
        {
            string code = null;
            string message = null;
            try
            {
                var error = JsonUtil.ParseObject(body)?["error"] as JObject;
                code = JsonUtil.GetString(error, "code");
                message = JsonUtil.GetString(error, "message");
            }
            catch (Exception)
            {
                // Not a Graph error payload.
            }

            return new GraphException(statusCode, code, message);
        }
    }
}
