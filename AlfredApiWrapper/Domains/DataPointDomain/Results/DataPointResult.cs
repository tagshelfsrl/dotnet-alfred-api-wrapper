using Newtonsoft.Json;
using System;

namespace TagShelf.Alfred.ApiWrapper.Domains.DataPoint.Results
{
    public class DataPointResult
    {
        [JsonProperty("id")]
        public Guid Id { get; set; }

        [JsonProperty("file_log_id")]
        public Guid FileLogId { get; set; }

        [JsonProperty("metadata_id")]
        public Guid MetadataId { get; set; }

        [JsonProperty("metadata_name")]
        public string MetadataName { get; set; }

        /// <summary>
        /// The stable key of the metadata field (data point), suitable for mapping onto your own model.
        /// </summary>
        [JsonProperty("field_key")]
        public string FieldKey { get; set; }

        [JsonProperty("value")]
        public string Value { get; set; }

        [JsonProperty("classification_score")]
        public double ClassificationScore { get; set; }

        /// <summary>
        /// The extractor's original output, present only when formatting rules changed it. When null,
        /// <see cref="Value"/> is the original.
        /// </summary>
        [JsonProperty("extracted_value")]
        public string ExtractedValue { get; set; }

        /// <summary>
        /// The normalized form of <see cref="Value"/>, when the platform produced one.
        /// </summary>
        [JsonProperty("normalized_value")]
        public string NormalizedValue { get; set; }

        /// <summary>
        /// The validation outcome for this data point, or <c>null</c> when no validation ran for it.
        /// </summary>
        [JsonIgnore]
        public DataPointValidation Validation { get; set; }

        private Newtonsoft.Json.Linq.JToken _legacyValidation;

        [JsonProperty("validation")]
        public Newtonsoft.Json.Linq.JToken ValidationPayload
        {
            get => Validation == null ? _legacyValidation : Newtonsoft.Json.Linq.JObject.FromObject(Validation);
            set
            {
                if (value is Newtonsoft.Json.Linq.JObject detail)
                {
                    Validation = detail.ToObject<DataPointValidation>();
                    _legacyValidation = null;
                }
                else
                {
                    Validation = null;
                    _legacyValidation = value;
                }
            }
        }
    }
}
