# Standalone classification

Use standalone classification when the caller supplies the document types for one request. It does not require a preconfigured tag, a deferred session, or a separate `Job.CreateAsync` call.

```csharp
using TagShelf.Alfred.ApiWrapper.Domains.Classification;

var criteria = new[]
{
    new Criterion { Name = "invoice", Description = "A request for payment", Threshold = 0.8 },
    new Criterion { Name = "receipt", Description = "Proof of a completed payment" }
};
var record = await alfred.Classification.CreateAsync("Amount due: $32", criteria,
    fileName: "note.txt", correlationId: "invoice:42");
using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
while (record.Status == "queued")
{
    await Task.Delay(TimeSpan.FromSeconds(2), deadline.Token);
    record = await alfred.Classification.GetAsync(record.Id);
}
if (record.Status == "completed")
    Console.WriteLine($"{record.Result.Class}: {record.Result.Score} (below threshold: {record.Result.BelowThreshold})");
else if (record.Status == "failed")
    Console.Error.WriteLine($"{record.Error.Code}: {record.Error.Message}");
```

For a file, replace the create call with `await alfred.Classification.CreateFromFileAsync(stream, "invoice.pdf", criteria)`. This sends multipart `file` and JSON `tags`, not a Base64 string. The stream is disposed after the call. If the service truncates input, use `TextTruncated` and the optional `Input` details (pages used, extraction mode and OCR counts) to interpret the result. Poll by `record.Id`, not `record.FileId`. A failed classification record is distinct from a refused HTTP request.
