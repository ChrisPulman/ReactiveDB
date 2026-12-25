// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes an ORC file from its footer.</summary>
internal static class OrcReport
{
    /// <summary>Reads the footer.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, stripes, column statistics and schema.</returns>
    internal static async Task<FileReport> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var metadata = await OrcFile.ReadMetadataAsync(stream, cancellationToken).ConfigureAwait(false);
        var compression = await OrcCompression.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
        var data = 0UL;
        var stripes = new object?[metadata.Stripes.Count][];
        for (var index = 0; index < stripes.Length; index++)
        {
            var stripe = metadata.Stripes[index];
            data += stripe.DataLength;
            stripes[index] = [(long)index, (long)stripe.RowCount, (long)stripe.DataLength, (long)stripe.IndexLength, (long)stripe.FooterLength, (long)stripe.Offset];
        }

        var schema = FileSchemas.Orc(metadata.Types);
        var facts = FileReports.File(path, "ORC");
        facts.AddRange(
        [
            ("Rows", (long)metadata.RowCount),
            ("Stripes", (long)stripes.Length),
            ("Columns", (long)(metadata.Types.Count == 0 ? 0 : metadata.Types[0].Children.Count)),
            ("Compression", compression),
            ("Data in the file", StatusText.Size((long)data)),
        ]);
        return new(facts, [new("Stripes", ["Stripe", "Rows", "Data bytes", "Index bytes", "Footer bytes", "Position"], stripes), Columns(metadata, schema), SchemaField.List(schema)]);
    }

    /// <summary>Lists the statistics of the columns.</summary>
    /// <param name="metadata">Footer.</param>
    /// <param name="schema">Fields in the order of the type numbers, without the row itself.</param>
    /// <returns>The list.</returns>
    internal static FileList Columns(OrcMetadata metadata, IReadOnlyList<SchemaField> schema)
    {
        const string title = "Columns";
        string[] columns = ["Column", "Type", "Values", "Missing values", "Smallest", "Largest", "Sum"];
        if (metadata.Statistics.Count != schema.Count + 1)
        {
            return new(title, columns, []) { Note = metadata.Statistics.Count == 0 ? "The file has no statistics." : "The statistics do not fit the schema." };
        }

        var rows = new object?[schema.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var (field, statistics) = (schema[index], metadata.Statistics[index + 1]);
            var (values, range) = ((long?)statistics.NumberOfValues, OrcRange.Of(statistics));

            // Only top-level columns have one value for each row.
            var missing = field.Path.Count == 1 ? (long)metadata.RowCount - values : null;
            rows[index] = [string.Join('.', field.Path), field.Type, values, missing, range.Minimum, range.Maximum, range.Sum];
        }

        return new(title, columns, rows) { Note = "The sum of a text column is the total length of its values." };
    }
}
