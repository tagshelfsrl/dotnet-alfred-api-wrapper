using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TagShelf.Alfred.ApiWrapper.Core;

namespace TagShelf.Alfred.ApiWrapper.Authentication
{
    /// <summary>
    /// Handles OAuth 2.0 authentication by exchanging user credentials for an access token.
    /// </summary>
    public class OAuthAuthentication
    {
        private readonly string _username;
        private readonly string _password;
        private readonly HttpApiClient _apiClient;

        /// <summary>
        /// Initializes a new instance of the OAuthAuthentication class.
        /// </summary>
        /// <param name="username">The user's username.</param>
        /// <param name="password">The user's password.</param>
        /// <param name="apiClient">The HttpApiClient used for making HTTP requests.</param>
        public OAuthAuthentication(string username, string password, HttpApiClient apiClient)
        {
            _username = username ?? throw new ArgumentNullException(nameof(username));
            _password = password ?? throw new ArgumentNullException(nameof(password));
            _apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
        }

        /// <summary>
        /// Asynchronously authenticates the user and sets the authorization header for subsequent requests.
        /// </summary>
        public Task AuthenticateAsync() => AuthenticateAsync(null);

        public async Task AuthenticateAsync(string otp)
        {
            var tokenResponse = await ExchangeAsync(otp).ConfigureAwait(false);
            _apiClient.AddOrUpdateHeader("Authorization", $"Bearer {tokenResponse.AccessToken}");
        }

        /// <summary>
        /// Exchanges the credentials for a token at the token endpoint. Sets nothing on the client.
        /// </summary>
        internal async Task<TokenResponse> ExchangeAsync(string otp)
        {
            var fields = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("grant_type", "password"),
                new KeyValuePair<string, string>("username", _username),
                new KeyValuePair<string, string>("password", _password),
            };
            if (!string.IsNullOrEmpty(otp)) fields.Add(new KeyValuePair<string, string>("otp", otp));

            try
            {
                using (var content = new FormUrlEncodedContent(fields))
                {
                    var tokenResponse = await _apiClient.PostTokenAsync<TokenResponse>("/token", content).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(tokenResponse?.AccessToken))
                        throw new InvalidOperationException("The authentication response did not include an access token.");
                    return tokenResponse;
                }
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException("Error parsing the authentication response.", ex);
            }
        }

        internal class TokenResponse
        {
            [JsonProperty("access_token")]
            public string AccessToken { get; set; }

            /// <summary>Lifetime of the token in seconds, as the token endpoint reports it; 0 when absent.</summary>
            [JsonProperty("expires_in")]
            public long ExpiresIn { get; set; }
        }
    }
}
