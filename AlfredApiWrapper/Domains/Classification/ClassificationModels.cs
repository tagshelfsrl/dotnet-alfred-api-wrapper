using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace TagShelf.Alfred.ApiWrapper.Domains.Classification
{
    public class Criterion
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("threshold")]
        public double? Threshold { get; set; }
    }

    public class ClassificationRecord
    {
        [JsonProperty("id")]
        public Guid Id { get; set; }

        [JsonProperty("file_id")]
        public Guid FileId { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("correlation_id")]
        public string CorrelationId { get; set; }

        [JsonProperty("created_at")]
        public DateTime CreatedAt { get; set; }

        [JsonProperty("completed_at")]
        public DateTime? CompletedAt { get; set; }

        [JsonProperty("text_truncated")]
        public bool TextTruncated { get; set; }

        [JsonProperty("input")]
        public ClassificationInput Input { get; set; }

        [JsonProperty("result")]
        public ClassificationResult Result { get; set; }

        [JsonProperty("error")]
        public ClassificationError Error { get; set; }
    }

    public class ClassificationInput
    {
        [JsonProperty("kind")]
        public string Kind { get; set; }

        [JsonProperty("bytes")]
        public long Bytes { get; set; }

        [JsonProperty("pages")]
        public int Pages { get; set; }

        [JsonProperty("classified_pages")]
        public int ClassifiedPages { get; set; }

        [JsonProperty("pages_truncated")]
        public bool PagesTruncated { get; set; }

        [JsonProperty("text_truncated")]
        public bool TextTruncated { get; set; }

        [JsonProperty("mode")]
        public string Mode { get; set; }

        [JsonProperty("ocr_pages")]
        public int? OcrPages { get; set; }

        [JsonProperty("native_pages")]
        public int? NativePages { get; set; }

        [JsonProperty("ocr_provider")]
        public string OcrProvider { get; set; }
    }

    public class ClassificationResult
    {
        [JsonProperty("class")]
        public string Class { get; set; }

        [JsonProperty("score")]
        public double Score { get; set; }

        [JsonProperty("below_threshold")]
        public bool BelowThreshold { get; set; }

        [JsonProperty("predictions")]
        public List<Prediction> Predictions { get; set; }

        [JsonProperty("model")]
        public string Model { get; set; }

        [JsonProperty("reasoning")]
        public string Reasoning { get; set; }

        [JsonProperty("answered")]
        public string Answered { get; set; }

        [JsonProperty("reason")]
        public string Reason { get; set; }
    }

    public class Prediction
    {
        [JsonProperty("class")]
        public string Class { get; set; }

        [JsonProperty("score")]
        public double Score { get; set; }
    }

    public class ClassificationError
    {
        [JsonProperty("code")]
        public string Code { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }
    }
}
