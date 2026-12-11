using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LiveTask.Core;
using LiveTask.Core.Graph;
using Newtonsoft.Json.Linq;
using Windows.Security.Authentication.Web;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Security.Cryptography.DataProtection;
using Windows.Storage;

namespace LiveTask.Services
{
    /// <summary>
    /// Microsoft identity platform sign-in (authorization code + PKCE through the WebAuthenticationBroker).
    /// The refresh token is stored encrypted for the current user in the app's local folder.
    /// </summary>
    internal sealed class AuthService : ITokenProvider
    {
        private const string AccountFileName = "account.dat";
        private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(5);

        private readonly HttpClient _http;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private string _refreshToken;
        private string _accessToken;
        private DateTimeOffset _accessTokenExpiry;

        public AuthService(HttpClient http)
        {
            _http = http;
        }

        public bool IsSignedIn
        {
            get { return _refreshToken != null; }
        }

        public string UserName { get; private set; }

        /// <summary>Graph id of the signed-in user, used to detect a different account signing in.</summary>
        public string UserId { get; private set; }

        public async Task LoadAsync()
        {
            try
            {
                var file = await ApplicationData.Current.LocalFolder.TryGetItemAsync(AccountFileName) as StorageFile;
                if (file == null)
                {
                    return;
                }

                var protectedData = await FileIO.ReadBufferAsync(file);
                var clear = await new DataProtectionProvider().UnprotectAsync(protectedData);
                var json = JsonUtil.ParseObject(CryptographicBuffer.ConvertBinaryToString(BinaryStringEncoding.Utf8, clear));
                _refreshToken = JsonUtil.GetString(json, "refreshToken");
                UserName = JsonUtil.GetString(json, "userName");
                UserId = JsonUtil.GetString(json, "userId");
            }
            catch (Exception)
            {
                // Unreadable account data means the user has to sign in again.
                _refreshToken = null;
            }
        }

        /// <summary>Shows the Microsoft sign-in UI. Returns false if the user cancelled.</summary>
        public async Task<bool> SignInAsync()
        {
            if (!AppConfig.IsConfigured)
            {
                throw new InvalidOperationException("Set AppConfig.ClientId to your app registration's client ID (see README.md).");
            }

            var verifier = RandomBase64Url(32);
            var challenge = Base64Url(HashAlgorithmProvider.OpenAlgorithm(HashAlgorithmNames.Sha256)
                .HashData(CryptographicBuffer.ConvertStringToBinary(verifier, BinaryStringEncoding.Utf8)));
            var state = RandomBase64Url(16);

            var url = AppConfig.Authority + "authorize"
                + "?client_id=" + Uri.EscapeDataString(AppConfig.ClientId)
                + "&response_type=code"
                + "&response_mode=query"
                + "&redirect_uri=" + Uri.EscapeDataString(AppConfig.RedirectUri)
                + "&scope=" + Uri.EscapeDataString(AppConfig.Scopes)
                + "&state=" + state
                + "&code_challenge=" + challenge
                + "&code_challenge_method=S256"
                + "&prompt=select_account";

            var result = await WebAuthenticationBroker.AuthenticateAsync(WebAuthenticationOptions.None, new Uri(url), new Uri(AppConfig.RedirectUri));
            if (result.ResponseStatus == WebAuthenticationStatus.UserCancel)
            {
                return false;
            }

            if (result.ResponseStatus != WebAuthenticationStatus.Success)
            {
                throw new HttpRequestException("Couldn't reach the Microsoft sign-in page (error " + result.ResponseErrorDetail + ").");
            }

            var query = ParseQuery(new Uri(result.ResponseData).Query);
            string error;
            if (query.TryGetValue("error", out error))
            {
                string description;
                query.TryGetValue("error_description", out description);
                if (error == "access_denied")
                {
                    return false;
                }

                throw new InvalidOperationException(description ?? error);
            }

            string returnedState, code;
            if (!query.TryGetValue("state", out returnedState) || returnedState != state || !query.TryGetValue("code", out code))
            {
                throw new InvalidOperationException("The sign-in response was not valid.");
            }

            await _gate.WaitAsync();
            try
            {
                var tokens = await RequestTokenAsync(new Dictionary<string, string>
                {
                    { "grant_type", "authorization_code" },
                    { "code", code },
                    { "redirect_uri", AppConfig.RedirectUri },
                    { "code_verifier", verifier }
                });
                await ApplyTokensAsync(tokens);
            }
            finally
            {
                _gate.Release();
            }

            return true;
        }

        public async Task SetAccountAsync(string userId, string userName)
        {
            await _gate.WaitAsync();
            try
            {
                UserId = userId;
                UserName = userName;
                await SaveAsync();
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Forgets the tokens. The account id is kept unless <paramref name="forgetAccount"/> is set.</summary>
        public async Task SignOutAsync(bool forgetAccount = true)
        {
            await _gate.WaitAsync();
            try
            {
                _refreshToken = null;
                _accessToken = null;
                if (forgetAccount)
                {
                    UserId = null;
                    UserName = null;
                    var file = await ApplicationData.Current.LocalFolder.TryGetItemAsync(AccountFileName);
                    if (file != null)
                    {
                        await file.DeleteAsync();
                    }
                }
                else
                {
                    await SaveAsync();
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<string> GetAccessTokenAsync(bool forceRefresh)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_refreshToken == null)
                {
                    throw new AuthenticationRequiredException();
                }

                if (!forceRefresh && _accessToken != null && DateTimeOffset.UtcNow < _accessTokenExpiry)
                {
                    return _accessToken;
                }

                JObject tokens;
                try
                {
                    tokens = await RequestTokenAsync(new Dictionary<string, string>
                    {
                        { "grant_type", "refresh_token" },
                        { "refresh_token", _refreshToken }
                    }).ConfigureAwait(false);
                }
                catch (AuthenticationRequiredException)
                {
                    // The refresh token was revoked or expired; keep the cached data and account id so pending
                    // changes can still be uploaded after the user signs in again.
                    _refreshToken = null;
                    _accessToken = null;
                    await SaveAsync().ConfigureAwait(false);
                    throw;
                }

                await ApplyTokensAsync(tokens).ConfigureAwait(false);
                return _accessToken;
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<JObject> RequestTokenAsync(Dictionary<string, string> form)
        {
            form["client_id"] = AppConfig.ClientId;
            form["scope"] = AppConfig.Scopes;

            using (var response = await _http.PostAsync(AppConfig.Authority + "token", new FormUrlEncodedContent(form)).ConfigureAwait(false))
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                JObject json = null;
                try
                {
                    json = JsonUtil.ParseObject(body);
                }
                catch (Exception)
                {
                    // Handled below.
                }

                if (response.IsSuccessStatusCode && json != null && JsonUtil.GetString(json, "access_token") != null)
                {
                    return json;
                }

                var error = JsonUtil.GetString(json, "error");
                var description = JsonUtil.GetString(json, "error_description");
                if (error == "invalid_grant" || error == "interaction_required" || error == "consent_required" || error == "login_required")
                {
                    throw new AuthenticationRequiredException("Your Microsoft sign-in has expired. Sign in again to keep syncing.");
                }

                if ((int)response.StatusCode >= 500)
                {
                    throw new HttpRequestException("The Microsoft sign-in service is unavailable.");
                }

                throw new InvalidOperationException(description ?? ("Sign-in failed (" + (error ?? response.StatusCode.ToString()) + ")."));
            }
        }

        private async Task ApplyTokensAsync(JObject tokens)
        {
            _accessToken = JsonUtil.GetString(tokens, "access_token");
            int expiresIn;
            if (!int.TryParse(JsonUtil.GetString(tokens, "expires_in"), out expiresIn))
            {
                expiresIn = 3600;
            }

            _accessTokenExpiry = DateTimeOffset.UtcNow.AddSeconds(expiresIn) - ExpiryMargin;

            var refresh = JsonUtil.GetString(tokens, "refresh_token");
            if (refresh != null && refresh != _refreshToken)
            {
                _refreshToken = refresh;
                await SaveAsync().ConfigureAwait(false);
            }
        }

        private async Task SaveAsync()
        {
            var json = new JObject
            {
                ["refreshToken"] = _refreshToken,
                ["userName"] = UserName,
                ["userId"] = UserId
            };

            var clear = CryptographicBuffer.ConvertStringToBinary(json.ToString(), BinaryStringEncoding.Utf8);
            var protectedData = await new DataProtectionProvider("LOCAL=user").ProtectAsync(clear);
            var file = await ApplicationData.Current.LocalFolder.CreateFileAsync(AccountFileName, CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteBufferAsync(file, protectedData);
        }

        private static string RandomBase64Url(uint bytes)
        {
            return Base64Url(CryptographicBuffer.GenerateRandom(bytes));
        }

        private static string Base64Url(Windows.Storage.Streams.IBuffer buffer)
        {
            return CryptographicBuffer.EncodeToBase64String(buffer).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>();
            foreach (var pair in query.TrimStart('?').Split('&'))
            {
                if (pair.Length == 0)
                {
                    continue;
                }

                var index = pair.IndexOf('=');
                var key = Uri.UnescapeDataString((index < 0 ? pair : pair.Substring(0, index)).Replace('+', ' '));
                var value = index < 0 ? string.Empty : Uri.UnescapeDataString(pair.Substring(index + 1).Replace('+', ' '));
                result[key] = value;
            }

            return result;
        }
    }
}
