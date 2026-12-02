using System.Net;
using System.Net.Http.Headers;
using AlfredApiWrapperTests.TestHelpers;
using TagShelf.Alfred.ApiWrapper.Core;
using TagShelf.Alfred.ApiWrapper.Domains.File;
using TagShelf.Alfred.ApiWrapper.Domains.File.Results;
using TagShelf.Alfred.ApiWrapper.Enumerations;
using TagShelf.Alfred.ApiWrapper.RealTime;

namespace AlfredApiWrapperTests.Core;

public class BoundaryTests
{
    [Fact]
    public void Socket_RejectsInvalidConfigurationAndNamedSubscriptions()
    {
        Assert.Throws<ArgumentException>(() => AlfredRealTimeClient.ResolveUrl((EnvironmentType)21, null!));
        using var socket = AlfredFactory.CreateRealTimeClient("fixture");
        Assert.Throws<ArgumentException>(() => socket.On("", "event", _ => {}));
        Assert.Throws<ArgumentNullException>(() => socket.On("stream", "event", null));
        socket.Dispose();
    }

    [Fact]
    public void Dispatch_DoesNotRequireAnErrorListener()
    {
        using var socket = AlfredFactory.CreateRealTimeClient("fixture");
        socket.On("custom", _ => throw new InvalidOperationException());
        string? observed = null;
        socket.On("custom", evt => observed = evt.FileId);
        socket.Dispatch("custom", "not JSON");
        socket.Dispatch("custom", """{"file_id":"expected"}""");
        Assert.Equal("expected", observed);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("[null, 1]")]
    public void UnknownPayloads_PreserveChannelWithoutAnEventName(string json)
    {
        var evt = RealTimeEvent.FromJson("custom", json);
        Assert.Empty(evt.Payload);
        Assert.Contains("custom/(none)", evt.ToString());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("42")]
    public void UnexpectedJsonErrors_PreserveOriginalBody(string raw) =>
        Assert.Equal(raw, HttpApiClient.ParseError(raw).Message);

    [Theory]
    [InlineData(null, null)]
    [InlineData("attachment", null)]
    [InlineData("attachment; filename=fallback.pdf; filename*=utf-8''folder%2Fcaf%C3%A9.pdf", "café.pdf")]
    public async Task Download_HandlesMissingAndInternationalHeadersAndOwnsStream(string? header, string? expected)
    {
        var stream = new MemoryStream(new byte[]{1,2,3});
        var content = new StreamContent(stream);
        if (header != null) content.Headers.ContentDisposition = ContentDispositionHeaderValue.Parse(header);
        using var api = FakeHttpMessageHandler.Client(new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        var result = await new FileDomain(api).DownloadAsync(Guid.NewGuid());
        Assert.Null(result.ContentType);
        Assert.Equal(expected, result.FileName);
        Assert.Equal(1, result.FileContents.ReadByte());
        result.Dispose();
        Assert.False(stream.CanRead);
    }

    [Fact]
    public void DisposingCallerConstructedDownload_ClosesOnlyItsStream()
    {
        new FileDownloadResult().Dispose();
        var stream = new MemoryStream();
        new FileDownloadResult { FileContents = stream }.Dispose();
        Assert.False(stream.CanRead);
    }

    private sealed class BrokenContent : HttpContent
    {
        public bool Disposed { get; private set; }
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new IOException();
        protected override Task<Stream> CreateContentReadStreamAsync() => throw new IOException();
        protected override void Dispose(bool disposing) { Disposed = disposing; base.Dispose(disposing); }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"access_token\":\" \"}")]
    public async Task InvalidTokenResponse_DoesNotInstallBearerHeader(string json)
    {
        using var client = FakeHttpMessageHandler.Client(json);
        var oauth = new TagShelf.Alfred.ApiWrapper.Authentication.OAuthAuthentication("user", "password", client);
        await Assert.ThrowsAsync<InvalidOperationException>(() => oauth.AuthenticateAsync());
        Assert.Null(client.GetDefaultHeaderValue("Authorization"));
    }

    [Fact]
    public async Task Hmac_UnreadableStreamAbortsBeforeTransport()
    {
        var handler = FakeHttpMessageHandler.Json("{}");
        using var client = FakeHttpMessageHandler.Client(handler);
        client.RequestSigner = new TagShelf.Alfred.ApiWrapper.Authentication.HmacAuthentication("fixture", "AQID").SignAsync;
        using var content = new BrokenContent();
        await Assert.ThrowsAsync<ApiException>(() => client.PostAsync<object>("/fixture", content));
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task FailedDownload_ReleasesResponse()
    {
        var content = new BrokenContent();
        using var api = FakeHttpMessageHandler.Client(new FakeHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        await Assert.ThrowsAsync<IOException>(() => new FileDomain(api).DownloadAsync(Guid.NewGuid()));
        Assert.True(content.Disposed);
    }
}
