using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TagShelf.Alfred.ApiWrapper.Authentication;

namespace TagShelf.Alfred.ApiWrapper.Core
{
    /// <summary>
    /// Encapsulates HTTP communication logic using HttpClient.
    /// </summary>
    public class HttpApiClient : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _clientIdentifier;

        /// <summary>
        /// Initializes a new instance of the HttpApiClient class.
        /// </summary>
        public HttpApiClient() : this(new HttpClientHandler())
        {
        }

        /// <summary>
        /// Initializes a new instance of the HttpApiClient class using the supplied message handler.
        /// Intended for testing, where a fake handler supplies canned responses in place of the network.
        /// </summary>
        /// <param name="handler">The message handler that processes outgoing requests.</param>
        internal HttpApiClient(HttpMessageHandler handler)
        {
            _httpClient = new HttpClient(handler);
            _clientIdentifier = Guid.NewGuid().ToString(); // Unique identifier for this client instance
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"dotnet-alfred-api-wrapper/{_clientIdentifier}");
        }

        /// <summary>
        /// Sets the base address of the URI used by HttpClient instances.
        /// </summary>
        /// <param name="baseAddress">The base address of the URI.</param>
        public void SetBaseAddress(string baseAddress)
        {
            _httpClient.BaseAddress = new Uri(baseAddress);
            // _httpClient.DefaultRequestHeaders.Add("Content-Type", "application/json");
        }

        /// <summary>
        /// Gets the configured base address, or <c>null</c> if none has been set. For testing.
        /// </summary>
        internal Uri BaseAddress => _httpClient.BaseAddress;

        /// <summary>
        /// Returns the value(s) of a default request header, or <c>null</c> when absent. For testing.
        /// </summary>
        /// <param name="name">The header name.</param>
        internal string GetDefaultHeaderValue(string name)
        {
            return _httpClient.DefaultRequestHeaders.TryGetValues(name, out var values)
                ? string.Join(",", values)
                : null;
        }

        /// <summary>
        /// Signs each outgoing request just before it is sent (used by HMAC authentication, where every request
        /// carries its own signature). The request's URI is already absolute when the signer runs.
        /// </summary>
        internal Func<HttpRequestMessage, Task> RequestSigner { get; set; }

        /// <summary>
        /// Keeps a username-and-password session alive: signs in again shortly before the token expires and when
        /// a request is refused with 401. <c>null</c> (the default, and always the case for API key and HMAC
        /// clients) leaves every request exactly as the caller built it.
        /// </summary>
        internal OAuthSession Session { get; set; }

        /// <summary>
        /// Resolves the request's URI against the base address, as HttpClient would, then applies the
        /// <see cref="RequestSigner"/> when one is set. With a <see cref="Session"/>, first makes sure the token is
        /// fresh and stamps it on the request.
        /// </summary>
        /// <returns>The bearer token the request carries, or <c>null</c> when it carries none from a session.</returns>
        private async Task<string> PrepareAsync(HttpRequestMessage request, OAuthSession session = null)
        {
            string token = null;
            if (session != null)
            {
                token = await session.GetFreshTokenAsync().ConfigureAwait(false);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            if (RequestSigner == null)
            {
                return token;
            }
            if (!request.RequestUri.IsAbsoluteUri && _httpClient.BaseAddress != null)
            {
                request.RequestUri = new Uri(_httpClient.BaseAddress, request.RequestUri);
            }
            await RequestSigner(request).ConfigureAwait(false);
            return token;
        }

        /// <summary>
        /// Sends a request. When the client has a session and the answer is 401, signs in again and sends the request
        /// one more time (never more). A request whose body cannot be sent twice is not resent: its 401 is returned.
        /// </summary>
        private async Task<HttpResponseMessage> SendWithSessionAsync(HttpRequestMessage request, HttpCompletionOption completion, bool authenticated)
        {
            var session = authenticated ? Session : null;
            var replay = session == null ? null : await RequestReplay.CaptureAsync(request).ConfigureAwait(false);
            var token = await PrepareAsync(request, session).ConfigureAwait(false);
            var response = await _httpClient.SendAsync(request, completion).ConfigureAwait(false);
            if (session == null || replay == null || response.StatusCode != HttpStatusCode.Unauthorized)
            {
                return response;
            }

            // A streaming response keeps its connection until the body is read. Read the (small) error body now so
            // the connection is free for the sign-in, and the response can still be returned if the sign-in fails.
            if (response.Content != null)
            {
                try
                {
                    await response.Content.LoadIntoBufferAsync().ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Keep going with what was received.
                }
            }

            try
            {
                if (!await session.RefreshAfterRejectionAsync(token).ConfigureAwait(false))
                {
                    return response;
                }
            }
            catch (Exception)
            {
                // The new sign-in failed; the caller gets the 401 the request actually received.
                return response;
            }

            var retry = replay.Build();
            if (retry == null)
            {
                return response;
            }
            try
            {
                await PrepareAsync(retry, session).ConfigureAwait(false);
                var second = await _httpClient.SendAsync(retry, completion).ConfigureAwait(false);
                response.Dispose();
                return second;
            }
            catch (ObjectDisposedException)
            {
                // The upload source was closed by the first attempt: surface the original 401.
                return response;
            }
        }

        /// <summary>
        /// Allows external entities to add or update an HTTP header for subsequent requests.
        /// </summary>
        /// <param name="name">The name of the header.</param>
        /// <param name="value">The value of the header.</param>
        public void AddOrUpdateHeader(string name, string value)
        {
            if (_httpClient.DefaultRequestHeaders.Contains(name))
            {
                _httpClient.DefaultRequestHeaders.Remove(name);
            }
            _httpClient.DefaultRequestHeaders.Add(name, value);
        }

        /// <summary>
        /// Sends a POST request to the specified Uri as an asynchronous operation and deserializes the JSON response.
        /// This method ensures that an empty content request is still sent with a Content-Type of application/json.
        /// </summary>
        /// <typeparam name="TResult">The type of the deserialized result.</typeparam>
        /// <param name="uri">The Uri the request is sent to.</param>
        /// <param name="content">The HTTP request content sent to the server, or null if no content is being sent.</param>
        /// <returns>A task that represents the asynchronous operation, containing the deserialized response.</returns>
        public Task<TResult> PostAsync<TResult>(string uri, HttpContent content = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, uri)
            {
                // Use an empty StringContent with application/json type if no content is provided.
                Content = content ?? new StringContent(string.Empty, Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return SendAsync<TResult>(request);
        }

        /// <summary>
        /// Posts to the token endpoint. The request neither waits for nor triggers a session sign-in, because it is
        /// the sign-in.
        /// </summary>
        internal Task<TResult> PostTokenAsync<TResult>(string uri, HttpContent content)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return SendAsync<TResult>(request, false);
        }

        /// <summary>
        /// Sends a PATCH request to the specified Uri as an asynchronous operation and deserializes the JSON response.
        /// This method ensures that an empty content request is still sent with a Content-Type of application/json.
        /// </summary>
        /// <typeparam name="TResult">The type of the deserialized result.</typeparam>
        /// <param name="uri">The Uri the request is sent to.</param>
        /// <param name="content">The HTTP request content sent to the server, or null if no content is being sent.</param>
        /// <returns>A task that represents the asynchronous operation, containing the deserialized response.</returns>
        public Task<TResult> PatchAsync<TResult>(string uri, HttpContent content = null)
        {
            // HttpMethod.Patch is unavailable on net472/netstandard2.0, so construct it explicitly.
            var request = new HttpRequestMessage(new HttpMethod("PATCH"), uri)
            {
                Content = content ?? new StringContent(string.Empty, Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return SendAsync<TResult>(request);
        }

        /// <summary>
        /// Helper method to easily create and send a GET request.
        /// </summary>
        /// <typeparam name="TResult">The expected type of the response object.</typeparam>
        /// <param name="uri">The URI the request is sent to.</param>
        /// <returns>The deserialized response object.</returns>
        public Task<TResult> GetAsync<TResult>(string uri)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return SendAsync<TResult>(request);
        }

        /// <summary>
        /// Sends a DELETE request to the specified Uri as an asynchronous operation and deserializes the JSON response.
        /// An empty response body yields the default value of <typeparamref name="TResult"/>.
        /// </summary>
        /// <typeparam name="TResult">The type of the deserialized result.</typeparam>
        /// <param name="uri">The Uri the request is sent to.</param>
        /// <returns>A task that represents the asynchronous operation, containing the deserialized response.</returns>
        public Task<TResult> DeleteAsync<TResult>(string uri)
        {
            var request = new HttpRequestMessage(HttpMethod.Delete, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return SendAsync<TResult>(request);
        }

        /// <summary>
        /// Fetches the response for a file download request without deserializing the content, allowing direct access to the byte stream.
        /// </summary>
        /// <param name="uri">The URI the request is sent to.</param>
        /// <returns>A task that represents the asynchronous operation, containing the raw HTTP response.</returns>
        public async Task<HttpResponseMessage> GetFileAsync(string uri)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*")); // Accept any content type
            var response = await SendWithSessionAsync(request, HttpCompletionOption.ResponseHeadersRead, true).ConfigureAwait(false);
            try
            {
                response.EnsureSuccessStatusCode();
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }


        public void Dispose() => _httpClient.Dispose();

        internal async Task<TResult> PostJsonAsync<TResult>(string uri, object value)
        {
            var json = JsonConvert.SerializeObject(value, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
            using (var body = new StringContent(json, Encoding.UTF8, "application/json"))
                return await PostAsync<TResult>(uri, body).ConfigureAwait(false);
        }

        /// <summary>
        /// Sends an HTTP request as an asynchronous operation and deserializes the JSON response to a specified type.
        /// Handles non-2xx responses by attempting to deserialize the error response and throwing a detailed exception.
        /// </summary>
        /// <typeparam name="TResult">The type of the deserialized result.</typeparam>
        /// <param name="request">The HTTP request message to send.</param>
        /// <returns>A task that represents the asynchronous operation, containing the deserialized response.</returns>
        /// <exception cref="ApiException">Thrown when the response indicates an error.</exception>
        private async Task<TResult> SendAsync<TResult>(HttpRequestMessage request, bool authenticated = true)
        {
            var originalContent = request.Content;
            HttpResponseMessage response = null;
            try
            {
                response = await SendWithSessionAsync(request, HttpCompletionOption.ResponseContentRead, authenticated).ConfigureAwait(false);
                var body = await ReadResponseBodyAsync(response.Content).ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                {
                    return body.Length == 0 ? default(TResult) : JsonConvert.DeserializeObject<TResult>(body);
                }

                var errorResult = ParseError(body);
                throw new ApiException(errorResult.Error, errorResult.Message, response.StatusCode, body)
                {
                    RetryAfter = response.Headers.RetryAfter
                };
            }
            catch (HttpRequestException ex)
            {
                throw new ApiException("Network error", ex.Message, null, null, ex);
            }
            finally
            {
                response?.Dispose();
                if (!ReferenceEquals(request.Content, originalContent)) request.Content.Dispose();
            }
        }

        internal static Task<string> ReadResponseBodyAsync(HttpContent content) =>
            content == null ? Task.FromResult(string.Empty) : content.ReadAsStringAsync();

        /// <summary>
        /// Reads an error response body. The API answers errors in several shapes: an object with
        /// <c>error</c>/<c>message</c>, a bare JSON string (for example a 409 from reprocess), or no body
        /// at all (for example most 404s). Every shape yields a result rather than an exception, so the
        /// caller always receives an <see cref="ApiException"/> carrying the status code.
        /// </summary>
        /// <param name="body">The raw response body.</param>
        /// <returns>The parsed error; fields are null when the body does not carry them.</returns>
        internal static ErrorResult ParseError(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return new ErrorResult();
            }

            try
            {
                var token = JToken.Parse(body);
                if (token.Type == JTokenType.Object)
                {
                    return token.ToObject<ErrorResult>();
                }
                if (token.Type == JTokenType.String)
                {
                    return new ErrorResult { Message = token.Value<string>() };
                }
            }
            catch (JsonException)
            {
                // Not JSON (for example an HTML error page): fall through and keep the raw text.
            }

            return new ErrorResult { Message = body };
        }

        /// <summary>
        /// What is needed to send a request a second time: the method, address and headers, and a body that can be
        /// sent again. Captured before the first send; absent (<c>null</c>) when the body cannot be sent again.
        /// </summary>
        private sealed class RequestReplay
        {
            private readonly List<KeyValuePair<string, IEnumerable<string>>> _headers = new List<KeyValuePair<string, IEnumerable<string>>>();
            private HttpMethod _method;
            private Uri _uri;
            private Version _version;
            private HttpContent _original;
            private byte[] _bytes;
            private HttpContent _reusable;

            /// <summary>
            /// Bodies the SDK builds are of three kinds: none (GET, DELETE), in-memory text or bytes (JSON, forms), and
            /// a multipart file form. Text and bytes are copied; a file form is sent again only when its stream can be
            /// rewound (<see cref="ApiRequest.RepeatableFileForm"/>). Anything else (a non-seekable upload stream) is
            /// not replayable, so the 401 is surfaced instead of sending an empty or partial body.
            /// </summary>
            internal static async Task<RequestReplay> CaptureAsync(HttpRequestMessage request)
            {
                var content = request.Content;
                byte[] bytes = null;
                HttpContent reusable = null;
                if (content is ByteArrayContent)
                {
                    bytes = await content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }
                else if (content is ApiRequest.RepeatableFileForm)
                {
                    // HttpClient on .NET Framework disposes the request content once it has been sent, which would
                    // close the form and the caller's stream before the resend. The shield ignores that disposal;
                    // the caller still disposes the real form when its call ends.
                    reusable = new DisposalShield(content);
                    request.Content = reusable;
                }
                else if (content != null)
                {
                    return null;
                }

                var replay = new RequestReplay
                {
                    _method = request.Method,
                    _uri = request.RequestUri,
                    _version = request.Version,
                    _original = content,
                    _bytes = bytes,
                    _reusable = reusable
                };
                foreach (var header in request.Headers)
                {
                    replay._headers.Add(new KeyValuePair<string, IEnumerable<string>>(header.Key, new List<string>(header.Value)));
                }
                return replay;
            }

            internal HttpRequestMessage Build()
            {
                var retry = new HttpRequestMessage(_method, _uri) { Version = _version };
                foreach (var header in _headers)
                {
                    retry.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
                if (_bytes != null)
                {
                    var copy = new ByteArrayContent(_bytes);
                    foreach (var header in _original.Headers)
                    {
                        if (!string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                        {
                            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
                        }
                    }
                    retry.Content = copy;
                }
                else if (_reusable != null)
                {
                    retry.Content = _reusable;
                }
                return retry;
            }
        }

        /// <summary>
        /// Sends another content exactly as it is, but ignores being disposed, so the content survives a send and can
        /// be sent again.
        /// </summary>
        private sealed class DisposalShield : HttpContent
        {
            private readonly HttpContent _inner;

            internal DisposalShield(HttpContent inner)
            {
                _inner = inner;
                foreach (var header in inner.Headers)
                {
                    if (!string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        Headers.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }
            }

            protected override Task SerializeToStreamAsync(System.IO.Stream stream, TransportContext context) => _inner.CopyToAsync(stream);

            // Disposing is ignored on purpose (see the summary); the owner of the inner content disposes it.
            protected override void Dispose(bool disposing)
            {
            }

            protected override bool TryComputeLength(out long length)
            {
                var known = _inner.Headers.ContentLength;
                length = known ?? 0;
                return known.HasValue;
            }
        }
    }
}
