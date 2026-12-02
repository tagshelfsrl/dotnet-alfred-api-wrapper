using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TagShelf.Alfred.ApiWrapper.Core;

namespace TagShelf.Alfred.ApiWrapper.Domains.Classification
{
    public class ClassificationDomain
    {
        private readonly HttpApiClient _client;
        internal ClassificationDomain(HttpApiClient client) => _client = client;

        public Task<ClassificationRecord> CreateAsync(string text, IEnumerable<Criterion> tags, string fileName = null, string correlationId = null) =>
            _client.PostJsonAsync<ClassificationRecord>("api/classify", new { text, tags, file_name = fileName, correlation_id = correlationId });

        public async Task<ClassificationRecord> CreateFromFileAsync(Stream stream, string fileName, IEnumerable<Criterion> tags, string contentType = null, string correlationId = null)
        {
            using (var form = ApiRequest.FileForm(stream, fileName, contentType))
            {
                form.Add(new StringContent(JsonConvert.SerializeObject(tags, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore })), "tags");
                if (correlationId != null) form.Add(new StringContent(correlationId), "correlation_id");
                return await _client.PostAsync<ClassificationRecord>("api/classify", form).ConfigureAwait(false);
            }
        }

        public Task<ClassificationRecord> GetAsync(Guid id) => _client.GetAsync<ClassificationRecord>($"api/classify/{id}");
    }
}
