using System.Net;
using System.Text;
using AlfredApiWrapperTests.TestHelpers;
using TagShelf.Alfred.ApiWrapper.Authentication;
using TagShelf.Alfred.ApiWrapper.Core;
using AlfredApiWrapper.Domains.File.Requests;
using TagShelf.Alfred.ApiWrapper.Enumerations;

namespace AlfredApiWrapperTests.Authentication;

/// <summary>
/// A scripted Alfred: /token hands out token-1, token-2, ... and every other path answers 200 only for the
/// tokens in <see cref="ValidTokens"/> (401 otherwise). Everything it receives is recorded.
/// </summary>
internal sealed class ScriptedAlfred : HttpMessageHandler
{
    public record Call(string Path, string? Authorization, string Body);

    private readonly object _gate = new();
    public List<Call> Calls { get; } = new();
    public int TokenCalls { get; private set; }
    public HashSet<string> ValidTokens { get; } = new();
    public int ExpiresIn { get; set; } = 3600;
    public bool TokenEndpointFails { get; set; }
    public bool TokenIssuesInvalidTokens { get; set; }
    public TimeSpan TokenDelay { get; set; } = TimeSpan.Zero;
    /// <summary>Mimics HttpClient on .NET Framework, which disposes the request content after sending it.</summary>
    public bool DisposeContentAfterSend { get; set; }
    /// <summary>When set, 401 answers carry this body, and the server notes whether it was read before the second sign-in.</summary>
    public TrackingContent? Tracker { get; set; }
    public bool TrackerReadBeforeSecondToken { get; private set; }

    public IEnumerable<Call> ApiCalls => Calls.Where(c => !c.Path.EndsWith("/token", StringComparison.OrdinalIgnoreCase));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync();
        if (DisposeContentAfterSend) request.Content?.Dispose();
        var path = request.RequestUri!.AbsolutePath;
        var call = new Call(path, request.Headers.Authorization?.ToString(), body);
        if (path.EndsWith("/token", StringComparison.OrdinalIgnoreCase))
        {
            if (TokenDelay > TimeSpan.Zero) await Task.Delay(TokenDelay);
            string token;
            lock (_gate)
            {
                Calls.Add(call);
                if (TokenEndpointFails) return Respond(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");
                token = $"token-{++TokenCalls}";
                if (TokenCalls == 2 && Tracker != null) TrackerReadBeforeSecondToken = Tracker.WasRead;
                if (!TokenIssuesInvalidTokens) ValidTokens.Add(token);
            }
            return Respond(HttpStatusCode.OK, $$"""{"access_token":"{{token}}","token_type":"bearer","expires_in":{{ExpiresIn}}}""");
        }
        bool valid;
        lock (_gate)
        {
            Calls.Add(call);
            valid = call.Authorization != null && ValidTokens.Contains(call.Authorization.Replace("Bearer ", ""));
        }
        if (valid) return Respond(HttpStatusCode.OK, """{"ok":true}""");
        return Tracker != null ? new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = Tracker } : Respond(HttpStatusCode.Unauthorized, "");
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

internal sealed class TrackingContent : HttpContent
{
    public bool WasRead { get; private set; }
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        WasRead = true;
        return stream.WriteAsync(Encoding.UTF8.GetBytes("unauthorized")).AsTask();
    }
    protected override bool TryComputeLength(out long length) { length = 12; return true; }
}

public class OAuthSessionTests
{
    private static Alfred NewAlfred(ScriptedAlfred server)
    {
        var client = new TagShelf.Alfred.ApiWrapper.Core.HttpApiClient(server);
        client.SetBaseAddress("https://example.test");
        return new Alfred(EnvironmentType.Staging, client);
    }

    private static async Task<(Alfred Alfred, DateTime Start, Action<TimeSpan> Advance)> StartAsync(ScriptedAlfred server)
    {
        var alfred = NewAlfred(server);
        await AlfredFactory.AuthenticateAsync(alfred, "user", "secret", null!);
        var start = DateTime.UtcNow;
        var offset = TimeSpan.Zero;
        alfred.ApiClient.Session!.UtcNow = () => start + offset;
        return (alfred, start, d => offset += d);
    }

    [Fact]
    public async Task SignIn_SendsTokenAndKeepsPasswordOutOfLaterRequests()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;

        await alfred.Tagshelf.PingAsync();

        Assert.Equal(1, server.TokenCalls);
        Assert.Equal("Bearer token-1", server.ApiCalls.Single().Authorization);
        Assert.DoesNotContain("secret", server.ApiCalls.Single().Body);
    }

    [Fact]
    public async Task ExpiringToken_IsReplacedBeforeTheRequestIsSent()
    {
        var server = new ScriptedAlfred { ExpiresIn = 3600 };
        var (alfred, _, advance) = await StartAsync(server);
        using var _a = alfred;

        advance(TimeSpan.FromMinutes(30));
        await alfred.Tagshelf.PingAsync();
        Assert.Equal(1, server.TokenCalls);

        advance(TimeSpan.FromMinutes(30)); // an hour: inside the safety margin of the one-hour token
        await alfred.Tagshelf.PingAsync();

        Assert.Equal(2, server.TokenCalls);
        var calls = server.ApiCalls.ToList();
        Assert.Equal(2, calls.Count); // proactive: no 401 round trip
        Assert.Equal("Bearer token-2", calls[1].Authorization);
    }

    [Fact]
    public async Task Rejected_SignsInAgainAndResendsOnce()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear(); // the server forgets token-1 (expired early, revoked)

        var result = await alfred.Tagshelf.PingAsync();

        Assert.NotNull(result);
        Assert.Equal(2, server.TokenCalls);
        var calls = server.ApiCalls.ToList();
        Assert.Equal(new[] { "Bearer token-1", "Bearer token-2" }, calls.Select(c => c.Authorization));
    }

    [Fact]
    public async Task Rejected_JsonBodyIsResentIntact()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();

        await alfred.Tag.CreateAsync(new TagShelf.Alfred.ApiWrapper.Domains.Tag.Requests.CreateTagRequest { Name = "invoices" });

        var calls = server.ApiCalls.ToList();
        Assert.Equal(2, calls.Count);
        Assert.Contains("invoices", calls[0].Body);
        Assert.Equal(calls[0].Body, calls[1].Body);
    }

    [Fact]
    public async Task RejectedTwice_SurfacesTheErrorAndDoesNotLoop()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        // Every token the server issues from now on is refused too.
        server.ValidTokens.Clear();
        server.TokenIssuesInvalidTokens = true;

        var ex = await Assert.ThrowsAsync<ApiException>(() => alfred.Tagshelf.PingAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Equal(2, server.TokenCalls); // initial sign-in + one more
        Assert.Equal(2, server.ApiCalls.Count()); // original + exactly one resend
    }

    [Fact]
    public async Task FailedSignIn_SurfacesTheOriginal401()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();
        server.TokenEndpointFails = true;

        var ex = await Assert.ThrowsAsync<ApiException>(() => alfred.Tagshelf.PingAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Single(server.ApiCalls);
    }

    [Fact]
    public async Task ManyRequestsAtExpiry_ShareOneSignIn()
    {
        var server = new ScriptedAlfred { TokenDelay = TimeSpan.FromMilliseconds(150) };
        var (alfred, _, advance) = await StartAsync(server);
        using var _a = alfred;
        advance(TimeSpan.FromHours(2));

        await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => alfred.Tagshelf.PingAsync()));

        Assert.Equal(2, server.TokenCalls); // the first sign-in plus one shared refresh
        Assert.All(server.ApiCalls, c => Assert.Equal("Bearer token-2", c.Authorization));
        Assert.Equal(25, server.ApiCalls.Count());
    }

    [Fact]
    public async Task ManyRequestsRejectedTogether_ShareOneSignIn()
    {
        var server = new ScriptedAlfred { TokenDelay = TimeSpan.FromMilliseconds(150) };
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();

        await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => alfred.Tagshelf.PingAsync()));

        Assert.Equal(2, server.TokenCalls);
        Assert.Equal(50, server.ApiCalls.Count());
    }

    [Fact]
    public async Task SeekableUpload_IsResentWithItsFullBody()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("FILE-CONTENT-123"));

        await alfred.File.UploadFileAsync(new UploadFileRequest { FileStream = stream, FileName = "a.txt", SessionId = Guid.NewGuid() });

        var calls = server.ApiCalls.ToList();
        Assert.Equal(2, calls.Count);
        Assert.Contains("FILE-CONTENT-123", calls[0].Body);
        Assert.Contains("FILE-CONTENT-123", calls[1].Body);
    }

    [Fact]
    public async Task SeekableUpload_SurvivesHttpClientDisposingTheContent()
    {
        var server = new ScriptedAlfred { DisposeContentAfterSend = true };
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("FILE-CONTENT-123"));

        await alfred.File.UploadFileAsync(new UploadFileRequest { FileStream = stream, FileName = "a.txt", SessionId = Guid.NewGuid() });

        var calls = server.ApiCalls.ToList();
        Assert.Equal(2, calls.Count);
        Assert.Contains("FILE-CONTENT-123", calls[1].Body);
    }

    [Fact]
    public async Task RejectedDownload_ReadsTheErrorBodyBeforeSigningIn()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();
        server.Tracker = new TrackingContent();

        using var result = await alfred.File.DownloadAsync(Guid.NewGuid());

        Assert.Equal(2, server.TokenCalls);
        Assert.True(server.TrackerReadBeforeSecondToken);
    }

    [Fact]
    public async Task NonSeekableUpload_IsNotResentAndSurfacesThe401()
    {
        var server = new ScriptedAlfred();
        var (alfred, _, _) = await StartAsync(server);
        using var _a = alfred;
        server.ValidTokens.Clear();
        using var stream = new NonSeekable(Encoding.UTF8.GetBytes("FILE-CONTENT-123"));

        var ex = await Assert.ThrowsAsync<ApiException>(() => alfred.File.UploadFileAsync(
            new UploadFileRequest { FileStream = stream, FileName = "a.txt", SessionId = Guid.NewGuid() }));

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Single(server.ApiCalls); // never resent with an empty body
        Assert.Equal(1, server.TokenCalls);
    }

    [Fact]
    public async Task ApiKeyClient_NeverCallsTokenAndDoesNotRetry()
    {
        var server = new ScriptedAlfred();
        var client = new TagShelf.Alfred.ApiWrapper.Core.HttpApiClient(server);
        client.SetBaseAddress("https://example.test");
        _ = new ApiKeyAuthentication("key", client);
        using var alfred = new Alfred(EnvironmentType.Staging, client);

        Assert.Null(client.Session);
        await Assert.ThrowsAsync<ApiException>(() => alfred.Tagshelf.PingAsync()); // 401: key is not a valid token

        Assert.Equal(0, server.TokenCalls);
        Assert.Single(server.Calls);
    }

    [Fact]
    public async Task OneTimeCodeClient_KeepsTheOldBehaviour()
    {
        var server = new ScriptedAlfred();
        var alfred = NewAlfred(server);
        using var _a = alfred;
        await AlfredFactory.AuthenticateAsync(alfred, "user", "secret", "123456");

        Assert.Null(alfred.ApiClient.Session);
        Assert.Contains("otp=123456", server.Calls.Single().Body);
        server.ValidTokens.Clear();
        await Assert.ThrowsAsync<ApiException>(() => alfred.Tagshelf.PingAsync());
        Assert.Equal(1, server.TokenCalls); // no second sign-in with a spent code
    }

    private sealed class NonSeekable : MemoryStream
    {
        public NonSeekable(byte[] bytes) : base(bytes) { }
        public override bool CanSeek => false;
    }
}
