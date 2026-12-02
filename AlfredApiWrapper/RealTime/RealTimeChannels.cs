namespace TagShelf.Alfred.ApiWrapper.RealTime
{
    /// <summary>
    /// The aggregate Socket.IO channels the Alfred real-time server emits on.
    /// The server forwards events by channel; the specific event type is
    /// carried in the payload's inner <c>event_name</c> field (exposed as <see cref="RealTimeEvent.EventName"/>).
    /// </summary>
    public static class RealTimeChannels
    {
        /// <summary>Channel carrying all job-related events.</summary>
        public const string JobEvent = "job_event";

        /// <summary>Channel carrying all file-related events.</summary>
        public const string FileEvent = "file_event";

        public const string BulkTaskEvent = "bulk_task_event";
    }

    /// <summary>
    /// Known values of the inner <c>event_name</c> field carried on the <see cref="RealTimeChannels.JobEvent"/> channel.
    /// These are the values observed emitted by the production server. The list is not guaranteed to be
    /// exhaustive — always read <see cref="RealTimeEvent.EventName"/> directly to handle any value.
    /// </summary>
    public static class JobEventNames
    {
        /// <summary>A new job has been created.</summary>
        public const string JobCreate = "alfred_event_job_create";

        /// <summary>A job has started its workflow.</summary>
        public const string JobStart = "alfred_event_job_start";

        /// <summary>A job transitioned from one workflow stage to another. Payload carries a <c>stage</c> field.</summary>
        public const string JobStageUpdate = "alfred_event_job_stage_update";
        public const string JobFinished = "alfred_event_job_finished";
        public const string JobExceededRetries = "alfred_event_job_exceeded_retries";
        public const string JobFailed = "alfred_event_job_failed";
        public const string JobInvalid = "alfred_event_job_invalid";
        public const string JobCancelled = "alfred_event_job_cancelled";
        public const string JobExpired = "alfred_event_job_expired";
        public const string JobRetry = "alfred_event_job_retry";
    }

    /// <summary>
    /// Known values of the inner <c>event_name</c> field carried on the <see cref="RealTimeChannels.FileEvent"/> channel.
    /// These are the values observed emitted by the production server. The list is not guaranteed to be
    /// exhaustive — always read <see cref="RealTimeEvent.EventName"/> directly to handle any value.
    /// </summary>
    public static class FileEventNames
    {
        /// <summary>A file's processing status changed. Payload carries classification/status fields.</summary>
        public const string FileStatusUpdate = "alfred_event_file_status_update";

        /// <summary>A file finished processing (<c>file_status</c> = <c>finished</c>).</summary>
        public const string FileDone = "alfred_event_file_done";
        public const string FileCreate = "alfred_event_file_create";
        public const string FileMove = "alfred_event_file_move";
        public const string FileUpdate = "alfred_event_file_update";
        public const string FileRemoveTag = "alfred_event_file_remove_tag";
        public const string FilePropertyDelete = "alfred_event_file_property_delete";
        public const string FilePropertyCreate = "alfred_event_file_property_create";
        public const string FileMoveToRecycleBin = "alfred_event_file_move_to_recycle_bin";
        public const string FileMoveToPending = "alfred_event_file_move_to_pending";
        public const string FileMoveToDecomposed = "alfred_event_file_move_to_decomposed";
        public const string FileDecomposed = "alfred_event_file_decomposed";
        public const string FileFailed = "alfred_event_file_failed";
        public const string FileExtractedDataDelete = "alfred_event_file_extracted_data_delete";
        public const string FileExtractedDataCreate = "alfred_event_file_extracted_data_create";
        public const string FileChangeTag = "alfred_event_file_change_tag";
        public const string FileCategoryDelete = "alfred_event_file_category_delete";
        public const string FileAddToJob = "alfred_event_file_added_to_job";
        public const string FileAddedToJob = "alfred_event_file_added_to_job";
        public const string FileCategoryCreate = "alfred_event_file_category_create";
    }

    public static class BulkTaskEventNames
    {
        public const string BulkTaskCreate = "alfred_event_bulk_task_create";
        public const string BulkTaskUpdate = "alfred_event_bulk_task_update";
        public const string BulkTaskStart = "alfred_event_bulk_task_start";
        public const string BulkTaskClosed = "alfred_event_bulk_task_closed";
    }
}
