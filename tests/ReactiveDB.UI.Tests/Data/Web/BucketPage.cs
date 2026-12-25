// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Tests.Data.Web;

/// <summary>Writes a page of a bucket as S3 storage does.</summary>
internal static class BucketPage
{
    /// <summary>Digits at the end of a mark.</summary>
    private const int MarkLength = 8;

    /// <summary>Writes the page that a request asks for.</summary>
    /// <param name="server">Server with the files.</param>
    /// <param name="request">Request.</param>
    /// <returns>The document.</returns>
    internal static string Write(WebServer server, WebRequest request)
    {
        var start = $"{WebServer.BucketPath}/{request.Value("prefix")}";
        var paths = new List<string>();
        foreach (var (path, _) in server.Files)
        {
            if (path.StartsWith(start, StringComparison.Ordinal))
            {
                paths.Add(path);
            }
        }

        paths.Sort(StringComparer.Ordinal);
        var first = request.Value("continuation-token") is { } token ? int.Parse(token[^MarkLength..], CultureInfo.InvariantCulture) : 0;
        var end = Math.Min(paths.Count, first + server.PageSize);
        var text = new StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/"><EncodingType>url</EncodingType>""");
        foreach (var path in paths[first..end])
        {
            var (key, file) = (Uri.EscapeDataString(path[(WebServer.BucketPath.Length + 1)..]), server.Files[path]);
            _ = text.Append(CultureInfo.InvariantCulture, $"<Contents><Key>{key}</Key><ETag>&quot;{file.Version.Trim('"')}&quot;</ETag><Size>{file.Content.Length}</Size></Contents>");
        }

        // The mark has characters that must be escaped in the next address.
        _ = text.Append(CultureInfo.InvariantCulture, $"<IsTruncated>{(end < paths.Count ? "true" : "false")}</IsTruncated>");
        _ = end < paths.Count ? text.Append(CultureInfo.InvariantCulture, $"<NextContinuationToken>a+b/c=&amp;{end:D8}</NextContinuationToken>") : text;
        return text.Append("</ListBucketResult>").ToString();
    }
}
