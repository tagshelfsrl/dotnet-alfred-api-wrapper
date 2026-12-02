# REST workflows

## Choose a job view

| Requirement | Method | Result |
| --- | --- | --- |
| Poll one job for stage and counts | `Job.GetSummaryAsync(id)` | Lightweight summary, no file collection or metadata |
| Read a full job | `Job.GetAsync(id)` | Explicit `view=full`; can omit sections with `JobDetailExclude` |
| List jobs | `Job.GetAllAsync(request)` | Paginated summaries |
| List full records | `Job.GetAllFullAsync(request)` | Paginated full views, without per-job files, URLs and error messages |

Full views require Account Admin or platform Admin. An API key acts as its tenant's Account Admin. A caller without permission receives 403, not a partial record. Code that used `GetAsync` only to check progress should switch to `GetSummaryAsync`.

```csharp
using TagShelf.Alfred.ApiWrapper.Domains.Job.Requests;

var filter = new JobListRequest { PageSize = 25, CorrelationId = "invoice:42" };
while (true)
{
    var page = await alfred.Job.GetAllAsync(filter);
    foreach (var summary in page.Items) Console.WriteLine($"{summary.Id}: {summary.Stage}");
    if (!page.HasMore) break;
    filter.Page++;
}
```

Jobs accept 1-based `page`, `page_size` from 10 to 100, sort direction, date range, channel and correlation ID. Their response carries `items`, `page`, `page_size`, `total` and `has_more`. Don't assume another endpoint has the same envelope: file, search and tag pages expose their rows through `Result`.

`Job.RestartAsync`, `CancelAsync` and `CheckSourcesAsync` operate on an existing job. `BulkFileOperationAsync` can return immediate per-file results or a background operation ID and accepted count. A 202 does not mean the files have finished. Inspect `Results` for individual refusals in either case.

## Files and extracted data

- **Local file:** use the session → upload → job sequence in the README. The multipart upload owns its input stream during the call and disposes it afterward. Provide `ContentType` if the extension is ambiguous. Set `Channel` to identify the source.
- **Remote file:** `File.UploadAsync(new() { Url = remoteUrl, CorrelationId = reference })` submits the URL directly. For a configured source, use `Source`, `Container` and `FileName` or `FileNames`. `Password` is for password-protected inputs when enabled on the workspace.
- **File reads:** `GetAsync`, `GetAllAsync`, `GetEventsAsync` and `GetVersionsAsync` return structured results. `GetFeatureAsync` preserves tenant-defined fields; `GetPackageAsync` reads detail, feature, events and versions in a single request. Check `GroupRole`, `IsProcessingUnit` and `IsResultReady` when working with grouped files.
- **Downloads:** `using var download = await alfred.File.DownloadAsync(fileId);` then `await download.FileContents.CopyToAsync(destination);`. Dispose the result. Treat the suggested file name as untrusted and choose your own destination.
- **File actions:** `ShareAsync`, `ChangeTagAsync`, `ReprocessAsync` and `ReextractAsync` respect the caller's roles. Use `requestReview: true` to hold a result for human review.
- **Extraction:** `DataPoint.GetValuesAsync(fileId)` returns values by field key, with original/normalized values and validation when present. Use `Validation` for an object outcome and `ValidationPayload` for older array or text outcomes. `GetValuesByTagAsync` and `GetReportAsync` preserve tenant-defined column names. `GetDefinitionsAsync` and `GetDefinitionAsync` describe those fields.

## Upgrading from 0.6.x

- The SDK now leaves job priority unset unless you supply it, so the account default applies. Code that reads `JobPriority` on a create or upload request should handle `null`.
- If you implement or mock `IAlfred` yourself, add its `Search`, `RemoteSource`, `Classification` and `Explore` domains. Code that uses `AlfredFactory` gets these automatically.
- The SDK preserves the full-detail meaning of `Job.GetAsync`. Use `GetSummaryAsync` if you only need counts or stage and do not have full-view access.

## Discover and configure

| Domain | Operations |
| --- | --- |
| `Tagshelf` | `WhoAmIAsync`, `PingAsync`, `StatusAsync` |
| `Account` | List accessible companies and tags, set up a webhook, read the caller-visible cloud configuration |
| `DeferredSession` | Create a session and read its detail |
| `Tag` | Get tags as a list or page, read details with optional expansions, create or update definitions |
| `Search` | `BasicAsync` with optional tag filter, or `UniversalAsync` across visible files |
| `RemoteSource` | List, create or remove named sources |
| `Explore` | `QueryAsync(slug, parameters)` and `ReportAsync(slug, parameters)` return a disposable HTTP response for a workspace's published query or report |

This is the tenant integration SDK, not a client for web-console actions, internal worker endpoints, deployment operations, or platform-admin maintenance.
