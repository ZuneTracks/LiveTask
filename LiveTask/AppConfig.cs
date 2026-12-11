namespace LiveTask
{
    internal static class AppConfig
    {
        private const string Placeholder = "YOUR-CLIENT-ID";

        /// <summary>Application (client) ID of your Microsoft Entra app registration. See README.md.</summary>
        public const string ClientId = Placeholder;

        /// <summary>Must be registered under "Mobile and desktop applications" in the app registration.</summary>
        public const string RedirectUri = "https://login.microsoftonline.com/common/oauth2/nativeclient";

        public const string Authority = "https://login.microsoftonline.com/common/oauth2/v2.0/";

        public const string Scopes = "offline_access User.Read Tasks.ReadWrite";

        public static bool IsConfigured
        {
            get { return !string.IsNullOrWhiteSpace(ClientId) && ClientId != Placeholder; }
        }
    }
}
