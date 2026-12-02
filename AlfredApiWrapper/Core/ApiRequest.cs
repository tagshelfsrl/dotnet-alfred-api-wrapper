using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using TagShelf.Alfred.ApiWrapper.Utilities;

namespace TagShelf.Alfred.ApiWrapper.Core
{
    internal static class ApiRequest
    {
        internal sealed class RepeatableFileForm : MultipartFormDataContent { }

        internal static MultipartFormDataContent FileForm(Stream stream, string name, string mime)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '\r', '\n', '"' }) >= 0)
                throw new ArgumentException("Provide a file name without quotes or line breaks.", nameof(name));
            var type = MediaTypeHeaderValue.Parse(string.IsNullOrEmpty(mime) ? MimeTypeHelper.GetMimeType(name) : mime);
            var part = new StreamContent(stream);
            part.Headers.ContentType = type;
            var form = stream.CanSeek ? new RepeatableFileForm() : new MultipartFormDataContent();
            form.Add(part, "file", name);
            return form;
        }
    }
}
