using TagShelf.Alfred.ApiWrapper.Domains;
using TagShelf.Alfred.ApiWrapper.Domains.Classification;
using TagShelf.Alfred.ApiWrapper.Domains.DataPoint;
using TagShelf.Alfred.ApiWrapper.Domains.DeferredSession;
using TagShelf.Alfred.ApiWrapper.Domains.Explore;
using TagShelf.Alfred.ApiWrapper.Domains.File;
using TagShelf.Alfred.ApiWrapper.Domains.Job;
using TagShelf.Alfred.ApiWrapper.Domains.RemoteSource;
using TagShelf.Alfred.ApiWrapper.Domains.Search;
using TagShelf.Alfred.ApiWrapper.Domains.Tag;
using TagShelf.Alfred.ApiWrapper.Domains.Tagshelf;

namespace TagShelf.Alfred.ApiWrapper.Core
{
    /// <summary>
    /// Defines the interface for interacting with the Alfred API.
    /// </summary>
    public interface IAlfred
    {
        /// <summary>
        /// Provides access to account-related operations.
        /// </summary>
        AccountDomain Account { get; }

        /// <summary>Reads published Explore queries and reports.</summary>
        ExploreDomain Explore { get; }

        /// <summary>
        /// Provides access to job-related operations.
        /// </summary>
        JobDomain Job { get; }

        /// <summary>Classifies text or files against caller-supplied criteria.</summary>
        ClassificationDomain Classification { get; }

        /// <summary>
        /// Provides access to file-related operations.
        /// </summary>
        FileDomain File { get; }

        /// <summary>
        /// Provides access to Tagshelf-related operations.
        /// </summary>
        TagshelfDomain Tagshelf { get; }

        /// <summary>
        /// Provides access to deferred session-related operations.
        /// </summary>
        DeferredSessionDomain DeferredSession { get; }

        /// <summary>
        /// Provides access to data point-related operations.
        /// </summary>
        DataPointDomain DataPoint { get; }

        /// <summary>
        /// Provides access to tag-related operations.
        /// </summary>
        TagDomain Tag { get; }

        /// <summary>
        /// Provides access to document search.
        /// </summary>
        SearchDomain Search { get; }

        /// <summary>
        /// Provides access to remote sources: cloud storage locations uploads can read files from.
        /// </summary>
        RemoteSourceDomain RemoteSource { get; }
    }
}
