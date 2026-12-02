using System;
using System.IO;
using System.Net.Http;

namespace TagShelf.Alfred.ApiWrapper.Domains.File.Results
{
    public class FileDownloadResult : IDisposable
    {
        private readonly HttpResponseMessage _response;
        public FileDownloadResult() { }
        internal FileDownloadResult(HttpResponseMessage response) => _response = response;
        public void Dispose()
        {
            if (_response != null) _response.Dispose();
            else FileContents?.Dispose();
        }

        public string ContentType { get; set; }
        public string FileName { get; set; }
        public Stream FileContents { get; set; }
    }
}
