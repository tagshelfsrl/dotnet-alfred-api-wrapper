using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TagShelf.Alfred.ApiWrapper.Core;

namespace TagShelf.Alfred.ApiWrapper.Domains.Explore
{
    public class ExploreDomain
    {
        private readonly HttpApiClient _client;
        internal ExploreDomain(HttpApiClient client) => _client = client;

        public Task<HttpResponseMessage> QueryAsync(string slug, IEnumerable<KeyValuePair<string, string>> parameters = null) =>
            ReadAsync("api/explore/", slug, parameters);

        public Task<HttpResponseMessage> ReportAsync(string slug, IEnumerable<KeyValuePair<string, string>> parameters = null) =>
            ReadAsync("api/explore/reports/", slug, parameters);

        private Task<HttpResponseMessage> ReadAsync(string path, string slug, IEnumerable<KeyValuePair<string, string>> parameters)
        {
            if (slug == null || !Regex.IsMatch(slug, @"\A[a-z0-9]([a-z0-9-]{0,78}[a-z0-9])?\z"))
                throw new ArgumentException("Invalid published Explore slug.", nameof(slug));
            return _client.GetFileAsync(path + slug + (parameters == null ? "" : QueryString.Build(parameters.ToArray())));
        }
    }
}
