# Real-time events

REST and real-time are separate connections. `alfred-sockets` checks the API key and joins the connection to the authenticated company's room. It emits a Socket.IO event named for the channel, with the event payload as its argument. Unlike an HTTP webhook delivery, there is no outer `event` envelope to unwrap.

```csharp
using TagShelf.Alfred.ApiWrapper.Core;
using TagShelf.Alfred.ApiWrapper.Enumerations;
using TagShelf.Alfred.ApiWrapper.RealTime;

var key = Environment.GetEnvironmentVariable("ALFRED_API_KEY")
    ?? throw new InvalidOperationException("Set ALFRED_API_KEY first.");
using var socket = AlfredFactory.CreateRealTimeClient(key, EnvironmentType.Staging);
socket.Error += (_, reason) => Console.Error.WriteLine(reason);
socket.OnJobEvent(evt => Console.WriteLine($"Job {evt.JobId}: {evt.EventName}"));
socket.On(RealTimeChannels.FileEvent, FileEventNames.FileDone,
    evt => Console.WriteLine($"File {evt.FileId} finished"));
await socket.ConnectAsync();
try { Console.ReadLine(); } // Keep this example listening until Enter.
finally { await socket.DisconnectAsync(); }
```

Use the **same environment** for the REST client and the socket. The default Socket.IO path is `/socket.io/`, Engine.IO v4, WebSocket transport. Production uses `sockets.tagshelf.io`; staging uses `sockets.tagshelf.dev`. Override `RealTimeOptions.RealTimeUrl` only for a trusted self-hosted service or local testing. The handshake sends the credential as the `apiKey` query parameter; make sure proxies and logs redact it.

`OnJobEvent` and `OnFileEvent` receive a whole stream. `On(channel, eventName, handler)` filters on the payload's `event_name`. Use `On(channel, handler)` for custom channels, including `RealTimeChannels.BulkTaskEvent`. A channel or event-name constant does not guarantee the server emits that event in every deployment. `Payload` retains additional fields; `GetData<T>()` maps the payload to your own type using Newtonsoft.Json attributes.

`Connected`, `Disconnected`, `ReconnectAttempt` and `Error` report lifecycle changes. Configure retry attempts, delay and connection timeout with `RealTimeOptions` (milliseconds). Handlers run synchronously: hand lengthy work off to your own queue. Events are notifications, not a replay log. After a disconnect, reconcile job summaries or file detail over REST rather than assuming every transition was delivered.
