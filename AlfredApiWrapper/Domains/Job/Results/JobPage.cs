using System.Collections.Generic;
using Newtonsoft.Json;

namespace TagShelf.Alfred.ApiWrapper.Domains.Job.Results
{
    public class JobPage<T>
    {
        [JsonProperty("items")]
        public List<T> Items { get; set; }

        [JsonIgnore]
        public List<T> Result => Items;

        [JsonProperty("page")]
        public int Page { get; set; }

        [JsonProperty("page_size")]
        public int PageSize { get; set; }

        [JsonProperty("total")]
        public int Total { get; set; }

        [JsonProperty("has_more")]
        public bool HasMore { get; set; }
    }
}
