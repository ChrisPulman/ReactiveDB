// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Unicode;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes an Avro file from its header and the headers of its blocks.</summary>
internal static class AvroReport
{
    /// <summary>Reads the header.</summary>
    /// <param name="origin">File, and the schema that its rows are converted to.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, schema, metadata and blocks.</returns>
    internal static async Task<FileReport> ReadAsync(FileOrigin origin, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(origin.Path);
        var header = await AvroHeader.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
        var schema = AvroSchema.Fields(header.Schema);
        var facts = FileReports.File(origin.Path, "Avro");
        facts.AddRange([("Compression", header.Codec is "" or "null" ? "None" : header.Codec), ("Fields", (long)schema.Count)]);
        var lists = new List<FileList> { SchemaField.List(schema), Lines("Schema as JSON", AvroSchema.Format(header.Schema)) };
        if (origin.Schema is { } reader)
        {
            facts.Add(("Read as", "Another schema, see 'Schema in use'"));
            lists.Add(SchemaField.List(AvroSchema.Fields(reader)) with { Title = "Schema in use" });
        }

        var metadata = new List<object?[]>();
        foreach (var (name, value) in header.Metadata)
        {
            metadata.Add([name, Utf8.IsValid(value) ? Encoding.UTF8.GetString(value) : value]);
        }

        lists.Add(new("Metadata", ["Key", "Value"], [.. metadata]));
        lists.Add(FileList.Later("Blocks", (progress, token) => BlocksAsync(origin.Path, header, progress, token)));
        return new(facts, lists);
    }

    /// <summary>Writes text line by line.</summary>
    /// <param name="title">Name in the list selector.</param>
    /// <param name="text">Text.</param>
    /// <returns>The list.</returns>
    private static FileList Lines(string title, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var rows = new object?[lines.Length][];
        for (var index = 0; index < rows.Length; index++)
        {
            // Lists ignore ordinary spaces at the start of a value.
            rows[index] = [lines[index].Replace(' ', '\u00A0')];
        }

        return new(title, ["Schema"], rows);
    }

    /// <summary>Lists the blocks.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="header">Header.</param>
    /// <param name="progress">Receives the number of blocks.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> BlocksAsync(string path, AvroHeader header, IProgress<string> progress, CancellationToken cancellationToken)
    {
        const int step = 1000;
        const string block = "block";
        await using var stream = TableFiles.OpenShared(path);
        var rows = new List<object?[]>();
        var (count, total) = (0L, 0L);
        await foreach (var (records, bytes) in header.BlocksAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count < FileList.MaximumRows)
            {
                rows.Add([count, records, bytes]);
            }

            total += records;
            count++;
            if (count % step == 0)
            {
                progress.Report($"{StatusText.Count(count, block)}, {StatusText.Rows(total)}");
            }
        }

        return new("Blocks", ["Block", "Rows", "Bytes in the file"], [.. rows]) { Note = $"{StatusText.Rows(total)} in {StatusText.Count(count, block)}. {FileList.Limit(count, block)}" };
    }
}
