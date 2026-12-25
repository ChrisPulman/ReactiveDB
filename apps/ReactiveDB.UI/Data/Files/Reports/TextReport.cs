// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes a delimited text file.</summary>
internal static class TextReport
{
    /// <summary>Longest part of a line that is shown.</summary>
    private const int MaximumLine = 2000;

    /// <summary>Reads the first lines.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, options, first lines and rejected lines.</returns>
    internal static async Task<FileReport> ReadAsync(FileRelation relation, CancellationToken cancellationToken)
    {
        var path = relation.Origin.Path;
        var text = relation.Text!;
        if (!text.IsExamined)
        {
            var detected = (await TextSniffer.DetectAsync(path, cancellationToken).ConfigureAwait(false)).Options;
            text = text with { Detected = detected, Options = detected };
        }

        var facts = FileReports.File(path, "Delimited text");
        facts.AddRange(
        [
            ("Compression", FileCompression.Method(path)?.ToString()),
            ("Character between fields", TextNames.Delimiter(text.Options.Delimiter)),
            ("Encoding", TextNames.Encoding(text.Options.Encoding)),
            ("Read by", text.IsReadInPlace ? "SQL queries, in place" : "ReactiveDB, which decodes the file for every query"),
        ]);
        var (lines, _) = await TextHead.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        return new(facts, [TextNames.List(text.Options, text.Detected), Lines(lines), FileList.Later("Rejected lines", (progress, token) => RejectedAsync(relation, progress, token))]);
    }

    /// <summary>Lists the first lines as they are in the file.</summary>
    /// <param name="text">Beginning of the file.</param>
    /// <returns>The list.</returns>
    internal static FileList Lines(string text)
    {
        var rows = new List<object?[]>();
        using var reader = new StringReader(text);
        while (rows.Count < TextHead.Lines && reader.ReadLine() is { } line)
        {
            var shown = line.Length > MaximumLine ? $"{line.AsSpan(0, MaximumLine)}…" : line;
            rows.Add([rows.Count + 1L, shown.Replace("\t", "→", StringComparison.Ordinal)]);
        }

        return new("First lines", ["Line", "Text"], [.. rows]) { Note = "Tabs are shown as →." };
    }

    /// <summary>Finds the lines that do not fit the columns.</summary>
    /// <param name="relation">Relation.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> RejectedAsync(FileRelation relation, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var rejected = await RejectedRows.ReadAsync(relation.Text!, progress, cancellationToken).ConfigureAwait(false);
        var rows = rejected.Rows.ConvertAll(static row => new object?[] { row.Record, row.Field, row.Reason, row.Text });
        var note = rows.Count == 0
            ? "Every line fits the columns."
            : $"{StatusText.Count(rejected.Count, "line")} cannot be read with these options. {(rejected.Count > rows.Count ? $"The first {rows.Count:N0} are shown." : string.Empty)}";
        return new("Rejected lines", ["Record", "Field", "Problem", "Text"], [.. rows]) { Note = note };
    }
}
