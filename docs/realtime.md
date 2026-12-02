# Real-time events

The SDK connects to the real-time server separately from the REST API. Use your API key to receive events for your company. Each Socket.IO event is named for its channel and carries the payload directly, without the outer `event` field used in HTTP webhooks.

```csharp
using TagShelf.Alfred.ApiWrapper.Core;
using TagShelf.Alfred.ApiWrapper.RealTime;

var key = Environment.GetEnvironmentVariable("ALFRED_API_KEY")
    ?? throw new InvalidOperationException("Set ALFRED_API_KEY first.");
using var socket = AlfredFactory.CreateRealTimeClient(key);
socket.Error += (_, reason) => Console.Error.WriteLine(reason);
socket.OnJobEvent(evt => Console.WriteLine($"Job {evt.JobId}: {evt.EventName}"));
socket.On(RealTimeChannels.FileEvent, FileEventNames.FileDone,
    evt => Console.WriteLine($"File {evt.FileId} finished"));
await socket.ConnectAsync();
try { Console.ReadLine(); } // Keep this example listening until Enter.
finally { await socket.DisconnectAsync(); }
```

The SDK connects to `sockets.tagshelf.io` over WebSocket using the Socket.IO path `/socket.io/` (Engine.IO v4).

Leave `RealTimeOptions.RealTimeUrl` unset unless you need a custom endpoint. If you override it, use only an HTTPS endpoint you trust to receive your API key. The client sends the key to that endpoint in the `apiKey` query parameter during the handshake. Never use a URL supplied by an end user, and redact `apiKey` from proxy and application logs.

`OnJobEvent` and `OnFileEvent` receive a whole stream. `On(channel, eventName, handler)` filters on the payload's `event_name`. Use `On(channel, handler)` for custom channels, including `RealTimeChannels.BulkTaskEvent`. A channel or event-name constant does not guarantee the server emits that event in every deployment. `Payload` retains additional fields; `GetData<T>()` maps the payload to your own type using Newtonsoft.Json attributes.

`Connected`, `Disconnected`, `ReconnectAttempt` and `Error` report lifecycle changes. Configure retry attempts, delay and connection timeout with `RealTimeOptions` (milliseconds). Handlers run synchronously: hand lengthy work off to your own queue. Events are notifications, not a replay log. After a disconnect, reconcile job summaries or file detail over REST rather than assuming every transition was delivered.
