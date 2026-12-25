// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads the schemas that files store beside their rows.</summary>
internal static class FileSchemas
{
    /// <summary>Number of the ORC list type.</summary>
    private const int OrcList = 10;

    /// <summary>Number of the ORC map type.</summary>
    private const int OrcMap = 11;

    /// <summary>Names of the ORC types by their number.</summary>
    private static readonly string[] OrcTypes =
    [
        "boolean", "tinyint", "smallint", "int", "bigint", "float", "double", "string", "binary", "timestamp",
        "array", "map", "struct", "uniontype", "decimal", "date", "varchar", "char", "timestamp with local time zone",
    ];

    /// <summary>Reads the schema of a Parquet file.</summary>
    /// <param name="stream">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Fields, each one before the fields inside it.</returns>
    internal static async Task<IReadOnlyList<SchemaField>> ParquetAsync(Stream stream, CancellationToken cancellationToken)
    {
        var fields = new List<SchemaField>();
        await foreach (var row in Parquet.QuerySchemaAsync(stream, "SELECT * FROM parquet_schema('input')", cancellationToken).ConfigureAwait(false))
        {
            var path = Texts(row["field_path"]);
            if (path.Count == 0)
            {
                continue;
            }

            var logical = row["logical_type"] as string ?? row["converted_type"] as string ?? string.Empty;
            var notes = new List<string?> { row["repetition_type"] is "REPEATED" ? "repeated" : string.Empty, row["type"] as string, logical };
            _ = notes.RemoveAll(string.IsNullOrEmpty);
            fields.Add(new(path, row["sql_type"] as string ?? Group(logical), row["repetition_type"] is "REQUIRED", (int?)(row["field_id"] as long?)) { Note = string.Join(", ", notes) });
        }

        return fields;
    }

    /// <summary>Reads the schema of an Avro file.</summary>
    /// <param name="stream">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Fields, each one before the fields inside it.</returns>
    internal static async Task<IReadOnlyList<SchemaField>> AvroAsync(Stream stream, CancellationToken cancellationToken) =>
        AvroSchema.Fields((await AvroHeader.ReadAsync(stream, cancellationToken).ConfigureAwait(false)).Schema);

    /// <summary>Reads the schema of an ORC file.</summary>
    /// <param name="stream">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Fields, each one before the fields inside it.</returns>
    internal static async Task<IReadOnlyList<SchemaField>> OrcAsync(Stream stream, CancellationToken cancellationToken) =>
        Orc((await OrcFile.ReadMetadataAsync(stream, cancellationToken).ConfigureAwait(false)).Types);

    /// <summary>Lists the fields of ORC types.</summary>
    /// <param name="types">Types with references to each other.</param>
    /// <returns>Fields, each one before the fields inside it.</returns>
    internal static IReadOnlyList<SchemaField> Orc(IReadOnlyList<OrcType> types)
    {
        var fields = new List<SchemaField>();
        var last = 0UL;
        if (types.Count != 0)
        {
            Add(0, []);
        }

        return fields;

        void Add(int index, IReadOnlyList<string> path)
        {
            var type = types[index];
            for (var child = 0; child < type.Children.Count; child++)
            {
                var name = type.Kind switch
                {
                    OrcList => "element",
                    OrcMap => child == 0 ? "key" : "value",
                    _ => child < type.FieldNames.Count ? type.FieldNames[child] : $"option{child + 1}",
                };
                IReadOnlyList<string> own = [.. path, name];

                // A type comes after its owner and belongs to nothing else, which also ends a damaged chain.
                if (type.Children[child] <= last || type.Children[child] >= (ulong)types.Count)
                {
                    throw new InvalidDataException("The types in the file do not refer to each other correctly.");
                }

                last = type.Children[child];
                var number = (int)last;
                var kind = types[number].Kind;
                fields.Add(new(own, (uint)kind < (uint)OrcTypes.Length ? OrcTypes[kind] : $"type {kind}"));
                Add(number, own);
            }
        }
    }

    /// <summary>Reads a list of names.</summary>
    /// <param name="value">List, or null.</param>
    /// <returns>Names, or none.</returns>
    internal static List<string> Texts(object? value)
    {
        var texts = new List<string>();
        foreach (var text in value as System.Collections.IEnumerable ?? Array.Empty<object>())
        {
            texts.Add(CellText.Format(text));
        }

        return texts;
    }

    /// <summary>Names a group of fields.</summary>
    /// <param name="logical">Logical type.</param>
    /// <returns>A type name.</returns>
    private static string Group(string logical)
    {
        if (logical.StartsWith("List", StringComparison.OrdinalIgnoreCase))
        {
            return "LIST";
        }

        return logical.StartsWith("Map", StringComparison.OrdinalIgnoreCase) ? "MAP" : "STRUCT";
    }
}
