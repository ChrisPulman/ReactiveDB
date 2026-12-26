// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Appends file and partition metadata to a streaming file relation.</summary>
internal static class SqlFileMetadata
{
    /// <summary>Extends the declared schema and each row with requested metadata.</summary>
    /// <param name="data">File schema and rows.</param>
    /// <param name="relativePath">Root-relative path with forward-slash separators.</param>
    /// <param name="options">File scan options.</param>
    /// <param name="fields">Partition values of the file, or null when partitions are not requested.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The original data when no metadata is present, or an extended relation.</returns>
    /// <exception cref="FormatException">A metadata name collides with another column.</exception>
    internal static SqlFileData Append(SqlFileData data, string relativePath, SqlFileOptions options, Dictionary<string, object?>? fields, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var count = (options.Filename is null ? 0 : 1) + (fields?.Count ?? 0);
        if (count == 0)
        {
            return data;
        }

        var names = new string[data.Names.Length + count];
        var types = new string?[names.Length];
        var values = new object?[count];
        data.Names.CopyTo(names, 0);
        data.Types.CopyTo(types, 0);
        var seen = new HashSet<string>(data.Names, StringComparer.OrdinalIgnoreCase);
        var index = 0;
        if (options.Filename is { } filename)
        {
            Add(filename, relativePath, "VARCHAR");
        }

        if (fields is not null)
        {
            foreach (var (name, value) in fields)
            {
                Add(name, value, SqlFilePartitions.Declaration(name, options.HiveTypes));
            }
        }

        return new(names, types, AppendRows(data.Rows, values, token));

        void Add(string name, object? value, string type)
        {
            if (!seen.Add(name))
            {
                throw new FormatException("File metadata column name collides with another column.");
            }

            names[data.Names.Length + index] = name;
            types[data.Names.Length + index] = type;
            values[index] = value;
            index++;
        }
    }

    /// <summary>Creates a detached schema-width row for each source row.</summary>
    /// <param name="rows">Original file rows.</param>
    /// <param name="values">Metadata values in schema order.</param>
    /// <param name="token">Statement and consumer cancellation.</param>
    /// <returns>Extended rows.</returns>
    private static async IAsyncEnumerable<object?[]> AppendRows(
        IAsyncEnumerable<object?[]> rows,
        object?[] values,
        [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var extended = new object?[row.Length + values.Length];
            row.CopyTo(extended, 0);
            values.CopyTo(extended, row.Length);
            yield return extended;
        }
    }
}
