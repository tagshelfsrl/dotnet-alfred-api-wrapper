using System.Net;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using TagShelf.Alfred.ApiWrapper.Core;
using TagShelf.Alfred.ApiWrapper.RealTime;

namespace AlfredApiWrapperTests.RealTime;

public class SocketProtocolTests
{
    private static async Task<WebApplication> StartAsync(RequestDelegate serve)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.UseWebSockets();
        app.Run(serve);
        await app.StartAsync();
        return app;
    }

    private static Task SendAsync(WebSocket socket, string packet, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(packet)), WebSocketMessageType.Text, true, token);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandshakeAndDelivery_MatchAlfredSockets(bool observeLifecycle)
    {
        const string key = "test+/=&%";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = deadline.Token;
        var handshake = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new TaskCompletionSource<RealTimeEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sendEvent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0, reconnects = 0, connections = 0, disconnections = 0;
        await using var app = await StartAsync(async context =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                context.Response.StatusCode = 503;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await SendAsync(socket, "0{\"sid\":\"fixture\",\"upgrades\":[],\"pingInterval\":25000,\"pingTimeout\":20000}", token);
            var buffer = new byte[1024];
            var packet = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            handshake.SetResult($"{context.Request.Path}|{context.Request.Query["apiKey"]}|{context.Request.Query["EIO"]}|{context.Request.Query["transport"]}|{Encoding.UTF8.GetString(buffer, 0, packet.Count)}");
            await SendAsync(socket, "40{\"sid\":\"fixture\"}", token);
            await sendEvent.Task.WaitAsync(token);
            await SendAsync(socket, "44{\"message\":\"fixture error\"}", token);
            await SendAsync(socket, "42[\"file_event\",{\"event_name\":\"alfred_event_file_done\",\"company_id\":\"tenant\"}]", token);
            await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
        });
        using var client = AlfredFactory.CreateRealTimeClient(key, options: new RealTimeOptions
        {
            RealTimeUrl = app.Urls.Single(), ReconnectionDelay = 1, ReconnectionAttempts = 2, ConnectionTimeout = 5000
        });
        if (observeLifecycle)
        {
            client.Connected += (_, _) => Interlocked.Increment(ref connections);
            client.Disconnected += (_, _) => Interlocked.Increment(ref disconnections);
            client.ReconnectAttempt += (_, attempt) => Interlocked.Exchange(ref reconnects, attempt);
            client.Error += (_, reason) => error.TrySetResult(reason);
        }
        client.On(RealTimeChannels.FileEvent, FileEventNames.FileDone, evt => received.TrySetResult(evt));
        await client.ConnectAsync().WaitAsync(token);
        await client.ConnectAsync().WaitAsync(token);
        Assert.StartsWith($"/socket.io/|{key}|4|websocket|40", await handshake.Task.WaitAsync(token));
        sendEvent.SetResult(true);
        Assert.Equal("tenant", (await received.Task.WaitAsync(token)).CompanyId);
        if (observeLifecycle) Assert.Contains("fixture error", await error.Task.WaitAsync(token));
        await client.DisconnectAsync().WaitAsync(token);
        Assert.False(client.IsConnected);
        Assert.Equal(observeLifecycle ? 1 : 0, connections);
        Assert.Equal(connections, disconnections);
        Assert.Equal(connections, reconnects);
    }

    [Fact]
    public async Task MissingSocketHandshake_TimesOut()
    {
        var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = await StartAsync(async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await finish.Task;
        });
        try
        {
            using var client = AlfredFactory.CreateRealTimeClient("key", options: new RealTimeOptions
            {
                RealTimeUrl = app.Urls.Single(), ConnectionTimeout = 300, Reconnection = false
            });
            await Assert.ThrowsAsync<TimeoutException>(() => client.ConnectAsync());
        }
        finally { finish.SetResult(true); }
    }
}
