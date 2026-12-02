# Alfred for .NET

[![NuGet](https://img.shields.io/nuget/v/TagShelf.Alfred.ApiWrapper.svg)](https://www.nuget.org/packages/TagShelf.Alfred.ApiWrapper)

The .NET client for the TagShelf Alfred REST API and its Socket.IO event stream. Use it to submit documents, track processing, read extracted values, or classify a document against your own criteria.

## Install

```sh
dotnet add package TagShelf.Alfred.ApiWrapper
```

The package targets .NET Standard 2.0 and .NET Framework 4.7.2. The examples use modern C# with top-level `await`. Documentation on a development branch describes that branch, not necessarily the version on NuGet.

## Quickstart

Set `ALFRED_API_KEY` in your process environment. Start with a read-only call to check which account the key belongs to:

```csharp
using TagShelf.Alfred.ApiWrapper.Core;

using var alfred = await AlfredFactory.CreateWithApiKeyFromEnvironmentAsync();
var identity = await alfred.Tagshelf.WhoAmIAsync();
Console.WriteLine(identity.CompanyName);
```

To process a local PDF, open a deferred session, upload the bytes, then submit that session as a job. Keep both IDs: the job ID tracks processing; the file ID identifies the extracted values.

```csharp
var session = await alfred.DeferredSession.CreateAsync();
using var stream = System.IO.File.OpenRead("invoice.pdf");
var file = await alfred.File.UploadFileAsync(new()
{
    SessionId = session.SessionId, FileName = "invoice.pdf", FileStream = stream
});
var job = await alfred.Job.CreateAsync(new() { SessionId = session.SessionId });
Console.WriteLine($"Job: {job.JobId}; file: {file.FileId}");
```

After processing finishes, call `await alfred.DataPoint.GetValuesAsync(file.FileId)`. To follow progress without polling, subscribe to [real-time events](https://github.com/tagshelfsrl/dotnet-alfred-api-wrapper/blob/master/docs/realtime.md) **before** submitting the job.

## Guides

| Task | Guide |
| --- | --- |
| Choose an environment, API key, OAuth or HMAC; handle rate limits | [Authentication and errors](https://github.com/tagshelfsrl/dotnet-alfred-api-wrapper/blob/master/docs/authentication.md) |
| Read job summaries or full views, page results, download files and query data points | [REST workflows](https://github.com/tagshelfsrl/dotnet-alfred-api-wrapper/blob/master/docs/rest.md) |
| Classify text or a file with caller-supplied criteria | [Standalone classification](https://github.com/tagshelfsrl/dotnet-alfred-api-wrapper/blob/master/docs/classification.md) |
| Receive job and file updates; handle reconnects and missed events | [Real-time events](https://github.com/tagshelfsrl/dotnet-alfred-api-wrapper/blob/master/docs/realtime.md) |

## Development

```sh
dotnet build AlfredApiWrapper.sln -c Release
dotnet test AlfredApiWrapperTests -c Release --collect:"XPlat Code Coverage"
dotnet pack AlfredApiWrapper -c Release --no-build
```

The test project targets .NET 8. Tests use canned HTTP responses and a loopback Socket.IO protocol fixture: no API keys, live tenant, or database required. `AlfredApiWrapperTestApp` is a separate, read-only identity example that references the local project. To check a staging key, set `ALFRED_API_KEY` for that process and run `dotnet run --project AlfredApiWrapperTestApp -- --staging`.

Contributions target `development`. Releases follow the repository's promotion and tag workflows; do not bump the package version on a feature branch. Licensed under the [MIT license](https://github.com/tagshelfsrl/dotnet-alfred-api-wrapper/blob/master/LICENSE).
