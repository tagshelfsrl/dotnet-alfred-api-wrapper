using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TagShelf.Alfred.ApiWrapper.Domains.File.Results
{
    public class FilePackageResult
    {
        [JsonProperty("detail")]
        public FileDetailResult Detail { get; set; }
        [JsonProperty("feature")]
        public JObject Feature { get; set; }
        [JsonProperty("events")]
        public List<FileEventResult> Events { get; set; }
        [JsonProperty("versions")]
        public List<FileVersionResult> Versions { get; set; }
    }
}
