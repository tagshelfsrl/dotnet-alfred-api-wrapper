using System;
using System.Threading.Tasks;

namespace TagShelf.Alfred.ApiWrapper.Authentication
{
    /// <summary>
    /// Keeps a client signed in with a user name and password. It remembers when the token expires, signs in again
    /// shortly before that, and signs in again when a request is refused with 401. All requests that need a new
    /// token share one sign-in. The password lives only in memory, inside <see cref="OAuthAuthentication"/>, and is
    /// never logged.
    /// </summary>
    internal sealed class OAuthSession
    {
        private static readonly TimeSpan MaxSafetyMargin = TimeSpan.FromSeconds(60);

        private readonly OAuthAuthentication _authentication;
        private readonly object _gate = new object();
        private TaskCompletionSource<bool> _signIn;
        private string _token;
        private DateTime? _refreshAt;

        /// <summary>The clock; replaced in tests.</summary>
        internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

        internal OAuthSession(OAuthAuthentication authentication)
        {
            _authentication = authentication ?? throw new ArgumentNullException(nameof(authentication));
        }

        /// <summary>The token currently in use, or <c>null</c> before the first sign-in.</summary>
        internal string CurrentToken
        {
            get { lock (_gate) return _token; }
        }

        /// <summary>Signs in for the first time. Failures reach the caller.</summary>
        internal Task StartAsync() => SignInAsync(() => true);

        /// <summary>
        /// Returns the token to use for a request, signing in again first when it is about to expire. If that sign-in
        /// fails, the current token is returned: it may still be valid, and a 401 will trigger another attempt.
        /// </summary>
        internal async Task<string> GetFreshTokenAsync()
        {
            if (NeedsRefresh())
            {
                try
                {
                    await SignInAsync(NeedsRefresh).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Keep the current token; see the summary.
                }
            }
            return CurrentToken;
        }

        /// <summary>
        /// Signs in again after a request using <paramref name="rejectedToken"/> was answered 401. When another request
        /// has already replaced that token, no new sign-in happens. Returns <c>true</c> when a token other than the
        /// rejected one is now available.
        /// </summary>
        internal async Task<bool> RefreshAfterRejectionAsync(string rejectedToken)
        {
            await SignInAsync(() => string.Equals(_token, rejectedToken, StringComparison.Ordinal)).ConfigureAwait(false);
            return !string.Equals(CurrentToken, rejectedToken, StringComparison.Ordinal);
        }

        private bool NeedsRefresh()
        {
            lock (_gate)
            {
                return _refreshAt.HasValue && UtcNow() >= _refreshAt.Value;
            }
        }

        /// <summary>
        /// Runs one sign-in for everyone who needs it right now. <paramref name="stillNeeded"/> is checked under the
        /// lock, so a caller that arrives after another caller finished does not sign in a second time.
        /// </summary>
        private async Task SignInAsync(Func<bool> stillNeeded)
        {
            TaskCompletionSource<bool> mine = null;
            Task wait;
            lock (_gate)
            {
                if (_signIn != null)
                {
                    wait = _signIn.Task;
                }
                else if (!stillNeeded())
                {
                    return;
                }
                else
                {
                    mine = _signIn = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    wait = mine.Task;
                }
            }

            if (mine != null)
            {
                try
                {
                    var response = await _authentication.ExchangeAsync(null).ConfigureAwait(false);
                    lock (_gate)
                    {
                        _token = response.AccessToken;
                        _refreshAt = response.ExpiresIn > 0 ? UtcNow() + LifetimeMinusMargin(TimeSpan.FromSeconds(response.ExpiresIn)) : (DateTime?)null;
                        _signIn = null;
                    }
                    mine.SetResult(true);
                }
                catch (Exception ex)
                {
                    lock (_gate) _signIn = null;
                    mine.SetException(ex);
                }
            }

            await wait.ConfigureAwait(false);
        }

        /// <summary>A small safety margin: a tenth of the lifetime, at most a minute.</summary>
        private static TimeSpan LifetimeMinusMargin(TimeSpan lifetime)
        {
            var margin = TimeSpan.FromTicks(lifetime.Ticks / 10);
            if (margin > MaxSafetyMargin) margin = MaxSafetyMargin;
            return lifetime - margin;
        }
    }
}
