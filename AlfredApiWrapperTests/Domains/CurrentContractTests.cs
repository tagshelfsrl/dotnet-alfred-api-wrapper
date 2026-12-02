using System.Net;
using System.Net.Http.Headers;
using AlfredApiWrapperTests.TestHelpers;
using Newtonsoft.Json.Linq;
using TagShelf.Alfred.ApiWrapper.Core;
using TagShelf.Alfred.ApiWrapper.Domains.Account.Results;
using TagShelf.Alfred.ApiWrapper.Domains.Classification;
using TagShelf.Alfred.ApiWrapper.Domains.DataPoint.Results;
using TagShelf.Alfred.ApiWrapper.Domains.File.Results;
using TagShelf.Alfred.ApiWrapper.Domains.RemoteSource;
using TagShelf.Alfred.ApiWrapper.Domains.RemoteSource.Results;
using TagShelf.Alfred.ApiWrapper.Domains.Search.Requests;
using TagShelf.Alfred.ApiWrapper.Enumerations;

namespace AlfredApiWrapperTests.Domains;

public class CurrentContractTests
{
    private static Alfred Client(FakeHttpMessageHandler handler) => new(EnvironmentType.Staging, FakeHttpMessageHandler.Client(handler));

    [Fact]
    public async Task ClassifyText_SendsCriteriaAndReadsQueuedRecord()
    {
        var job = Guid.NewGuid();
        var file = Guid.NewGuid();
        var handler = FakeHttpMessageHandler.Json($$"""{"id":"{{job}}","file_id":"{{file}}","status":"queued","correlation_id":"ref-7","created_at":"2026-10-01T00:00:00Z","text_truncated":true}""", HttpStatusCode.Accepted);
        using var client = Client(handler);
        var response = await client.Classification.CreateAsync("Total: 20", new[]{new Criterion { Name = "invoice", Description = "An invoice", Threshold = .8 }}, "note.txt", "ref-7");
        Assert.Equal((HttpMethod.Post, "/api/classify"), (handler.LastRequest!.Method, handler.LastRequest.RequestUri!.AbsolutePath));
        Assert.True(JToken.DeepEquals(JObject.Parse("""{"text":"Total: 20","tags":[{"name":"invoice","description":"An invoice","threshold":0.8}],"file_name":"note.txt","correlation_id":"ref-7"}"""), JObject.Parse(handler.LastRequestBody!)));
        Assert.Equal((job, file, "queued", "ref-7", 2026, true), (response.Id, response.FileId, response.Status, response.CorrelationId, response.CreatedAt.Year, response.TextTruncated));
        Assert.Null(response.Result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ref-7")]
    public async Task ClassifyFile_SendsMultipartAndReadsResult(string? reference)
    {
        var handler = FakeHttpMessageHandler.Json("""{"status":"completed","completed_at":"2026-10-01T00:00:00Z","input":{"kind":"file","bytes":12,"pages":5,"classified_pages":3,"pages_truncated":true,"text_truncated":false,"mode":"hybrid","ocr_pages":1,"native_pages":2,"ocr_provider":"test"},"result":{"class":"invoice","score":0.9,"below_threshold":false,"predictions":[{"class":"invoice","score":0.9}],"model":"fixture","reasoning":"match","answered":"yes","reason":"example"}}""");
        using var client = Client(handler);
        var criteria = new[] { new Criterion { Name = "invoice", Description = "invoice" } };
        var record = await client.Classification.CreateFromFileAsync(new MemoryStream("file-content"u8.ToArray()), "résumé.pdf", criteria, correlationId: reference);
        var body = handler.LastRequestBody!;
        Assert.Contains("application/pdf", body);
        Assert.Contains("file-content", body);
        Assert.Contains("filename*=utf-8''r%C3%A9sum%C3%A9.pdf", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[{\"name\":\"invoice\",\"description\":\"invoice\"}]", body);
        Assert.Equal(reference != null, body.Contains("correlation_id"));
        Assert.Equal(("completed", 2026), (record.Status, record.CompletedAt!.Value.Year));
        var input = record.Input;
        Assert.Equal(("file", 12L, 5, 3, true, false), (input.Kind, input.Bytes, input.Pages, input.ClassifiedPages, input.PagesTruncated, input.TextTruncated));
        Assert.Equal(("hybrid", 1, 2, "test"), (input.Mode, input.OcrPages, input.NativePages, input.OcrProvider));
        var result = record.Result;
        Assert.Equal(("invoice", .9, false, "fixture", "match", "yes", "example"), (result.Class, result.Score, result.BelowThreshold, result.Model, result.Reasoning, result.Answered, result.Reason));
        var prediction = Assert.Single(result.Predictions);
        Assert.Equal((result.Class, result.Score), (prediction.Class, prediction.Score));
    }

    [Fact]
    public async Task ClassificationStatus_CarriesFailureDetails()
    {
        var handler = FakeHttpMessageHandler.Json("""{"status":"failed","error":{"code":"invalid_input","message":"No text"}}""");
        using var client = Client(handler);
        var id = Guid.NewGuid();
        var record = await client.Classification.GetAsync(id);
        Assert.Equal($"/api/classify/{id}", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal(("failed", "invalid_input", "No text"), (record.Status, record.Error.Code, record.Error.Message));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad\r\nname")]
    [InlineData("bad\"name")]
    public void Multipart_RejectsInvalidFilename(string name) =>
        Assert.Throws<ArgumentException>(() => ApiRequest.FileForm(Stream.Null, name, null));

    [Fact]
    public async Task JobViews_HaveDistinctTypesAndPermissions()
    {
        var id = Guid.NewGuid();
        var handler = FakeHttpMessageHandler.Json($$"""{"id":"{{id}}","stage":"processing"}""");
        using var client = Client(handler);
        Assert.Equal(id, (await client.Job.GetSummaryAsync(id)).Id);
        Assert.EndsWith($"/detail/{id}?view=summary", handler.LastRequest!.RequestUri!.AbsoluteUri);
        using var denied = Client(FakeHttpMessageHandler.Json("""{"message":"Full view requires Account Admin."}""", HttpStatusCode.Forbidden));
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<ApiException>(() => denied.Job.GetAsync(id))).StatusCode);
        var pages = FakeHttpMessageHandler.Json("""{"items":[{"metadata":"record","remote_sources_available":null}],"page":2,"page_size":20,"total":52,"has_more":true}""");
        using var admin = Client(pages);
        var page = await admin.Job.GetAllFullAsync(new() { Page = 2, PageSize = 20 });
        Assert.Contains("view=full", pages.LastRequest!.RequestUri!.Query);
        Assert.Equal((2, 20, 52, true), (page.Page, page.PageSize, page.Total, page.HasMore));
        var item = Assert.Single(page.Items);
        Assert.Equal("record", item.Metadata);
        Assert.Null(item.RemoteSourcesAvailable);
    }

    [Fact]
    public async Task BulkOperation_TracksAcceptedWork()
    {
        var operation = Guid.NewGuid();
        using var client = Client(FakeHttpMessageHandler.Json($$"""{"operation_id":"{{operation}}","accepted":2,"results":[]}"""));
        var result = await client.Job.BulkFileOperationAsync(Guid.NewGuid(), new());
        Assert.Equal((operation, 2), (result.OperationId, result.Accepted));
    }

    [Fact]
    public async Task DynamicReportAndCloudInfo_KeepTenantSpecificFields()
    {
        var tag = Guid.NewGuid();
        var handler = FakeHttpMessageHandler.Json("""[{"invoice_total":12}]""");
        using var client = Client(handler);
        Assert.Equal(12, Assert.Single(await client.DataPoint.GetReportAsync(tag))["invoice_total"]!.Value<int>());
        Assert.EndsWith($"/report/tag/{tag}", handler.LastRequest!.RequestUri!.AbsoluteUri);
        await client.DataPoint.GetReportAsync(tag, 2, 10);
        Assert.Equal("?page=2&pageSize=10", handler.LastRequest.RequestUri.Query);
        var cloud = FakeHttpMessageHandler.Json("""{"provider":"azure"}""");
        using var scoped = Client(cloud);
        Assert.Equal("azure", (string?)(await scoped.Account.GetCloudInfoAsync())["provider"]);
        Assert.EndsWith("/api/company/cloudinfo", cloud.LastRequest!.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("[{}]")]
    [InlineData("\"unchecked\"")]
    public async Task LegacyValidation_ReadsWithoutChangingWireShape(string validation)
    {
        using var client = Client(FakeHttpMessageHandler.Json("[{\"validation\":" + validation + "}]"));
        var value = Assert.Single(await client.DataPoint.GetValuesAsync(Guid.NewGuid()));
        Assert.Null(value.Validation);
        Assert.True(JToken.DeepEquals(JToken.Parse(validation), value.ValidationPayload));
    }

    [Fact]
    public async Task FilePackage_ReadsAllFourSectionsAndGroupFlags()
    {
        var id = Guid.NewGuid();
        var handler = FakeHttpMessageHandler.Json($$"""{"detail":{"group_role":"parent","group_id":"{{id}}","is_processing_unit":true,"is_result_ready":false,"size":42,"exclude_from_classification_data":true},"feature":{"model":"invoice"},"events":[{"file_id":"{{id}}"}],"versions":[{"id":"{{id}}"}]}""");
        using var client = Client(handler);
        var package = await client.File.GetPackageAsync(id);
        Assert.Equal($"/api/file/package/{id}", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal(("parent", id, true, false, 42L, true), (package.Detail.GroupRole, package.Detail.GroupId, package.Detail.IsProcessingUnit, package.Detail.IsResultReady, package.Detail.Size, package.Detail.ExcludeFromClassificationData));
        Assert.Equal("invoice", (string?)package.Feature["model"]);
        Assert.Equal(id, Assert.Single(package.Events).FileId);
        Assert.Equal(id, Assert.Single(package.Versions).Id);
        var feature = FakeHttpMessageHandler.Json("""{"dynamic":true}""");
        using var reader = Client(feature);
        Assert.True((bool)(await reader.File.GetFeatureAsync(id))["dynamic"]!);
        Assert.Equal($"/api/file/feature/{id}", feature.LastRequest!.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Explore_ForwardsParametersAndPreservesContent()
    {
        var handler = FakeHttpMessageHandler.Json("[1,2]");
        using var client = Client(handler);
        using var response = await client.Explore.QueryAsync("daily-sales", new Dictionary<string,string>{{"region", "north & west"}});
        Assert.Equal("[1,2]", await response.Content.ReadAsStringAsync());
        Assert.EndsWith("/api/explore/daily-sales?region=north%20%26%20west", handler.LastRequest!.RequestUri!.AbsoluteUri);
        using var report = await client.Explore.ReportAsync("weekly");
        Assert.EndsWith("/api/explore/reports/weekly", handler.LastRequest.RequestUri.AbsoluteUri);
        Assert.Throws<ArgumentException>(() => { _ = client.Explore.QueryAsync("../private"); });
        Assert.Throws<ArgumentException>(() => { _ = client.Explore.QueryAsync(null!); });
    }

    [Fact]
    public async Task OAuth_PostsOtpAndSurfacesRateLimit()
    {
        var handler = FakeHttpMessageHandler.Json("""{"access_token":"mock"}""");
        using var client = await AlfredFactory.AuthenticateAsync(Client(handler), "tester", "password", "012345");
        Assert.Contains("otp=012345", handler.LastRequestBody!);
        Assert.Equal("Bearer mock", client.ApiClient.GetDefaultHeaderValue("Authorization"));
        await Assert.ThrowsAsync<ArgumentNullException>(() => AlfredFactory.CreateWithOAuthAsync(null!, "password"));
        var limited = new FakeHttpMessageHandler(_ => new HttpResponseMessage((HttpStatusCode)429) {
            Content = new StringContent("""{"error":"limited","error_description":"Try later"}"""),
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(10)) }
        });
        var ex = await Assert.ThrowsAsync<ApiException>(() => AlfredFactory.AuthenticateAsync(Client(limited), "tester", "password", null!));
        Assert.Equal("Try later", ex.ErrorMessage);
        Assert.Equal(TimeSpan.FromSeconds(10), ex.RetryAfter.Delta);
    }

    [Fact]
    public async Task GuardInvalidRequestsAndAllowUnfilteredSearch()
    {
        using var client = Client(FakeHttpMessageHandler.Json("{\"result\":[]}"));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.Search.BasicAsync(null!));
        Assert.Empty((await client.Search.BasicAsync(new SearchRequest { Query = "invoice" })).Result);
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.File.ShareAsync(Guid.NewGuid(), null!));
        Assert.Throws<ArgumentNullException>(() => new RemoteSourceDomain(null!));
        foreach (var invalid in new[]{".",".."}) await Assert.ThrowsAsync<ArgumentException>(() => client.RemoteSource.RemoveAsync(invalid));
    }

    [Fact]
    public void Results_HaveUsefulDisplayNames()
    {
        Assert.Equal("customer", new CompanyResult { Name = "customer" }.ToString());
        Assert.Equal("ftp", new RemoteSourceResult { SourceName = "ftp" }.ToString());
        Assert.Contains("Amount", new DataPointDefinitionResult { Name = "Amount" }.ToString());
        Assert.Contains("passed", new DataPointValidationResult { Passed = true }.ToString());
        Assert.Contains("failed", new DataPointValidationResult().ToString());
        Assert.Contains("skipped", new DataPointValidationResult { Skipped = true }.ToString());
    }

    [Fact]
    public async Task FileIntake_UsesCallerChannelAndPreservesJsonMetadata()
    {
        var handler = FakeHttpMessageHandler.Json("{}");
        using var client = Client(handler);
        await client.File.UploadFileAsync(new() { FileStream = new MemoryStream(), FileName = "note.txt", Channel = "mail" });
        Assert.Contains("name=channel", handler.LastRequestBody);
        Assert.Contains("mail", handler.LastRequestBody);
        await client.File.UploadAsync(new() { Url = "https://example.test/in.pdf", Password = "fixture" });
        Assert.Equal("fixture", (string?)JObject.Parse(handler.LastRequestBody!)["password"]);
        var request = new TagShelf.Alfred.ApiWrapper.Domains.Job.Requests.CreateJobRequest { Metadata = "{\"MyKey\":1}", Password = "fixture" };
        await client.Job.CreateAsync(request);
        var body = JObject.Parse(handler.LastRequestBody!);
        Assert.Equal(1, (int)body["metadata"]!["MyKey"]!);
        Assert.Equal("fixture", (string?)body["password"]);
        Assert.Equal("{\"MyKey\":1}", request.Metadata);
        request.Metadata = null;
        Assert.Null(request.Metadata);
    }
}
