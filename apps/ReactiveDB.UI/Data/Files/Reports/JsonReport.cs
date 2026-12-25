// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes a JSON file.</summary>
internal static class JsonReport
{
    /// <summary>Reads the first lines.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview and first lines.</returns>
    internal static async Task<FileReport> ReadAsync(FileRelation relation, CancellationToken cancellationToken)
    {
        var path = relation.Origin.Path;
        var (text, encoding) = await TextHead.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var facts = FileReports.File(path, "JSON");
        facts.AddRange(
        [
            ("Compression", FileCompression.Method(path)?.ToString()),
            ("Encoding", TextNames.Encoding(encoding)),
            ("Contents", Layout(text)),
            ("Columns", relation.Origin.Json is JsonLayout.Whole ? "One column with the whole object" : "One column for each member"),
        ]);
        return new(facts, [TextReport.Lines(text)]);
    }

    /// <summary>Recognizes how the objects are arranged.</summary>
    /// <param name="text">Beginning of the file.</param>
    /// <returns>A short description.</returns>
    private static string Layout(string text)
    {
        var start = text.AsSpan().TrimStart();
        if (start.StartsWith('['))
        {
            return "A list of objects";
        }

        var end = start.IndexOf('\n');
        var first = end < 0 ? start : start[..end].TrimEnd();
        return end >= 0 && first.EndsWith('}') && start[end..].TrimStart().StartsWith('{') ? "One object per line" : "One object";
    }
}
