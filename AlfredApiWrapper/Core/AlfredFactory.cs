using System.Threading.Tasks;
using TagShelf.Alfred.ApiWrapper.Authentication;
using TagShelf.Alfred.ApiWrapper.Enumerations;
using TagShelf.Alfred.ApiWrapper.RealTime;

namespace TagShelf.Alfred.ApiWrapper.Core
{
    /// <summary>
    /// Factory class for creating instances of the Alfred class with various authentication strategies.
    /// </summary>
    public static class AlfredFactory
    {
        /// <summary>
        /// Creates an Alfred instance using OAuth authentication with provided user credentials.
        /// </summary>
        /// <param name="username">User's username for OAuth authentication.</param>
        /// <param name="password">User's password for OAuth authentication.</param>
        /// <param name="environment">The target environment for the API client. Defaults to Production.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the initialized Alfred instance.</returns>
        /// <remarks>
        /// The token is short-lived. The client remembers when it expires and signs in again by itself, shortly
        /// before that and whenever a request is refused with 401 (the request is then sent once more). The password is
        /// kept in memory only and is never logged.
        /// </remarks>
        public static Task<Alfred> CreateWithOAuthAsync(string username, string password, EnvironmentType environment = EnvironmentType.Production) =>
            CreateWithOAuthAsync(username, password, null, environment);

        /// <summary>
        /// Creates an Alfred instance using OAuth authentication with provided user credentials and a one-time code
        /// for an account with two-factor sign-in.
        /// </summary>
        /// <remarks>
        /// The token is short-lived. A one-time code can be used only once, so the SDK cannot sign in again by itself
        /// when the token expires: requests then fail with a 401 <see cref="ApiException"/> and the caller must create
        /// a new client with a fresh code. For long-lived processes use an API key.
        /// </remarks>
        public static Task<Alfred> CreateWithOAuthAsync(string username, string password, string otp, EnvironmentType environment = EnvironmentType.Production) =>
            AuthenticateAsync(new Alfred(environment), username, password, otp);

        internal static async Task<Alfred> AuthenticateAsync(Alfred alfred, string username, string password, string otp)
        {
            try
            {
                var authentication = new OAuthAuthentication(username, password, alfred.ApiClient);
                if (string.IsNullOrEmpty(otp))
                {
                    // Password sign-in: the client keeps itself signed in (see OAuthSession).
                    var session = new OAuthSession(authentication);
                    await session.StartAsync().ConfigureAwait(false);
                    alfred.ApiClient.Session = session;
                }
                else
                {
                    // A one-time code works once, so the SDK cannot sign in again by itself with it.
                    await authentication.AuthenticateAsync(otp).ConfigureAwait(false);
                }
                return alfred;
            }
            catch
            {
                alfred.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Creates an Alfred instance using an API key directly provided by the caller.
        /// </summary>
        /// <param name="apiKey">The API key for authentication.</param>
        /// <param name="environment">The target environment for the API client. Defaults to Production.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the initialized Alfred instance.</returns>
        public static async Task<Alfred> CreateWithApiKeyAsync(string apiKey, EnvironmentType environment = EnvironmentType.Production)
        {
            var alfred = new Alfred(environment);
            var apiKeyAuth = new ApiKeyAuthentication(apiKey, alfred.ApiClient);
            await apiKeyAuth.AuthenticateAsync();
            return alfred;
        }

        /// <summary>
        /// Asynchronously creates an instance of the Alfred class configured for HMAC authentication.
        /// </summary>
        /// <param name="secretKey">The secret key used for generating the HMAC signature.</param>
        /// <param name="apiKey">The API key associated with the user, involved in HMAC signature computation.</param>
        /// <param name="environment">Specifies the environment the Alfred client will target, defaulting to Production.</param>
        /// <returns>A task that represents the asynchronous operation, returning an initialized Alfred instance configured for HMAC authentication.</returns>
        /// <remarks>
        /// Every request the returned instance sends is signed on its own (see <see cref="HmacAuthentication"/>), so
        /// the machine's clock must be within five minutes of the server's.
        /// </remarks>
        public static Task<Alfred> CreateWithHmacAsync(string secretKey, string apiKey, EnvironmentType environment = EnvironmentType.Production)
        {
            var hmac = new HmacAuthentication(secretKey, apiKey);
            var alfred = new Alfred(environment);
            alfred.ApiClient.RequestSigner = hmac.SignAsync;
            return Task.FromResult(alfred);
        }

        /// <summary>
        /// Creates an Alfred instance using an API key retrieved from an environment variable.
        /// </summary>
        /// <param name="environment">The target environment for the API client. Defaults to Production.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains the initialized Alfred instance.</returns>
        public static async Task<Alfred> CreateWithApiKeyFromEnvironmentAsync(EnvironmentType environment = EnvironmentType.Production)
        {
            var alfred = new Alfred(environment);
            var apiKeyAuth = ApiKeyAuthentication.FromEnvironmentVariable(alfred.ApiClient);
            await apiKeyAuth.AuthenticateAsync();
            return alfred;
        }

        // Additional factory methods for other authentication strategies can be included here.

        /// <summary>
        /// Creates a standalone real-time client for consuming Alfred events over Socket.IO.
        /// </summary>
        /// <param name="apiKey">The API key used to authenticate the socket connection.</param>
        /// <param name="environment">The target environment. Determines the default server URL. Defaults to Production.</param>
        /// <param name="options">Optional client options. When <c>null</c>, defaults are used.</param>
        /// <returns>An unconnected <see cref="AlfredRealTimeClient"/>. Register handlers, then call <see cref="AlfredRealTimeClient.ConnectAsync"/>.</returns>
        /// <remarks>
        /// This method performs no I/O; the connection is established explicitly via
        /// <see cref="AlfredRealTimeClient.ConnectAsync"/>, which is why it is not asynchronous.
        /// </remarks>
        public static AlfredRealTimeClient CreateRealTimeClient(string apiKey, EnvironmentType environment = EnvironmentType.Production, RealTimeOptions options = null)
        {
            return new AlfredRealTimeClient(apiKey, environment, options);
        }
    }
}
